using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>A line of text with its top-left at a screen point.</summary>
/// <param name="At">Top-left corner in physical screen pixels.</param>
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

    /// <inheritdoc />
    public override void Draw(DrawingContext dc, OverlaySpace space) =>
        OverlayLabel.Draw(dc, OverlayLabel.Format(Text, Size, Foreground, space), space.ToDips(At), Background, Padding);
}
