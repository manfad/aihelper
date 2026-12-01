using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using H.NotifyIcon;
using Pet.App.Animation;
using Pet.App.Behaviors;
using Pet.App.Chat;
using Pet.App.DebugScan;
using Pet.App.Guidance;
using Pet.App.Interop;
using Pet.App.Music;
using Pet.App.Pickers;
using Pet.App.Theming;
using Pet.App.Training;
using Pet.App.ViewModels;
using Pet.App.Views;
using Pet.App.Views.Settings;
using Pet.Common.Geometry;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Common.Themes;
using Pet.Engine;
using Pet.Engine.Targeting;
using Pet.Perception.Capture;
using Pet.Perception.Change;
using Pet.Perception.Desktop;
using Pet.Perception.Pipeline;
using Pet.Perception.Tracking;
using Pet.Perception.Uia;
using Pet.Privacy;
using Pet.Reasoning;

namespace Pet.App.Shell;

/// <summary>
/// Composes the shell surfaces (pet, chat bubble, capture indicator, debug overlay, guidance ring overlay, picker
/// overlays, tray icon), the guidance engine with its pet mover, observer, screen events (WinEvent tracker + change
/// detector) and session transcript, and the Win32 behaviours around one <see cref="ShellViewModel"/>, and keeps
/// visibility in sync with it. This is the only type that knows the full list of windows and sensors.
/// </summary>
internal sealed class PetShell : IDisposable
{
    private const double BubbleGapDips = 8;
    private const double IndicatorMarginDips = 8;
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ShellPanelSettle = TimeSpan.FromMilliseconds(250);

    private readonly ShellViewModel _vm;
    private readonly SettingsStore _settings;
    private readonly SwitchableVisionModel _provider;
    private readonly WindowTracker _tracker;
    private readonly ScreenEvents _screenEvents;
    private readonly PetWindow _pet;
    private readonly ChatBubbleWindow _bubble;
    private readonly CaptureIndicatorWindow _indicator;
    private readonly OverlayWindow _debugWindow;
    private readonly DebugOverlay _debugOverlay;
    private readonly PetPlacement _petPlacement;
    private readonly KeepPlaced _bubblePlacement;
    private readonly KeepPlaced _indicatorPlacement;
    private readonly SpriteStage _stage;
    private readonly SpritePlayer _sprite;
    private readonly ClickThrough _clickThrough;
    private readonly OverlayWindow _guidanceWindow;
    private readonly GuidanceOverlay _guidanceOverlay;
    private readonly TrainingShots _training;
    private readonly PetMover _mover;
    private readonly GuidanceEngine _engine;
    private readonly PetAnimationDirector _director;
    private readonly MusicPlayer _music;
    private readonly PetReactions _reactions;
    private readonly List<IDisposable> _behaviours = [];
    private CancellationTokenSource? _homeTrip;
    private FullscreenWatcher? _fullscreen;
    private readonly FocusEvents _focusEvents;
    private readonly AuditFile _auditFile;
    private readonly UiaScanner _scanner;
    private readonly GlobalHotkeys _hotkeys;
    private readonly ThemeController _themes;
    private SettingsWindow? _settingsWindow;
    private TaskbarIcon? _tray;
    private bool _providerStale;
    private PixelRect? _typingTarget;
    private string? _packName;
    private PackBehaviour _behaviour = PackBehaviour.Default;

