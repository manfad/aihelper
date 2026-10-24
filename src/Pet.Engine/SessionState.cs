namespace Pet.Engine;

/// <summary>
/// Guidance session states (plan section 5.1). M3 adds Verifying between Waiting and the next Planning.
/// </summary>
public enum SessionState
{
    /// <summary>No session. Nothing is observed.</summary>
    Idle,

    /// <summary>Observing the screen and asking the model for the next step (capture allowed).</summary>
    Planning,

    /// <summary>Resolving the step's target on screen; may rescan once (capture allowed).</summary>
    Locating,

    /// <summary>The pet travels beside the target.</summary>
    Moving,

    /// <summary>The step is shown and pointed at; the user acts, then presses Done.</summary>
    Waiting,

    /// <summary>The pet asked a question (from the model, or which of several candidates).</summary>
    Clarifying,

    /// <summary>Something went wrong (target not found, model error, cannot help).</summary>
    Confused,

    /// <summary>The user paused; capture is torn down. Resume returns to the state it interrupted.</summary>
    Paused,
}

/// <summary>Questions about <see cref="SessionState"/> that the shell and the gate logic share.</summary>
public static class SessionStateExtensions
{
    /// <summary>True for every state except Idle: a session exists (it may be paused).</summary>
    public static bool IsSessionLive(this SessionState state) => state != SessionState.Idle;

    /// <summary>True while a live session is not paused.</summary>
    public static bool IsRunning(this SessionState state) => state is not (SessionState.Idle or SessionState.Paused);

    /// <summary>True in the states where screen capture is allowed (plan section 5.1 invariants).</summary>
    public static bool AllowsCapture(this SessionState state) => state is SessionState.Planning or SessionState.Locating;
}
