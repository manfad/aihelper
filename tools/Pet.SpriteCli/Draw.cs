using System.Globalization;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pet.App.Animation;
using Pet.SpriteCli.Art;

namespace Pet.SpriteCli;

/// <summary>
/// Writes a character drawn in code (<see cref="Characters"/>) as a pack folder: every pose as a square PNG of the given
/// size (the design square scaled, rendered off-screen with <see cref="RenderTargetBitmap"/>, no window), plus
/// <c>anchors.json</c> (percent of the square) and <c>weights.json</c>. Other files in the folder (<c>pack.json</c>,
/// <c>theme.json</c>, attribution) are left alone.
/// </summary>
internal static class Draw
{
    public static int Run(string character, string output, int size)
    {
        if (Characters.Find(character) is not { } create)
        {
            Console.Error.WriteLine($"Unknown character '{character}'. Known: {string.Join(", ", Characters.Names)}.");
            return 2;
        }

        var art = create();
        var folder = Path.GetFullPath(output);
        Directory.CreateDirectory(folder);
        long total = 0;
        foreach (var pose in art.Poses)
        {
            var path = Path.Combine(folder, pose.Name + ".png");
            Render(pose.Draw, size).Save(path);
            var bytes = new FileInfo(path).Length;
            total += bytes;
            Console.WriteLine($"  {pose.Name}.png {size}x{size}, {bytes / 1024.0:0} KB");
        }

        File.WriteAllText(Path.Combine(folder, "anchors.json"), AnchorsJson(art), new UTF8Encoding(false));
        Console.WriteLine("  anchors.json");
        if (art.Weights.Count > 0)
        {
            File.WriteAllText(Path.Combine(folder, "weights.json"), WeightsJson(art), new UTF8Encoding(false));
            Console.WriteLine("  weights.json");
        }

        Console.WriteLine($"Wrote {art.Poses.Count} poses ({total / 1024.0:0} KB) to {folder}.");
        return 0;
    }

    /// <summary>Renders <paramref name="draw"/> (design units) to a straight-alpha image of <paramref name="size"/> pixels.</summary>
    private static Argb Render(Action<DrawingContext> draw, int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var scale = size / CharacterArt.DesignSize;
            dc.PushTransform(new ScaleTransform(scale, scale));
            draw(dc);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new int[size * size];
        bitmap.CopyPixels(pixels, size * 4, 0);

        // Pbgra32 is premultiplied; Argb (and PNG) are straight.
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = (uint)pixels[i];
            var a = p >> 24;
            if (a is 0 or 255)
            {
                continue;
            }

            pixels[i] = (int)((a << 24) | (Straight(p >> 16, a) << 16) | (Straight(p >> 8, a) << 8) | Straight(p, a));
        }

        return new Argb(size, size, pixels);
    }

    /// <summary>One premultiplied channel (low byte of <paramref name="channel"/>) divided back by alpha <paramref name="a"/>.</summary>
    private static uint Straight(uint channel, uint a) => Math.Min(255, (((channel & 0xFF) * 255) + (a / 2)) / a);

    private static string AnchorsJson(CharacterArt art)
    {
        var lines = SpriteAnchors.Names
            .Where(art.Anchors.ContainsKey)
            .Select(name =>
            {
                var p = art.Anchors[name];
                return string.Create(CultureInfo.InvariantCulture, $"  \"{name}\": [{Percent(p.X)}, {Percent(p.Y)}]");
            });
        return "{\n" + string.Join(",\n", lines) + "\n}\n";
    }

    private static string WeightsJson(CharacterArt art)
    {
        var lines = art.Weights.Select(w => string.Create(CultureInfo.InvariantCulture, $"  \"{w.Key}\": {w.Value:0.##}"));
        return "{\n  \"_note\": \"How often each image appears; the key is the file name without extension. Unlisted images weigh 1. Written by Pet.SpriteCli draw.\",\n"
            + string.Join(",\n", lines) + "\n}\n";
    }

    private static string Percent(double design) =>
        Math.Round(design / CharacterArt.DesignSize * 100, 1).ToString("0.#", CultureInfo.InvariantCulture);
}
