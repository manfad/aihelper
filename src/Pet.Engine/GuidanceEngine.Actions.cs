using Pet.Common.Actions;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Privacy;

namespace Pet.Engine;

/// <summary>
/// Pet-performed actions (M7, plan section 5.6): Proposing and Acting. A step may carry a proposal; the engine only ever
/// offers it, and the text the user approves is the text that runs.
/// <list type="bullet">
/// <item>A step with a proposal: with actions off the proposal is dropped and the step is an ordinary manual step. Else
/// the policy decides: Blocked raises <see cref="ActionBlocked"/> and the manual step is shown; otherwise the pet moves
/// beside the target (if any), the runner plans it (an invoke gets the step's resolved element first; a plan with a
/// problem counts as blocked) and the engine enters Proposing with <see cref="ActionProposed"/>. "Do it for me" and Run
/// on a command snippet (<see cref="OfferAction"/>) take the same path from a shown manual step or an open card.</item>
/// <item><see cref="Approve()"/> re-checks the policy with the settings in force now, then Acting; <see cref="Approve(string)"/>
/// runs an edited command after the policy checked the edited text and its runner planned it again (decision Edited; a
/// refused edit keeps the card). <see cref="Deny"/> shows the manual step (Waiting) and records Denied.</item>
/// <item>Acting: the capture gate is closed, output lines arrive as <see cref="ActionOutput"/>, and the outcome becomes
/// <see cref="LastOutcome"/>, goes to the model with the next verify and plan calls, and joins the step's history line
/// when the step closes. Every decided proposal leaves one audit line (<see cref="IActionAudit"/>). Then the step is
/// verified with the model even when the screen looks unchanged (a read-only command changes nothing on screen).
/// <see cref="StopAction"/>, Pause and Stop cancel the runner; after StopAction (or a declined elevation prompt) the
/// manual step is shown again without a model call.</item>
/// <item>With "remember approvals" on, a command identical to one approved earlier in the session runs without the card,
/// unless it is elevated or high-risk.</item>
/// </list>
/// The engine knows <see cref="IActionRunner"/> through the one registry, never a concrete runner.
/// </summary>
public sealed partial class GuidanceEngine
{
    private const string ActionTrigger = "the pet ran the approved action";

    private readonly HashSet<string> _approvedThisSession = new(StringComparer.Ordinal);
    private ActionOffer? _offer;
    private CancellationTokenSource? _actionStop;
    private bool _actionStoppedByUser;
    private ActionOutcome? _actionOutcome;
    private int _session;

    /// <summary>Raised in Proposing: the approval card can be shown beside the step.</summary>
    public event EventHandler<ActionProposedEventArgs>? ActionProposed;

    /// <summary>Raised when the policy or the runner refuses a proposal; the step stays (or becomes) a manual step.</summary>
    public event EventHandler<ActionBlockedEventArgs>? ActionBlocked;

    /// <summary>Raised when an approved action starts (state Acting).</summary>
    public event EventHandler<ActionStartedEventArgs>? ActionStarted;

    /// <summary>Raised for each line of output of the running action.</summary>
    public event EventHandler<ActionOutputEventArgs>? ActionOutput;

    /// <summary>Raised when a proposal was decided: it ran (whatever the result) or the user declined it.</summary>
    public event EventHandler<ActionFinishedEventArgs>? ActionFinished;

    /// <summary>What became of the last decided proposal of this session, or null.</summary>
    public ActionOutcome? LastOutcome { get; private set; }

    /// <summary>
    /// The UI element the shown step points at, with its patterns, when it is a UI Automation element of the latest
    /// observation (for "Do it for me"); null otherwise.
    /// </summary>
    public UiElementInfo? TargetElement =>
        _target?.Element is { } id && _lastObservation is { } observation
            ? observation.Screen.Windows.SelectMany(w => w.Elements).FirstOrDefault(e => e.Id == id)
            : null;

    /// <summary>Runs the offered action exactly as shown.</summary>
    public void Approve() => Run(() => Decide(edited: null));

    /// <summary>Runs <paramref name="editedCommand"/> instead of the offered command, after the policy checked it again.</summary>
    /// <param name="editedCommand">The command line as the user edited it in the card.</param>
    public void Approve(string editedCommand) => Run(() => Decide(editedCommand ?? string.Empty));

