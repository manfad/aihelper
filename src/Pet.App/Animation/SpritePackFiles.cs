using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pet.App.Animation;

/// <summary>One image of a pose and how often it is picked.</summary>
/// <param name="Key">The file name without extension ("happy_smile").</param>
/// <param name="Weight">Relative weight from <c>weights.json</c> (1 when not listed).</param>
public readonly record struct SpriteVariant(string Key, double Weight);

/// <summary>
/// The file conventions of a PNG sprite pack folder, after claude-musume's <c>art.py</c> (MIT): a pose image is named
/// after its pose, optionally followed by <c>_description</c> for a variant (<c>happy_smile.png</c>); <c>weights.json</c>
/// gives each image a weight (missing = 1, 0 = never shown; <c>idle</c> always loads); <c>blink_x.png</c> pairs with
/// <c>idle_x.png</c>; <c>anchors.json</c> places the effects (<see cref="SpriteAnchors"/>); <c>pack.json</c> suggests a
/// theme and default options (<see cref="PackManifest"/>); <c>edge_*.png</c> are docking
/// poses the app does not use. Only names, weights and anchors are read here: no image is decoded.
/// </summary>
public sealed partial class SpritePackFiles
{
    /// <summary>Every pose a pack can provide; <c>idle</c> is required, the rest fall back (see <c>PngSpritePack</c>).</summary>
    public static readonly IReadOnlyList<string> Poses = ["idle", "blink", "happy", "worried", "working", "drag", "sleep", "wave", "cheer", "pout", "pointing"];

    private SpritePackFiles(string folder)
    {
        Folder = folder;
        Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
    }

    /// <summary>The pack folder.</summary>
    public string Folder { get; }

    /// <summary>The pack's name (its folder name).</summary>
    public string Name { get; }

    /// <summary>Pose images by key (file name without extension) → full path, weight-0 images left out (except idle).</summary>
    public IReadOnlyDictionary<string, string> Images { get; private set; } = new Dictionary<string, string>();

    /// <summary>Docking images (<c>edge_left.png</c> …): listed so tools can check them; the app does not show them.</summary>
    public IReadOnlyList<string> EdgeImages { get; private set; } = [];

    /// <summary>Selectable images per pose, the plain one (no description) first; blink images are paired, never picked.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<SpriteVariant>> Variants { get; private set; } = new Dictionary<string, IReadOnlyList<SpriteVariant>>();

    /// <summary>Weights from <c>weights.json</c> (empty when there is none).</summary>
    public IReadOnlyDictionary<string, double> Weights { get; private set; } = new Dictionary<string, double>();

    /// <summary>Anchors from <c>anchors.json</c> over <see cref="SpriteAnchors.Defaults"/>.</summary>
    public SpriteAnchors Anchors { get; private set; } = SpriteAnchors.Defaults;

    /// <summary>True when <c>anchors.json</c> exists.</summary>
    public bool HasAnchorsFile { get; private set; }

    /// <summary>The optional <c>pack.json</c>: suggested theme and default options (<see cref="PackManifest.None"/> without one).</summary>
    public PackManifest Manifest { get; private set; } = PackManifest.None;

    /// <summary>What could not be read (a broken <c>weights.json</c> or <c>anchors.json</c>); the pack still works.</summary>
    public IReadOnlyList<string> Problems { get; private set; } = [];

    /// <summary>True when the pack has the one required image, <c>idle.png</c>.</summary>
    public bool HasIdle => Images.ContainsKey("idle");

    /// <summary>True when <paramref name="folder"/> looks like a pack (it has an <c>idle.png</c>).</summary>
    public static bool IsPack(string folder) => File.Exists(Path.Combine(folder, "idle.png"));

    /// <summary>The pose a file name belongs to ("happy" for <c>happy_smile</c>), or null when it is not a pose image.</summary>
    public static string? PoseOf(string key) => PoseFile().Match(key) is { Success: true } m ? m.Groups[1].Value.ToLowerInvariant() : null;

    /// <summary>True for a docking image name (<c>edge_left</c> …).</summary>
    public static bool IsEdge(string key) => EdgeFile().IsMatch(key);

