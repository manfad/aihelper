using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pet.Common.Perception;

namespace Pet.Engine.Verification;

/// <summary>
/// A short hash of what a <see cref="ScreenModel"/> says is on screen: the scope area, the foreground window, every
/// window's handle, title and frame, and (for windows walked completely) every element's id, rectangle and state
/// (enabled, offscreen, toggle, selected, value). Two scans of an unchanged screen give the same fingerprint; any
/// window, page, menu or control-state change gives another. Windows whose walk timed out or was truncated contribute
/// only their frame, so a partial walk does not look like a change, and so does the taskbar, whose clock and tray icons
/// change on their own. Values are hashed, never kept.
/// </summary>
public static class ScreenFingerprint
{
    private static readonly HashSet<string> SelfUpdatingClasses = new(StringComparer.Ordinal) { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    /// <summary>The fingerprint of <paramref name="screen"/> (hex).</summary>
    public static string Of(ScreenModel screen)
    {
        var text = new StringBuilder(4096);
        Append(text, $"area {screen.Area}");
        if (screen.Foreground is { } foreground)
        {
            Append(text, $"fg {foreground.Hwnd} {foreground.Title}");
        }

        foreach (var window in screen.Windows.OrderBy(w => w.Z))
        {
            Append(text, $"w {window.Hwnd} {window.Title} {window.Rect}");
            if (window.TimedOut || window.Truncated || SelfUpdatingClasses.Contains(window.ClassName))
            {
                continue;
            }

            foreach (var e in window.Elements)
            {
                Append(text, $"e {e.Id} {e.Rect} {e.Enabled} {e.Offscreen} {e.ToggleState} {e.IsSelected} {e.Value}");
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())).AsSpan(0, 12));
    }

    private static void Append(StringBuilder text, FormattableString line) =>
        text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');
}
