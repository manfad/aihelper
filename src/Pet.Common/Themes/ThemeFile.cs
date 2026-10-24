using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Pet.Common.Themes;

/// <summary>What reading a theme file gave: the tokens (null when the file is unusable), what was repaired, and why it failed.</summary>
/// <param name="Tokens">The tokens, with every missing or bad token replaced by the scheme's default; null when <paramref name="Error"/> is set.</param>
/// <param name="Problems">What was wrong but repaired (a missing token, a bad hex value, an unknown key); the theme still works.</param>
/// <param name="Error">Why the file cannot be used at all (unreadable, too large, not a JSON object); null when it loaded.</param>
/// <param name="DeclaredName">The <c>name</c> written inside the file, if any (only used to name an imported copy).</param>
public sealed record ThemeFileResult(ThemeTokens? Tokens, IReadOnlyList<string> Problems, string? Error, string? DeclaredName = null)
{
    /// <summary>True when the tokens are usable.</summary>
    public bool IsUsable => Tokens is not null;
}

/// <summary>
/// Reads and writes theme files: one flat JSON object of tokens (<see cref="ThemeTokens.Colors"/> as <c>"#RRGGBB"</c> or
/// <c>"#AARRGGBB"</c> strings, <c>radius</c>, <c>fontFamily</c>, <c>fontSize</c>, <c>shadowOpacity</c>, <c>scheme</c>), plus
/// optional <c>name</c> and <c>description</c>; keys starting with <c>_</c> are notes.
/// <para>Every way a theme file can be wrong, and what happens (the theme registry and the app never see an exception):</para>
/// <list type="number">
/// <item>The file does not exist, is locked, or cannot be read (permissions): <see cref="ThemeFileResult.Error"/>; the
/// app falls back to <c>musume</c> with a notice.</item>
/// <item>The file is enormous (over <see cref="MaxBytes"/>): refused before it is read, same fall-back.</item>
/// <item>The text is not JSON, is nested deeper than a theme can be, or is not an object: same fall-back.</item>
/// <item>A token is missing: it takes the value of the built-in theme of the same scheme (<c>musume</c> or
/// <c>musume-dark</c>), and the problem list names it. An empty object is a complete copy of that theme.</item>
/// <item>A colour is not <c>#RRGGBB</c> / <c>#AARRGGBB</c> (a typo, a CSS name, a number): that token takes the default.</item>
/// <item>A number is not a number, or is out of range (<c>radius: 500</c>): clamped to its range or defaulted.</item>
/// <item><c>scheme</c> is not <c>light</c> or <c>dark</c>: light. <c>fontFamily</c> is empty, too long or has control
/// characters: Segoe UI.</item>
/// <item>A key appears twice: the last one wins. An unknown key: ignored (a typo is named, so it can be fixed).</item>
/// <item>Two themes with the same name (a user theme named like a built-in): handled by <see cref="ThemeRegistry"/> (the
/// user's copy wins and "Reset to built-in" removes it). A name with characters a file name cannot have: <see cref="SafeName"/>.</item>
/// <item>A theme that makes text unreadable (ink on surface below WCAG 4.5:1): it loads as asked — the user's choice — and
/// <see cref="ThemeContrast.Warnings"/> says so in the editor.</item>
/// </list>
/// </summary>
public static class ThemeFile
{
    /// <summary>The largest theme file read (a complete theme is about 1 KB).</summary>
    public const long MaxBytes = 64 * 1024;

