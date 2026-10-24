using Pet.Common.Geometry;
using Pet.Privacy;

namespace Pet.Perception.Capture;

/// <summary>
/// Takes one frame of a screen area. Implementations are swappable (GDI in M1; DXGI duplication and
/// Windows.Graphics.Capture later) and must refuse to run without a valid <see cref="CapturePermit"/>.
/// </summary>
public interface IScreenCapture
{
    /// <summary>Copies <paramref name="area"/> (physical pixels, clipped to the primary monitor) into a new frame.</summary>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    Frame Capture(PixelRect area, CapturePermit permit);
}
