using System.Windows;
using System.Windows.Media;

namespace Pet.SpriteCli.Art;

/// <summary>One pose image of a drawn character: its file name (without extension) and how to draw it in the design square.</summary>
/// <param name="Name">The file name without extension, following the pack conventions (<c>idle</c>, <c>happy_wink</c>, …).</param>
/// <param name="Draw">Draws the pose in the <see cref="CharacterArt.DesignSize"/> square; the caller scales it to the image size.</param>
internal sealed record ArtPose(string Name, Action<DrawingContext> Draw);

/// <summary>
/// A character drawn in code: every pose, the effect anchors in design units (computed from the same coordinates the
/// poses are drawn with, so they are exact) and the variant weights. <see cref="Draw"/> turns it into a pack folder.
/// </summary>
/// <param name="Poses">The pose images, in the order they are written.</param>
/// <param name="Anchors">Anchor name (<c>cheekL</c>, …, <c>hand</c>) → point in the design square.</param>
/// <param name="Weights">Variant weights for <c>weights.json</c> (file name without extension → weight); empty for none.</param>
internal sealed record CharacterArt(IReadOnlyList<ArtPose> Poses, IReadOnlyDictionary<string, Point> Anchors, IReadOnlyDictionary<string, double> Weights)
{
    /// <summary>The design square every pose is drawn in (the app's own design size), scaled to the image size on output.</summary>
    public const double DesignSize = 128;
}
