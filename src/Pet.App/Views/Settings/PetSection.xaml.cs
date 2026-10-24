using System.Windows;
using System.Windows.Controls;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>Pet settings: size, movement speed, preferred side, always-on-top and click-through. All apply at once.</summary>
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
        SizeBox.SelectedItem = s.PetSize;
        SpeedBox.SelectedItem = s.MovementSpeed;
        SideBox.SelectedItem = s.PointerSide;
        TopmostBox.IsChecked = s.AlwaysOnTop;
        ClickThroughBox.IsChecked = s.ClickThrough;
        _refreshing = false;
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        _context.Settings.Update(s => s with
        {
            PetSize = SizeBox.SelectedItem is PetSize size ? size : s.PetSize,
            MovementSpeed = SpeedBox.SelectedItem is MovementSpeed speed ? speed : s.MovementSpeed,
            PointerSide = SideBox.SelectedItem is PointerSide side ? side : s.PointerSide,
            AlwaysOnTop = TopmostBox.IsChecked == true,
            ClickThrough = ClickThroughBox.IsChecked == true,
        });
    }
}
