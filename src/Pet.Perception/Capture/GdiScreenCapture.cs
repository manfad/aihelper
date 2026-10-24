using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Pet.Common.Geometry;
using Pet.Perception.Change;
using Pet.Perception.Interop;
using Pet.Privacy;

namespace Pet.Perception.Capture;

/// <summary>
/// One-shot capture of the primary monitor with GDI <c>BitBlt</c>: the floor under DXGI duplication (plan section 4.1).
/// Only the requested area is copied, which is the same as capturing the monitor and cropping. Thread-agnostic.
/// </summary>
public sealed class GdiScreenCapture : IScreenCapture
{
    /// <inheritdoc />
    public Frame Capture(PixelRect area, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var clipped = area.Intersect(Win32.PrimaryMonitor().Bounds);
        if (clipped.IsEmpty)
        {
            throw new InvalidOperationException("The capture area is not on the primary monitor.");
        }

        var capturedAt = DateTimeOffset.Now;
        var bitmap = ScreenCopy.Copy(clipped);
        if (!permit.IsValid)
        {
            // Revoked while copying: the pixels must not leave this method.
            bitmap.Dispose();
            permit.ThrowIfRevoked();
        }

        return new Frame(bitmap, clipped, capturedAt);
    }

    /// <inheritdoc />
    public LumaSample CaptureSample(PixelRect area, PixelSize size, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var clipped = area.Intersect(Win32.PrimaryMonitor().Bounds);
        if (clipped.IsEmpty)
        {
            throw new InvalidOperationException("The capture area is not on the primary monitor.");
        }

        using var bitmap = ScreenCopy.CopyScaled(clipped, size);
        permit.ThrowIfRevoked();
        return new LumaSample(size, ToLuma(bitmap));
    }

    private static byte[] ToLuma(Bitmap bitmap)
    {
        var luma = new byte[bitmap.Width * bitmap.Height];
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[bitmap.Width * 3];
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                for (var x = 0; x < bitmap.Width; x++)
                {
                    // BGR order; Rec. 601 weights in integer arithmetic.
                    var b = row[x * 3];
                    var g = row[(x * 3) + 1];
                    var r = row[(x * 3) + 2];
                    luma[(y * bitmap.Width) + x] = (byte)(((299 * r) + (587 * g) + (114 * b)) / 1000);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return luma;
    }
}