    /// <summary>Declines the offered action: the step stays a manual step (Waiting) and the decision is recorded.</summary>
    /// <param name="note">What the user said, if anything (passed on to the model).</param>
    public void Deny(string? note) => Run(() =>
    {
        if (State != SessionState.Proposing || _offer is not { } offer)
        {
            return;
        }

        _offer = null;
        var outcome = new ActionOutcome { Kind = offer.Proposal.Kind, Command = offer.Proposal.Display, Decision = ActionDecision.Denied };
        if (!string.IsNullOrWhiteSpace(note))
        {
            _notes.Add($"The user declined the pet's offer to do a step for them and said: {note.Trim()}");
        }

        Conclude(offer, outcome);
        ShowManualStep("declined");
    });

    /// <summary>Stops the running action (its process tree is killed); the manual step is shown again.</summary>
    public void StopAction() => Run(() =>
    {
        if (State == SessionState.Acting && _actionStop is { } stop)
        {
            _actionStoppedByUser = true;
            stop.Cancel();
        }
    });

    /// <summary>
    /// The user asked the pet to do something for the shown step ("Do it for me", or Run on a command snippet): offers
    /// <paramref name="proposal"/> (built by the shell, for example with <see cref="ActionProposal.ForElement"/>) through
    /// the same policy, plan and card as a model's proposal. Works on a shown manual step (Waiting) and while a card is
    /// open (Proposing): the newer offer replaces the open one, which is recorded as declined. Ignored otherwise.
    /// </summary>
    /// <param name="proposal">What to offer.</param>
    /// <param name="source">Where the request came from, for the trace ("do it for me", "snippet").</param>
    public void OfferAction(ActionProposal proposal, string source) => Run(() =>
    {
        if (State is not (SessionState.Waiting or SessionState.Proposing) || _step is not { } step || _ready is not { } ready)
        {
            return;
        }

        CancelWork();
        if (Evaluate(proposal) is not { } verdict)
        {
            return;
        }

        DiscardOffer();
        if (Complete(step, proposal, verdict) is not { } offer)
        {
            if (State == SessionState.Proposing)
            {
                // The open offer is gone and nothing replaces it: the step is a manual step again.
                ShowManualStep("offer refused");
            }

            return;
        }

        _trace.Record("proposal", new { source, kind = WireEnum<ActionKind>.ToWire(proposal.Kind) });
        Propose(offer, ready, raiseStep: false);
    });

    /// <summary>
    /// A step from the model arrived: keeps its proposal only when it may be offered (actions on, policy not blocking),
    /// remembering it for <see cref="TakeOffer"/>; otherwise returns the step without it (the manual step).
    /// </summary>
    private StepResponse PrepareOffer(StepResponse step)
    {
        DiscardOffer();
        if (step.Proposal is not { } proposal)
        {
            return step;
        }

        if (_services.Actions?.Invoke() is not { Settings.ActionsEnabled: true })
        {
            _trace.Record("proposal-dropped", new { reason = "actions are off" });
            return step with { Proposal = null };
        }

        if (Evaluate(proposal) is not { } verdict)
        {
            return step with { Proposal = null };
        }

        var stripped = step with { Proposal = null };
        _offer = new ActionOffer(stripped, proposal, verdict, Plan: null, Elevated: false);
        return stripped;
    }

    /// <summary>The policy's verdict, or null after raising <see cref="ActionBlocked"/> (and auditing) for a refusal.</summary>
    private ActionVerdict? Evaluate(ActionProposal proposal)
    {
        var verdict = _services.Actions?.Invoke().Policy.Evaluate(proposal)
            ?? new ActionVerdict.Blocked("Actions are turned off in Settings → Actions.");
        if (verdict is ActionVerdict.Blocked blocked)
        {
            Refuse(proposal, plan: null, blocked.Reason);
            return null;
        }

        return verdict;
    }

    /// <summary>
    /// Arrival at a step that came with an offer: the offer completed with the step's element and its runner's plan, or
    /// null when there is none (or the plan refused it: then <see cref="ActionBlocked"/> was raised).
    /// </summary>
    private ActionOffer? TakeOffer(StepResponse step)
    {
        if (_offer is not { Plan: null } pending || !ReferenceEquals(pending.Step, step))
        {
            return null;
        }

        _offer = null;
        return Complete(step, pending.Proposal, pending.Verdict);
    }

