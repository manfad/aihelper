using System.Runtime.InteropServices;
using Pet.Common.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Security;
using Windows.Win32.System.StationsAndDesktops;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pet.Perception.Interop;

/// <summary>
/// Plain Win32 queries about top-level windows and monitors, built on CsWin32. Every coordinate is in physical
/// pixels and handles are <see cref="nint"/>, so CsWin32 types stay inside this folder. Thread-agnostic.
/// </summary>
internal static class Win32
{
    /// <summary>All top-level windows in z-order (top first), visible or not.</summary>
    public static List<nint> EnumerateTopLevel()
    {
        var handles = new List<nint>(256);
        PInvoke.EnumWindows(
            (hwnd, _) =>
            {
                handles.Add(hwnd);
                return true;
            },
            default);
        return handles;
    }

    /// <summary>True when the handle still names a window.</summary>
    public static bool IsWindow(nint hwnd) => PInvoke.IsWindow((HWND)hwnd);

    /// <summary>True when the window has <c>WS_VISIBLE</c> (it may still be cloaked or off-screen).</summary>
    public static bool IsVisible(nint hwnd) => PInvoke.IsWindowVisible((HWND)hwnd);

    /// <summary>True when the window is minimized.</summary>
    public static bool IsMinimized(nint hwnd) => PInvoke.IsIconic((HWND)hwnd);

    /// <summary>True when the window's thread has not pumped messages for a while.</summary>
    public static bool IsHung(nint hwnd) => PInvoke.IsHungAppWindow((HWND)hwnd);

