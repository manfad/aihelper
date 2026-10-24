using System.Windows;
using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>A line of text anchored at a screen point.</summary>
/// <param name="At">Anchor in physical screen pixels: the top-left, top-centre or top-right per <see cref="Alignment"/>.</param>
/// <param name="Text">The text.</param>
public sealed record OverlayText(PixelPoint At, string Text) : OverlayShape
{
    /// <summary>Text brush.</summary>
    public Brush Foreground { get; init; } = Brushes.White;

    /// <summary>Backing plate brush (null for none).</summary>
    public Brush? Background { get; init; }

    /// <summary>Font size in DIPs.</summary>
    public double Size { get; init; } = 12;

    /// <summary>Plate padding in DIPs.</summary>
    public double Padding { get; init; } = 4;

    /// <summary>Which point of the text's top edge sits at <see cref="At"/>.</summary>
    public TextAlignment Alignment { get; init; } = TextAlignment.Left;

    /// <inheritdoc />
    public override void Draw(DrawingContext dc, OverlaySpace space)
    {
        var text = OverlayLabel.Format(Text, Size, Foreground, space);
        var anchor = space.ToDips(At);
        var width = text.WidthIncludingTrailingWhitespace + (2 * Padding);
        var x = Alignment switch
        {
            TextAlignment.Center => anchor.X - (width / 2),
            TextAlignment.Right => anchor.X - width,
            _ => anchor.X,
        };
        OverlayLabel.Draw(dc, text, new Point(x, anchor.Y), Background, Padding);
    }
}
