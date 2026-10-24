using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Pet.App.Theming;
using Pet.App.Views.Controls;
using Pet.Common.Themes;

namespace Pet.App.Views.Settings;

/// <summary>
/// Appearance: the theme picker (applies at once) with follow-system, a preview drawn from the selected tokens, theme
/// files (duplicate, delete, import, export, open folder) and the token editor, one row per token (<see cref="ColorField"/>
/// for colours, <see cref="NumberField"/> for numbers, then font and scheme). Edits show in the preview; Apply shows them
/// in the app; Save writes a user theme (built-in themes are read-only, so they save under a new name, or under their own
/// name as an edited copy that "Reset to built-in" removes). Text that would be hard to read is a warning, not a refusal.
/// </summary>
public partial class AppearanceSection : UserControl, ISettingsSection
{
    private readonly SettingsContext _context;
    private readonly List<(ColorToken Token, ColorField Field)> _colors = [];
    private readonly List<(NumberToken Token, NumberField Field)> _numbers = [];
    private ThemeEntry? _entry;
    private ThemeTokens _saved = ThemeTokens.Musume;
    private ThemeTokens _edited = ThemeTokens.Musume;
    private bool _refreshing;
    private bool _fontsListed;

    /// <summary>Creates the section and its token rows.</summary>
    public AppearanceSection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        foreach (var token in ThemeTokens.Colors)
        {
            var field = new ColorField { Label = token.Label, Note = $"{token.Role} ({token.Key})" };
            field.ColorPicked += (_, color) => Edit(token.Set(_edited, new ThemeColor(color.A, color.R, color.G, color.B)));
            ColorRows.Children.Add(field);
            _colors.Add((token, field));
        }

        foreach (var token in ThemeTokens.Numbers)
        {
            var field = new NumberField { Label = token.Label, Unit = token.Unit };
            field.SetRange(token.Min, token.Max, token.Step);
            field.ValueChanged += (_, value) => Edit(token.Set(_edited, token.Clamp(value)));
            NumberRows.Children.Add(field);
            _numbers.Add((token, field));
        }

