using System.Text.Json.Serialization;
using Pet.Common.Perception;

namespace Pet.Common.Reasoning;

/// <summary>What kind of action the pet offers to do (M7, plan section 5.6).</summary>
[JsonConverter(typeof(WireEnumConverter<ActionKind>))]
public enum ActionKind
{
    /// <summary>Run one PowerShell command line (<see cref="ActionProposal.Command"/>).</summary>
    Run,

    /// <summary>Query or manage a Windows service with one service cmdlet (<see cref="ActionProposal.Command"/>).</summary>
    Service,

    /// <summary>Operate the control the step points at through UI Automation (Invoke, Toggle or SetValue; never synthetic input).</summary>
    Invoke,
}

/// <summary>Which UI Automation pattern an <see cref="ActionKind.Invoke"/> proposal uses.</summary>
[JsonConverter(typeof(WireEnumConverter<InvokeKind>))]
public enum InvokeKind
{
    /// <summary>InvokePattern.Invoke (a button, a link, a menu item).</summary>
    Click,

    /// <summary>TogglePattern.Toggle (a checkbox, a toggle switch).</summary>
    Toggle,

    /// <summary>ValuePattern.SetValue with <see cref="ActionProposal.Value"/> (an edit box).</summary>
    SetValue,
}

/// <summary>The model's honest estimate of how much could go wrong.</summary>
[JsonConverter(typeof(WireEnumConverter<ActionRisk>))]
public enum ActionRisk
{
    /// <summary>Read-only or trivially undone.</summary>
    Low,

    /// <summary>Changes something the user can undo.</summary>
    Medium,

    /// <summary>Changes something that is hard to undo, or system-wide.</summary>
    High,
}

/// <summary>What became of a proposal.</summary>
[JsonConverter(typeof(WireEnumConverter<ActionDecision>))]
public enum ActionDecision
{
    /// <summary>The user approved the exact text and it ran.</summary>
    Allowed,

    /// <summary>The user declined; the step stays a manual step.</summary>
    Denied,

    /// <summary>The user edited the text, the policy checked it again, and the edited text ran.</summary>
    Edited,

    /// <summary>The policy refused it (deny list, actions off, no runner); approval cannot override this.</summary>
    Blocked,
}

/// <summary>
/// An action the pet offers to perform for a step (M7). It never runs on its own: the user approves this exact action in
/// a card, and the approved text is the executed text. The step that carries it still has its human instruction, so the
/// user can always do it by hand instead. Values are untrusted until <c>Pet.Reasoning.ResponseParser</c> validated them;
/// <c>Pet.Privacy.ActionPolicy</c> decides whether it may be offered at all.
/// </summary>
public sealed record ActionProposal
{
    /// <summary>run | service | invoke.</summary>
    [JsonPropertyName("kind")]
    public ActionKind Kind { get; init; }

    /// <summary>The exact PowerShell command line (run and service); null for invoke.</summary>
    [JsonPropertyName("command")]
    public string? Command { get; init; }

    /// <summary>Where the command runs (run and service); null means the user profile folder.</summary>
    [JsonPropertyName("working_directory")]
    public string? WorkingDirectory { get; init; }

    /// <summary>True when the command needs administrator rights (the UAC prompt is the user's second approval).</summary>
    [JsonPropertyName("needs_elevation")]
    public bool NeedsElevation { get; init; }

    /// <summary>Why the pet offers this, one sentence for the card.</summary>
    [JsonPropertyName("why")]
    public string Why { get; init; } = string.Empty;

    /// <summary>What should be true afterwards (the same contract as a step's expected result).</summary>
    [JsonPropertyName("expected")]
    public ExpectedResult Expected { get; init; } = new();

    /// <summary>low | medium | high.</summary>
    [JsonPropertyName("risk")]
    public ActionRisk Risk { get; init; }

    /// <summary>Which pattern an invoke uses; null for run and service.</summary>
    [JsonPropertyName("invoke_kind")]
    public InvokeKind? InvokeKind { get; init; }

    /// <summary>The text an invoke of kind set_value writes; null otherwise.</summary>
    [JsonPropertyName("value")]
    public string? Value { get; init; }

    /// <summary>
    /// The element an invoke operates on, filled by the engine from the step's resolved target just before it runs (never
    /// from the model, never serialized).
    /// </summary>
    [JsonIgnore]
    public ActionElement? Element { get; init; }

    /// <summary>
    /// The text the card shows and the audit log names: the command line, or "toggle 'Word wrap'" for an invoke.
    /// </summary>
    public string Display => Kind == ActionKind.Invoke
        ? $"{WireEnum<InvokeKind>.ToWire(InvokeKind ?? Reasoning.InvokeKind.Click)} '{Element?.Label ?? "the highlighted control"}'"
            + (Reasoning.InvokeKind.SetValue == InvokeKind && Value is not null ? $" = \"{Value}\"" : string.Empty)
        : Command ?? string.Empty;

