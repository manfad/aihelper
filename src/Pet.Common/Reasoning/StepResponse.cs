using System.Text.Json.Serialization;

namespace Pet.Common.Reasoning;

/// <summary>What kind of answer the model gave (plan section 5.2).</summary>
[JsonConverter(typeof(WireEnumConverter<StepStatus>))]
public enum StepStatus
{
    /// <summary>One step for the user to perform.</summary>
    Step,

    /// <summary>The model needs the user to answer <see cref="StepResponse.Question"/> first.</summary>
    Clarify,

    /// <summary>The task is done.</summary>
    Complete,

    /// <summary>The model cannot help with this task (or declined); <see cref="StepResponse.Instruction"/> says why.</summary>
    CannotHelp,
}

/// <summary>How the target of a step is identified.</summary>
[JsonConverter(typeof(WireEnumConverter<TargetKind>))]
public enum TargetKind
{
    /// <summary>An element id from the current screen model.</summary>
    Uia,

    /// <summary>Visible text (an element name, later OCR).</summary>
    Text,

    /// <summary>A normalized point inside the scope area.</summary>
    Point,

    /// <summary>Nothing to point at (wait, look, press a key).</summary>
    None,
}

/// <summary>What the user is asked to do.</summary>
[JsonConverter(typeof(WireEnumConverter<StepAction>))]
public enum StepAction
{
    /// <summary>Left click.</summary>
    Click,

    /// <summary>Double click.</summary>
    DoubleClick,

    /// <summary>Right click.</summary>
    RightClick,

    /// <summary>Type text (see <see cref="StepResponse.ActionDetail"/>).</summary>
    Type,

    /// <summary>Scroll.</summary>
    Scroll,

    /// <summary>Press a key or shortcut.</summary>
    PressKey,

    /// <summary>Wait for something to happen.</summary>
    Wait,

    /// <summary>Just look (read something).</summary>
    Look,
}

/// <summary>
/// One step from the model: the step contract of plan section 5.2. Values are untrusted until
/// <c>Pet.Reasoning.ResponseParser</c> validated them; the engine still re-checks targets against the screen.
/// </summary>
public sealed record StepResponse
{
    /// <summary>step | clarify | complete | cannot_help.</summary>
    [JsonPropertyName("status")]
    public StepStatus Status { get; init; }

    /// <summary>The short sentence shown on the step card (or the reason for cannot_help, or the closing line).</summary>
    [JsonPropertyName("instruction")]
    public string Instruction { get; init; } = string.Empty;

    /// <summary>Why this step (tooltip).</summary>
    [JsonPropertyName("why")]
    public string? Why { get; init; }

    /// <summary>Where the step happens; null or kind none when there is nothing to point at.</summary>
    [JsonPropertyName("target")]
    public TargetSpec? Target { get; init; }

    /// <summary>What the user does.</summary>
    [JsonPropertyName("action")]
    public StepAction Action { get; init; }

    /// <summary>Extra detail for the action (text to type, key to press).</summary>
    [JsonPropertyName("action_detail")]
    public string? ActionDetail { get; init; }

    /// <summary>What should be true after the user acted (checked in M3).</summary>
    [JsonPropertyName("expected")]
    public ExpectedResult Expected { get; init; } = new();

    /// <summary>The question when status is clarify.</summary>
    [JsonPropertyName("question")]
    public string? Question { get; init; }

    /// <summary>Answer chips when status is clarify.</summary>
    [JsonPropertyName("options")]
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Rough progress through the task.</summary>
    [JsonPropertyName("progress")]
    public StepProgress? Progress { get; init; }

    /// <summary>
    /// An action the pet offers to do for this step (M7), or null. The instruction stays the manual way to do it; the
    /// proposal runs only after the user approves it in a card, and only while actions are enabled.
    /// </summary>
    [JsonPropertyName("proposal")]
    public ActionProposal? Proposal { get; init; }

