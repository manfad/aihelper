using System.Windows.Media;
using Pet.App.Overlay;
using Pet.App.Theming;
using Pet.App.Views;
using Pet.Common.Geometry;

namespace Pet.App.Guidance;

/// <summary>
/// Adopts an <see cref="OverlayWindow"/> to highlight a step's target (plan section 3.4 item 5): a rounded ring in the theme's ring colour 6 px
/// (at 100 %) outside the target with a soft glow, and an arrow from the pet's hand to the nearest edge of the ring.
/// It owns the overlay's shapes; the shell decides when the window is visible. The overlay window excludes itself from
/// capture, like every pet window.
/// </summary>
internal sealed class GuidanceOverlay(OverlayWindow window)
{
    private const double PaddingDips = 6;
    private const double MinArrowDips = 12;

    private PixelRect? _target;

    /// <summary>Raised when <see cref="HasContent"/> changes.</summary>
    public event EventHandler? Changed;

    /// <summary>True while a target is highlighted.</summary>
    public bool HasContent => _target is not null;

    /// <summary>The highlighted target, if any.</summary>
    public PixelRect? Target => _target;

    /// <summary>True when the ring was last shown with the arrow from the pet's hand.</summary>
    public bool HasArrow { get; private set; }

    /// <summary>Highlights <paramref name="target"/>; draws the arrow from <paramref name="hand"/> when given.</summary>
    /// <param name="target">Target rectangle, physical pixels.</param>
    /// <param name="hand">The pet's hand anchor, or null for the ring alone.</param>
    /// <param name="dpi">DPI of the target's monitor (for the padding and the minimum arrow length).</param>
    public void Show(PixelRect target, PixelPoint? hand, uint dpi)
    {
        var hadContent = HasContent;
        _target = target;
        HasArrow = hand is not null;
        var ring = ScreenGeometry.Inflate(target, ScreenGeometry.ToPixels(PaddingDips, dpi));

        // Colours and corner radius come from the theme applied when the step is shown.
        var shapes = new List<OverlayShape>
        {
            new OverlayRoundedRect(ring)
            {
                Stroke = ThemeResources.Brush(ThemeKeys.Ring),
                Fill = ThemeResources.Brush(ThemeKeys.HighlightFill),
                StrokeThickness = 3,
                CornerRadius = Math.Max(2, ThemeResources.Radius * 2 / 3),
                Glow = ThemeResources.ColorOf(ThemeKeys.Ring),
                GlowWidth = 10,
            },
        };

        if (hand is { } from)
        {
            var tip = ScreenGeometry.NearestEdgePoint(ring, from);
            var length = Math.Sqrt(Math.Pow(tip.X - from.X, 2) + Math.Pow(tip.Y - from.Y, 2));
            if (!ring.Contains(from) && length >= ScreenGeometry.ToPixels(MinArrowDips, dpi))
            {
                shapes.Add(new OverlayArrow(from, tip) { Stroke = ThemeResources.Brush(ThemeKeys.Arrow), Halo = Halo(), StrokeThickness = 3, HeadLength = 12 });
            }
        }

        window.Shapes = shapes;
        if (!hadContent)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Removes the highlight.</summary>
    public void Clear()
    {
        if (_target is null)
        {
            return;
        }

        _target = null;
        HasArrow = false;
        window.Shapes = [];
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The arrow's halo: the theme's canvas, 60 % opaque, so the arrow reads on busy backgrounds.</summary>
    private static Brush Halo()
    {
        var canvas = ThemeResources.ColorOf(ThemeKeys.Canvas);
        var brush = new SolidColorBrush(Color.FromArgb(0x99, canvas.R, canvas.G, canvas.B));
        brush.Freeze();
        return brush;
    }
}
