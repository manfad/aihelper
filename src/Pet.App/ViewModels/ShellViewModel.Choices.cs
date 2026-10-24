using Pet.Common.Perception;

namespace Pet.App.ViewModels;

/// <summary>
/// Choices the bubble asks about itself and answers without the engine's answer path: the same chips as an engine
/// question, but each one runs its own action. Used for the scope question (Include widens the scope to Screen for the
/// rest of the session, plan section 1) and for the "start a new task?" confirmation.
/// </summary>
public sealed partial class ShellViewModel
{
    private Dictionary<string, Action>? _localChoices;

    /// <summary>True while chips of the bubble's own question are shown.</summary>
    private bool HasLocalChoices => _localChoices is not null;

    private void AttachChoices()
    {
        _engine.ScopeQuestion += (_, e) =>
        {
            ClearStep();
            Reply = e.Question;
            ShowChoices(
                ("Include", () =>
                {
                    // The scope is the bubble's to change; the engine is told afterwards and looks again.
                    Scope = Scope.WholeScreen;
                    _engine.AnswerScope(include: true);
                }),
                ("Ignore", () => _engine.AnswerScope(include: false)));
        };
    }

    /// <summary>Shows chips that each run their own action when chosen.</summary>
    private void ShowChoices(params (string Label, Action Run)[] choices)
    {
        ClarifyOptions.Clear();
        foreach (var (label, _) in choices)
        {
            ClarifyOptions.Add(label);
        }

        _localChoices = choices.ToDictionary(c => c.Label, c => c.Run, StringComparer.OrdinalIgnoreCase);
        OnPropertyChanged(nameof(HasClarifyOptions));
        ChooseOptionCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Runs the chosen local chip, if <paramref name="option"/> is one; the chips are cleared first.</summary>
    private bool TryRunLocalChoice(string option)
    {
        if (_localChoices?.TryGetValue(option, out var run) != true || run is null)
        {
            return false;
        }

        ClearLocalChoices();
        ClarifyOptions.Clear();
        OnPropertyChanged(nameof(HasClarifyOptions));
        run();
        return true;
    }

    private void ClearLocalChoices()
    {
        if (_localChoices is null)
        {
            return;
        }

        _localChoices = null;
        ChooseOptionCommand.NotifyCanExecuteChanged();
    }
}
