using System.Globalization;
using System.Text;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Reasoning;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>Where the approval card is in its short life.</summary>
public enum ActionCardPhase
{
    /// <summary>Not shown.</summary>
    Hidden,

    /// <summary>The pet offers the action: Allow, Edit, Deny, Do it by hand.</summary>
    Proposed,

    /// <summary>It runs: output, elapsed time, Stop.</summary>
    Running,

    /// <summary>It was decided: the result line (and the output, when it ran).</summary>
    Finished,
}

/// <summary>
/// The approval card beside the step card (M7): what the pet offers to run (kind, the exact command, where it runs, risk,
/// whether Windows will ask for administrator rights), then its output while it runs, then the result. It mirrors the
/// engine's action events and sends the user's decision back; it never runs anything itself. UI thread only.
/// </summary>
public sealed partial class ActionCardViewModel : ObservableObject
{
    /// <summary>Most output characters the pane keeps (the oldest are dropped).</summary>
    public const int MaxOutputChars = 16_000;

    private static readonly TimeSpan ElapsedTick = TimeSpan.FromSeconds(1);
    private readonly GuidanceEngine _engine;
    private readonly Func<string?> _takeNote;
    private readonly StringBuilder _outputBuffer = new();
    private readonly DispatcherTimer _clock;
    private DateTimeOffset _started;
    private string _offered = string.Empty;
    private bool _flushQueued;
    private StepResponse? _shownWith;
    private int _stepsSinceFinished;

    /// <summary>Creates the card over <paramref name="engine"/>.</summary>
    /// <param name="engine">The guidance engine (its action events and decisions).</param>
    /// <param name="takeNote">Returns (and clears) what the user typed in the bubble, sent along with Deny.</param>
    public ActionCardViewModel(GuidanceEngine engine, Func<string?> takeNote)
    {
        _engine = engine;
        _takeNote = takeNote;
        _clock = new DispatcherTimer { Interval = ElapsedTick };
        _clock.Tick += (_, _) => Elapsed = Format(DateTimeOffset.Now - _started);

        engine.ActionProposed += (_, e) => ShowProposal(e);
        engine.ActionStarted += (_, e) => ShowRunning(e);
        engine.ActionOutput += (_, e) => Append(e.Line);
        engine.ActionFinished += (_, e) => ShowResult(e.Outcome);
        engine.ActionBlocked += (_, e) =>
        {
            // A refused edit: the card stays so the text can be fixed or the offer declined.
            if (Phase == ActionCardPhase.Proposed)
            {
                Notice = e.Reason;
            }
        };
        engine.StepReady += (_, e) => OnStep(e.Step);
        engine.StateChanged += (_, e) =>
        {
            // An offer that is no longer pending (refused on approval, superseded, paused: Resume shows it again) leaves no
            // live buttons behind; a finished card stays beside the next step; the session's end closes it.
            if (e.Current == SessionState.Idle
                || (Phase == ActionCardPhase.Proposed && e.Current is not (SessionState.Proposing or SessionState.Acting)))
            {
                Hide();
            }
        };
    }

    /// <summary>The card's phase.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(IsProposed), nameof(IsRunning), nameof(IsFinished), nameof(HasOutput), nameof(IsCommandReadOnly))]
    [NotifyCanExecuteChangedFor(nameof(AllowCommand), nameof(EditCommand), nameof(DenyCommand), nameof(DoByHandCommand), nameof(StopCommand))]
    private ActionCardPhase _phase;

    /// <summary>"RUN", "SERVICE" or "INVOKE".</summary>
    [ObservableProperty]
    private string _kindBadge = string.Empty;

    /// <summary>Why the pet offers this (one sentence from the model).</summary>
    [ObservableProperty]
    private string _why = string.Empty;

    /// <summary>The exact text that will run (editable after Edit).</summary>
    [ObservableProperty]
    private string _commandText = string.Empty;

    /// <summary>"Runs in C:\Users\you" (empty for an invoke).</summary>
    [ObservableProperty]
    private string _workingFolder = string.Empty;

    /// <summary>The model's risk estimate (colours the card).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RiskLabel))]
    private ActionRisk _risk;

    /// <summary>True when Windows will ask for administrator rights before it runs.</summary>
    [ObservableProperty]
    private bool _needsAdmin;

    /// <summary>True when the text can be edited (a command, not an invoke).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand))]
    private bool _canEdit;

    /// <summary>True after Edit: the command box takes input.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCommandReadOnly))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand))]
    private bool _isEditing;

    /// <summary>Why an edited command was refused; empty otherwise.</summary>
    [ObservableProperty]
    private string _notice = string.Empty;

    /// <summary>The captured output so far (capped at <see cref="MaxOutputChars"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutput))]
    private string _output = string.Empty;

    /// <summary>"0:07" while it runs.</summary>
    [ObservableProperty]
    private string _elapsed = string.Empty;

    /// <summary>The result line (decision, command and exit code, as the history records it).</summary>
    [ObservableProperty]
    private string _result = string.Empty;

    /// <summary>True when it ran and exited with code 0 in time.</summary>
    [ObservableProperty]
    private bool _succeeded;

    /// <summary>Raised when Edit opened the command box (the view puts the caret there).</summary>
    public event EventHandler? EditStarted;

    /// <summary>True whenever the card is shown.</summary>
    public bool IsVisible => Phase != ActionCardPhase.Hidden;

