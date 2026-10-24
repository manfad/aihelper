using Pet.Common.Geometry;
using Pet.Perception.Interop;
using Pet.Privacy;

namespace Pet.Perception.Capture;

/// <summary>
/// One-shot capture of the primary monitor with GDI <c>BitBlt</c> (plan open decision 2: GDI in M1, DXGI later).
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
}
