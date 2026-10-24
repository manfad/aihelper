using Pet.Common.Geometry;

namespace Pet.Perception.Change;

/// <summary>
/// A tiny grey-scale picture of a screen area (plan section 4.5: a 64 × 36 downsample), one byte of luma per cell, row
/// by row. Lives in memory only and is far too coarse to show content; it exists to notice that something changed.
/// </summary>
/// <param name="Size">Cells across and down.</param>
/// <param name="Luma">Width × height luma values (0–255), row-major.</param>
/// <param name="Dirty">
/// Screen rectangles (physical pixels, inside the sampled area) that the capture source reports as changed since its
/// previous sample, or null when it cannot tell (GDI; the first frame of a desktop duplication). Empty means "nothing
/// changed".
/// </param>
public sealed record LumaSample(PixelSize Size, byte[] Luma, IReadOnlyList<PixelRect>? Dirty = null)
{
    /// <summary>Fraction (0–1) of cells whose luma differs from <paramref name="other"/> by more than <paramref name="delta"/>.</summary>
    /// <exception cref="ArgumentException">The samples have different sizes.</exception>
    public double ChangedFraction(LumaSample other, int delta)
    {
        if (other.Size != Size)
        {
            throw new ArgumentException("Samples of different sizes cannot be compared.", nameof(other));
        }

        var changed = 0;
        for (var i = 0; i < Luma.Length; i++)
        {
            if (Math.Abs(Luma[i] - other.Luma[i]) > delta)
            {
                changed++;
            }
        }

        return Luma.Length == 0 ? 0 : changed / (double)Luma.Length;
    }

    /// <summary>
    /// A 64-bit difference hash (dHash): the sample averaged into 9 × 8 blocks, one bit per horizontal neighbour pair
    /// (left brighter than right). Robust to noise and small shifts; several flipped bits mean a real change.
    /// </summary>
    public ulong DifferenceHash()
    {
        const int columns = 9;
        const int rows = 8;
        Span<double> blocks = stackalloc double[columns * rows];
        for (var r = 0; r < rows; r++)
        {
            var y0 = r * Size.Height / rows;
            var y1 = Math.Max(y0 + 1, (r + 1) * Size.Height / rows);
            for (var c = 0; c < columns; c++)
            {
                var x0 = c * Size.Width / columns;
                var x1 = Math.Max(x0 + 1, (c + 1) * Size.Width / columns);
                double sum = 0;
                for (var y = y0; y < y1; y++)
                {
                    for (var x = x0; x < x1; x++)
                    {
                        sum += Luma[(y * Size.Width) + x];
                    }
                }

                blocks[(r * columns) + c] = sum / ((x1 - x0) * (y1 - y0));
            }
        }

        ulong hash = 0;
        var bit = 0;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < columns - 1; c++, bit++)
            {
                if (blocks[(r * columns) + c] > blocks[(r * columns) + c + 1])
                {
                    hash |= 1UL << bit;
                }
            }
        }

        return hash;
    }
}
