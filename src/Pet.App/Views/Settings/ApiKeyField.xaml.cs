using System.Windows;
using System.Windows.Controls;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.App.Views.Settings;

/// <summary>
/// A masked API key input with the status of the key in use. The box never shows a saved key (it is stored encrypted and
/// not read back), so the line under it says where the key in use comes from and how it ends. Knows nothing about which
/// provider it serves: the section hands it the settings field to read and write and the environment variable to fall back to.
/// </summary>
public partial class ApiKeyField : UserControl
{
    /// <summary>Shortest key accepted; real keys are far longer, anything shorter is a typo or the wrong text.</summary>
    internal const int MinimumLength = 20;

    private SettingsStore? _settings;
    private Func<PetSettings, string?> _read = _ => null;
    private Func<PetSettings, string?, PetSettings> _write = (s, _) => s;
    private string _environmentVariable = string.Empty;
    private string _keyLabel = "API key";

    /// <summary>Creates the field; <see cref="Configure"/> connects it to a settings value.</summary>
    public ApiKeyField() => InitializeComponent();

    /// <summary>Raised after a key was saved or removed, so the page can say when it applies.</summary>
    public event EventHandler? KeyChanged;

    /// <summary>Connects the field to the settings value that holds the protected key.</summary>
    /// <param name="settings">The settings store.</param>
    /// <param name="read">Reads the protected key blob from settings.</param>
    /// <param name="write">Returns settings with the protected key blob replaced (null removes it).</param>
    /// <param name="environmentVariable">The variable the key comes from when none is saved.</param>
    /// <param name="automationName">Accessible name of the box.</param>
    public void Configure(
        SettingsStore settings,
        Func<PetSettings, string?> read,
        Func<PetSettings, string?, PetSettings> write,
        string environmentVariable,
        string automationName)
    {
        _settings = settings;
        _read = read;
        _write = write;
        _environmentVariable = environmentVariable;
        _keyLabel = automationName;
        System.Windows.Automation.AutomationProperties.SetName(Box, automationName);
        Refresh();
    }

    /// <summary>Shows where the key in use comes from, and what the box would do.</summary>
    public void Refresh()
    {
        if (_settings is null)
        {
            return;
        }

        var key = SecretStore.Resolve(_read(_settings.Current), _environmentVariable);
        KeyStatus.Text = key.Source switch
        {
            KeySource.Stored => $"Saved key ends in {key.Masked} (stored encrypted for this Windows user)",
            KeySource.Environment => $"Using {_environmentVariable} from the environment (ends in {key.Masked})",
            _ => "No key",
        };
        ClearButton.IsEnabled = key.Source == KeySource.Stored;
        Placeholder.Text = key.Source == KeySource.None ? "Paste your API key" : "Paste a new key to replace it";
        Placeholder.Visibility = Box.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Why <paramref name="input"/> cannot be a key, or null when it can. Trimmed first by the caller.</summary>
    internal static string? Validate(string input)
    {
        if (input.Length == 0)
        {
            return "Paste the key first.";
        }

        if (input.Any(char.IsWhiteSpace))
        {
            return "A key has no spaces or line breaks. Paste just the key.";
        }

        return input.Length < MinimumLength ? $"That is too short to be a key (at least {MinimumLength} characters)." : null;
    }

    private void OnBoxChanged(object sender, RoutedEventArgs e) =>
        Placeholder.Visibility = Box.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_settings is null)
        {
            return;
        }

        var input = Box.Password.Trim();
        if (Validate(input) is { } problem)
        {
            ShowProblem(problem);
            return;
        }

        try
        {
            var blob = SecretStore.Protect(input);
            _settings.Update(s => _write(s, blob));
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or System.Security.Cryptography.CryptographicException)
        {
            ShowProblem("The key could not be encrypted, so it was not saved.");
            return;
        }

        Box.Clear();
        ShowProblem(null);
        Refresh();
        KeyChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (_settings is null)
        {
            return;
        }

        var answer = MessageBox.Show(
            Window.GetWindow(this),
            $"Remove the saved {_keyLabel}? The environment variable {_environmentVariable} is used if it is set.",
            "Clear saved key",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        _settings.Update(s => _write(s, null));
        Box.Clear();
        ShowProblem(null);
        Refresh();
        KeyChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowProblem(string? text)
    {
        Problem.Text = text ?? string.Empty;
        Problem.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
