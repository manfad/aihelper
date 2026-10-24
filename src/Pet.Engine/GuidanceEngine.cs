using System.Globalization;
using Pet.Common.Geometry;
using Pet.Common.Reasoning;
using Pet.Engine.Targeting;

namespace Pet.Engine;

/// <summary>
/// The guidance state machine (plan section 5.1) up to Waiting: Ask → Planning (observe, one model call) → Locating
/// (resolve, at most one rescan) → Moving (pet travels) → Waiting (step shown). Done / Skip / Back / "It's not there"
/// plan again from a fresh observation; Clarifying waits for an answer; Confused explains what went wrong.
/// <para>
/// It knows no WPF, Win32, SDK or perception types: it talks to <see cref="GuidanceServices"/>. It opens the capture
/// gate only in Planning and Locating and closes the session's hold on it in every other state. One model call is in
/// flight at a time; a newer command cancels the older work.
/// </para>
/// <para>
/// All work runs on the <see cref="SynchronizationContext"/> the shell supplies (its UI thread): commands called from
/// elsewhere are posted there, awaits resume there, and every event is raised there.
/// </para>
/// </summary>
public sealed class GuidanceEngine
{
    private readonly GuidanceServices _services;
    private readonly SynchronizationContext _context;
    private readonly List<string> _history = [];
    private readonly List<string> _answers = [];
    private CancellationTokenSource? _work;
    private string _task = string.Empty;
    private string? _lastOutcome;
    private StepResponse? _step;
    private StepReadyEventArgs? _ready;
    private ClarificationEventArgs? _question;
    private IReadOnlyList<TargetCandidate>? _candidates;
    private string? _confusion;
    private SessionState _resumeTo;

