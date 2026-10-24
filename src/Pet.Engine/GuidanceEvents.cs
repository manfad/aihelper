using Pet.Common.Actions;
using Pet.Common.Geometry;
using Pet.Common.Reasoning;
using Pet.Privacy;

namespace Pet.Engine;

/// <summary>Raised when <see cref="GuidanceEngine.State"/> changes.</summary>
public sealed class SessionStateChangedEventArgs(SessionState previous, SessionState current) : EventArgs
{
    /// <summary>State before the transition.</summary>
    public SessionState Previous { get; } = previous;

    /// <summary>State after the transition.</summary>
    public SessionState Current { get; } = current;
}

/// <summary>A step is ready: the pet has arrived and the user can act.</summary>
public sealed class StepReadyEventArgs(StepResponse step, PixelRect? target, IReadOnlyList<PixelRect> avoid) : EventArgs
{
    /// <summary>The step from the model.</summary>
    public StepResponse Step { get; } = step;

    /// <summary>The resolved target, or null when the step has nothing to point at.</summary>
    public PixelRect? Target { get; } = target;

    /// <summary>The "likely next" controls the pet avoided.</summary>
    public IReadOnlyList<PixelRect> Avoid { get; } = avoid;
}

/// <summary>The pet needs an answer before it can continue.</summary>
public sealed class ClarificationEventArgs(string question, IReadOnlyList<string> options) : EventArgs
{
    /// <summary>The question.</summary>
    public string Question { get; } = question;

    /// <summary>Answer chips (may be empty: then the user types an answer).</summary>
    public IReadOnlyList<string> Options { get; } = options;
}

/// <summary>Why the plan changed course without the user asking.</summary>
public enum RerouteReason
{
    /// <summary>The user went a different way; the next step starts from where they are.</summary>
    OffRoute,

    /// <summary>A dialog (an error, a confirmation) needs handling first.</summary>
    Dialog,

    /// <summary>The target vanished; the pet looks again.</summary>
    LostTarget,
}

/// <summary>The plan changed course: the message explains (the model's words, or the engine's for a lost target).</summary>
public sealed class ReroutedEventArgs(string message, RerouteReason reason) : EventArgs
{
    /// <summary>The explanation.</summary>
    public string Message { get; } = message;

    /// <summary>Why the course changed.</summary>
    public RerouteReason Reason { get; } = reason;
}

/// <summary>A message for the user (task complete, why the pet is confused, verification feedback, a nudge).</summary>
public sealed class GuidanceMessageEventArgs(string message) : EventArgs
{
    /// <summary>The message.</summary>
    public string Message { get; } = message;
}

/// <summary>
/// The pet offers to perform the step's action (state Proposing): the exact proposal, what its runner would start, and
/// the policy's verdict. The card shows <see cref="Plan"/>'s display text; Allow, Edit, Deny or "Do it by hand" answer it.
/// </summary>
public sealed class ActionProposedEventArgs(ActionProposal proposal, ActionPlan plan, ActionVerdict verdict, bool elevated) : EventArgs
{
    /// <summary>The proposal (an invoke proposal carries its resolved element).</summary>
    public ActionProposal Proposal { get; } = proposal;

    /// <summary>What would run, without running it.</summary>
    public ActionPlan Plan { get; } = plan;

    /// <summary>The policy's verdict (never Blocked here).</summary>
    public ActionVerdict Verdict { get; } = verdict;

    /// <summary>True when Windows will ask for administrator rights before it runs.</summary>
    public bool Elevated { get; } = elevated;
}

/// <summary>The safety policy (or the runner) refused a proposal; the reason is phrased for the user. The step stays manual.</summary>
public sealed class ActionBlockedEventArgs(ActionProposal proposal, string reason) : EventArgs
{
    /// <summary>The refused proposal.</summary>
    public ActionProposal Proposal { get; } = proposal;

    /// <summary>Why it was refused.</summary>
    public string Reason { get; } = reason;
}

/// <summary>An approved action starts (state Acting).</summary>
public sealed class ActionStartedEventArgs(ActionProposal proposal, ActionPlan plan, bool elevated, bool remembered) : EventArgs
{
    /// <summary>The proposal that runs (the edited text after an edit).</summary>
    public ActionProposal Proposal { get; } = proposal;

    /// <summary>What runs.</summary>
    public ActionPlan Plan { get; } = plan;

    /// <summary>True when it asked for administrator rights.</summary>
    public bool Elevated { get; } = elevated;

    /// <summary>True when the card was skipped because the same command was approved earlier in the session.</summary>
    public bool Remembered { get; } = remembered;
}

/// <summary>One line of a running action's output.</summary>
public sealed class ActionOutputEventArgs(string line) : EventArgs
{
    /// <summary>The line (stdout or stderr, as it arrived).</summary>
    public string Line { get; } = line;
}

/// <summary>A proposal was decided: it ran (and finished, failed, timed out or was stopped) or the user declined it.</summary>
public sealed class ActionFinishedEventArgs(ActionOutcome outcome) : EventArgs
{
    /// <summary>What became of it.</summary>
    public ActionOutcome Outcome { get; } = outcome;
}
