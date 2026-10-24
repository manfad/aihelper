using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Pet.Common.Geometry;
using Pet.Common.Reasoning;
using Pet.Privacy;

namespace Pet.Perception.Capture;

/// <summary>
/// One captured image of a screen area. Lives in memory only: nothing here writes to disk. Dispose it as soon as it
/// has been used (plan section 4.1).
/// </summary>
public sealed class Frame : IRedactableFrame, IDisposable
{
    /// <summary>Wraps <paramref name="bitmap"/>, which shows <paramref name="rect"/> of the screen.</summary>
    public Frame(Bitmap bitmap, PixelRect rect, DateTimeOffset capturedAt)
    {
        Bitmap = bitmap;
        Rect = rect;
        CapturedAt = capturedAt;
    }

    /// <summary>The pixels; one bitmap pixel per physical screen pixel.</summary>
    public Bitmap Bitmap { get; }

    /// <summary>The screen area the frame shows, in physical pixels.</summary>
    public PixelRect Rect { get; }

    /// <summary>When the pixels were copied.</summary>
    public DateTimeOffset CapturedAt { get; }

    /// <inheritdoc />
    PixelRect IRedactableFrame.Bounds => Rect;

    /// <inheritdoc />
    public void FillBlack(PixelRect screenRect)
    {
        var local = screenRect.Intersect(Rect).Offset(-Rect.Left, -Rect.Top);
        if (local.IsEmpty)
        {
            return;
        }

        using var graphics = Graphics.FromImage(Bitmap);
        graphics.FillRectangle(Brushes.Black, local.Left, local.Top, local.Width, local.Height);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Shrinks the area by a factor tied to its height (at least 8, so a line of text becomes two or three rows of colour)
    /// and draws it back smoothed: unreadable, but the box and its colours stay recognisable.
    /// </remarks>
    public void Blur(PixelRect screenRect)
    {
        var local = screenRect.Intersect(Rect).Offset(-Rect.Left, -Rect.Top);
        if (local.IsEmpty)
        {
            return;
        }

        var factor = Math.Clamp(Math.Min(local.Width, local.Height) / 3, 8, 32);
        var area = new Rectangle(local.Left, local.Top, local.Width, local.Height);
        using var small = new Bitmap(Math.Max(1, local.Width / factor), Math.Max(1, local.Height / factor), PixelFormat.Format32bppArgb);
        using (var down = Graphics.FromImage(small))
        {
            down.InterpolationMode = InterpolationMode.HighQualityBilinear;
            down.PixelOffsetMode = PixelOffsetMode.HighQuality;
            down.DrawImage(Bitmap, new Rectangle(0, 0, small.Width, small.Height), area, GraphicsUnit.Pixel);
        }

        using var up = Graphics.FromImage(Bitmap);
        up.InterpolationMode = InterpolationMode.HighQualityBilinear;
        up.PixelOffsetMode = PixelOffsetMode.Half;
        up.SetClip(area);
        up.DrawImage(small, area, new Rectangle(0, 0, small.Width, small.Height), GraphicsUnit.Pixel);
    }

    /// <summary>
    /// Encodes the frame (PNG or JPEG), scaled down so its long edge is at most <paramref name="maxLongEdge"/>
    /// pixels (0 keeps full size). Returns the bytes; the caller decides where they go.
    /// </summary>
    /// <param name="format"><see cref="ImageFormat.Png"/> or <see cref="ImageFormat.Jpeg"/>.</param>
    /// <param name="maxLongEdge">Long-edge limit in pixels, or 0 for none.</param>
    /// <param name="jpegQuality">JPEG quality 1..100 (ignored for PNG).</param>
    public byte[] Encode(ImageFormat format, int maxLongEdge = 0, long jpegQuality = 80)
    {
        var size = ScaledSize(maxLongEdge);
        var image = size.Width < Bitmap.Width || size.Height < Bitmap.Height ? Resize(Bitmap, size) : Bitmap;
        try
        {
            using var stream = new MemoryStream();
            if (format.Guid == ImageFormat.Jpeg.Guid)
            {
                var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                using var parameters = new EncoderParameters(1);
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, Math.Clamp(jpegQuality, 1, 100));
                image.Save(stream, codec, parameters);
            }
            else
            {
                image.Save(stream, format);
            }

            return stream.ToArray();
        }
        finally
        {
            if (!ReferenceEquals(image, Bitmap))
            {
                image.Dispose();
            }
        }
    }

    /// <summary>
    /// The frame as a model receives it (plan section 5.5): JPEG, long edge at most <see cref="ModelImage.MaxLongEdge"/>
    /// pixels, quality <see cref="ModelImage.JpegQuality"/>. CPU-bound; call it off the UI thread.
    /// </summary>
    public ModelImage EncodeForModel() => EncodeForModel(ModelImage.MaxLongEdge);

    /// <summary>The frame as a model image with its long edge at most <paramref name="maxLongEdge"/> (capped at <see cref="ModelImage.MaxLongEdge"/>).</summary>
    public ModelImage EncodeForModel(int maxLongEdge)
    {
        var limit = Math.Clamp(maxLongEdge, 1, ModelImage.MaxLongEdge);
        return new(Encode(ImageFormat.Jpeg, limit, ModelImage.JpegQuality), ModelImage.Jpeg, ScaledSize(limit));
    }

    /// <summary>The pixel size <see cref="Encode"/> produces for <paramref name="maxLongEdge"/> (0 keeps full size).</summary>
    public PixelSize ScaledSize(int maxLongEdge)
    {
        var longEdge = Math.Max(Bitmap.Width, Bitmap.Height);
        if (maxLongEdge <= 0 || longEdge <= maxLongEdge)
        {
            return new PixelSize(Bitmap.Width, Bitmap.Height);
        }

        var scale = maxLongEdge / (double)longEdge;
        return new PixelSize(Math.Max(1, (int)Math.Round(Bitmap.Width * scale)), Math.Max(1, (int)Math.Round(Bitmap.Height * scale)));
    }

    /// <summary>
    /// True when every pixel of a 64 × 36 grid across the frame is (almost) pure black: what capture returns for the secure
    /// desktop, exclusive full-screen apps and protected video. A dark theme still has text and edges, so it is not black.
    /// </summary>
    public bool IsBlack()
    {
        const int columns = 64;
        const int rows = 36;
        const int threshold = 4;
        var data = Bitmap.LockBits(new Rectangle(0, 0, Bitmap.Width, Bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pixel = new byte[4];
            for (var r = 0; r < rows; r++)
            {
                var y = Math.Min(Bitmap.Height - 1, (int)((r + 0.5) * Bitmap.Height / rows));
                for (var c = 0; c < columns; c++)
                {
                    var x = Math.Min(Bitmap.Width - 1, (int)((c + 0.5) * Bitmap.Width / columns));
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + (y * data.Stride) + (x * 4), pixel, 0, 4);
                    if (pixel[0] > threshold || pixel[1] > threshold || pixel[2] > threshold)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        finally
        {
            Bitmap.UnlockBits(data);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Bitmap.Dispose();

    private static Bitmap Resize(Bitmap source, PixelSize size)
    {
        var target = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(target);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, 0, 0, size.Width, size.Height);
        return target;
    }
}
