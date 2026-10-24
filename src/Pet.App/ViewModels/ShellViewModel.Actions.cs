using CommunityToolkit.Mvvm.Input;
using Pet.Common.Reasoning;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>
/// Actions in the bubble (M7): the approval card beside the step card (<see cref="ActionCard"/>), and "Do it for me" on a
/// shown manual step when the user allows the pet to operate controls and the target offers an Invoke, Toggle or Value
/// pattern. The proposal is built here (<see cref="ActionProposal.ForElement"/>); the engine checks it with the policy
/// and shows the same card as for a model's proposal. Run on a command snippet takes the same path (see
/// ShellViewModel.Snippets).
/// </summary>
public sealed partial class ShellViewModel
{
    private ActionProposal? _doItForMe;

    /// <summary>The approval card (shown beside the step card, never inside it).</summary>
    public ActionCardViewModel ActionCard { get; private set; } = null!;

    /// <summary>True when "Do it for me" is offered for the shown step.</summary>
    public bool CanDoItForMe => _doItForMe is not null && SessionState == SessionState.Waiting;

    private void AttachActions()
    {
        ActionCard = new ActionCardViewModel(_engine, TakeNote);
        _engine.StepReady += (_, _) => RefreshDoItForMe();
        _engine.StateChanged += (_, _) => RefreshDoItForMe();
        _settings.Changed += (_, _) => RefreshDoItForMe();
    }

    /// <summary>Asks the engine to offer operating the pointed control (it shows the approval card).</summary>
    [RelayCommand(CanExecute = nameof(CanDoItForMe))]
    private void DoItForMe()
    {
        if (_doItForMe is { } proposal)
        {
            _engine.OfferAction(proposal, "do it for me");
        }
    }

    private void RefreshDoItForMe()
    {
        _doItForMe = _settings.Current.Actions is { ActionsEnabled: true, AllowUiInvoke: true }
            && SessionState == SessionState.Waiting
            && _engine.CurrentStep is { } step
            && _engine.TargetElement is { } element
                ? ActionProposal.ForElement(step, element)
                : null;
        OnPropertyChanged(nameof(CanDoItForMe));
        DoItForMeCommand.NotifyCanExecuteChanged();
    }

    /// <summary>What the user typed, as a note for Deny (the input is emptied).</summary>
    private string? TakeNote()
    {
        var note = Input.Trim();
        Input = string.Empty;
        return note.Length == 0 ? null : note;
    }
}