    /// <summary>Builds the engine, the view model and every surface; nothing is shown until <see cref="Start"/>.</summary>
    /// <param name="settings">Persisted settings.</param>
    /// <param name="gate">The capture gate every read goes through.</param>
    /// <param name="reader">The perception pipeline.</param>
    /// <param name="scanner">The UI Automation scanner behind <paramref name="reader"/> (single-element lookups).</param>
    /// <param name="tracker">WinEvent tracker; started only while something needs it (see <see cref="SyncTracking"/>).</param>
    /// <param name="detector">Local change detector; the engine turns it on while it waits for the user.</param>
    /// <param name="capture">The screen capture (DXGI with GDI fallback); which backend runs goes into the transcript.</param>
    /// <param name="model">The model provider named in settings.</param>
    public PetShell(
        SettingsStore settings,
        CaptureGate gate,
        ScreenReader reader,
        UiaScanner scanner,
        WindowTracker tracker,
        ChangeDetector detector,
        FallbackScreenCapture capture,
        IVisionModel model)
    {
        _settings = settings;
        _tracker = tracker;

        // The theme first, so every window opens in it; afterwards it follows the settings (and Windows, if asked) live.
        _themes = new ThemeController(
            settings,
            new ThemeRegistry(ThemeRegistry.DefaultBuiltInFolder, ThemeRegistry.DefaultUserFolder, SpritePacks.Folders),
            new ThemeApplier(Application.Current.Resources));
        var themeProblem = _themes.ApplyFromSettings();
        _provider = new SwitchableVisionModel(model);
        _debugWindow = new OverlayWindow();
        _debugOverlay = new DebugOverlay(_debugWindow);
        var frames = new DebugFrameStore(DebugFrameStore.DefaultFolder);
        var transcript = new SessionTranscript(SessionTranscript.DefaultFolder, () => settings.Current.SaveDebugFrames);
        var audit = new AuditLog(AuditLog.DefaultPath);
        _auditFile = new AuditFile(audit);
        _music = new MusicPlayer(new YtDlp(YtDlp.DefaultPath), MusicPlayer.DefaultCacheFolder);
        var services = new ShellServices(
            new ScopePickers(CreatePickerOverlay, Dispatcher.CurrentDispatcher),
            new DebugScanService(gate, reader, settings, _debugOverlay, frames, OwnWindowRects),
            frames,
            transcript,
            new ConsentPrompt(settings, () => _provider),
            _auditFile,
            _music,
            new ChatService(() => _provider.Current, audit, ChatHistory.Load(ChatHistory.DefaultPath)));
        _screenEvents = new ScreenEvents(
            tracker,
            detector,
            () => _vm!.Scope,
            (process, title) => ExclusionList.From(settings.Current.Exclusions).Excludes(process, title));

        // The character: a sprite pack with the effects over it; the stage mirrors it to face where the pet faces.
        // The character named in settings replaces the placeholder in ApplyPetSettings below.
        _stage = new SpriteStage(new VectorPlaceholderSprite());
        _sprite = new SpritePlayer(_stage, TimeSpan.FromMilliseconds(40));
        _pet = new PetWindow { Sprite = _stage.View };
        _pet.FacingChanged += (_, _) => _stage.FacingLeft = _pet.FacingLeft;
        _petPlacement = new PetPlacement(_pet, settings);
        _clickThrough = new ClickThrough(_pet);
        _behaviours.Add(_clickThrough);
        _bubble = new ChatBubbleWindow();
        _guidanceWindow = new OverlayWindow();
        _guidanceOverlay = new GuidanceOverlay(_guidanceWindow);
        _mover = new PetMover(_pet, _clickThrough, BubbleSize, () => settings.Current, () => _stage.AnchorsFor(AnimationState.Pointing).Hand);
        _scanner = scanner;

        // The engine runs on this (UI) thread's context, so its events arrive where the view model lives.
        var observer = new ScreenObserver(reader, scanner, settings, () => _vm!.Scope, OwnWindowRects, () => _typingTarget);
        _training = new TrainingShots(observer, gate, _mover, _pet, _guidanceOverlay, () => settings.Current, () => _provider.ModelLabel, TrainingShots.DefaultFolder);
        var ui = new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher);
        _focusEvents = new FocusEvents(ui);
        var privacy = new PrivacySensor(tracker, _focusEvents, scanner, gate, () => ExclusionList.From(settings.Current.Exclusions));
        _engine = new GuidanceEngine(
            new GuidanceServices(
                // Debug recording outermost; nothing reaches the provider without consent; every upload is audited
                // right where it leaves, whichever provider is in use.
                new RecordingVisionModel(
                    new ConsentGatedVisionModel(new AuditingVisionModel(_provider, audit), () => settings.Current),
                    () => settings.Current.SaveDebugFrames,
                    frames),
                observer,
                new TargetResolver(),
                _mover,
                gate,
                _screenEvents,
                new TrainingTrace(transcript, _training),
                Privacy: privacy,
                Actions: new ActionsHost(settings, scanner, audit).Current),
            ui);
        var vm = new ShellViewModel(_engine, settings, gate, services);
        _vm = vm;
        _director = new PetAnimationDirector(_sprite, _engine, vm, () => _behaviour);
        _director.Chatted += (_, _) => PeekBubble();
        _themes.Notice += (_, message) => vm.ShowNotice(message);
        if (themeProblem is not null)
        {
            vm.ShowNotice(themeProblem);
        }

