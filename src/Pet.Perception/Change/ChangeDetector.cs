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
/// <see cref="Start"/>, then the one that last raised). When the capture reports dirty rectangles (DXGI desktop
/// duplication), those are preferred: the cells they touch are accumulated since the reference, and more than
/// <see cref="FractionThreshold"/> of the cells is a change (a blinking caret or a spinner keeps touching the same few
/// cells and never adds up). Samples without that information fall back to the hash. Samples are compared and dropped in
/// memory; they never leave the device and are never stored.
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

    /// <summary>Sample cells touched by dirty rectangles since the reference (only for captures that report them).</summary>
    private readonly bool[] _dirtyCells = new bool[SampleSize.Width * SampleSize.Height];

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

            Compare(sample, area, generation, permit);
        }
        finally
        {
            Reschedule(generation);
        }
    }

    private void Compare(LumaSample sample, PixelRect area, int generation, CapturePermit permit)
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
                Array.Clear(_dirtyCells);
                return;
            }

            var distance = BitOperations.PopCount(hash ^ reference.Hash);
            bool changed;
            double fraction;
            if (sample.Dirty is { } dirty)
            {
                // The capture says what changed: accumulate the touched cells since the reference.
                fraction = MarkDirty(dirty, area);
                changed = fraction > FractionThreshold;
            }
            else
            {
                fraction = sample.ChangedFraction(reference.Sample, CellDelta);
                changed = distance > HashThreshold || fraction > FractionThreshold;
            }

            if (changed)
            {
                _reference = (sample, hash);
                Array.Clear(_dirtyCells);
                change = new ScreenChangeEventArgs(fraction, distance);
            }
        }

        if (change is not null)
        {
            _consumer.Post(_ => Raise(change, generation), null);
        }
    }

    /// <summary>Marks the sample cells <paramref name="dirty"/> touches; returns the fraction of cells marked so far.</summary>
    private double MarkDirty(IReadOnlyList<PixelRect> dirty, PixelRect area)
    {
        var columns = SampleSize.Width;
        var rows = SampleSize.Height;
        foreach (var rect in dirty)
        {
            var local = rect.Intersect(area);
            if (local.IsEmpty)
            {
                continue;
            }

            var c0 = (local.Left - area.Left) * columns / area.Width;
            var c1 = Math.Min(columns - 1, (local.Right - 1 - area.Left) * columns / area.Width);
            var r0 = (local.Top - area.Top) * rows / area.Height;
            var r1 = Math.Min(rows - 1, (local.Bottom - 1 - area.Top) * rows / area.Height);
            for (var r = r0; r <= r1; r++)
            {
                for (var c = c0; c <= c1; c++)
                {
                    _dirtyCells[(r * columns) + c] = true;
                }
            }
        }

        return _dirtyCells.Count(cell => cell) / (double)_dirtyCells.Length;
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