    /// <summary>Gives an invoke its element (the step's resolved target) and plans the proposal; null when it cannot run.</summary>
    private ActionOffer? Complete(StepResponse step, ActionProposal proposal, ActionVerdict verdict)
    {
        if (proposal.Kind == ActionKind.Invoke && _target is { Element: { } element } target)
        {
            var title = _lastObservation?.Screen.Windows.FirstOrDefault(w => w.Hwnd == target.Window)?.Title;
            proposal = proposal with { Element = new ActionElement(element, target.Window, target.Label, string.IsNullOrWhiteSpace(title) ? null : title) };
        }

        var plan = _services.Actions?.Invoke().Runners.Plan(proposal);
        if (plan is null || plan.Problem is { } problem)
        {
            Refuse(proposal, plan, plan?.Problem ?? "Actions are turned off in Settings → Actions.");
            return null;
        }

        var offer = new ActionOffer(step, proposal, verdict, plan, verdict is ActionVerdict.NeedsApprovalElevated || plan.Elevated);
        _offer = offer;
        return offer;
    }

    /// <summary>Proposing: the card (unless an identical approval is remembered, which runs at once).</summary>
    private void Propose(ActionOffer offer, StepReadyEventArgs ready, bool raiseStep)
    {
        TransitionTo(SessionState.Proposing);
        if (raiseStep)
        {
            StepReady?.Invoke(this, ready);
        }

        if (IsRemembered(offer))
        {
            _trace.Record("proposal-remembered", new { kind = WireEnum<ActionKind>.ToWire(offer.Proposal.Kind) });
            StartActing(offer, ActionDecision.Allowed, remembered: true);
            return;
        }

        _trace.Record("proposing", new
        {
            kind = WireEnum<ActionKind>.ToWire(offer.Proposal.Kind),
            risk = WireEnum<ActionRisk>.ToWire(offer.Proposal.Risk),
            elevated = offer.Elevated,
            command = offer.Plan!.DisplayCommandLine,
        });
        ActionProposed?.Invoke(this, new ActionProposedEventArgs(offer.Proposal, offer.Plan, offer.Verdict, offer.Elevated));
    }

    /// <summary>Allow (edited or not): the policy checks the text again with the settings in force now, then Acting.</summary>
    private void Decide(string? edited)
    {
        if (State != SessionState.Proposing || _offer is not { Plan: not null } offer)
        {
            return;
        }

        var proposal = offer.Proposal;
        var decision = ActionDecision.Allowed;
        if (edited is not null && proposal.Command is not null && !string.Equals(edited.Trim(), proposal.Command.Trim(), StringComparison.Ordinal))
        {
            proposal = proposal with { Command = edited.Trim() };
            decision = ActionDecision.Edited;
        }

        var verdict = _services.Actions?.Invoke().Policy.Evaluate(proposal)
            ?? new ActionVerdict.Blocked("Actions are turned off in Settings → Actions.");
        var plan = verdict is ActionVerdict.Blocked ? null : _services.Actions?.Invoke().Runners.Plan(proposal);
        var refusal = verdict is ActionVerdict.Blocked blocked ? blocked.Reason : plan?.Problem;
        if (refusal is not null || plan is null)
        {
            if (decision != ActionDecision.Edited)
            {
                // The original itself may no longer run (settings changed while the card was open): do it by hand.
                _offer = null;
                ShowManualStep("refused on approval");
            }

            // A refused edit keeps the card (state Proposing), so the text can be corrected or the offer declined.
            Refuse(proposal, plan, refusal ?? "Actions are turned off in Settings → Actions.");
            return;
        }

        var approved = offer with { Proposal = proposal, Verdict = verdict, Plan = plan, Elevated = verdict is ActionVerdict.NeedsApprovalElevated || plan.Elevated };
        StartActing(approved, decision, remembered: false);
    }

    private void StartActing(ActionOffer offer, ActionDecision decision, bool remembered)
    {
        _offer = null;
        var work = NewWork();
        _ = GuardAsync(() => ActAsync(offer, decision, remembered, work), work);
    }

