using System.Text;
using System.Text.RegularExpressions;

namespace Pet.Common.Text;

// ---------------------------------------------------------------------------------------------------------------
// Every way this can go wrong, written down before the code, and what the code does about each.
//
// The input is free text written by a model for a person: prose with a URL, a command, a path or a quoted thing to
// type in it. The finder must offer the snippet and nothing else, because the user pastes it into a shell or a
// browser. So it is deliberately conservative: a missed snippet costs a retype, a wrong or truncated one can run.
//
//  1. Trailing sentence punctuation. "Open https://example.com/a." must not copy the final dot (nor "," ";" ":" "!"
//     "?" or the "*" of Markdown bold). Handled by TrimUrl / TrimPathEnd / TrimSentenceEnd. A command may legitimately
//     end in dots ("cd ..", "git add ."): a single dot is only trimmed when it touches the previous word, and ".." is
//     kept.
//  2. A URL in brackets or quotes. The URL match stops at whitespace, < > " ' ) ] a backtick and curly quotes, so
//     "(see https://x.com/a)" and "`https://x.com`" copy the bare URL. Cost: a URL with ")" in its path (some wiki
//     links) is cut at it; that is accepted over copying a stray bracket. A match must parse as an absolute http(s)
//     URL with a host ("https://" alone is not a snippet).
//  3. A path inside a URL ("https://host/C:\x"). URL spans are blanked out before the path scan, so a URL never also
//     yields a path snippet. The same blanking is applied to spans already claimed as commands, so "git clone C:\repo"
//     is one command snippet, not a command plus a path.
//  4. A command inside quotes (type "winget install x"). The known-verb rule notices it is inside a quote pair or
//     backticks and ends at the closing mark; the same text found again by the quote rule has the same value and
//     is dropped as a duplicate (the more specific kind, Command, wins by priority).
//  5. A command that itself contains quotes (git commit -m "fix"). When the verb is not inside a quote pair, quotes
//     are part of the command and the run goes to the end of the line (never truncated at the first quote, which
//     would paste a broken command). Prose clause-cutting (" then ", ". Next sentence") is skipped for such runs.
//  6. Prose that merely starts with a verb ("Open git settings", "Run cmd as admin", "net result"). Plain verbs need
//     at least two words and a second word that is not a function word ("in", "as", "to", ...); verbs are
//     matched case-sensitively and in lower case ("Net", "Git" at a sentence start are prose); PowerShell verbs must
//     look like Verb-Noun with a capitalised noun ("Start-up" is prose).
//  7. Breadcrumbs and blockquotes ("Settings > Network", "> a note"). A bare ">" prompt only counts at the start of a
//     line and only when what follows starts with a known verb or an executable-looking word. "$ " must be followed by
//     a non-digit ("$ 5 off"). Prompts like "PS>", "PS C:\x>" and "C:\x>" are taken as they are.
//  8. UI labels in backticks (click `Start`, press `Ctrl+C`). A backticked single word is only a command if it is
//     a known verb, a path-like or executable-like word, or a Verb-Noun cmdlet; key chords (Ctrl+C, F5) and bare
//     words are not. A backticked URL or path is left to the URL / path rules (right kind, right label). Multi-word
//     backticked text is taken as written; a multi-word UI label in backticks will be offered (known, accepted).
//  9. Nested or unbalanced quotes (say "hi" now, curly inside curly, an odd number of marks). Straight quotes are
//     only paired when the number of marks after the trigger word is even, and a pair whose content starts or ends
//     with a space is treated as mis-paired and dropped. Curly quotes are only used when opening and closing marks
//     are balanced and never nested. Otherwise nothing is offered rather than a fragment.
// 10. Quotes that are not something to type (Click "OK"). The quote rule applies only to quotes after a trigger
//     word (type, enter, paste, name it, rename to, search for) in the same text, and "Enter key" / "Enter button" is
//     not a trigger. The step's "type:" action payload is always offered (one pair of quotes around it is removed).
// 11. Duplicates. The same value found by two rules, in two texts, or twice in one text is offered once, under the
//     highest-priority kind (Url, Command, Path, Text); at most four results.
// 12. Very long matches. Anything over the kind's limit (URL 2048, command and path 400, text 200) or under 2
//     characters is dropped, never truncated: a cut-off URL or command is worse than none. Input text is clamped to
//     8000 characters per text before any scan.
// 13. Right-to-left and invisible characters. Plain RTL letters are kept in the value. Bidi embeddings, overrides and
//     isolates (U+202A-202E, U+2066-2069) and control characters are removed from the value, because they can make
//     a pasted command read differently from what runs. The label wraps its preview in a first-strong isolate so
//     the quotes and the ellipsis stay put next to RTL text, and it is cut on a code point, never inside a
//     surrogate pair.
// 14. Spaces in paths. "C:\Program Files\App" is only taken whole when it is in quotes or backticks; a bare path ends
//     at the first space (a bare one is ambiguous with the next word). Trailing sentence punctuation and an unbalanced
//     ")" are trimmed; "C:\" alone is not a path.
// 15. Multi-line values and fences. Everything is single-line: a value never contains a line break. A fenced code
//     block contributes one command per non-empty line.
// 16. Catastrophic regex backtracking on hostile text. Every pattern has a match timeout; on timeout that text yields
//     nothing instead of hanging the UI thread.
// 17. Null or empty input. Null, empty and whitespace texts are skipped.
// ---------------------------------------------------------------------------------------------------------------

