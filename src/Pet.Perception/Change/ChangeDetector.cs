using System.Numerics;
using Pet.Common.Geometry;
using Pet.Perception.Capture;
using Pet.Privacy;

namespace Pet.Perception.Change;

/// <summary>Something on screen changed noticeably since the last reference sample.</summary>
public sealed class ScreenChangeEventArgs(double changedFraction, int hashDistance) : EventArgs
{
    /// <summary>Fraction (0–1) of the 64 × 36 cells that changed.</summary>
    public double ChangedFraction { get; } = changedFraction;

    /// <summary>Differing bits of the 64-bit difference hash.</summary>
    public int HashDistance { get; } = hashDistance;
}

/// <summary>
/// Light change detection (plan section 4.5, v1): every <see cref="DefaultInterval"/> it captures a 64 × 36 grey-scale
/// downsample of the area (one <c>StretchBlt</c>, never a full-resolution frame) through the <see cref="CaptureGate"/>,
/// and raises <see cref="Changed"/> when the difference hash moved by more than <see cref="HashThreshold"/> bits or more
/// than <see cref="FractionThreshold"/> of the cells changed, compared with the reference sample (the first one after
/// <see cref="Start"/>, then the one that last raised). Samples are compared and dropped in memory; they never leave the
/// device and are never stored.
/// <para>
/// Sampling happens only between <see cref="Start"/> and <see cref="Stop"/>, and only while the gate grants a permit.
/// <see cref="Stop"/> takes effect at once: a sample still being copied is discarded before it is hashed, and no event
/// from before the stop is raised. Samples run on a thread-pool timer (never overlapping); events are raised on the
/// consumer's <see cref="SynchronizationContext"/>.
/// </para>
/// </summary>
public sealed class ChangeDetector : IDisposable
{
    /// <summary>More differing hash bits than this counts as a change.</summary>
    public const int HashThreshold = 5;

    /// <summary>A larger fraction of changed cells than this counts as a change (plan: dirty area above 2 % of the scope).</summary>
    public const double FractionThreshold = 0.02;

    /// <summary>A cell whose luma moved by more than this counts as changed.</summary>
    public const int CellDelta = 24;

    /// <summary>The downsample size (plan section 4.5).</summary>
    public static readonly PixelSize SampleSize = new(64, 36);

    /// <summary>Time between samples.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(300);

    private readonly CaptureGate _gate;
    private readonly IScreenCapture _capture;
    private readonly SynchronizationContext _consumer;
    private readonly TimeSpan _interval;
    private readonly Timer _timer;
    private readonly object _lock = new();
    private Func<PixelRect?>? _area;
    private int _generation;
    private bool _running;
    private (LumaSample Sample, ulong Hash)? _reference;

    /// <summary>Creates a stopped detector.</summary>
    /// <param name="gate">Every sample needs a permit from it.</param>
    /// <param name="capture">Takes the downsampled samples.</param>
    /// <param name="consumer">Where <see cref="Changed"/> is raised.</param>
    /// <param name="interval">Time between samples (default <see cref="DefaultInterval"/>).</param>
    public ChangeDetector(CaptureGate gate, IScreenCapture capture, SynchronizationContext consumer, TimeSpan? interval = null)
    {
        _gate = gate;
        _capture = capture;
        _consumer = consumer;
        _interval = interval ?? DefaultInterval;
        _timer = new Timer(_ => Sample());
    }

    /// <summary>Raised on the consumer context when the screen changed noticeably.</summary>
    public event EventHandler<ScreenChangeEventArgs>? Changed;

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
    public bool IsRunning
    {
        get
        {
            lock (_lock)
            {
                return _running;
            }
        }
    }

    /// <summary>Starts sampling <paramref name="area"/> with a fresh reference. Restarting resets the reference.</summary>
    /// <param name="area">The area to watch, asked on every sample (must be thread-agnostic); null skips that sample.</param>
    public void Start(Func<PixelRect?> area)
    {
        lock (_lock)
        {
            _generation++;
            _area = area;
            _reference = null;
            _running = true;
        }

        _timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Stops sampling now; anything in flight is discarded. No-op when stopped.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _generation++;
            _running = false;
            _area = null;
            _reference = null;
        }

        _timer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _timer.Dispose();
    }

    private void Sample()
    {
        int generation;
        Func<PixelRect?>? areaOf;
        lock (_lock)
        {
            if (!_running)
            {
                return;
            }

            generation = _generation;
            areaOf = _area;
        }

        try
        {
            using var permit = _gate.TryAcquire();
            if (permit is null || areaOf?.Invoke() is not { IsEmpty: false } area)
            {
                return;
            }

            LumaSample sample;
            try
            {
                sample = _capture.CaptureSample(area, SampleSize, permit);
            }
            catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException)
            {
                // Revoked mid-copy, or the desktop cannot be read right now (secure desktop): skip this sample.
                return;
            }

            Compare(sample, generation, permit);
        }
        finally
        {
            Reschedule(generation);
        }
    }

    private void Compare(LumaSample sample, int generation, CapturePermit permit)
    {
        var hash = sample.DifferenceHash();
        ScreenChangeEventArgs? change = null;
        lock (_lock)
        {
            // Stopped (or restarted) while copying, or the gate closed: the sample is dropped unseen.
            if (generation != _generation || !permit.IsValid)
            {
                return;
            }

            if (_reference is not { } reference)
            {
                _reference = (sample, hash);
                return;
            }

            var distance = BitOperations.PopCount(hash ^ reference.Hash);
            var fraction = sample.ChangedFraction(reference.Sample, CellDelta);
            if (distance > HashThreshold || fraction > FractionThreshold)
            {
                _reference = (sample, hash);
                change = new ScreenChangeEventArgs(fraction, distance);
            }
        }

        if (change is not null)
        {
            _consumer.Post(_ => Raise(change, generation), null);
        }
    }

    private void Raise(ScreenChangeEventArgs change, int generation)
    {
        lock (_lock)
        {
            if (generation != _generation)
            {
                return;
            }
        }

        Changed?.Invoke(this, change);
    }

    private void Reschedule(int generation)
    {
        lock (_lock)
        {
            if (!_running || generation != _generation)
            {
                return;
            }
        }

        _timer.Change(_interval, Timeout.InfiniteTimeSpan);
    }
}
