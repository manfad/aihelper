using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>How long a line above the step card stays.</summary>
public enum FeedbackLength
{
    /// <summary>A few seconds (a verified step, resuming).</summary>
    Brief,

    /// <summary>Several seconds (the route changed).</summary>
    Long,

    /// <summary>Until the session state moves on (a nudge, a pause).</summary>
    UntilNextState,
}

/// <summary>
/// Guidance session in the bubble: the input starts a task, answers a question, or (while the user works on a step) tells
/// the pet how it is going; the step card (instruction, action badge, expected result, why, progress) and the short line
/// above it (verified, went another way, a dialog, a nudge) are filled by the animation director in the pet's voice
/// (<see cref="ShowStep"/>, <see cref="ShowLine"/>, <see cref="ShowFeedbackLine"/>), questions and notices by the engine's
/// events here, and the step buttons drive the engine. Before a session that would send frames off the device without consent, the consent window
/// opens (and on first run, and after a switch to a cloud provider or endpoint).
/// </summary>
public sealed partial class ShellViewModel
{
    private static readonly TimeSpan CelebrationShownFor = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RerouteShownFor = TimeSpan.FromSeconds(8);

    /// <summary>Typed while a session runs, this prefix starts a new task instead of adding a note.</summary>
    private const string TaskPrefix = "/task ";

    /// <summary>Openings that read like a new request; while a session runs they ask before starting one.</summary>
    private static readonly string[] NewTaskOpenings = ["help me", "how do i", "show me"];

    /// <summary>What the pet says when the user declines consent.</summary>
    internal const string DeclinedText =
        "Okay. Nothing was captured or sent, and no provider is chosen now. Pick one in Settings → Provider when you're "
        + "ready (Replay works offline, and a local server keeps everything on this computer).";

    private readonly IConsentPrompt _consent;
    private string? _pendingTask;
    private CancellationTokenSource? _feedbackTimer;
    private bool _feedbackSticky;

    /// <summary>Verification feedback shown briefly above the step ("Nice, that's done"); empty when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    private string _feedback = string.Empty;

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

    /// <summary>Answer chips while the pet asks a question.</summary>
    public ObservableCollection<string> ClarifyOptions { get; } = [];

    /// <summary>True when there are answer chips to show.</summary>
    public bool HasClarifyOptions => ClarifyOptions.Count > 0;

    /// <summary>True while a session runs (not idle, not paused): the step buttons are shown.</summary>
    public bool IsSessionRunning => SessionState.IsRunning();

    /// <summary>The step card's heading: the latest feedback while it is shown, otherwise what the user asked.</summary>
    public string Heading => Feedback.Length > 0 ? Feedback : LastAsk;

    /// <summary>Placeholder of the input: an answer while the pet asks, a note while the user works, otherwise a new request.</summary>
    public string PromptPlaceholder => SessionState switch
    {
        SessionState.Clarifying => "Type your answer…",
        SessionState.Confused => "Tell me what you see, or ask again…",
        SessionState.Waiting or SessionState.Verifying => "Tell me how it's going, or /task for something new…",
        SessionState.Proposing => "Type a note to send with Deny, or /task for something new…",
        SessionState.Acting => "Running it… press Stop on the card to end it",
        _ => "Ask me anything, or how to do something…",
    };

    private bool CanAdvance => SessionState is SessionState.Waiting or SessionState.Moving or SessionState.Verifying;

    private bool CanGoBack => SessionState.IsRunning() && SessionState is not (SessionState.Planning or SessionState.Acting);

    private bool CanSayNotThere => SessionState is SessionState.Waiting or SessionState.Verifying or SessionState.Clarifying or SessionState.Confused;

    private bool CanChoose => SessionState == SessionState.Clarifying || HasLocalChoices;

    /// <summary>Subscribes to the engine's guidance events (raised on the UI thread).</summary>
    private void AttachGuidance()
    {
        // Steps, verified / rerouted / nudge / confused / done lines come from the animation director, which says them in
        // the pet's voice together with the animation (see PetAnimationDirector); the rest is plain information.
        _engine.ClarificationNeeded += (_, e) =>
        {
            ClearStep();
            Reply = e.Question;
            SetOptions(e.Options);
        };

        // One-off notes (an elevated window) read like a reroute message: shown for a while, the step stays.
        _engine.Notice += (_, e) => ShowFeedback(e.Message, RerouteShownFor);

        // A password field or an excluded app paused the session: say why until the user resumes.
        _engine.AutoPaused += (_, e) =>
        {
            ClearStep();
            Reply = e.Message;
            WatchingStopped?.Invoke(this, EventArgs.Empty);
        };
        AttachChoices();
        AttachActions();
    }

