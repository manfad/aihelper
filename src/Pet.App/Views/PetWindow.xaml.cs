using System.Windows;
using System.Windows.Media;
using Pet.App.Behaviors;
using Pet.App.Interop;

namespace Pet.App.Views;

/// <summary>
/// The transparent, topmost window that shows the character. It hosts whatever sprite view it is given
/// and reports clicks and drops; placement, menus and behaviours are composed onto it by the shell.
/// </summary>
public partial class PetWindow : Window
{
    private const double FullSize = 128;
    private const double MiniSize = 64;

    private readonly DragToMove _drag;
    private bool _facingLeft;
    private bool _isMini;

    /// <summary>Creates the window. Call <see cref="Window.Show"/> to display it.</summary>
    public PetWindow()
    {
        InitializeComponent();
        _drag = new DragToMove(this, SpriteHost);
        _drag.Clicked += (_, _) => Clicked?.Invoke(this, EventArgs.Empty);
        _drag.Dropped += (_, _) => Dropped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Left press and release on the sprite without dragging.</summary>
    public event EventHandler? Clicked;

    /// <summary>The user finished dragging the pet to a new spot.</summary>
    public event EventHandler? Dropped;

    /// <summary>The visual drawn as the character.</summary>
    public UIElement? Sprite
    {
        get => SpriteHost.Content as UIElement;
        set => SpriteHost.Content = value;
    }

    /// <summary>Mirrors the sprite horizontally (the character faces left). The sprite itself never knows.</summary>
    public bool FacingLeft
    {
        get => _facingLeft;
        set
        {
            _facingLeft = value;
            SpriteHost.RenderTransformOrigin = new Point(0.5, 0.5);
            SpriteHost.RenderTransform = value ? new ScaleTransform(-1, 1) : Transform.Identity;
        }
    }

    /// <summary>Mini size (half the width and height) for spots where the full pet does not fit.</summary>
    public bool IsMini
    {
        get => _isMini;
        set
        {
            if (value == _isMini)
            {
                return;
            }

            _isMini = value;
            Width = value ? MiniSize : FullSize;
            Height = value ? MiniSize : FullSize;
            SpriteHost.LayoutTransform = value ? new ScaleTransform(0.5, 0.5) : Transform.Identity;
        }
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = NativeWindow.HandleOf(this);
        NativeWindow.MakeToolWindow(hwnd);
        // The pet never takes focus: clicking or dragging it leaves the user's app active.
        NativeWindow.MakeNoActivate(hwnd);
    }
}
