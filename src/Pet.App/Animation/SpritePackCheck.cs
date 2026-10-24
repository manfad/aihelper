using System.IO;
using System.Windows.Media.Imaging;
using Pet.Common.Themes;

namespace Pet.App.Animation;

/// <summary>One thing a pack check found: an error (the pack cannot be used) or a warning (it works, with a fall-back).</summary>
/// <param name="IsError">True for an error.</param>
/// <param name="Text">What was found.</param>
public sealed record PackFinding(bool IsError, string Text);

/// <summary>
/// Checks a sprite pack folder before the app takes it in (Settings → Pet → Import pack…) and for
/// <c>Pet.SpriteCli check</c>: the files the app reads (<see cref="SpritePackFiles"/>, <c>idle.png</c> required), that every
/// pose image decodes, the folder's size, and the optional <c>pack.json</c> (<see cref="PackManifest"/>) and
/// <c>theme.json</c> (<see cref="ThemeFile"/>). Never throws.
/// </summary>
public static class SpritePackCheck
{
    /// <summary>The largest pack folder imported.</summary>
    public const long MaxFolderBytes = 64L * 1024 * 1024;

    /// <summary>The most files a pack folder may hold.</summary>
    public const int MaxFiles = 400;

    /// <summary>Everything wrong with the pack in <paramref name="folder"/>, errors first.</summary>
    public static IReadOnlyList<PackFinding> Validate(string folder)
    {
        var findings = new List<PackFinding>();
        if (!Directory.Exists(folder))
        {
            return [new(true, $"the folder {folder} does not exist")];
        }

        try
        {
            var files = Directory.GetFiles(folder);
            var bytes = files.Sum(f => new FileInfo(f).Length);
            if (files.Length > MaxFiles)
            {
                findings.Add(new(true, $"the folder holds {files.Length} files; a pack has at most {MaxFiles}"));
            }

            if (bytes > MaxFolderBytes)
            {
                findings.Add(new(true, $"the folder is {bytes / 1024 / 1024} MB; a pack is at most {MaxFolderBytes / 1024 / 1024} MB (run Pet.SpriteCli prepare to shrink the images)"));
            }

            if (Directory.GetDirectories(folder).Length > 0)
            {
                findings.Add(new(false, "sub-folders are ignored"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [new(true, $"the folder could not be read ({ex.Message})")];
        }

        var pack = SpritePackFiles.Read(folder);
        if (!pack.HasIdle)
        {
            findings.Add(new(true, "idle.png is missing (every pack needs it)"));
        }

        findings.AddRange(pack.Problems.Where(p => !p.StartsWith("pack.json", StringComparison.Ordinal)).Select(p => new PackFinding(false, p)));
        foreach (var (key, path) in pack.Images)
        {
            if (Decode(path) is { } problem)
            {
                findings.Add(new(true, $"{key}.png does not decode ({problem})"));
            }
        }

        // The pack works without its pack.json and theme.json (they are ignored when broken), so for an import those are warnings.
        findings.AddRange(ManifestAndTheme(folder).Select(f => f with { IsError = false }));
        return findings.OrderByDescending(f => f.IsError).ToList();
    }

    /// <summary>
    /// What is wrong with the pack's optional <c>pack.json</c> and <c>theme.json</c> (empty when absent or clean). A file
    /// that cannot be used at all is an error; a repaired value or a readability problem is a warning.
    /// </summary>
    public static IReadOnlyList<PackFinding> ManifestAndTheme(string folder)
    {
        var manifest = PackManifest.Read(folder);
        var findings = manifest.Problems.Select(p => new PackFinding(manifest.Unusable, p)).ToList();
        var themePath = Path.Combine(folder, ThemeRegistry.PackThemeFile);
        if (File.Exists(themePath))
        {
            var theme = ThemeFile.Read(themePath);
            if (theme.Tokens is null)
            {
                findings.Add(new(true, $"theme.json cannot be used ({theme.Error}); the pack's theme would show musume"));
            }
            else
            {
                findings.AddRange(theme.Problems.Select(p => new PackFinding(false, $"theme.json: {p}")));
                findings.AddRange(ThemeContrast.Warnings(theme.Tokens).Select(w => new PackFinding(false, $"theme.json: {w}")));
            }
        }

        return findings;
    }

    private static string? Decode(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            return decoder.Frames.Count == 0 || decoder.Frames[0].PixelWidth == 0 ? "no image in the file" : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return ex.Message;
        }
    }
}
