using System.Text.Json.Serialization;

namespace Pet.Common.Geometry;

/// <summary>A point in physical screen pixels (virtual-screen coordinates).</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>A size in physical pixels.</summary>
public readonly record struct PixelSize(int Width, int Height);

/// <summary>
/// An axis-aligned rectangle in physical screen pixels. Serialized to JSON as <c>[left, top, right, bottom]</c>
/// (plan section 4.2), which keeps screen models compact.
/// </summary>
[JsonConverter(typeof(PixelRectJsonConverter))]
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

    /// <summary>True when the rectangle has no area.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Builds a rectangle from its four edges (right/bottom exclusive).</summary>
    public static PixelRect FromEdges(int left, int top, int right, int bottom) =>
        new(left, top, right - left, bottom - top);

    /// <summary>Builds a rectangle from a location and a size.</summary>
    public static PixelRect At(PixelPoint location, PixelSize size) =>
        new(location.X, location.Y, size.Width, size.Height);

    /// <summary>The rectangle spanned by two opposite corners, in any order (for example a drag start and end).</summary>
    public static PixelRect FromCorners(PixelPoint a, PixelPoint b) =>
        FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    /// <summary>True when <paramref name="other"/> lies entirely inside this rectangle.</summary>
    public bool Contains(PixelRect other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>True when <paramref name="point"/> lies inside this rectangle (right/bottom exclusive).</summary>
    public bool Contains(PixelPoint point) =>
        point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;

    /// <summary>True when the two rectangles share any area.</summary>
    public bool Intersects(PixelRect other) =>
        other.Left < Right && other.Right > Left && other.Top < Bottom && other.Bottom > Top;

    /// <summary>The shared area of the two rectangles; an empty rectangle when they do not intersect.</summary>
    public PixelRect Intersect(PixelRect other) =>
        Intersects(other)
            ? FromEdges(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom))
            : default;

    /// <summary>The same rectangle moved by <paramref name="dx"/>, <paramref name="dy"/>.</summary>
    public PixelRect Offset(int dx, int dy) => this with { Left = Left + dx, Top = Top + dy };
}

/// <summary>One monitor as seen by a Per-Monitor V2 aware process.</summary>
/// <param name="Bounds">Full monitor rectangle in physical pixels.</param>
/// <param name="WorkArea">Monitor rectangle minus the taskbar and app bars.</param>
/// <param name="Dpi">Effective DPI of the monitor (96 = 100 %).</param>
public readonly record struct MonitorInfo(PixelRect Bounds, PixelRect WorkArea, uint Dpi);

/// <summary>A rectangle in device-independent pixels (DIPs), relative to some surface origin.</summary>
public readonly record struct DipRect(double X, double Y, double Width, double Height);

/// <summary>A point in device-independent pixels (DIPs), relative to some surface origin.</summary>
public readonly record struct DipPoint(double X, double Y);
