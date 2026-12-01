using Pet.Common.Geometry;
using Pet.Perception.Interop;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pet.Perception.Desktop;

/// <summary>A visible top-level window as seen by the Win32 enumeration (tier 1 of the scan, plan section 4.2).</summary>
/// <param name="Hwnd">Window handle.</param>
/// <param name="Title">Window title (may be empty).</param>
/// <param name="ClassName">Win32 class name.</param>
/// <param name="ProcessId">Owning process id.</param>
/// <param name="ProcessName">Owning process name without extension.</param>
/// <param name="Rect">Visible frame in physical pixels (DWM extended frame bounds).</param>
/// <param name="IsTopmost">The window has <c>WS_EX_TOPMOST</c> (taskbar, menus, overlays).</param>
/// <param name="Elevated">Its process runs as administrator and this one does not: UI Automation cannot read it.</param>
public sealed record TopLevelWindow(
    nint Hwnd,
    string Title,
    string ClassName,
    int ProcessId,
    string ProcessName,
    PixelRect Rect,
    bool IsTopmost,
    bool Elevated = false);

/// <summary>
/// Enumerates the windows a user can see, in z-order (top first): visible, not minimized, not cloaked by DWM, not
/// tool or no-activate windows, with a non-empty frame. Shell surfaces that are tool windows (taskbar, context menus,
/// Start and flyout hosts) are kept. This process's windows are skipped unless asked for.
/// </summary>
public static class TopLevelWindows
{
    /// <summary>
    /// Window classes kept even though they are tool / no-activate windows, because the user interacts with them:
    /// taskbar, classic context menus (<c>#32768</c>), Start / search / flyout hosts and XAML popups.
    /// Extend this list (and only this list) when manual testing finds another shell surface.
    /// </summary>
    public static IReadOnlySet<string> ShellClasses { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "#32768",
        "Windows.UI.Core.CoreWindow",
        "Xaml_WindowedPopupClass",
        "TopLevelWindowForOverflowXamlIsland",
        "NotifyIconOverflowWindow",
        "Microsoft.UI.Content.PopupWindowSiteBridge",
    };

    /// <summary>Visible top-level windows in z-order.</summary>
    /// <param name="within">Only windows intersecting this rectangle (null for all).</param>
    /// <param name="includeOwnProcess">Also return this process's windows.</param>
    public static IReadOnlyList<TopLevelWindow> Enumerate(PixelRect? within = null, bool includeOwnProcess = false)
    {
        var ownPid = Environment.ProcessId;
        var processes = new Dictionary<int, (string Name, bool Elevated)>();
        var result = new List<TopLevelWindow>();
        foreach (var hwnd in Win32.EnumerateTopLevel())
        {
            if (!Win32.IsVisible(hwnd) || Win32.IsMinimized(hwnd))
            {
                continue;
            }

            var className = Win32.GetClassName(hwnd);
            var exStyle = Win32.GetExStyle(hwnd);
            var hidden = exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) || exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_NOACTIVATE);
            if ((hidden && !ShellClasses.Contains(className)) || Win32.IsCloaked(hwnd))
            {
                continue;
            }

            var rect = Win32.GetFrameBounds(hwnd);
            if (rect.IsEmpty || (within is { } area && !rect.Intersects(area)))
            {
                continue;
            }

            var pid = Win32.GetProcessId(hwnd);
            if (pid == ownPid && !includeOwnProcess)
            {
                continue;
            }

            if (!processes.TryGetValue(pid, out var process))
            {
                process = (Win32.GetProcessName(pid), Win32.IsElevatedAboveUs(pid));
                processes[pid] = process;
            }

            result.Add(new TopLevelWindow(
                hwnd,
                Win32.GetTitle(hwnd),
                className,
                pid,
                process.Name,
                rect,
                exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TOPMOST),
                process.Elevated));
        }

        return result;
    }

    /// <summary>
    /// The window the user is working in: the foreground window, unless it belongs to this process (the chat bubble
    /// or a menu of the pet), in which case the top-most normal window below the topmost band, which is the window
    /// that was active before the pet took focus.
    /// </summary>
    /// <param name="windows">Windows from <see cref="Enumerate"/>.</param>
    /// <param name="preferred">A foreground window remembered by the tracker, used when it is still in the list.</param>
    public static TopLevelWindow? Foreground(IReadOnlyList<TopLevelWindow> windows, nint preferred = 0)
    {
        var current = Win32.GetForeground();
        return windows.FirstOrDefault(w => w.Hwnd == current)
            ?? windows.FirstOrDefault(w => preferred != 0 && w.Hwnd == preferred)
            ?? windows.FirstOrDefault(w => !w.IsTopmost && !ShellClasses.Contains(w.ClassName));
    }

    /// <summary>The visible frame of any window, in physical pixels (empty when it is gone).</summary>
    public static PixelRect FrameOf(nint hwnd) => Win32.IsWindow(hwnd) ? Win32.GetFrameBounds(hwnd) : default;

    /// <summary>True when the handle still names a window.</summary>
    public static bool Exists(nint hwnd) => Win32.IsWindow(hwnd);

    /// <summary>
    /// True when <see cref="Enumerate"/> would list the window: visible, not minimized or cloaked, not a tool window
    /// (unless a shell surface), with a frame, and not of this process. Tooltips and hidden helper windows are not.
    /// </summary>
    public static bool IsListed(nint hwnd)
    {
        if (!Win32.IsWindow(hwnd) || !Win32.IsVisible(hwnd) || Win32.IsMinimized(hwnd) || Win32.IsCloaked(hwnd))
        {
            return false;
        }

        var exStyle = Win32.GetExStyle(hwnd);
        var hidden = exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) || exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_NOACTIVATE);
        return (!hidden || ShellClasses.Contains(Win32.GetClassName(hwnd)))
            && !Win32.GetFrameBounds(hwnd).IsEmpty
            && Win32.GetProcessId(hwnd) != Environment.ProcessId;
    }

    /// <summary>True when the window exists and is minimized.</summary>
    public static bool IsMinimized(nint hwnd) => Win32.IsWindow(hwnd) && Win32.IsMinimized(hwnd);

    /// <summary>Title and process name of a window (empty strings when it is gone).</summary>
    public static (string Title, string Process) Describe(nint hwnd) =>
        Win32.IsWindow(hwnd) ? (Win32.GetTitle(hwnd), Win32.GetProcessName(Win32.GetProcessId(hwnd))) : (string.Empty, string.Empty);

    /// <summary>
    /// True when the taskbar is set to auto-hide and is out of view on <paramref name="monitor"/>: its window is missing
    /// from <paramref name="windows"/> or shows less than half its 48 px height (a hidden taskbar leaves a strip of a few
    /// pixels at the screen edge). Start and the taskbar buttons are then not on screen.
    /// </summary>
    /// <param name="windows">Windows from <see cref="Enumerate"/>.</param>
    /// <param name="monitor">The monitor the taskbar belongs to.</param>
    public static bool TaskbarHidden(IReadOnlyList<TopLevelWindow> windows, MonitorInfo monitor)
    {
        if (!Win32.IsTaskbarAutoHide())
        {
            return false;
        }

        var shown = windows.FirstOrDefault(w => w.ClassName == "Shell_TrayWnd")?.Rect.Intersect(monitor.Bounds) ?? default;
        return Math.Min(shown.Width, shown.Height) < ScreenGeometry.ToPixels(24, monitor.Dpi);
    }

    /// <summary>The primary monitor (bounds, work area, DPI).</summary>
    public static MonitorInfo PrimaryMonitor() => Win32.PrimaryMonitor();
}
