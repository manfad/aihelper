using System.Globalization;

namespace Pet.Common.Themes;

/// <summary>One text-on-background pair of a theme and its WCAG contrast ratio.</summary>
/// <param name="What">What is checked ("Ink on surface").</param>
/// <param name="Ratio">The contrast ratio (1 to 21).</param>
/// <param name="Needed">The ratio WCAG AA asks for this pair.</param>
public sealed record ContrastCheck(string What, double Ratio, double Needed)
{
    /// <summary>True when the pair meets <see cref="Needed"/>.</summary>
    public bool Passes => Ratio >= Needed;

    /// <summary>"Ink on surface 3.1:1 (needs 4.5:1)".</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{What} {Ratio:0.0}:1 (needs {Needed:0.#}:1)");
}

/// <summary>
/// Readability of a theme: the pairs the app draws text with, composited the way they appear (a translucent surface over
/// the canvas, which is drawn over white or black by scheme). A failing pair is a warning, never a refusal: the theme still
/// applies (the user's choice).
/// </summary>
public static class ThemeContrast
{
    /// <summary>WCAG AA for body text.</summary>
    public const double BodyText = 4.5;

    /// <summary>WCAG AA for large or bold text and for graphics.</summary>
    public const double LargeText = 3.0;

    /// <summary>Every checked pair, the main one (ink on surface) first.</summary>
    public static IReadOnlyList<ContrastCheck> Check(ThemeTokens t)
    {
        var backdrop = t.Scheme == ThemeScheme.Dark ? ThemeColor.Black : ThemeColor.White;
        var canvas = t.Canvas.Over(backdrop);
        var surface = t.Surface.Over(canvas);
        var accent = t.Accent.Over(surface);
        var field = t.Field.Over(canvas);
        return
        [
            new("Ink on surface", ThemeColor.Contrast(t.Ink.Over(surface), surface), BodyText),
            new("Ink on canvas", ThemeColor.Contrast(t.Ink.Over(canvas), canvas), BodyText),
            new("Ink in fields", ThemeColor.Contrast(t.Ink.Over(field), field), BodyText),
            new("Muted ink on surface", ThemeColor.Contrast(t.Muted.Over(surface), surface), BodyText),
            new("Text on accent", ThemeColor.Contrast(t.OnAccent.Over(accent), accent), BodyText),
            new("Strong accent on surface", ThemeColor.Contrast(t.AccentStrong.Over(surface), surface), LargeText),
            new("Danger on canvas", ThemeColor.Contrast(t.Danger.Over(canvas), canvas), LargeText),
        ];
    }

    /// <summary>The failing pairs as sentences (empty when the theme reads well).</summary>
    public static IReadOnlyList<string> Warnings(ThemeTokens tokens) =>
        Check(tokens).Where(c => !c.Passes).Select(c => $"{c} — text may be hard to read").ToList();

    /// <summary>True when body text (ink on surface) meets WCAG AA.</summary>
    public static bool InkReadable(ThemeTokens tokens) => Check(tokens)[0].Passes;
}
