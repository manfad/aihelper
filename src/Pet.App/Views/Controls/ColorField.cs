using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Pet.App.Views.Controls;

/// <summary>
/// One colour input on a row: a label, a swatch button that opens a <see cref="ColorPicker"/> in a popup beside it, and a
/// hex box checked as you type (<c>#RRGGBB</c> or <c>#AARRGGBB</c>; anything else is marked and not taken). The swatch
/// button holds only the swatch, and the popup sits beside the button, not inside it. It knows colours only.
/// </summary>
public sealed class ColorField : UserControl
{
    /// <summary>The colour.</summary>
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color),
        typeof(Color),
        typeof(ColorField),
        new FrameworkPropertyMetadata(Colors.White, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((ColorField)d).Show((Color)e.NewValue)));

    private readonly TextBlock _label = new() { Width = 150, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _swatch = new() { Width = 22, Height = 16, BorderThickness = new Thickness(1) };
    private readonly Button _swatchButton = new() { Padding = new Thickness(4, 3, 4, 3), Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBox _hex = new() { Width = 104, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _problem = new() { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Text = "use #RRGGBB or #AARRGGBB" };
    private readonly ColorPicker _picker = new();
    private readonly Popup _popup = new() { StaysOpen = false, Placement = PlacementMode.Right, AllowsTransparency = true };
    private bool _showing;

    /// <summary>Builds the row.</summary>
    public ColorField()
    {
        _swatch.SetResourceReference(Border.BorderBrushProperty, "SurfaceBorderBrush");
        _swatchButton.SetResourceReference(StyleProperty, "ShellButton");
        _swatchButton.Content = _swatch;
        _swatchButton.Click += (_, _) => _popup.IsOpen = !_popup.IsOpen;
        _problem.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
        _problem.SetResourceReference(TextBlock.FontSizeProperty, "ThemeFontSizeSmall");

        _hex.TextChanged += (_, _) => ReadHex();
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Show(Color);
            }
        };

        var plate = new Border { Padding = new Thickness(10), BorderThickness = new Thickness(1), Child = _picker, Margin = new Thickness(6, 0, 0, 0) };
        plate.SetResourceReference(Border.BackgroundProperty, "CanvasBrush");
        plate.SetResourceReference(Border.BorderBrushProperty, "SurfaceBorderBrush");
        plate.SetResourceReference(Border.CornerRadiusProperty, "ThemeControlCornerRadius");
        _popup.Child = plate;
        _popup.PlacementTarget = _swatchButton;
        _picker.ColorPicked += (_, color) =>
        {
            Color = color;
            ColorPicked?.Invoke(this, color);
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        row.Children.Add(_label);
        row.Children.Add(_swatchButton);
        row.Children.Add(_hex);
        row.Children.Add(_problem);
        row.Children.Add(_popup);
        Content = row;
        Show(Color);
    }

    /// <summary>Raised when the user changes the colour (picker or a valid hex), not when <see cref="Color"/> is set from outside.</summary>
    public event EventHandler<Color>? ColorPicked;

    /// <inheritdoc cref="ColorProperty" />
    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>The label at the start of the row.</summary>
    public string Label
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            AutomationProperties.SetName(_hex, value);
            AutomationProperties.SetName(_swatchButton, $"Pick {value}");
        }
    }

    /// <summary>A longer description, shown as the row's tooltip.</summary>
    public string? Note
    {
        get => _label.ToolTip as string;
        set => _label.ToolTip = value;
    }

    private void ReadHex()
    {
        if (_showing)
        {
            return;
        }

        if (ColorText.TryParse(_hex.Text, out var color))
        {
            _problem.Visibility = Visibility.Collapsed;
            if (color != Color)
            {
                _showing = true;
                Color = color;
                _picker.Color = color;
                _swatch.Background = new SolidColorBrush(color);
                _showing = false;
                ColorPicked?.Invoke(this, color);
            }
        }
        else
        {
            _problem.Visibility = Visibility.Visible;
        }
    }

    private void Show(Color color)
    {
        if (_showing)
        {
            return;
        }

        _showing = true;
        _swatch.Background = new SolidColorBrush(color);
        _picker.Color = color;
        if (!ColorText.TryParse(_hex.Text, out var typed) || typed != color)
        {
            _hex.Text = ColorText.Format(color);
        }

        _problem.Visibility = Visibility.Collapsed;
        _showing = false;
    }
}