    /// <summary>Reads the names, weights and anchors in <paramref name="folder"/>.</summary>
    public static SpritePackFiles Read(string folder)
    {
        var pack = new SpritePackFiles(folder);
        var problems = new List<string>();
        pack.Weights = ReadWeights(Path.Combine(folder, "weights.json"), problems);

        var images = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<string>();
        if (Directory.Exists(folder))
        {
            foreach (var path in Directory.EnumerateFiles(folder, "*.png").Order(StringComparer.Ordinal))
            {
                var key = Path.GetFileNameWithoutExtension(path);
                if (IsEdge(key))
                {
                    edges.Add(path);
                }
                else if (PoseOf(key) is not null && (pack.WeightOf(key) > 0 || key == "idle"))
                {
                    images[key] = path;
                }
            }
        }

        pack.Images = images;
        pack.EdgeImages = edges;

        // The plain image first, then the variants by name; blink images pair with idle images and are never picked.
        var variants = new Dictionary<string, IReadOnlyList<SpriteVariant>>(StringComparer.Ordinal);
        foreach (var group in images.Keys.GroupBy(k => PoseOf(k)!).Where(g => g.Key != "blink"))
        {
            var list = group
                .OrderBy(k => k == group.Key ? 0 : 1)
                .ThenBy(k => k, StringComparer.Ordinal)
                .Where(k => pack.WeightOf(k) > 0 || k == "idle")
                .Select(k => new SpriteVariant(k, Math.Max(pack.WeightOf(k), k == "idle" ? 1 : 0)))
                .ToList();
            if (list.Count > 0)
            {
                variants[group.Key] = list;
            }
        }

        pack.Variants = variants;

        var anchorsPath = Path.Combine(folder, "anchors.json");
        pack.HasAnchorsFile = File.Exists(anchorsPath);
        if (pack.HasAnchorsFile)
        {
            try
            {
                pack.Anchors = SpriteAnchors.Parse(File.ReadAllText(anchorsPath), SpriteAnchors.Defaults, problems);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                problems.Add($"anchors.json could not be read ({ex.Message}); using the defaults");
            }
        }

        pack.Manifest = PackManifest.Read(folder);
        problems.AddRange(pack.Manifest.Problems);
        pack.Problems = problems;
        return pack;
    }

    /// <summary>The weight of <paramref name="key"/> (1 when not listed).</summary>
    public double WeightOf(string key) => Weights.TryGetValue(key, out var w) ? w : 1;

    /// <summary>The closed-eyes image that pairs with <paramref name="key"/>: <c>idle</c> → <c>blink</c>, <c>idle_x</c> → <c>blink_x</c>.</summary>
    public string? BlinkFor(string key)
    {
        if (!key.StartsWith("idle", StringComparison.Ordinal))
        {
            return null;
        }

        var blink = "blink" + key[4..];
        return Images.ContainsKey(blink) ? blink : null;
    }

    /// <summary>True when the pack has at least one selectable image for <paramref name="pose"/>.</summary>
    public bool Has(string pose) => Variants.ContainsKey(pose) || (pose == "blink" && Images.ContainsKey("blink"));

    private static Dictionary<string, double> ReadWeights(string path, ICollection<string> problems)
    {
        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return weights;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                problems.Add("weights.json is not an object");
                return weights;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                // Keys starting with "_" are notes.
                if (property.Name.StartsWith('_'))
                {
                    continue;
                }

                if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetDouble(out var w) && w >= 0)
                {
                    weights[property.Name] = w;
                }
                else
                {
                    problems.Add($"weights.json: '{property.Name}' is not a number ≥ 0");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            problems.Add($"weights.json could not be read ({ex.Message}); every image weighs 1");
        }

        return weights;
    }

    [GeneratedRegex("^(idle|blink|happy|worried|working|drag|sleep|wave|cheer|pout|pointing)(?:[_-].+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex PoseFile();

    [GeneratedRegex("^edge_(left|right|top|bottom)(?:[_-].+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex EdgeFile();
}
