using System.Diagnostics;
using System.Windows.Threading;
using Pet.App.Behaviors;
using Pet.App.Interop;
using Pet.App.Views;
using Pet.Common.Geometry;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Perception.Desktop;

namespace Pet.App.Guidance;

/// <summary>
/// Moves the pet beside a target (plan section 3.4): runs <see cref="PlacementSolver"/> on the target's monitor (physical
/// pixels, gaps and sizes scaled by its DPI), then glides the pet window there with ease-in-out over 400–700 ms (longer
/// for longer trips, capped) using <see cref="NativeWindow.MoveTo"/> on a render-priority timer. The pet is click-through
/// while it moves, faces its direction of travel, and on arrival faces the target; it shrinks to mini size when the
/// solver says nothing else fits. Open Start / Search panels are drawn above the pet, so the solver keeps it off them
/// (<see cref="ShellPanels"/>), and <see cref="RefreshAsync"/> moves it again when one opens or closes during a step.
/// </summary>
/// <param name="pet">The pet window (its <see cref="PetWindow.Edge"/> is the full size).</param>
/// <param name="clickThrough">Forced on while moving.</param>
/// <param name="bubbleSize">The bubble's size for the solver.</param>
/// <param name="settings">Speed and preferred side, read on every trip (so changes apply to the next one).</param>
/// <param name="hand">The pointing hand as drawn now (facing included), in percent of the sprite square.</param>
internal sealed class PetMover(PetWindow pet, ClickThrough clickThrough, Func<PixelSize> bubbleSize, Func<PetSettings> settings, Func<System.Windows.Point> hand) : IPetMover
{
    private const double GapMinDips = 12;
    private const double GapMaxDips = 24;
    private static readonly TimeSpan MinDuration = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan MaxDuration = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(15);

    /// <summary>The engine's last request, re-solved by <see cref="RefreshAsync"/>; null outside a step.</summary>
    private Trip? _trip;

    /// <summary>The shell panels the last placement was solved against.</summary>
    private IReadOnlyList<PixelRect> _panels = [];

    /// <summary>The running <see cref="RefreshAsync"/> glide, cancelled by any engine trip.</summary>
    private CancellationTokenSource? _refresh;

    private bool _engineMoving;

    /// <summary>Where the last trip ended (null before the first one).</summary>
    public Placement? Last { get; private set; }

    /// <inheritdoc />
    public async Task MoveBesideAsync(PixelRect target, IReadOnlyList<PixelRect> avoid, Func<PixelRect, double>? clutter, CancellationToken cancellationToken)
    {
        CancelRefresh();
        _trip = new Trip(target, avoid, clutter);
        _engineMoving = true;
        try
        {
            await TravelAsync(_trip, cancellationToken);
        }
        finally
        {
            _engineMoving = false;
        }
    }

