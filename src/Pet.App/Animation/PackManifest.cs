using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pet.Common.Settings;

namespace Pet.App.Animation;

/// <summary>
/// A sprite pack's optional <c>pack.json</c>: the theme it suggests and its default options, for example
/// <c>{ "theme": "musume", "defaults": { "blinkRate": "Slow", "variantSeconds": 45, "heartsOnClick": true } }</c>
/// (keys of <see cref="PackOptions"/> in camel case; enums by name). A broken file is reported and ignored: the pack
/// still loads with the app's defaults.
/// </summary>
/// <param name="Theme">The theme the pack suggests (a name in the theme list), or null.</param>
/// <param name="Defaults">The pack's default options, or null.</param>
/// <param name="Problems">What was wrong with the file.</param>
/// <param name="Unusable">True when the file exists but could not be used at all (it is ignored).</param>
public sealed record PackManifest(string? Theme, PackOptions? Defaults, IReadOnlyList<string> Problems, bool Unusable = false)
{
    /// <summary>The manifest's file name.</summary>
    public const string FileName = "pack.json";

    /// <summary>The largest <c>pack.json</c> read.</summary>
    public const long MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = 8,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>No manifest.</summary>
    public static PackManifest None { get; } = new(null, null, []);

    /// <summary>Reads <c>pack.json</c> in <paramref name="folder"/> (<see cref="None"/> when there is none); never throws.</summary>
    public static PackManifest Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return None;
            }

            if (info.Length > MaxBytes)
            {
                return new PackManifest(null, null, [$"pack.json is {info.Length / 1024} KB, more than {MaxBytes / 1024} KB; ignored"], Unusable: true);
            }

            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new PackManifest(null, null, [$"pack.json could not be read ({ex.Message}); ignored"], Unusable: true);
        }
    }

    /// <summary>Reads manifest JSON text; never throws.</summary>
    public static PackManifest Parse(string json)
    {
        Shape? file;
        try
        {
            file = JsonSerializer.Deserialize<Shape>(json, Options);
        }
        catch (JsonException ex)
        {
            return new PackManifest(null, null, [$"pack.json is not valid JSON for a pack manifest (at {ex.Path ?? "the start"}, line {(ex.LineNumber ?? 0) + 1}); ignored"], Unusable: true);
        }

        if (file is null)
        {
            return new PackManifest(null, null, ["pack.json is empty; ignored"], Unusable: true);
        }

        var problems = new List<string>();
        var defaults = file.Defaults;
        if (defaults?.VariantSeconds is { } seconds and (< PackBehaviour.MinVariantSeconds or > PackBehaviour.MaxVariantSeconds))
        {
            problems.Add($"pack.json: variantSeconds {seconds} is outside {PackBehaviour.MinVariantSeconds}-{PackBehaviour.MaxVariantSeconds}; it is limited to that range");
        }

        if (defaults?.ChatterMinutes is { } minutes and (< PackBehaviour.MinChatterMinutes or > PackBehaviour.MaxChatterMinutes))
        {
            problems.Add($"pack.json: chatterMinutes {minutes} is outside {PackBehaviour.MinChatterMinutes}-{PackBehaviour.MaxChatterMinutes}; it is limited to that range");
        }

        var theme = string.IsNullOrWhiteSpace(file.Theme) ? null : file.Theme.Trim();
        return new PackManifest(theme, defaults, problems);
    }

    /// <summary>The file's shape.</summary>
    private sealed record Shape(string? Theme, PackOptions? Defaults);
}
