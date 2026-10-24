namespace Pet.SpriteCli.Art;

/// <summary>
/// The characters <c>Pet.SpriteCli draw</c> can draw: name → drawer. This is the only place that knows the list; a new
/// character is one new file plus one line here.
/// </summary>
internal static class Characters
{
    private static readonly IReadOnlyDictionary<string, Func<CharacterArt>> All = new Dictionary<string, Func<CharacterArt>>(StringComparer.OrdinalIgnoreCase)
    {
        ["tinkerbell"] = TinkerBell.Create,
    };

    /// <summary>Every character name, for the usage text and errors.</summary>
    public static IEnumerable<string> Names => All.Keys.Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>The drawer named <paramref name="name"/> (any case), or null.</summary>
    public static Func<CharacterArt>? Find(string name) => All.TryGetValue(name, out var create) ? create : null;
}
