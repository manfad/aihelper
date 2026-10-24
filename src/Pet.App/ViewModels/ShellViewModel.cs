using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Privacy;

namespace Pet.App.ViewModels;

/// <summary>
/// State and commands shared by every shell surface (pet menu, tray menu, chat bubble, capture indicator).
/// Mirrors the engine's session state and the capture gate, and holds the shell's own toggles; it never touches
/// windows. Use it on the UI thread only.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    /// <summary>Reply shown until a model is connected.</summary>
    public const string NotConnectedReply = "I'm not connected to a model yet. (M2)";

    private readonly GuidanceEngine _engine;
    private readonly SettingsStore _settings;
    private readonly CaptureGate _gate;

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

    /// <summary>Creates the view model.</summary>
    /// <param name="engine">The guidance engine.</param>
    /// <param name="settings">Persisted settings.</param>
    /// <param name="gate">The capture gate (drives the indicator; closed by Pause, Stop and Hide).</param>
    /// <param name="services">Shell-provided services: scope pickers, debug scan, debug frames.</param>
    public ShellViewModel(GuidanceEngine engine, SettingsStore settings, CaptureGate gate, ShellServices services)
    {
        _engine = engine;
        _settings = settings;
        _gate = gate;
        _scopePicker = services.ScopePicker;
        _debugScan = services.DebugScan;
        _debugFrames = services.DebugFrames;
        _sessionState = engine.State;
        _isClickThrough = settings.Current.ClickThrough;
        _saveDebugFrames = settings.Current.SaveDebugFrames;
        engine.StateChanged += (_, e) => SessionState = e.Current;
        gate.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(IndicatorText));
            OnPropertyChanged(nameof(IsIndicatorVisible));
        };
    }

    /// <summary>Raised when the user chooses Quit.</summary>
    public event EventHandler? QuitRequested;

    /// <summary>
    /// Raised when the user stops the pet from watching (Pause, Stop, Hide): capture is already revoked, and the shell
    /// should drop anything it shows about the screen.
    /// </summary>
    public event EventHandler? WatchingStopped;

    /// <summary>Human-readable session state for the step card.</summary>
    public string StateLabel => SessionState switch
    {
        _ when IsScanning => "Debug scan",
        SessionState.Active => "Session active",
        SessionState.Paused => "Paused",
        _ => "Idle",
    };

    /// <summary>
    /// Capture indicator text. Who reads the screen comes from the capture gate (the pipeline that holds it open),
    /// for example "Local (debug scan)"; M2 supplies the model provider for sessions.
    /// </summary>
    public string IndicatorText => SessionState == SessionState.Paused && !_gate.IsOneShotRunning
        ? "Paused"
        : $"Reading screen · {_gate.Destination ?? "…"}";

    /// <summary>Shown whenever a session exists (Active or Paused) or a one-shot scan holds the gate open.</summary>
    public bool IsIndicatorVisible => SessionState != SessionState.Idle || _gate.IsOneShotRunning;

    /// <summary>Label for the bubble's pause toggle.</summary>
    public string PauseLabel => SessionState == SessionState.Paused ? "Resume" : "Pause";

    private bool CanPause => SessionState == SessionState.Active || IsScanning;

    private bool CanResume => SessionState == SessionState.Paused;

    private bool CanTogglePause => SessionState != SessionState.Idle || IsScanning;

    private bool CanStop => SessionState != SessionState.Idle || IsScanning;

    private bool CanSend => !string.IsNullOrWhiteSpace(Input);

    partial void OnIsClickThroughChanged(bool value) => _settings.Update(s => s with { ClickThrough = value });

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var text = Input.Trim();
        if (TryParseScanCommand(text, out var delay))
        {
            LastAsk = text;
            Input = string.Empty;
            _ = RunScanAsync(delay);
            return;
        }

        if (_engine.Ask(text))
        {
            LastAsk = text;
            Reply = NotConnectedReply;
            Input = string.Empty;
        }
    }

    /// <summary>Pause revokes capture at once (including a running scan), then pauses the session.</summary>
    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause()
    {
        StopWatching();
        _engine.Pause();
    }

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
            Pause();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        StopWatching();
        _engine.Stop();
    }

    /// <summary>Hide collapses the pet to the tray; capture stops and a running session is paused (plan section 3.2).</summary>
    [RelayCommand]
    private void HidePet()
    {
        StopWatching();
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

    private void StopWatching()
    {
        _gate.CloseAll();
        WatchingStopped?.Invoke(this, EventArgs.Empty);
    }
}