    /// <summary>True when DWM hides the window (other virtual desktop, suspended UWP app, closed Start menu, ...).</summary>
    public static unsafe bool IsCloaked(nint hwnd)
    {
        uint cloaked = 0;
        var hr = PInvoke.DwmGetWindowAttribute((HWND)hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint));
        return hr.Succeeded && cloaked != 0;
    }

    /// <summary>
    /// The visible frame of a window: DWM extended frame bounds (no invisible resize borders on Windows 10/11),
    /// falling back to <c>GetWindowRect</c>.
    /// </summary>
    public static unsafe PixelRect GetFrameBounds(nint hwnd)
    {
        RECT rect = default;
        var hr = PInvoke.DwmGetWindowAttribute(
            (HWND)hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &rect, (uint)sizeof(RECT));
        if (hr.Failed && !PInvoke.GetWindowRect((HWND)hwnd, out rect))
        {
            return default;
        }

        return PixelRect.FromEdges(rect.left, rect.top, rect.right, rect.bottom);
    }

    /// <summary>The window title (empty when it has none).</summary>
    public static unsafe string GetTitle(nint hwnd)
    {
        var length = PInvoke.GetWindowTextLength((HWND)hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new char[length + 1];
        fixed (char* chars = buffer)
        {
            var copied = PInvoke.GetWindowText((HWND)hwnd, chars, buffer.Length);
            return new string(chars, 0, Math.Max(0, copied));
        }
    }

    /// <summary>The window class name.</summary>
    public static string GetClassName(nint hwnd)
    {
        Span<char> buffer = stackalloc char[256];
        var length = PInvoke.GetClassName((HWND)hwnd, buffer);
        return length > 0 ? new string(buffer[..length]) : string.Empty;
    }

    /// <summary>Extended window style bits.</summary>
    public static WINDOW_EX_STYLE GetExStyle(nint hwnd) =>
        (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLong((HWND)hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

    /// <summary>Id of the process that owns the window.</summary>
    public static unsafe int GetProcessId(nint hwnd)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId((HWND)hwnd, &pid);
        return (int)pid;
    }

    /// <summary>The top-level ancestor of a window (itself when it is top-level).</summary>
    public static nint GetRoot(nint hwnd) => PInvoke.GetAncestor((HWND)hwnd, GET_ANCESTOR_FLAGS.GA_ROOT);

    /// <summary>The current foreground window, or zero.</summary>
    public static nint GetForeground() => PInvoke.GetForegroundWindow();

    /// <summary>
    /// Process image name without extension, via <c>QueryFullProcessImageName</c> with limited-query access (which
    /// also works for elevated processes). Falls back to <see cref="System.Diagnostics.Process"/>.
    /// </summary>
    public static unsafe string GetProcessName(int pid)
    {
        if (pid <= 0)
        {
            return string.Empty;
        }

        var handle = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (!handle.IsNull)
        {
            try
            {
                var buffer = stackalloc char[1024];
                uint size = 1024;
                if (PInvoke.QueryFullProcessImageName(handle, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, &size))
                {
                    return Path.GetFileNameWithoutExtension(new string(buffer, 0, (int)size));
                }
            }
            finally
            {
                PInvoke.CloseHandle(handle);
            }
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// True when the process runs elevated (as administrator) and this process does not, so UI Automation cannot read
    /// its windows (plan section 4.2). Reads the process token's <c>TokenElevation</c> with limited-query access; a process
    /// that refuses even that is treated as elevated. False when this process is elevated itself or the answer is unknown.
    /// </summary>
    public static unsafe bool IsElevatedAboveUs(int pid)
    {
        if (pid <= 0 || Environment.IsPrivilegedProcess)
        {
            return false;
        }

        var process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (process.IsNull)
        {
            return Marshal.GetLastPInvokeError() == (int)WIN32_ERROR.ERROR_ACCESS_DENIED;
        }

        try
        {
            HANDLE token;
            if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, &token))
            {
                return Marshal.GetLastPInvokeError() == (int)WIN32_ERROR.ERROR_ACCESS_DENIED;
            }

            try
            {
                TOKEN_ELEVATION elevation;
                uint size;
                return PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), &size)
                    && elevation.TokenIsElevated != 0;
            }
            finally
            {
                PInvoke.CloseHandle(token);
            }
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }

    /// <summary>
    /// True when the desktop receiving input is the normal one ("Default"). While a UAC prompt or the lock screen is up, the
    /// input desktop is the secure desktop: opening it is refused (access denied) or its name differs (plan section 3.1).
    /// Other failures answer true, so an odd environment never blinds the pet.
    /// </summary>
    public static unsafe bool InputDesktopIsDefault()
    {
        var desktop = PInvoke.OpenInputDesktop(0, false, DESKTOP_ACCESS_FLAGS.DESKTOP_READOBJECTS);
        if (desktop.IsNull)
        {
            return Marshal.GetLastPInvokeError() != (int)WIN32_ERROR.ERROR_ACCESS_DENIED;
        }

        try
        {
            const int capacity = 64;
            var name = stackalloc char[capacity];
            uint needed;
            if (!PInvoke.GetUserObjectInformation((HANDLE)desktop.Value, USER_OBJECT_INFORMATION_INDEX.UOI_NAME, name, capacity * sizeof(char), &needed))
            {
                return true;
            }

            return string.Equals(new string(name), "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            PInvoke.CloseDesktop(desktop);
        }
    }

    /// <summary>True when the taskbar is set to hide automatically (it slides out of view until the pointer reaches it).</summary>
    public static bool IsTaskbarAutoHide()
    {
        var data = new AppBarData { Size = (uint)Marshal.SizeOf<AppBarData>() };
        return (SHAppBarMessage(AbmGetState, ref data) & AbsAutoHide) != 0;
    }

    /// <summary>The primary monitor: bounds, work area and effective DPI.</summary>
    public static MonitorInfo PrimaryMonitor()
    {
        var monitor = PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(monitor, ref info);
        var dpi = PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded
            ? dpiX
            : ScreenGeometry.BaseDpi;
        return new MonitorInfo(
            PixelRect.FromEdges(info.rcMonitor.left, info.rcMonitor.top, info.rcMonitor.right, info.rcMonitor.bottom),
            PixelRect.FromEdges(info.rcWork.left, info.rcWork.top, info.rcWork.right, info.rcWork.bottom),
            dpi);
    }

    // SHAppBarMessage by hand: CsWin32 generates APPBARDATA only for a fixed CPU architecture, and this project is AnyCPU.
    private const uint AbmGetState = 0x4;
    private const nuint AbsAutoHide = 0x1;

    [DllImport("shell32.dll")]
    private static extern nuint SHAppBarMessage(uint message, ref AppBarData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public uint Size;
        public nint Window;
        public uint CallbackMessage;
        public uint Edge;
        public RECT Rect;
        public nint Param;
    }
}
