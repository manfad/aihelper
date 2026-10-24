using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using H.NotifyIcon;
using Pet.App.Animation;
using Pet.App.Behaviors;
using Pet.App.Interop;
using Pet.App.Pickers;
using Pet.App.ViewModels;
using Pet.App.Views;
using Pet.Common.Geometry;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App.Shell;

/// <summary>
/// Composes the shell surfaces (pet, chat bubble, capture indicator, tray icon) and their Win32 behaviours
/// around one <see cref="ShellViewModel"/>, and keeps visibility in sync with it. This is the only type that
/// knows the full list of windows.
/// </summary>
internal sealed class PetShell : IDisposable
{
    private const double BubbleGapDips = 8;
    private const double IndicatorMarginDips = 8;
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1.5);

    private readonly ShellViewModel _vm;
    private readonly PetWindow _pet;
    private readonly ChatBubbleWindow _bubble;
    private readonly CaptureIndicatorWindow _indicator;
    private readonly PetPlacement _petPlacement;
    private readonly KeepPlaced _bubblePlacement;
    private readonly KeepPlaced _indicatorPlacement;
    private readonly SpritePlayer _sprite;
    private readonly ClickThrough _clickThrough;
    private readonly List<IDisposable> _behaviours = [];
    private FullscreenWatcher? _fullscreen;
    private TaskbarIcon? _tray;

    /// <summary>Builds the view model and every surface; nothing is shown until <see cref="Start"/>.</summary>
    public PetShell(GuidanceEngine engine, SettingsStore settings)
    {
        var pickers = new ScopePickers(CreatePickerOverlay, Dispatcher.CurrentDispatcher);
        var vm = new ShellViewModel(engine, settings, pickers);
        _vm = vm;

        var sprite = new VectorPlaceholderSprite();
        _sprite = new SpritePlayer(sprite, TimeSpan.FromMilliseconds(66));
        _ = new PetAnimationDirector(_sprite, engine, vm);

        _pet = new PetWindow { DataContext = vm, Sprite = sprite.View };
        _pet.ContextMenu = PetMenu.Compose(vm, PetMenu.SessionItems(vm));
        _petPlacement = new PetPlacement(_pet, settings);
        _pet.SourceInitialized += (_, _) => _petPlacement.Restore();
        _pet.Clicked += (_, _) => vm.ToggleBubbleCommand.Execute(null);
        _pet.Dropped += (_, _) => _petPlacement.Commit();
        _clickThrough = new ClickThrough(_pet);
        _behaviours.Add(_clickThrough);

        _bubble = new ChatBubbleWindow { DataContext = vm };
        _bubblePlacement = new KeepPlaced(_bubble, PlaceBubble);
        _pet.LocationChanged += (_, _) => _bubblePlacement.Refresh();

        _indicator = new CaptureIndicatorWindow { DataContext = vm, ClickCommand = vm.PauseCommand };
        _indicatorPlacement = new KeepPlaced(_indicator, PlaceIndicator);

        // Future screenshots (M1) must never contain the pet's own windows.
        foreach (var window in Windows)
        {
            window.SourceInitialized += (_, _) => NativeWindow.ExcludeFromCapture(NativeWindow.HandleOf(window));
        }

        vm.PropertyChanged += OnViewModelChanged;
    }

    /// <summary>The view model shared by every surface.</summary>
    public ShellViewModel ViewModel => _vm;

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
        Sync();
    }

    /// <summary>Brings the pet back (second launch).</summary>
    public void ShowPet() => _vm.ShowPetCommand.Execute(null);

    /// <inheritdoc />
    public void Dispose()
    {
        _vm.PropertyChanged -= OnViewModelChanged;
        _sprite.Dispose();
        foreach (var behaviour in _behaviours)
        {
            behaviour.Dispose();
        }

        _tray?.Dispose();
        _bubble.Close();
        _indicator.Close();
        _pet.Close();
    }

    private TaskbarIcon CreateTray()
    {
        var items = new List<Control> { PetMenu.Item("Show pet", _vm.ShowPetCommand), new Separator() };
        items.AddRange(PetMenu.SessionItems(_vm));
        var tray = new TaskbarIcon
        {
            ToolTipText = "aihelper",
            IconSource = new GeneratedIconSource
            {
                Text = "P",
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(0x6D, 0x5B, 0xD0)),
                FontWeight = FontWeights.Bold,
            },
            ContextMenu = PetMenu.Compose(_vm, items),
            LeftClickCommand = _vm.ShowPetCommand,
            NoLeftClickDelay = true,
        };
        // Efficiency Mode would throttle the sprite and behaviour timers, so keep it off.
        tray.ForceCreate(enablesEfficiencyMode: false);
        return tray;
    }

    /// <summary>A fresh interactive overlay for one pick; the picker closes it when done.</summary>
    private static OverlayWindow CreatePickerOverlay() => new(interactive: true);

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e) => Sync();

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
        _clickThrough.Enabled = _vm.IsClickThrough;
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

    private PixelPoint PlaceBubble(PixelSize size)
    {
        var petHwnd = NativeWindow.HandleOf(_pet);
        var monitor = NativeWindow.MonitorOf(petHwnd);
        var gap = ScreenGeometry.ToPixels(BubbleGapDips, monitor.Dpi);
        return ScreenGeometry.PlaceBeside(NativeWindow.GetRect(petHwnd), size, monitor.WorkArea, gap);
    }

    private PixelPoint PlaceIndicator(PixelSize size)
    {
        var monitor = NativeWindow.PrimaryMonitor();
        return ScreenGeometry.TopCentre(size, monitor.WorkArea, ScreenGeometry.ToPixels(IndicatorMarginDips, monitor.Dpi));
    }
}
