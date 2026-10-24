using System.Windows;
using System.Windows.Interop;
using Pet.Common.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pet.App.Interop;

/// <summary>
/// Plain Win32 helpers for top-level windows, built on CsWin32. Every coordinate is in physical pixels.
/// Window handles are exposed as <see cref="nint"/> so CsWin32 types stay inside this folder.
/// </summary>
internal static class NativeWindow
{
    /// <summary>The HWND behind a WPF window (zero before SourceInitialized).</summary>
    public static nint HandleOf(Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>Window rectangle in physical pixels.</summary>
    public static PixelRect GetRect(nint hwnd)
    {
        PInvoke.GetWindowRect((HWND)hwnd, out var rect);
        return PixelRect.FromEdges(rect.left, rect.top, rect.right, rect.bottom);
    }

    /// <summary>Moves a window without resizing, re-ordering or activating it.</summary>
    public static void MoveTo(nint hwnd, PixelPoint location) =>
        PInvoke.SetWindowPos(
            (HWND)hwnd,
            HWND.Null,
            location.X,
            location.Y,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    /// <summary>Moves and sizes a window to <paramref name="bounds"/> in the topmost band without activating it.</summary>
    public static void SetTopmostBounds(nint hwnd, PixelRect bounds) =>
        PInvoke.SetWindowPos(
            (HWND)hwnd,
            HWND.HWND_TOPMOST,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    /// <summary>The monitor that contains most of the window (nearest if it is off-screen).</summary>
    public static MonitorInfo MonitorOf(nint hwnd) =>
        Describe(PInvoke.MonitorFromWindow((HWND)hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST));

    /// <summary>The monitor that contains <paramref name="point"/> (nearest if none does).</summary>
    public static MonitorInfo MonitorAt(PixelPoint point) =>
        Describe(PInvoke.MonitorFromPoint(new System.Drawing.Point(point.X, point.Y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST));

    /// <summary>The primary monitor.</summary>
    public static MonitorInfo PrimaryMonitor() =>
        Describe(PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY));

    /// <summary>Mouse cursor position in physical pixels.</summary>
    public static PixelPoint CursorPosition()
    {
        PInvoke.GetCursorPos(out var point);
        return new PixelPoint(point.X, point.Y);
    }

    /// <summary>DPI of the monitor the window is currently on.</summary>
    public static uint DpiOf(nint hwnd) => PInvoke.GetDpiForWindow((HWND)hwnd);

    /// <summary>Hides the window from the taskbar and Alt+Tab.</summary>
    public static void MakeToolWindow(nint hwnd) => SetExStyle(hwnd, WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, true);

    /// <summary>Clicking the window does not take focus away from the user's app.</summary>
    public static void MakeNoActivate(nint hwnd) => SetExStyle(hwnd, WINDOW_EX_STYLE.WS_EX_NOACTIVATE, true);

    /// <summary>
    /// Sets or clears <c>WS_EX_TRANSPARENT</c> so mouse input passes through the window.
    /// Only that bit changes; <c>WS_EX_LAYERED</c> (WPF transparency) is left intact.
    /// </summary>
    public static void SetClickThrough(nint hwnd, bool on) => SetExStyle(hwnd, WINDOW_EX_STYLE.WS_EX_TRANSPARENT, on);

    /// <summary>
    /// Keeps the window out of screenshots and screen recordings (<c>WDA_EXCLUDEFROMCAPTURE</c>, Windows 10 2004+; falls
    /// back to <c>WDA_MONITOR</c>, where the window shows as black, on older builds), or shows it in them again
    /// (<c>WDA_NONE</c>). Use it through <see cref="OwnWindows"/>.
    /// </summary>
    /// <returns>True when the affinity was applied.</returns>
    public static bool SetHiddenFromCapture(nint hwnd, bool hidden) => hidden
        ? PInvoke.SetWindowDisplayAffinity((HWND)hwnd, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE)
            || PInvoke.SetWindowDisplayAffinity((HWND)hwnd, WINDOW_DISPLAY_AFFINITY.WDA_MONITOR)
        : PInvoke.SetWindowDisplayAffinity((HWND)hwnd, WINDOW_DISPLAY_AFFINITY.WDA_NONE);

    /// <summary>
    /// True when a visible window without <c>WS_EX_TOPMOST</c> sits above <paramref name="hwnd"/> in the z-order,
    /// meaning the window has lost its topmost position (walks <c>GetWindow(GW_HWNDPREV)</c>).
    /// </summary>
    public static bool IsBelowNonTopmostWindow(nint hwnd)
    {
        for (var above = PInvoke.GetWindow((HWND)hwnd, GET_WINDOW_CMD.GW_HWNDPREV);
             !above.IsNull;
             above = PInvoke.GetWindow(above, GET_WINDOW_CMD.GW_HWNDPREV))
        {
            if (PInvoke.IsWindowVisible(above) && !GetExStyle(above).HasFlag(WINDOW_EX_STYLE.WS_EX_TOPMOST))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts the window back in the topmost band without moving, sizing or activating it.</summary>
    public static void ReassertTopmost(nint hwnd) =>
        PInvoke.SetWindowPos(
            (HWND)hwnd,
            HWND.HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);

    /// <summary>True while either Ctrl key is physically held down.</summary>
    public static bool IsControlKeyDown() => (PInvoke.GetAsyncKeyState((int)VIRTUAL_KEY.VK_CONTROL) & 0x8000) != 0;

    /// <summary>
    /// True when another app is running full screen on the same monitor as <paramref name="hwnd"/>.
    /// Uses <c>SHQueryUserNotificationState</c> (busy / D3D full screen / presentation mode). For the generic
    /// "busy" state the foreground window must also cover the whole monitor and be neither maximized nor the
    /// desktop (<c>Progman</c> / <c>WorkerW</c>), because the shell reports busy for some non-fullscreen cases.
    /// </summary>
    public static bool IsFullscreenAppOnMonitorOf(nint hwnd)
    {
        if (PInvoke.SHQueryUserNotificationState(out var state).Failed)
        {
            return false;
        }

        if (state is not (QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
            or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
            or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE))
        {
            return false;
        }

        var foreground = PInvoke.GetForegroundWindow();
        if (foreground.IsNull || IsOwnProcess(foreground))
        {
            return false;
        }

        var monitor = PInvoke.MonitorFromWindow((HWND)hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.MonitorFromWindow(foreground, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST) != monitor)
        {
            return false;
        }

        if (state != QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY)
        {
            return true;
        }

        return !PInvoke.IsZoomed(foreground)
            && !IsDesktopClass(foreground)
            && GetRect(foreground).Contains(Describe(monitor).Bounds);
    }

    private static bool IsDesktopClass(HWND hwnd)
    {
        Span<char> buffer = stackalloc char[64];
        var length = PInvoke.GetClassName(hwnd, buffer);
        var name = buffer[..Math.Max(0, length)];
        return name.SequenceEqual("Progman") || name.SequenceEqual("WorkerW");
    }

    private static unsafe bool IsOwnProcess(HWND hwnd)
    {
        uint pid;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        return pid == (uint)Environment.ProcessId;
    }

    private static WINDOW_EX_STYLE GetExStyle(HWND hwnd) =>
        (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

    private static void SetExStyle(nint hwnd, WINDOW_EX_STYLE flag, bool on)
    {
        var current = GetExStyle((HWND)hwnd);
        var next = on ? current | flag : current & ~flag;
        if (next != current)
        {
            PInvoke.SetWindowLongPtr((HWND)hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (nint)(uint)next);
        }
    }

    private static MonitorInfo Describe(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(monitor, ref info);
        var dpi = PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded
            ? dpiX
            : ScreenGeometry.BaseDpi;
        return new MonitorInfo(
            PixelRect.FromEdges(info.rcMonitor.left, info.rcMonitor.top, info.rcMonitor.right, info.rcMonitor.bottom),
            PixelRect.FromEdges(info.rcWork.left, info.rcWork.top, info.rcWork.right, info.rcWork.bottom),
            dpi);
    }
}
