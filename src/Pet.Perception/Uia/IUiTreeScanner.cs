using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Privacy;

namespace Pet.Perception.Uia;

/// <summary>What to scan.</summary>
public sealed record UiScanRequest
{
    /// <summary>The observation scope.</summary>
    public Scope Scope { get; init; } = Scope.WholeScreen;

    /// <summary>The scope resolved to screen pixels; windows and elements outside it are ignored.</summary>
    public PixelRect Area { get; init; }

    /// <summary>The window the user is working in (walked deeply).</summary>
    public nint Foreground { get; init; }

    /// <summary>Windows that appeared recently (menus, dialogs), also walked deeply.</summary>
    public IReadOnlySet<nint> RecentWindows { get; init; } = new HashSet<nint>();

    /// <summary>
    /// Returns true for windows whose UI tree must not be read at all (exclusion list), given process name and
    /// title. Such windows are still listed, without elements, so their rectangles can be blacked out.
    /// </summary>
    public Func<string, string, bool>? SkipWalk { get; init; }
}

/// <summary>Scanner output: the visible top-level windows with their elements, plus timing.</summary>
/// <param name="Windows">Windows in z-order with ids, foreground flag and kept elements.</param>
/// <param name="Elapsed">Time spent scanning.</param>
public sealed record UiScanResult(IReadOnlyList<WindowInfo> Windows, TimeSpan Elapsed);

/// <summary>Where an element is now.</summary>
/// <param name="Rect">Its bounding rectangle, physical pixels (empty when it has none).</param>
/// <param name="Offscreen">UI Automation reports it scrolled or clipped out of view.</param>
public sealed record UiElementLocation(PixelRect Rect, bool Offscreen);

/// <summary>
/// Reads the UI Automation tree of the visible windows in a scope. Swappable (managed UIA in M1, COM UIA later).
/// Implementations never run on the caller's (UI) thread and stop when the permit is revoked.
/// </summary>
public interface IUiTreeScanner
{
    /// <summary>Scans the windows described by <paramref name="request"/>.</summary>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    /// <exception cref="TimeoutException">The scan exceeded its hard limit.</exception>
    Task<UiScanResult> ScanAsync(UiScanRequest request, CapturePermit permit);

    /// <summary>
    /// Finds one element of the last scan again, cheaply (plan section 5.4: a moved window re-fetches the target's
    /// rectangle by its <see cref="ElementRef"/>): its current rectangle and offscreen flag, or null when it is gone. No full
    /// scan; at most a walk of <paramref name="window"/> when the element is not remembered.
    /// </summary>
    /// <param name="element">The element's stable id.</param>
    /// <param name="window">The top-level window it lives in.</param>
    /// <param name="permit">Capture permission.</param>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    /// <exception cref="TimeoutException">The lookup exceeded its limit.</exception>
    Task<UiElementLocation?> LocateAsync(ElementRef element, nint window, CapturePermit permit);
}
