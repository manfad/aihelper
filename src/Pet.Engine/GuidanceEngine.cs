using System.Globalization;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Engine.Targeting;
using Pet.Engine.Verification;

namespace Pet.Engine;

/// <summary>
/// The guidance state machine (plan section 5.1): Ask → Planning (observe, one model call) → Locating (resolve, at most
/// one rescan) → Moving (pet travels) → Waiting (step shown, local sensors only) → Verifying (a short burst of
/// observations and deterministic checks, then at most one model call) → the next step, a new route, or back to Waiting.
/// Clarifying waits for an answer; Confused explains what went wrong; Paused tears everything down. Proposing and Acting
/// (M7) offer the step's action in an approval card and run it once the user approves it (see GuidanceEngine.Actions.cs).
/// <para>
/// It knows no WPF, Win32, SDK or perception types: it talks to <see cref="GuidanceServices"/>. It holds the capture gate
/// open for the model only in Planning, Locating and Verifying, for local use only in Waiting, and closed otherwise; the
/// screen events run while the session runs, change detection only in Waiting. One model call is in flight at a time; a
/// newer command or trigger cancels the older work, and every await is followed by a supersession check.
/// </para>
/// <para>
/// All work runs on the <see cref="SynchronizationContext"/> the shell supplies (its UI thread): commands called from
/// elsewhere are posted there, awaits resume there, and every event is raised there.
/// </para>
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>The gate destination while Waiting: samples and lookups that never leave the device.</summary>
    public const string WatchDestination = "Local (watching)";

    /// <summary>The engine's own words for a verified step when the model gave none (the shell may say it in its own words).</summary>
    public const string DoneText = "Nice, that's done.";

    /// <summary>The engine's own words for a finished task when the model gave none.</summary>
    public const string AllDoneText = "All done!";

    private readonly GuidanceServices _services;
    private readonly SynchronizationContext _context;
    private readonly IScreenEvents _events;
    private readonly ISessionTrace _trace;
    private readonly TimeProvider _clock;
    private readonly List<string> _history = [];
    private readonly List<string> _notes = [];
    private CancellationTokenSource? _work;
    private string _task = string.Empty;
    private string? _lastOutcome;
    private StepResponse? _step;
    private StepReadyEventArgs? _ready;
    private ClarificationEventArgs? _question;
    private IReadOnlyList<TargetCandidate>? _candidates;
    private ScreenObservation? _lastObservation;
    private string? _confusion;
    private SessionState _resumeTo;
    private GateMode _gateMode;
    private bool _eventsStarted;
    private bool _privacyStarted;

    /// <summary>Creates the engine.</summary>
    /// <param name="services">Model, observer, resolver, mover, capture gate, screen events, transcript and clock.</param>
    /// <param name="context">The shell's UI context; all engine work and events happen there.</param>
    public GuidanceEngine(GuidanceServices services, SynchronizationContext context)
    {
        _services = services;
        _context = context;
        _events = services.Events ?? NoScreenEvents.Instance;
        _trace = services.Trace ?? NoSessionTrace.Instance;
        _clock = services.Clock ?? TimeProvider.System;
        SubscribeToScreenEvents();
        SubscribeToPrivacy();
    }

    private enum GateMode
    {
        Closed,
        Model,
        Local,
    }

    /// <summary>Current session state.</summary>
    public SessionState State { get; private set; } = SessionState.Idle;

    /// <summary>The provider in use (name, cloud or local, setup problem).</summary>
    public IVisionModel Model => _services.Model;

    /// <summary>Where frames go during a session, for the indicator: "Cloud (Anthropic)" or "Local (Replay)".</summary>
    public string Destination => _services.Model.DestinationLabel();

    /// <summary>The task of the current session (empty when idle).</summary>
    public string Task => _task;

    /// <summary>The step currently shown or being located, if any.</summary>
    public StepResponse? CurrentStep => _step;

    /// <summary>Raised after every state transition.</summary>
    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    /// <summary>
    /// Raised in Waiting: the pet is beside the target and the step can be shown (again when the target moved). Also raised
    /// on entering Proposing, just before <see cref="ActionProposed"/>, so the step is on the card beside the approval.
    /// </summary>
    public event EventHandler<StepReadyEventArgs>? StepReady;

    /// <summary>Raised in Clarifying.</summary>
    public event EventHandler<ClarificationEventArgs>? ClarificationNeeded;

    /// <summary>Raised when the model reports the task complete (the session is then Idle).</summary>
    public event EventHandler<GuidanceMessageEventArgs>? TaskComplete;

    /// <summary>Raised in Confused, and when a task cannot start (for example the provider is not set up).</summary>
    public event EventHandler<GuidanceMessageEventArgs>? Confused;

    /// <summary>Raised when a step was verified ("Nice, that's done"); the next step is being planned.</summary>
    public event EventHandler<GuidanceMessageEventArgs>? Celebrate;

    /// <summary>
    /// Raised when the plan changes course without the user asking: they went a different way, a dialog needs handling,
    /// or the target vanished. The message explains; a new step follows.
    /// </summary>
    public event EventHandler<ReroutedEventArgs>? Rerouted;

    /// <summary>Raised in Waiting when nothing happened for a while, or when a check could not be made; the step stays.</summary>
    public event EventHandler<GuidanceMessageEventArgs>? Nudge;

    /// <summary>Starts a new session for <paramref name="task"/>, replacing any current one. Blank text is ignored.</summary>
    /// <returns>True when the request was accepted.</returns>
    public bool Ask(string task)
    {
        if (string.IsNullOrWhiteSpace(task))
        {
            return false;
        }

        Run(() =>
        {
            if (_services.Model.SetupProblem is { } problem)
            {
                // Nothing is captured for a provider that cannot answer.
                Confused?.Invoke(this, new GuidanceMessageEventArgs(problem));
                return;
            }

            Reset();
            _task = task.Trim();
            _trace.Begin(_task);
            _trace.Record("session", new { task = _task, provider = Destination });
            StartPlanning();
        });
        return true;
    }

    /// <summary>
    /// The user says the step is done (manual override): any burst or model check is cancelled, one observation is
    /// checked deterministically for the transcript, and the next step is planned from that same observation.
    /// </summary>
    public void Done() => Run(() =>
    {
        if (_step is null || State is not (SessionState.Waiting or SessionState.Moving or SessionState.Verifying))
        {
            return;
        }

        _trace.Record("user", new { action = "done" });
        var work = NewWork();
        _ = GuardAsync(() => DoneAsync(work), work);
    });

    /// <summary>The user skipped the step: remember that and plan the next one (or return to the step a dialog interrupted).</summary>
    public void Skip() => Run(() =>
    {
        if (_step is not { } step || State is not (SessionState.Waiting or SessionState.Moving or SessionState.Verifying))
        {
            return;
        }

        _trace.Record("user", new { action = "skip" });
        var work = NewWork();
        if (_interrupted is { } resume)
        {
            _interrupted = null;
            _notes.Add($"The user skipped the dialog step \"{step.Instruction}\".");
            _ = GuardAsync(() => ResumeStepAsync(resume, null, work), work);
            return;
        }

        _history.Add(StepLine("Skipped", step));
        _lastOutcome = null;
        _ = PlanFromAsync(null, work);
    });

    /// <summary>The user wants the previous step: re-plan with that note.</summary>
    public void Back() => Run(() =>
    {
        if (!State.IsRunning() || State == SessionState.Acting)
        {
            return;
        }

        _trace.Record("user", new { action = "back" });
        if (_history.Count > 0)
        {
            _history.RemoveAt(_history.Count - 1);
        }

        _lastOutcome = "The user wants to go back to the previous step. Give the step before the last one, from what is on screen now.";
        StartPlanning();
    });

    /// <summary>The user cannot find the target: re-plan with their note as the last outcome.</summary>
    /// <param name="note">What the user said, if anything.</param>
    public void NotThere(string? note) => Run(() =>
    {
        if (!State.IsRunning() || State == SessionState.Acting)
        {
            return;
        }

        _trace.Record("user", new { action = "not_there", note = !string.IsNullOrWhiteSpace(note) });
        var instruction = _step?.Instruction is { Length: > 0 } text ? $" (\"{text}\")" : string.Empty;
        _lastOutcome = $"The user could not find the target of the last step{instruction}."
            + (string.IsNullOrWhiteSpace(note) ? string.Empty : $" They said: {note.Trim()}");
        StartPlanning();
    });

    /// <summary>
    /// Answers the pending question. A chip naming one of the resolver's candidates points at it directly; any other
    /// answer is added to the context and the step is planned again. In Confused, the text is taken as a note. While the
    /// user works on a step (Waiting or Verifying), the text is what they say about it: the step is verified with the
    /// model, their words being the trigger.
    /// </summary>
    public void Answer(string text) => Run(() =>
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var answer = text.Trim();
        switch (State)
        {
            case SessionState.Clarifying:
                if (_candidates?.FirstOrDefault(c => string.Equals(c.Label, answer, StringComparison.OrdinalIgnoreCase)) is { } chosen
                    && _step is { } step
                    && _lastObservation is { } observation)
                {
                    _candidates = null;
                    var work = NewWork();
                    _ = GuardAsync(() => ArriveAsync(step, chosen, chosen.Rect, [], observation, work), work);
                    return;
                }

                _notes.Add($"Asked \"{_scopeAsk?.Question ?? _question?.Question}\"; the user answered: {answer}");
                _scopeAsk = null;
                StartPlanning();
                break;
            case SessionState.Confused:
                _awaitingRestore = 0;
                _awaitingScreen = null;
                _lastOutcome = $"The user says: {answer}";
                StartPlanning();
                break;
            case SessionState.Waiting or SessionState.Verifying when _step is not null:
                _triggers.Add($"the user said: \"{answer}\"");
                StartVerifying(force: true);
                break;
        }
    });

    /// <summary>
    /// Pauses a live session: work is cancelled, the gate closes, sensors stop, and Resume returns to the interrupted
    /// state (a verification in progress resumes as Waiting on the same step).
    /// </summary>
    public void Pause() => Run(() =>
    {
        if (!State.IsRunning())
        {
            return;
        }

        _resumeTo = ResumeStateFor(State);
        CancelWork();
        TransitionTo(SessionState.Paused);
    });

    /// <summary>
    /// Resumes a paused session: a shown step or question is shown again; interrupted work is planned again. Resuming a
    /// step checks it once, in case the user did it while the pet was paused.
    /// </summary>
    public void Resume() => Run(() =>
    {
        if (State != SessionState.Paused)
        {
            return;
        }

        switch (_resumeTo)
        {
            case SessionState.Waiting when _ready is { } ready:
                TransitionTo(SessionState.Waiting);
                StepReady?.Invoke(this, ready);
                OnTrigger("resumed after a pause");
                break;
            case SessionState.Clarifying when _scopeAsk is { } scopeAsk:
                TransitionTo(SessionState.Clarifying);
                ScopeQuestion?.Invoke(this, new ScopeQuestionEventArgs(scopeAsk.Question));
                break;
            case SessionState.Clarifying when _question is { } question:
                TransitionTo(SessionState.Clarifying);
                ClarificationNeeded?.Invoke(this, question);
                break;
            case SessionState.Confused:
                EnterConfused(_confusion ?? "Something went wrong.");
                break;
            case SessionState.Proposing when _offer is { Plan: not null }:
                TryResumeProposing();
                break;
            default:
                StartPlanning();
                break;
        }
    });

    /// <summary>Ends the session from any state.</summary>
    public void Stop() => Run(() =>
    {
        Reset();
        TransitionTo(SessionState.Idle);
    });

    private void StartPlanning()
    {
        var work = NewWork();
        _ = PlanFromAsync(null, work);
    }

    /// <summary>One step: observe (or reuse <paramref name="reuse"/>), ask the model, then resolve and move.</summary>
    private Task PlanFromAsync(ScreenObservation? reuse, CancellationToken work) => GuardAsync(
        async () =>
        {
            DiscardOffer();
            _ready = null;
            _question = null;
            _scopeAsk = null;
            _candidates = null;
            _interrupted = null;
            TransitionTo(SessionState.Planning);
            var observation = reuse ?? await ObserveAsync(work);
            var started = _clock.GetTimestamp();
            var step = await _services.Model.PlanNextStepAsync(BuildRequest(observation), work);
            work.ThrowIfCancellationRequested();
            _trace.Record("plan", new
            {
                status = WireEnum<StepStatus>.ToWire(step.Status),
                instruction = step.Instruction,
                checks = step.Expected.Checks.Count,
                modelMs = Ms(_clock.GetElapsedTime(started)),
            });
            await HandleStepAsync(step, observation, work);
        },
        work);

    /// <summary>
    /// What to do with a step from the model (planned, or the next step of an off-route or dialog verdict): finish, explain,
    /// ask, or Locating (at most one rescan) → Moving → Waiting.
    /// </summary>
    private async Task HandleStepAsync(StepResponse step, ScreenObservation observation, CancellationToken work)
    {
        _step = step;
        _modelVerifies = 0;
        _pixelVerifyUsed = false;
        _clarifyAsked = false;

        // Triggers about the previous step are spent; events after the last observation wait in the pending list.
        _triggers.Clear();
        _pixelsChanged = false;

        // The model has seen what became of the previous step's action; this step starts without one.
        _actionOutcome = null;
        switch (step.Status)
        {
            case StepStatus.Complete:
                Finish(step);
                return;
            case StepStatus.CannotHelp:
                EnterConfused(step.Instruction);
                return;
            case StepStatus.Clarify:
                EnterClarifying(step.Question ?? step.Instruction, step.Options, candidates: null);
                return;
        }

        // An action proposal is offered only when it may be (actions on, the policy agrees); otherwise this is a manual step.
        step = PrepareOffer(step);
        _step = step;

        TransitionTo(SessionState.Locating);
        var (resolution, located) = await ResolveAsync(step, observation, work);
        switch (resolution)
        {
            case TargetResolution.Found found:
                await ArriveAsync(step, found.Match, found.Rect, found.LikelyNext, located, work);
                break;
            case TargetResolution.NoTarget:
                await ArriveAsync(step, null, null, [], located, work);
                break;
            case TargetResolution.Ambiguous ambiguous:
                await ClarifyAsync(step, ambiguous, located, work);
                break;
            case TargetResolution.Missing missing:
                if (!TryAskAboutMissing(missing, located.Screen))
                {
                    EnterConfused(missing.Reason);
                }

                break;
            default:
                EnterConfused("The control I meant is not on screen any more.");
                break;
        }
    }

    /// <summary>
    /// Points at an earlier step again without a model call (after a dialog was handled, a window was restored, or the
    /// target vanished): Locating against <paramref name="observation"/> (or a fresh one, plus at most one rescan); if the
    /// target cannot be found, the next step is planned from that screen with a note saying so.
    /// </summary>
    private async Task ResumeStepAsync(StepResponse step, ScreenObservation? observation, CancellationToken work)
    {
        _step = step;
        TransitionTo(SessionState.Locating);
        var (resolution, located) = await ResolveAsync(step, observation ?? await ObserveAsync(work), work);
        _trace.Record("resume", new { instruction = step.Instruction, resolution = resolution.GetType().Name });
        switch (resolution)
        {
            case TargetResolution.Found found:
                await ArriveAsync(step, found.Match, found.Rect, found.LikelyNext, located, work);
                break;
            case TargetResolution.NoTarget:
                await ArriveAsync(step, null, null, [], located, work);
                break;
            default:
                _lastOutcome = $"Going back to the step \"{step.Instruction}\", its target is no longer on screen.";
                await PlanFromAsync(located, work);
                break;
        }
    }

    /// <summary>Resolves the step's target, observing once more when the model named an element that is not in the model.</summary>
    private async Task<(TargetResolution Resolution, ScreenObservation Observation)> ResolveAsync(
        StepResponse step, ScreenObservation observation, CancellationToken work)
    {
        var resolution = _services.Resolver.Resolve(step.Target, observation.Screen, afterRescan: false);
        if (resolution is TargetResolution.NeedsRescan)
        {
            // The model named an element that is not in this model: look once more (plan section 5.2).
            observation = await ObserveAsync(work);
            resolution = _services.Resolver.Resolve(step.Target, observation.Screen, afterRescan: true);
        }

        return (resolution, observation);
    }

    private async Task<ScreenObservation> ObserveAsync(CancellationToken work)
    {
        if (!State.AllowsCapture())
        {
            // Belt and braces: full observations (which may go to the model) only in Planning, Locating and Verifying.
            throw new ScreenObservationException("Watching the screen was stopped.");
        }

        using var permit = _services.Gate.TryAcquire() ?? throw new ScreenObservationException("Watching the screen was stopped.");
        var observation = await _services.Observer.ObserveAsync(permit, work);
        work.ThrowIfCancellationRequested();

        // A focused password field pauses the session before this frame can reach the model (plan section 7).
        ThrowIfPasswordFocused(observation.Screen);
        _lastObservation = observation;

        // Only what happens after this look can be the user acting on the step about to be shown.
        _pendingTriggers.Clear();
        _knownWindows.UnionWith(observation.Screen.Windows.Select(w => w.Hwnd));
        return observation;
    }

    private PlanRequest BuildRequest(ScreenObservation observation)
    {
        var notes = _notes.Concat(_lastOutcome is null ? [] : [_lastOutcome]).ToList();
        var actions = _services.Actions?.Invoke().Settings;
        return new PlanRequest
        {
            Task = _task,
            History = [.. _history],
            Screen = observation.Screen,
            Image = observation.Image,
            ScopeLabel = observation.Screen.Scope.Label,
            Locale = Locale,
            LastOutcome = notes.Count == 0 ? null : string.Join(' ', notes),
            ActionsEnabled = actions?.ActionsEnabled == true,
            UiInvokeEnabled = actions is { ActionsEnabled: true, AllowUiInvoke: true },
            ActionOutcome = _actionOutcome,
        };
    }

    private static string Locale => CultureInfo.CurrentUICulture.Name is { Length: > 0 } locale ? locale : "en-US";

    /// <summary>
    /// Moving (pet travels, no capture) → Waiting, then raises <see cref="StepReady"/>. <paramref name="observation"/> is
    /// the screen the step was located on: the baseline verification compares against.
    /// </summary>
    private async Task ArriveAsync(
        StepResponse step,
        TargetCandidate? match,
        PixelRect? target,
        IReadOnlyList<PixelRect> avoid,
        ScreenObservation observation,
        CancellationToken work)
    {
        TransitionTo(SessionState.Moving);
        if (target is { } rect)
        {
            await _services.Mover.MoveBesideAsync(rect, avoid, observation.Density is { } density ? density.Density : null, work);
            work.ThrowIfCancellationRequested();
        }

        _step = step;
        SetBaseline(observation, shownOn: true);
        _target = target is { } pointed ? Track(match, pointed, avoid, observation.Screen) : null;
        _scrollHint = false;
        _nudged = false;
        _ready = new StepReadyEventArgs(step, target, avoid);
        _trace.Record("step", new
        {
            instruction = step.Instruction,
            action = WireEnum<StepAction>.ToWire(step.Action),
            target,
            element = match?.ElementId,
            window = _target is { } track ? HwndText(track.Window) : null,
            checks = step.Expected.Checks.Select(c => c.Type),
            dialog = _interrupted is not null,
        });
        if (TakeOffer(step) is { } offer)
        {
            // The step comes with an action the pet may perform: the approval card, beside the step.
            Propose(offer, _ready, raiseStep: true);
            NoticeElevation(observation.Screen, _target?.Window ?? 0);
            return;
        }

        TransitionTo(SessionState.Waiting);
        StepReady?.Invoke(this, _ready);
        NoticeElevation(observation.Screen, _target?.Window ?? 0);
    }

    private void Finish(StepResponse step)
    {
        var message = string.IsNullOrWhiteSpace(step.Instruction) ? AllDoneText : step.Instruction;
        _trace.Record("complete", new { message });
        Reset();
        TransitionTo(SessionState.Idle);
        TaskComplete?.Invoke(this, new GuidanceMessageEventArgs(message));
    }

    private void EnterConfused(string reason)
    {
        _confusion = reason;
        _trace.Record("confused", new { reason });
        TransitionTo(SessionState.Confused);
        Confused?.Invoke(this, new GuidanceMessageEventArgs(reason));
    }

    private void EnterClarifying(string question, IReadOnlyList<string> options, IReadOnlyList<TargetCandidate>? candidates)
    {
        _candidates = candidates;
        _question = new ClarificationEventArgs(question, options);
        _trace.Record("clarify", new { question, options });
        TransitionTo(SessionState.Clarifying);
        ClarificationNeeded?.Invoke(this, _question);
    }

    /// <summary>Runs <paramref name="body"/>; cancellation by a newer command is silent, any other failure is Confused.</summary>
    private async Task GuardAsync(Func<Task> body, CancellationToken work)
    {
        try
        {
            await body();
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
            // Superseded by a newer command, paused or stopped: that command owns the state now.
        }
        catch (ScreenUnavailableException ex) when (!work.IsCancellationRequested)
        {
            AwaitScreen(ex);
        }
        catch (PrivacyPauseException ex) when (!work.IsCancellationRequested)
        {
            AutoPause(ex.Reason);
        }
        catch (Exception ex)
        {
            if (!work.IsCancellationRequested)
            {
                EnterConfused(Describe(ex));
            }
        }
    }

    /// <summary>Cancels the current work and returns the token of a fresh unit of work.</summary>
    private CancellationToken NewWork()
    {
        CancelWork();
        _work = new CancellationTokenSource();
        return _work.Token;
    }

    private void CancelWork()
    {
        if (_work is null)
        {
            return;
        }

        _work.Cancel();
        _work.Dispose();
        _work = null;
    }

    private void Reset()
    {
        CancelWork();
        CancelWatch();
        _task = string.Empty;
        _history.Clear();
        _notes.Clear();
        _lastOutcome = null;
        _step = null;
        _ready = null;
        _question = null;
        _candidates = null;
        _confusion = null;
        _lastObservation = null;
        ResetVerification();
        ResetWatching();
        ResetResilience();
        ResetScope();
        ResetActions();
    }

    /// <summary>
    /// Changes state and keeps the gate and the sensors in step: the gate open for the model in Planning, Locating and
    /// Verifying, open for local use in Waiting, closed otherwise; screen events while running; change detection in Waiting.
    /// </summary>
    private void TransitionTo(SessionState next)
    {
        if (next == State)
        {
            return;
        }

        var previous = State;
        State = next;
        SyncGate(next);
        SyncSensors(next);
        if (next is not (SessionState.Waiting or SessionState.Verifying))
        {
            CancelWatch();
        }

        _trace.Record("state", new { from = previous.ToString(), to = next.ToString() });
        StateChanged?.Invoke(this, new SessionStateChangedEventArgs(previous, next));
        if (next == SessionState.Waiting)
        {
            OnEnteredWaiting();
        }
    }

    private void SyncGate(SessionState state)
    {
        var mode = state.AllowsCapture() ? GateMode.Model : state.WatchesLocally() ? GateMode.Local : GateMode.Closed;
        if (mode == _gateMode)
        {
            return;
        }

        if (_gateMode != GateMode.Closed)
        {
            // Revokes every permit of the previous mode: nothing taken for local use can reach the model, and back.
            _services.Gate.CloseSession();
        }

        if (mode == GateMode.Model)
        {
            _services.Gate.OpenSession(Destination);
        }
        else if (mode == GateMode.Local)
        {
            _services.Gate.OpenSession(WatchDestination);
        }

        _gateMode = mode;
    }

    private void SyncSensors(SessionState state)
    {
        SyncPrivacy(state.IsRunning());
        if (!state.IsRunning())
        {
            if (_eventsStarted)
            {
                _events.Stop();
                _eventsStarted = false;
            }

            return;
        }

        if (!_eventsStarted)
        {
            _events.Start();
            _eventsStarted = true;
        }

        _events.SetChangeDetection(state == SessionState.Waiting && !_nudged);
    }

    private static string Describe(Exception ex) => ex switch
    {
        VisionModelException or ScreenObservationException => ex.Message,
        TimeoutException => "Reading the screen took too long. An app may be hung.",
        OperationCanceledException => "Watching the screen was stopped.",
        _ => $"Something went wrong: {ex.Message}",
    };

    private static long Ms(TimeSpan elapsed) => (long)Math.Round(elapsed.TotalMilliseconds);

    private static string HwndText(nint hwnd) => HwndJsonConverter.Format(hwnd);

    /// <summary>Runs <paramref name="action"/> on the engine's context (inline when already there).</summary>
    private void Run(Action action)
    {
        if (SynchronizationContext.Current == _context)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }
}
