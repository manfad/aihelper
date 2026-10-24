namespace Pet.Privacy;

/// <summary>
/// The single switch every screen capture and UI Automation scan must pass (plan sections 4.1 and 7).
/// The gate is open only (a) while a guidance session is active (<see cref="OpenSession"/>) or (b) while an
/// explicit, user-triggered one-shot scan holds a permit (<see cref="BeginOneShot"/>). <see cref="CloseAll"/>
/// (Pause, Stop, Hide) shuts it at once and revokes every outstanding permit, which cancels in-flight work
/// through <see cref="CapturePermit.Token"/>.
/// <para>
/// Capture code cannot be called without a <see cref="CapturePermit"/>, and only this class can create one.
/// Thread-safe; <see cref="Changed"/> is raised on the thread that caused the change.
/// </para>
/// </summary>
public sealed class CaptureGate
{
    private readonly object _lock = new();
    private readonly List<CapturePermit> _oneShots = [];
    private CancellationTokenSource _epoch = new();
    private string? _sessionDestination;
    private CancellationTokenSource? _session;

    /// <summary>Raised after <see cref="IsOpen"/> or <see cref="Destination"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>True while capture is allowed.</summary>
    public bool IsOpen
    {
        get
        {
            lock (_lock)
            {
                return _sessionDestination is not null || _oneShots.Count > 0;
            }
        }
    }

    /// <summary>True while at least one user-triggered one-shot permit is outstanding.</summary>
    public bool IsOneShotRunning
    {
        get
        {
            lock (_lock)
            {
                return _oneShots.Count > 0;
            }
        }
    }

    /// <summary>
    /// Who is reading the screen right now, for the capture indicator ("Local (debug scan)", later the model
    /// provider). Null while the gate is closed.
    /// </summary>
    public string? Destination
    {
        get
        {
            lock (_lock)
            {
                return _oneShots.Count > 0 ? _oneShots[^1].Destination : _sessionDestination;
            }
        }
    }

    /// <summary>
    /// A token that is cancelled the next time the gate is closed with <see cref="CloseAll"/>. Use it for waits that
    /// precede a capture (for example a delayed scan), so Pause also cancels the wait.
    /// </summary>
    public CancellationToken Revocation
    {
        get
        {
            lock (_lock)
            {
                return _epoch.Token;
            }
        }
    }

    /// <summary>Opens the gate for an active guidance session.</summary>
    /// <param name="destination">Where frames go while the session runs (shown by the indicator).</param>
    public void OpenSession(string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        lock (_lock)
        {
            _sessionDestination = destination;
            _session ??= CancellationTokenSource.CreateLinkedTokenSource(_epoch.Token);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Ends the session's hold on the gate and revokes session permits, leaving one-shot scans the user started alone.
    /// The engine calls it whenever a session leaves a state that may capture (plan section 5.1). Safe when closed.
    /// </summary>
    public void CloseSession()
    {
        CancellationTokenSource? revoked;
        lock (_lock)
        {
            revoked = _session;
            _session = null;
            _sessionDestination = null;
        }

        revoked?.Cancel();
        revoked?.Dispose();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Closes the gate immediately: ends the session, revokes every permit (session and one-shot) and cancels
    /// <see cref="Revocation"/>. Safe to call when already closed.
    /// </summary>
    public void CloseAll()
    {
        CancellationTokenSource revoked;
        CancellationTokenSource? session;
        CapturePermit[] permits;
        lock (_lock)
        {
            revoked = _epoch;
            _epoch = new CancellationTokenSource();
            session = _session;
            _session = null;
            permits = [.. _oneShots];
            _oneShots.Clear();
            _sessionDestination = null;
        }

        // Cancel outside the lock: cancellation callbacks run inline and may call back into the gate.
        revoked.Cancel();
        revoked.Dispose();
        session?.Dispose();
        foreach (var permit in permits)
        {
            permit.Revoke();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A permit for capture during the active session, or null when no session holds the gate open.</summary>
    public CapturePermit? TryAcquire()
    {
        lock (_lock)
        {
            return _sessionDestination is { } destination && _session is { } session
                ? new CapturePermit(this, destination, session.Token, oneShot: false)
                : null;
        }
    }

    /// <summary>
    /// Opens the gate for one explicit, user-triggered scan. The gate stays open until the returned permit is
    /// disposed or <see cref="CloseAll"/> revokes it.
    /// </summary>
    /// <param name="destination">Where this scan's frame goes (shown by the indicator).</param>
    public CapturePermit BeginOneShot(string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        CapturePermit permit;
        lock (_lock)
        {
            permit = new CapturePermit(this, destination, _epoch.Token, oneShot: true);
            _oneShots.Add(permit);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return permit;
    }

    /// <summary>Called by a disposed permit.</summary>
    internal void Release(CapturePermit permit)
    {
        if (!permit.IsOneShot)
        {
            return;
        }

        bool removed;
        lock (_lock)
        {
            removed = _oneShots.Remove(permit);
        }

        if (removed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
