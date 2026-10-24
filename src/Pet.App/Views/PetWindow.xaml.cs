using System.Windows;
using System.Windows.Media;
using Pet.App.Animation;
using Pet.App.Behaviors;
using Pet.App.Interop;

namespace Pet.App.Views;

/// <summary>
/// The transparent, topmost window that shows the character. It hosts whatever sprite view it is given
/// and reports clicks and drops; placement, menus and behaviours are composed onto it by the shell.
/// </summary>
public partial class PetWindow : Window
{
    /// <summary>The size the sprite views are drawn at; other sizes scale them.</summary>
    private const double DesignSize = SpriteStage.DesignSize;

    private readonly DragToMove _drag;
    private bool _facingLeft;
    private bool _isMini;
    private double _edge = DesignSize;

    /// <summary>Creates the window. Call <see cref="Window.Show"/> to display it.</summary>
    public PetWindow()
    {
        InitializeComponent();
        _drag = new DragToMove(this, SpriteHost);
        _drag.Clicked += (_, _) => Clicked?.Invoke(this, EventArgs.Empty);
        _drag.Dropped += (_, _) => Dropped?.Invoke(this, EventArgs.Empty);
        _drag.DragStarted += (_, _) => DragStarted?.Invoke(this, EventArgs.Empty);
        _drag.DragMoved += (_, v) => DragMoved?.Invoke(this, v);
        SpriteHost.MouseEnter += (_, _) => HoverChanged?.Invoke(this, true);
        SpriteHost.MouseLeave += (_, _) => HoverChanged?.Invoke(this, false);
    }

    /// <summary>The pointer came onto the sprite (true) or left it (false).</summary>
    public event EventHandler<bool>? HoverChanged;

    /// <summary>A press on the sprite turned into a drag.</summary>
    public event EventHandler? DragStarted;

    /// <summary>The pet moved during a drag; the value is the horizontal speed in physical pixels per second.</summary>
    public event EventHandler<double>? DragMoved;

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

    /// <summary>
    /// Which way the character faces (left: towards a target on the left, or travelling left). The window only reports
    /// it (<see cref="FacingChanged"/>); the sprite's host mirrors the pose, so effects and text stay readable.
    /// </summary>
    public bool FacingLeft
    {
        get => _facingLeft;
        set
        {
            if (value == _facingLeft)
            {
                return;
            }

            _facingLeft = value;
            FacingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when <see cref="FacingLeft"/> changes.</summary>
    public event EventHandler? FacingChanged;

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
            ApplySize();
        }
    }

    /// <summary>The full pet's edge in DIPs (the S / M / L setting); mini is half of it.</summary>
    public double Edge
    {
        get => _edge;
        set
        {
            if (Math.Abs(value - _edge) < 0.5 || value <= 0)
            {
                return;
            }

            _edge = value;
            ApplySize();
        }
    }

    private void ApplySize()
    {
        var size = _isMini ? _edge / 2 : _edge;
        Width = size;
        Height = size;
        var scale = size / DesignSize;
        SpriteHost.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? Transform.Identity : new ScaleTransform(scale, scale);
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
