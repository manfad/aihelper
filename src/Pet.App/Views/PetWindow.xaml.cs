using System.Windows;
using Pet.App.Behaviors;
using Pet.App.Interop;

namespace Pet.App.Views;

/// <summary>
/// The transparent, topmost window that shows the character. It hosts whatever sprite view it is given
/// and reports clicks and drops; placement, menus and behaviours are composed onto it by the shell.
/// </summary>
public partial class PetWindow : Window
{
    private readonly DragToMove _drag;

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
