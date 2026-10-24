using System.Windows;
using System.Windows.Interop;
using Pet.Common.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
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

    private static void SetExStyle(nint hwnd, WINDOW_EX_STYLE flag, bool on)
    {
        var current = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr((HWND)hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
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