    /// <summary>Creates the engine.</summary>
    /// <param name="services">Model, observer, resolver, mover and capture gate.</param>
    /// <param name="context">The shell's UI context; all engine work and events happen there.</param>
    public GuidanceEngine(GuidanceServices services, SynchronizationContext context)
    {
        _services = services;
        _context = context;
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

    /// <summary>Raised in Waiting: the pet is beside the target and the step can be shown.</summary>
    public event EventHandler<StepReadyEventArgs>? StepReady;

    /// <summary>Raised in Clarifying.</summary>
    public event EventHandler<ClarificationEventArgs>? ClarificationNeeded;

    /// <summary>Raised when the model reports the task complete (the session is then Idle).</summary>
    public event EventHandler<GuidanceMessageEventArgs>? TaskComplete;

    /// <summary>Raised in Confused, and when a task cannot start (for example the provider is not set up).</summary>
    public event EventHandler<GuidanceMessageEventArgs>? Confused;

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
            StartPlanning();
        });
        return true;
    }

    /// <summary>The user did the step: remember it and plan the next one from a fresh observation.</summary>
    public void Done() => Run(() => Advance("Done"));

    /// <summary>The user skipped the step: remember that and plan the next one.</summary>
    public void Skip() => Run(() => Advance("Skipped"));

    /// <summary>The user wants the previous step (M2: re-plan with that note).</summary>
    public void Back() => Run(() =>
    {
        if (!State.IsRunning())
        {
            return;
        }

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
        if (!State.IsRunning())
        {
            return;
        }

        var instruction = _step?.Instruction is { Length: > 0 } text ? $" (\"{text}\")" : string.Empty;
        _lastOutcome = $"The user could not find the target of the last step{instruction}."
            + (string.IsNullOrWhiteSpace(note) ? string.Empty : $" They said: {note.Trim()}");
        StartPlanning();
    });

    /// <summary>
    /// Answers the pending question. A chip naming one of the resolver's candidates points at it directly; any other
    /// answer is added to the context and the step is planned again. In Confused, the text is taken as a note.
    /// </summary>
    public void Answer(string text) => Run(() =>
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var answer = text.Trim();
        if (State == SessionState.Clarifying)
        {
            if (_candidates?.FirstOrDefault(c => string.Equals(c.Label, answer, StringComparison.OrdinalIgnoreCase)) is { } chosen && _step is { } step)
            {
                _candidates = null;
                var work = NewWork();
                _ = ArriveAsync(step, chosen.Rect, [], work);
                return;
            }

            _answers.Add($"Asked \"{_question?.Question}\"; the user answered: {answer}");
            StartPlanning();
        }
        else if (State == SessionState.Confused)
        {
            _lastOutcome = $"The user says: {answer}";
            StartPlanning();
        }
    });

    /// <summary>Pauses a live session: work is cancelled, capture stops, Resume returns to the interrupted state.</summary>
    public void Pause() => Run(() =>
    {
        if (!State.IsRunning())
        {
            return;
        }

        _resumeTo = State;
        CancelWork();
        TransitionTo(SessionState.Paused);
    });

    /// <summary>Resumes a paused session: a shown step or question is shown again; interrupted work is planned again.</summary>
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
                break;
            case SessionState.Clarifying when _question is { } question:
                TransitionTo(SessionState.Clarifying);
                ClarificationNeeded?.Invoke(this, question);
                break;
            case SessionState.Confused:
                EnterConfused(_confusion ?? "Something went wrong.");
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

    private void Advance(string verb)
    {
        if (_step is null || State is not (SessionState.Waiting or SessionState.Moving))
        {
            return;
        }

        _history.Add($"{verb}: {_step.Instruction}");
        _lastOutcome = null;
        StartPlanning();
    }

    private void StartPlanning()
    {
        var work = NewWork();
        _ready = null;
        _question = null;
        _candidates = null;
        TransitionTo(SessionState.Planning);
        _ = PlanAsync(work);
    }

    /// <summary>One step: observe, ask the model, resolve, move. Every await is followed by a supersession check.</summary>
    private async Task PlanAsync(CancellationToken work)
    {
        try
        {
            var observation = await ObserveAsync(work);
            var step = await _services.Model.PlanNextStepAsync(BuildRequest(observation), work);
            work.ThrowIfCancellationRequested();
            _step = step;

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

            TransitionTo(SessionState.Locating);
            var resolution = _services.Resolver.Resolve(step.Target, observation.Screen, afterRescan: false);
            if (resolution is TargetResolution.NeedsRescan)
            {
                // The model named an element that is not in this model: look once more (plan section 5.2).
                observation = await ObserveAsync(work);
                resolution = _services.Resolver.Resolve(step.Target, observation.Screen, afterRescan: true);
            }

            switch (resolution)
            {
                case TargetResolution.Found found:
                    await ArriveAsync(step, found.Rect, found.LikelyNext, work);
                    break;
                case TargetResolution.NoTarget:
                    await ArriveAsync(step, null, [], work);
                    break;
                case TargetResolution.Ambiguous ambiguous:
                    EnterClarifying(ambiguous.Question, [.. ambiguous.Candidates.Select(c => c.Label)], ambiguous.Candidates);
                    break;
                case TargetResolution.Missing missing:
                    EnterConfused(missing.Reason);
                    break;
                default:
                    EnterConfused("The control I meant is not on screen any more.");
                    break;
            }
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
            // Superseded by a newer command, paused or stopped: that command owns the state now.
        }
        catch (Exception ex)
        {
            if (!work.IsCancellationRequested)
            {
                EnterConfused(Describe(ex));
            }
        }
    }

    private async Task<ScreenObservation> ObserveAsync(CancellationToken work)
    {
        using var permit = _services.Gate.TryAcquire() ?? throw new ScreenObservationException("Watching the screen was stopped.");
        var observation = await _services.Observer.ObserveAsync(permit, work);
        work.ThrowIfCancellationRequested();
        return observation;
    }

    private PlanRequest BuildRequest(ScreenObservation observation)
    {
        var notes = _answers.Concat(_lastOutcome is null ? [] : [_lastOutcome]).ToList();
        return new PlanRequest
        {
            Task = _task,
            History = [.. _history],
            Screen = observation.Screen,
            Image = observation.Image,
            ScopeLabel = observation.Screen.Scope.Label,
            Locale = CultureInfo.CurrentUICulture.Name is { Length: > 0 } locale ? locale : "en-US",
            LastOutcome = notes.Count == 0 ? null : string.Join(' ', notes),
        };
    }

    /// <summary>Moving (pet travels, no capture) → Waiting, then raises <see cref="StepReady"/>.</summary>
    private async Task ArriveAsync(StepResponse step, PixelRect? target, IReadOnlyList<PixelRect> avoid, CancellationToken work)
    {
        try
        {
            TransitionTo(SessionState.Moving);
            if (target is { } rect)
            {
                await _services.Mover.MoveBesideAsync(rect, avoid, work);
                work.ThrowIfCancellationRequested();
            }

            _step = step;
            _ready = new StepReadyEventArgs(step, target, avoid);
            TransitionTo(SessionState.Waiting);
            StepReady?.Invoke(this, _ready);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!work.IsCancellationRequested)
            {
                EnterConfused(Describe(ex));
            }
        }
    }

    private void Finish(StepResponse step)
    {
        var message = string.IsNullOrWhiteSpace(step.Instruction) ? "All done!" : step.Instruction;
        Reset();
        TransitionTo(SessionState.Idle);
        TaskComplete?.Invoke(this, new GuidanceMessageEventArgs(message));
    }

    private void EnterConfused(string reason)
    {
        _confusion = reason;
        TransitionTo(SessionState.Confused);
        Confused?.Invoke(this, new GuidanceMessageEventArgs(reason));
    }

    private void EnterClarifying(string question, IReadOnlyList<string> options, IReadOnlyList<TargetCandidate>? candidates)
    {
        _candidates = candidates;
        _question = new ClarificationEventArgs(question, options);
        TransitionTo(SessionState.Clarifying);
        ClarificationNeeded?.Invoke(this, _question);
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
        _task = string.Empty;
        _history.Clear();
        _answers.Clear();
        _lastOutcome = null;
        _step = null;
        _ready = null;
        _question = null;
        _candidates = null;
        _confusion = null;
    }

    /// <summary>Changes state and keeps the capture gate in step: open only in Planning and Locating.</summary>
    private void TransitionTo(SessionState next)
    {
        if (next == State)
        {
            return;
        }

        var previous = State;
        State = next;
        if (next.AllowsCapture() && !previous.AllowsCapture())
        {
            _services.Gate.OpenSession(Destination);
        }
        else if (!next.AllowsCapture() && previous.AllowsCapture())
        {
            _services.Gate.CloseSession();
        }

        StateChanged?.Invoke(this, new SessionStateChangedEventArgs(previous, next));
    }

    private static string Describe(Exception ex) => ex switch
    {
        VisionModelException or ScreenObservationException => ex.Message,
        TimeoutException => "Reading the screen took too long. An app may be hung.",
        OperationCanceledException => "Watching the screen was stopped.",
        _ => $"Something went wrong: {ex.Message}",
    };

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