        _reactions = new PetReactions(_pet, _stage, _director, () => _behaviour);

        _pet.DataContext = vm;
        _pet.ContextMenu = PetMenu.Compose(vm, PetMenu.SessionItems(vm));
        _pet.SourceInitialized += (_, _) => _petPlacement.Restore();
        _pet.Clicked += (_, _) => vm.ToggleBubbleCommand.Execute(null);
        _pet.Dropped += (_, _) => OnPetDropped();

        _bubble.DataContext = vm;
        _bubblePlacement = new KeepPlaced(_bubble, PlaceBubble);
        _pet.LocationChanged += (_, _) => _bubblePlacement.Refresh();

        _indicator = new CaptureIndicatorWindow { DataContext = vm, ClickCommand = vm.PauseCommand };
        _indicatorPlacement = new KeepPlaced(_indicator, PlaceIndicator);

        // The pet's own windows: blacked out of every frame sent anywhere, and left out of screenshots and recordings when
        // the user asked for that (overlays, settings and consent windows register themselves).
        foreach (var window in Windows)
        {
            OwnWindows.Register(window);
        }

        // The debug overlay follows moved windows and drops closed or minimized ones without rescanning (seed of 5.4).
        tracker.WindowMoved += (_, e) => _debugOverlay.MoveWindow(e.Hwnd, e.Rect);
        tracker.WindowGone += (_, e) => _debugOverlay.RemoveWindow(e.Hwnd);
        tracker.WindowMinimized += (_, e) => _debugOverlay.RemoveWindow(e.Hwnd);
        _debugOverlay.Changed += (_, _) => Sync();
        vm.WatchingStopped += (_, _) =>
        {
            _debugOverlay.Clear();
            _guidanceOverlay.Clear();
        };
        vm.PropertyChanged += OnViewModelChanged;

        // The engine starts and stops its sensors; the hooks follow (they may also serve the debug tools).
        _screenEvents.ActiveChanged += (_, _) => Sync();

        // Guidance: the ring follows the engine's step (the bubble moves off it); the pet goes home when a session ends.
        _guidanceOverlay.Changed += (_, _) =>
        {
            Sync();
            _bubblePlacement.Refresh();
        };
        _engine.StepReady += (_, e) => ShowTarget(e.Target, withArrow: true);
        _engine.StepReady += (_, e) => _training.OnStepReady(e);
        _tracker.ForegroundChanged += (_, _) => _ = AvoidShellPanelsAsync();

        // An offered action needs a decision on the card: show the bubble (without taking focus from the user's app).
        _engine.ActionProposed += (_, _) => PeekBubble();

        // Redaction keeps the edit box of a "type" step readable, so the step can be checked.
        _engine.StepReady += (_, e) => _typingTarget = e.Step.Action == StepAction.Type ? e.Target : null;
        _engine.StateChanged += (_, e) =>
        {
            if (e.Current == SessionState.Idle)
            {
                _typingTarget = null;
            }
        };
        _engine.StateChanged += (_, e) => OnSessionStateChanged(e.Previous, e.Current);

        // The transcript says which capture backend served the session, and when it changed (DXGI lost → GDI).
        _engine.StateChanged += (_, e) =>
        {
            if (e.Previous == SessionState.Idle && e.Current != SessionState.Idle)
            {
                transcript.Record("capture", new { backend = capture.Backend ?? "starts with the first observation" });
            }
        };
        capture.BackendChanged += (_, e) => _pet.Dispatcher.BeginInvoke(() => transcript.Record("capture", new { backend = e.Backend, reason = e.Reason }));