    /// <summary>A one-off note from the shell (for example a character that could not be loaded), shown above the card for a while.</summary>
    public void ShowNotice(string message) => ShowFeedback(message, RerouteShownFor);

    /// <summary>A line in the pet's voice as the card's body (greeting, confused, done, goodbye); the step parts clear.</summary>
    public void ShowLine(string line)
    {
        ClearStep();
        Reply = line;
    }

    /// <summary>A short line above the card: briefly (verified), for a while (rerouted) or until something happens (null).</summary>
    public void ShowFeedbackLine(string line, FeedbackLength length) => ShowFeedback(line, length switch
    {
        FeedbackLength.Brief => CelebrationShownFor,
        FeedbackLength.Long => RerouteShownFor,
        _ => null,
    });

    /// <summary>Clears the line above the card.</summary>
    public void ClearFeedbackLine()
    {
        _feedbackTimer?.Cancel();
        _feedbackSticky = false;
        Feedback = string.Empty;
    }

    /// <summary>Shows <paramref name="message"/> as the heading for <paramref name="duration"/>, or until the state moves on.</summary>
    private void ShowFeedback(string message, TimeSpan? duration)
    {
        _feedbackTimer?.Cancel();
        _feedbackTimer?.Dispose();
        _feedbackTimer = null;
        Feedback = message;
        _feedbackSticky = duration is null;
        if (duration is { } shownFor)
        {
            _feedbackTimer = new CancellationTokenSource();
            _ = ClearFeedbackAsync(shownFor, _feedbackTimer.Token);
        }
    }

