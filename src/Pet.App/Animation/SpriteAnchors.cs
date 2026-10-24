using System.Text.Json;
using System.Windows;

namespace Pet.App.Animation;

/// <summary>
/// Where effects attach to the character, as percent (0–100) of the sprite square: cheeks (blush), sweat drop, mark
/// ("?"), think bubble (and the sleeping Z), heart (a click) and hand (where the pointer arrow starts). A sprite pack's
/// <c>anchors.json</c> overrides any of them; the names follow claude-musume's <c>art.py</c>, plus <c>hand</c>.
/// </summary>
/// <param name="CheekL">Left cheek.</param>
/// <param name="CheekR">Right cheek.</param>
/// <param name="Sweat">Sweat drop (confused).</param>
/// <param name="Mark">The "?" (confused) and sparkles (celebrate).</param>
/// <param name="Think">Think bubble (thinking) and Z (paused).</param>
/// <param name="Heart">Heart (click).</param>
/// <param name="Hand">The pointing hand, where the overlay arrow starts.</param>
public sealed record SpriteAnchors(Point CheekL, Point CheekR, Point Sweat, Point Mark, Point Think, Point Heart, Point Hand)
{
    /// <summary>The names used in <c>anchors.json</c>, in the order of the record.</summary>
    public static readonly IReadOnlyList<string> Names = ["cheekL", "cheekR", "sweat", "mark", "think", "heart", "hand"];

    /// <summary>The defaults of claude-musume's <c>art.py</c>, plus a hand at the right side, about two thirds down.</summary>
    public static SpriteAnchors Defaults { get; } = new(
        new Point(38, 58),
        new Point(62, 58),
        new Point(78, 24),
        new Point(86, 8),
        new Point(80, 6),
        new Point(50, 4),
        new Point(90, 62));

    /// <summary>Every anchor with its name.</summary>
    public IEnumerable<(string Name, Point Value)> All =>
    [
        ("cheekL", CheekL), ("cheekR", CheekR), ("sweat", Sweat), ("mark", Mark), ("think", Think), ("heart", Heart), ("hand", Hand),
    ];

    /// <summary>The same anchors on a horizontally mirrored sprite (x becomes 100 − x).</summary>
    public SpriteAnchors Mirrored() => new(Flip(CheekR), Flip(CheekL), Flip(Sweat), Flip(Mark), Flip(Think), Flip(Heart), Flip(Hand));

    /// <summary>Every anchor moved by <paramref name="map"/> (for a pose drawn smaller or shifted within the square).</summary>
    public SpriteAnchors Map(Func<Point, Point> map) =>
        new(map(CheekL), map(CheekR), map(Sweat), map(Mark), map(Think), map(Heart), map(Hand));

    /// <summary>
    /// Reads <c>{"name": [x, y], …}</c> over <paramref name="fallback"/>; unknown names and malformed entries are
    /// skipped and reported in <paramref name="problems"/>.
    /// </summary>
    public static SpriteAnchors Parse(string json, SpriteAnchors fallback, ICollection<string> problems)
    {
        var values = fallback.All.ToDictionary(a => a.Name, a => a.Value, StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            problems.Add("anchors.json is not an object");
            return fallback;
        }

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Name.StartsWith('_'))
            {
                continue;
            }

            if (!values.ContainsKey(property.Name))
            {
                problems.Add($"anchors.json: unknown anchor '{property.Name}'");
                continue;
            }

            if (property.Value.ValueKind != JsonValueKind.Array
                || property.Value.GetArrayLength() != 2
                || !property.Value[0].TryGetDouble(out var x)
                || !property.Value[1].TryGetDouble(out var y))
            {
                problems.Add($"anchors.json: '{property.Name}' is not [x, y]");
                continue;
            }

            values[property.Name] = new Point(x, y);
        }

        return new SpriteAnchors(values["cheekL"], values["cheekR"], values["sweat"], values["mark"], values["think"], values["heart"], values["hand"]);
    }

    private static Point Flip(Point p) => new(100 - p.X, p.Y);
}
