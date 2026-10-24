using System.Windows;
using System.Windows.Threading;
using Pet.App.Diagnostics;
using Pet.App.Shell;
using Pet.Common.Settings;
using Pet.Perception.Capture;
using Pet.Perception.Change;
using Pet.Perception.Ocr;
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
    private ChangeDetector? _detector;
    private FallbackScreenCapture? _capture;
    private bool _quitting;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Diagnostics: unhandled exceptions are logged before WPF's default handling takes over.
        DispatcherUnhandledException += (_, ex) => AppLog.Write("dispatcher", ex.Exception.ToString());
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => AppLog.Write("appdomain", ex.ExceptionObject.ToString() ?? "unknown");
        TaskScheduler.UnobservedTaskException += (_, ex) => AppLog.Write("task", ex.Exception.ToString());
        AppLog.Write("app", $"startup pid={Environment.ProcessId} version={typeof(App).Assembly.GetName().Version}");

        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            // The running pet has been asked to show itself.
            Shutdown();
            return;
        }

        var settings = new SettingsStore(SettingsStore.DefaultPath);
        settings.Load();

        // Once: a config still on the former default model (Opus) moves to the new default (Sonnet), noted in Settings.
        settings.Update(AnthropicModels.MigrateDefault);

        // The engine opens the gate for the model in Planning, Locating and Verifying and for local sampling in Waiting;
        // Pause / Stop / Hide close it at once.
        var gate = new CaptureGate();

        _scanner = new UiaScanner();
        var ui = new DispatcherSynchronizationContext(Dispatcher);
        _tracker = new WindowTracker(ui);
        // DXGI desktop duplication, falling back to GDI by itself (the shell records which one runs in the transcript).
        _capture = ScreenCaptures.CreateDefault();
        _detector = new ChangeDetector(gate, _capture, ui);
        var reader = new ScreenReader(new ScreenModelBuilder(_scanner, _tracker, _scanner.Limits), _capture, new WindowsOcrEngine());
        var model = VisionModelRegistry.Create(settings.Current);

        _shell = new PetShell(settings, gate, reader, _scanner, _tracker, _detector, _capture, model);
        _shell.ViewModel.QuitRequested += async (_, _) =>
        {
            if (_quitting)
            {
                return;
            }

            // A one-line goodbye first (about a second, only when the pet is on screen).
            _quitting = true;
            if (_shell is { } shell)
            {
                await shell.SayGoodbyeAsync();
            }

            Shutdown();
        };
        _shell.Start();
        _instance.ListenForShowRequests(Dispatcher, _shell.ShowPet);
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _detector?.Dispose();
        _capture?.Dispose();
        _tracker?.Dispose();
        _scanner?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
