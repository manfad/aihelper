using System.Windows;
using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>A rectangle with optional fill, stroke and a small label at its top-left corner.</summary>
/// <param name="Rect">Screen rectangle in physical pixels.</param>
public sealed record OverlayRect(PixelRect Rect) : OverlayShape
{
    /// <summary>Interior fill (null for none).</summary>
    public Brush? Fill { get; init; }

    /// <summary>Outline brush (null for none).</summary>
    public Brush? Stroke { get; init; }

    /// <summary>Outline thickness in DIPs.</summary>
    public double StrokeThickness { get; init; } = 1;

    /// <summary>Dashed outline.</summary>
    public bool Dashed { get; init; }

    /// <summary>Label text (null for none). Drawn just above the rectangle, or inside it at the top of the surface.</summary>
    public string? Label { get; init; }

    /// <summary>Label text brush.</summary>
    public Brush LabelForeground { get; init; } = Brushes.White;

    /// <summary>Label plate brush (null for none); defaults to the stroke brush.</summary>
    public Brush? LabelBackground { get; init; }

    /// <summary>Label font size in DIPs.</summary>
    public double LabelSize { get; init; } = 10;

    /// <inheritdoc />
    public override void Draw(DrawingContext dc, OverlaySpace space)
    {
        var rect = space.ToDips(Rect);
        Pen? pen = null;
        if (Stroke is not null)
        {
            pen = new Pen(Stroke, StrokeThickness);
            if (Dashed)
            {
                pen.DashStyle = DashStyles.Dash;
            }

            pen.Freeze();
        }

        // Inset by half the pen so the outline sits inside the element, matching what UIA reported.
        var inset = pen is null ? rect : Deflate(rect, StrokeThickness / 2);
        dc.DrawRectangle(Fill, pen, inset);

        if (string.IsNullOrEmpty(Label))
        {
            return;
        }

        var text = OverlayLabel.Format(Label, LabelSize, LabelForeground, space);
        const double padding = 1.5;
        var plateHeight = text.Height + (2 * padding);
        var y = rect.Top - plateHeight >= 0 ? rect.Top - plateHeight : rect.Top;
        OverlayLabel.Draw(dc, text, new Point(rect.Left, y), LabelBackground ?? Stroke, padding);
    }

    private static Rect Deflate(Rect rect, double by) =>
        rect.Width > 2 * by && rect.Height > 2 * by
            ? new Rect(rect.X + by, rect.Y + by, rect.Width - (2 * by), rect.Height - (2 * by))
            : rect;
}
