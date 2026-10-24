using System.Globalization;
using Pet.Common.Reasoning;

namespace Pet.Reasoning;

/// <summary>
/// Builds the text parts of model calls from the templates in <see cref="Prompts"/> (docs/PROMPTS.md). The image is
/// already encoded (JPEG, long edge 1568 px, quality 80) by the observer; this class only describes it.
/// </summary>
/// <param name="screenBudgetBytes">UTF-8 budget for the packed screen model.</param>
public sealed class PromptBuilder(int screenBudgetBytes = PromptBuilder.DefaultScreenBudget)
{
    /// <summary>Default budget for the packed screen model (plan section 4.2 aims at about 8 KB; this leaves headroom).</summary>
    public const int DefaultScreenBudget = 12_000;

    /// <summary>The planning system prompt.</summary>
    public static string PlanSystemPrompt => Prompts.System;

    /// <summary>The clarifying system prompt.</summary>
    public static string ClarifySystemPrompt => Prompts.ClarifySystem;

    /// <summary>The user-turn text of a planning call, in plan section 6.2 order.</summary>
    public string BuildPlanText(PlanRequest request)
    {
        var screen = ScreenPacker.Pack(request.Screen, screenBudgetBytes);
        var area = request.Screen.Area;
        return Prompts.Fill(Prompts.UserTemplate, new Dictionary<string, string>
        {
            ["task"] = request.Task.Trim(),
            ["history"] = request.History.Count == 0
                ? "(none yet)"
                : string.Join('\n', request.History.Select((line, i) => $"{i + 1}. {line}")),
            ["scope"] = request.ScopeLabel,
            ["locale"] = request.Locale,
            ["screen"] = screen.Json,
            ["area"] = Invariant($"[{area.Left}, {area.Top}, {area.Right}, {area.Bottom}]"),
            ["image_size"] = Invariant($"{request.Image.Size.Width}×{request.Image.Size.Height}"),
            ["last_outcome"] = string.IsNullOrWhiteSpace(request.LastOutcome) ? "(nothing to report)" : request.LastOutcome.Trim(),
        });
    }

    /// <summary>The extra text of the single repair call.</summary>
    /// <param name="error">The validation error from <see cref="ResponseParser"/>.</param>
    /// <param name="reply">The rejected reply text.</param>
    public static string BuildRepairText(string error, string reply) =>
        Prompts.Fill(Prompts.RepairTemplate, new Dictionary<string, string>
        {
            ["error"] = error,
            ["reply"] = string.IsNullOrWhiteSpace(reply) ? "(empty)" : reply.Trim(),
        });

    /// <summary>The user-turn text of a clarifying call.</summary>
    public string BuildClarifyText(ClarifyRequest request) =>
        Prompts.Fill(Prompts.ClarifyUserTemplate, new Dictionary<string, string>
        {
            ["task"] = request.Task.Trim(),
            ["instruction"] = request.Instruction.Trim(),
            ["candidates"] = string.Join('\n', request.Candidates.Select(c => $"- id {c.Id}: {c.Label}")),
            ["screen"] = ScreenPacker.Pack(request.Screen, screenBudgetBytes).Json,
        });

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
