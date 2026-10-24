using Pet.Common.Geometry;

namespace Pet.Privacy;

/// <summary>
/// The pixels of one captured frame, as far as redaction needs them. Implemented by the capture layer
/// (<c>Pet.Perception.Frame</c>) so the redaction rules here stay free of imaging libraries.
/// </summary>
public interface IRedactableFrame
{
    /// <summary>The screen area the frame covers, in physical pixels.</summary>
    PixelRect Bounds { get; }

    /// <summary>Paints <paramref name="screenRect"/> (screen coordinates, already inside <see cref="Bounds"/>) solid black.</summary>
    void FillBlack(PixelRect screenRect);

    /// <summary>
    /// Blurs <paramref name="screenRect"/> (screen coordinates, already inside <see cref="Bounds"/>) so text in it cannot be
    /// read, while the shape of the area (a box, a line of text) stays visible.
    /// </summary>
    void Blur(PixelRect screenRect);
}
