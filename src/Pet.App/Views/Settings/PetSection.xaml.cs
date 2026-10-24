using System.IO;
using System.Windows;
using System.Windows.Controls;
using Pet.App.Animation;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>
/// Pet settings: the character (with a live preview of its states), size, movement speed, preferred side, always-on-top,
/// click-through and idle chatter. All apply at once.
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
    }

    /// <inheritdoc />
    public string Title => "Pet";

    /// <inheritdoc />
    public string Applies => "Applies at once.";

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
        ShowPack(s.SpritePack);
        SizeBox.SelectedItem = s.PetSize;
        SpeedBox.SelectedItem = s.MovementSpeed;
        SideBox.SelectedItem = s.PointerSide;
        TopmostBox.IsChecked = s.AlwaysOnTop;
        ClickThroughBox.IsChecked = s.ClickThrough;
        ChatterBox.IsChecked = s.IdleChatter;
        _refreshing = false;
    }

    /// <summary>The preview and the note: why a pack falls back, or where its credits are.</summary>
    private void ShowPack(string name)
    {
        PreviewStrip.Pack = name;
        var problem = SpritePacks.Load(name).Problem;
        var attribution = Path.Combine(SpritePacks.Root, name, "ATTRIBUTION.md");
        PackNote.Text = problem
            ?? (File.Exists(attribution) ? $"Art credits and licence: assets\\sprites\\{name}\\ATTRIBUTION.md" : string.Empty);
        PackNote.Visibility = PackNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        _context.Settings.Update(s => s with
        {
            SpritePack = PackBox.SelectedItem is string pack ? pack : s.SpritePack,
            PetSize = SizeBox.SelectedItem is PetSize size ? size : s.PetSize,
            MovementSpeed = SpeedBox.SelectedItem is MovementSpeed speed ? speed : s.MovementSpeed,
            PointerSide = SideBox.SelectedItem is PointerSide side ? side : s.PointerSide,
            AlwaysOnTop = TopmostBox.IsChecked == true,
            ClickThrough = ClickThroughBox.IsChecked == true,
            IdleChatter = ChatterBox.IsChecked == true,
        });
    }
}
