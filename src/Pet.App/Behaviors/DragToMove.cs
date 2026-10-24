using System.Windows;
using System.Windows.Input;
using Pet.App.Interop;
using Pet.Common.Geometry;

namespace Pet.App.Behaviors;

/// <summary>
/// Turns a left press on <c>handle</c> into either a click or a drag of the whole window.
/// Movement is tracked in physical pixels with the cursor position, not WPF DIPs, so it stays exact
/// across DPI changes and never enters the modal <c>DragMove</c> loop (which would activate the window).
/// </summary>
internal sealed class DragToMove
{
    private readonly Window _window;
    private readonly UIElement _handle;
    private PixelPoint _pressCursor;
    private PixelPoint _pressWindow;
    private bool _pressed;
    private bool _dragging;
    private PixelPoint _lastCursor;
    private long _lastTicks;
    private double _velocityX;

    /// <summary>Attaches to <paramref name="handle"/>, which moves <paramref name="window"/>.</summary>
    public DragToMove(Window window, UIElement handle)
    {
        _window = window;
        _handle = handle;
        handle.MouseLeftButtonDown += OnDown;
        handle.MouseMove += OnMove;
        handle.MouseLeftButtonUp += OnUp;
        handle.LostMouseCapture += OnLostCapture;
    }

    /// <summary>Press and release without moving past the drag threshold.</summary>
    public event EventHandler? Clicked;

    /// <summary>A drag ended; the window is at its new position.</summary>
    public event EventHandler? Dropped;

    /// <summary>The press turned into a drag (past the system drag threshold).</summary>
    public event EventHandler? DragStarted;

    /// <summary>The window moved during a drag; the value is the smoothed horizontal speed in physical pixels per second.</summary>
    public event EventHandler<double>? DragMoved;

    /// <summary>True while a drag is in progress.</summary>
    public bool IsDragging => _dragging;

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        var hwnd = NativeWindow.HandleOf(_window);
        _pressCursor = NativeWindow.CursorPosition();
        _pressWindow = NativeWindow.GetRect(hwnd).Location;
        _pressed = true;
        _dragging = false;
        _handle.CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_pressed)
        {
            return;
        }

        var hwnd = NativeWindow.HandleOf(_window);
        var cursor = NativeWindow.CursorPosition();
        var dx = cursor.X - _pressCursor.X;
        var dy = cursor.Y - _pressCursor.Y;
        if (!_dragging)
        {
            var dpi = NativeWindow.DpiOf(hwnd);
            var thresholdX = ScreenGeometry.ToPixels(SystemParameters.MinimumHorizontalDragDistance, dpi);
            var thresholdY = ScreenGeometry.ToPixels(SystemParameters.MinimumVerticalDragDistance, dpi);
            if (Math.Abs(dx) < thresholdX && Math.Abs(dy) < thresholdY)
            {
                return;
            }

            _dragging = true;
            _lastCursor = cursor;
            _lastTicks = Environment.TickCount64;
            _velocityX = 0;
            DragStarted?.Invoke(this, EventArgs.Empty);
        }

        NativeWindow.MoveTo(hwnd, new PixelPoint(_pressWindow.X + dx, _pressWindow.Y + dy));

        // Smoothed horizontal speed, for the body to lean with the drag.
        var now = Environment.TickCount64;
        var seconds = Math.Max(0.008, (now - _lastTicks) / 1000.0);
        _velocityX += (((cursor.X - _lastCursor.X) / seconds) - _velocityX) * 0.35;
        _lastCursor = cursor;
        _lastTicks = now;
        DragMoved?.Invoke(this, _velocityX);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed)
        {
            return;
        }

        e.Handled = true;
        Finish(click: !_dragging);
    }

    private void OnLostCapture(object sender, MouseEventArgs e)
    {
        // Capture can be stolen (Alt+Tab, a popup). End a drag where it is; drop a pending click.
        if (_pressed)
        {
            Finish(click: false);
        }
    }

    private void Finish(bool click)
    {
        var wasDragging = _dragging;
        _pressed = false;
        _dragging = false;
        if (_handle.IsMouseCaptured)
        {
            _handle.ReleaseMouseCapture();
        }

        if (click)
        {
            Clicked?.Invoke(this, EventArgs.Empty);
        }
        else if (wasDragging)
        {
            Dropped?.Invoke(this, EventArgs.Empty);
        }
    }
}