/// <summary>What a <see cref="CopySnippet"/> is, which also decides its label.</summary>
public enum CopySnippetKind
{
    /// <summary>An http(s) link.</summary>
    Url,

    /// <summary>A command line to run.</summary>
    Command,

    /// <summary>A file system path.</summary>
    Path,

    /// <summary>Text to type or paste somewhere.</summary>
    Text,
}

/// <summary>A piece of step text worth copying.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Value">Exactly what goes on the clipboard.</param>
/// <param name="Label">What copying it is called ("Copy link", "Copy command", "Copy path", "Copy "…""); the Copy button's accessible name.</param>
public sealed record CopySnippet(CopySnippetKind Kind, string Value, string Label);

/// <summary>
/// Finds links, commands, paths and text to type in the words of a step, so the UI can offer to copy them. Pure and
/// stateless: no UI, no clipboard, no knowledge of where the text came from. See the comment block above for what
/// it will and will not offer, and why.
/// </summary>
public static partial class CopyableText
{
    /// <summary>Most snippets returned.</summary>
    public const int MaxResults = 4;

    private const int MaxInputLength = 8000;
    private const int MaxUrlLength = 2048;
    private const int MaxLineValueLength = 400;
    private const int MaxTextLength = 200;
    private const int MinValueLength = 2;
    private const int PreviewLength = 18;
    private const int TimeoutMs = 250;
    private const string TypePrefix = "type:";

    /// <summary>Plain verbs that begin a command, matched in lower case.</summary>
    private const string PlainVerbs = "winget|git|dotnet|npm|pnpm|pip|powershell|cmd|ipconfig|ping|netsh|sc|net";

