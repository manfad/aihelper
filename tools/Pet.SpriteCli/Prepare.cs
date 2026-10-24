using System.Drawing;
using Pet.App.Animation;

namespace Pet.SpriteCli;

/// <summary>
/// One-time preparation of a pack's images, so the app does no image processing at runtime (after claude-musume's
/// <c>art.py</c>, MIT): images without transparency lose their edge-connected near-white background (flood fill from the
/// borders, soft two-pixel edge); pose images of one canvas size are cropped to their common opaque box, squared with a
/// 2 % margin, centred and bottom-aligned (so anchors in percent stay valid for every pose); everything is scaled down to
/// at most <c>--max</c> pixels (640 by default). Edge images (docking poses the app does not show) are cropped to their own
/// box and kept at half that size. The files are rewritten in place.
/// </summary>
internal static class Prepare
{
    public static int Run(string folder, int max, bool force)
    {
        var files = SpritePackFiles.Read(folder);
        if (!files.HasIdle)
        {
            Console.Error.WriteLine($"{folder}: no idle.png, not a sprite pack.");
            return 1;
        }

        // Every pose image takes part in the common box, as in art.py (weight-0 images are not shown and do not count).
        var poses = files.Images.ToDictionary(p => p.Key, p => Argb.Load(p.Value));
        var sizes = poses.Values.Select(p => (p.Width, p.Height)).Distinct().ToList();
        if (!force && sizes.Count == 1 && sizes[0].Width == sizes[0].Height && sizes[0].Width <= max && poses.Values.All(p => p.FileHadAlpha))
        {
            Console.WriteLine($"{folder}: already prepared ({sizes[0].Width} px squares with alpha); use --force to run again.");
            return 0;
        }

        foreach (var (key, image) in poses.ToList())
        {
            if (NeedsWhiteRemoved(image))
            {
                poses[key] = RemoveWhite(image);
                Console.WriteLine($"  {key}: removed the white background");
            }
        }

        var framed = sizes.Count == 1
            ? Square(poses)
            : poses.ToDictionary(p => p.Key, p => Square(new Dictionary<string, Argb> { [p.Key] = p.Value })[p.Key]);
        foreach (var (key, image) in framed)
        {
            var side = Math.Min(max, image.Width);
            var output = image.Resize(side, side);
            output.Save(files.Images[key]);
            Console.WriteLine($"  {key}: {poses[key].Width}x{poses[key].Height} -> {side}x{side}");
        }

        foreach (var path in files.EdgeImages)
        {
            var image = Argb.Load(path);
            if (NeedsWhiteRemoved(image))
            {
                image = RemoveWhite(image);
            }

            if (image.OpaqueBounds() is not { } box)
            {
                continue;
            }

            var cropped = image.CropOnto(box, box.Width, box.Height, Point.Empty);
            var k = Math.Min(1.0, (max / 2.0) / Math.Max(box.Width, box.Height));
            var output = cropped.Resize(Math.Max(1, (int)Math.Round(box.Width * k)), Math.Max(1, (int)Math.Round(box.Height * k)));
            output.Save(path);
            Console.WriteLine($"  {Path.GetFileNameWithoutExtension(path)}: {image.Width}x{image.Height} -> {output.Width}x{output.Height}");
        }

        return 0;
    }

    /// <summary>art.py's test: fewer than 1 % of the pixels are (partly) transparent, so the image has a painted background.</summary>
    internal static bool NeedsWhiteRemoved(Argb image)
    {
        var transparent = image.Pixels.Count(p => ((uint)p >> 24) < 250);
        return transparent <= 0.01 * image.Width * image.Height;
    }

    /// <summary>Makes near-white pixels connected to the border transparent; a two-pixel ring around them fades by whiteness.</summary>
    internal static Argb RemoveWhite(Argb image)
    {
        int w = image.Width, h = image.Height;
        var whiteness = new int[w * h];
        var nearWhite = new bool[w * h];
        for (var i = 0; i < whiteness.Length; i++)
        {
            var p = image.Pixels[i];
            int r = (p >> 16) & 0xFF, g = (p >> 8) & 0xFF, b = p & 0xFF;
            var min = Math.Min(r, Math.Min(g, b));
            var maxc = Math.Max(r, Math.Max(g, b));
            whiteness[i] = min;
            nearWhite[i] = min >= 232 && maxc - min <= 18;
        }

        // Flood fill (4-connected) from every near-white border pixel.
        var background = new bool[w * h];
        var queue = new Queue<int>();
        void Seed(int i)
        {
            if (nearWhite[i] && !background[i])
            {
                background[i] = true;
                queue.Enqueue(i);
            }
        }

        for (var x = 0; x < w; x++)
        {
            Seed(x);
            Seed(((h - 1) * w) + x);
        }

        for (var y = 0; y < h; y++)
        {
            Seed(y * w);
            Seed((y * w) + w - 1);
        }

        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            int x = i % w, y = i / w;
            if (x > 0) Seed(i - 1);
            if (x < w - 1) Seed(i + 1);
            if (y > 0) Seed(i - w);
            if (y < h - 1) Seed(i + w);
        }

        // The ring: pixels within two steps (8-connected) of the background, not background themselves.
        var ring = new bool[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (background[(y * w) + x])
                {
                    continue;
                }

                for (var dy = -2; dy <= 2 && !ring[(y * w) + x]; dy++)
                {
                    for (var dx = -2; dx <= 2; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h && background[(ny * w) + nx])
                        {
                            ring[(y * w) + x] = true;
                            break;
                        }
                    }
                }
            }
        }

        var output = new Argb(w, h);
        for (var i = 0; i < output.Pixels.Length; i++)
        {
            var alpha = background[i] ? 0 : ring[i] ? Math.Clamp((255 - whiteness[i]) * 255 / 64, 0, 255) : 255;
            output.Pixels[i] = (alpha << 24) | (image.Pixels[i] & 0xFFFFFF);
        }

        return output;
    }

    /// <summary>art.py's <c>square</c>: one square for all, from their common opaque box, 2 % margin, centred, bottom-aligned.</summary>
    internal static Dictionary<string, Argb> Square(IReadOnlyDictionary<string, Argb> images)
    {
        var boxes = images.Values.Select(i => i.OpaqueBounds()).OfType<Rectangle>().ToList();
        if (boxes.Count == 0)
        {
            return images.ToDictionary(p => p.Key, p => p.Value);
        }

        var left = boxes.Min(b => b.Left);
        var top = boxes.Min(b => b.Top);
        var right = boxes.Max(b => b.Right);
        var bottom = boxes.Max(b => b.Bottom);
        int width = right - left, height = bottom - top;
        var pad = (int)Math.Round(Math.Max(width, height) * 0.02, MidpointRounding.ToEven);
        var side = Math.Max(width, height) + (2 * pad);
        var box = Rectangle.FromLTRB(left, top, right, bottom);
        var at = new Point((side - width) / 2, side - height - pad);
        return images.ToDictionary(p => p.Key, p => p.Value.CropOnto(box, side, side, at));
    }
}