    /// <summary>Acting: run, record, audit, then verify (or show the manual step after a stop or a declined prompt).</summary>
    private async Task ActAsync(ActionOffer offer, ActionDecision decision, bool remembered, CancellationToken work)
    {
        var plan = offer.Plan!;
        var runner = _services.Actions?.Invoke().Runners.For(offer.Proposal.Kind);
        if (runner is null)
        {
            ShowManualStep("no runner");
            Refuse(offer.Proposal, plan, $"Nothing can run a {WireEnum<ActionKind>.ToWire(offer.Proposal.Kind)} action on this computer.");
            return;
        }

        TransitionTo(SessionState.Acting);
        var session = _session;
        _actionStoppedByUser = false;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(work);
        _actionStop = stop;
        _trace.Record("action-start", new
        {
            kind = WireEnum<ActionKind>.ToWire(offer.Proposal.Kind),
            decision = WireEnum<ActionDecision>.ToWire(decision),
            elevated = offer.Elevated,
            remembered,
            command = plan.DisplayCommandLine,
        });
        ActionStarted?.Invoke(this, new ActionStartedEventArgs(offer.Proposal, plan, offer.Elevated, remembered));

        // Progress posts to this (UI) context; lines that arrive after the session ended are dropped.
        var output = new Progress<string>(line =>
        {
            if (session == _session)
            {
                ActionOutput?.Invoke(this, new ActionOutputEventArgs(line));
            }
        });
        var started = _clock.GetTimestamp();
        ActionOutcome outcome;
        try
        {
            outcome = await runner.RunAsync(offer.Proposal, output, stop.Token);
        }
        catch (OperationCanceledException)
        {
            outcome = new ActionOutcome { Kind = offer.Proposal.Kind, Command = offer.Proposal.Display, Decision = ActionDecision.Allowed, Stderr = "Stopped.", Duration = _clock.GetElapsedTime(started) };
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            outcome = new ActionOutcome { Kind = offer.Proposal.Kind, Command = offer.Proposal.Display, Decision = ActionDecision.Allowed, Stderr = ex.Message, Duration = _clock.GetElapsedTime(started) };
        }
        finally
        {
            _actionStop = null;
        }

        if (decision == ActionDecision.Edited && outcome.Decision == ActionDecision.Allowed)
        {
            outcome = outcome with { Decision = ActionDecision.Edited };
        }

        if (session != _session)
        {
            // The session was stopped meanwhile: the audit line is all that remains of it.
            _services.Actions?.Invoke().Audit.Record(offer.Proposal, plan, outcome, offer.Elevated);
            return;
        }

        Conclude(offer, outcome);
        if (outcome.Decision is ActionDecision.Allowed or ActionDecision.Edited)
        {
            Remember(offer);
        }

        if (work.IsCancellationRequested)
        {
            // Paused (or superseded): that command owns the state; Resume checks the step.
            return;
        }

        if (outcome.Decision == ActionDecision.Denied)
        {
            // The elevation prompt was declined: the user's second approval said no.
            ShowManualStep("elevation declined");
            return;
        }

        if (_actionStoppedByUser)
        {
            ShowManualStep("stopped by the user");
            return;
        }

        _triggers.Clear();
        _triggers.Add(ActionTrigger);
        StartVerifying(force: true);
    }

    /// <summary>A decided proposal: one audit line, the outcome for the model and the card.</summary>
    private void Conclude(ActionOffer offer, ActionOutcome outcome)
    {
        _services.Actions?.Invoke().Audit.Record(offer.Proposal, offer.Plan, outcome, offer.Elevated);
        _actionOutcome = outcome;
        LastOutcome = outcome;
        _trace.Record("action-outcome", new
        {
            decision = WireEnum<ActionDecision>.ToWire(outcome.Decision),
            exitCode = outcome.ExitCode,
            timedOut = outcome.TimedOut,
            ms = Ms(outcome.Duration),
            outputBytes = outcome.OutputBytes,
        });
        ActionFinished?.Invoke(this, new ActionFinishedEventArgs(outcome));
    }

