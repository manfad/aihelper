using Pet.Common.Geometry;
using Pet.Perception.Change;
using Pet.Privacy;

namespace Pet.Perception.Capture;

/// <summary>
/// A capture backend cannot deliver from its source any more (or could not start): the message says why. A
/// <see cref="FallbackScreenCapture"/> then moves on to its next backend; nothing is lost but speed.
/// </summary>
public sealed class CaptureSourceLostException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A named way to capture: how to create it (it may throw <see cref="CaptureSourceLostException"/>).</summary>
/// <param name="Name">Short name for the transcript ("DXGI", "GDI").</param>
/// <param name="Create">Creates the backend; throws <see cref="CaptureSourceLostException"/> when it cannot run here.</param>
public sealed record CaptureBackend(string Name, Func<IScreenCapture> Create);

/// <summary>Which backend a <see cref="FallbackScreenCapture"/> now uses, and why it changed.</summary>
/// <param name="backend">The backend in use.</param>
/// <param name="reason">Why the previous one was left (null when the first one started).</param>
public sealed class CaptureBackendChangedEventArgs(string backend, string? reason) : EventArgs
{
    /// <summary>The backend in use.</summary>
    public string Backend { get; } = backend;

    /// <summary>Why the previous one was left, or null.</summary>
    public string? Reason { get; } = reason;
}

/// <summary>
/// Composes capture backends in order of preference: each call goes to the first backend that works, starting it on first
/// use. A backend that throws <see cref="CaptureSourceLostException"/> is dropped (and disposed) and the call is retried
/// on the next one; after <see cref="RetryAfter"/> the preferred backend is tried again (duplication often comes back
/// after the secure desktop or a mode change). The last backend is the floor and is never dropped. It knows no backend
/// by name; the factory (<see cref="ScreenCaptures"/>) chooses them. Thread-safe.
/// </summary>
public sealed class FallbackScreenCapture : IScreenCapture, IDisposable
{
    /// <summary>How long a dropped backend rests before it is tried again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private readonly object _lock = new();
    private readonly IReadOnlyList<CaptureBackend> _backends;
    private readonly DateTimeOffset[] _restUntil;
    private (int Index, IScreenCapture Capture)? _active;
    private string? _lastReason;

    /// <summary>Creates the composite; nothing starts until the first capture.</summary>
    /// <param name="backends">Backends, most preferred first; the last one must not throw <see cref="CaptureSourceLostException"/>.</param>
    public FallbackScreenCapture(params CaptureBackend[] backends)
    {
        if (backends.Length == 0)
        {
            throw new ArgumentException("At least one capture backend is needed.", nameof(backends));
        }

        _backends = backends;
        _restUntil = new DateTimeOffset[backends.Length];
    }

    /// <summary>Raised (on the capturing thread) when the backend in use changes, including the first start.</summary>
    public event EventHandler<CaptureBackendChangedEventArgs>? BackendChanged;

    /// <summary>The backend in use, or null before the first capture.</summary>
    public string? Backend
    {
        get
        {
            lock (_lock)
            {
                return _active is { } active ? _backends[active.Index].Name : null;
            }
        }
    }

    /// <inheritdoc />
    public Frame Capture(PixelRect area, CapturePermit permit) => Run(capture => capture.Capture(area, permit));

    /// <inheritdoc />
    public LumaSample CaptureSample(PixelRect area, PixelSize size, CapturePermit permit) =>
        Run(capture => capture.CaptureSample(area, size, permit));

    /// <summary>
    /// Stops the backend in use (it starts again on the next capture): nothing it holds, such as the last desktop image a
    /// duplication keeps, outlives the session. Rest periods of dropped backends are kept.
    /// </summary>
    public void Release()
    {
        lock (_lock)
        {
            (_active?.Capture as IDisposable)?.Dispose();
            _active = null;
        }
    }

    /// <inheritdoc />
    public void Dispose() => Release();

    private T Run<T>(Func<IScreenCapture, T> call)
    {
        while (true)
        {
            var (index, capture) = Current();
            try
            {
                return call(capture);
            }
            catch (CaptureSourceLostException ex) when (index < _backends.Count - 1)
            {
                Drop(index, capture, ex.Message);
            }
        }
    }

    /// <summary>The backend to use now: the active one, unless a more preferred one has rested long enough.</summary>
    private (int Index, IScreenCapture Capture) Current()
    {
        CaptureBackendChangedEventArgs? changed = null;
        (int, IScreenCapture) current;
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            var limit = _active?.Index ?? _backends.Count;
            for (var i = 0; i < limit; i++)
            {
                if (now < _restUntil[i])
                {
                    continue;
                }

                try
                {
                    var started = _backends[i].Create();
                    (_active?.Capture as IDisposable)?.Dispose();
                    _active = (i, started);
                    changed = new CaptureBackendChangedEventArgs(_backends[i].Name, _lastReason);
                    break;
                }
                catch (CaptureSourceLostException ex) when (i < _backends.Count - 1)
                {
                    _restUntil[i] = now + RetryAfter;
                    _lastReason = $"{_backends[i].Name}: {ex.Message}";
                }
            }

            current = _active ?? throw new InvalidOperationException("No capture backend could start.");
        }

        if (changed is not null)
        {
            BackendChanged?.Invoke(this, changed);
        }

        return current;
    }

    private void Drop(int index, IScreenCapture capture, string reason)
    {
        lock (_lock)
        {
            if (_active is { } active && active.Index == index && ReferenceEquals(active.Capture, capture))
            {
                (capture as IDisposable)?.Dispose();
                _active = null;
            }

            _restUntil[index] = DateTimeOffset.UtcNow + RetryAfter;
            _lastReason = $"{_backends[index].Name}: {reason}";
        }
    }
}