        SchemeBox.ItemsSource = Enum.GetValues<ThemeScheme>();
    }

    /// <inheritdoc />
    public string Title => "Appearance";

    /// <inheritdoc />
    public string Applies => "Picking a theme applies at once. Edits show in the preview; Apply shows them in the app; Save keeps them.";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Appearance;

    private ThemeController? Themes => _context.Themes;

    private bool IsDirty => _edited != _saved;

    /// <inheritdoc />
    public void Refresh()
    {
        if (Themes is not { } themes)
        {
            IsEnabled = false;
            ThemeNote.Text = "Themes are not available in this window.";
            return;
        }

        _refreshing = true;
        ListFonts();
        var settings = _context.Settings.Current;
        var entries = themes.Registry.List();
        var wanted = themes.WantedName(settings);
        ThemeBox.ItemsSource = entries;
        var selected = entries.FirstOrDefault(e => e.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? entries.FirstOrDefault(e => e.Name.Equals(themes.Current.Name, StringComparison.OrdinalIgnoreCase));
        ThemeBox.SelectedItem = selected;
        ThemeBox.IsEnabled = !settings.ThemeFollowsSystem;
        FollowSystemBox.IsChecked = settings.ThemeFollowsSystem;

        // A settings change elsewhere (the pet moved) must not throw away unsaved edits of the same theme.
        if (!IsDirty || !string.Equals(_entry?.Name, selected?.Name, StringComparison.OrdinalIgnoreCase))
        {
            Load(selected);
        }

        ShowState();
        _refreshing = false;
    }

    private void Load(ThemeEntry? entry)
    {
        var themes = Themes!;
        _entry = entry;
        var problems = new List<string>();
        var tokens = ThemeTokens.Musume;
        if (entry is not null)
        {
            if (themes.Registry.Read(entry, out var error) is { } theme)
            {
                tokens = theme.Tokens;
                problems.AddRange(theme.Problems);
            }
            else
            {
                problems.Add($"It could not be read ({error}); the editor shows {ThemeRegistry.Default}.");
            }
        }

        _saved = tokens;
        _edited = tokens;
        NameBox.Text = entry is null ? themes.Registry.UniqueName("my-theme")
            : entry.IsReadOnly ? themes.Registry.UniqueName(entry.Name.Replace(ThemeRegistry.PackSuffix, string.Empty, StringComparison.Ordinal) + "-custom")
            : entry.Name;
        ThemeNote.Text = Describe(entry) + (problems.Count > 0 ? " Repaired when read: " + string.Join("; ", problems) + "." : string.Empty);
        ShowTokens();
    }

    private static string Describe(ThemeEntry? entry) => entry switch
    {
        null => "No theme selected.",
        { Source: ThemeSource.BuiltIn } => "Built-in theme (read-only).",
        { OverridesBuiltIn: true } => "Your edited copy of a built-in theme, in your themes folder.",
        { Source: ThemeSource.User } => "Your theme, in your themes folder.",
        _ => "From a character pack (read-only).",
    };

    /// <summary>Every row, the preview and the buttons from <see cref="_edited"/>.</summary>
    private void ShowTokens()
    {
        foreach (var (token, field) in _colors)
        {
            var c = token.Get(_edited);
            field.Color = Color.FromArgb(c.A, c.R, c.G, c.B);
        }

        foreach (var (token, field) in _numbers)
        {
            field.Value = token.Get(_edited);
        }

        var wasRefreshing = _refreshing;
        _refreshing = true;
        if (FontBox.ItemsSource is List<string> fonts && !fonts.Contains(_edited.FontFamily, StringComparer.OrdinalIgnoreCase))
        {
            fonts.Insert(0, _edited.FontFamily);
            FontBox.Items.Refresh();
        }

        FontBox.SelectedItem = (FontBox.ItemsSource as List<string>)?.FirstOrDefault(f => f.Equals(_edited.FontFamily, StringComparison.OrdinalIgnoreCase));
        SchemeBox.SelectedItem = _edited.Scheme;
        _refreshing = wasRefreshing;
        Preview.Tokens = _edited;
        ShowState();
    }

    private void ShowState()
    {
        var warnings = ThemeContrast.Warnings(_edited);
        ContrastWarning.Text = warnings.Count == 0 ? string.Empty : "Readability: " + string.Join("; ", warnings) + ". It still applies if you choose it.";
        ContrastWarning.Visibility = warnings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        var readOnly = _entry?.IsReadOnly != false;
        EditNote.Text = readOnly
            ? "This theme is read-only: Save as… writes your version as a new theme under the name below (use the same name to replace it with an edited copy you can reset later)."
            : "Changes stay in the preview until you press Apply (to see them in the app) or Save.";
        SaveButton.Content = readOnly ? "Save as…" : "Save";
        DeleteButton.IsEnabled = _entry is { Source: ThemeSource.User };
        if (_entry is { OverridesBuiltIn: true })
        {
            ResetButton.Content = "Reset to built-in";
            ResetButton.IsEnabled = true;
        }
        else
        {
            ResetButton.Content = readOnly ? "Reset to built-in" : "Discard edits";
            ResetButton.IsEnabled = IsDirty;
        }
    }

    private void Edit(ThemeTokens tokens)
    {
        if (_refreshing)
        {
            return;
        }

        _edited = tokens;
        Preview.Tokens = tokens;
        ShowState();
    }

    private void ListFonts()
    {
        if (_fontsListed)
        {
            return;
        }

        _fontsListed = true;
        FontBox.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void OnThemePicked(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || ThemeBox.SelectedItem is not ThemeEntry entry)
        {
            return;
        }

        Status.Text = string.Empty;
        Load(entry);
        _context.Settings.Update(s => s with { Theme = entry.Name });
    }

    private void OnFollowSystemChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        _context.Settings.Update(s => s with { ThemeFollowsSystem = FollowSystemBox.IsChecked == true });
    }

    private void OnFontPicked(object sender, SelectionChangedEventArgs e)
    {
        if (FontBox.SelectedItem is string family)
        {
            Edit(_edited with { FontFamily = family });
        }
    }

    private void OnSchemePicked(object sender, SelectionChangedEventArgs e)
    {
        if (SchemeBox.SelectedItem is ThemeScheme scheme)
        {
            Edit(_edited with { Scheme = scheme });
        }
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        Themes?.Preview(_edited);
        Status.Text = "Shown in the app, not saved. Save keeps it; picking a theme or restarting brings back the saved one.";
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Themes is not { } themes)
        {
            return;
        }

        var name = ThemeFile.SafeName(NameBox.Text);
        var existing = themes.Registry.Find(name);
        var replacing = existing is not null && !existing.Name.Equals(_entry?.Name, StringComparison.OrdinalIgnoreCase);
        if (replacing && !Confirm($"A theme named \"{existing!.Name}\" exists. Save over it?" + (existing.IsReadOnly ? " (Its built-in version stays and comes back with Reset to built-in.)" : string.Empty), "Save theme"))
        {
            return;
        }

        // A user theme saved under another name is a "save as": the original file stays as it was.
        Save(themes, name, _edited, "Saved");
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        if (Themes is not { } themes || _entry is null)
        {
            return;
        }

        if (_entry.OverridesBuiltIn)
        {
            if (!Confirm($"Remove your edited copy of \"{_entry.Name}\" and go back to the built-in version?", "Reset to built-in"))
            {
                return;
            }

            if (Try(() => themes.Registry.DeleteUser(_entry.Name), out var problem))
            {
                Status.Text = $"\"{_entry.Name}\" is the built-in version again.";
                _edited = _saved;
                themes.ApplyFromSettings();
                Refresh();
            }
            else
            {
                Status.Text = problem;
            }

            return;
        }

        _edited = _saved;
        ShowTokens();
        themes.ApplyFromSettings();
        Status.Text = "Edits discarded.";
    }

    private void OnDuplicate(object sender, RoutedEventArgs e)
    {
        if (Themes is { } themes)
        {
            var source = (_entry?.Name ?? ThemeRegistry.Default).Replace(ThemeRegistry.PackSuffix, string.Empty, StringComparison.Ordinal);
            Save(themes, themes.Registry.UniqueName(source + " copy"), _edited, "Duplicated as");
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Themes is not { } themes || _entry is not { Source: ThemeSource.User } entry)
        {
            return;
        }

        var question = entry.OverridesBuiltIn
            ? $"Delete your edited copy of \"{entry.Name}\"? The built-in version comes back."
            : $"Delete the theme \"{entry.Name}\"? Its file is removed from your themes folder.";
        if (!Confirm(question, "Delete theme"))
        {
            return;
        }

        if (!Try(() => themes.Registry.DeleteUser(entry.Name), out var problem))
        {
            Status.Text = problem;
            return;
        }

        Status.Text = $"Deleted \"{entry.Name}\".";
        _saved = _edited;
        if (!entry.OverridesBuiltIn && _context.Settings.Current.Theme.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
        {
            _context.Settings.Update(s => s with { Theme = ThemeRegistry.Default });
        }
        else
        {
            themes.ApplyFromSettings();
        }

        Refresh();
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (Themes is not { } themes)
        {
            return;
        }

        var dialog = new OpenFileDialog { Title = "Import a theme", Filter = "Theme files (*.json)|*.json", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            var (entry, problems) = themes.Registry.Import(dialog.FileName);
            Status.Text = $"Imported as \"{entry.Name}\"." + (problems.Count > 0 ? " Repaired: " + string.Join("; ", problems) + "." : string.Empty);
            _saved = _edited;
            _context.Settings.Update(s => s with { Theme = entry.Name, ThemeFollowsSystem = false });
            Refresh();
        }
        catch (InvalidDataException ex)
        {
            Status.Text = $"Not imported: {ex.Message}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Not imported: the copy could not be written ({ex.Message}).";
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var name = ThemeFile.SafeName(_entry?.Name.Replace(ThemeRegistry.PackSuffix, string.Empty, StringComparison.Ordinal) ?? NameBox.Text);
        var dialog = new SaveFileDialog { Title = "Export the theme", Filter = "Theme files (*.json)|*.json", FileName = name + ".json", AddExtension = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        Status.Text = Try(() => ThemeRegistry.Export(dialog.FileName, _edited, Path.GetFileNameWithoutExtension(dialog.FileName)), out var problem)
            ? $"Exported to {dialog.FileName}."
            : problem;
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (Themes is { } themes)
        {
            Status.Text = FolderLauncher.Open(themes.Registry.UserFolder) ?? string.Empty;
        }
    }

    /// <summary>Writes a user theme and makes it the current theme.</summary>
    private void Save(ThemeController themes, string name, ThemeTokens tokens, string verb)
    {
        ThemeEntry? saved = null;
        if (!Try(() => saved = themes.Registry.SaveUser(name, tokens), out var problem))
        {
            Status.Text = problem;
            return;
        }

        _saved = tokens;
        _edited = tokens;
        Status.Text = $"{verb} \"{saved!.Name}\".";
        if (_context.Settings.Current.Theme.Equals(saved.Name, StringComparison.OrdinalIgnoreCase) && !_context.Settings.Current.ThemeFollowsSystem)
        {
            // Same name as before: the settings do not change, so re-read the file now.
            themes.ApplyFromSettings();
        }
        else
        {
            _context.Settings.Update(s => s with { Theme = saved.Name, ThemeFollowsSystem = false });
        }

        Refresh();
    }

    private bool Confirm(string question, string title) =>
        MessageBox.Show(Window.GetWindow(this), question, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>Runs a file operation; false with a sentence when the disk said no.</summary>
    private static bool Try(Action action, out string problem)
    {
        try
        {
            action();
            problem = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"That did not work: {ex.Message}";
            return false;
        }
    }
}
