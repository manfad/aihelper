using System.Text.RegularExpressions;
using Pet.Common.Settings;

namespace Pet.Privacy;

/// <summary>
/// Decides whether a window is on the user's exclusion list (plan section 7). Built from the persisted
/// <see cref="ExclusionRules"/>. A pattern without <c>*</c> or <c>?</c> is a case-insensitive substring; with them
/// it is a case-insensitive glob over the whole value. Immutable and thread-safe.
/// </summary>
public sealed class ExclusionList
{
    private readonly IReadOnlyList<Func<string, bool>> _process;
    private readonly IReadOnlyList<Func<string, bool>> _title;

    private ExclusionList(IEnumerable<string> processPatterns, IEnumerable<string> titlePatterns)
    {
        _process = [.. processPatterns.Select(p => StripExe(p.Trim())).Where(p => p.Length > 0).Select(Compile)];
        _title = [.. titlePatterns.Select(p => p.Trim()).Where(p => p.Length > 0).Select(Compile)];
    }

    /// <summary>A list that excludes nothing.</summary>
    public static ExclusionList Empty { get; } = new([], []);

    /// <summary>Builds the matcher for <paramref name="rules"/>.</summary>
    public static ExclusionList From(ExclusionRules rules) => new(rules.ProcessNames, rules.TitlePatterns);

    /// <summary>True when the window's process name or title matches any pattern.</summary>
    /// <param name="process">Process name, with or without <c>.exe</c>.</param>
    /// <param name="title">Window title.</param>
    public bool Excludes(string process, string title)
    {
        var name = StripExe(process ?? string.Empty);
        return _process.Any(match => match(name)) || _title.Any(match => match(title ?? string.Empty));
    }

    private static Func<string, bool> Compile(string pattern)
    {
        if (pattern.IndexOfAny(['*', '?']) < 0)
        {
            return value => value.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }

        var regex = new Regex(
            "^" + Regex.Escape(pattern).Replace(@"\*", ".*", StringComparison.Ordinal).Replace(@"\?", ".", StringComparison.Ordinal) + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
            TimeSpan.FromMilliseconds(50));
        return value =>
        {
            try
            {
                return regex.IsMatch(value);
            }
            catch (RegexMatchTimeoutException)
            {
                // A pathological title must not let a window slip through: treat it as excluded.
                return true;
            }
        };
    }

    private static string StripExe(string value) =>
        value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
}
