using System.Windows;
using System.Windows.Threading;
using Pet.App.Shell;
using Pet.Common.Settings;
using Pet.Perception.Capture;
using Pet.Perception.Pipeline;
using Pet.Perception.Tracking;
using Pet.Perception.Uia;
using Pet.Privacy;
using Pet.Reasoning;

namespace Pet.App;

/// <summary>
/// Composition root: claims the single instance, builds settings, capture gate, perception pipeline and the model
/// provider named in settings, then hands them to the shell (which builds the engine and the view model around its
/// windows).
/// </summary>
public partial class App : Application
{
    private SingleInstance? _instance;
    private PetShell? _shell;
    private UiaScanner? _scanner;
    private WindowTracker? _tracker;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            // The running pet has been asked to show itself.
            Shutdown();
            return;
        }

        var settings = new SettingsStore(SettingsStore.DefaultPath);
        settings.Load();

        // The engine opens the gate while it may capture (Planning, Locating); Pause / Stop / Hide close it at once.
        var gate = new CaptureGate();

        _scanner = new UiaScanner();
        _tracker = new WindowTracker(new DispatcherSynchronizationContext(Dispatcher));
        var reader = new ScreenReader(new ScreenModelBuilder(_scanner, _tracker, _scanner.Limits), new GdiScreenCapture());
        var model = VisionModelRegistry.Create(settings.Current);

        _shell = new PetShell(settings, gate, reader, _scanner, _tracker, model);
        _shell.ViewModel.QuitRequested += (_, _) => Shutdown();
        _shell.Start();
        _instance.ListenForShowRequests(Dispatcher, _shell.ShowPet);
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _tracker?.Dispose();
        _scanner?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
