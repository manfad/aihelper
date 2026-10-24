using System.Drawing;
using System.Drawing.Imaging;
using Pet.Common.Geometry;

namespace Pet.Perception.Capture;

/// <summary>
/// The cheap edge-density check of plan section 3.4: the frame is sampled every <see cref="Step"/> pixels (a downsample
/// without copying), a point counts as an edge when its luma differs from its right or lower neighbour sample by more
/// than <see cref="EdgeDelta"/>, and the fraction of edge points is kept per <see cref="CellPixels"/>-pixel cell. Runs on
/// the redacted frame, off the UI thread; the result holds no pixels.
/// </summary>
public static class TextDensity
{
    /// <summary>Sampling step in screen pixels.</summary>
    public const int Step = 4;

    /// <summary>Cell size in screen pixels.</summary>
    public const int CellPixels = 16;

    /// <summary>Luma difference that counts as an edge.</summary>
    public const int EdgeDelta = 40;

    /// <summary>Measures <paramref name="frame"/>.</summary>
    public static unsafe TextDensityMap Measure(Frame frame)
    {
        var bitmap = frame.Bitmap;
        var columns = Math.Max(1, bitmap.Width / CellPixels);
        var rows = Math.Max(1, bitmap.Height / CellPixels);
        var edges = new int[columns * rows];
        var samples = new int[columns * rows];
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var scan0 = (byte*)data.Scan0;
            for (var y = 0; y + Step < bitmap.Height; y += Step)
            {
                var row = Math.Min(rows - 1, y / CellPixels);
                var line = scan0 + (y * data.Stride);
                var below = scan0 + ((y + Step) * data.Stride);
                for (var x = 0; x + Step < bitmap.Width; x += Step)
                {
                    var here = Luma(line + (x * 4));
                    var edge = Math.Abs(here - Luma(line + ((x + Step) * 4))) > EdgeDelta || Math.Abs(here - Luma(below + (x * 4))) > EdgeDelta;
                    var cell = (row * columns) + Math.Min(columns - 1, x / CellPixels);
                    samples[cell]++;
                    if (edge)
                    {
                        edges[cell]++;
                    }
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        var cells = new float[columns * rows];
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = samples[i] == 0 ? 0f : edges[i] / (float)samples[i];
        }

        // The grid covers whole cells; the last partial row and column belong to their neighbours.
        var covered = new PixelRect(frame.Rect.Left, frame.Rect.Top, columns * CellPixels, rows * CellPixels);
        return new TextDensityMap(covered.Intersect(frame.Rect), columns, rows, cells);
    }

    private static unsafe int Luma(byte* bgra) => ((299 * bgra[2]) + (587 * bgra[1]) + (114 * bgra[0])) / 1000;
}
