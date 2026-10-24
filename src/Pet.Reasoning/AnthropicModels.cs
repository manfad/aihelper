using Pet.Common.Settings;

namespace Pet.Reasoning;

/// <summary>One Anthropic model the settings window offers.</summary>
/// <param name="Id">The model id sent to the API (no date suffix).</param>
/// <param name="ShortName">What the user sees in the capture indicator and picker ("Sonnet 5.5").</param>
/// <param name="Description">One line with the cost hint, shown in the picker.</param>
/// <param name="InputPerMillion">US dollars per million input tokens.</param>
/// <param name="OutputPerMillion">US dollars per million output tokens.</param>
public sealed record AnthropicModelInfo(string Id, string ShortName, string Description, decimal InputPerMillion, decimal OutputPerMillion)
{
    /// <summary>Rough cost in US dollars of one plan call under the token assumption of <see cref="AnthropicModels"/>.</summary>
    public decimal EstimatedStepCost =>
        ((AnthropicModels.EstimateInputTokens * InputPerMillion) + (AnthropicModels.EstimateOutputTokens * OutputPerMillion)) / 1_000_000m;
}

/// <summary>
/// The one place that knows the Anthropic models on offer: ids, names, descriptions and prices. The settings picker, the
/// cost hint and the capture indicator read this table; the provider asks it whether a model id gets server-side fallback.
/// Prices are per million tokens and the cost per step is a rough estimate from a fixed token assumption.
/// </summary>
public static class AnthropicModels
{
    /// <summary>The model new configs use.</summary>
    public const string Default = "claude-sonnet-5-5";

    /// <summary>The former default; configs still on it are moved to <see cref="Default"/> once (<see cref="MigrateDefault"/>).</summary>
    public const string FormerDefault = "claude-opus-5-5";

    /// <summary>Input tokens assumed for one plan call (screenshot, control list, prompt).</summary>
    public const int EstimateInputTokens = 5_000;

    /// <summary>Output tokens assumed for one plan call.</summary>
    public const int EstimateOutputTokens = 300;

    // Server-side refusal fallback (beta server-side-fallback-2026-07-01) exists for these families only; Haiku and any
    // other id (a custom or older model) are sent without it.
    private static readonly string[] FallbackPrefixes = ["claude-opus-5", "claude-sonnet-5-5", "claude-fable"];

    /// <summary>The models in the picker, the default first.</summary>
    public static IReadOnlyList<AnthropicModelInfo> All { get; } =
    [
        new("claude-sonnet-5-5", "Sonnet 5.5", "Sonnet 5.5 — good default; about half the cost of Opus", 2m, 10m),
        new("claude-opus-5-5", "Opus 5.5", "Opus 5.5 — most capable in the Opus line; ~2× Sonnet's cost", 4m, 20m),
        new("claude-haiku-5-5", "Haiku 5.5", "Haiku 5.5 — fastest and cheapest (~1/20 of Sonnet); may point less precisely", 0.10m, 0.50m),
    ];

    /// <summary>The entry for <paramref name="id"/>, or null for an id that is not in the table ("Other…").</summary>
    public static AnthropicModelInfo? Find(string? id) =>
        All.FirstOrDefault(m => string.Equals(m.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The short name of a known model ("Sonnet 5.5"), otherwise the id itself.</summary>
    public static string ShortName(string id) => Find(id)?.ShortName ?? id;

    /// <summary>True when requests for <paramref name="id"/> carry the server-side fallback beta and <c>fallbacks</c>.</summary>
    public static bool SupportsServerFallback(string id) =>
        FallbackPrefixes.Any(prefix => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Moves a config that is still on the former default to the new one, once (the cost of Opus surprised people). A model
    /// the user chose later, or any other id, is left alone.
    /// </summary>
    public static PetSettings MigrateDefault(PetSettings settings)
    {
        if (settings.ModelDefaultMigrated)
        {
            return settings;
        }

        var switchIt = string.Equals(settings.AnthropicModel.Trim(), FormerDefault, StringComparison.OrdinalIgnoreCase);
        return settings with
        {
            ModelDefaultMigrated = true,
            ModelSwitchedByMigration = switchIt,
            AnthropicModel = switchIt ? Default : settings.AnthropicModel,
        };
    }
}
