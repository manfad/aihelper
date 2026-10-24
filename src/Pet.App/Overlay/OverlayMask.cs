using System.Windows;
using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>Fills the whole overlay except an optional hole (dims everything but a highlighted area).</summary>
/// <param name="Fill">The dimming brush.</param>
/// <param name="Hole">Screen rectangle left clear, or null to fill everything.</param>
public sealed record OverlayMask(Brush Fill, PixelRect? Hole = null) : OverlayShape
{
    /// <inheritdoc />
    public override void Draw(DrawingContext dc, OverlaySpace space)
    {
        var surface = space.Surface;
        if (Hole is not { } hole || hole.IsEmpty)
        {
            dc.DrawRectangle(Fill, null, surface);
            return;
        }

        var clear = Rect.Intersect(surface, space.ToDips(hole));
        if (clear.IsEmpty)
        {
            dc.DrawRectangle(Fill, null, surface);
            return;
        }

        // Four bands around the hole: above, below, left, right.
        dc.DrawRectangle(Fill, null, new Rect(surface.Left, surface.Top, surface.Width, clear.Top - surface.Top));
        dc.DrawRectangle(Fill, null, new Rect(surface.Left, clear.Bottom, surface.Width, surface.Bottom - clear.Bottom));
        dc.DrawRectangle(Fill, null, new Rect(surface.Left, clear.Top, clear.Left - surface.Left, clear.Height));
        dc.DrawRectangle(Fill, null, new Rect(clear.Right, clear.Top, surface.Right - clear.Right, clear.Height));
    }
}
