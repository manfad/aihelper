using System.Windows;
using System.Windows.Media;
using Pet.App.Overlay;
using Pet.App.Theming;
using Pet.Common.Geometry;

namespace Pet.App.Pickers;

/// <summary>
/// The look shared by the window and region pickers: dim, highlight, hint and readouts, in the colours of the theme
/// applied when the picker draws (accent outline and readout, the pill plate for the hint, a 45 % shade for the dim).
/// </summary>
internal static class PickerVisuals
{
    /// <summary>Dims the whole overlay except <paramref name="hole"/>.</summary>
    public static OverlayShape Mask(PixelRect? hole) => new OverlayMask(Faded(Darker(ThemeKeys.Ink, ThemeKeys.Canvas), 0x73), hole);

    /// <summary>Accent outline around the current selection, over the theme's highlight fill.</summary>
    public static OverlayShape Outline(PixelRect rect) =>
        new OverlayRect(rect) { Stroke = ThemeResources.Brush(ThemeKeys.Accent), Fill = ThemeResources.Brush(ThemeKeys.HighlightFill), StrokeThickness = 3 };

    /// <summary>A readout plate (title, size) at a screen point.</summary>
    public static OverlayShape Readout(PixelPoint at, string text) =>
        new OverlayText(at, text) { Background = ThemeResources.Brush(ThemeKeys.Accent), Foreground = ThemeResources.Brush(ThemeKeys.OnAccent), Size = 13 };

    /// <summary>The instruction line at the top centre of <paramref name="bounds"/>.</summary>
    public static OverlayShape Hint(PixelRect bounds, uint dpi, string text) =>
        new OverlayText(new PixelPoint(bounds.Left + (bounds.Width / 2), bounds.Top + ScreenGeometry.ToPixels(24, dpi)), text)
        {
            Background = ThemeResources.Brush(ThemeKeys.Pill),
            Foreground = ThemeResources.Brush(ThemeKeys.PillInk),
            Size = 14,
            Padding = 8,
            Alignment = TextAlignment.Center,
        };

    /// <summary>The darker of two theme colours (ink in a light theme, canvas in a dark one): the dim is always a shade.</summary>
    private static string Darker(string a, string b)
    {
        static double Light(Color c) => (0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B);
        return Light(ThemeResources.ColorOf(a)) <= Light(ThemeResources.ColorOf(b)) ? a : b;
    }

    private static Brush Faded(string key, byte alpha)
    {
        var color = ThemeResources.ColorOf(key);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}
