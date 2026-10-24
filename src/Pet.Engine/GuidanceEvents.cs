using Pet.Common.Geometry;
using Pet.Common.Reasoning;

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
