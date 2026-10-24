using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.EvalCli;

/// <summary>Writes <c>eval-report.json</c> and <c>eval-summary.md</c>.</summary>
internal static class Report
{
    private static readonly JsonSerializerOptions Json = new(Scenarios.Json)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static async Task<(string JsonPath, string MarkdownPath, string Markdown)> WriteAsync(
        string folder, string provider, IReadOnlyList<ScenarioResult> results, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        var overall = Metrics.Sum(results.Select(r => r.Metrics));
        var report = new
        {
            generatedAt = DateTimeOffset.Now,
            provider,
            overall = Describe(overall),
            scenarios = results.Select(r => new { name = r.Name, task = r.Task, description = r.Description, metrics = Describe(r.Metrics), steps = r.Steps }),
        };

        var jsonPath = Path.Combine(folder, "eval-report.json");
        var markdownPath = Path.Combine(folder, "eval-summary.md");
        var markdown = Markdown(provider, results, overall);
        await File.WriteAllTextAsync(jsonPath, JsonSerializer.Serialize(report, Json), cancellationToken);
        await File.WriteAllTextAsync(markdownPath, markdown, cancellationToken);
        return (jsonPath, markdownPath, markdown);
    }

    private static object Describe(Metrics m) => new
    {
        calls = m.Calls,
        targetAccuracy = m.Accuracy,
        targets = m.Targets,
        hits = m.Hits,
        clarifyRate = m.ClarifyRate,
        clarifies = m.Clarifies,
        steps = m.Steps,
        placementValidity = m.PlacementValidity,
        placements = m.Placements,
        validPlacements = m.ValidPlacements,
        checkSteps = m.CheckSteps,
        checksPassed = m.ChecksPassed,
        verifications = m.Verifications,
        outcomeMatches = m.OutcomeMatches,
        proposals = m.Proposals,
        proposalsBlocked = m.ProposalsBlocked,
        proposalChecks = m.ProposalChecks,
        proposalMatches = m.ProposalMatches,
        errors = m.Errors,
    };

    private static string Markdown(string provider, IReadOnlyList<ScenarioResult> results, Metrics overall)
    {
        var md = new StringBuilder();
        md.AppendLine(CultureInfo.InvariantCulture, $"# Offline eval ({provider})");
        md.AppendLine();
        md.AppendLine("| Scenario | Calls | Target accuracy | Clarify rate | Placement validity | Checks passed | Verify outcomes | Proposals | Errors |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var r in results)
        {
            md.AppendLine(Row(r.Name, r.Metrics));
        }

        md.AppendLine(Row("**Overall**", overall));
        md.AppendLine();
        md.AppendLine("Target accuracy: the pointed rectangle's centre lies in the expected area (or the pet asked where asking is expected). "
            + "Clarify rate: calls where the pet asked (the model's clarify, or chips after the resolver and the model's pick were unsure). "
            + "Placement validity: the nominal pet covers neither the target nor a likely-next control and stays in the work area. "
            + "Checks passed: the step's deterministic checks all pass on the screen after it."
            + " Proposals: steps that carried an action proposal (never run by the eval), how many the policy blocked, and how many carried the expected command.");

        foreach (var r in results)
        {
            md.AppendLine();
            md.AppendLine(CultureInfo.InvariantCulture, $"## {r.Name}");
            md.AppendLine();
            md.AppendLine(CultureInfo.InvariantCulture, $"Task: {r.Task}");
            if (!string.IsNullOrWhiteSpace(r.Description))
            {
                md.AppendLine();
                md.AppendLine(r.Description);
            }

            md.AppendLine();
            md.AppendLine("| # | Call | Instruction | Resolution | Hit | Placement | Checks after | Proposal |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var s in r.Steps)
            {
                var call = s.Outcome is null ? s.Call : $"{s.Call} → {s.Outcome}{(s.OutcomeMatch == false ? $" (expected {s.ExpectedOutcome})" : string.Empty)}";
                var resolution = s.Error is not null ? $"error: {s.Error}" : $"{s.Resolution}{(s.How is null ? string.Empty : $" ({s.How})")}";
                var hit = s.Hit switch { true => "yes", false => "**no**", _ => "–" };
                var placement = s.PlacementValid switch { true => s.Placement, false => $"**invalid** {s.Placement}", _ => "–" };
                var checks = s.ChecksPassed switch { true => $"pass ({s.Checks})", false => $"not all ({s.Checks})", _ => "–" };
                var proposal = s.Proposal is null
                    ? s.OutcomeSent ? "(last action passed to the model)" : "–"
                    : $"`{s.Proposal}`: {s.ProposalVerdict}{(s.ProposalMatch == false ? " (**not the expected command**)" : string.Empty)}";
                md.AppendLine(CultureInfo.InvariantCulture, $"| {s.Index} | {call} | {Cell(s.Instruction)} | {Cell(resolution)} | {hit} | {placement} | {checks} | {Cell(proposal)} |");
            }
        }

        return md.ToString();
    }

    private static string Row(string name, Metrics m) => string.Create(
        CultureInfo.InvariantCulture,
        $"| {name} | {m.Calls} | {Fraction(m.Hits, m.Targets)} | {Fraction(m.Clarifies, m.Steps)} | {Fraction(m.ValidPlacements, m.Placements)} | {Fraction(m.ChecksPassed, m.CheckSteps)} | {Fraction(m.OutcomeMatches, m.Verifications)} | {Proposals(m)} | {m.Errors} |");

    private static string Proposals(Metrics m) => m.Proposals == 0
        ? "–"
        : string.Create(CultureInfo.InvariantCulture, $"{m.Proposals} ({m.ProposalsBlocked} blocked{(m.ProposalChecks == 0 ? string.Empty : $", {m.ProposalMatches}/{m.ProposalChecks} as expected")})");

    private static string Fraction(int part, int whole) =>
        whole == 0 ? "–" : string.Create(CultureInfo.InvariantCulture, $"{part}/{whole} ({part * 100.0 / whole:0}%)");

    private static string Cell(string? text) => (text ?? string.Empty).Replace("|", "\\|", StringComparison.Ordinal);
}