    private async Task ClearFeedbackAsync(TimeSpan after, CancellationToken token)
    {
        try
        {
            await Task.Delay(after, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Feedback = string.Empty;
    }

    partial void OnSessionStateChanged(SessionState value)
    {
        SyncChatCard();
        OnPropertyChanged(nameof(IsSessionRunning));
        OnPropertyChanged(nameof(PromptPlaceholder));
        DoneCommand.NotifyCanExecuteChanged();
        SkipCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        NotThereCommand.NotifyCanExecuteChanged();
        ChooseOptionCommand.NotifyCanExecuteChanged();
        if ((_feedbackSticky && value != SessionState.Waiting) || value is SessionState.Idle or SessionState.Paused)
        {
            _feedbackTimer?.Cancel();
            _feedbackSticky = false;
            Feedback = string.Empty;
        }

        if (value is SessionState.Planning)
        {
            // A new step is on its way; the old card would mislead.
            ClearStep();
            Reply = "Let me have a look…";
        }
    }

    /// <summary>
    /// "/task &lt;text&gt;" always starts a new task. Otherwise, with a question pending or a step in progress, the text goes
    /// to the engine (an answer, or what the user says about the step), unless it reads like a new request ("help me",
    /// "how do I", "show me"): then one chip asks "Start a new task?" (Yes / Add as note). With no session it goes to the
    /// chat, which answers or starts the task itself (<see cref="TryChat"/>); without chat it starts a new task (after
    /// consent, for cloud).
    /// </summary>
    /// <returns>True when the text was taken.</returns>
    private bool Submit(string text)
    {
        if (text.StartsWith(TaskPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var task = text[TaskPrefix.Length..].Trim();
            return task.Length > 0 && BeginTask(task);
        }

        if (SessionState is SessionState.Clarifying or SessionState.Confused or SessionState.Waiting or SessionState.Verifying)
        {
            if (NewTaskOpenings.Any(opening => text.StartsWith(opening + " ", StringComparison.OrdinalIgnoreCase)))
            {
                ShowFeedback("Start a new task?", null);
                ShowChoices(("Yes", () => BeginTask(text)), ("Add as note", () => _engine.Answer(text)));
                return true;
            }

            _engine.Answer(text);
            return true;
        }

        if (SessionState is SessionState.Proposing or SessionState.Acting)
        {
            // Typing never decides an offered action (Allow is a click on the card) and never starts a task by accident;
            // the text stays in the box (a note typed now goes with Deny).
            ShowFeedback(SessionState == SessionState.Proposing
                ? "Choose on the card first: Allow, Edit, Deny or Do it by hand. A note typed here goes with Deny."
                : "I'm running it now. Press Stop on the card to end it.", RerouteShownFor);
            return false;
        }

        // Chat first: the pet answers, or hands over to guidance itself. Without a chat-capable provider, guide directly.
        return TryChat(text) || BeginTask(text);
    }

    /// <summary>
    /// Starts <paramref name="text"/> as a new task, replacing any session: first the consent window when the provider
    /// sends frames off the device and the user has not agreed yet (declining starts nothing and captures nothing).
    /// </summary>
    private bool BeginTask(string text, bool scopeChosen = false)
    {
        LastAsk = text;
        if (!scopeChosen && !SessionState.IsSessionLive() && _settings.Current.DefaultScope == DefaultScope.AskEveryTime)
        {
            // "Ask every time" (settings): choose what to watch first, then start.
            ClearStep();
            Reply = "What should I watch for this task?";
            ShowChoices(
                ("Screen", () => { Scope = Scope.WholeScreen; BeginTask(text, scopeChosen: true); }),
                ("Pick window", () => _ = PickThenBeginAsync(text, () => _scopePicker.PickWindowAsync())),
                ("Draw region", () => _ = PickThenBeginAsync(text, () => _scopePicker.DrawRegionAsync())));
            return true;
        }

        if (_consent.IsNeeded)
        {
            _ = AskConsentThenStartAsync(text);
            return true;
        }

        return StartTask(text);
    }

    private async Task PickThenBeginAsync(string text, Func<Task<Pet.Common.Perception.Scope?>> pick)
    {
        if (await pick() is { } picked)
        {
            Scope = picked;
            BeginTask(text, scopeChosen: true);
        }
        else
        {
            Reply = "Okay, nothing started. Ask again when you're ready.";
        }
    }

    private async Task AskConsentThenStartAsync(string text)
    {
        if (_pendingTask is not null)
        {
            // The consent window is already open for an earlier request; this one replaces it.
            _pendingTask = text;
            return;
        }

        _pendingTask = text;
        ClearStep();
        Reply = "First, a quick note about what I would send. It's in the window that just opened.";
        try
        {
            if (await _consent.AskAsync())
            {
                StartTask(_pendingTask ?? text);
            }
            else
            {
                Reply = DeclinedText;
            }
        }
        finally
        {
            _pendingTask = null;
        }
    }

    /// <summary>
    /// The first-run consent (plan section 7): once, at start, the consent window for the provider in use when it sends
    /// frames off the device. Declining leaves no provider chosen and the bubble says so.
    /// </summary>
    public async Task RunFirstRunAsync()
    {
        if (_settings.Current.FirstRunDone)
        {
            return;
        }

        if (!_consent.IsNeeded)
        {
            _settings.Update(s => s with { FirstRunDone = true });
            return;
        }

        await ConfirmProviderAsync();
    }

    /// <summary>
    /// Asks consent for the provider in use when it needs consent that was not given (after a switch to a cloud provider or
    /// a new endpoint, or when the user asks to review it). Declining leaves no provider chosen and the bubble says so.
    /// </summary>
    /// <param name="force">Show the window even when consent was already given (the settings window's Review).</param>
    public async Task ConfirmProviderAsync(bool force = false)
    {
        if (!force && !_consent.IsNeeded)
        {
            return;
        }

        if (!await _consent.AskAsync())
        {
            LastAsk = string.Empty;
            ClearStep();
            Reply = DeclinedText;
            IsBubbleOpen = IsPetVisible;
        }
    }

    private bool StartTask(string text)
    {
        // Set the card first: the engine may answer synchronously (for example "provider not set up").
        ClearStep();
        LastAsk = text;
        Reply = "Let me have a look…";
        return _engine.Ask(text);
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
        if (string.IsNullOrWhiteSpace(option) || TryRunLocalChoice(option))
        {
            return;
        }

        _engine.Answer(option);
    }

    /// <summary>Fills the card with <paramref name="step"/>: the instruction (after the pet's short <paramref name="preface"/>), badge, expected result, why, progress.</summary>
    public void ShowStep(StepResponse step, string? preface)
    {
        SetOptions([]);
        Reply = string.IsNullOrWhiteSpace(preface) ? step.Instruction : $"{preface} {step.Instruction}";
        StepBadge = Badge(step);
        StepExpected = step.Expected.Description;
        StepWhy = step.Why ?? string.Empty;
        SetSnippets(step);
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
        ClearSnippets();
    }

    private void SetOptions(IReadOnlyList<string> options)
    {
        // Chips from the engine replace any choice the bubble asked about itself.
        ClearLocalChoices();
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
