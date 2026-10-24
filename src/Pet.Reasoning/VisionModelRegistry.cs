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
    public static IReadOnlyList<string> Providers { get; } = [AnthropicVisionModel.ProviderName, ReplayVisionModel.ProviderName];

    /// <summary>The provider used when settings name none.</summary>
    public static string Default => AnthropicVisionModel.ProviderName;

    /// <summary>Creates the provider named in <paramref name="settings"/> (or <paramref name="providerOverride"/>).</summary>
    /// <returns>The provider; an unknown name yields a provider whose <see cref="IVisionModel.SetupProblem"/> explains it.</returns>
    public static IVisionModel Create(PetSettings settings, string? providerOverride = null)
    {
        var name = string.IsNullOrWhiteSpace(providerOverride) ? settings.Provider : providerOverride.Trim();
        if (Is(name, AnthropicVisionModel.ProviderName) || string.IsNullOrWhiteSpace(name))
        {
            return new AnthropicVisionModel(AnthropicOptions.FromEnvironment(settings.AnthropicModel));
        }

        if (Is(name, ReplayVisionModel.ProviderName))
        {
            return new ReplayVisionModel(ReplayVisionModel.ResolveFolder(settings.ReplayFolder, settings.ReplayScenario));
        }

        return new UnknownProvider(name);
    }

    private static bool Is(string? name, string provider) => string.Equals(name, provider, StringComparison.OrdinalIgnoreCase);

    /// <summary>Stands in for a misspelled provider so the shell can say what is wrong instead of crashing.</summary>
    private sealed class UnknownProvider(string name) : IVisionModel
    {
        public string Name => name;

        public bool SendsDataOffDevice => false;

        public string? SetupProblem =>
            $"Unknown provider \"{name}\" in config.json. Use one of: {string.Join(", ", Providers)}.";

        public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken) =>
            throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);

        public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
            throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);

        public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
            throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);
    }
}
