using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Pet.App.Animation;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>
/// Pet settings: the character (with a live preview of its states; open, import and remove the user's packs; use the
/// theme its pack suggests), size, movement speed, preferred side, always-on-top, click-through, and the selected
/// character's own options (blinking, variant interval, hearts, pout, hover look, idle chatter and how often, pointing
/// hand). All apply at once.
/// </summary>
public partial class PetSection : UserControl, ISettingsSection
{
    private readonly SettingsContext _context;
    private bool _refreshing;

    /// <summary>Creates the section.</summary>
    public PetSection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        SizeBox.ItemsSource = Enum.GetValues<PetSize>();
        SpeedBox.ItemsSource = Enum.GetValues<MovementSpeed>();
        SideBox.ItemsSource = Enum.GetValues<PointerSide>();
        BlinkBox.ItemsSource = Enum.GetValues<BlinkRate>();
        HandBox.ItemsSource = Enum.GetValues<HandSide>();
        VariantField.SetRange(PackBehaviour.MinVariantSeconds, PackBehaviour.MaxVariantSeconds, 5);
        ChatterField.SetRange(PackBehaviour.MinChatterMinutes, PackBehaviour.MaxChatterMinutes, 5);
        VariantField.ValueChanged += (_, _) => OnOptionChanged(VariantField, new RoutedEventArgs());
        ChatterField.ValueChanged += (_, _) => OnOptionChanged(ChatterField, new RoutedEventArgs());
    }

    /// <inheritdoc />
    public string Title => "Pet";

    /// <inheritdoc />
    public string Applies => "Applies at once.";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Pet;

    /// <inheritdoc />
    public void Refresh()
    {
        _refreshing = true;
        var s = _context.Settings.Current;
        var packs = SpritePacks.Available().ToList();
        if (!packs.Contains(s.SpritePack, StringComparer.OrdinalIgnoreCase))
        {
            // Keep a setting that names a missing pack visible, so the note below can say what happened.
            packs.Add(s.SpritePack);
        }

        PackBox.ItemsSource = packs;
        PackBox.SelectedItem = packs.First(p => p.Equals(s.SpritePack, StringComparison.OrdinalIgnoreCase));
        ShowPack(s.SpritePack, s);
        SizeBox.SelectedItem = s.PetSize;
        SpeedBox.SelectedItem = s.MovementSpeed;
        SideBox.SelectedItem = s.PointerSide;
        TopmostBox.IsChecked = s.AlwaysOnTop;
        ClickThroughBox.IsChecked = s.ClickThrough;
        ShowOptions(s.SpritePack, s);
        _refreshing = false;
    }

    /// <summary>The preview, the note (why a pack falls back, or where its credits are) and the pack buttons.</summary>
    private void ShowPack(string name, PetSettings settings)
    {
        PreviewStrip.Pack = name;
        var problem = SpritePacks.Load(name).Problem;
        var folder = SpritePacks.FolderOf(name);
        var attribution = folder is null ? null : Path.Combine(folder, "ATTRIBUTION.md");
        PackNote.Text = problem
            ?? (attribution is not null && File.Exists(attribution) ? $"Art credits and licence: {attribution}" : string.Empty);
        PackNote.Visibility = PackNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = SpritePacks.IsUserPack(name);

        var theme = SpritePacks.ManifestOf(name).Theme;
        var offer = theme is not null && (settings.ThemeFollowsSystem || !theme.Equals(settings.Theme, StringComparison.OrdinalIgnoreCase));
        UseThemeButton.Content = $"Use its theme ({theme})";
        UseThemeButton.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The selected character's options as it runs with them.</summary>
    private void ShowOptions(string name, PetSettings settings)
    {
        var b = SpritePacks.BehaviourFor(name, settings);
        OptionsHeading.Text = $"This character ({name})";
        BlinkBox.SelectedItem = b.BlinkRate;
        VariantField.Value = b.VariantSeconds;
        HeartsBox.IsChecked = b.HeartsOnClick;
        PoutBox.IsChecked = b.PoutOnClicks;
        HoverBox.IsChecked = b.HoverReaction;
        ChatterBox.IsChecked = b.IdleChatter;
        ChatterField.Value = b.ChatterMinutes;
        ChatterField.IsEnabled = b.IdleChatter;
        HandBox.SelectedItem = b.PointingHand;
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        PackStatus.Text = string.Empty;
        _context.Settings.Update(s => s with
        {
            SpritePack = PackBox.SelectedItem is string pack ? pack : s.SpritePack,
            PetSize = SizeBox.SelectedItem is PetSize size ? size : s.PetSize,
            MovementSpeed = SpeedBox.SelectedItem is MovementSpeed speed ? speed : s.MovementSpeed,
            PointerSide = SideBox.SelectedItem is PointerSide side ? side : s.PointerSide,
            AlwaysOnTop = TopmostBox.IsChecked == true,
            ClickThrough = ClickThroughBox.IsChecked == true,
        });
    }

    /// <summary>Stores the options that differ from what the pack (or the app) would use anyway, for the current pack.</summary>
    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        var s = _context.Settings.Current;
        var pack = s.SpritePack;
        var fallback = PackBehaviour.Resolve(null, SpritePacks.ManifestOf(pack).Defaults, s.IdleChatter);
        T? Differs<T>(T value, T usual)
            where T : struct => EqualityComparer<T>.Default.Equals(value, usual) ? null : value;

        var options = new PackOptions
        {
            BlinkRate = Differs(BlinkBox.SelectedItem is BlinkRate blink ? blink : fallback.BlinkRate, fallback.BlinkRate),
            VariantSeconds = Differs((int)Math.Round(VariantField.Value), fallback.VariantSeconds),
            HeartsOnClick = Differs(HeartsBox.IsChecked == true, fallback.HeartsOnClick),
            PoutOnClicks = Differs(PoutBox.IsChecked == true, fallback.PoutOnClicks),
            HoverReaction = Differs(HoverBox.IsChecked == true, fallback.HoverReaction),
            IdleChatter = Differs(ChatterBox.IsChecked == true, fallback.IdleChatter),
            ChatterMinutes = Differs((int)Math.Round(ChatterField.Value), fallback.ChatterMinutes),
            PointingHand = Differs(HandBox.SelectedItem is HandSide hand ? hand : fallback.PointingHand, fallback.PointingHand),
        };
        ChatterField.IsEnabled = ChatterBox.IsChecked == true;
        _context.Settings.Update(current => current.WithOptionsFor(pack, options));
    }

    private void OnResetOptions(object sender, RoutedEventArgs e)
    {
        var pack = _context.Settings.Current.SpritePack;
        _context.Settings.Update(s => s.WithOptionsFor(pack, new PackOptions()));
        PackStatus.Text = $"\"{pack}\" uses its pack's defaults again.";
        Refresh();
    }

    private void OnOpenPacks(object sender, RoutedEventArgs e) => PackStatus.Text = FolderLauncher.Open(SpritePacks.UserRoot) ?? string.Empty;

    private void OnImportPack(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a character folder (with idle.png)" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            var (name, warnings) = SpritePacks.Import(dialog.FolderName);
            _context.Settings.Update(s => s with { SpritePack = name });
            Refresh();
            PackStatus.Text = $"Imported \"{name}\" into {SpritePacks.UserRoot}." + (warnings.Count > 0 ? " Note: " + string.Join("; ", warnings) + "." : string.Empty);
        }
        catch (InvalidDataException ex)
        {
            PackStatus.Text = $"Not imported: {ex.Message}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PackStatus.Text = $"Not imported: the copy could not be written ({ex.Message}).";
        }
    }

    private void OnRemovePack(object sender, RoutedEventArgs e)
    {
        if (PackBox.SelectedItem is not string name || !SpritePacks.IsUserPack(name))
        {
            return;
        }

        var answer = MessageBox.Show(
            Window.GetWindow(this),
            $"Remove the character \"{name}\"? Its folder is deleted from {SpritePacks.UserRoot}.",
            "Remove character",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        // Switch away first, so nothing shows the pack while its folder goes.
        _context.Settings.Update(s => s.WithOptionsFor(name, new PackOptions()) with
        {
            SpritePack = s.SpritePack.Equals(name, StringComparison.OrdinalIgnoreCase) ? SpritePacks.Default : s.SpritePack,
        });
        try
        {
            SpritePacks.Remove(name);
            PackStatus.Text = $"Removed \"{name}\".";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PackStatus.Text = $"\"{name}\" could not be removed ({ex.Message}).";
        }

        Refresh();
    }

    private void OnUseTheme(object sender, RoutedEventArgs e)
    {
        if (SpritePacks.ManifestOf(_context.Settings.Current.SpritePack).Theme is { } theme)
        {
            _context.Settings.Update(s => s with { Theme = theme, ThemeFollowsSystem = false });
            PackStatus.Text = $"Theme set to \"{theme}\" (Settings → Appearance).";
        }
    }
}
