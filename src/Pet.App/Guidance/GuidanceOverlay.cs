using System.Windows.Media;
using Pet.App.Overlay;
using Pet.App.Views;
using Pet.Common.Geometry;

namespace Pet.App.Guidance;

/// <summary>
/// Adopts an <see cref="OverlayWindow"/> to highlight a step's target (plan section 3.4 item 5): a rounded ring 6 px
/// (at 100 %) outside the target with a soft glow, and an arrow from the pet's hand to the nearest edge of the ring.
/// It owns the overlay's shapes; the shell decides when the window is visible. The overlay window excludes itself from
/// capture, like every pet window.
/// </summary>
internal sealed class GuidanceOverlay(OverlayWindow window)
{
    private const double PaddingDips = 6;
    private const double MinArrowDips = 12;

    private static readonly Color Accent = Color.FromRgb(0x8E, 0x7C, 0xFF);
    private static readonly Brush RingBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA8, 0x9A, 0xFF)));
    private static readonly Brush ArrowBrush = Freeze(new SolidColorBrush(Accent));
    private static readonly Brush ArrowHalo = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)));

    private PixelRect? _target;

    /// <summary>Raised when <see cref="HasContent"/> changes.</summary>
    public event EventHandler? Changed;

    /// <summary>True while a target is highlighted.</summary>
    public bool HasContent => _target is not null;

    /// <summary>The highlighted target, if any.</summary>
    public PixelRect? Target => _target;

    /// <summary>Highlights <paramref name="target"/>; draws the arrow from <paramref name="hand"/> when given.</summary>
    /// <param name="target">Target rectangle, physical pixels.</param>
    /// <param name="hand">The pet's hand anchor, or null for the ring alone.</param>
    /// <param name="dpi">DPI of the target's monitor (for the padding and the minimum arrow length).</param>
    public void Show(PixelRect target, PixelPoint? hand, uint dpi)
    {
        var hadContent = HasContent;
        _target = target;
        var ring = ScreenGeometry.Inflate(target, ScreenGeometry.ToPixels(PaddingDips, dpi));
        var shapes = new List<OverlayShape>
        {
            new OverlayRoundedRect(ring) { Stroke = RingBrush, StrokeThickness = 3, CornerRadius = 8, Glow = Accent, GlowWidth = 10 },
        };

        if (hand is { } from)
        {
            var tip = ScreenGeometry.NearestEdgePoint(ring, from);
            var length = Math.Sqrt(Math.Pow(tip.X - from.X, 2) + Math.Pow(tip.Y - from.Y, 2));
            if (!ring.Contains(from) && length >= ScreenGeometry.ToPixels(MinArrowDips, dpi))
            {
                shapes.Add(new OverlayArrow(from, tip) { Stroke = ArrowBrush, Halo = ArrowHalo, StrokeThickness = 3, HeadLength = 12 });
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
        window.Shapes = [];
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
