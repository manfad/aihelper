namespace Pet.Common.Themes;

/// <summary>Whether a theme is light or dark: picks the defaults for missing tokens and the text and selection defaults.</summary>
public enum ThemeScheme
{
    /// <summary>Dark text on light surfaces.</summary>
    Light,

    /// <summary>Light text on dark surfaces.</summary>
    Dark,
}

/// <summary>
/// The values a theme sets (the "tokens"), everything the app's look is derived from: colours by role, the corner
/// radius, the font, the shadow and the scheme. A new <see cref="ThemeTokens"/> is the default theme, <c>musume</c>
/// (warm orange from the character's hair, cream surfaces, near-black ink). <see cref="Colors"/> and
/// <see cref="Numbers"/> list the tokens once, with their file keys and labels, for the loader and the editor.
/// </summary>
public sealed record ThemeTokens
{
    /// <summary>Main accent: filled buttons, the step badge, the tray icon and the capture dot.</summary>
    public ThemeColor Accent { get; init; } = ThemeColor.Parse("#F08C4E");

    /// <summary>Accent strong enough for text on a surface (the status line) and for focus outlines.</summary>
    public ThemeColor AccentStrong { get; init; } = ThemeColor.Parse("#A9481A");

    /// <summary>Accent tint for hovered and selected backgrounds.</summary>
    public ThemeColor AccentSoft { get; init; } = ThemeColor.Parse("#FCE1CC");

    /// <summary>Text and icons drawn on <see cref="Accent"/>.</summary>
    public ThemeColor OnAccent { get; init; } = ThemeColor.Parse("#2A170C");

    /// <summary>Window glass: the background of the settings and consent windows.</summary>
    public ThemeColor Canvas { get; init; } = ThemeColor.Parse("#FFF8EE");

    /// <summary>Floating surfaces: the chat bubble.</summary>
    public ThemeColor Surface { get; init; } = ThemeColor.Parse("#F7FFF8EC");

    /// <summary>Plain buttons and secondary panels on a surface.</summary>
    public ThemeColor Panel { get; init; } = ThemeColor.Parse("#F2EADB");

    /// <summary>Text boxes and other input fields.</summary>
    public ThemeColor Field { get; init; } = ThemeColor.Parse("#FFFDF8");

    /// <summary>Body text.</summary>
    public ThemeColor Ink { get; init; } = ThemeColor.Parse("#231A16");

    /// <summary>Secondary text: notes, progress, placeholders.</summary>
    public ThemeColor Muted { get; init; } = ThemeColor.Parse("#6B5548");

    /// <summary>Least important marks: disabled text, scroll thumbs, dividers.</summary>
    public ThemeColor Faint { get; init; } = ThemeColor.Parse("#A8968A");

    /// <summary>Outlines of surfaces and fields.</summary>
    public ThemeColor Border { get; init; } = ThemeColor.Parse("#33231A16");

    /// <summary>Errors and high-risk steps.</summary>
    public ThemeColor Danger { get; init; } = ThemeColor.Parse("#B3261E");

    /// <summary>Warnings and medium-risk steps.</summary>
    public ThemeColor Warning { get; init; } = ThemeColor.Parse("#9A5B00");

    /// <summary>Success and low-risk steps.</summary>
    public ThemeColor Success { get; init; } = ThemeColor.Parse("#2E7D32");

    /// <summary>The ring around a step's target on screen (and its glow).</summary>
    public ThemeColor Ring { get; init; } = ThemeColor.Parse("#F08C4E");

    /// <summary>The arrow from the pet's hand to the ring.</summary>
    public ThemeColor Arrow { get; init; } = ThemeColor.Parse("#E0672A");

    /// <summary>Fill inside the ring and behind picker selections (usually mostly transparent).</summary>
    public ThemeColor HighlightFill { get; init; } = ThemeColor.Parse("#1AF08C4E");

    /// <summary>Corner radius of floating surfaces in DIPs; buttons and badges use fractions of it.</summary>
    public double Radius { get; init; } = 12;

    /// <summary>Font family of every window (a WPF font family string, fallbacks after commas).</summary>
    public string FontFamily { get; init; } = "Segoe UI";

    /// <summary>Body font size in DIPs; notes, headings and titles are scaled from it.</summary>
    public double FontSize { get; init; } = 12;

    /// <summary>Opacity of the drop shadow under floating surfaces, 0 (none) to 0.6.</summary>
    public double ShadowOpacity { get; init; } = 0.25;

    /// <summary>Light or dark.</summary>
    public ThemeScheme Scheme { get; init; } = ThemeScheme.Light;

    /// <summary>The default theme, <c>musume</c>, as built into the app (used when its file is missing).</summary>
    public static ThemeTokens Musume { get; } = new();

    /// <summary>The dark companion of <see cref="Musume"/>, <c>musume-dark</c>, as built into the app.</summary>
    public static ThemeTokens MusumeDark { get; } = new()
    {
        Accent = ThemeColor.Parse("#F08C4E"),
        AccentStrong = ThemeColor.Parse("#FFB27F"),
        AccentSoft = ThemeColor.Parse("#4A2E1F"),
        OnAccent = ThemeColor.Parse("#24150D"),
        Canvas = ThemeColor.Parse("#1E1916"),
        Surface = ThemeColor.Parse("#F2251F1B"),
        Panel = ThemeColor.Parse("#342B25"),
        Field = ThemeColor.Parse("#17120F"),
        Ink = ThemeColor.Parse("#F6EBDD"),
        Muted = ThemeColor.Parse("#C4B2A2"),
        Faint = ThemeColor.Parse("#857568"),
        Border = ThemeColor.Parse("#40F6EBDD"),
        Danger = ThemeColor.Parse("#FF8A80"),
        Warning = ThemeColor.Parse("#F2B65A"),
        Success = ThemeColor.Parse("#81C784"),
        Ring = ThemeColor.Parse("#FFA060"),
        Arrow = ThemeColor.Parse("#FF8C42"),
        HighlightFill = ThemeColor.Parse("#1FFFA060"),
        ShadowOpacity = 0.45,
        Scheme = ThemeScheme.Dark,
    };

