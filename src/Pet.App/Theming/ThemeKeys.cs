namespace Pet.App.Theming;

/// <summary>
/// The resource keys a theme fills (the names XAML uses with <c>{DynamicResource …}</c> and code with
/// <see cref="ThemeResources.Brush"/>). Brushes end in <c>Brush</c>; derived values start with <c>Theme</c>.
/// </summary>
public static class ThemeKeys
{
    /// <summary>Settings and consent window background (token <c>canvas</c>).</summary>
    public const string Canvas = "CanvasBrush";

    /// <summary>The chat bubble (token <c>surface</c>).</summary>
    public const string Surface = "SurfaceBrush";

    /// <summary>Outlines of surfaces and fields (token <c>border</c>).</summary>
    public const string Border = "SurfaceBorderBrush";

    /// <summary>Plain buttons and secondary panels (token <c>panel</c>).</summary>
    public const string Panel = "PanelBrush";

    /// <summary>Input fields (token <c>field</c>).</summary>
    public const string Field = "FieldBrush";

    /// <summary>Body text (token <c>ink</c>).</summary>
    public const string Ink = "InkBrush";

    /// <summary>Secondary text (token <c>muted</c>).</summary>
    public const string Muted = "MutedInkBrush";

    /// <summary>Disabled text, dividers (token <c>faint</c>).</summary>
    public const string Faint = "FaintInkBrush";

    /// <summary>Main accent (token <c>accent</c>).</summary>
    public const string Accent = "AccentBrush";

    /// <summary>Accent for text and outlines (token <c>accentStrong</c>).</summary>
    public const string AccentStrong = "AccentStrongBrush";

    /// <summary>Accent tint (token <c>accentSoft</c>).</summary>
    public const string AccentSoft = "AccentSoftBrush";

    /// <summary>Text on the accent (token <c>onAccent</c>).</summary>
    public const string OnAccent = "AccentInkBrush";

    /// <summary>Errors, high risk (token <c>danger</c>).</summary>
    public const string Danger = "DangerBrush";

    /// <summary>Warnings, medium risk (token <c>warning</c>).</summary>
    public const string Warning = "WarningBrush";

    /// <summary>Success, low risk (token <c>success</c>).</summary>
    public const string Success = "SuccessBrush";

    /// <summary>The on-screen ring (token <c>ring</c>).</summary>
    public const string Ring = "RingBrush";

    /// <summary>The on-screen arrow (token <c>arrow</c>).</summary>
    public const string Arrow = "ArrowBrush";

    /// <summary>Inside the ring, behind picker selections (token <c>highlightFill</c>).</summary>
    public const string HighlightFill = "HighlightFillBrush";

    /// <summary>The capture indicator pill (ink, slightly see-through).</summary>
    public const string Pill = "PillBrush";

    /// <summary>Text on the capture indicator pill (canvas).</summary>
    public const string PillInk = "PillInkBrush";

    /// <summary>Corner radius of floating surfaces (<see cref="System.Windows.CornerRadius"/>, token <c>radius</c>).</summary>
    public const string CornerRadius = "ThemeCornerRadius";

    /// <summary>Corner radius of buttons and fields (half of <see cref="CornerRadius"/>).</summary>
    public const string ControlCornerRadius = "ThemeControlCornerRadius";

    /// <summary>Corner radius of badges (a third of <see cref="CornerRadius"/>).</summary>
    public const string BadgeCornerRadius = "ThemeBadgeCornerRadius";

    /// <summary>The radius as a number (DIPs), for shapes drawn in code.</summary>
    public const string Radius = "ThemeRadius";

    /// <summary>Font family of every window (token <c>fontFamily</c>).</summary>
    public const string FontFamily = "ThemeFontFamily";

    /// <summary>Snippets and commands: a monospace family (the same for every theme; the theme's family is for prose).</summary>
    public const string MonoFontFamily = "ThemeMonoFontFamily";

    /// <summary>Body font size (token <c>fontSize</c>).</summary>
    public const string FontSize = "ThemeFontSize";

    /// <summary>Notes and progress (about 0.9 × body).</summary>
    public const string FontSizeSmall = "ThemeFontSizeSmall";

    /// <summary>Text a step above body (about 1.1 × body).</summary>
    public const string FontSizeLarge = "ThemeFontSizeLarge";

    /// <summary>Settings group headings (about 1.15 × body).</summary>
    public const string FontSizeHeading = "ThemeFontSizeHeading";

    /// <summary>What the pet says in the bubble: the step text or its question (about 1.35 × body).</summary>
    public const string FontSizeDisplay = "ThemeFontSizeDisplay";

    /// <summary>Window titles (1.5 × body).</summary>
    public const string FontSizeTitle = "ThemeFontSizeTitle";

    /// <summary>The drop shadow under floating surfaces (token <c>shadowOpacity</c>).</summary>
    public const string Shadow = "ThemeShadow";
}
