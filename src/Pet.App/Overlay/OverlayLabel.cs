using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Pet.App.Overlay;

/// <summary>Text drawing shared by shapes: a small label with an optional backing plate.</summary>
internal static class OverlayLabel
{
    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>Measures and lays out <paramref name="text"/>.</summary>
    public static FormattedText Format(string text, double size, Brush foreground, OverlaySpace space) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, foreground, space.PixelsPerDip);

    /// <summary>Draws <paramref name="text"/> with its top-left at <paramref name="origin"/> (DIPs).</summary>
    public static void Draw(DrawingContext dc, FormattedText text, Point origin, Brush? background, double padding)
    {
        if (background is not null)
        {
            dc.DrawRectangle(
                background,
                null,
                new Rect(origin.X, origin.Y, text.WidthIncludingTrailingWhitespace + (2 * padding), text.Height + (2 * padding)));
        }

        dc.DrawText(text, new Point(origin.X + padding, origin.Y + padding));
    }
}
