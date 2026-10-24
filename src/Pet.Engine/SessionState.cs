namespace Pet.Engine;

/// <summary>Guidance session states (plan section 5.1).</summary>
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

    /// <summary>
    /// The step is shown and pointed at; the user acts. Only window events and local change detection run (frames are
    /// sampled locally and never leave the device).
    /// </summary>
    Waiting,

    /// <summary>The user acted: a short burst of observations checks the step, then at most one model call (capture allowed).</summary>
    Verifying,

    /// <summary>The pet asked a question (from the model, or which of several candidates).</summary>
    Clarifying,

    /// <summary>Something went wrong (target not found, model error, cannot help, the window was minimized).</summary>
    Confused,

    /// <summary>The user paused; capture and sensors are torn down. Resume returns to the state it interrupted.</summary>
    Paused,

    /// <summary>
    /// The step carries an action the pet offers to perform (M7, plan section 5.6): the step and the approval card are
    /// shown and the pet waits for Allow, Edit, Deny or "Do it by hand". Nothing is captured and nothing runs.
    /// </summary>
    Proposing,

    /// <summary>
    /// The user approved the exact action and it runs (M7): the capture gate stays closed, output is streamed to the card,
    /// and Pause or Stop cancel it. Afterwards the step is verified (capture allowed again in Verifying).
    /// </summary>
    Acting,
}

/// <summary>Questions about <see cref="SessionState"/> that the shell and the gate logic share.</summary>
public static class SessionStateExtensions
{
    /// <summary>True for every state except Idle: a session exists (it may be paused).</summary>
    public static bool IsSessionLive(this SessionState state) => state != SessionState.Idle;

    /// <summary>True while a live session is not paused.</summary>
    public static bool IsRunning(this SessionState state) => state is not (SessionState.Idle or SessionState.Paused);

    /// <summary>
    /// True in the states where full screen observations are allowed and frames may go to the model (plan section 5.1
    /// invariants): Planning, Locating and Verifying.
    /// </summary>
    public static bool AllowsCapture(this SessionState state) => state is SessionState.Planning or SessionState.Locating or SessionState.Verifying;

    /// <summary>
    /// True in the state where only local sensors run: Waiting. The gate is then held open for local use only (change
    /// detection samples and single-element lookups), under <see cref="GuidanceEngine.WatchDestination"/>.
    /// </summary>
    public static bool WatchesLocally(this SessionState state) => state == SessionState.Waiting;

    /// <summary>
    /// True while a step is shown and pointed at: the user works on it (Waiting), the pet checks it (Verifying), or the
    /// pet offers or runs its action (Proposing, Acting). The ring and the step card stay up in these states.
    /// </summary>
    public static bool ShowsStep(this SessionState state) =>
        state is SessionState.Waiting or SessionState.Verifying or SessionState.Proposing or SessionState.Acting;
}