    /// <summary>
    /// Re-solves the last trip when the open shell panels changed since it (Start or Search opened over the pet, or
    /// closed again), and glides there. Does nothing outside a step or while the engine is moving the pet; an engine
    /// trip cancels it. True when the pet moved.
    /// </summary>
    public async Task<bool> RefreshAsync(CancellationToken cancellationToken)
    {
        if (_engineMoving || _trip is not { } trip || Last is null || ShellPanels.Open().SequenceEqual(_panels))
        {
            return false;
        }

        CancelRefresh();
        var refresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _refresh = refresh;
        try
        {
            await TravelAsync(trip, refresh.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            if (_refresh == refresh)
            {
                _refresh = null;
            }

            refresh.Dispose();
        }
    }

    private void CancelRefresh()
    {
        _refresh?.Cancel();
        _refresh = null;
    }

    private async Task TravelAsync(Trip trip, CancellationToken cancellationToken)
    {
        var (target, avoid, clutter) = trip;
        var hwnd = NativeWindow.HandleOf(pet);
        if (hwnd == 0)
        {
            return;
        }

        var panels = ShellPanels.Open();
        _panels = panels;

        var monitor = NativeWindow.MonitorAt(ScreenGeometry.Centre(target));
        var dpi = monitor.Dpi;
        var current = NativeWindow.GetRect(hwnd);
        var full = pet.Edge;
        var placement = PlacementSolver.Solve(new PlacementRequest(
            target,
            monitor.WorkArea,
            avoid,
            ScreenGeometry.ToPixels(full, full, dpi),
            ScreenGeometry.ToPixels(full / 2, full / 2, dpi),
            bubbleSize(),
            current.Location,
            ScreenGeometry.ToPixels(GapMinDips, dpi),
            ScreenGeometry.ToPixels(GapMaxDips, dpi),
            clutter,
            PetMetrics.SideBias(settings().PointerSide),
            panels));

        pet.IsMini = placement.Mini;
        await GlideAsync(hwnd, current.Location, placement.Pet.Location, cancellationToken);
        Last = placement;
        pet.FacingLeft = ScreenGeometry.Centre(target).X < ScreenGeometry.Centre(placement.Pet).X;
    }

    /// <summary>Glides back to <paramref name="home"/> at full size (after a session).</summary>
    public async Task ReturnHomeAsync(PixelPoint home, CancellationToken cancellationToken)
    {
        var hwnd = NativeWindow.HandleOf(pet);
        if (hwnd == 0)
        {
            return;
        }

        CancelRefresh();
        _trip = null;
        Last = null;
        pet.IsMini = false;
        await GlideAsync(hwnd, NativeWindow.GetRect(hwnd).Location, home, cancellationToken);
        pet.FacingLeft = false;
    }

    /// <summary>The pet's pointing hand in screen pixels: the sprite's hand anchor (mirrored with the pose) on the window.</summary>
    public PixelPoint HandAnchor()
    {
        var rect = NativeWindow.GetRect(NativeWindow.HandleOf(pet));
        var at = hand();
        return new PixelPoint(rect.Left + (int)Math.Round(rect.Width * at.X / 100), rect.Top + (int)Math.Round(rect.Height * at.Y / 100));
    }

    private sealed record Trip(PixelRect Target, IReadOnlyList<PixelRect> Avoid, Func<PixelRect, double>? Clutter);

    private async Task GlideAsync(nint hwnd, PixelPoint from, PixelPoint to, CancellationToken cancellationToken)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var distance = Math.Sqrt((dx * (double)dx) + (dy * (double)dy));
        if (distance < 1)
        {
            return;
        }

        // 400 ms for short hops, growing with distance, capped at 700 ms so it never feels laggy; the speed setting scales it.
        var factor = PetMetrics.DurationFactor(settings().MovementSpeed);
        var duration = TimeSpan.FromMilliseconds(factor * Math.Clamp(MinDuration.TotalMilliseconds + (distance * 0.25), MinDuration.TotalMilliseconds, MaxDuration.TotalMilliseconds));
        if (dx != 0)
        {
            pet.FacingLeft = dx < 0;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render, pet.Dispatcher) { Interval = FrameInterval };
        timer.Tick += (_, _) =>
        {
            var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / duration.TotalMilliseconds);
            var eased = t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow((-2 * t) + 2, 3) / 2);
            NativeWindow.MoveTo(hwnd, new PixelPoint(from.X + (int)Math.Round(dx * eased), from.Y + (int)Math.Round(dy * eased)));
            if (t >= 1)
            {
                timer.Stop();
                done.TrySetResult();
            }
        };

        // A user who already knows the next click must not be blocked by a pet passing over it.
        clickThrough.Forced = true;
        using var registration = cancellationToken.Register(() =>
        {
            timer.Stop();
            done.TrySetCanceled(cancellationToken);
        });
        try
        {
            timer.Start();
            await done.Task;
        }
        finally
        {
            timer.Stop();
            clickThrough.Forced = false;
        }
    }
}
