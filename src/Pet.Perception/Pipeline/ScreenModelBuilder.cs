using System.Diagnostics;
using Pet.Common.Geometry;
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
    /// <summary>Longest name taken from OCR for an unnamed element.</summary>
    private const int MaxOcrNameLength = 60;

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
        var area = ResolveArea(scope, monitor);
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
            TaskbarHidden = TopLevelWindows.TaskbarHidden(visible, monitor),
            CapturedAt = startedAt,
            ScanElapsed = clock.Elapsed,
        };
    }

    /// <summary>
    /// The windows of <paramref name="scope"/> without any UI Automation (cheap Win32 enumeration only): enough for
    /// <see cref="ScopeFilter"/> to know what to black out in a close-up taken between observations.
    /// </summary>
    /// <exception cref="ScopeUnavailableException">The scope cannot be resolved.</exception>
    public static ScreenModel BuildWindows(Scope scope)
    {
        var monitor = TopLevelWindows.PrimaryMonitor();
        var area = ResolveArea(scope, monitor);
        var windows = TopLevelWindows.Enumerate(area).Select((w, z) => new WindowInfo
        {
            Id = $"w{z + 1}",
            Hwnd = w.Hwnd,
            Title = w.Title,
            Process = w.ProcessName,
            ProcessId = w.ProcessId,
            ClassName = w.ClassName,
            Rect = w.Rect,
            Z = z,
        }).ToList();
        return new ScreenModel
        {
            Monitor = new MonitorSummary(monitor.Bounds.Width, monitor.Bounds.Height, monitor.Dpi),
            Scope = scope,
            Area = area,
            Windows = windows,
            CapturedAt = DateTimeOffset.Now,
        };
    }

    private static PixelRect ResolveArea(Scope scope, MonitorInfo monitor) =>
        scope.Resolve(monitor.Bounds, hwnd => TopLevelWindows.Exists(hwnd) ? TopLevelWindows.FrameOf(hwnd) : null)
            ?? throw new ScopeUnavailableException(scope is Scope.Window
                ? "The picked window is closed or off the primary monitor."
                : "The scope is not on the primary monitor.");

    /// <summary>
    /// Adds the text local OCR read from the observation's redacted frame (plan section 4.4 a): the lines themselves, and
    /// a name for every element that has none when OCR lines sit inside its rectangle (custom-drawn buttons, unlabeled
    /// list items). Element ids are not touched, so a control keeps its id across scans with and without OCR.
    /// </summary>
    /// <param name="model">The filtered model of the observation.</param>
    /// <param name="lines">The OCR lines (physical screen pixels), or null when OCR did not run.</param>
    public static ScreenModel WithText(ScreenModel model, IReadOnlyList<TextLine>? lines)
    {
        if (lines is null)
        {
            return model;
        }

        var windows = model.Windows.Select(window => window.Elements.Any(e => e.Name.Length == 0)
            ? window with { Elements = [.. window.Elements.Select(e => e.Name.Length == 0 ? Name(e, lines) : e)] }
            : window).ToList();
        return model with { Windows = windows, Text = lines };
    }

    private static UiElementInfo Name(UiElementInfo element, IReadOnlyList<TextLine> lines)
    {
        var inside = lines
            .Where(l => Inside(l.Rect, element.Rect))
            .OrderBy(l => l.Rect.Top)
            .ThenBy(l => l.Rect.Left)
            .Select(l => l.Text)
            .ToList();
        if (inside.Count == 0)
        {
            return element;
        }

        var name = string.Join(' ', inside);
        return element with { Name = name.Length <= MaxOcrNameLength ? name : name[..MaxOcrNameLength].TrimEnd() };
    }

    /// <summary>At least 80 % of the line's area lies inside the element.</summary>
    private static bool Inside(PixelRect line, PixelRect element)
    {
        var shared = line.Intersect(element);
        return !shared.IsEmpty && (long)shared.Width * shared.Height * 5 >= (long)line.Width * line.Height * 4;
    }
}
