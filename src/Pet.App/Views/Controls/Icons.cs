using System.Windows.Media;

namespace Pet.App.Views.Controls;

/// <summary>
/// Line icons for small buttons (the <c>IconButton</c> style strokes them with the theme's ink brush). Each one is drawn
/// in a 14 × 14 box and frozen, so one instance serves every button.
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

    private static Geometry Create(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
