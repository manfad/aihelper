using System.Text;
using Pet.App.Animation;
using Pet.Common.Themes;

namespace Pet.SpriteCli;

/// <summary>
/// Validates a character and prints a report: for a pack folder, that <c>idle.png</c> exists, every image decodes with an
/// alpha channel and transparent pixels, the pose images share one square size, blink images pair with idle images,
/// <c>weights.json</c> and <c>anchors.json</c> parse and name real images and known anchors, and every anchor lies within
/// 0–100, and the optional <c>pack.json</c> and <c>theme.json</c> read (<see cref="SpritePackCheck.ManifestAndTheme"/>); then
/// how each state is drawn (after the fall-backs) and its anchors. For the placeholder, the anchors and that
/// every state draws. Errors fail the check (exit code 1); warnings do not.
/// </summary>
internal static class Check
{
    public static int Run(string target, string? output)
    {
        var report = new Report();
        if (target.Equals(SpritePacks.Placeholder, StringComparison.OrdinalIgnoreCase))
        {
            CheckPlaceholder(report);
        }
        else
        {
            CheckFolder(Path.GetFullPath(target), report);
        }

        report.Line();
        report.Line(report.Errors == 0
            ? $"PASS: {report.Errors} errors, {report.Warnings} warnings."
            : $"FAIL: {report.Errors} errors, {report.Warnings} warnings.");
        var text = report.ToString();
        Console.Write(text);
        if (output is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, text, new UTF8Encoding(false));
            Console.WriteLine($"Wrote {Path.GetFullPath(output)}.");
        }

