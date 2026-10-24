using System.Windows;
using System.Windows.Controls;
using Pet.Common.Reasoning;
using Pet.Privacy;
using Pet.Reasoning;
using Pet.Reasoning.Providers;

namespace Pet.App.Views.Settings;

/// <summary>
/// Provider settings: the provider picker, each provider's endpoint and model, masked key fields (saved DPAPI-protected,
/// never shown again), Apply, and Test connection (one tiny text-only request, only when the user presses it).
/// </summary>
public partial class ProviderSection : UserControl, ISettingsSection
{
    private readonly SettingsContext _context;

    /// <summary>Creates the section.</summary>
    public ProviderSection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        ProviderBox.ItemsSource = VisionModelRegistry.Providers.Select(p => new { Name = p, Label = VisionModelRegistry.DisplayName(p) }).ToList();
    }

    /// <inheritdoc />
    public string Title => "Provider";

    /// <inheritdoc />
    public string Applies => "Applies to the next session (a running session keeps its provider).";

    /// <inheritdoc />
    public void Refresh()
    {
        var s = _context.Settings.Current;
        ProviderBox.SelectedValue = VisionModelRegistry.Providers.FirstOrDefault(p => p.Equals(s.Provider, StringComparison.OrdinalIgnoreCase));
        AnthropicModel.Text = s.AnthropicModel;
        AnthropicEndpoint.Text = s.AnthropicEndpoint ?? string.Empty;
        OpenAiEndpoint.Text = s.OpenAiEndpoint;
        OpenAiModel.Text = s.OpenAiModel;
        OpenAiJsonSchema.IsChecked = s.OpenAiSupportsJsonSchema;
        ReplayScenario.Text = s.ReplayScenario;
        AnthropicKeyStatus.Text = KeyStatus(SecretStore.Resolve(s.AnthropicApiKeyProtected, AnthropicOptions.ApiKeyVariable), AnthropicOptions.ApiKeyVariable);
        OpenAiKeyStatus.Text = KeyStatus(SecretStore.Resolve(s.OpenAiApiKeyProtected, OpenAiCompatibleOptions.ApiKeyVariable), OpenAiCompatibleOptions.ApiKeyVariable);
    }

    private static string KeyStatus(ResolvedKey key, string variable) => key.Source switch
    {
        KeySource.Stored => $"Using the saved key {key.Masked} (encrypted for your Windows user).",
        KeySource.Environment => $"Using {variable} {key.Masked}. A saved key would take precedence.",
        _ => $"No key saved and {variable} is not set.",
    };

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var provider = ProviderBox.SelectedValue as string ?? string.Empty;
        _context.Settings.Update(s => s with
        {
            Provider = provider,
            AnthropicModel = AnthropicModel.Text.Trim(),
            AnthropicEndpoint = string.IsNullOrWhiteSpace(AnthropicEndpoint.Text) ? null : AnthropicEndpoint.Text.Trim(),
            OpenAiEndpoint = OpenAiEndpoint.Text.Trim(),
            OpenAiModel = OpenAiModel.Text.Trim(),
            OpenAiSupportsJsonSchema = OpenAiJsonSchema.IsChecked == true,
            ReplayScenario = string.IsNullOrWhiteSpace(ReplayScenario.Text) ? ReplayVisionModel.DefaultScenario : ReplayScenario.Text.Trim(),
        });
        var model = VisionModelRegistry.Create(_context.Settings.Current);
        Status.Text = (model.SetupProblem ?? $"Saved: {model.DestinationLabel()}.") + " It applies to the next session.";
        Refresh();
    }

    private void OnSaveAnthropicKey(object sender, RoutedEventArgs e) =>
        SaveKey(AnthropicKey, blob => _context.Settings.Update(s => s with { AnthropicApiKeyProtected = blob }));

    private void OnClearAnthropicKey(object sender, RoutedEventArgs e) =>
        ClearKey(() => _context.Settings.Update(s => s with { AnthropicApiKeyProtected = null }));

    private void OnSaveOpenAiKey(object sender, RoutedEventArgs e) =>
        SaveKey(OpenAiKey, blob => _context.Settings.Update(s => s with { OpenAiApiKeyProtected = blob }));

    private void OnClearOpenAiKey(object sender, RoutedEventArgs e) =>
        ClearKey(() => _context.Settings.Update(s => s with { OpenAiApiKeyProtected = null }));

    /// <summary>Protects the typed key and stores only the blob; the box is emptied at once.</summary>
    private void SaveKey(PasswordBox box, Action<string> store)
    {
        if (string.IsNullOrWhiteSpace(box.Password))
        {
            Status.Text = "Type or paste the key first.";
            return;
        }

        try
        {
            store(SecretStore.Protect(box.Password));
            Status.Text = "Key saved, encrypted for your Windows user. It applies to the next session.";
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or System.Security.Cryptography.CryptographicException)
        {
            Status.Text = "The key could not be encrypted, so it was not saved.";
        }
        finally
        {
            box.Clear();
        }

        Refresh();
    }

    private void ClearKey(Action clear)
    {
        clear();
        Status.Text = "Saved key removed. The environment variable is used if it is set.";
        Refresh();
    }

    /// <summary>One tiny text-only request with the applied settings, only because the user pressed the button.</summary>
    private async void OnTest(object sender, RoutedEventArgs e)
    {
        var model = VisionModelRegistry.Create(_context.Settings.Current);
        if (model.SetupProblem is { } problem)
        {
            Status.Text = problem;
            return;
        }

        if (model is not IConnectionTest test)
        {
            Status.Text = $"{model.DestinationLabel()} has nothing to connect to; it works offline.";
            return;
        }

        TestButton.IsEnabled = false;
        Status.Text = $"Testing {model.DestinationLabel()} (text only, no screenshot)…";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            Status.Text = await test.TestConnectionAsync(timeout.Token);
        }
        catch (VisionModelException ex)
        {
            Status.Text = ex.Message;
        }
        catch (OperationCanceledException)
        {
            Status.Text = "No answer within 30 seconds.";
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }
}
