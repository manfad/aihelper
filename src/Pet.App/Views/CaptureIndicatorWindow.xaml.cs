using System.Windows;
using System.Windows.Input;
using Pet.App.Interop;

namespace Pet.App.Views;

/// <summary>
/// The always-visible "screen is being read" pill (plan section 7). Never takes focus.
/// Clicking it executes <see cref="ClickCommand"/> (pause, as wired by the shell).
/// </summary>
public partial class CaptureIndicatorWindow : Window
{
    /// <summary>Creates the indicator; set <see cref="FrameworkElement.DataContext"/> to the shell view model.</summary>
    public CaptureIndicatorWindow() => InitializeComponent();

    /// <summary>Command run when the pill is clicked.</summary>
    public ICommand? ClickCommand { get; set; }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = NativeWindow.HandleOf(this);
        NativeWindow.MakeToolWindow(hwnd);
        NativeWindow.MakeNoActivate(hwnd);
    }

    private void OnPillClicked(object sender, MouseButtonEventArgs e)
    {
        if (ClickCommand?.CanExecute(null) == true)
        {
            ClickCommand.Execute(null);
        }
    }
}