        return report.Errors == 0 ? 0 : 1;
    }

    private static void CheckPlaceholder(Report report)
    {
        report.Line("Character: Placeholder (built-in vector figure, no files)");
        var stage = new SpriteStage(new VectorPlaceholderSprite());
        report.Line();
        report.Line("States (each rendered once on a SpriteStage):");
        foreach (var state in Enum.GetValues<AnimationState>())
        {
            try
            {
                stage.Render(state, TimeSpan.Zero);
                stage.Render(state, TimeSpan.FromSeconds(0.5));
                report.Ok($"{state,-10} draws");
            }
            catch (Exception ex)
            {
                report.Error($"{state,-10} failed to draw: {ex.Message}");
            }
        }

        report.Line();
        CheckAnchors(report, "anchors", VectorPlaceholderSprite.Anchors);
    }

    private static void CheckFolder(string folder, Report report)
    {
        report.Line($"Character folder: {folder}");
        if (!Directory.Exists(folder))
        {
            report.Error("the folder does not exist");
            return;
        }

        var files = SpritePackFiles.Read(folder);
        if (!files.HasIdle)
        {
            report.Error("idle.png is missing (required); the app would show the placeholder");
            return;
        }

        report.Ok("idle.png present");

        // pack.json problems are reported with theme.json below.
        foreach (var problem in files.Problems.Except(files.Manifest.Problems))
        {
            report.Error(problem);
        }

        // Images: decode, alpha channel, transparent pixels, one square size for the poses.
        report.Line();
        report.Line("Images:");
        var sizes = new Dictionary<(int, int), List<string>>();
        foreach (var (key, path) in files.Images)
        {
            CheckImage(report, key, path, out var size);
            if (size is { } s)
            {
                (sizes.TryGetValue(s, out var list) ? list : sizes[s] = []).Add(key);
            }
        }

        foreach (var path in files.EdgeImages)
        {
            CheckImage(report, Path.GetFileNameWithoutExtension(path) + " (edge, not shown by the app)", path, out _);
        }

        var unknown = Directory.EnumerateFiles(folder, "*.png")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(k => SpritePackFiles.PoseOf(k) is null && !SpritePackFiles.IsEdge(k))
            .ToList();
        foreach (var name in unknown)
        {
            report.Warn($"{name}.png is not a pose name and is ignored");
        }

        if (sizes.Count == 1)
        {
            var (w, h) = sizes.Keys.First();
            if (w == h)
            {
                report.Ok($"all {files.Images.Count} pose images are {w}x{h} squares (anchors apply to every pose)");
            }
            else
            {
                report.Error($"pose images are {w}x{h}, not square; run Pet.SpriteCli prepare");
            }
        }
        else if (sizes.Count > 1)
        {
            report.Error("pose images differ in size (" + string.Join("; ", sizes.Select(p => $"{p.Key.Item1}x{p.Key.Item2}: {string.Join(", ", p.Value)}")) + "); run Pet.SpriteCli prepare");
        }

        // Blink pairs.
        report.Line();
        report.Line("Blink pairs:");
        foreach (var blink in files.Images.Keys.Where(k => SpritePackFiles.PoseOf(k) == "blink"))
        {
            var idle = "idle" + blink[5..];
            if (files.Images.ContainsKey(idle))
            {
                report.Ok($"{blink}.png pairs with {idle}.png");
            }
            else
            {
                report.Warn($"{blink}.png has no {idle}.png to pair with (it is only used for Paused when sleep.png is missing)");
            }
        }

        foreach (var idle in files.Variants.TryGetValue("idle", out var idles) ? idles : [])
        {
            if (files.BlinkFor(idle.Key) is null)
            {
                report.Warn($"{idle.Key}.png has no blink image; it will not blink");
            }
        }

        // Weights.
        report.Line();
        report.Line(File.Exists(Path.Combine(folder, "weights.json")) ? "Weights (weights.json):" : "Weights: no weights.json, every image weighs 1");
        foreach (var (key, weight) in files.Weights)
        {
            if (File.Exists(Path.Combine(folder, key + ".png")))
            {
                report.Ok($"{key} = {weight}");
            }
            else
            {
                report.Warn($"weights.json names {key}, which has no image");
            }
        }

        foreach (var (pose, variants) in files.Variants.Where(v => v.Value.Count > 1))
        {
            var total = variants.Sum(v => v.Weight);
            report.Line($"  {pose}: " + string.Join(", ", variants.Select(v => $"{v.Key} {v.Weight / total:P0}")));
        }

        // Anchors.
        report.Line();
        if (!files.HasAnchorsFile)
        {
            report.Warn("no anchors.json; the defaults are used");
        }

        CheckAnchors(report, files.HasAnchorsFile ? "anchors.json (over the defaults)" : "default anchors", files.Anchors);

        // Optional pack.json (suggested theme, default options) and theme.json (the pack's own theme).
        report.Line();
        CheckManifestAndTheme(folder, files.Manifest, report);

        // How each state is drawn.
        report.Line();
        report.Line("States (as PngSpritePack draws them, after the fall-backs):");
        try
        {
            var pack = new PngSpritePack(files, fixedVariants: true);
            var stage = new SpriteStage(pack);
            foreach (var state in Enum.GetValues<AnimationState>())
            {
                stage.Render(state, TimeSpan.Zero);
                stage.Render(state, TimeSpan.FromSeconds(0.5));
                report.Line($"  {state,-10} {pack.Describe(state)}");
            }

            var hand = pack.AnchorsFor(AnimationState.Pointing).Hand;
            report.Line($"  Pointing hand as drawn (facing right): ({hand.X:0.#}, {hand.Y:0.#}) %; the pet mirrors it towards the target");
        }
        catch (Exception ex)
        {
            report.Error($"the pack failed to load or draw: {ex.Message}");
        }

        report.Line();
        var bytes = Directory.EnumerateFiles(folder).Sum(f => new FileInfo(f).Length);
        report.Line($"Folder size: {bytes / 1024.0 / 1024.0:0.00} MB in {Directory.EnumerateFiles(folder).Count()} files");
    }

    private static void CheckManifestAndTheme(string folder, PackManifest manifest, Report report)
    {
        var hasManifest = File.Exists(Path.Combine(folder, PackManifest.FileName));
        var themePath = Path.Combine(folder, ThemeRegistry.PackThemeFile);
        var hasTheme = File.Exists(themePath);
        report.Line(hasManifest || hasTheme ? "Pack options and theme (pack.json, theme.json):" : "Pack options and theme: no pack.json or theme.json (both optional)");
        if (hasManifest && !manifest.Unusable)
        {
            var d = manifest.Defaults;
            var set = d is null ? "no defaults" : string.Join(
                ", ",
                new (string Key, object? Value)[]
                {
                    ("blinkRate", d.BlinkRate), ("variantSeconds", d.VariantSeconds), ("heartsOnClick", d.HeartsOnClick),
                    ("poutOnClicks", d.PoutOnClicks), ("hoverReaction", d.HoverReaction), ("idleChatter", d.IdleChatter),
                    ("chatterMinutes", d.ChatterMinutes), ("pointingHand", d.PointingHand),
                }.Where(p => p.Value is not null).Select(p => $"{p.Key} {p.Value}"));
            report.Ok($"pack.json: theme {manifest.Theme ?? "(none)"}; {(set.Length == 0 ? "no defaults" : set)}");
            if (manifest.Theme is { } theme)
            {
                var themes = new ThemeRegistry(ThemeRegistry.DefaultBuiltInFolder, ThemeRegistry.DefaultUserFolder, SpritePacks.Folders);
                if (themes.Find(theme) is null && !(hasTheme && theme.Equals(Path.GetFileName(folder) + ThemeRegistry.PackSuffix, StringComparison.OrdinalIgnoreCase)))
                {
                    report.Warn($"pack.json suggests the theme \"{theme}\", which is not in the theme list (the app would show musume)");
                }
            }
        }

        if (hasTheme && ThemeFile.Read(themePath) is { Tokens: { } tokens })
        {
            report.Ok($"theme.json reads ({tokens.Scheme.ToString().ToLowerInvariant()}); listed as \"{Path.GetFileName(folder)}{ThemeRegistry.PackSuffix}\"");
        }

        foreach (var finding in SpritePackCheck.ManifestAndTheme(folder))
        {
            if (finding.IsError)
            {
                report.Error(finding.Text);
            }
            else
            {
                report.Warn(finding.Text);
            }
        }
    }

    private static void CheckImage(Report report, string label, string path, out (int, int)? size)
    {
        size = null;
        try
        {
            var image = Argb.Load(path);
            size = (image.Width, image.Height);
            var kb = new FileInfo(path).Length / 1024.0;
            if (!image.FileHadAlpha)
            {
                report.Error($"{label}: {image.Width}x{image.Height}, no alpha channel; run Pet.SpriteCli prepare");
            }
            else if (Prepare.NeedsWhiteRemoved(image))
            {
                report.Error($"{label}: {image.Width}x{image.Height}, almost no transparent pixels (a painted background?); run Pet.SpriteCli prepare");
            }
            else
            {
                report.Ok($"{label}: {image.Width}x{image.Height}, alpha, {kb:0} KB");
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OutOfMemoryException)
        {
            report.Error($"{label}: does not decode ({ex.Message})");
        }
    }

    private static void CheckAnchors(Report report, string title, SpriteAnchors anchors)
    {
        report.Line($"Anchors, {title} (percent of the sprite square):");
        foreach (var (name, p) in anchors.All)
        {
            if (p.X is >= 0 and <= 100 && p.Y is >= 0 and <= 100)
            {
                report.Ok($"{name,-6} ({p.X:0.#}, {p.Y:0.#})");
            }
            else
            {
                report.Error($"{name,-6} ({p.X:0.#}, {p.Y:0.#}) lies outside 0-100");
            }
        }
    }

    private sealed class Report
    {
        private readonly StringBuilder _text = new();

        public int Errors { get; private set; }

        public int Warnings { get; private set; }

        public void Line(string text = "") => _text.AppendLine(text);

        public void Ok(string text) => _text.AppendLine($"  ok    {text}");

        public void Warn(string text)
        {
            Warnings++;
            _text.AppendLine($"  WARN  {text}");
        }

        public void Error(string text)
        {
            Errors++;
            _text.AppendLine($"  ERROR {text}");
        }

        public override string ToString() => _text.ToString();
    }
}
