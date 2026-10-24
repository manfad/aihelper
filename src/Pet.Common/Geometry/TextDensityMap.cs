namespace Pet.Common.Geometry;

/// <summary>
/// How busy each part of a screen area looks: a grid of cells over <see cref="Area"/>, each holding the fraction (0–1) of
/// sampled points that sit on an edge (text, icons, lines). Plan section 3.4: the placement solver prefers spots that do
/// not cover dense text near the target. Built by perception from a redacted frame; pure and immutable here, with O(1)
/// rectangle queries through a summed-area table. Holds no pixels.
/// </summary>
public sealed class TextDensityMap
{
    private readonly double[] _sums;

    /// <summary>Creates the map.</summary>
    /// <param name="area">The screen area the grid covers, physical pixels.</param>
    /// <param name="columns">Cells across.</param>
    /// <param name="rows">Cells down.</param>
    /// <param name="cells">Edge fraction per cell, row-major (<paramref name="columns"/> × <paramref name="rows"/>).</param>
    public TextDensityMap(PixelRect area, int columns, int rows, IReadOnlyList<float> cells)
    {
        if (columns <= 0 || rows <= 0 || cells.Count != columns * rows)
        {
            throw new ArgumentException("The cell list does not match the grid size.", nameof(cells));
        }

        Area = area;
        Columns = columns;
        Rows = rows;
        _sums = new double[(columns + 1) * (rows + 1)];
        for (var r = 0; r < rows; r++)
        {
            double row = 0;
            for (var c = 0; c < columns; c++)
            {
                row += Math.Clamp(cells[(r * columns) + c], 0f, 1f);
                _sums[((r + 1) * (columns + 1)) + c + 1] = _sums[(r * (columns + 1)) + c + 1] + row;
            }
        }
    }

    /// <summary>The screen area the grid covers.</summary>
    public PixelRect Area { get; }

    /// <summary>Cells across.</summary>
    public int Columns { get; }

    /// <summary>Cells down.</summary>
    public int Rows { get; }

    /// <summary>Mean edge density (0–1) of the cells <paramref name="rect"/> overlaps; 0 outside the area.</summary>
    public double Density(PixelRect rect)
    {
        var inside = rect.Intersect(Area);
        if (inside.IsEmpty || Area.IsEmpty)
        {
            return 0;
        }

        var c0 = (inside.Left - Area.Left) * Columns / Area.Width;
        var c1 = Math.Min(Columns, (((inside.Right - Area.Left) * Columns) + Area.Width - 1) / Area.Width);
        var r0 = (inside.Top - Area.Top) * Rows / Area.Height;
        var r1 = Math.Min(Rows, (((inside.Bottom - Area.Top) * Rows) + Area.Height - 1) / Area.Height);
        var cells = (c1 - c0) * (r1 - r0);
        if (cells <= 0)
        {
            return 0;
        }

        var stride = Columns + 1;
        var sum = _sums[(r1 * stride) + c1] - _sums[(r0 * stride) + c1] - _sums[(r1 * stride) + c0] + _sums[(r0 * stride) + c0];
        return sum / cells;
    }
}
