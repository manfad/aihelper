using Pet.Common.Geometry;

namespace Pet.Privacy;

/// <summary>
/// Paints excluded areas of a frame black before anything downstream (model, OCR, debug storage) sees it
/// (plan sections 4.1 and 7).
/// </summary>
public static class Redactor
{
    /// <summary>Blacks out every rectangle in <paramref name="rects"/>, clipped to the frame.</summary>
    /// <returns>The number of rectangles that touched the frame and were painted.</returns>
    public static int BlackOut(IRedactableFrame frame, IEnumerable<PixelRect> rects)
    {
        var painted = 0;
        foreach (var rect in rects)
        {
            var clipped = rect.Intersect(frame.Bounds);
            if (clipped.IsEmpty)
            {
                continue;
            }

            frame.FillBlack(clipped);
            painted++;
        }

        return painted;
    }
}
