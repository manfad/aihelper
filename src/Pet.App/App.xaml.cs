using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using Pet.App.Shell;
using Pet.App.Views;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App;

/// <summary>Composition root: builds the engine, settings and windows and wires them together.</summary>
public partial class App : Application
{
    private SettingsStore? _settings;
    private GuidanceEngine? _engine;
    private PetWindow? _pet;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _settings = new SettingsStore(SettingsStore.DefaultPath);
        _settings.Load();
        _engine = new GuidanceEngine();

        _pet = new PetWindow
        {
            Sprite = new Ellipse { Width = 96, Height = 80, Fill = Brushes.MediumPurple },
        };
        var placement = new PetPlacement(_pet, _settings);
        _pet.SourceInitialized += (_, _) => placement.Restore();
        _pet.Dropped += (_, _) => placement.Commit();
        _pet.Show();
    }
}
