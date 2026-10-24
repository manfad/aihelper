namespace Pet.Common.Geometry;

/// <summary>
/// The single owner of coordinate math (plan section 3.5). Everything is in physical pixels;
/// WPF device-independent pixels (DIPs) are converted here at the boundary using a monitor DPI.
/// Pure functions only, so it is independent of WPF and Win32.
/// </summary>
public static class ScreenGeometry
{
    /// <summary>The DPI at which one DIP equals one physical pixel.</summary>
    public const uint BaseDpi = 96;

    /// <summary>Scale factor for a DPI (1.0 at 96 DPI, 1.5 at 144 DPI).</summary>
    public static double Scale(uint dpi) => (dpi == 0 ? BaseDpi : dpi) / (double)BaseDpi;

    /// <summary>Converts a length in DIPs to physical pixels at the given DPI.</summary>
    public static int ToPixels(double dips, uint dpi) => (int)Math.Round(dips * Scale(dpi));

    /// <summary>Converts a length in physical pixels to DIPs at the given DPI.</summary>
    public static double ToDips(int pixels, uint dpi) => pixels / Scale(dpi);

    /// <summary>
    /// Converts a screen rectangle to DIPs relative to a surface whose top-left is at <paramref name="origin"/>
    /// (for example a full-monitor overlay window), at the surface DPI.
    /// </summary>
    public static DipRect ToDips(PixelRect rect, PixelPoint origin, uint dpi) =>
        new(ToDips(rect.Left - origin.X, dpi), ToDips(rect.Top - origin.Y, dpi), ToDips(rect.Width, dpi), ToDips(rect.Height, dpi));

    /// <summary>Converts a screen point to DIPs relative to a surface whose top-left is at <paramref name="origin"/>.</summary>
    public static DipPoint ToDips(PixelPoint point, PixelPoint origin, uint dpi) =>
        new(ToDips(point.X - origin.X, dpi), ToDips(point.Y - origin.Y, dpi));

    /// <summary>Converts a DIP size to a physical pixel size at the given DPI.</summary>
    public static PixelSize ToPixels(double widthDips, double heightDips, uint dpi) =>
        new(ToPixels(widthDips, dpi), ToPixels(heightDips, dpi));

    /// <summary>
    /// Moves <paramref name="rect"/> the least distance needed to lie inside <paramref name="area"/>.
    /// When the rectangle is larger than the area it is pinned to the area's top-left edge.
    /// </summary>
    public static PixelPoint ClampInto(PixelRect rect, PixelRect area)
    {
        var x = Math.Max(area.Left, Math.Min(rect.Left, area.Right - rect.Width));
        var y = Math.Max(area.Top, Math.Min(rect.Top, area.Bottom - rect.Height));
        return new PixelPoint(x, y);
    }

    /// <summary>Position for a rectangle of <paramref name="size"/> in the bottom-right corner of <paramref name="area"/>.</summary>
    public static PixelPoint BottomRight(PixelSize size, PixelRect area, int margin) =>
        new(area.Right - size.Width - margin, area.Bottom - size.Height - margin);

    /// <summary>Position for a rectangle of <paramref name="size"/> centred horizontally at the top of <paramref name="area"/>.</summary>
    public static PixelPoint TopCentre(PixelSize size, PixelRect area, int margin) =>
        new(area.Left + ((area.Width - size.Width) / 2), area.Top + margin);

    /// <summary>
    /// Places a rectangle of <paramref name="size"/> beside <paramref name="anchor"/>, trying right, left,
    /// above and below in that order and taking the first that, once clamped into <paramref name="area"/>,
    /// does not cover the anchor. Side placements align to the anchor's bottom edge, stacked placements to
    /// its right edge. The result is always inside the area, even when no side fits.
    /// </summary>
    public static PixelPoint PlaceBeside(PixelRect anchor, PixelSize size, PixelRect area, int gap)
    {
        var sideY = anchor.Bottom - size.Height;
        var stackX = anchor.Right - size.Width;
        ReadOnlySpan<PixelPoint> candidates =
        [
            new(anchor.Right + gap, sideY),
            new(anchor.Left - gap - size.Width, sideY),
            new(stackX, anchor.Top - gap - size.Height),
            new(stackX, anchor.Bottom + gap),
        ];

        foreach (var candidate in candidates)
        {
            var clamped = ClampInto(PixelRect.At(candidate, size), area);
            if (!PixelRect.At(clamped, size).Intersects(anchor))
            {
                return clamped;
            }
        }

        return ClampInto(PixelRect.At(candidates[0], size), area);
    }
}
