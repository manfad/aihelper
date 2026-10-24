using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>
/// State and commands shared by every shell surface (pet menu, tray menu, chat bubble, capture indicator).
/// Mirrors the engine's session state and holds the shell's own toggles; it never touches windows.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    /// <summary>Reply shown until a model is connected.</summary>
    public const string NotConnectedReply = "I'm not connected to a model yet. (M2)";

    private readonly GuidanceEngine _engine;
    private readonly SettingsStore _settings;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLabel), nameof(IndicatorText), nameof(IsIndicatorVisible), nameof(PauseLabel))]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand), nameof(ResumeCommand), nameof(TogglePauseCommand), nameof(StopCommand))]
    private SessionState _sessionState;

    [ObservableProperty]
    private bool _isPetVisible = true;

    [ObservableProperty]
    private bool _isBubbleOpen;

    [ObservableProperty]
    private bool _isClickThrough;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = string.Empty;

    [ObservableProperty]
    private string _lastAsk = string.Empty;

    [ObservableProperty]
    private string _reply = "Hi! Tell me what you want to do and I'll guide you.";

    /// <summary>Creates the view model over the engine, the settings store and the shell's scope pickers.</summary>
    public ShellViewModel(GuidanceEngine engine, SettingsStore settings, IScopePicker scopePicker)
    {
        _engine = engine;
        _settings = settings;
        _scopePicker = scopePicker;
        _sessionState = engine.State;
        _isClickThrough = settings.Current.ClickThrough;
        engine.StateChanged += (_, e) => SessionState = e.Current;
    }

    /// <summary>Raised when the user chooses Quit.</summary>
    public event EventHandler? QuitRequested;

    /// <summary>Human-readable session state for the step card.</summary>
    public string StateLabel => SessionState switch
    {
        SessionState.Active => "Session active",
        SessionState.Paused => "Paused",
        _ => "Idle",
    };

    /// <summary>Capture indicator text. "Cloud" because the default provider sends frames off-device.</summary>
    public string IndicatorText => SessionState == SessionState.Paused ? "Paused" : "Reading screen · Cloud";

    /// <summary>The indicator is shown whenever a session exists (Active or Paused).</summary>
    public bool IsIndicatorVisible => SessionState != SessionState.Idle;

    /// <summary>Label for the bubble's pause toggle.</summary>
    public string PauseLabel => SessionState == SessionState.Paused ? "Resume" : "Pause";

    private bool CanPause => SessionState == SessionState.Active;

    private bool CanResume => SessionState == SessionState.Paused;

    private bool CanTogglePause => SessionState != SessionState.Idle;

    private bool CanStop => SessionState != SessionState.Idle;

    private bool CanSend => !string.IsNullOrWhiteSpace(Input);

    partial void OnIsClickThroughChanged(bool value) => _settings.Update(s => s with { ClickThrough = value });

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var text = Input.Trim();
        if (_engine.Ask(text))
        {
            LastAsk = text;
            Reply = NotConnectedReply;
            Input = string.Empty;
        }
    }

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause() => _engine.Pause();

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume() => _engine.Resume();

    [RelayCommand(CanExecute = nameof(CanTogglePause))]
    private void TogglePause()
    {
        if (SessionState == SessionState.Paused)
        {
            _engine.Resume();
        }
        else
        {
            _engine.Pause();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => _engine.Stop();

    /// <summary>Hide collapses the pet to the tray; a running session is paused (plan section 3.2).</summary>
    [RelayCommand]
    private void HidePet()
    {
        _engine.Pause();
        IsBubbleOpen = false;
        IsPetVisible = false;
    }

    [RelayCommand]
    private void ShowPet() => IsPetVisible = true;

    [RelayCommand]
    private void ToggleBubble() => IsBubbleOpen = !IsBubbleOpen;

    [RelayCommand]
    private void CloseBubble() => IsBubbleOpen = false;

    [RelayCommand]
    private void ToggleClickThrough() => IsClickThrough = !IsClickThrough;

    /// <summary>Settings window arrives in M5; the command is permanently disabled until then.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenSettings))]
    private void OpenSettings()
    {
    }

    private static bool CanOpenSettings() => false;

    [RelayCommand]
    private void Quit() => QuitRequested?.Invoke(this, EventArgs.Empty);
}
