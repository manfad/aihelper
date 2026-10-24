using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Pet.App.Interop;
using Pet.App.Overlay;
using Pet.Common.Geometry;

namespace Pet.App.Views;

/// <summary>
/// A full-monitor, transparent, topmost surface that draws the <see cref="Shapes"/> it is given (plan section 3.1).
/// It knows nothing about what the shapes mean; adopters (debug overlay, pickers, later the guidance ring) compose
/// them. Hidden from the taskbar and Alt+Tab; left out of screen capture when the user chose that (<see cref="OwnWindows"/>).
/// <para>
/// Passive (default): click-through (<c>WS_EX_TRANSPARENT</c>) and never activated (<c>WS_EX_NOACTIVATE</c>).
/// Interactive: hit-testable everywhere and focusable, so an adopter can handle mouse and keyboard input through the
/// usual <see cref="Window"/> events.
/// </para>
/// </summary>
public sealed class OverlayWindow : Window
{
    private static readonly Brush HitTestable = Freeze(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));

    private readonly ShapeCanvas _canvas = new();

    /// <summary>Creates a hidden overlay; it covers the primary monitor once shown.</summary>
    /// <param name="interactive">Receive mouse and keyboard input instead of letting it through.</param>
    public OverlayWindow(bool interactive = false)
    {
        Interactive = interactive;
        Title = "aihelper overlay";
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = interactive;
        Focusable = interactive;

        // A fully transparent pixel of a layered window does not take clicks; an interactive overlay must, everywhere.
        Background = interactive ? HitTestable : Brushes.Transparent;
        Cursor = interactive ? Cursors.Cross : null;
        Content = _canvas;
        DpiChanged += (_, _) => Cover();

        // Left out of screenshots and recordings when the user asked for that; it covers the monitor, so it cannot be blacked out.
        OwnWindows.Register(this, coversScreen: true);
    }

    /// <summary>Whether the overlay takes input (fixed at construction).</summary>
    public bool Interactive { get; }

    /// <summary>The screen area covered, in physical pixels (empty until shown).</summary>
    public PixelRect Bounds { get; private set; }

    /// <summary>The shapes to draw, back to front.</summary>
    public IReadOnlyList<OverlayShape> Shapes
    {
        get => _canvas.Shapes;
        set => _canvas.Shapes = value;
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = NativeWindow.HandleOf(this);
        NativeWindow.MakeToolWindow(hwnd);
        if (!Interactive)
        {
            NativeWindow.MakeNoActivate(hwnd);
            NativeWindow.SetClickThrough(hwnd, true);
        }

        Cover();
    }

    private void Cover()
    {
        var hwnd = NativeWindow.HandleOf(this);
        if (hwnd == 0)
        {
            return;
        }

        var monitor = NativeWindow.PrimaryMonitor();
        Bounds = monitor.Bounds;
        _canvas.Space = new OverlaySpace(monitor.Bounds, monitor.Dpi);
        NativeWindow.SetTopmostBounds(hwnd, monitor.Bounds);
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
