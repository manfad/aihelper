using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Pet.App.Theming;
using Pet.Common.Themes;

namespace Pet.App.Views.Controls;

/// <summary>
/// A small picture of a theme, drawn from the tokens it is given (not from the running app): a mini chat bubble with a
/// step card, the two button kinds, a field and the risk colours, beside a sample screen with the ring and arrow. It
/// holds the tokens' own resources (<see cref="ThemeResources.Build"/>), so the app's styles inside it take the given
/// theme. Decorative: nothing in it takes input or focus.
/// </summary>
public sealed class ThemePreviewStrip : Border
{
    private ThemeTokens _tokens = ThemeTokens.Musume;

    /// <summary>Builds the strip with the default theme.</summary>
    public ThemePreviewStrip()
    {
        Focusable = false;
        IsHitTestVisible = false;
        Padding = new Thickness(14);
        HorizontalAlignment = HorizontalAlignment.Left;
        Use(this, BackgroundProperty, ThemeKeys.Canvas);
        Use(this, BorderBrushProperty, ThemeKeys.Border);
        Use(this, CornerRadiusProperty, ThemeKeys.CornerRadius);
        BorderThickness = new Thickness(1);
        Use(this, TextElement.FontFamilyProperty, ThemeKeys.FontFamily);
        Use(this, TextElement.FontSizeProperty, ThemeKeys.FontSize);
        Use(this, TextElement.ForegroundProperty, ThemeKeys.Ink);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(Bubble());
        var screen = Screen();
        Grid.SetColumn(screen, 1);
        grid.Children.Add(screen);
        Child = grid;
        Resources = ThemeResources.Build(_tokens);
    }

    /// <summary>The tokens drawn.</summary>
    public ThemeTokens Tokens
    {
        get => _tokens;
        set
        {
            _tokens = value;
            Resources = ThemeResources.Build(value);
        }
    }

    private static UIElement Bubble()
    {
        var card = new StepCard
        {
            Status = "Pointing",
            Progress = "step 2 of ~5",
            Badge = "Click",
            Body = "Okay — click Personalization.",
            Detail = "The Personalization page opens.",
        };

        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(Button("AccentButton", "Done", new Thickness(0, 0, 6, 0)));
        buttons.Children.Add(Button("ShellButton", "Skip", new Thickness(0, 0, 6, 0)));

        var field = new TextBox { Text = "change my wallpaper", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(6, 3, 6, 3), Focusable = false, IsTabStop = false };

        var risks = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        risks.Children.Add(Chip("Risky", ThemeKeys.Danger));
        risks.Children.Add(Chip("Check first", ThemeKeys.Warning));
        risks.Children.Add(Chip("Verified", ThemeKeys.Success));

        var content = new StackPanel();
        content.Children.Add(card);
        content.Children.Add(buttons);
        content.Children.Add(field);
        content.Children.Add(risks);

        var bubble = new Border { Width = 250, Child = content, VerticalAlignment = VerticalAlignment.Top };
        bubble.SetResourceReference(StyleProperty, "FloatingSurface");
        Use(bubble, EffectProperty, ThemeKeys.Shadow);
        return bubble;
    }

    /// <summary>A sample of the screen: a control with the ring around it and the arrow pointing at it.</summary>
    private static UIElement Screen()
    {
        const double width = 210, height = 176;
        var canvas = new Canvas { Width = width, Height = height, ClipToBounds = true };

        var target = new Border { Width = 104, Height = 28, BorderThickness = new Thickness(1), Child = new TextBlock { Text = "Personalization", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        Use(target, BackgroundProperty, ThemeKeys.Field);
        Use(target, BorderBrushProperty, ThemeKeys.Border);
        Use(target, CornerRadiusProperty, ThemeKeys.ControlCornerRadius);
        Place(canvas, target, 88, 54);

        var ring = new Border { Width = 104 + 14, Height = 28 + 14, BorderThickness = new Thickness(3) };
        Use(ring, BorderBrushProperty, ThemeKeys.Ring);
        Use(ring, BackgroundProperty, ThemeKeys.HighlightFill);
        Use(ring, CornerRadiusProperty, ThemeKeys.ControlCornerRadius);
        Place(canvas, ring, 81, 47);

        var from = new Point(28, 142);
        var to = new Point(84, 92);
        var line = new Line { X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round };
        Use(line, Shape.StrokeProperty, ThemeKeys.Arrow);
        canvas.Children.Add(line);
        var direction = to - from;
        direction.Normalize();
        var normal = new Vector(-direction.Y, direction.X);
        var tip = to + (direction * 6);
        var head = new Polygon { Points = [tip, to - (direction * 6) + (normal * 6), to - (direction * 6) - (normal * 6)] };
        Use(head, Shape.FillProperty, ThemeKeys.Arrow);
        canvas.Children.Add(head);

        var caption = new TextBlock { Text = "ring and arrow on screen" };
        Use(caption, TextBlock.ForegroundProperty, ThemeKeys.Muted);
        Use(caption, TextBlock.FontSizeProperty, ThemeKeys.FontSizeSmall);
        Place(canvas, caption, 8, 6);

        var screen = new Border { Margin = new Thickness(14, 0, 0, 0), BorderThickness = new Thickness(1), Child = canvas, VerticalAlignment = VerticalAlignment.Top };
        Use(screen, BackgroundProperty, ThemeKeys.Panel);
        Use(screen, BorderBrushProperty, ThemeKeys.Border);
        Use(screen, CornerRadiusProperty, ThemeKeys.ControlCornerRadius);
        return screen;
    }

    private static Button Button(string style, string text, Thickness margin)
    {
        var button = new Button { Content = text, Margin = margin, Focusable = false, IsTabStop = false };
        button.SetResourceReference(StyleProperty, style);
        return button;
    }

    private static Border Chip(string text, string key)
    {
        var label = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold };
        Use(label, TextBlock.ForegroundProperty, key);
        Use(label, TextBlock.FontSizeProperty, ThemeKeys.FontSizeSmall);
        var chip = new Border { Child = label, BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 6, 0) };
        Use(chip, BorderBrushProperty, key);
        Use(chip, CornerRadiusProperty, ThemeKeys.BadgeCornerRadius);
        return chip;
    }

    private static void Use(FrameworkElement element, DependencyProperty property, string key) => element.SetResourceReference(property, key);

    private static void Place(Canvas canvas, UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        canvas.Children.Add(element);
    }
}
