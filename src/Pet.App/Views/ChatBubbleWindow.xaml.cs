using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Pet.App.Diagnostics;
using Pet.App.Interop;
using Pet.App.ViewModels;

namespace Pet.App.Views;

/// <summary>
/// The chat bubble beside the pet: a state header with Hide, the step card, answers and step controls, the prompt (with
/// Pause / Resume and Stop in it) and the scope footer. Unlike the pet and the indicator it may take focus, because the
/// user types into it. Esc closes it (via the view model's command).
/// </summary>
public partial class ChatBubbleWindow : Window
{
    /// <summary>The width the bubble is designed for; the guard below restores it if layout ever collapses it.</summary>
    private const double DesignWidth = 320;

    /// <summary>Creates the bubble; set <see cref="FrameworkElement.DataContext"/> to the shell view model.</summary>
    public ChatBubbleWindow()
    {
        InitializeComponent();
        SizeChanged += (_, e) => OnBubbleSizeChanged(e);
        IsVisibleChanged += (_, e) => AppLog.Write("bubble", $"visible={e.NewValue} {Describe()}");
    }

    /// <summary>Shows the bubble and puts the caret in the prompt.</summary>
    public void Open()
    {
        AppLog.Write("bubble", $"Open() {Describe()}");
        Show();
        Activate();
        Prompt.FocusInput();
        AppLog.Write("bubble", $"opened {Describe()}");
    }

    /// <summary>Shows the bubble without activating it, so the user's app keeps the focus (a line the pet says on its own).</summary>
    public void Peek()
    {
        AppLog.Write("bubble", $"Peek() {Describe()}");
        var activated = ShowActivated;
        ShowActivated = false;
        Show();
        ShowActivated = activated;
    }

    /// <summary>
    /// A field report showed the bubble's HWND at 2 px wide (and taller than the screen, its text wrapped into that
    /// sliver) although the XAML asked for 300 (now <see cref="DesignWidth"/>). Until the cause is known, log every size change and
    /// put the width back.
    /// </summary>
    private void OnBubbleSizeChanged(SizeChangedEventArgs e)
    {
        AppLog.Write("bubble", $"SizeChanged new={e.NewSize.Width:0}x{e.NewSize.Height:0} prev={e.PreviousSize.Width:0}x{e.PreviousSize.Height:0} {Describe()}");
        if (e.NewSize.Width < DesignWidth / 2 && !double.IsNaN(e.NewSize.Width))
        {
            AppLog.Write("bubble", "width collapsed; restoring design width");
            Width = DesignWidth;
            MinWidth = DesignWidth;
        }
    }

    private string Describe()
    {
        var hwnd = NativeWindow.HandleOf(this);
        var rect = hwnd == 0 ? default : NativeWindow.GetRect(hwnd);
        var dpi = hwnd == 0 ? 0u : NativeWindow.DpiOf(hwnd);
        return $"Width={Width:0} Min={MinWidth:0} Max={MaxWidth:0} Actual={ActualWidth:0}x{ActualHeight:0} " +
               $"Render={RenderSize.Width:0}x{RenderSize.Height:0} SizeToContent={SizeToContent} dpi={dpi} " +
               $"hwndRect=[{rect.Left},{rect.Top} {rect.Width}x{rect.Height}] owner={(Owner is null ? "none" : Owner.Title)}";
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindow.MakeToolWindow(NativeWindow.HandleOf(this));
    }

    /// <summary>
    /// Ctrl+C copies the first snippet block while no text is selected in the prompt or a block (a selection keeps its
    /// normal copy).
    /// The view model does the copying; this only decides when the key is meant for it.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        if (Keyboard.FocusedElement is TextBox { SelectionLength: > 0 })
        {
            return;
        }

        if (DataContext is ShellViewModel vm && vm.CopyFirstSnippetCommand.CanExecute(null))
        {
            vm.CopyFirstSnippetCommand.Execute(null);
            e.Handled = true;
        }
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
