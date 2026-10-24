using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Pet.Common.Geometry;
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

    /// <summary>
    /// Encodes the frame (PNG or JPEG), scaled down so its long edge is at most <paramref name="maxLongEdge"/>
    /// pixels (0 keeps full size). Returns the bytes; the caller decides where they go.
    /// </summary>
    /// <param name="format"><see cref="ImageFormat.Png"/> or <see cref="ImageFormat.Jpeg"/>.</param>
    /// <param name="maxLongEdge">Long-edge limit in pixels, or 0 for none.</param>
    /// <param name="jpegQuality">JPEG quality 1..100 (ignored for PNG).</param>
    public byte[] Encode(ImageFormat format, int maxLongEdge = 0, long jpegQuality = 80)
    {
        var longEdge = Math.Max(Bitmap.Width, Bitmap.Height);
        var scale = maxLongEdge > 0 && longEdge > maxLongEdge ? maxLongEdge / (double)longEdge : 1.0;
        var image = scale < 1.0 ? Resize(Bitmap, scale) : Bitmap;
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

    /// <inheritdoc />
    public void Dispose() => Bitmap.Dispose();

    private static Bitmap Resize(Bitmap source, double scale)
    {
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var target = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(target);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, 0, 0, width, height);
        return target;
    }
}
