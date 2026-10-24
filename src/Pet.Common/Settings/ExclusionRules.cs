namespace Pet.Common.Settings;

/// <summary>
/// The user's exclusion list as stored in settings (plan section 7): windows whose process name or title matches
/// are blacked out in captures and dropped from screen models. A pattern without <c>*</c> or <c>?</c> matches as a
/// case-insensitive substring; with them it is a case-insensitive glob over the whole value.
/// The matching itself lives in <c>Pet.Privacy.ExclusionList</c>.
/// </summary>
public sealed record ExclusionRules
{
    /// <summary>Suggested process names: common password managers and private messengers.</summary>
    public static IReadOnlyList<string> DefaultProcessNames { get; } =
        ["1Password", "Bitwarden", "KeePass", "LastPass", "Dashlane", "Signal"];

    /// <summary>Suggested title keywords for banking and secrets.</summary>
    public static IReadOnlyList<string> DefaultTitlePatterns { get; } = ["password", "bank", "wallet"];

    /// <summary>Process-name patterns (without <c>.exe</c>).</summary>
    public IReadOnlyList<string> ProcessNames { get; init; } = DefaultProcessNames;

    /// <summary>Window-title patterns.</summary>
    public IReadOnlyList<string> TitlePatterns { get; init; } = DefaultTitlePatterns;
}
