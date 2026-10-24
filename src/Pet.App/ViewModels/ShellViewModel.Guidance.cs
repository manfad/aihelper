using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Reasoning;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>
/// Guidance session in the bubble: the input starts a task or answers a question, the engine's events fill the step
/// card (instruction, action badge, expected result, why, progress) and the answer chips, and the step buttons drive
/// the engine. Before the first session that would send frames off the device, a short consent notice is shown.
/// </summary>
public sealed partial class ShellViewModel
{
    private string? _pendingTask;

    /// <summary>Action badge on the step card ("Click", "Type: Vacation photos").</summary>
    [ObservableProperty]
    private string _stepBadge = string.Empty;

    /// <summary>What should happen after the step (smaller text).</summary>
    [ObservableProperty]
    private string _stepExpected = string.Empty;

    /// <summary>Why this step (tooltip).</summary>
    [ObservableProperty]
    private string _stepWhy = string.Empty;

    /// <summary>"step 2 of ~6".</summary>
    [ObservableProperty]
    private string _stepProgress = string.Empty;

    /// <summary>True while the first-cloud-use notice waits for Continue or Cancel.</summary>
    [ObservableProperty]
    private bool _isConsentPending;

    /// <summary>Text of the consent notice.</summary>
    [ObservableProperty]
    private string _consentText = string.Empty;

    /// <summary>Answer chips while the pet asks a question.</summary>
    public ObservableCollection<string> ClarifyOptions { get; } = [];

    /// <summary>True when there are answer chips to show.</summary>
    public bool HasClarifyOptions => ClarifyOptions.Count > 0;

    /// <summary>True while a session runs (not idle, not paused): the step buttons are shown.</summary>
    public bool IsSessionRunning => SessionState.IsRunning();

    /// <summary>Placeholder of the input: an answer while the pet asks, otherwise a new request.</summary>
    public string PromptPlaceholder => SessionState switch
    {
        SessionState.Clarifying => "Type your answer…",
        SessionState.Confused => "Tell me what you see, or ask again…",
        _ => "Ask me for help…",
    };

    private bool CanAdvance => SessionState is SessionState.Waiting or SessionState.Moving;

    private bool CanGoBack => SessionState.IsRunning() && SessionState != SessionState.Planning;

    private bool CanSayNotThere => SessionState is SessionState.Waiting or SessionState.Clarifying or SessionState.Confused;

    private bool CanChoose => SessionState == SessionState.Clarifying;

    /// <summary>Subscribes to the engine's guidance events (raised on the UI thread).</summary>
    private void AttachGuidance()
    {
        _engine.StepReady += (_, e) => ShowStep(e.Step);
        _engine.ClarificationNeeded += (_, e) =>
        {
            ClearStep();
            Reply = e.Question;
            SetOptions(e.Options);
        };
        _engine.TaskComplete += (_, e) =>
        {
            ClearStep();
            Reply = e.Message;
        };
        _engine.Confused += (_, e) =>
        {
            ClearStep();
            Reply = e.Message;
        };
    }

    partial void OnSessionStateChanged(SessionState value)
    {
        OnPropertyChanged(nameof(IsSessionRunning));
        OnPropertyChanged(nameof(PromptPlaceholder));
        DoneCommand.NotifyCanExecuteChanged();
        SkipCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        NotThereCommand.NotifyCanExecuteChanged();
        ChooseOptionCommand.NotifyCanExecuteChanged();
        if (value is SessionState.Planning)
        {
            // A new step is on its way; the old card would mislead.
            ClearStep();
            Reply = "Let me have a look…";
        }
    }

    /// <summary>A question pending: the text answers it. Otherwise it starts a new task (after consent, for cloud).</summary>
    /// <returns>True when the text was taken.</returns>
    private bool Submit(string text)
    {
        if (SessionState is SessionState.Clarifying or SessionState.Confused)
        {
            _engine.Answer(text);
            return true;
        }

        LastAsk = text;
        var model = _engine.Model;
        if (model.SetupProblem is null && model.SendsDataOffDevice && !_settings.Current.CloudConsent.GetValueOrDefault(model.Name))
        {
            _pendingTask = text;
            ClearStep();
            Reply = string.Empty;
            ConsentText = $"Screenshots of your screen will be sent to {model.Name} while a session is active. Nothing is stored. Continue?";
            IsConsentPending = true;
            return true;
        }

        return StartTask(text);
    }

    private bool StartTask(string text)
    {
        // Set the card first: the engine may answer synchronously (for example "provider not set up").
        ClearStep();
        LastAsk = text;
        Reply = "Let me have a look…";
        return _engine.Ask(text);
    }

    [RelayCommand]
    private void ContinueConsent()
    {
        var name = _engine.Model.Name;
        _settings.Update(s => s with { CloudConsent = new Dictionary<string, bool>(s.CloudConsent) { [name] = true } });
        IsConsentPending = false;
        if (_pendingTask is { } task)
        {
            _pendingTask = null;
            StartTask(task);
        }
    }

    [RelayCommand]
    private void CancelConsent()
    {
        IsConsentPending = false;
        _pendingTask = null;
        Reply = "Okay. Nothing was captured or sent.";
    }

    [RelayCommand(CanExecute = nameof(CanAdvance))]
    private void Done() => _engine.Done();

    [RelayCommand(CanExecute = nameof(CanAdvance))]
    private void Skip() => _engine.Skip();

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => _engine.Back();

    /// <summary>"It's not there": whatever is typed in the input goes along as the note.</summary>
    [RelayCommand(CanExecute = nameof(CanSayNotThere))]
    private void NotThere()
    {
        var note = Input.Trim();
        Input = string.Empty;
        _engine.NotThere(note.Length == 0 ? null : note);
    }

    [RelayCommand(CanExecute = nameof(CanChoose))]
    private void ChooseOption(string? option)
    {
        if (!string.IsNullOrWhiteSpace(option))
        {
            _engine.Answer(option);
        }
    }

    private void ShowStep(StepResponse step)
    {
        SetOptions([]);
        Reply = step.Instruction;
        StepBadge = Badge(step);
        StepExpected = step.Expected.Description;
        StepWhy = step.Why ?? string.Empty;
        StepProgress = step.Progress is { } p
            ? $"step {p.Done + 1} of ~{Math.Max(p.EstimatedTotal, p.Done + 1)}"
            : string.Empty;
    }

    private void ClearStep()
    {
        SetOptions([]);
        StepBadge = string.Empty;
        StepExpected = string.Empty;
        StepWhy = string.Empty;
        StepProgress = string.Empty;
    }

    private void SetOptions(IReadOnlyList<string> options)
    {
        ClarifyOptions.Clear();
        foreach (var option in options)
        {
            ClarifyOptions.Add(option);
        }

        OnPropertyChanged(nameof(HasClarifyOptions));
    }

    private static string Badge(StepResponse step)
    {
        var label = step.Action switch
        {
            StepAction.Click => "Click",
            StepAction.DoubleClick => "Double-click",
            StepAction.RightClick => "Right-click",
            StepAction.Type => "Type",
            StepAction.Scroll => "Scroll",
            StepAction.PressKey => "Press",
            StepAction.Wait => "Wait",
            _ => "Look",
        };
        return step.Action is StepAction.Type or StepAction.PressKey && !string.IsNullOrWhiteSpace(step.ActionDetail)
            ? $"{label}: {step.ActionDetail.Trim()}"
            : label;
    }
}
