using System.Windows.Controls;
using System.Windows.Input;

namespace Pet.App.Views.Controls;

/// <summary>
/// A button that only a click of the pointer on it activates: it never takes keyboard focus (so Enter, Space and access
/// keys cannot press it), and a click that did not start with a press on it (for example UI Automation's Invoke from
/// another program) is ignored. For a decision that must be a deliberate gesture, such as letting the pet run a command.
/// </summary>
public class MouseOnlyButton : Button
{
    private bool _pressed;

    /// <summary>Creates the button (not focusable, not a tab stop).</summary>
    public MouseOnlyButton()
    {
        Focusable = false;
        IsTabStop = false;
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _pressed = true;
        base.OnPreviewMouseLeftButtonDown(e);
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        // The press ends here: a click that follows without a new press is not the user's.
        base.OnLostMouseCapture(e);
        Dispatcher.BeginInvoke(() => _pressed = false);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e) => e.Handled = true;

    /// <inheritdoc />
    protected override void OnClick()
    {
        if (!_pressed)
        {
            return;
        }

        _pressed = false;
        base.OnClick();
    }
}
