using System.Windows;
using Pet.App.Shell;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App;

/// <summary>Composition root: claims the single instance, builds settings and engine, then hands them to the shell (which builds the view model).</summary>
public partial class App : Application
{
    private SingleInstance? _instance;
    private PetShell? _shell;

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

        _shell = new PetShell(engine, settings);
        _shell.ViewModel.QuitRequested += (_, _) => Shutdown();
        _shell.Start();
        _instance.ListenForShowRequests(Dispatcher, _shell.ShowPet);
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