    /// <summary>Words that, as the second word, mean the "command" is really a sentence ("git in the box", "cmd as admin").</summary>
    private static readonly HashSet<string> FunctionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "in", "on", "to", "and", "or", "is", "are", "was", "of", "for", "from", "with", "at", "as",
        "if", "then", "that", "this", "it", "you", "your", "by", "be", "can", "will", "should", "when", "after", "before",
    };

    /// <summary>
    /// Snippets in <paramref name="texts"/> (the step's instruction, action detail and so on): links first, then
    /// commands, paths and text to type; each value once; at most <see cref="MaxResults"/>.
    /// </summary>
    /// <param name="texts">The text to search; null and blank entries are ignored.</param>
    /// <returns>The snippets in priority order; empty when there are none.</returns>
    public static IReadOnlyList<CopySnippet> Find(params string?[] texts)
    {
        var urls = new List<string>();
        var commands = new List<string>();
        var paths = new List<string>();
        var typed = new List<string>();

        foreach (var raw in texts)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var text = raw.Length > MaxInputLength ? raw[..MaxInputLength] : raw;
            try
            {
                // A "type:" action detail is both a text to type and, as a payload, a possible link/command/path itself.
                var payload = TypePayload(text);
                if (payload is not null)
                {
                    typed.Add(payload);
                    text = payload;
                }

                ScanText(text, payload is null, urls, commands, paths, typed);
            }
            catch (RegexMatchTimeoutException)
            {
                // Hostile or enormous text: offer nothing from this one rather than stall the UI thread.
            }
        }

        var result = new List<CopySnippet>(MaxResults);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        AddAll(result, seen, CopySnippetKind.Url, urls, MaxUrlLength);
        AddAll(result, seen, CopySnippetKind.Command, commands, MaxLineValueLength);
        AddAll(result, seen, CopySnippetKind.Path, paths, MaxLineValueLength);
        AddAll(result, seen, CopySnippetKind.Text, typed, MaxTextLength);
        return result;
    }

    private static void ScanText(string text, bool scanQuotes, List<string> urls, List<string> commands, List<string> paths, List<string> typed)
    {
        // Spans claimed by links and commands, blanked out before the path scan (a path in a URL or a command is part of it).
        var claimed = new List<(int Start, int Length)>();

        foreach (Match m in UrlPattern().Matches(text))
        {
            var value = TrimUrl(m.Value);
            if (IsHttpUrl(value))
            {
                urls.Add(value);
                claimed.Add((m.Index, m.Length));
            }
        }

        var commandSpans = new List<(int Start, int Length)>();
        ScanFences(text, commands, commandSpans);
        ScanBackticks(text, commands, commandSpans);
        ScanPrompts(text, commands, commandSpans);
        ScanKnownVerbs(text, commands, commandSpans);
        claimed.AddRange(commandSpans);

        ScanPaths(text, claimed, paths);
        if (scanQuotes)
        {
            ScanQuotedText(text, typed);
        }
    }

    // ---- commands ---------------------------------------------------------------------------------------------

    private static void ScanFences(string text, List<string> commands, List<(int Start, int Length)> spans)
    {
        foreach (Match m in FencePattern().Matches(text))
        {
            spans.Add((m.Index, m.Length));
            foreach (var line in m.Groups["body"].Value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                commands.Add(line);
            }
        }
    }

    private static void ScanBackticks(string text, List<string> commands, List<(int Start, int Length)> spans)
    {
        foreach (Match m in BacktickPattern().Matches(text))
        {
            if (Overlaps(spans, m.Index))
            {
                continue;
            }

            var body = m.Groups["body"].Value.Trim();
            if (body.Length >= MinValueLength && !IsUrlOrPath(body) && !IsKeyChord(body) && (HasSpace(body) || LooksLikeCommandWord(body)))
            {
                commands.Add(body);
                spans.Add((m.Index, m.Length));
            }
        }
    }

    private static void ScanPrompts(string text, List<string> commands, List<(int Start, int Length)> spans)
    {
        foreach (Match m in PromptPattern().Matches(text))
        {
            var command = TrimSentenceEnd(m.Groups["cmd"].Value.Trim());
            if (command.Length < MinValueLength || Overlaps(spans, m.Index))
            {
                continue;
            }

            // A bare "> " is a breadcrumb or a blockquote far more often than a prompt; "$ 5" is money.
            if ((m.Groups["bare"].Success && !StartsLikeCommand(command)) || (m.Groups["dollar"].Success && char.IsDigit(command[0])))
            {
                continue;
            }

            commands.Add(command);
            spans.Add((m.Index, m.Length));
        }
    }

    private static void ScanKnownVerbs(string text, List<string> commands, List<(int Start, int Length)> spans)
    {
        var pos = 0;
        while (pos < text.Length)
        {
            var m = VerbPattern().Match(text, pos);
            if (!m.Success)
            {
                return;
            }

            pos = m.Index + m.Length;
            if (Overlaps(spans, m.Index))
            {
                continue;
            }

            var closer = EnclosingCloser(text, m.Index);
            var lineEnd = text.IndexOfAny(['\r', '\n'], m.Index);
            var end = lineEnd < 0 ? text.Length : lineEnd;
            if (closer is { } mark)
            {
                var close = text.IndexOf(mark, m.Index);
                if (close >= 0 && close < end)
                {
                    end = close;
                }
            }

            var run = text[m.Index..end];
            if (closer is null && run.IndexOfAny(['"', '\u201C', '\u201D', '`']) < 0)
            {
                run = CutAtProse(run);
            }

            run = closer is null ? TrimSentenceEnd(run.Trim()) : run.Trim();
            pos = Math.Max(pos, m.Index + run.Length);

            var isCmdlet = m.Groups["cmdlet"].Success;
            if (run.Length >= MinValueLength && (isCmdlet || IsMultiWordCommand(run)))
            {
                commands.Add(run);
            }
        }
    }

    /// <summary>The quote or backtick that encloses <paramref name="index"/> on its line, as the character that closes it.</summary>
    private static char? EnclosingCloser(string text, int index)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(index - 1, 0)) + 1;
        var before = text.AsSpan(lineStart, index - lineStart);
        if (before.Count('"') % 2 == 1)
        {
            return '"';
        }

        if (before.LastIndexOf('\u201C') > before.LastIndexOf('\u201D'))
        {
            return '\u201D';
        }

        return before.Count('`') % 2 == 1 ? '`' : null;
    }

    private static string CutAtProse(string run)
    {
        var cut = ProseBreakPattern().Match(run);
        return cut.Success ? run[..cut.Index] : run;
    }

    private static bool IsMultiWordCommand(string run)
    {
        var words = run.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 2 && !FunctionWords.Contains(words[1]);
    }

    private static bool StartsLikeCommand(string command) =>
        VerbAtStartPattern().IsMatch(command) || ExecutableStartPattern().IsMatch(command);

    private static bool LooksLikeCommandWord(string word) =>
        VerbAtStartPattern().IsMatch(word) || ExecutableStartPattern().IsMatch(word) || word.Contains('\\') || word.Contains('/');

    private static bool HasSpace(string value) => value.AsSpan().IndexOfAny(' ', '\t') >= 0;

    private static bool IsKeyChord(string value) => KeyChordPattern().IsMatch(value);

    private static bool IsUrlOrPath(string value) => IsHttpUrl(value) || WholePathPattern().IsMatch(value);

    // ---- paths ------------------------------------------------------------------------------------------------

    private static void ScanPaths(string text, List<(int Start, int Length)> claimed, List<string> paths)
    {
        var work = Blank(text, claimed);

        // Quoted or backticked paths may contain spaces; take them whole and keep them out of the bare scan.
        var quoted = new List<(int Start, int Length)>();
        foreach (Match m in QuotedPathPattern().Matches(work))
        {
            AddPath(paths, m.Value.TrimEnd());
            quoted.Add((m.Index, m.Length));
        }

        work = Blank(work, quoted);
        foreach (Match m in BarePathPattern().Matches(work))
        {
            AddPath(paths, TrimPathEnd(m.Value));
        }
    }

    private static void AddPath(List<string> paths, string path)
    {
        if (path.Length > 3)
        {
            paths.Add(path);
        }
    }

    // ---- text to type -----------------------------------------------------------------------------------------

    private static string? TypePayload(string text)
    {
        var trimmed = text.TrimStart();
        if (!trimmed.StartsWith(TypePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var payload = trimmed[TypePrefix.Length..].Trim();
        if (payload.Length >= 2 && ((payload[0] == '"' && payload[^1] == '"') || (payload[0] == '\u201C' && payload[^1] == '\u201D')))
        {
            payload = payload[1..^1];
        }

        return payload;
    }

    private static void ScanQuotedText(string text, List<string> typed)
    {
        var trigger = TriggerPattern().Match(text);
        if (!trigger.Success)
        {
            return;
        }

        var tail = text[(trigger.Index + trigger.Length)..];
        if (tail.Count(c => c == '"') % 2 == 0)
        {
            foreach (Match m in StraightQuotePattern().Matches(tail))
            {
                var content = m.Groups["body"].Value;
                if (content.Length > 0 && !char.IsWhiteSpace(content[0]) && !char.IsWhiteSpace(content[^1]))
                {
                    typed.Add(content);
                }
            }
        }

        if (CurlyQuotesAreFlat(tail))
        {
            foreach (Match m in CurlyQuotePattern().Matches(tail))
            {
                typed.Add(m.Groups["body"].Value);
            }
        }
    }

    /// <summary>True when every curly opening quote has its closing quote and none is nested in another.</summary>
    private static bool CurlyQuotesAreFlat(string text)
    {
        var depth = 0;
        foreach (var c in text)
        {
            if (c == '\u201C')
            {
                depth++;
            }
            else if (c == '\u201D')
            {
                depth--;
            }

            if (depth is < 0 or > 1)
            {
                return false;
            }
        }

        return depth == 0;
    }

    // ---- shared helpers ---------------------------------------------------------------------------------------

    private static void AddAll(List<CopySnippet> result, HashSet<string> seen, CopySnippetKind kind, List<string> values, int maxLength)
    {
        foreach (var raw in values)
        {
            if (result.Count >= MaxResults)
            {
                return;
            }

            var value = Sanitize(raw);
            if (value.Length < MinValueLength || value.Length > maxLength || !seen.Add(value))
            {
                continue;
            }

            result.Add(new CopySnippet(kind, value, LabelFor(kind, value)));
        }
    }

    /// <summary>Removes bidi overrides / embeddings / isolates and control characters (keeps tabs); the rest, RTL letters included, stays.</summary>
    private static string Sanitize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            var bidiControl = c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';
            if (!bidiControl && (!char.IsControl(c) || c == '\t'))
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }

    private static string LabelFor(CopySnippetKind kind, string value) => kind switch
    {
        CopySnippetKind.Url => "Copy link",
        CopySnippetKind.Command => "Copy command",
        CopySnippetKind.Path => "Copy path",
        _ => $"Copy \"{Preview(value)}\"",
    };

    /// <summary>The first 18 characters on one line, cut on a code point, isolated from the surrounding direction, then an ellipsis if cut.</summary>
    private static string Preview(string value)
    {
        var flat = WhitespaceRun().Replace(value, " ");
        var cut = flat.Length > PreviewLength;
        var length = cut ? PreviewLength : flat.Length;
        if (cut && char.IsHighSurrogate(flat[length - 1]))
        {
            length--;
        }

        var preview = flat[..length];
        var ellipsis = cut ? "\u2026" : string.Empty;
        return flat.Any(IsRightToLeft) ? $"\u2068{preview}\u2069{ellipsis}" : preview + ellipsis;
    }

    private static bool IsRightToLeft(char c) => c is (>= '\u0590' and <= '\u08ff') or (>= '\ufb1d' and <= '\ufdff') or (>= '\ufe70' and <= '\ufeff');

    private static string TrimUrl(string url) => url.TrimEnd('.', ',', ';', ':', '!', '?', '*');

    private static string TrimPathEnd(string path) =>
        DropUnbalancedClosers(path.TrimEnd('.', ',', ';', ':', '!', '?', '*', '\u2019', '\u201D'));

    /// <summary>Drops sentence punctuation at the end of a command line, keeping dots that belong to it ("cd ..", "git add .").</summary>
    private static string TrimSentenceEnd(string command)
    {
        var trimmed = command.TrimEnd(',', ';', ':', '!', '?').TrimEnd();
        if (trimmed.EndsWith("...", StringComparison.Ordinal))
        {
            trimmed = trimmed[..^1];
        }
        else if (trimmed.Length > 1 && trimmed[^1] == '.' && trimmed[^2] != '.' && !char.IsWhiteSpace(trimmed[^2]))
        {
            trimmed = trimmed[..^1];
        }

        return DropUnbalancedClosers(trimmed);
    }

    private static string DropUnbalancedClosers(string value)
    {
        while (value.Length > 0 && value[^1] is ')' or ']' or '}' && IsUnbalancedCloser(value))
        {
            value = value[..^1];
        }

        return value;
    }

    private static bool IsUnbalancedCloser(string value)
    {
        var (open, close) = value[^1] switch { ')' => ('(', ')'), ']' => ('[', ']'), _ => ('{', '}') };
        return value.Count(c => c == open) < value.Count(c => c == close);
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0;

    private static bool Overlaps(List<(int Start, int Length)> spans, int index) =>
        spans.Exists(s => index >= s.Start && index < s.Start + s.Length);

    /// <summary>The text with each span replaced by spaces (same length, so indexes stay valid).</summary>
    private static string Blank(string text, List<(int Start, int Length)> spans)
    {
        if (spans.Count == 0)
        {
            return text;
        }

        var chars = text.ToCharArray();
        foreach (var (start, length) in spans)
        {
            Array.Fill(chars, ' ', start, Math.Min(length, chars.Length - start));
        }

        return new string(chars);
    }

    // ---- patterns ---------------------------------------------------------------------------------------------

    [GeneratedRegex("https?://[^\\s<>\"'`)\\]\u201C\u201D\u2018\u2019]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex UrlPattern();

    [GeneratedRegex("```[A-Za-z0-9_+-]*[ \\t]*\\r?\\n?(?<body>.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex FencePattern();

    [GeneratedRegex("(?<!`)`(?<body>[^`\\r\\n]+)`(?!`)", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex BacktickPattern();

    [GeneratedRegex("^[ \\t]*(?:(?:PS[ \\t]+)?[A-Za-z]:\\\\[^>\\r\\n]*>[ \\t]*|PS>[ \\t]*|(?<bare>>[ \\t]+)|(?<dollar>\\$[ \\t]+))(?<cmd>[^\\r\\n]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex PromptPattern();

    [GeneratedRegex("(?<![\\w\\-./\\\\:%$])(?:(?:" + PlainVerbs + ")(?=[ \\t])|(?<cmdlet>(?:Get|Set|Start|Stop|Restart)-[A-Z][A-Za-z]*)(?![\\w-]))", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex VerbPattern();

    [GeneratedRegex("^(?:(?:" + PlainVerbs + ")(?=[ \\t]|$)|(?:Get|Set|Start|Stop|Restart)-[A-Z][A-Za-z]*(?![\\w-]))", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex VerbAtStartPattern();

    [GeneratedRegex("^(?:\\.[\\\\/]|\\S+\\.(?:exe|bat|cmd|ps1)(?=\\s|$))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex ExecutableStartPattern();

    /// <summary>Where prose resumes after a command: ". Next sentence", " then ...", " and ...", " so that ...".</summary>
    [GeneratedRegex("(?<=\\S)\\.\\s+(?=\\p{Lu})|\\s(?:then|so that|which|because|until|and|or|but|to|when|if)\\s", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex ProseBreakPattern();

    [GeneratedRegex("^(?:(?:ctrl|alt|shift|win|windows|cmd|fn)\\s*\\+\\s*)+\\S+$|^F\\d{1,2}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex KeyChordPattern();

    [GeneratedRegex("^(?:[A-Za-z]:\\\\|%[A-Za-z_][A-Za-z0-9_()]*%\\\\|\\\\\\\\[A-Za-z0-9_.\\-]+\\\\)[^\"'<>|*?]*$", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex WholePathPattern();

    [GeneratedRegex("(?<=[\"'\u201C\u2018`])[A-Za-z]:\\\\[^\"'\u201C\u201D\u2018\u2019`<>|*?\\r\\n]+(?=[\"'\u201D\u2019`])", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex QuotedPathPattern();

    [GeneratedRegex(
        "(?<![A-Za-z0-9])[A-Za-z]:\\\\[^\\s\"'<>|*?`]+|%[A-Za-z_][A-Za-z0-9_()]*%\\\\[^\\s\"'<>|*?`]+|(?<![\\\\\\w])\\\\\\\\[A-Za-z0-9_.\\-]+\\\\[^\\s\"'<>|*?`]+",
        RegexOptions.CultureInvariant,
        TimeoutMs)]
    private static partial Regex BarePathPattern();

    [GeneratedRegex("\\b(?:type|enter(?!\\s+(?:key|button))|paste|name it|rename to|search for)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex TriggerPattern();

    [GeneratedRegex("\"(?<body>[^\"\\r\\n]*)\"", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex StraightQuotePattern();

    [GeneratedRegex("\u201C(?<body>[^\u201C\u201D\\r\\n]+)\u201D", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex CurlyQuotePattern();

    [GeneratedRegex("\\s+", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex WhitespaceRun();
}