    /// <summary>A cannot_help answer carrying <paramref name="explanation"/> (used for refusals).</summary>
    public static StepResponse Declined(string explanation) => new()
    {
        Status = StepStatus.CannotHelp,
        Instruction = explanation,
        Action = StepAction.Look,
        Target = new TargetSpec { Kind = TargetKind.None },
    };
}

/// <summary>Where a step happens (plan section 5.2).</summary>
public sealed record TargetSpec
{
    /// <summary>uia | text | point | none.</summary>
    [JsonPropertyName("kind")]
    public TargetKind Kind { get; init; }

    /// <summary>Element id from the current screen model (kind uia).</summary>
    [JsonPropertyName("element_id")]
    public string? ElementId { get; init; }

    /// <summary>Visible text of the target (kind text; also a hint for uia).</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>Normalized 0–1 point inside the scope area (kind point).</summary>
    [JsonPropertyName("point")]
    public NormalizedPoint? Point { get; init; }

    /// <summary>Window id (<c>w1</c>, ...) from the screen model, when known.</summary>
    [JsonPropertyName("window_id")]
    public string? WindowId { get; init; }

    /// <summary>The model's confidence 0–1 that this is the right target.</summary>
    [JsonPropertyName("confidence")]
    public double Confidence { get; init; }
}

/// <summary>A point inside the scope area, 0–1 on both axes (0,0 is the top-left).</summary>
/// <param name="X">Horizontal fraction.</param>
/// <param name="Y">Vertical fraction.</param>
public sealed record NormalizedPoint([property: JsonPropertyName("x")] double X, [property: JsonPropertyName("y")] double Y);

/// <summary>The expected outcome of a step.</summary>
public sealed record ExpectedResult
{
    /// <summary>One sentence for the user.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Deterministic checks for the verifier (M3).</summary>
    [JsonPropertyName("checks")]
    public IReadOnlyList<ExpectedCheck> Checks { get; init; } = [];
}

/// <summary>
/// One deterministic check (plan section 5.3). <see cref="Type"/> is one of <see cref="KnownTypes"/>:
/// <list type="bullet">
/// <item><c>element_exists</c> / <c>element_gone</c>: a control named <see cref="Name"/> (optionally of
/// <see cref="ControlType"/>) is / is no longer visible.</item>
/// <item><c>element_toggled</c> / <c>element_selected</c>: that control is toggled on (<see cref="Text"/> "off" asks for
/// off) / selected.</item>
/// <item><c>window_title_contains</c>: the foreground window's title contains <see cref="Text"/>.</item>
/// <item><c>window_appeared</c>: a window whose title contains <see cref="Text"/> is open that was not open before.</item>
/// <item><c>foreground_process</c>: the foreground window belongs to the process named <see cref="Text"/>.</item>
/// <item><c>value_equals</c>: the edit box named <see cref="Name"/> holds <see cref="Text"/>.</item>
/// <item><c>text_present</c>: <see cref="Text"/> is visible on screen (needs OCR, so it is "unknown" until M4).</item>
/// </list>
/// </summary>
public sealed record ExpectedCheck
{
    /// <summary>The check types the verifier understands.</summary>
    public static IReadOnlyList<string> KnownTypes { get; } =
    [
        "element_exists",
        "element_gone",
        "element_toggled",
        "element_selected",
        "window_title_contains",
        "window_appeared",
        "foreground_process",
        "value_equals",
        "text_present",
    ];

    /// <summary>Check type.</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Element name for element checks.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>UIA control type for element checks.</summary>
    [JsonPropertyName("control_type")]
    public string? ControlType { get; init; }

    /// <summary>Text for title / process / value / text checks.</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }
}

/// <summary>Rough progress: steps done and the estimated total.</summary>
/// <param name="Done">Steps completed so far.</param>
/// <param name="EstimatedTotal">Estimated number of steps for the whole task.</param>
public sealed record StepProgress(
    [property: JsonPropertyName("done")] int Done,
    [property: JsonPropertyName("estimated_total")] int EstimatedTotal);
