using System.Windows;
using System.Windows.Media;
using Pet.Common.Geometry;

namespace Pet.App.Overlay;

/// <summary>
/// Something an <see cref="Views.OverlayWindow"/> draws. Shapes are positioned in physical screen pixels and draw
/// themselves, so the overlay never needs to know which shapes exist: a new shape (ring, arrow) is one new file.
/// </summary>
public abstract record OverlayShape
{
    /// <summary>Draws the shape onto the overlay surface.</summary>
    public abstract void Draw(DrawingContext dc, OverlaySpace space);
}

/// <summary>The overlay surface: which screen area it covers and at what DPI, with conversions to its DIPs.</summary>
/// <param name="Bounds">Covered screen area in physical pixels.</param>
/// <param name="Dpi">Surface DPI.</param>
public sealed record OverlaySpace(PixelRect Bounds, uint Dpi)
{
    /// <summary>The whole surface in DIPs.</summary>
    public Rect Surface => ToDips(Bounds);

    /// <summary>Physical pixels per DIP (for text rendering).</summary>
    public double PixelsPerDip => ScreenGeometry.Scale(Dpi);

    /// <summary>A screen rectangle in surface DIPs.</summary>
    public Rect ToDips(PixelRect rect)
    {
        var dips = ScreenGeometry.ToDips(rect, Bounds.Location, Dpi);
        return new Rect(dips.X, dips.Y, Math.Max(0, dips.Width), Math.Max(0, dips.Height));
    }

    /// <summary>A screen point in surface DIPs.</summary>
    public Point ToDips(PixelPoint point)
    {
        var dips = ScreenGeometry.ToDips(point, Bounds.Location, Dpi);
        return new Point(dips.X, dips.Y);
    }
}
