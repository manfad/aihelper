using System.Windows.Media;
using Pet.App.Overlay;
using Pet.App.Views;
using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.App.DebugScan;

/// <summary>
/// Adopts an <see cref="OverlayWindow"/> to show a scan result (plan section 8, "show debug overlay"): every element
/// rectangle colour-coded by control type with a tiny label, window outlines (foreground emphasised), the scope area,
/// blacked-out areas, and a legend. Follows moved windows without rescanning. It owns the overlay's shapes; the
/// shell decides when the overlay window is visible.
/// </summary>
internal sealed class DebugOverlay(OverlayWindow window)
{
    private static readonly (string Label, Color Color, string[] Types)[] Palette =
    [
        ("Button", Color.FromRgb(0x3B, 0x82, 0xF6), ["Button", "SplitButton"]),
        ("MenuItem", Color.FromRgb(0xA8, 0x55, 0xF7), ["MenuItem"]),
        ("ListItem", Color.FromRgb(0x10, 0xB9, 0x81), ["ListItem", "DataItem"]),
        ("TabItem", Color.FromRgb(0xF5, 0x9E, 0x0B), ["TabItem"]),
        ("Hyperlink", Color.FromRgb(0x06, 0xB6, 0xD4), ["Hyperlink"]),
        ("Check / Radio", Color.FromRgb(0xEC, 0x48, 0x99), ["CheckBox", "RadioButton"]),
        ("Edit / Combo", Color.FromRgb(0xEF, 0x44, 0x44), ["Edit", "ComboBox"]),
        ("Tree / Slider", Color.FromRgb(0x84, 0xCC, 0x16), ["TreeItem", "Slider"]),
        ("Text", Color.FromRgb(0x9C, 0xA3, 0xAF), ["Text"]),
        ("Pane / Group", Color.FromRgb(0x64, 0x74, 0x8B), ["Pane", "Group", "Window"]),
        ("Other", Color.FromRgb(0xFA, 0xCC, 0x15), []),
    ];

    private static readonly Dictionary<string, Brush> TypeBrushes = BuildTypeBrushes();
    private static readonly Brush OtherBrush = Solid(Palette[^1].Color);
    private static readonly Brush ForegroundBrush = Solid(Color.FromRgb(0xFF, 0x7A, 0x00));
    private static readonly Brush WindowBrush = Solid(Color.FromRgb(0xE2, 0xE8, 0xF0));
    private static readonly Brush WindowPlate = Solid(Color.FromArgb(0xCC, 0x1F, 0x1D, 0x2B));
    private static readonly Brush ScopeBrush = Solid(Colors.White);
    private static readonly Brush RedactedFill = Solid(Color.FromArgb(0x99, 0, 0, 0));
    private static readonly Brush LegendPlate = Solid(Color.FromArgb(0xE6, 0x1F, 0x1D, 0x2B));

    private ScreenModel? _model;
    private IReadOnlyList<PixelRect> _redacted = [];

    /// <summary>Raised when <see cref="HasResult"/> changes.</summary>
    public event EventHandler? Changed;

    /// <summary>True while there is a scan result to show.</summary>
    public bool HasResult => _model is not null;

    /// <summary>Windows in the current result (the tracker follows these).</summary>
    public IEnumerable<nint> Windows => _model?.Windows.Select(w => w.Hwnd) ?? [];