    /// <summary>Every colour token in file order: its key in a theme file, its label in the editor and what it colours.</summary>
    public static IReadOnlyList<ColorToken> Colors { get; } =
    [
        new("accent", "Accent", "Filled buttons, the step badge, the tray icon, the capture dot", t => t.Accent, (t, c) => t with { Accent = c }),
        new("accentStrong", "Accent (strong)", "Accent text on surfaces, focus outlines", t => t.AccentStrong, (t, c) => t with { AccentStrong = c }),
        new("accentSoft", "Accent (soft)", "Hovered and selected backgrounds", t => t.AccentSoft, (t, c) => t with { AccentSoft = c }),
        new("onAccent", "Text on accent", "Text on filled buttons and the badge", t => t.OnAccent, (t, c) => t with { OnAccent = c }),
        new("canvas", "Canvas", "Settings and consent window background", t => t.Canvas, (t, c) => t with { Canvas = c }),
        new("surface", "Surface", "The chat bubble", t => t.Surface, (t, c) => t with { Surface = c }),
        new("panel", "Panel", "Plain buttons, secondary panels", t => t.Panel, (t, c) => t with { Panel = c }),
        new("field", "Field", "Text boxes and drop-downs", t => t.Field, (t, c) => t with { Field = c }),
        new("ink", "Ink", "Body text", t => t.Ink, (t, c) => t with { Ink = c }),
        new("muted", "Muted ink", "Notes, progress, placeholders", t => t.Muted, (t, c) => t with { Muted = c }),
        new("faint", "Faint ink", "Disabled text, dividers", t => t.Faint, (t, c) => t with { Faint = c }),
        new("border", "Border", "Outlines of surfaces and fields", t => t.Border, (t, c) => t with { Border = c }),
        new("danger", "Danger", "Errors, high-risk steps", t => t.Danger, (t, c) => t with { Danger = c }),
        new("warning", "Warning", "Warnings, medium-risk steps", t => t.Warning, (t, c) => t with { Warning = c }),
        new("success", "Success", "Success, low-risk steps", t => t.Success, (t, c) => t with { Success = c }),
        new("ring", "Ring", "The ring around the target on screen", t => t.Ring, (t, c) => t with { Ring = c }),
        new("arrow", "Arrow", "The arrow from the pet's hand", t => t.Arrow, (t, c) => t with { Arrow = c }),
        new("highlightFill", "Highlight fill", "Inside the ring, behind picker selections", t => t.HighlightFill, (t, c) => t with { HighlightFill = c }),
    ];

    /// <summary>The corner radius token (DIPs).</summary>
    public static NumberToken RadiusToken { get; } = new("radius", "Corner radius", 0, 24, 1, "dip", t => t.Radius, (t, v) => t with { Radius = v });

    /// <summary>The body font size token (DIPs).</summary>
    public static NumberToken FontSizeToken { get; } = new("fontSize", "Font size", 10, 18, 0.5, "dip", t => t.FontSize, (t, v) => t with { FontSize = v });

    /// <summary>The shadow opacity token.</summary>
    public static NumberToken ShadowToken { get; } = new("shadowOpacity", "Shadow", 0, 0.6, 0.05, string.Empty, t => t.ShadowOpacity, (t, v) => t with { ShadowOpacity = v });

    /// <summary>Every numeric token.</summary>
    public static IReadOnlyList<NumberToken> Numbers { get; } = [RadiusToken, FontSizeToken, ShadowToken];

    /// <summary>The longest font family string a theme may set.</summary>
    public const int MaxFontFamilyLength = 120;

    /// <summary>The built-in defaults for <paramref name="scheme"/> (what a missing token becomes).</summary>
    public static ThemeTokens Fallback(ThemeScheme scheme) => scheme == ThemeScheme.Dark ? MusumeDark : Musume;
}

/// <summary>One colour token: its key in a theme file, its label in the editor, what it colours, and how to read and set it.</summary>
/// <param name="Key">The JSON key (<c>accentStrong</c>).</param>
/// <param name="Label">The editor label ("Accent (strong)").</param>
/// <param name="Role">What it colours, for the editor's tooltip.</param>
/// <param name="Get">Reads the token.</param>
/// <param name="Set">Returns tokens with the token changed.</param>
public sealed record ColorToken(string Key, string Label, string Role, Func<ThemeTokens, ThemeColor> Get, Func<ThemeTokens, ThemeColor, ThemeTokens> Set);

/// <summary>One numeric token with its allowed range.</summary>
/// <param name="Key">The JSON key (<c>radius</c>).</param>
/// <param name="Label">The editor label.</param>
/// <param name="Min">Smallest allowed value.</param>
/// <param name="Max">Largest allowed value.</param>
/// <param name="Step">Editor step.</param>
/// <param name="Unit">Unit shown after the value ("dip"), or empty.</param>
/// <param name="Get">Reads the token.</param>
/// <param name="Set">Returns tokens with the token changed.</param>
public sealed record NumberToken(string Key, string Label, double Min, double Max, double Step, string Unit, Func<ThemeTokens, double> Get, Func<ThemeTokens, double, ThemeTokens> Set)
{
    /// <summary><paramref name="value"/> limited to the allowed range (NaN becomes the minimum).</summary>
    public double Clamp(double value) => double.IsNaN(value) ? Min : Math.Clamp(value, Min, Max);
}
