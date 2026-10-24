using System.Windows.Media;

namespace Pet.App.Views.Settings;

/// <summary>
/// Line icons for the settings window's section nav, one per section. Each one is drawn in a 14 × 14 box (like
/// <see cref="Controls.Icons"/>) and frozen; the nav strokes it with the item's ink, so it follows the theme and the
/// selection.
/// </summary>
public static class SectionIcons
{
    /// <summary>Provider: a cloud.</summary>
    public static Geometry Provider { get; } =
        Create("M4,11.5 H10.5 A2.5,2.5 0 0 0 10.5,6.5 A3.5,3.5 0 0 0 3.8,7.2 A2.2,2.2 0 0 0 4,11.5 Z");

    /// <summary>Privacy: a shield.</summary>
    public static Geometry Privacy { get; } =
        Create("M7,1.5 L12,3.5 V7 C12,10 9.8,11.8 7,12.5 C4.2,11.8 2,10 2,7 V3.5 Z");

    /// <summary>Actions: a lightning bolt.</summary>
    public static Geometry Actions { get; } = Create("M8,1.5 L3,8 H7 L6,12.5 L11,6 H7 Z");

    /// <summary>Pet: a cat's head (ears, eyes and a small mouth).</summary>
    public static Geometry Pet { get; } =
        Create("M2.5,6 L2,1.5 L5.2,3.6 C6.4,3.3 7.6,3.3 8.8,3.6 L12,1.5 L11.5,6 C12.3,9.8 10,12.5 7,12.5 C4,12.5 1.7,9.8 2.5,6 Z " +
               "M5,7.3 V7.8 M9,7.3 V7.8 M6.3,9.6 L7,10.2 L7.7,9.6");

    /// <summary>Appearance: a drop of paint.</summary>
    public static Geometry Appearance { get; } =
        Create("M7,1.5 C9.5,4.5 11.5,6.8 11.5,8.8 A4.5,4.5 0 0 1 2.5,8.8 C2.5,6.8 4.5,4.5 7,1.5 Z");

    /// <summary>Hotkeys: a keyboard (three keys and a space bar).</summary>
    public static Geometry Hotkeys { get; } =
        Create("M1.5,3.5 H12.5 V10.5 H1.5 Z M4,6 H4.5 M6.75,6 H7.25 M9.5,6 H10 M4.5,8.3 H9.5");

    /// <summary>Advanced: two sliders.</summary>
    public static Geometry Advanced { get; } = Create("M1.5,4 H12.5 M1.5,10 H12.5 M5,2.2 V5.8 M9,8.2 V11.8");

    private static Geometry Create(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
