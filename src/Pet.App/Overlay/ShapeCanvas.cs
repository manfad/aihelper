using System.Windows;
using System.Windows.Media;

namespace Pet.App.Overlay;

/// <summary>Renders a list of <see cref="OverlayShape"/> in one pass with a <see cref="DrawingContext"/>.</summary>
internal sealed class ShapeCanvas : FrameworkElement
{
    private IReadOnlyList<OverlayShape> _shapes = [];
    private OverlaySpace? _space;

    /// <summary>The shapes to draw, in order (later shapes on top).</summary>
    public IReadOnlyList<OverlayShape> Shapes
    {
        get => _shapes;
        set
        {
            _shapes = value;
            InvalidateVisual();
        }
    }

    /// <summary>The surface the shapes are drawn on.</summary>
    public OverlaySpace? Space
    {
        get => _space;
        set
        {
            _space = value;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_space is null)
        {
            return;
        }

        foreach (var shape in _shapes)
        {
            shape.Draw(drawingContext, _space);
        }
    }
}
