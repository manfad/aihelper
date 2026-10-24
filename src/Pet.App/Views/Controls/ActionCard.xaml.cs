using System.Windows.Controls;
using Pet.App.ViewModels;

namespace Pet.App.Views.Controls;

/// <summary>
/// The approval card beside the step card (M7): kind badge, the exact command in a monospace read-only selectable box
/// (editable after Edit), where it runs, risk colour, the administrator note, then Allow · Edit · Deny · Do it by hand;
/// while it runs an auto-scrolling output pane, the elapsed time and Stop; afterwards the result line. Bind its
/// DataContext to an <see cref="ActionCardViewModel"/>. The view only scrolls the output and puts the caret in the box
/// after Edit; every decision goes through the view model.
/// </summary>
public partial class ActionCard : UserControl
{
    private ActionCardViewModel? _card;

    /// <summary>Creates the control.</summary>
    public ActionCard()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Attach(e.NewValue as ActionCardViewModel);
    }

    private void Attach(ActionCardViewModel? card)
    {
        if (_card is not null)
        {
            _card.EditStarted -= OnEditStarted;
        }

        _card = card;
        if (_card is not null)
        {
            _card.EditStarted += OnEditStarted;
        }
    }

    private void OnEditStarted(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        CommandBox.Focus();
        CommandBox.CaretIndex = CommandBox.Text.Length;
    });

    /// <summary>The output pane follows the newest line.</summary>
    private void OnOutputChanged(object sender, TextChangedEventArgs e) => OutputBox.ScrollToEnd();
}
