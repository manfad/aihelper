using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Pet.App.Interop;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>
/// The settings window (plan section 8): a list of sections and the selected section's page. The window knows the
/// section list; each section knows its own settings and says when its changes apply. Pages are refreshed when shown and
/// whenever settings change elsewhere (the pet menu, the consent window).
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsContext _context;
    private readonly IReadOnlyList<ISettingsSection> _sections;

    /// <summary>Creates the window with its sections.</summary>
    public SettingsWindow(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        _sections =
        [
            new ProviderSection(context),
            new PrivacySection(context),
            new PetSection(context),
            new HotkeysSection(context),
            new AdvancedSection(context),
        ];
        SectionList.ItemsSource = _sections;
        SectionList.SelectedIndex = 0;
        context.Settings.Changed += OnSettingsChanged;
        Closed += (_, _) => context.Settings.Changed -= OnSettingsChanged;
    }

    /// <summary>Shows the section titled <paramref name="title"/> (for example "Privacy").</summary>
    public void ShowSection(string title)
    {
        if (_sections.FirstOrDefault(s => s.Title.Equals(title, StringComparison.OrdinalIgnoreCase)) is { } section)
        {
            SectionList.SelectedItem = section;
        }
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // The settings show the exclusion list and key status: keep them out of every frame, like the pet's own windows.
        NativeWindow.ExcludeFromCapture(NativeWindow.HandleOf(this));
    }

    private void OnSectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SectionList.SelectedItem is not ISettingsSection section)
        {
            return;
        }

        SectionTitle.Text = section.Title;
        SectionApplies.Text = section.Applies;
        section.Refresh();
        SectionHost.Content = section;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (SectionList.SelectedItem is ISettingsSection section && !IsKeyboardFocusWithinTextBox())
        {
            section.Refresh();
        }
    }

    /// <summary>A refresh would overwrite what the user is typing; text boxes are re-read when they apply.</summary>
    private bool IsKeyboardFocusWithinTextBox() => FocusManager.GetFocusedElement(this) is TextBox or PasswordBox;
}
