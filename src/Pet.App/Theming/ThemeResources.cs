using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Pet.Common.Themes;

namespace Pet.App.Theming;

/// <summary>
/// Turns theme tokens into WPF resources under <see cref="ThemeKeys"/>: frozen brushes for the colours, corner radii,
/// font sizes and a drop shadow derived from the numbers, and the scheme's text and selection defaults (the
/// <see cref="SystemColors"/> keys default control templates read). A pure conversion: it changes nothing by itself
/// (<see cref="ThemeApplier"/> puts the result into the app, a preview puts it into its own resources). This and the
/// sprite effects are the only places colours are written in code.
/// </summary>
public static class ThemeResources
{
    private static readonly FontFamily MonoFamily = new("Cascadia Mono, Consolas, Courier New");

    /// <summary>The resources for <paramref name="tokens"/>.</summary>
    public static ResourceDictionary Build(ThemeTokens tokens)
    {
        var d = new ResourceDictionary
        {
            [ThemeKeys.Canvas] = Solid(tokens.Canvas),
            [ThemeKeys.Surface] = Solid(tokens.Surface),
            [ThemeKeys.Border] = Solid(tokens.Border),
            [ThemeKeys.Panel] = Solid(tokens.Panel),
            [ThemeKeys.Field] = Solid(tokens.Field),
            [ThemeKeys.Ink] = Solid(tokens.Ink),
            [ThemeKeys.Muted] = Solid(tokens.Muted),
            [ThemeKeys.Faint] = Solid(tokens.Faint),
            [ThemeKeys.Accent] = Solid(tokens.Accent),
            [ThemeKeys.AccentStrong] = Solid(tokens.AccentStrong),
            [ThemeKeys.AccentSoft] = Solid(tokens.AccentSoft),
            [ThemeKeys.OnAccent] = Solid(tokens.OnAccent),
            [ThemeKeys.Danger] = Solid(tokens.Danger),
            [ThemeKeys.Warning] = Solid(tokens.Warning),
            [ThemeKeys.Success] = Solid(tokens.Success),
            [ThemeKeys.Ring] = Solid(tokens.Ring),
            [ThemeKeys.Arrow] = Solid(tokens.Arrow),
            [ThemeKeys.HighlightFill] = Solid(tokens.HighlightFill),
            [ThemeKeys.Pill] = Solid(tokens.Ink.WithAlpha(0xE6)),
            [ThemeKeys.PillInk] = Solid(tokens.Canvas.WithAlpha(0xFF)),
            [ThemeKeys.CornerRadius] = new CornerRadius(tokens.Radius),
            [ThemeKeys.ControlCornerRadius] = new CornerRadius(Math.Round(tokens.Radius / 2)),
            [ThemeKeys.BadgeCornerRadius] = new CornerRadius(Math.Round(tokens.Radius / 3)),
            [ThemeKeys.Radius] = tokens.Radius,
            [ThemeKeys.FontFamily] = new FontFamily(tokens.FontFamily),
            [ThemeKeys.MonoFontFamily] = MonoFamily,
            [ThemeKeys.FontSize] = tokens.FontSize,
            [ThemeKeys.FontSizeSmall] = Math.Round(tokens.FontSize * 0.92),
            [ThemeKeys.FontSizeLarge] = Math.Round(tokens.FontSize * 1.08),
            [ThemeKeys.FontSizeHeading] = Math.Round(tokens.FontSize * 1.17),
            [ThemeKeys.FontSizeDisplay] = Math.Round(tokens.FontSize * 1.35),
            [ThemeKeys.FontSizeTitle] = Math.Round(tokens.FontSize * 1.5),
            [ThemeKeys.Shadow] = Shadow(tokens),

            // The scheme's text and selection defaults, read by WPF's own control templates (text selection, list
            // highlights, check box and label text, disabled text). Menus and tooltips are themed by App.xaml's own templates.
            [SystemColors.HighlightBrushKey] = Solid(tokens.Accent),
            [SystemColors.HighlightTextBrushKey] = Solid(tokens.OnAccent),
            [SystemColors.InactiveSelectionHighlightBrushKey] = Solid(tokens.AccentSoft),
            [SystemColors.InactiveSelectionHighlightTextBrushKey] = Solid(tokens.Ink),
            [SystemColors.ControlTextBrushKey] = Solid(tokens.Ink),
            [SystemColors.GrayTextBrushKey] = Solid(tokens.Faint),
        };
        return d;
    }

    /// <summary>A theme colour as a WPF colour.</summary>
    public static Color ToColor(ThemeColor color) => Color.FromArgb(color.A, color.R, color.G, color.B);

    /// <summary>A frozen brush of <paramref name="color"/>.</summary>
    public static SolidColorBrush Solid(ThemeColor color)
    {
        var brush = new SolidColorBrush(ToColor(color));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// The brush the running app uses for <paramref name="key"/> (one of <see cref="ThemeKeys"/>), for surfaces drawn in
    /// code (the overlay ring and arrow, the pickers, the tray icon); the default theme's when none is applied yet.
    /// </summary>
    public static Brush Brush(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Build(ThemeTokens.Musume)[key] as Brush ?? Brushes.Transparent;

    /// <summary>The colour of the running app's <paramref name="key"/> brush.</summary>
    public static Color ColorOf(string key) => Brush(key) is SolidColorBrush solid ? solid.Color : Colors.Transparent;

    /// <summary>The running app's corner radius in DIPs.</summary>
    public static double Radius => Application.Current?.TryFindResource(ThemeKeys.Radius) is double r ? r : ThemeTokens.Musume.Radius;

    private static DropShadowEffect Shadow(ThemeTokens tokens)
    {
        var shadow = new DropShadowEffect
        {
            BlurRadius = 10,
            ShadowDepth = 2,
            Opacity = tokens.ShadowOpacity,
            Color = Colors.Black,
        };
        shadow.Freeze();
        return shadow;
    }
}