    /// <summary>
    /// An invoke proposal for the control a manual step points at ("Do it for me"), or null when the control offers no
    /// suitable pattern. Toggle wins for a toggle-able control, SetValue for a type step with text, Invoke otherwise.
    /// </summary>
    /// <param name="step">The manual step.</param>
    /// <param name="element">The resolved target element and its patterns.</param>
    public static ActionProposal? ForElement(StepResponse step, UiElementInfo element)
    {
        var patterns = element.Patterns;
        InvokeKind? kind = step.Action == StepAction.Type && !string.IsNullOrEmpty(step.ActionDetail) && patterns.Contains("Value")
            ? Reasoning.InvokeKind.SetValue
            : patterns.Contains("Toggle") ? Reasoning.InvokeKind.Toggle
            : patterns.Contains("Invoke") ? Reasoning.InvokeKind.Click
            : null;
        return kind is null || !element.Enabled
            ? null
            : new ActionProposal
            {
                Kind = ActionKind.Invoke,
                InvokeKind = kind,
                Value = kind == Reasoning.InvokeKind.SetValue ? step.ActionDetail : null,
                Why = "You asked me to do this step for you.",
                Expected = step.Expected,
                Risk = ActionRisk.Low,
            };
    }
}

/// <summary>The UI element an invoke proposal acts on, as the engine resolved it.</summary>
/// <param name="Id">Its stable id.</param>
/// <param name="Window">The top-level window it lives in (zero when unknown).</param>
/// <param name="Label">What it is called on screen.</param>
/// <param name="WindowTitle">That window's title, for the card ("Click 'Background' in Settings"); null when unknown.</param>
public sealed record ActionElement(ElementRef Id, nint Window, string Label, string? WindowTitle = null);

/// <summary>
/// What happened when a proposal was decided (and maybe run), as the model sees it in the next verify and plan calls and
/// as the card shows it. Output is capped (<see cref="MaxStdout"/>, <see cref="MaxStderr"/>); the audit log records only
/// its size.
/// </summary>
public sealed record ActionOutcome
{
    /// <summary>Most stdout characters kept.</summary>
    public const int MaxStdout = 4096;

    /// <summary>Most stderr characters kept.</summary>
    public const int MaxStderr = 2048;

    /// <summary>run | service | invoke.</summary>
    [JsonPropertyName("kind")]
    public ActionKind Kind { get; init; }

    /// <summary>The text that ran (or was refused): the command line, or the invoke's description.</summary>
    [JsonPropertyName("command")]
    public string Command { get; init; } = string.Empty;

    /// <summary>allowed | denied | edited | blocked.</summary>
    [JsonPropertyName("decision")]
    public ActionDecision Decision { get; init; }

    /// <summary>The process exit code (0 for a successful invoke); null when nothing ran or it was killed.</summary>
    [JsonPropertyName("exit_code")]
    public int? ExitCode { get; init; }

    /// <summary>Standard output, at most <see cref="MaxStdout"/> characters.</summary>
    [JsonPropertyName("stdout")]
    public string Stdout { get; init; } = string.Empty;

    /// <summary>Standard error (or why it failed), at most <see cref="MaxStderr"/> characters.</summary>
    [JsonPropertyName("stderr")]
    public string Stderr { get; init; } = string.Empty;

    /// <summary>How long it ran.</summary>
    [JsonPropertyName("duration_ms")]
    [JsonConverter(typeof(MillisecondsJsonConverter))]
    public TimeSpan Duration { get; init; }

    /// <summary>True when the hard timeout killed it.</summary>
    [JsonPropertyName("timed_out")]
    public bool TimedOut { get; init; }

    /// <summary>Bytes of output before capping (for the audit log, which never records the text).</summary>
    [JsonIgnore]
    public long OutputBytes { get; init; }

    /// <summary>True when it ran and exited with code 0 in time.</summary>
    [JsonIgnore]
    public bool Succeeded => ExitCode == 0 && !TimedOut;

    /// <summary>Keeps the last <paramref name="max"/> characters of <paramref name="text"/> (the end says how it went).</summary>
    public static string Cap(string text, int max) =>
        text.Length <= max ? text : "…" + text[^(max - 1)..];

    /// <summary>One line for the step history ("Ran (approved): Get-Service … → exit 0 in 0.8 s").</summary>
    public string Describe()
    {
        var verb = Decision switch
        {
            ActionDecision.Denied => "Declined by the user",
            ActionDecision.Blocked => "Refused by the safety policy",
            ActionDecision.Edited => "The pet ran (edited and approved by the user)",
            _ => "The pet ran (approved by the user)",
        };
        var result = Decision is ActionDecision.Denied or ActionDecision.Blocked ? string.Empty
            : TimedOut ? " → timed out and was stopped"
            : ExitCode is { } code ? $" → exit {code} in {Duration.TotalSeconds:0.0} s"
            : " → stopped before it finished";
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{verb}: {Command}{result}");
    }
}
