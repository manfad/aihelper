using System.Diagnostics;
using System.Windows.Threading;
using Pet.App.Behaviors;
using Pet.App.Interop;
using Pet.App.Views;
using Pet.Common.Geometry;
using Pet.Engine;

namespace Pet.App.Guidance;

/// <summary>
/// Moves the pet beside a target (plan section 3.4): runs <see cref="PlacementSolver"/> on the target's monitor (physical
/// pixels, gaps and sizes scaled by its DPI), then glides the pet window there with ease-in-out over 400–700 ms (longer
/// for longer trips, capped) using <see cref="NativeWindow.MoveTo"/> on a render-priority timer. The pet is click-through
/// while it moves, faces its direction of travel, and on arrival faces the target; it shrinks to mini size when the
/// solver says nothing else fits.
/// </summary>
internal sealed class PetMover(PetWindow pet, ClickThrough clickThrough, Func<PixelSize> bubbleSize) : IPetMover
{
    private const double FullDips = 128;
    private const double MiniDips = 64;
    private const double GapMinDips = 12;
    private const double GapMaxDips = 24;
    private static readonly TimeSpan MinDuration = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan MaxDuration = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(15);

    /// <summary>Where the last trip ended (null before the first one).</summary>
    public Placement? Last { get; private set; }

    /// <inheritdoc />
    public async Task MoveBesideAsync(PixelRect target, IReadOnlyList<PixelRect> avoid, Func<PixelRect, double>? clutter, CancellationToken cancellationToken)
    {
        var hwnd = NativeWindow.HandleOf(pet);
        if (hwnd == 0)
        {
            return;
        }

        var monitor = NativeWindow.MonitorAt(ScreenGeometry.Centre(target));
        var dpi = monitor.Dpi;
        var current = NativeWindow.GetRect(hwnd);
        var placement = PlacementSolver.Solve(new PlacementRequest(
            target,
            monitor.WorkArea,
            avoid,
            ScreenGeometry.ToPixels(FullDips, FullDips, dpi),
            ScreenGeometry.ToPixels(MiniDips, MiniDips, dpi),
            bubbleSize(),
            current.Location,
            ScreenGeometry.ToPixels(GapMinDips, dpi),
            ScreenGeometry.ToPixels(GapMaxDips, dpi),
            clutter));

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

        Last = null;
        pet.IsMini = false;
        await GlideAsync(hwnd, NativeWindow.GetRect(hwnd).Location, home, cancellationToken);
        pet.FacingLeft = false;
    }

    /// <summary>The pet's hand in screen pixels: the arm side of the sprite, about two thirds down.</summary>
    public PixelPoint HandAnchor()
    {
        var rect = NativeWindow.GetRect(NativeWindow.HandleOf(pet));
        var inset = rect.Width / 10;
        var y = rect.Top + (int)(rect.Height * 0.62);
        return pet.FacingLeft ? new PixelPoint(rect.Left + inset, y) : new PixelPoint(rect.Right - inset, y);
    }

    private async Task GlideAsync(nint hwnd, PixelPoint from, PixelPoint to, CancellationToken cancellationToken)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var distance = Math.Sqrt((dx * (double)dx) + (dy * (double)dy));
        if (distance < 1)
        {
            return;
        }

        // 400 ms for short hops, growing with distance, capped at 700 ms so it never feels laggy.
        var duration = TimeSpan.FromMilliseconds(Math.Clamp(MinDuration.TotalMilliseconds + (distance * 0.25), MinDuration.TotalMilliseconds, MaxDuration.TotalMilliseconds));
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
