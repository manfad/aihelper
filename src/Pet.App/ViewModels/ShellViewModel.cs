using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Privacy;

namespace Pet.App.ViewModels;

/// <summary>
/// State and commands shared by every shell surface (pet menu, tray menu, chat bubble, capture indicator).
/// Mirrors the engine's session state and the capture gate, and holds the shell's own toggles; it never touches
/// windows. Use it on the UI thread only (the engine raises its events there).
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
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
    [NotifyPropertyChangedFor(nameof(Heading))]
    private string _lastAsk = string.Empty;

    /// <summary>The step card's body (the pet's greeting arrives from the animation director at start).</summary>
    [ObservableProperty]
    private string _reply = string.Empty;

    /// <summary>Creates the view model.</summary>
    /// <param name="engine">The guidance engine.</param>
    /// <param name="settings">Persisted settings.</param>
    /// <param name="gate">The capture gate (drives the indicator; closed by Pause, Stop and Hide).</param>
    /// <param name="services">Shell-provided services: scope pickers, debug scan, debug frames, music, chat.</param>
    public ShellViewModel(GuidanceEngine engine, SettingsStore settings, CaptureGate gate, ShellServices services)
    {
        _engine = engine;
        _settings = settings;
        _gate = gate;
        _scopePicker = services.ScopePicker;
        _debugScan = services.DebugScan;
        _debugFrames = services.DebugFrames;
        _sessions = services.Sessions;
        _consent = services.Consent;
        _audit = services.Audit;
        _sessionState = engine.State;
        _isClickThrough = settings.Current.ClickThrough;
        _saveDebugFrames = settings.Current.SaveDebugFrames;
        _isDebugOverlayOn = settings.Current.ShowDebugOverlay;

        // The settings window writes settings directly; the toggles shown in menus follow.
        settings.Changed += (_, e) =>
        {
            IsClickThrough = e.Current.ClickThrough;
            SaveDebugFrames = e.Current.SaveDebugFrames;
            IsDebugOverlayOn = e.Current.ShowDebugOverlay;
            OnPropertyChanged(nameof(IndicatorText));
        };
        engine.StateChanged += (_, e) => SessionState = e.Current;
        gate.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(IndicatorText));
            OnPropertyChanged(nameof(IsIndicatorVisible));
        };
        AttachGuidance();
        AttachMusic(services.Music);
        AttachChat(services.Chat);
        SyncChatCard();
    }

    /// <summary>Raised when the user chooses Quit.</summary>
    public event EventHandler? QuitRequested;

    /// <summary>
    /// Raised when the user asks for the settings window (menu, tray, <c>/settings</c>, the "Open Settings" chip). The
    /// argument names the section to show ("Actions"), or is null for whatever the window shows.
    /// </summary>
    public event EventHandler<string?>? SettingsRequested;

    /// <summary>
    /// Raised when the user stops the pet from watching (Pause, Stop, Hide): capture is already revoked, and the shell
    /// should drop anything it shows about the screen.
    /// </summary>
    public event EventHandler? WatchingStopped;

    /// <summary>Human-readable session state for the step card.</summary>
    public string StateLabel => SessionState switch
    {
        _ when IsScanning => "Debug scan",
        SessionState.Idle when IsChatting => "Thinking…",
        SessionState.Planning => "Thinking…",
        SessionState.Locating => "Finding it…",
        SessionState.Moving => "On my way",
        SessionState.Waiting => "Your turn",
        SessionState.Verifying => "Checking…",
        SessionState.Clarifying => "Question",
        SessionState.Confused => "Hmm…",
        SessionState.Paused => "Paused",
        SessionState.Proposing => "Your call",
        SessionState.Acting => "Running…",
        _ => "Idle",
    };

    /// <summary>
    /// Capture indicator text, from the gate: "Reading screen · Cloud (Anthropic)" while the engine may send frames to the
    /// provider (Planning, Locating, Verifying) or "· Local (debug scan)" for a scan; "Watching · Local" while it waits for
    /// the user with only local sensors (hooks and the change detector's samples, which never leave the device);
    /// "Paused"; and "Not reading · …" between those (moving, asking, confused).
    /// </summary>
    public string IndicatorText => _gate.IsOpen
        ? _gate.Destination == GuidanceEngine.WatchDestination ? "Watching · Local" : $"Reading screen · {_gate.Destination ?? "…"}"
        : SessionState == SessionState.Paused
            ? "Paused"
            : $"Not reading · {_engine.Destination}";

    /// <summary>Shown whenever a session exists (running or paused) or a one-shot scan holds the gate open.</summary>
    public bool IsIndicatorVisible => SessionState.IsSessionLive() || _gate.IsOneShotRunning;

    /// <summary>Label for the bubble's pause toggle.</summary>
    public string PauseLabel => SessionState == SessionState.Paused ? "Resume" : "Pause";

    private bool CanPause => SessionState.IsRunning() || IsScanning;

    private bool CanResume => SessionState == SessionState.Paused;

    private bool CanTogglePause => SessionState.IsSessionLive() || IsScanning;

    private bool CanStop => SessionState.IsSessionLive() || IsScanning;

    private bool CanSend => !string.IsNullOrWhiteSpace(Input);

    partial void OnIsClickThroughChanged(bool value) => _settings.Update(s => s with { ClickThrough = value });

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var text = Input.Trim();
        if (text.Equals("/settings", StringComparison.OrdinalIgnoreCase))
        {
            Input = string.Empty;
            OpenSettings();
            return;
        }

        if (text.Equals("/privacy", StringComparison.OrdinalIgnoreCase))
        {
            // The same text as Pet.ScanCli --privacy.
            Input = string.Empty;
            LastAsk = text;
            Reply = Pet.Privacy.PrivacyReport.Describe(_settings.Current, _engine.Model, _audit.Count);
            return;
        }

        if (TryMusicCommand(text))
        {
            Input = string.Empty;
            return;
        }

        if (TryParseScanCommand(text, out var delay))
        {
            LastAsk = text;
            Input = string.Empty;
            _ = RunScanAsync(delay);
            return;
        }

        if (Submit(text))
        {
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

    /// <summary>Opens (or brings forward) the settings window.</summary>
    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, null);

    /// <summary>Opens (or brings forward) the settings window at the section titled <paramref name="section"/>.</summary>
    private void OpenSettingsAt(string section) => SettingsRequested?.Invoke(this, section);

    [RelayCommand]
    private void Quit() => QuitRequested?.Invoke(this, EventArgs.Empty);

    private void StopWatching()
    {
        _gate.CloseAll();
        WatchingStopped?.Invoke(this, EventArgs.Empty);
    }
}