    /// <summary>A refused proposal: one audit line (blocked), the outcome for the model, and <see cref="ActionBlocked"/>.</summary>
    private void Refuse(ActionProposal proposal, ActionPlan? plan, string reason)
    {
        var outcome = new ActionOutcome { Kind = proposal.Kind, Command = proposal.Display, Decision = ActionDecision.Blocked, Stderr = reason };
        _services.Actions?.Invoke().Audit.Record(proposal, plan, outcome, proposal.NeedsElevation);
        _actionOutcome = outcome;
        LastOutcome = outcome;
        _trace.Record("proposal-blocked", new { kind = WireEnum<ActionKind>.ToWire(proposal.Kind), reason });
        ActionBlocked?.Invoke(this, new ActionBlockedEventArgs(proposal, reason));
    }

    /// <summary>An offer that is superseded before the user decided (a new plan, Back, Stop) is recorded as declined.</summary>
    private void DiscardOffer()
    {
        if (_offer is not { Plan: not null } offer)
        {
            _offer = null;
            return;
        }

        _offer = null;
        _services.Actions?.Invoke().Audit.Record(
            offer.Proposal,
            offer.Plan,
            new ActionOutcome { Kind = offer.Proposal.Kind, Command = offer.Proposal.Display, Decision = ActionDecision.Denied },
            offer.Elevated);
        _trace.Record("proposal-discarded", new { kind = WireEnum<ActionKind>.ToWire(offer.Proposal.Kind) });
    }

    /// <summary>The manual step again (Waiting), pointed at as before.</summary>
    private void ShowManualStep(string reason)
    {
        _trace.Record("manual-step", new { reason });
        TransitionTo(SessionState.Waiting);
        if (_ready is { } ready)
        {
            StepReady?.Invoke(this, ready);
        }
    }

    /// <summary>The history line of a step that closes, with what became of its action when there was one.</summary>
    private string StepLine(string verb, StepResponse step) =>
        _actionOutcome is { } outcome ? $"{verb}: {step.Instruction} ({outcome.Describe()})" : $"{verb}: {step.Instruction}";

    private bool IsRemembered(ActionOffer offer) =>
        _services.Actions?.Invoke().Settings.RememberApprovalsForSession == true
        && RememberKey(offer) is { } key
        && _approvedThisSession.Contains(key);

    private void Remember(ActionOffer offer)
    {
        if (_services.Actions?.Invoke().Settings.RememberApprovalsForSession == true && RememberKey(offer) is { } key)
        {
            _approvedThisSession.Add(key);
        }
    }

    /// <summary>The identity of a command that may be remembered: never an elevated or high-risk one, never an invoke.</summary>
    private static string? RememberKey(ActionOffer offer) =>
        offer.Elevated || offer.Proposal.Risk == ActionRisk.High || offer.Proposal.Command is not { Length: > 0 } command
            ? null
            : string.Join('\u001F', WireEnum<ActionKind>.ToWire(offer.Proposal.Kind), offer.Plan?.WorkingDirectory ?? string.Empty, command.Trim());

    /// <summary>What Pause and an auto-pause resume to: a check or a run in progress resumes as Waiting on the same step.</summary>
    private static SessionState ResumeStateFor(SessionState state) =>
        state is SessionState.Verifying or SessionState.Acting ? SessionState.Waiting : state;

    /// <summary>Resume in Proposing: the step and the card again.</summary>
    private bool TryResumeProposing()
    {
        if (_offer is not { Plan: not null } offer || _ready is not { } ready)
        {
            return false;
        }

        TransitionTo(SessionState.Proposing);
        StepReady?.Invoke(this, ready);
        ActionProposed?.Invoke(this, new ActionProposedEventArgs(offer.Proposal, offer.Plan, offer.Verdict, offer.Elevated));
        return true;
    }

    private void ResetActions()
    {
        DiscardOffer();
        _actionStop?.Cancel();
        _actionStop = null;
        _actionStoppedByUser = false;
        _actionOutcome = null;
        LastOutcome = null;
        _approvedThisSession.Clear();
        _session++;
    }

    /// <summary>A proposal on its way to the card.</summary>
    /// <param name="Step">The (manual) step it belongs to.</param>
    /// <param name="Proposal">The proposal (an invoke with its element once completed).</param>
    /// <param name="Verdict">The policy's verdict.</param>
    /// <param name="Plan">The runner's plan; null until the pet arrived and the offer was completed.</param>
    /// <param name="Elevated">True when it will ask for administrator rights.</param>
    private sealed record ActionOffer(StepResponse Step, ActionProposal Proposal, ActionVerdict Verdict, ActionPlan? Plan, bool Elevated);
}