    /// <summary>Shows <paramref name="model"/> and the blacked-out areas, replacing any previous result.</summary>
    public void Show(ScreenModel model, IReadOnlyList<PixelRect> redacted)
    {
        _model = model;
        _redacted = redacted;
        Render();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets the current result.</summary>
    public void Clear()
    {
        if (_model is null)
        {
            return;
        }

        _model = null;
        _redacted = [];
        window.Shapes = [];
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A window of the result moved: shift it and its elements, without rescanning.</summary>
    public void MoveWindow(nint hwnd, PixelRect rect)
    {
        if (_model?.Windows.FirstOrDefault(w => w.Hwnd == hwnd) is not { } moved || moved.Rect == rect)
        {
            return;
        }

        var dx = rect.Left - moved.Rect.Left;
        var dy = rect.Top - moved.Rect.Top;
        var shifted = moved with
        {
            Rect = rect,
            Elements = [.. moved.Elements.Select(e => e with { Rect = e.Rect.Offset(dx, dy) })],
        };
        _model = _model with { Windows = [.. _model.Windows.Select(w => w.Hwnd == hwnd ? shifted : w)] };
        Render();
    }

    /// <summary>A window of the result went away (closed or minimized): drop its outline and elements.</summary>
    public void RemoveWindow(nint hwnd)
    {
        if (_model is null || _model.Windows.All(w => w.Hwnd != hwnd))
        {
            return;
        }

        _model = _model with { Windows = [.. _model.Windows.Where(w => w.Hwnd != hwnd)] };
        Render();
    }

    private void Render()
    {
        if (_model is not { } model)
        {
            window.Shapes = [];
            return;
        }

        var shapes = new List<OverlayShape>();
        if (model.Scope is not Scope.Screen)
        {
            shapes.Add(new OverlayRect(model.Area) { Stroke = ScopeBrush, StrokeThickness = 2, Dashed = true, Label = model.Scope.Label, LabelForeground = Brushes.Black });
        }

        shapes.AddRange(_redacted.Select(r => new OverlayRect(r) { Fill = RedactedFill, Label = "blacked out", LabelBackground = Brushes.Black }));

        // Bottom of the z-order first so the top windows' outlines and elements end up on top.
        foreach (var info in model.Windows.Reverse())
        {
            shapes.AddRange(info.Elements.Select(ElementShape));
            shapes.Add(WindowShape(info));
        }

        shapes.AddRange(Legend(model));
        window.Shapes = shapes;
    }

    private static OverlayRect ElementShape(UiElementInfo element)
    {
        var brush = TypeBrushes.GetValueOrDefault(element.Type, OtherBrush);
        var label = element.Name.Length > 0 ? Shorten(element.Name, 18) : element.Type;
        return new OverlayRect(element.Rect) { Stroke = brush, StrokeThickness = 1, Label = label, LabelSize = 8.5 };
    }

    private static OverlayRect WindowShape(WindowInfo info)
    {
        var flags = string.Concat(
            info.Deep ? " · deep" : string.Empty,
            info.TimedOut ? " · timed out" : string.Empty,
            info.Truncated ? " · truncated" : string.Empty,
            info.UiaUnavailable ? " · no UIA" : string.Empty);
        var title = info.Title.Length > 0 ? Shorten(info.Title, 36) : info.ClassName;
        return new OverlayRect(info.Rect)
        {
            Stroke = info.IsForeground ? ForegroundBrush : WindowBrush,
            StrokeThickness = info.IsForeground ? 3 : 1.5,
            Dashed = !info.IsForeground,
            Label = $"{info.Id} {title} ({info.Process}) · {info.Elements.Count}{flags}",
            LabelBackground = info.IsForeground ? ForegroundBrush : WindowPlate,
            LabelSize = 10,
        };
    }

    private static IEnumerable<OverlayShape> Legend(ScreenModel model)
    {
        var dpi = model.Monitor.Dpi;
        var line = ScreenGeometry.ToPixels(16, dpi);
        var margin = ScreenGeometry.ToPixels(12, dpi);
        var swatch = ScreenGeometry.ToPixels(10, dpi);
        var width = ScreenGeometry.ToPixels(170, dpi);
        var origin = new PixelPoint(model.Area.Left + margin, model.Area.Top + margin);
        var height = (line * (Palette.Length + 2)) + margin;

        yield return new OverlayRect(new PixelRect(origin.X, origin.Y, width, height)) { Fill = LegendPlate };
        yield return new OverlayText(new PixelPoint(origin.X + (margin / 2), origin.Y + (margin / 3)), $"Debug overlay · {model.ElementCount} elements") { Size = 11 };

        var y = origin.Y + line + (margin / 2);
        foreach (var (label, color, _) in Palette)
        {
            var x = origin.X + margin;
            yield return new OverlayRect(new PixelRect(x, y + ((line - swatch) / 2), swatch, swatch)) { Fill = Solid(color) };
            yield return new OverlayText(new PixelPoint(x + swatch + (margin / 2), y), label) { Size = 10, Padding = 0 };
            y += line;
        }

        yield return new OverlayText(new PixelPoint(origin.X + margin, y), "orange = foreground window") { Size = 10, Padding = 0, Foreground = ForegroundBrush };
    }

    private static Dictionary<string, Brush> BuildTypeBrushes()
    {
        var brushes = new Dictionary<string, Brush>(StringComparer.Ordinal);
        foreach (var (_, color, types) in Palette)
        {
            var brush = Solid(color);
            foreach (var type in types)
            {
                brushes[type] = brush;
            }
        }

        return brushes;
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