        // Nothing the capture holds (a duplication keeps the last desktop image) outlives a session or a debug scan: once
        // the gate is closed and no session runs (Idle, Paused, Hidden), the backend is released; it restarts on demand.
        void ReleaseWhenIdle()
        {
            if (!gate.IsOpen && !_engine.State.IsRunning())
            {
                capture.Release();
            }
        }

        gate.Changed += (_, _) => ReleaseWhenIdle();
        _engine.StateChanged += (_, _) => ReleaseWhenIdle();

        // A provider change in Settings applies to the next session: built again once no session exists.
        settings.Changed += OnSettingsChanged;
        vm.SettingsRequested += (_, section) => OpenSettings(section);
        _engine.StateChanged += (_, e) =>
        {
            if (e.Current == SessionState.Idle)
            {
                ApplyProviderWhenIdle();
            }
        };

        // Global hotkeys (plan section 3.2): the one place that maps each hotkey to what it does.
        _hotkeys = new GlobalHotkeys(settings,
        [
            (new HotkeyAction("Show / hide the pet and focus the input", h => h.ShowHide, (h, c) => h with { ShowHide = c }), ToggleShowAndFocus),
            (new HotkeyAction("Pause / resume", h => h.PauseResume, (h, c) => h with { PauseResume = c }), () => Run(vm.TogglePauseCommand)),
            (new HotkeyAction("Stop the session", h => h.Stop, (h, c) => h with { Stop = c }), () => Run(vm.StopCommand)),
            (new HotkeyAction("Scan now (debug)", h => h.Scan, (h, c) => h with { Scan = c }), () => Run(vm.ScanNowCommand)),
        ]);

