using System.Windows;
using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>
/// A rounded rectangle outline with an optional soft glow around it (a few wider, fainter strokes underneath).
/// </summary>
/// <param name="Rect">Screen rectangle in physical pixels (the outline is centred on its edge).</param>
public sealed record OverlayRoundedRect(PixelRect Rect) : OverlayShape
{
    /// <summary>Outline brush.</summary>
    public Brush Stroke { get; init; } = Brushes.White;

    /// <summary>Interior fill (null for none), drawn under the outline.</summary>
    public Brush? Fill { get; init; }

    /// <summary>Outline thickness in DIPs.</summary>
    public double StrokeThickness { get; init; } = 2;

    /// <summary>Corner radius in DIPs.</summary>
    public double CornerRadius { get; init; } = 6;

    /// <summary>Glow colour (null for none); drawn as layered strokes fading outwards.</summary>
    public Color? Glow { get; init; }

    /// <summary>How far the glow reaches beyond the outline, in DIPs.</summary>
    public double GlowWidth { get; init; } = 8;

    /// <inheritdoc />
    public override void Draw(DrawingContext dc, OverlaySpace space)
    {
        var rect = space.ToDips(Rect);
        if (Glow is { } glow && GlowWidth > 0)
        {
            const int layers = 4;
            for (var i = layers; i >= 1; i--)
            {
                var width = StrokeThickness + (2 * GlowWidth * i / layers);
                var alpha = (byte)(glow.A * 0.18 * (layers - i + 1) / layers);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, glow.R, glow.G, glow.B)), width) { LineJoin = PenLineJoin.Round };
                pen.Freeze();
                dc.DrawRoundedRectangle(null, pen, rect, CornerRadius, CornerRadius);
            }
        }

        var outline = new Pen(Stroke, StrokeThickness) { LineJoin = PenLineJoin.Round };
        outline.Freeze();
        dc.DrawRoundedRectangle(Fill, outline, rect, CornerRadius, CornerRadius);
    }
}
