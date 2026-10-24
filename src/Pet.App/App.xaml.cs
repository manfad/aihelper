using System.Windows;
using System.Windows.Threading;
using Pet.App.Shell;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Perception.Capture;
using Pet.Perception.Pipeline;
using Pet.Perception.Tracking;
using Pet.Perception.Uia;
using Pet.Privacy;

namespace Pet.App;

/// <summary>
/// Composition root: claims the single instance, builds settings, engine, capture gate and perception pipeline,
/// then hands them to the shell (which builds the view model).
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Where frames go during a guidance session, shown by the capture indicator. Placeholder until M2, when the
    /// configured model provider supplies its own name and whether it is local or cloud.
    /// </summary>
    private const string SessionDestination = "Cloud";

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
        var engine = new GuidanceEngine();

        // The gate is open while a session is active; Pause / Stop (and Hide, via the view model) close it at once.
        var gate = new CaptureGate();
        engine.StateChanged += (_, args) =>
        {
            if (args.Current == SessionState.Active)
            {
                gate.OpenSession(SessionDestination);
            }
            else
            {
                gate.CloseAll();
            }
        };

        _scanner = new UiaScanner();
        _tracker = new WindowTracker(new DispatcherSynchronizationContext(Dispatcher));
        var reader = new ScreenReader(new ScreenModelBuilder(_scanner, _tracker, _scanner.Limits), new GdiScreenCapture());

        _shell = new PetShell(engine, settings, gate, reader, _tracker);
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
