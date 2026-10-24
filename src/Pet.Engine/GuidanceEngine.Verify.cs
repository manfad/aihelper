using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Engine.Targeting;
using Pet.Engine.Verification;

namespace Pet.Engine;

/// <summary>
/// Waiting → Verifying (plan section 5.3). Triggers: any screen event except a window move, a screen change, Done, or the
/// user's own words. Events are debounced (250 ms after the last one) so a menu animation settles; events that arrive
/// while the step is still being planned, located or travelled to are kept and fire as soon as the step is shown.
/// <para>
/// Verifying is a burst: observe (scan + capture) at most every 300 ms for at most 5 s and run the deterministic
/// <see cref="CheckEvaluator"/> each time. All checks pass → <see cref="Celebrate"/>, the step joins the history and the
/// next step is planned from that observation. Otherwise the burst ends when two consecutive observations agree (the
/// screen settled) or the budget is spent; then, if the screen differs from the one the step was shown on, one
/// <see cref="IVisionModel.VerifyAsync"/> call decides: verified (as above), not_yet (back to Waiting, ring kept),
/// off_route (a note, then the model's next step is located and pointed at without another planning call) or
/// error_dialog (the explanation, then the dialog's safe choice; once that is done the interrupted step is pointed at
/// again). An unchanged screen goes back to Waiting without a model call. At most three model verifications per step,
/// and only one for a change seen in pixels alone (a playing video must not cost a call every few seconds); the user's
/// own words always reach the model.
/// </para>
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>Quiet time after the last trigger before verifying.</summary>
    public static readonly TimeSpan TriggerDebounce = TimeSpan.FromMilliseconds(250);

    /// <summary>Minimum time between observations of a verification burst.</summary>
    public static readonly TimeSpan BurstInterval = TimeSpan.FromMilliseconds(300);

    /// <summary>Longest verification burst (plan section 5.5).</summary>
    public static readonly TimeSpan BurstBudget = TimeSpan.FromSeconds(5);

    /// <summary>Most model verifications for one step.</summary>
    public const int MaxModelVerificationsPerStep = 3;

    private readonly List<string> _triggers = [];
    private readonly List<string> _pendingTriggers = [];
    private readonly HashSet<nint> _knownWindows = [];
    private bool _pixelsChanged;
    private CancellationTokenSource? _watch;
    private CancellationTokenSource? _debounce;
    private bool _modelPhase;
    private int _modelVerifies;
    private bool _pixelVerifyUsed;
    private StepResponse? _interrupted;
    private string? _baselinePrint;
    private ScreenModel? _shownOn;
    private TargetTrack? _target;

    private void SubscribeToScreenEvents()
    {
        _events.ForegroundChanged += (_, e) =>
        {
            if (!TryRestore(e) && !TryResumeScreen(e) && !TryAskAboutWindow(e))
            {
                OnWindowEvent("foreground changed", e);
            }
        };
        _events.WindowAppeared += (_, e) => OnWindowEvent("window appeared", e);
        _events.WindowGone += (_, e) => OnWindowEvent("window gone", e);
        _events.MenuOpened += (_, e) => OnWindowEvent("menu opened", e);
        _events.MenuClosed += (_, e) => OnWindowEvent("menu closed", e);
        _events.DialogOpened += (_, e) => OnWindowEvent("dialog opened", e);
        _events.WindowMinimized += (_, e) => OnWindowMinimized(e);
        _events.WindowMoved += (_, e) => OnWindowMoved(e);
        _events.ScreenChanged += (_, e) =>
        {
            if (State.IsRunning())
            {
                _trace.Record("event", new { kind = "screen changed", fraction = Math.Round(e.ChangedFraction, 3) });
                OnTrigger("screen changed", pixels: true);
            }
        };
    }

    private void OnWindowEvent(string kind, ScreenWindowEventArgs e)
    {
        if (!State.IsRunning())
        {
            return;
        }

        if (kind == "window gone")
        {
            // Apps destroy hidden helper windows all the time; only a window the user could see counts.
            if (!_knownWindows.Remove(e.Hwnd))
            {
                return;
            }
        }
        else
        {
            _knownWindows.Add(e.Hwnd);
        }

        if (kind == "dialog opened")
        {
            // If this leads to a model verification, the model gets a close-up of the dialog.
            _dialog = e.Hwnd;
        }

        _trace.Record("event", new { kind, hwnd = HwndText(e.Hwnd), title = e.Title, process = e.Process });
        OnTrigger(kind);
    }

    /// <summary>Something happened that may mean the user acted.</summary>
    private void OnTrigger(string trigger, bool pixels = false)
    {
        switch (State)
        {
            case SessionState.Planning or SessionState.Locating or SessionState.Moving:
                // The step is not shown yet; if the user is ahead of the pet, check as soon as it is.
                if (!_pendingTriggers.Contains(trigger))
                {
                    _pendingTriggers.Add(trigger);
                }

                break;
            case SessionState.Waiting:
                RestartNudge();
                if (_scrollHint && _target is { } target)
                {
                    // The target was scrolled out of view: first see whether it is back.
                    ScheduleRelocate(target.WindowRect);
                    break;
                }

                Collect(trigger, pixels);
                ScheduleVerify();
                break;
            case SessionState.Verifying:
                Collect(trigger, pixels);
                if (_modelPhase)
                {
                    // A newer trigger cancels the model call in flight and starts over once things settle.
                    CancelWork();
                    ScheduleVerify();
                }

                break;
        }
    }

    private void Collect(string trigger, bool pixels)
    {
        if (!_triggers.Contains(trigger))
        {
            _triggers.Add(trigger);
        }

        _pixelsChanged |= pixels;
    }

    private void ScheduleVerify()
    {
        _debounce?.Cancel();
        _debounce?.Dispose();
        _watch ??= new CancellationTokenSource();
        _debounce = CancellationTokenSource.CreateLinkedTokenSource(_watch.Token);
        _ = DebounceAsync(_debounce.Token);
    }

    private async Task DebounceAsync(CancellationToken token)
    {
        try
        {
            await System.Threading.Tasks.Task.Delay(TriggerDebounce, _clock, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!token.IsCancellationRequested && State is SessionState.Waiting or SessionState.Verifying && _step is not null)
        {
            StartVerifying(force: false);
        }
    }

    /// <summary>Starts a verification of the current step with the collected triggers.</summary>
    /// <param name="force">The user spoke: ask the model even if the screen looks unchanged.</param>
    private void StartVerifying(bool force)
    {
        var trigger = _triggers.Count == 0 ? "timeout" : string.Join(", ", _triggers);
        var pixels = _pixelsChanged;
        var dialog = _dialog;
        _triggers.Clear();
        _pixelsChanged = false;
        _dialog = 0;
        _debounce?.Cancel();
        var work = NewWork();
        TransitionTo(SessionState.Verifying);
        _ = GuardAsync(() => VerifyAsync(trigger, pixels, force, dialog, work), work);
    }

    private async Task VerifyAsync(string trigger, bool pixels, bool force, nint dialog, CancellationToken work)
    {
        var step = _step!;
        _trace.Record("verify-start", new { trigger, pixels, force });
        var started = _clock.GetTimestamp();
        ScreenObservation? last = null;
        string? lastPrint = null;
        var samples = 0;
        CheckReport report;
        while (true)
        {
            var sampleStarted = _clock.GetTimestamp();
            var observation = await ObserveAsync(work);
            samples++;
            report = CheckEvaluator.Evaluate(step.Expected.Checks, observation.Screen, _shownOn);
            var print = ScreenFingerprint.Of(observation.Screen);
            var settled = print == lastPrint;
            last = observation;
            lastPrint = print;
            _trace.Record("sample", new
            {
                n = samples,
                ms = Ms(_clock.GetElapsedTime(sampleStarted)),
                checks = report.Summary,
                changed = print != _baselinePrint,
                settled,
            });

            if (report.AllPassed)
            {
                TraceChecks(report, trigger);
                await AdvanceAsync(observation, "Nice, that's done.", "checks", work);
                return;
            }

            if (settled || _clock.GetElapsedTime(started) >= BurstBudget)
            {
                break;
            }

            var wait = BurstInterval - _clock.GetElapsedTime(sampleStarted);
            if (wait > TimeSpan.Zero)
            {
                await System.Threading.Tasks.Task.Delay(wait, _clock, work);
            }
        }

        TraceChecks(report, trigger);

        // Whatever happened during the burst, the burst has seen it.
        _triggers.Clear();
        _pixelsChanged = false;

        var uiChanged = lastPrint != _baselinePrint;
        var skip = force ? null
            : !uiChanged && !pixels ? "the screen did not change"
            : _modelVerifies >= MaxModelVerificationsPerStep ? "the model was already asked about this step three times"
            : !uiChanged && _pixelVerifyUsed ? "only pixels changed, and the model was already asked about that"
            : null;
        if (skip is not null)
        {
            ReturnToWaiting(last, skip);
            return;
        }

        _modelVerifies++;
        _pixelVerifyUsed |= !uiChanged;
        await AskModelAsync(step, last!, trigger, force, dialog, work);
    }

    private async Task AskModelAsync(StepResponse step, ScreenObservation observation, string trigger, bool force, nint dialog, CancellationToken work)
    {
        VerifyResponse response;
        var started = _clock.GetTimestamp();
        _modelPhase = true;
        try
        {
            var (image, area) = await VerifyImageAsync(observation, dialog, work);
            response = await _services.Model.VerifyAsync(
                new VerifyRequest
                {
                    Task = _task,
                    History = [.. _history],
                    Step = step,
                    Screen = observation.Screen,
                    Image = image,
                    ImageArea = area,
                    ScopeLabel = observation.Screen.Scope.Label,
                    Locale = Locale,
                    Trigger = trigger,
                    ActionOutcome = _actionOutcome,
                },
                work);
            work.ThrowIfCancellationRequested();
            if (area is { } closeup && response.NextStep is { } planned)
            {
                // The model saw only the dialog: a point it gave is a fraction of the dialog, not of the scope.
                response = response with { NextStep = FromCloseup(planned, closeup, observation.Screen.Area) };
            }
        }
        catch (VisionModelException ex) when (!work.IsCancellationRequested)
        {
            // A failed check is not a failed session: keep the step and let the user carry on or press Done.
            _trace.Record("verify-error", new { error = ex.Error.ToString(), message = ex.Message, modelMs = Ms(_clock.GetElapsedTime(started)) });
            ReturnToWaiting(observation, "the model could not be asked");
            Nudge?.Invoke(this, new GuidanceMessageEventArgs($"I couldn't check that just now ({ex.Message}) Press Done when you've finished this step."));
            return;
        }
        finally
        {
            _modelPhase = false;
        }

        _trace.Record("verify", new
        {
            outcome = WireEnum<VerifyOutcome>.ToWire(response.Outcome),
            explanation = response.Explanation,
            next = response.NextStep?.Instruction,
            modelMs = Ms(_clock.GetElapsedTime(started)),
        });

        switch (response.Outcome)
        {
            case VerifyOutcome.Verified:
                await AdvanceAsync(observation, response.Explanation, "model", work);
                break;
            case VerifyOutcome.OffRoute when response.NextStep is { } next:
                _notes.Add($"The user went a different way: {response.Explanation}");
                Rerouted?.Invoke(this, new ReroutedEventArgs(response.Explanation, RerouteReason.OffRoute));
                await HandleStepAsync(next, observation, work);
                break;
            case VerifyOutcome.ErrorDialog when response.NextStep is { } dialogStep:
                // Remember the step the dialog interrupted (the first one, if dialogs stack up).
                _interrupted ??= step;
                Rerouted?.Invoke(this, new ReroutedEventArgs(response.Explanation, RerouteReason.Dialog));
                await HandleStepAsync(dialogStep, observation, work);
                break;
            default:
                ReturnToWaiting(observation, "not yet");
                if (force)
                {
                    Nudge?.Invoke(this, new GuidanceMessageEventArgs(response.Explanation));
                }

                break;
        }
    }

    /// <summary>Done: one deterministic pass (for the transcript), then the next step from that same observation.</summary>
    private async Task DoneAsync(CancellationToken work)
    {
        TransitionTo(SessionState.Planning);
        var observation = await ObserveAsync(work);
        var report = CheckEvaluator.Evaluate(_step!.Expected.Checks, observation.Screen, _shownOn);
        TraceChecks(report, "user pressed Done");
        await AdvanceAsync(observation, report.AllPassed ? DoneText : null, "done", work);
    }

    /// <summary>
    /// The step is done: celebrate (when there is something to say), then plan the next step from
    /// <paramref name="observation"/>, or point at the step a dialog interrupted.
    /// </summary>
    private async Task AdvanceAsync(ScreenObservation observation, string? celebration, string how, CancellationToken work)
    {
        var step = _step!;
        _trace.Record("verified", new { how, instruction = step.Instruction });
        if (celebration is not null)
        {
            Celebrate?.Invoke(this, new GuidanceMessageEventArgs(string.IsNullOrWhiteSpace(celebration) ? DoneText : celebration));
        }

        if (_interrupted is { } resume)
        {
            _interrupted = null;
            _notes.Add($"A dialog came up and was handled (\"{step.Instruction}\").");
            await ResumeStepAsync(resume, observation, work);
            return;
        }

        _history.Add(StepLine("Done", step));
        _lastOutcome = null;
        await PlanFromAsync(observation, work);
    }

    /// <summary>Back to Waiting on the same step (the ring stays); later changes are compared with <paramref name="latest"/>.</summary>
    private void ReturnToWaiting(ScreenObservation? latest, string reason)
    {
        if (latest is not null)
        {
            SetBaseline(latest, shownOn: false);
        }

        _trace.Record("waiting", new { reason });
        TransitionTo(SessionState.Waiting);
    }

    /// <summary>
    /// The screen later observations are compared with. <paramref name="shownOn"/> also makes it the screen the step was
    /// shown on (what <c>window_appeared</c> compares with), which a not_yet does not change.
    /// </summary>
    private void SetBaseline(ScreenObservation observation, bool shownOn)
    {
        _baselinePrint = ScreenFingerprint.Of(observation.Screen);
        if (shownOn)
        {
            _shownOn = observation.Screen;
        }
    }

    private void TraceChecks(CheckReport report, string trigger) => _trace.Record("checks", new
    {
        trigger,
        allPassed = report.AllPassed,
        results = report.Results.Select(r => new { type = r.Check.Type, outcome = r.Outcome.ToString().ToLowerInvariant(), detail = r.Detail }),
    });

    /// <summary>Entering Waiting: start the quiet-time watch and fire triggers that arrived while the step was on its way.</summary>
    private void OnEnteredWaiting()
    {
        _watch ??= new CancellationTokenSource();
        RestartNudge();
        if (_pendingTriggers.Count > 0)
        {
            foreach (var trigger in _pendingTriggers)
            {
                Collect(trigger, pixels: false);
            }

            _pendingTriggers.Clear();
            ScheduleVerify();
        }
    }

    /// <summary>Stops the debounce and every other Waiting-time timer.</summary>
    private void CancelWatch()
    {
        CancelWatchTimers();
        _debounce?.Cancel();
        _debounce?.Dispose();
        _debounce = null;
        _watch?.Cancel();
        _watch?.Dispose();
        _watch = null;
    }

    private void ResetVerification()
    {
        _triggers.Clear();
        _pendingTriggers.Clear();
        _knownWindows.Clear();
        _pixelsChanged = false;
        _modelPhase = false;
        _modelVerifies = 0;
        _pixelVerifyUsed = false;
        _clarifyAsked = false;
        _dialog = 0;
        _interrupted = null;
        _baselinePrint = null;
        _shownOn = null;
        _target = null;
    }

    private static TargetTrack Track(TargetCandidate? match, PixelRect rect, IReadOnlyList<PixelRect> avoid, ScreenModel screen)
    {
        var window = match?.WindowId is { } id ? screen.Windows.FirstOrDefault(w => w.Id == id) : null;
        window ??= screen.Windows.OrderBy(w => w.Z).FirstOrDefault(w => w.Rect.Contains(rect));
        return new TargetTrack(
            match?.ElementId is { Length: > 0 } element ? new ElementRef(element) : null,
            window?.Hwnd ?? 0,
            window?.Rect ?? default,
            rect,
            avoid,
            match?.Label ?? "the target");
    }

    /// <summary>What the pet points at, enough to find it again without a scan.</summary>
    /// <param name="Element">The element's stable id, when it is a UI Automation element.</param>
    /// <param name="Window">The top-level window it lives in (zero when unknown).</param>
    /// <param name="WindowRect">That window's frame when last seen.</param>
    /// <param name="Rect">The target rectangle when last seen.</param>
    /// <param name="Avoid">Likely-next controls not to cover.</param>
    /// <param name="Label">What it is called on screen.</param>
    private sealed record TargetTrack(ElementRef? Element, nint Window, PixelRect WindowRect, PixelRect Rect, IReadOnlyList<PixelRect> Avoid, string Label);
}
