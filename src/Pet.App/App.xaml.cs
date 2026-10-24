using System.Windows;
using Pet.App.Shell;
using Pet.App.ViewModels;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App;

/// <summary>Composition root: builds settings, engine and view model, then hands them to the shell.</summary>
public partial class App : Application
{
    private PetShell? _shell;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settings = new SettingsStore(SettingsStore.DefaultPath);
        settings.Load();
        var engine = new GuidanceEngine();
        var vm = new ShellViewModel(engine, settings);
        vm.QuitRequested += (_, _) => Shutdown();

        _shell = new PetShell(vm, engine, settings);
        _shell.Start();
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        base.OnExit(e);
    }
}
