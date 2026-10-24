namespace Pet.Privacy;

/// <summary>
/// Proof that the <see cref="CaptureGate"/> allowed one capture or scan. Every capture and scan API takes one,
/// checks <see cref="ThrowIfRevoked"/> before touching the screen and between steps, and passes
/// <see cref="Token"/> to anything that can wait. Only the gate can create permits.
/// Dispose it when the work is done; a disposed or revoked permit no longer allows anything.
/// </summary>
public sealed class CapturePermit : IDisposable
{
    private readonly CaptureGate _gate;
    private readonly CancellationTokenSource _cts;

    internal CapturePermit(CaptureGate gate, string destination, CancellationToken epoch, bool oneShot)
    {
        _gate = gate;
        Destination = destination;
        IsOneShot = oneShot;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(epoch);
        Token = _cts.Token;
    }

    /// <summary>Where the captured data goes (shown by the capture indicator).</summary>
    public string Destination { get; }

    /// <summary>Cancelled when the permit is disposed or the gate is closed.</summary>
    public CancellationToken Token { get; }

    /// <summary>True while the permit still allows capture.</summary>
    public bool IsValid => !Token.IsCancellationRequested;

    internal bool IsOneShot { get; }

    /// <summary>Throws <see cref="OperationCanceledException"/> when the permit was revoked or disposed.</summary>
    public void ThrowIfRevoked() => Token.ThrowIfCancellationRequested();

    /// <inheritdoc />
    public void Dispose()
    {
        Revoke();
        _gate.Release(this);
        _cts.Dispose();
    }

    internal void Revoke()
    {
        try
        {
            _cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already gone.
        }
    }
}
