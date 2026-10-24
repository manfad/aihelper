using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Perception.Capture;
using Pet.Privacy;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace Pet.Perception.Ocr;

/// <summary>
/// <see cref="IOcrEngine"/> over <c>Windows.Media.Ocr</c> with the user's profile languages. Everything runs on the
/// device. The frame is copied into a <c>SoftwareBitmap</c> on a worker thread (scaled down only when it exceeds the
/// engine's maximum dimension) and words come back mapped to physical screen pixels. Without an OCR language pack
/// <see cref="IsAvailable"/> is false and every read is skipped; a recognition error is also a skip, never a failure.
/// </summary>
public sealed class WindowsOcrEngine : IOcrEngine
{
    private readonly Lazy<OcrEngine?> _engine = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <inheritdoc />
    public bool IsAvailable => _engine.Value is not null;

    /// <inheritdoc />
    public async Task<IReadOnlyList<TextLine>?> ReadAsync(Frame frame, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        if (_engine.Value is not { } engine)
        {
            return null;
        }

        try
        {
            var (bitmap, scale) = await Task.Run(() => ToSoftwareBitmap(frame.Bitmap, (int)OcrEngine.MaxImageDimension), permit.Token).ConfigureAwait(false);
            using (bitmap)
            {
                permit.ThrowIfRevoked();
                var result = await engine.RecognizeAsync(bitmap).AsTask(permit.Token).ConfigureAwait(false);
                permit.ThrowIfRevoked();
                return ToLines(result, frame.Rect, scale);
            }
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            // OCR is a helper: without it the pet still has UI Automation and the model's own eyes.
            return null;
        }
    }

    private static OcrEngine? Create()
    {
        try
        {
            return OcrEngine.TryCreateFromUserProfileLanguages();
        }
        catch (Exception ex) when (ex is COMException or TypeLoadException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Copies <paramref name="source"/> into a BGRA8 software bitmap no larger than <paramref name="maxDimension"/>.</summary>
    private static (SoftwareBitmap Bitmap, double Scale) ToSoftwareBitmap(Bitmap source, int maxDimension)
    {
        var longEdge = Math.Max(source.Width, source.Height);
        var scale = maxDimension > 0 && longEdge > maxDimension ? maxDimension / (double)longEdge : 1.0;
        var width = Math.Max(1, (int)Math.Floor(source.Width * scale));
        var height = Math.Max(1, (int)Math.Floor(source.Height * scale));
        using var scaled = scale < 1.0 ? Resize(source, width, height) : null;
        var image = scaled ?? source;

        var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), bytes, y * width * 4, width * 4);
            }

            var buffer = CryptographicBuffer.CreateFromByteArray(bytes);
            return (SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied), scale);
        }
        finally
        {
            image.UnlockBits(data);
        }
    }

    private static Bitmap Resize(Bitmap source, int width, int height)
    {
        var target = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(target);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(source, 0, 0, width, height);
        return target;
    }

    /// <summary>OCR words in bitmap pixels → lines of words in physical screen pixels.</summary>
    private static List<TextLine> ToLines(OcrResult result, PixelRect frameRect, double scale)
    {
        var lines = new List<TextLine>(result.Lines.Count);
        foreach (var line in result.Lines)
        {
            var words = new List<TextWord>(line.Words.Count);
            foreach (var word in line.Words)
            {
                var box = word.BoundingRect;
                var rect = PixelRect.FromEdges(
                    frameRect.Left + (int)Math.Floor(box.X / scale),
                    frameRect.Top + (int)Math.Floor(box.Y / scale),
                    frameRect.Left + (int)Math.Ceiling((box.X + box.Width) / scale),
                    frameRect.Top + (int)Math.Ceiling((box.Y + box.Height) / scale));
                if (!string.IsNullOrWhiteSpace(word.Text) && !rect.IsEmpty)
                {
                    words.Add(new TextWord(word.Text.Trim(), rect));
                }
            }

            if (words.Count > 0)
            {
                lines.Add(TextLine.Of(words));
            }
        }

        return lines;
    }
}