    /// <summary>True while the pet waits for the decision.</summary>
    public bool IsProposed => Phase == ActionCardPhase.Proposed;

    /// <summary>True while it runs.</summary>
    public bool IsRunning => Phase == ActionCardPhase.Running;

    /// <summary>True once it was decided.</summary>
    public bool IsFinished => Phase == ActionCardPhase.Finished;

    /// <summary>True when there is output to show (while running, or afterwards).</summary>
    public bool HasOutput => Phase is ActionCardPhase.Running or ActionCardPhase.Finished && Output.Length > 0;

    /// <summary>The command box is read-only (still selectable) unless the user chose Edit.</summary>
    public bool IsCommandReadOnly => !(IsEditing && Phase == ActionCardPhase.Proposed);

    /// <summary>"low risk", "medium risk", "high risk".</summary>
    public string RiskLabel => $"{WireEnum<ActionRisk>.ToWire(Risk)} risk";

    /// <summary>Allow: a mouse click on the card's Allow control (the view never binds a key or hotkey to it).</summary>
    [RelayCommand(CanExecute = nameof(IsProposed))]
    private void Allow()
    {
        var text = CommandText.Trim();
        if (IsEditing && CanEdit && !string.Equals(text, _offered, StringComparison.Ordinal))
        {
            _engine.Approve(text);
        }
        else
        {
            _engine.Approve();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartEdit))]
    private void Edit()
    {
        IsEditing = true;
        EditStarted?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(IsProposed))]
    private void Deny() => _engine.Deny(_takeNote());

    [RelayCommand(CanExecute = nameof(IsProposed))]
    private void DoByHand() => _engine.Deny("The user prefers to do this step by hand.");

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop() => _engine.StopAction();

    private bool CanStartEdit => IsProposed && CanEdit && !IsEditing;

    private void ShowProposal(ActionProposedEventArgs e)
    {
        _clock.Stop();
        _outputBuffer.Clear();
        Output = string.Empty;
        Elapsed = string.Empty;
        Result = string.Empty;
        Notice = string.Empty;
        Succeeded = false;
        IsEditing = false;
        _stepsSinceFinished = 0;
        _shownWith = _engine.CurrentStep;
        _offered = e.Proposal.Command?.Trim() ?? e.Plan.DisplayCommandLine;
        KindBadge = WireEnum<ActionKind>.ToWire(e.Proposal.Kind).ToUpperInvariant();
        Why = e.Proposal.Why;
        CommandText = e.Proposal.Command?.Trim() ?? e.Plan.DisplayCommandLine;
        CanEdit = e.Proposal.Command is not null;
        WorkingFolder = string.IsNullOrEmpty(e.Plan.WorkingDirectory) ? string.Empty : $"Runs in {e.Plan.WorkingDirectory}";
        Risk = e.Proposal.Risk;
        NeedsAdmin = e.Elevated;
        Phase = ActionCardPhase.Proposed;
    }

    private void ShowRunning(ActionStartedEventArgs e)
    {
        if (Phase != ActionCardPhase.Proposed)
        {
            // A remembered approval runs without the card: show what runs now.
            ShowProposal(new ActionProposedEventArgs(e.Proposal, e.Plan, new Pet.Privacy.ActionVerdict.NeedsApproval(), e.Elevated));
        }

        CommandText = e.Proposal.Command?.Trim() ?? e.Plan.DisplayCommandLine;
        IsEditing = false;
        Notice = e.Remembered ? "You approved this exact command earlier in this session." : string.Empty;
        _started = DateTimeOffset.Now;
        Elapsed = Format(TimeSpan.Zero);
        _clock.Start();
        Phase = ActionCardPhase.Running;
    }

    private void ShowResult(ActionOutcome outcome)
    {
        _clock.Stop();
        Flush();
        if (Phase == ActionCardPhase.Running)
        {
            Elapsed = Format(outcome.Duration);
        }

        Result = outcome.Describe();
        Succeeded = outcome.Succeeded;
        IsEditing = false;
        _stepsSinceFinished = 0;
        Phase = ActionCardPhase.Finished;
    }

    /// <summary>The result stays beside the pet's next step, and goes once the step after that arrives.</summary>
    private void OnStep(StepResponse step)
    {
        if (Phase != ActionCardPhase.Finished || ReferenceEquals(step, _shownWith))
        {
            return;
        }

        _shownWith = step;
        if (++_stepsSinceFinished >= 2)
        {
            Hide();
        }
    }

    private void Hide()
    {
        _clock.Stop();
        Phase = ActionCardPhase.Hidden;
    }

    /// <summary>Output arrives line by line; the pane is refreshed at most once per dispatcher pass.</summary>
    private void Append(string line)
    {
        _outputBuffer.Append(line).Append('\n');
        if (_outputBuffer.Length > MaxOutputChars)
        {
            _outputBuffer.Remove(0, _outputBuffer.Length - MaxOutputChars);
        }

        if (!_flushQueued)
        {
            _flushQueued = true;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(Flush), DispatcherPriority.Background);
        }
    }

    private void Flush()
    {
        _flushQueued = false;
        Output = _outputBuffer.ToString().TrimEnd('\n');
    }

    private static string Format(TimeSpan elapsed) =>
        elapsed.ToString(elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
}