        ApplyPetSettings(settings.Current);
        ApplyScanLimits(settings.Current);
    }

    /// <summary>The view model shared by every surface.</summary>
    public ShellViewModel ViewModel => _vm;

    /// <summary>The pet's own surfaces that can show content; <see cref="OwnWindows"/> blacks them out of frames.</summary>
    private IEnumerable<Window> Windows => [_pet, _bubble, _indicator];

    /// <summary>Shows the pet, starts animation and behaviours, and creates the tray icon.</summary>
    public void Start()
    {
        _pet.Show();
        _bubble.Owner = _pet;
        _sprite.Start();

        _behaviours.Add(new TopmostGuard(WatchInterval, _pet, _bubble, _indicator));
        _fullscreen = new FullscreenWatcher(_pet, WatchInterval);
        _fullscreen.Changed += (_, _) => Sync();
        _behaviours.Add(_fullscreen);

        _tray = CreateTray();

        // The tray glyph is drawn in code, so it is redrawn when the theme changes.
        _themes.Applier.Applied += (_, _) =>
        {
            if (_tray is { } tray)
            {
                tray.IconSource = TrayGlyph();
            }
        };
        Sync();
        _ = _vm.RunFirstRunAsync();
    }

    /// <summary>
    /// Quitting, when the pet is on screen: it says goodbye in the bubble for a moment, then hops, sinks into the floor
    /// and fades with a heart while the bubble fades too; the caller exits once that is over. Hidden, it returns at once.
    /// </summary>
    public async Task SayGoodbyeAsync()
    {
        if (!_pet.IsVisible)
        {
            return;
        }

        var showFor = _director.Goodbye(SpriteStage.DepartLength);
        PeekBubble();
        await Task.Delay(showFor);

        _stage.Depart();
        _stage.Effects.Heart();
        _bubble.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, SpriteStage.DepartLength));
        await Task.Delay(SpriteStage.DepartLength + TimeSpan.FromMilliseconds(80));
    }

    /// <summary>Brings the pet back (second launch).</summary>
    public void ShowPet() => _vm.ShowPetCommand.Execute(null);

    /// <inheritdoc />
    public void Dispose()
    {
        _vm.PropertyChanged -= OnViewModelChanged;
        _settings.Changed -= OnSettingsChanged;
        _themes.Dispose();
        _hotkeys.Dispose();
        _screenEvents.Stop();
        _focusEvents.Dispose();
        _tracker.Stop();
        _sprite.Dispose();
        _music.Dispose();
        foreach (var behaviour in _behaviours)
        {
            behaviour.Dispose();
        }

        _tray?.Dispose();
        _homeTrip?.Cancel();
        _homeTrip?.Dispose();
        _settingsWindow?.Close();
        _guidanceWindow.Close();
        _debugWindow.Close();
        _bubble.Close();
        _indicator.Close();
        _pet.Close();
    }

    /// <summary>The tray icon's "P" glyph in the theme's accent (text in its on-accent colour).</summary>
    private static GeneratedIconSource TrayGlyph() => new()
    {
        Text = "P",
        Foreground = ThemeResources.Brush(ThemeKeys.OnAccent),
        Background = ThemeResources.Brush(ThemeKeys.Accent),
        FontWeight = FontWeights.Bold,
    };

    private TaskbarIcon CreateTray()
    {
        var items = new List<Control> { PetMenu.Item("Show pet", _vm.ShowPetCommand), new Separator() };
        items.AddRange(PetMenu.SessionItems(_vm));
        var tray = new TaskbarIcon
        {
            ToolTipText = "aihelper",
            IconSource = TrayGlyph(),
            ContextMenu = PetMenu.Compose(_vm, items),
            LeftClickCommand = _vm.ShowPetCommand,
            NoLeftClickDelay = true,
        };
        // Efficiency Mode would throttle the sprite and behaviour timers, so keep it off.
        tray.ForceCreate(enablesEfficiencyMode: false);
        return tray;
    }

    /// <summary>
    /// Shows the character named in settings with its options, live; one that cannot be loaded shows the placeholder and
    /// says why. Reactions and chatter read the options as they happen; the pack is loaded again only when its name or an
    /// option it draws with (blink rate, variant interval, pointing hand) changes.
    /// </summary>
    private void ApplySpritePack(PetSettings settings)
    {
        var name = settings.SpritePack;
        var previous = _behaviour;
        _behaviour = SpritePacks.BehaviourFor(name, settings);
        var drawnTheSame = (previous.BlinkRate, previous.VariantSeconds, previous.PointingHand) == (_behaviour.BlinkRate, _behaviour.VariantSeconds, _behaviour.PointingHand);
        if (string.Equals(name, _packName, StringComparison.OrdinalIgnoreCase) && _packName is not null && drawnTheSame)
        {
            return;
        }

        _packName = name;
        var load = SpritePacks.Load(name, behaviour: _behaviour);
        _stage.Source = load.Source;
        _sprite.Refresh();
        if (load.Problem is { } problem)
        {
            _vm.ShowNotice(problem);
        }
    }

    /// <summary>A fresh interactive overlay for one pick; the picker closes it when done.</summary>
    private static OverlayWindow CreatePickerOverlay() => new(interactive: true);

    private static IReadOnlyCollection<PixelRect> OwnWindowRects() => OwnWindows.VisibleRects();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e) => Sync();

    /// <summary>Opens the settings window, or brings the open one forward, at <paramref name="section"/> when one is named.</summary>
    private void OpenSettings(string? section)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(new SettingsContext(_settings, _vm, _auditFile, _hotkeys) { Themes = _themes });
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        if (section is not null)
        {
            _settingsWindow.ShowSection(section);
        }

        _settingsWindow.Activate();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        // Cheap changes apply at once; the provider and the scan limits wait for the next session.
        ApplyPetSettings(e.Current);
        if (VisionModelRegistry.ProviderSettingsChanged(e.Previous, e.Current) || e.Previous.Scan != e.Current.Scan)
        {
            _providerStale = true;
            ApplyProviderWhenIdle();
        }
    }

    /// <summary>Character (with its options), size, always-on-top and hiding from screenshots, live. (Speed and preferred side are read by the mover on every trip.)</summary>
    private void ApplyPetSettings(PetSettings settings)
    {
        ApplySpritePack(settings);
        _pet.Edge = PetMetrics.EdgeDips(settings.PetSize);
        _pet.Topmost = settings.AlwaysOnTop;
        _bubble.Topmost = settings.AlwaysOnTop;
        OwnWindows.SetHiddenFromCapture(settings.HidePetFromCapture);
        _bubblePlacement.Refresh();
    }

    private void ApplyScanLimits(PetSettings settings) => _scanner.Limits = _scanner.Limits with
    {
        DeepDepth = settings.Scan.DeepDepth,
        DeepElementCap = settings.Scan.DeepElementCap,
        ShallowDepth = settings.Scan.ShallowDepth,
        ShallowElementCap = settings.Scan.ShallowElementCap,
    };

    /// <summary>Shows the bubble without taking focus from the user's app (a line the pet says on its own).</summary>
    private void PeekBubble()
    {
        if (!_pet.IsVisible)
        {
            return;
        }

        if (!_bubble.IsVisible)
        {
            _bubble.Peek();
        }

        // Already visible, so Sync leaves it as it is instead of opening it with focus.
        _vm.IsBubbleOpen = true;
    }

    /// <summary>Shows the pet and puts the caret in the bubble's input; when it is already up and focused, hides it.</summary>
    private void ToggleShowAndFocus()
    {
        if (_vm.IsPetVisible && _bubble.IsVisible && _bubble.IsActive)
        {
            _vm.HidePetCommand.Execute(null);
            return;
        }

        _vm.ShowPetCommand.Execute(null);
        _vm.IsBubbleOpen = true;
        if (_bubble.IsVisible)
        {
            _bubble.Open();
        }
    }

    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>
    /// Builds the provider again from settings once no session exists (never mid-session), then asks consent if the new
    /// destination needs it (a switch to a cloud provider or a new endpoint).
    /// </summary>
    private void ApplyProviderWhenIdle()
    {
        if (!_providerStale || _engine.State != SessionState.Idle)
        {
            return;
        }

        _providerStale = false;
        ApplyScanLimits(_settings.Current);
        _provider.Use(VisionModelRegistry.Create(_settings.Current));
        _ = _vm.ConfirmProviderAsync();
    }

    /// <summary>Applies view-model and full-screen state to every window.</summary>
    private void Sync()
    {
        // A full-screen app hides the pet and bubble but never the capture indicator (privacy promise).
        var petWanted = _vm.IsPetVisible && _fullscreen?.IsFullscreen != true;
        SetVisible(_pet, petWanted);

        var bubbleWanted = _vm.IsBubbleOpen && petWanted;
        if (bubbleWanted && !_bubble.IsVisible)
        {
            _bubble.Open();
        }
        else if (!bubbleWanted && _bubble.IsVisible)
        {
            _bubble.Hide();
        }

        SetVisible(_indicator, _vm.IsIndicatorVisible);
        SetVisible(_debugWindow, _vm.IsDebugOverlayOn && _debugOverlay.HasResult);
        SetVisible(_guidanceWindow, _guidanceOverlay.HasContent);
        _clickThrough.Enabled = _vm.IsClickThrough;
        SyncTracking();
    }

    /// <summary>
    /// WinEvent hooks exist only while something needs them: the engine's screen events (a running session), a debug
    /// scan (including its delay, so menus opened meanwhile count as recent), or a visible debug overlay that follows
    /// windows. Pause, Stop and Hide end all three, which removes the hooks; the change detector stops with the engine's
    /// screen events in the same call.
    /// </summary>
    private void SyncTracking()
    {
        var wanted = _screenEvents.IsStarted || _vm.IsScanning || _debugWindow.IsVisible;
        if (wanted && !_tracker.IsRunning)
        {
            _tracker.Start();
        }
        else if (!wanted && _tracker.IsRunning)
        {
            _tracker.Stop();
        }
    }

    private static void SetVisible(Window window, bool visible)
    {
        if (visible && !window.IsVisible)
        {
            window.Show();
        }
        else if (!visible && window.IsVisible)
        {
            window.Hide();
        }
    }

    /// <summary>Rings the step's target (with the arrow from the pet's hand unless the user moved the pet away).</summary>
    private void ShowTarget(PixelRect? target, bool withArrow)
    {
        if (target is not { } rect)
        {
            _guidanceOverlay.Clear();
            return;
        }

        var dpi = NativeWindow.MonitorAt(ScreenGeometry.Centre(rect)).Dpi;
        _guidanceOverlay.Show(rect, withArrow ? _mover.HandAnchor() : null, dpi);
        _bubblePlacement.Refresh();
    }

    /// <summary>
    /// Start, Search and the other shell panels open and close as foreground changes, and they are drawn above the pet:
    /// during a step the pet moves off an open panel (or back beside the target once it closes) and the arrow follows.
    /// A pet the user dropped elsewhere (no arrow) stays where it was put.
    /// </summary>
    private async Task AvoidShellPanelsAsync()
    {
        if (!_engine.State.ShowsStep() || !_guidanceOverlay.HasArrow)
        {
            return;
        }

        // The panel's frame settles during its opening animation.
        await Task.Delay(ShellPanelSettle);
        if (_engine.State.ShowsStep() && _guidanceOverlay.HasArrow && _guidanceOverlay.Target is { } target
            && await _mover.RefreshAsync(CancellationToken.None))
        {
            ShowTarget(target, withArrow: true);
        }
    }

    /// <summary>Dropping the pet remembers the spot; during a step it also drops the pointing pose (the ring stays).</summary>
    private void OnPetDropped()
    {
        _petPlacement.Commit();
        if (_engine.State.ShowsStep() && _guidanceOverlay.Target is { } target)
        {
            _director.CancelPointing();
            ShowTarget(target, withArrow: false);
        }
    }

    private void OnSessionStateChanged(SessionState previous, SessionState current)
    {
        // The ring stays while the user works on the step, while the pet checks it, and while it offers or runs its action.
        if (!current.ShowsStep())
        {
            _guidanceOverlay.Clear();
        }

        _homeTrip?.Cancel();
        _homeTrip?.Dispose();
        _homeTrip = null;
        if (current == SessionState.Idle && previous != SessionState.Idle)
        {
            _training.End();

            // The session is over: glide back to the resting spot at full size.
            _pet.IsMini = false;
            _homeTrip = new CancellationTokenSource();
            _ = ReturnHomeAsync(_homeTrip.Token);
        }
    }

    private async Task ReturnHomeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _mover.ReturnHomeAsync(_petPlacement.Home(), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // A new session started; it moves the pet itself.
        }
    }

    /// <summary>The bubble's size in physical pixels for the placement solver (its nominal size while hidden).</summary>
    private PixelSize BubbleSize()
    {
        var hwnd = NativeWindow.HandleOf(_bubble);
        var dpi = hwnd != 0 ? NativeWindow.DpiOf(hwnd) : NativeWindow.PrimaryMonitor().Dpi;
        var height = _bubble.IsVisible && _bubble.ActualHeight > 0 ? _bubble.ActualHeight : 260;
        return ScreenGeometry.ToPixels(_bubble.Width, height, dpi);
    }

    private PixelPoint PlaceBubble(PixelSize size)
    {
        var petHwnd = NativeWindow.HandleOf(_pet);
        var monitor = NativeWindow.MonitorOf(petHwnd);
        var gap = ScreenGeometry.ToPixels(BubbleGapDips, monitor.Dpi);
        // During a step the bubble takes a side of the pet that leaves the ringed target (and its glow) visible.
        var ring = _guidanceOverlay.Target is { } target ? ScreenGeometry.Inflate(target, gap * 2) : (PixelRect?)null;
        if (ring is { } clear)
        {
            // A target inside an open Start / Search panel: the panel is drawn above the bubble, so keep the whole panel clear.
            foreach (var panel in ShellPanels.Open().Where(p => p.Intersects(clear)))
            {
                clear = PixelRect.FromEdges(Math.Min(clear.Left, panel.Left), Math.Min(clear.Top, panel.Top), Math.Max(clear.Right, panel.Right), Math.Max(clear.Bottom, panel.Bottom));
            }

            ring = clear;
        }

        return ScreenGeometry.PlaceBeside(NativeWindow.GetRect(petHwnd), size, monitor.WorkArea, gap, ring);
    }

    private PixelPoint PlaceIndicator(PixelSize size)
    {
        var monitor = NativeWindow.PrimaryMonitor();
        return ScreenGeometry.TopCentre(size, monitor.WorkArea, ScreenGeometry.ToPixels(IndicatorMarginDips, monitor.Dpi));
    }
}
