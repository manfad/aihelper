using Pet.Common.Geometry;
using Pet.Privacy;

namespace Pet.Perception.Capture;

/// <summary>
/// Takes one frame of a screen area. Implementations are swappable (DXGI duplication with a GDI floor, chosen by
/// <see cref="ScreenCaptures"/>; Windows.Graphics.Capture later) and must refuse to run without a valid <see cref="CapturePermit"/>.
/// </summary>
public interface IScreenCapture
{
    /// <summary>Copies <paramref name="area"/> (physical pixels, clipped to the primary monitor) into a new frame.</summary>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    Frame Capture(PixelRect area, CapturePermit permit);

    /// <summary>
    /// Copies <paramref name="area"/> scaled down to <paramref name="size"/> grey-scale cells (change detection, plan
    /// section 4.5). Same permit rules and exclusions as <see cref="Capture"/>.
    /// </summary>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    Change.LumaSample CaptureSample(PixelRect area, PixelSize size, CapturePermit permit);
}
