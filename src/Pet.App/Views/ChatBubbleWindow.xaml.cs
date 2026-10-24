using System.Windows;
using System.Windows.Controls.Primitives;
using Pet.App.Interop;

namespace Pet.App.Views;

/// <summary>
/// The chat bubble beside the pet: step card, prompt and session buttons. Unlike the pet and the indicator
/// it may take focus, because the user types into it. Esc closes it (via the view model's command).
/// </summary>
public partial class ChatBubbleWindow : Window
{
    /// <summary>Creates the bubble; set <see cref="FrameworkElement.DataContext"/> to the shell view model.</summary>
    public ChatBubbleWindow() => InitializeComponent();

    /// <summary>Shows the bubble and puts the caret in the prompt.</summary>
    public void Open()
    {
        Show();
        Activate();
        Prompt.FocusInput();
    }

    /// <summary>Shows the bubble without activating it, so the user's app keeps the focus (a line the pet says on its own).</summary>
    public void Peek()
    {
        var activated = ShowActivated;
        ShowActivated = false;
        Show();
        ShowActivated = activated;
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindow.MakeToolWindow(NativeWindow.HandleOf(this));
    }

    /// <summary>A left click on the scope toggle opens its menu below it (a right click does too, by default).</summary>
    private void OnScopeButtonClick(object sender, RoutedEventArgs e)
    {
        var menu = ScopeButton.ContextMenu;
        menu.DataContext = DataContext;
        menu.PlacementTarget = ScopeButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
