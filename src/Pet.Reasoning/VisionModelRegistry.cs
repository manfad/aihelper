using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Reasoning.Providers;

namespace Pet.Reasoning;

/// <summary>
/// The one place that knows the provider list. It turns the <c>Provider</c> setting into an <see cref="IVisionModel"/>;
/// adding a provider touches this file and the new provider's file only.
/// </summary>
public static class VisionModelRegistry
{
    /// <summary>Provider names accepted in settings, the default first.</summary>
    public static IReadOnlyList<string> Providers { get; } =
        [AnthropicVisionModel.ProviderName, OpenAiCompatibleVisionModel.ProviderName, ReplayVisionModel.ProviderName];

    /// <summary>What each provider is called in the settings window.</summary>
    public static string DisplayName(string provider) => provider switch
    {
        AnthropicVisionModel.ProviderName => "Anthropic (cloud)",
        OpenAiCompatibleVisionModel.ProviderName => "OpenAI-compatible (cloud or local: LM Studio, Ollama)",
        ReplayVisionModel.ProviderName => "Replay (offline demo)",
        _ => provider,
    };

    /// <summary>The provider used when settings name none.</summary>
    public static string Default => AnthropicVisionModel.ProviderName;

    /// <summary>Creates the provider named in <paramref name="settings"/> (or <paramref name="providerOverride"/>).</summary>
    /// <returns>
    /// The provider; no name (the user declined consent) or an unknown name yields a provider whose
    /// <see cref="IVisionModel.SetupProblem"/> explains it.
    /// </returns>
    public static IVisionModel Create(PetSettings settings, string? providerOverride = null)
    {
        var name = string.IsNullOrWhiteSpace(providerOverride) ? settings.Provider?.Trim() : providerOverride.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return new UnavailableProvider(
                "No provider",
                "No model provider is chosen yet, so I won't look at your screen. Pick one in Settings → Provider "
                    + "(Replay works offline).");
        }

        if (Is(name, AnthropicVisionModel.ProviderName))
        {
            return new AnthropicVisionModel(AnthropicOptions.FromSettings(settings));
        }

        if (Is(name, OpenAiCompatibleVisionModel.ProviderName))
        {
            return new OpenAiCompatibleVisionModel(OpenAiCompatibleOptions.FromSettings(settings));
        }

        if (Is(name, ReplayVisionModel.ProviderName))
        {
            return new ReplayVisionModel(ReplayVisionModel.ResolveFolder(settings.ReplayFolder, settings.ReplayScenario));
        }

        return new UnavailableProvider(name, $"Unknown provider \"{name}\" in config.json. Use one of: {string.Join(", ", Providers)}.");
    }

    /// <summary>
    /// True when a provider built from <paramref name="current"/> would differ from one built from
    /// <paramref name="previous"/> (provider, endpoint, model, key, replay scenario): the shell then builds it again.
    /// </summary>
    public static bool ProviderSettingsChanged(PetSettings previous, PetSettings current) => !Identity(previous).Equals(Identity(current));

    private static object Identity(PetSettings s) => (
        s.Provider,
        s.AnthropicModel,
        s.AnthropicEndpoint,
        s.AnthropicApiKeyProtected,
        s.OpenAiEndpoint,
        s.OpenAiModel,
        s.OpenAiApiKeyProtected,
        s.OpenAiSupportsJsonSchema,
        s.ReplayScenario,
        s.ReplayFolder);

    private static bool Is(string? name, string provider) => string.Equals(name, provider, StringComparison.OrdinalIgnoreCase);

    /// <summary>Stands in for a missing or misspelled provider so the shell can say what is wrong instead of crashing.</summary>
    private sealed class UnavailableProvider(string name, string problem) : IVisionModel
    {
        public string Name => name;

        public bool SendsDataOffDevice => false;

        public string? SetupProblem => problem;

        public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken) =>
            throw new VisionModelException(VisionModelError.NotConfigured, problem);

        public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
            throw new VisionModelException(VisionModelError.NotConfigured, problem);

        public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
            throw new VisionModelException(VisionModelError.NotConfigured, problem);
    }
}
