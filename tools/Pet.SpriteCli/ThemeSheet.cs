using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pet.App.Theming;
using Pet.App.Views.Controls;
using Pet.Common.Themes;

namespace Pet.SpriteCli;

/// <summary>
/// Renders a theme the way Settings → Appearance previews it, without a window: the app's own
/// <see cref="ThemePreviewStrip"/> (the app's styles, filled from the theme's tokens) with the theme's name, what was
/// repaired while reading it, the readability checks and a swatch of every colour token, off-screen through
/// <see cref="RenderTargetBitmap"/> at 200 %.
/// </summary>
internal static class ThemeSheet
{
    private const double Scale = 2.0;
    private const double Width = 640;

    public static int Run(string path, string output)
    {
        var full = Path.GetFullPath(path);
        var result = ThemeFile.Read(full);
        if (result.Tokens is not { } tokens)
        {
            Console.Error.WriteLine($"{full} is not a usable theme: {result.Error}.");
            return 1;
        }

        // The preview uses the app's styles (buttons, bubble), which live in its App.xaml resources.
        if (Application.Current is null)
        {
            new Pet.App.App().InitializeComponent();
        }

        var root = new StackPanel { Width = Width, Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF5)) };
        var name = Path.GetFileNameWithoutExtension(full);
        root.Children.Add(Text($"{name} ({tokens.Scheme.ToString().ToLowerInvariant()})", 16, FontWeights.SemiBold, new Thickness(12, 10, 12, 0)));
        root.Children.Add(Text($"{full} · rendered by Pet.SpriteCli theme-sheet with the app's ThemePreviewStrip at 200 %", 10, FontWeights.Normal, new Thickness(12, 2, 12, 8), muted: true));

        var preview = new ThemePreviewStrip { Tokens = tokens, Margin = new Thickness(12, 0, 12, 10) };
        root.Children.Add(preview);

        root.Children.Add(Text("Readability (WCAG AA)", 12, FontWeights.SemiBold, new Thickness(12, 4, 12, 2)));
        foreach (var check in ThemeContrast.Check(tokens))
        {
            root.Children.Add(Text((check.Passes ? "ok    " : "WARN  ") + check, 11, FontWeights.Normal, new Thickness(16, 0, 12, 0), mono: true));
        }

        root.Children.Add(Text(result.Problems.Count == 0 ? "Read cleanly: no token missing or repaired." : "Repaired when read:", 12, FontWeights.SemiBold, new Thickness(12, 8, 12, 2)));
        foreach (var problem in result.Problems)
        {
            root.Children.Add(Text("· " + problem, 11, FontWeights.Normal, new Thickness(16, 0, 12, 0)));
        }

        root.Children.Add(Text("Tokens", 12, FontWeights.SemiBold, new Thickness(12, 8, 12, 4)));
        var swatches = new WrapPanel { Margin = new Thickness(12, 0, 12, 0) };
        foreach (var token in ThemeTokens.Colors)
        {
            swatches.Children.Add(Swatch(token.Key, token.Get(tokens)));
        }

        root.Children.Add(swatches);
        var numbers = string.Join(
            " · ",
            ThemeTokens.Numbers.Select(n => string.Create(CultureInfo.InvariantCulture, $"{n.Key} {n.Get(tokens):0.##}")).Append($"fontFamily {tokens.FontFamily}"));
        root.Children.Add(Text(numbers, 11, FontWeights.Normal, new Thickness(12, 6, 12, 12), mono: true));

        root.Measure(new Size(Width, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
        var height = root.ActualHeight;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Width * Scale), (int)Math.Ceiling(height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        using (var stream = File.Create(output))
        {
            encoder.Save(stream);
        }

        var warnings = ThemeContrast.Warnings(tokens);
        Console.WriteLine($"Wrote {Path.GetFullPath(output)} ({bitmap.PixelWidth}x{bitmap.PixelHeight}); {result.Problems.Count} repaired, {warnings.Count} readability warnings.");
        foreach (var line in result.Problems.Concat(warnings))
        {
            Console.WriteLine($"  {line}");
        }

        return 0;
    }

    private static TextBlock Text(string text, double size, FontWeight weight, Thickness margin, bool muted = false, bool mono = false) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Margin = margin,
        TextWrapping = TextWrapping.Wrap,
        FontFamily = new FontFamily(mono ? "Consolas" : "Segoe UI"),
        Foreground = new SolidColorBrush(muted ? Color.FromRgb(0x55, 0x5B, 0x66) : Colors.Black),
    };

    private static FrameworkElement Swatch(string key, ThemeColor color)
    {
        var cell = new StackPanel { Orientation = Orientation.Horizontal, Width = 200, Margin = new Thickness(0, 0, 0, 4) };

        // A checkerboard under the swatch shows how see-through a colour is.
        var checker = new DrawingBrush(new GeometryDrawing(Brushes.LightGray, null, Geometry.Parse("M0,0 H4 V4 H0Z M4,4 H8 V8 H4Z")))
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 8, 8),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        var back = new Border { Width = 30, Height = 18, Background = checker, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) };
        back.Child = new Border { Background = ThemeResources.Solid(color) };
        cell.Children.Add(back);
        cell.Children.Add(new TextBlock { Text = $"{key} {color}", FontSize = 10, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas") });
        return cell;
    }
}
