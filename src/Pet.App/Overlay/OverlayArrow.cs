using System.Windows;
using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>A straight arrow from one screen point to another, with a filled head at <see cref="To"/>.</summary>
/// <param name="From">Tail, in physical screen pixels.</param>
/// <param name="To">Tip, in physical screen pixels.</param>
public sealed record OverlayArrow(PixelPoint From, PixelPoint To) : OverlayShape
{
    /// <summary>Line and head brush.</summary>
    public Brush Stroke { get; init; } = Brushes.White;

    /// <summary>Line thickness in DIPs.</summary>
    public double StrokeThickness { get; init; } = 3;

    /// <summary>Head length in DIPs.</summary>
    public double HeadLength { get; init; } = 12;

    /// <summary>Optional halo under the line for contrast on busy backgrounds (null for none).</summary>
    public Brush? Halo { get; init; }

    /// <inheritdoc />
    public override void Draw(DrawingContext dc, OverlaySpace space)
    {
        var from = space.ToDips(From);
        var to = space.ToDips(To);
        var direction = to - from;
        if (direction.Length < 1)
        {
            return;
        }

        direction.Normalize();
        var normal = new Vector(-direction.Y, direction.X);
        var headBase = to - (direction * HeadLength);
        var head = new StreamGeometry();
        using (var context = head.Open())
        {
            context.BeginFigure(to, isFilled: true, isClosed: true);
            context.LineTo(headBase + (normal * HeadLength * 0.5), isStroked: true, isSmoothJoin: false);
            context.LineTo(headBase - (normal * HeadLength * 0.5), isStroked: true, isSmoothJoin: false);
        }

        head.Freeze();
        if (Halo is not null)
        {
            var haloPen = new Pen(Halo, StrokeThickness + 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            haloPen.Freeze();
            dc.DrawLine(haloPen, from, headBase);
            dc.DrawGeometry(Halo, haloPen, head);
        }

        var pen = new Pen(Stroke, StrokeThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Flat };
        pen.Freeze();
        dc.DrawLine(pen, from, headBase);
        dc.DrawGeometry(Stroke, null, head);
    }
}