    /// <summary>The longest theme name kept.</summary>
    public const int MaxNameLength = 48;

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        MaxDepth = 4,
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Reads the theme file at <paramref name="path"/>; never throws.</summary>
    public static ThemeFileResult Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return Broken($"the file {path} does not exist");
            }

            if (info.Length > MaxBytes)
            {
                return Broken($"the file is {info.Length / 1024} KB; a theme is at most {MaxBytes / 1024} KB");
            }

            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
        {
            return Broken($"the file could not be read ({ex.Message})");
        }
    }

    /// <summary>Reads theme JSON text; never throws.</summary>
    public static ThemeFileResult Parse(string json)
    {
        if (json.Length > MaxBytes)
        {
            return Broken($"the text is longer than {MaxBytes / 1024} KB");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, ReadOptions);
        }
        catch (JsonException ex)
        {
            return Broken($"it is not valid JSON ({ex.Message})");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Broken("it is not a JSON object of tokens");
            }

            var problems = new List<string>();
            var scheme = ReadScheme(root, problems);
            var tokens = ThemeTokens.Fallback(scheme);
            var seen = new HashSet<string>(StringComparer.Ordinal) { "scheme" };
            string? name = null;
            foreach (var property in root.EnumerateObject())
            {
                var key = property.Name;
                if (key.StartsWith('_') || key == "scheme")
                {
                    continue;
                }

                if (!seen.Add(key) && key is not ("name" or "description"))
                {
                    problems.Add($"'{key}' appears more than once; the last one is used");
                }

                if (ThemeTokens.Colors.FirstOrDefault(c => c.Key == key) is { } color)
                {
                    if (property.Value.ValueKind == JsonValueKind.String && ThemeColor.TryParse(property.Value.GetString(), out var value))
                    {
                        tokens = color.Set(tokens, value);
                    }
                    else
                    {
                        problems.Add($"'{key}' is {Describe(property.Value)}, not #RRGGBB or #AARRGGBB; the default {color.Get(tokens)} is used");
                    }
                }
                else if (ThemeTokens.Numbers.FirstOrDefault(n => n.Key == key) is { } number)
                {
                    if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetDouble(out var value) && double.IsFinite(value))
                    {
                        var clamped = number.Clamp(value);
                        if (clamped != value)
                        {
                            problems.Add(string.Create(CultureInfo.InvariantCulture, $"'{key}' is {value}, outside {number.Min}-{number.Max}; {clamped} is used"));
                        }

                        tokens = number.Set(tokens, clamped);
                    }
                    else
                    {
                        problems.Add(string.Create(CultureInfo.InvariantCulture, $"'{key}' is {Describe(property.Value)}, not a number; the default {number.Get(tokens)} is used"));
                    }
                }
                else if (key == "fontFamily")
                {
                    var family = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()?.Trim() : null;
                    if (IsUsableFontFamily(family))
                    {
                        tokens = tokens with { FontFamily = family! };
                    }
                    else
                    {
                        problems.Add($"'fontFamily' is {Describe(property.Value)}; {tokens.FontFamily} is used");
                    }
                }
                else if (key == "name")
                {
                    name = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
                }
                else if (key != "description")
                {
                    problems.Add($"unknown key '{key}' is ignored");
                }
            }

            var missing = ThemeTokens.Colors.Select(c => c.Key)
                .Concat(ThemeTokens.Numbers.Select(n => n.Key))
                .Append("fontFamily")
                .Where(k => !seen.Contains(k))
                .ToList();
            if (missing.Count > 0)
            {
                var basis = scheme == ThemeScheme.Dark ? "musume-dark" : "musume";
                problems.Add($"missing {string.Join(", ", missing)}: taken from {basis}");
            }

            return new ThemeFileResult(tokens, problems, null, name);
        }
    }

    /// <summary>The theme as file text: every token, in <see cref="ThemeTokens.Colors"/> order.</summary>
    public static string Write(ThemeTokens tokens, string? name = null, string? description = null)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            if (!string.IsNullOrWhiteSpace(name))
            {
                json.WriteString("name", name);
            }

            if (!string.IsNullOrWhiteSpace(description))
            {
                json.WriteString("description", description);
            }

            json.WriteString("scheme", tokens.Scheme == ThemeScheme.Dark ? "dark" : "light");
            foreach (var color in ThemeTokens.Colors)
            {
                json.WriteString(color.Key, color.Get(tokens).ToString());
            }

            foreach (var number in ThemeTokens.Numbers)
            {
                json.WriteNumber(number.Key, Math.Round(number.Get(tokens), 3));
            }

            json.WriteString("fontFamily", tokens.FontFamily);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + Environment.NewLine;
    }

    /// <summary>Writes the theme to <paramref name="path"/> (through a temporary file, so a failed write leaves the old one).</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is read-only for this user.</exception>
    public static void Save(string path, ThemeTokens tokens, string name)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, Write(tokens, name), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// A theme name that is also a safe file name: trimmed, characters a file name cannot have replaced by <c>-</c>, at most
    /// <see cref="MaxNameLength"/> characters, never a reserved device name; <c>theme</c> when nothing is left.
    /// </summary>
    public static string SafeName(string? name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var text = new string((name ?? string.Empty).Trim().Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim(' ', '.', '-');
        if (text.Length > MaxNameLength)
        {
            text = text[..MaxNameLength].TrimEnd(' ', '.', '-');
        }

        var reserved = new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        if (reserved.Contains(text, StringComparer.OrdinalIgnoreCase))
        {
            text += "-theme";
        }

        return text.Length == 0 ? "theme" : text;
    }

    private static bool IsUsableFontFamily(string? family) =>
        !string.IsNullOrWhiteSpace(family) && family.Length <= ThemeTokens.MaxFontFamilyLength && !family.Any(char.IsControl);

    private static ThemeScheme ReadScheme(JsonElement root, List<string> problems)
    {
        if (!root.TryGetProperty("scheme", out var value))
        {
            return ThemeScheme.Light;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;
        if (string.Equals(text, "dark", StringComparison.OrdinalIgnoreCase))
        {
            return ThemeScheme.Dark;
        }

        if (!string.Equals(text, "light", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"'scheme' is {Describe(value)}, not light or dark; light is used");
        }

        return ThemeScheme.Light;
    }

    private static string Describe(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => $"\"{Shorten(value.GetString() ?? string.Empty)}\"",
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        JsonValueKind.Null => "null",
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "a list",
        _ => "empty",
    };

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..40] + "…";

    private static ThemeFileResult Broken(string error) => new(null, [], error);
}
