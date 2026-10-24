using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Perception;

/// <summary>One recognised word, in physical screen pixels.</summary>
/// <param name="Text">The word.</param>
/// <param name="Rect">Its bounding rectangle.</param>
public sealed record TextWord(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("rect")] PixelRect Rect);

/// <summary>
/// One line of text read from the screen by local OCR (plan section 4.4): its words in reading order and the rectangle
/// around them, in physical screen pixels. Text found on screen stays on the device; it is used to name unnamed
/// controls, to find a target by text when UI Automation has nothing, and by the <c>text_present</c> check.
/// </summary>
/// <param name="Text">The words joined by single spaces.</param>
/// <param name="Rect">The rectangle around all words.</param>
/// <param name="Words">The words, left to right.</param>
public sealed record TextLine(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("rect")] PixelRect Rect,
    [property: JsonPropertyName("words")] IReadOnlyList<TextWord> Words)
{
    /// <summary>A line made of <paramref name="words"/> (text and rectangle derived from them).</summary>
    public static TextLine Of(IReadOnlyList<TextWord> words)
    {
        var rect = words.Count == 0
            ? default
            : PixelRect.FromEdges(words.Min(w => w.Rect.Left), words.Min(w => w.Rect.Top), words.Max(w => w.Rect.Right), words.Max(w => w.Rect.Bottom));
        return new TextLine(string.Join(' ', words.Select(w => w.Text)), rect, words);
    }

    /// <summary>
    /// Where <paramref name="phrase"/> appears in this line, case-insensitively on whole words: the rectangle of the
    /// matching words and how well they match (3 the whole line, 2 the line starts with it, 1 inside the line), or null.
    /// </summary>
    public (PixelRect Rect, double Score)? Find(string phrase)
    {
        var wanted = Split(phrase);
        if (wanted.Length == 0 || Words.Count == 0)
        {
            return null;
        }

        for (var start = 0; start + wanted.Length <= Words.Count; start++)
        {
            var matches = true;
            for (var i = 0; i < wanted.Length && matches; i++)
            {
                matches = string.Equals(Trim(Words[start + i].Text), wanted[i], StringComparison.OrdinalIgnoreCase);
            }

            if (!matches)
            {
                continue;
            }

            var words = Words.Skip(start).Take(wanted.Length).ToList();
            var rect = PixelRect.FromEdges(words.Min(w => w.Rect.Left), words.Min(w => w.Rect.Top), words.Max(w => w.Rect.Right), words.Max(w => w.Rect.Bottom));
            var score = wanted.Length == Words.Count ? 3 : start == 0 ? 2 : 1;
            return (rect, score);
        }

        return null;
    }

    private static string[] Split(string text) =>
        [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Trim).Where(w => w.Length > 0)];

    /// <summary>OCR often keeps trailing punctuation ("Background:"); compare words without it.</summary>
    private static string Trim(string word) => word.Trim().TrimEnd('.', ',', ':', ';', '!', '?', '…');
}
