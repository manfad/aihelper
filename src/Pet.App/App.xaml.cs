using System.Windows;
using Pet.App.Shell;
using Pet.App.ViewModels;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App;

/// <summary>Composition root: claims the single instance, builds settings, engine and view model, then hands them to the shell.</summary>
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
        var vm = new ShellViewModel(engine, settings);
        vm.QuitRequested += (_, _) => Shutdown();

        _shell = new PetShell(vm, engine, settings);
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
