using System.Windows.Media;

namespace Pet.App.Views.Controls;

/// <summary>
/// Line icons for small buttons (the <c>IconButton</c> style strokes them with the theme's ink brush, the
/// <c>AccentIconButton</c> style with the text-on-accent brush). Each one is drawn in a 14 × 14 box and frozen, so one
/// instance serves every button.
/// </summary>
public static class Icons
{
    /// <summary>Copy: two overlapping rectangles.</summary>
    public static Geometry Copy { get; } = Create("M5,5 H12.5 V12.5 H5 Z M2,9.5 V2 H9.5");

    /// <summary>Run: a right-pointing triangle.</summary>
    public static Geometry Run { get; } = Create("M4,2 L12,7 L4,12 Z");

    /// <summary>Open: an arrow leaving a box.</summary>
    public static Geometry Open { get; } = Create("M11.5,8.5 V12.5 H1.5 V2.5 H5.5 M8,1.5 H12.5 V6 M12.5,1.5 L6.5,7.5");

    /// <summary>Done: a check mark.</summary>
    public static Geometry Check { get; } = Create("M2.5,7.5 L5.5,10.5 L11.5,3.5");

    /// <summary>Close or hide: a cross.</summary>
    public static Geometry Close { get; } = Create("M3.5,3.5 L10.5,10.5 M10.5,3.5 L3.5,10.5");

    /// <summary>Pause: two upright bars.</summary>
    public static Geometry Pause { get; } = Create("M5,3 V11 M9,3 V11");

    /// <summary>Resume: a right-pointing triangle, a little smaller than <see cref="Run"/> so it matches <see cref="Stop"/>.</summary>
    public static Geometry Play { get; } = Create("M4.5,3 L11,7 L4.5,11 Z");

    /// <summary>Stop: a square.</summary>
    public static Geometry Stop { get; } = Create("M3.5,3.5 H10.5 V10.5 H3.5 Z");

    /// <summary>Next: a triangle against a bar.</summary>
    public static Geometry Next { get; } = Create("M3.5,3 L9,7 L3.5,11 Z M10.5,3 V11");

    /// <summary>Send: an arrow pointing up.</summary>
    public static Geometry Send { get; } = Create("M7,11.5 V2.5 M3,6.5 L7,2.5 L11,6.5");

    /// <summary>A menu that opens below: a chevron pointing down.</summary>
    public static Geometry ChevronDown { get; } = Create("M3.5,5.5 L7,9 L10.5,5.5");

    private static Geometry Create(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
