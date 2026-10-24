using System.Text.RegularExpressions;
using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.Privacy;

/// <summary>
/// Finds personal data in lines of text read by local OCR (plan section 7, opt-in redaction): e-mail addresses, phone
/// numbers (7–15 digits with the usual separators) and card numbers (13–19 digits, spaces or dashes allowed). Errs on the
/// side of blurring: a date written with dashes may count as a phone number. Returns the rectangles of the matching words.
/// </summary>
public static partial class PiiPatterns
{
    /// <summary>The rectangles (one per match, covering its words) of personal data in <paramref name="line"/>.</summary>
    public static IReadOnlyList<PixelRect> Find(TextLine line)
    {
        if (line.Words.Count == 0)
        {
            return [];
        }

        // Rebuild the line as OCR joined it, remembering where each word starts.
        var starts = new int[line.Words.Count];
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < line.Words.Count; i++)
        {
            if (i > 0)
            {
                text.Append(' ');
            }

            starts[i] = text.Length;
            text.Append(line.Words[i].Text);
        }

        var value = text.ToString();
        var found = new List<PixelRect>();
        try
        {
            foreach (var match in Matches(value))
            {
                var words = Enumerable.Range(0, line.Words.Count)
                    .Where(i => starts[i] < match.Index + match.Length && starts[i] + line.Words[i].Text.Length > match.Index)
                    .Select(i => line.Words[i].Rect)
                    .ToList();
                if (words.Count > 0)
                {
                    found.Add(PixelRect.FromEdges(words.Min(r => r.Left), words.Min(r => r.Top), words.Max(r => r.Right), words.Max(r => r.Bottom)));
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // A pathological line must not slip through: blur all of it.
            return [line.Rect];
        }

        return found;
    }

    /// <summary>True when <paramref name="text"/> contains anything <see cref="Find"/> would blur.</summary>
    public static bool Contains(string text)
    {
        try
        {
            return Matches(text).Any();
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }

    private static IEnumerable<Match> Matches(string text)
    {
        foreach (Match m in Email().Matches(text))
        {
            yield return m;
        }

        foreach (Match m in Card().Matches(text))
        {
            if (Digits(m.Value) is >= 13 and <= 19)
            {
                yield return m;
            }
        }

        foreach (Match m in Phone().Matches(text))
        {
            if (Digits(m.Value) is >= 7 and <= 15)
            {
                yield return m;
            }
        }
    }

    private static int Digits(string value) => value.Count(char.IsAsciiDigit);

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Email();

    [GeneratedRegex(@"(?<!\d)\d(?:[ \-]?\d){12,18}(?!\d)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Card();

    [GeneratedRegex(@"(?<![\w+])\+?\(?\d{1,4}\)?(?:[ .\-]?\(?\d{2,4}\)?){2,4}(?!\w)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Phone();
}
