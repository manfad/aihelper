using System.Diagnostics;
using Pet.Common.Perception;
using Pet.Perception.Desktop;
using Pet.Perception.Tracking;
using Pet.Perception.Uia;
using Pet.Privacy;

namespace Pet.Perception.Pipeline;

/// <summary>The scope cannot be observed (the picked window closed, or the region is off the primary monitor).</summary>
public sealed class ScopeUnavailableException(string message) : Exception(message);

/// <summary>
/// Composes a <see cref="ScreenModel"/>: primary monitor, scope resolved to a screen rectangle, the user's working
/// window (tracker memory or z-order when the pet holds the foreground), recently appeared windows from the tracker,
/// and the UI Automation scan. The result is raw: run it through <see cref="ScopeFilter"/> before use.
/// </summary>
public sealed class ScreenModelBuilder(IUiTreeScanner scanner, WindowTracker? tracker = null, ScanLimits? limits = null)
{
    private readonly ScanLimits _limits = limits ?? new ScanLimits();

    /// <summary>Builds the model for <paramref name="scope"/>.</summary>
    /// <param name="scope">What to observe.</param>
    /// <param name="exclusions">Windows whose UI tree must not be read.</param>
    /// <param name="permit">Capture permission from the <see cref="CaptureGate"/>.</param>
    /// <exception cref="ScopeUnavailableException">The scope cannot be resolved.</exception>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    public async Task<ScreenModel> BuildAsync(Scope scope, ExclusionList exclusions, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var clock = Stopwatch.StartNew();
        var startedAt = DateTimeOffset.Now;
        var monitor = TopLevelWindows.PrimaryMonitor();
        var area = scope.Resolve(monitor.Bounds, hwnd => TopLevelWindows.Exists(hwnd) ? TopLevelWindows.FrameOf(hwnd) : null)
            ?? throw new ScopeUnavailableException(scope is Scope.Window
                ? "The picked window is closed or off the primary monitor."
                : "The scope is not on the primary monitor.");

        var visible = TopLevelWindows.Enumerate(monitor.Bounds);
        var foreground = TopLevelWindows.Foreground(visible, tracker?.LastForeground ?? 0);
        var request = new UiScanRequest
        {
            Scope = scope,
            Area = area,
            Foreground = foreground?.Hwnd ?? 0,
            RecentWindows = tracker?.RecentlyAppeared(_limits.RecentWindowAge) ?? new HashSet<nint>(),
            SkipWalk = exclusions.Excludes,
        };

        var scan = await scanner.ScanAsync(request, permit).ConfigureAwait(false);
        return new ScreenModel
        {
            Monitor = new MonitorSummary(monitor.Bounds.Width, monitor.Bounds.Height, monitor.Dpi),
            Scope = scope,
            Area = area,
            Foreground = foreground is null ? null : new ForegroundInfo(foreground.Hwnd, foreground.Title, foreground.ProcessName),
            Windows = scan.Windows,
            CapturedAt = startedAt,
            ScanElapsed = clock.Elapsed,
        };
    }
}
