using Pet.Common.Geometry;

namespace Pet.Perception.Desktop;

/// <summary>
/// Shell panels that Windows draws above every always-on-top window: Start, Search, the notification centre and quick
/// settings. The pet, its ring and its arrow cannot appear over them (only uiAccess apps, signed and installed under
/// Program Files, reach that layer), so placement treats their frames as places where the pet would be invisible.
/// </summary>
public static class ShellPanels
{
    /// <summary>
    /// Processes whose visible top-level windows are such panels. A closed panel is cloaked, and
    /// <see cref="TopLevelWindows.Enumerate"/> leaves cloaked windows out. Extend this list (and only this list) when
    /// testing finds another one.
    /// </summary>
    public static IReadOnlySet<string> Processes { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchApp",
        "SearchUI",
        "ShellExperienceHost",
        "ShellHost",
    };

    /// <summary>The frames of the panels open now, in physical pixels; empty when none is open.</summary>
    public static IReadOnlyList<PixelRect> Open() =>
        [.. TopLevelWindows.Enumerate().Where(w => Processes.Contains(w.ProcessName)).Select(w => w.Rect)];
}
