using System.Windows;
using System.Windows.Media;
using Pet.App.Overlay;
using Pet.Common.Geometry;

namespace Pet.App.Pickers;

/// <summary>The look shared by the window and region pickers: dim, highlight, hint and readouts.</summary>
internal static class PickerVisuals
{
    private static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromArgb(0x73, 0x0B, 0x0A, 0x14)));
    private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x6D, 0x5B, 0xD0)));
    private static readonly Brush Plate = Freeze(new SolidColorBrush(Color.FromArgb(0xE6, 0x1F, 0x1D, 0x2B)));

    /// <summary>Dims the whole overlay except <paramref name="hole"/>.</summary>
    public static OverlayShape Mask(PixelRect? hole) => new OverlayMask(Dim, hole);

    /// <summary>Accent outline around the current selection.</summary>
    public static OverlayShape Outline(PixelRect rect) => new OverlayRect(rect) { Stroke = Accent, StrokeThickness = 3 };

    /// <summary>A readout plate (title, size) at a screen point.</summary>
    public static OverlayShape Readout(PixelPoint at, string text) =>
        new OverlayText(at, text) { Background = Accent, Size = 13 };

    /// <summary>The instruction line at the top centre of <paramref name="bounds"/>.</summary>
    public static OverlayShape Hint(PixelRect bounds, uint dpi, string text) =>
        new OverlayText(new PixelPoint(bounds.Left + (bounds.Width / 2), bounds.Top + ScreenGeometry.ToPixels(24, dpi)), text)
        {
            Background = Plate,
            Size = 14,
            Padding = 8,
            Alignment = TextAlignment.Center,
        };

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
