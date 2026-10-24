using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pet.App.Views.Controls;

/// <summary>
/// A minimal HSV colour picker: a saturation / value square for the current hue, a hue bar, an alpha slider and a hex
/// box. Drag in the square or the bar, use the slider, or type <c>#RRGGBB</c> / <c>#AARRGGBB</c> and press Enter.
/// It knows colours only: what the colour is for is the adopter's business. The gradients are the colour model itself,
/// not styling.
/// </summary>
public sealed class ColorPicker : UserControl
{
    /// <summary>The picked colour.</summary>
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color),
        typeof(Color),
        typeof(ColorPicker),
        new FrameworkPropertyMetadata(Colors.White, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((ColorPicker)d).OnColorChanged((Color)e.NewValue)));

    private const double SquareWidth = 168;
    private const double SquareHeight = 120;
    private const double BarWidth = 16;

    private readonly SolidColorBrush _hueFill = new(Colors.Red);
    private readonly Grid _square = new() { Width = SquareWidth, Height = SquareHeight, ClipToBounds = true, Cursor = Cursors.Cross };
    private readonly Ellipse _squareThumb = new() { Width = 10, Height = 10, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Grid _bar = new() { Width = BarWidth, Height = SquareHeight, Cursor = Cursors.SizeNS };
    private readonly Border _barThumb = new() { Height = 4, BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), Background = Brushes.Transparent, IsHitTestVisible = false };
    private readonly Slider _alpha = new() { Minimum = 0, Maximum = 255, SmallChange = 1, LargeChange = 16, Width = SquareWidth };
    private readonly TextBox _hex = new() { Width = 96, Padding = new Thickness(4, 2, 4, 2) };
    private readonly Border _swatch = new() { Width = 40, Height = 22, BorderThickness = new Thickness(1) };
    private double _hue;
    private double _saturation;
    private double _value = 1;
    private bool _updating;

    /// <summary>Builds the picker.</summary>
    public ColorPicker()
    {
        // Saturation left to right, value top to bottom, over the pure hue.
        _square.Children.Add(new Rectangle { Fill = _hueFill });
        _square.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        _square.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        var squareThumbs = new Canvas { IsHitTestVisible = false };
        squareThumbs.Children.Add(_squareThumb);
        _square.Children.Add(squareThumbs);
        _square.Background = Brushes.Transparent;
        Track(_square, PickInSquare);

        var spectrum = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (var i = 0; i <= 6; i++)
        {
            spectrum.GradientStops.Add(new GradientStop(FromHsv(i * 60, 1, 1, 255), i / 6.0));
        }

        _bar.Children.Add(new Rectangle { Fill = spectrum });
        var barThumbs = new Canvas { IsHitTestVisible = false };
        _barThumb.Width = BarWidth + 4;
        Canvas.SetLeft(_barThumb, -2);
        barThumbs.Children.Add(_barThumb);
        _bar.Children.Add(barThumbs);
        Track(_bar, PickInBar);

        _alpha.ValueChanged += (_, _) =>
        {
            if (!_updating)
            {
                Commit();
            }
        };
        AutomationLabel(_alpha, "Opacity");
        AutomationLabel(_hex, "Hex colour");
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ReadHex();
                e.Handled = true;
            }
        };
        _hex.LostKeyboardFocus += (_, _) => ReadHex();
        _swatch.SetResourceReference(Border.BorderBrushProperty, "SurfaceBorderBrush");

        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(_square);
        _bar.Margin = new Thickness(8, 0, 0, 0);
        top.Children.Add(_bar);

        var alphaRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var alphaLabel = new TextBlock { Text = "Opacity", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(alphaLabel, Dock.Left);
        alphaRow.Children.Add(alphaLabel);
        alphaRow.Children.Add(_alpha);

        var hexRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        hexRow.Children.Add(_hex);
        _swatch.Margin = new Thickness(8, 0, 0, 0);
        hexRow.Children.Add(_swatch);

        var root = new StackPanel();
        root.Children.Add(top);
        root.Children.Add(alphaRow);
        root.Children.Add(hexRow);
        Content = root;
        OnColorChanged(Color);
    }

    /// <summary>Raised when the user picks a different colour (not when <see cref="Color"/> is set from outside).</summary>
    public event EventHandler<Color>? ColorPicked;

    /// <inheritdoc cref="ColorProperty" />
    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>The colour of hue <paramref name="h"/> (0–360), saturation and value (0–1) and alpha.</summary>
    public static Color FromHsv(double h, double s, double v, byte alpha)
    {
        h = ((h % 360) + 360) % 360;
        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60 % 2) - 1));
        var m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return Color.FromArgb(alpha, ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    /// <summary>Hue (0–360), saturation and value (0–1) of <paramref name="color"/>.</summary>
    public static (double H, double S, double V) ToHsv(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var h = delta == 0 ? 0
            : max == r ? 60 * (((g - b) / delta) % 6)
            : max == g ? 60 * (((b - r) / delta) + 2)
            : 60 * (((r - g) / delta) + 4);
        return ((h + 360) % 360, max == 0 ? 0 : delta / max, max);
    }

    private static byte ToByte(double unit) => (byte)Math.Round(Math.Clamp(unit, 0, 1) * 255);

    private static void AutomationLabel(DependencyObject element, string name) => System.Windows.Automation.AutomationProperties.SetName(element, name);

    /// <summary>Mouse down captures; moves while captured pick; release ends.</summary>
    private static void Track(FrameworkElement area, Action<Point> pick)
    {
        area.MouseLeftButtonDown += (_, e) =>
        {
            area.CaptureMouse();
            pick(e.GetPosition(area));
            e.Handled = true;
        };
        area.MouseMove += (_, e) =>
        {
            if (area.IsMouseCaptured)
            {
                pick(e.GetPosition(area));
            }
        };
        area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
    }

    private void PickInSquare(Point p)
    {
        _saturation = Math.Clamp(p.X / SquareWidth, 0, 1);
        _value = 1 - Math.Clamp(p.Y / SquareHeight, 0, 1);
        Commit();
    }

    private void PickInBar(Point p)
    {
        _hue = Math.Clamp(p.Y / SquareHeight, 0, 1) * 359.9;
        Commit();
    }

    private void ReadHex()
    {
        if (ColorText.TryParse(_hex.Text, out var color))
        {
            _hex.ClearValue(ForegroundProperty);
            _hex.ToolTip = null;
            if (color != Color)
            {
                Color = color;
                ColorPicked?.Invoke(this, color);
            }
        }
        else
        {
            _hex.SetResourceReference(ForegroundProperty, "DangerBrush");
            _hex.ToolTip = "Use #RRGGBB or #AARRGGBB";
        }
    }

    /// <summary>The colour from the current hue, saturation, value and alpha becomes <see cref="Color"/>.</summary>
    private void Commit()
    {
        var color = FromHsv(_hue, _saturation, _value, (byte)Math.Round(_alpha.Value));
        _updating = true;
        Color = color;
        _updating = false;
        ShowState(color);
        ColorPicked?.Invoke(this, color);
    }

    private void OnColorChanged(Color color)
    {
        if (_updating)
        {
            return;
        }

        // Set from outside: keep the hue when the new colour has none (grey), so the square does not jump to red.
        var (h, s, v) = ToHsv(color);
        if (s > 0 && v > 0)
        {
            _hue = h;
        }

        _saturation = s;
        _value = v;
        _updating = true;
        _alpha.Value = color.A;
        _updating = false;
        ShowState(color);
    }

    private void ShowState(Color color)
    {
        _hueFill.Color = FromHsv(_hue, 1, 1, 255);
        Canvas.SetLeft(_squareThumb, (_saturation * SquareWidth) - 5);
        Canvas.SetTop(_squareThumb, ((1 - _value) * SquareHeight) - 5);
        _squareThumb.Stroke = _value > 0.55 && _saturation < 0.45 ? Brushes.Black : Brushes.White;
        Canvas.SetTop(_barThumb, (_hue / 360 * SquareHeight) - 2);
        _swatch.Background = new SolidColorBrush(color);
        if (!_hex.IsKeyboardFocusWithin)
        {
            _hex.Text = ColorText.Format(color);
            _hex.ClearValue(ForegroundProperty);
            _hex.ToolTip = null;
        }
    }
}
