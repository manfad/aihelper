using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pet.Common.Reasoning;
using Pet.Privacy;
using Pet.Reasoning;
using Pet.Reasoning.Providers;

namespace Pet.App.Views.Settings;

/// <summary>
/// Provider settings: the provider picker, each provider's endpoint and model, key fields (<see cref="ApiKeyField"/>: saved
/// DPAPI-protected, never shown again), Apply, and Test connection (one tiny text-only request, only when the user presses it).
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
        ModelBox.ItemsSource = new List<ModelChoice>(
            [.. AnthropicModels.All.Select(m => new ModelChoice(m, $"{m.ShortName}  ·  about {Dollars(m.EstimatedStepCost)} per step")),
                new ModelChoice(null, "Other…")]);
        AnthropicKey.Configure(
            context.Settings,
            s => s.AnthropicApiKeyProtected,
            (s, blob) => s with { AnthropicApiKeyProtected = blob },
            AnthropicOptions.ApiKeyVariable,
            "Anthropic API key");
        OpenAiKey.Configure(
            context.Settings,
            s => s.OpenAiApiKeyProtected,
            (s, blob) => s with { OpenAiApiKeyProtected = blob },
            OpenAiCompatibleOptions.ApiKeyVariable,
            "OpenAI-compatible API key");
    }

    /// <inheritdoc />
    public string Title => "Provider";

    /// <inheritdoc />
    public string Applies => "Applies to the next session (a running session keeps its provider).";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Provider;

    /// <inheritdoc />
    public void Refresh()
    {
        var s = _context.Settings.Current;
        ProviderBox.SelectedValue = VisionModelRegistry.Providers.FirstOrDefault(p => p.Equals(s.Provider, StringComparison.OrdinalIgnoreCase));
        var known = AnthropicModels.Find(s.AnthropicModel);
        AnthropicModel.Text = known is null ? s.AnthropicModel : string.Empty;
        ModelBox.SelectedItem = ((IEnumerable<ModelChoice>)ModelBox.ItemsSource).First(c => c.Info == known);
        ModelNote.Text = s.ModelSwitchedByMigration && known?.Id == AnthropicModels.Default ? "Switched default to Sonnet 5.5" : string.Empty;
        AnthropicEndpoint.Text = s.AnthropicEndpoint ?? string.Empty;
        OpenAiEndpoint.Text = s.OpenAiEndpoint;
        OpenAiModel.Text = s.OpenAiModel;
        OpenAiJsonSchema.IsChecked = s.OpenAiSupportsJsonSchema;
        ReplayScenario.Text = s.ReplayScenario;
        AnthropicKey.Refresh();
        OpenAiKey.Refresh();
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var provider = ProviderBox.SelectedValue as string ?? string.Empty;
        _context.Settings.Update(s => s with
        {
            Provider = provider,
            AnthropicModel = ChosenModelId(s.AnthropicModel),
            ModelSwitchedByMigration = false,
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

    /// <summary>One entry of the model picker: a model from the table, or null for "Other…" (a typed id).</summary>
    private sealed record ModelChoice(AnthropicModelInfo? Info, string Label);

    private static string Dollars(decimal amount) => "$" + amount.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The picked model's id, or the typed one for "Other…" (the current id when the box is empty).</summary>
    private string ChosenModelId(string current)
    {
        if (ModelBox.SelectedItem is ModelChoice { Info: { } info })
        {
            return info.Id;
        }

        return string.IsNullOrWhiteSpace(AnthropicModel.Text) ? current : AnthropicModel.Text.Trim();
    }

    private void OnModelPicked(object sender, SelectionChangedEventArgs e)
    {
        var info = (ModelBox.SelectedItem as ModelChoice)?.Info;
        AnthropicModel.Visibility = info is null ? Visibility.Visible : Visibility.Collapsed;
        ModelDescription.Text = info?.Description ?? "Type the id of any Anthropic model, for example one with a date suffix.";
        ModelCost.Text = info is null
            ? string.Empty
            : $"Rough estimate: about {Dollars(info.EstimatedStepCost)} per guided step "
                + $"(~{AnthropicModels.EstimateInputTokens:N0} input and {AnthropicModels.EstimateOutputTokens} output tokens "
                + $"at ${info.InputPerMillion:0.##} / ${info.OutputPerMillion:0.##} per million).";
    }

    private void OnKeyChanged(object sender, EventArgs e) => Status.Text = "Key updated. It applies to the next session.";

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
