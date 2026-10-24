namespace Pet.Engine;

/// <summary>Raised when <see cref="GuidanceEngine.State"/> changes.</summary>
public sealed class SessionStateChangedEventArgs(SessionState previous, SessionState current) : EventArgs
{
    /// <summary>State before the transition.</summary>
    public SessionState Previous { get; } = previous;

    /// <summary>State after the transition.</summary>
    public SessionState Current { get; } = current;
}

/// <summary>Raised when the user asks the pet something.</summary>
public sealed class AskedEventArgs(string text) : EventArgs
{
    /// <summary>The user's request, trimmed.</summary>
    public string Text { get; } = text;
}

/// <summary>
/// Guidance state machine. M0 stub: it only moves between Idle, Active and Paused and raises events;
/// there is no model, capture or planning yet. It knows nothing about UI.
/// Not thread-safe: call it from one thread (the UI dispatcher in M0); events are raised synchronously.
/// </summary>
public sealed class GuidanceEngine
{
    /// <summary>Current session state.</summary>
    public SessionState State { get; private set; } = SessionState.Idle;

    /// <summary>Raised after every state transition.</summary>
    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    /// <summary>Raised when a request is accepted by <see cref="Ask"/>, after any state transition.</summary>
    public event EventHandler<AskedEventArgs>? Asked;

    /// <summary>Accepts a user request and starts (or resumes) a session. Blank text is ignored.</summary>
    /// <returns>True when the request was accepted.</returns>
    public bool Ask(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        TransitionTo(SessionState.Active);
        Asked?.Invoke(this, new AskedEventArgs(text.Trim()));
        return true;
    }

    /// <summary>Pauses an active session. No-op otherwise.</summary>
    public void Pause()
    {
        if (State == SessionState.Active)
        {
            TransitionTo(SessionState.Paused);
        }
    }

    /// <summary>Resumes a paused session. No-op otherwise.</summary>
    public void Resume()
    {
        if (State == SessionState.Paused)
        {
            TransitionTo(SessionState.Active);
        }
    }

    /// <summary>Ends the session from any state.</summary>
    public void Stop() => TransitionTo(SessionState.Idle);

    private void TransitionTo(SessionState next)
    {
        if (next == State)
        {
            return;
        }

        var previous = State;
        State = next;
        StateChanged?.Invoke(this, new SessionStateChangedEventArgs(previous, next));
    }
}
