using System.Windows;
using Pet.App.Interop;
using Pet.Common.Geometry;

namespace Pet.App.Behaviors;

/// <summary>
/// Keeps a window where a placement rule says it should be. The rule receives the window's size in
/// physical pixels and returns its top-left; it is re-run when the window is shown or resized, and
/// whenever the adopter calls <see cref="Refresh"/> (for example because the thing it follows moved).
/// </summary>
internal sealed class KeepPlaced
{
    private readonly Window _window;
    private readonly Func<PixelSize, PixelPoint> _place;

    /// <summary>Attaches the rule <paramref name="place"/> to <paramref name="window"/>.</summary>
    public KeepPlaced(Window window, Func<PixelSize, PixelPoint> place)
    {
        _window = window;
        _place = place;
        window.SizeChanged += (_, _) => Refresh();
        window.IsVisibleChanged += (_, _) => Refresh();
    }

    /// <summary>Re-applies the rule now. Does nothing while the window is hidden.</summary>
    public void Refresh()
    {
        var hwnd = NativeWindow.HandleOf(_window);
        if (hwnd == 0 || !_window.IsVisible)
        {
            return;
        }

        var size = ScreenGeometry.ToPixels(_window.ActualWidth, _window.ActualHeight, NativeWindow.DpiOf(hwnd));
        var target = _place(size);
        var current = NativeWindow.GetRect(hwnd);
        Pet.App.Diagnostics.AppLog.Write("place", $"'{_window.Title}' size={size.Width}x{size.Height} hwnd=[{current.Left},{current.Top} {current.Width}x{current.Height}] -> ({target.X},{target.Y})");
        if (current.Location != target)
        {
            NativeWindow.MoveTo(hwnd, target);
        }
    }
}
