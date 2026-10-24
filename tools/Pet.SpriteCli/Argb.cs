using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Pet.SpriteCli;

/// <summary>
/// A straight (not premultiplied) 32-bit ARGB image in memory, read from and written to PNG with System.Drawing. Files
/// are read through a copy in memory, so a file can be rewritten in place.
/// </summary>
internal sealed class Argb
{
    public Argb(int width, int height, int[]? pixels = null)
    {
        Width = width;
        Height = height;
        Pixels = pixels ?? new int[width * height];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Row-major pixels, 0xAARRGGBB.</summary>
    public int[] Pixels { get; }

    /// <summary>True when the file itself has an alpha channel (the pixel format, not the pixels).</summary>
    public bool FileHadAlpha { get; private init; } = true;

    public static Argb Load(string path)
    {
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        using var bitmap = new Bitmap(stream);
        var image = FromBitmap(bitmap);
        return new Argb(image.Width, image.Height, image.Pixels) { FileHadAlpha = Image.IsAlphaPixelFormat(bitmap.PixelFormat) };
    }

    public static Argb FromBitmap(Bitmap bitmap)
    {
        var image = new Argb(bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), image.Pixels, y * bitmap.Width, bitmap.Width);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return image;
    }

    public Bitmap ToBitmap()
    {
        var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < Height; y++)
            {
                Marshal.Copy(Pixels, y * Width, data.Scan0 + (y * data.Stride), Width);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    public void Save(string path) => PngWriter.Save(this, path);

    public int Alpha(int x, int y) => (int)((uint)Pixels[(y * Width) + x] >> 24);

    /// <summary>The smallest rectangle holding every pixel with alpha above <paramref name="threshold"/>, or null.</summary>
    public Rectangle? OpaqueBounds(int threshold = 8)
    {
        int left = Width, top = Height, right = -1, bottom = -1;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (Alpha(x, y) > threshold)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return right < 0 ? null : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    /// <summary>A copy of <paramref name="source"/> (clipped to the image) placed at <paramref name="at"/> on a transparent canvas.</summary>
    public Argb CropOnto(Rectangle source, int canvasWidth, int canvasHeight, Point at)
    {
        var canvas = new Argb(canvasWidth, canvasHeight);
        for (var y = 0; y < source.Height; y++)
        {
            var sy = source.Top + y;
            var dy = at.Y + y;
            if (sy < 0 || sy >= Height || dy < 0 || dy >= canvasHeight)
            {
                continue;
            }

            for (var x = 0; x < source.Width; x++)
            {
                var sx = source.Left + x;
                var dx = at.X + x;
                if (sx >= 0 && sx < Width && dx >= 0 && dx < canvasWidth)
                {
                    canvas.Pixels[(dy * canvasWidth) + dx] = Pixels[(sy * Width) + sx];
                }
            }
        }

        return canvas;
    }

    /// <summary>Resamples to <paramref name="width"/> x <paramref name="height"/> (high-quality bicubic, premultiplied, so edges keep no dark fringe).</summary>
    public Argb Resize(int width, int height)
    {
        if (width == Width && height == Height)
        {
            return this;
        }

        using var source = ToBitmap();
        using var target = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(target))
        using (var attributes = new ImageAttributes())
        {
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, Width, Height, GraphicsUnit.Pixel, attributes);
        }

        return FromBitmap(target);
    }
}
