using System.Globalization;
using Pet.Common.Geometry;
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

    /// <summary>The verification system prompt.</summary>
    public static string VerifySystemPrompt => Prompts.VerifySystem;

    /// <summary>The chat system prompt.</summary>
    public static string ChatSystemPrompt => Prompts.ChatSystem;

    /// <summary>The context sent before the person's new message: their local time and locale.</summary>
    public static string BuildChatContext(ChatRequest request) =>
        Prompts.Fill(Prompts.ChatContextTemplate, new Dictionary<string, string>
        {
            ["now"] = request.Now.ToString("dddd yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture),
            ["locale"] = request.Locale,
        });

    /// <summary>The user-turn text of a planning call, in plan section 6.2 order.</summary>
    public string BuildPlanText(PlanRequest request)
    {
        var area = request.Screen.Area;
        return Prompts.Fill(Prompts.UserTemplate, new Dictionary<string, string>
        {
            ["task"] = request.Task.Trim(),
            ["history"] = History(request.History),
            ["scope"] = request.ScopeLabel,
            ["locale"] = request.Locale,
            ["screen"] = ScreenPacker.Pack(request.Screen, screenBudgetBytes).Json,
            ["area"] = Invariant($"[{area.Left}, {area.Top}, {area.Right}, {area.Bottom}]"),
            ["image_size"] = Invariant($"{request.Image.Size.Width}×{request.Image.Size.Height}"),
            ["last_outcome"] = string.IsNullOrWhiteSpace(request.LastOutcome) ? "(nothing to report)" : request.LastOutcome.Trim(),
            ["actions"] = Actions(request),
            ["action_outcome"] = DescribeOutcome(request.ActionOutcome),
        });
    }

    /// <summary>The user-turn text of a verification call: task, history, the step as shown, the trigger, then the screen.</summary>
    public string BuildVerifyText(VerifyRequest request)
    {
        // A dialog close-up shows its own area; points in the reply are fractions of that area.
        var area = request.ImageArea ?? request.Screen.Area;
        var step = request.Step;
        var checks = step.Expected.Checks.Count == 0
            ? "(none)"
            : string.Join('\n', step.Expected.Checks.Select(c => "- " + DescribeCheck(c)));
        return Prompts.Fill(Prompts.VerifyUserTemplate, new Dictionary<string, string>
        {
            ["task"] = request.Task.Trim(),
            ["history"] = History(request.History),
            ["instruction"] = step.Instruction.Trim(),
            ["action"] = WireEnum<StepAction>.ToWire(step.Action) + (string.IsNullOrWhiteSpace(step.ActionDetail) ? string.Empty : $" ({step.ActionDetail.Trim()})"),
            ["target"] = step.Target is { Kind: not TargetKind.None } target
                ? $"{WireEnum<TargetKind>.ToWire(target.Kind)} \"{target.Text ?? target.ElementId ?? "point"}\""
                : "none",
            ["expected"] = string.IsNullOrWhiteSpace(step.Expected.Description) ? "(not stated)" : step.Expected.Description.Trim(),
            ["checks"] = checks,
            ["trigger"] = request.Trigger,
            ["scope"] = request.ScopeLabel,
            ["locale"] = request.Locale,
            ["screen"] = ScreenPacker.Pack(request.Screen, screenBudgetBytes).Json,
            ["area"] = Invariant($"[{area.Left}, {area.Top}, {area.Right}, {area.Bottom}]"),
            ["image_size"] = Invariant($"{request.Image.Size.Width}×{request.Image.Size.Height}"),
            ["image_note"] = request.ImageArea is null ? string.Empty : Prompts.VerifyDialogNote,
            ["action_outcome"] = DescribeOutcome(request.ActionOutcome),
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

    /// <summary>The user-turn text of a clarifying call: candidates with their rectangles, then what the one or two images show.</summary>
    public string BuildClarifyText(ClarifyRequest request)
    {
        var cropNote = request is { Crop: { } crop, CropArea: { } cropArea }
            ? Prompts.Fill(Prompts.ClarifyCropNote, new Dictionary<string, string>
            {
                ["crop_area"] = Rect(cropArea),
                ["crop_size"] = Invariant($"{crop.Size.Width}×{crop.Size.Height}"),
            })
            : Prompts.ClarifyNoCropNote;
        return Prompts.Fill(Prompts.ClarifyUserTemplate, new Dictionary<string, string>
        {
            ["task"] = request.Task.Trim(),
            ["instruction"] = request.Instruction.Trim(),
            ["candidates"] = string.Join('\n', request.Candidates.Select(c => c.Rect is { } rect ? $"- id {c.Id}: {c.Label} {Rect(rect)}" : $"- id {c.Id}: {c.Label}")),
            ["screen"] = ScreenPacker.Pack(request.Screen, screenBudgetBytes).Json,
            ["area"] = Rect(request.Screen.Area),
            ["image_size"] = Invariant($"{request.Image.Size.Width}×{request.Image.Size.Height}"),
            ["crop_note"] = cropNote,
        });
    }

    /// <summary>What the planning call may propose (M7), as the user turn says it.</summary>
    public static string Actions(PlanRequest request) => request switch
    {
        { ActionsEnabled: false } => "disabled. Set \"proposal\" to null.",
        { UiInvokeEnabled: true } => "enabled for run, service and invoke proposals (operating controls is allowed).",
        _ => "enabled for run and service proposals (operating controls is not allowed: no invoke).",
    };

    /// <summary>
    /// What became of the last action proposal, for the model: "(none)", or the outcome's one-line description followed by
    /// its captured output (already capped by <see cref="ActionOutcome"/>).
    /// </summary>
    public static string DescribeOutcome(ActionOutcome? outcome)
    {
        if (outcome is null)
        {
            return "(none)";
        }

        var text = new System.Text.StringBuilder(outcome.Describe());
        if (!string.IsNullOrWhiteSpace(outcome.Stdout))
        {
            text.Append("\nstdout:\n").Append(outcome.Stdout.TrimEnd());
        }

        if (!string.IsNullOrWhiteSpace(outcome.Stderr))
        {
            text.Append(outcome.Decision == ActionDecision.Blocked ? "\nreason: " : "\nstderr:\n").Append(outcome.Stderr.TrimEnd());
        }

        return text.ToString();
    }

    private static string Rect(PixelRect r) => Invariant($"[{r.Left}, {r.Top}, {r.Right}, {r.Bottom}]");

    private static string History(IReadOnlyList<string> history) =>
        history.Count == 0 ? "(none yet)" : string.Join('\n', history.Select((line, i) => $"{i + 1}. {line}"));

    private static string DescribeCheck(ExpectedCheck check)
    {
        var parts = new List<string> { check.Type };
        if (!string.IsNullOrWhiteSpace(check.Name))
        {
            parts.Add($"name \"{check.Name.Trim()}\"");
        }

        if (!string.IsNullOrWhiteSpace(check.ControlType))
        {
            parts.Add($"control_type {check.ControlType.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(check.Text))
        {
            parts.Add($"text \"{check.Text.Trim()}\"");
        }

        return string.Join(", ", parts);
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
