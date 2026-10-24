namespace Pet.Common.Geometry;

/// <summary>A point in physical screen pixels (virtual-screen coordinates).</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>A size in physical pixels.</summary>
public readonly record struct PixelSize(int Width, int Height);

/// <summary>An axis-aligned rectangle in physical screen pixels.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    /// <summary>Exclusive right edge.</summary>
    public int Right => Left + Width;

    /// <summary>Exclusive bottom edge.</summary>
    public int Bottom => Top + Height;

    /// <summary>Top-left corner.</summary>
    public PixelPoint Location => new(Left, Top);

    /// <summary>Width and height.</summary>
    public PixelSize Size => new(Width, Height);

    /// <summary>Builds a rectangle from its four edges (right/bottom exclusive).</summary>
    public static PixelRect FromEdges(int left, int top, int right, int bottom) =>
        new(left, top, right - left, bottom - top);

    /// <summary>Builds a rectangle from a location and a size.</summary>
    public static PixelRect At(PixelPoint location, PixelSize size) =>
        new(location.X, location.Y, size.Width, size.Height);

    /// <summary>True when <paramref name="other"/> lies entirely inside this rectangle.</summary>
    public bool Contains(PixelRect other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>True when the two rectangles share any area.</summary>
    public bool Intersects(PixelRect other) =>
        other.Left < Right && other.Right > Left && other.Top < Bottom && other.Bottom > Top;
}

/// <summary>One monitor as seen by a Per-Monitor V2 aware process.</summary>
/// <param name="Bounds">Full monitor rectangle in physical pixels.</param>
/// <param name="WorkArea">Monitor rectangle minus the taskbar and app bars.</param>
/// <param name="Dpi">Effective DPI of the monitor (96 = 100 %).</param>
public readonly record struct MonitorInfo(PixelRect Bounds, PixelRect WorkArea, uint Dpi);
