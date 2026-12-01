using System.Globalization;
using System.Text.Json;
using Pet.Common.Reasoning;

namespace Pet.Reasoning;

/// <summary>The outcome of parsing a model reply: a value, or a precise error for the repair call.</summary>
/// <typeparam name="T">The parsed type.</typeparam>
/// <param name="Value">The parsed value when <see cref="Error"/> is null.</param>
/// <param name="Error">What was wrong, with JSON paths, or null on success.</param>
public sealed record ParseResult<T>(T? Value, string? Error)
    where T : class
{
    /// <summary>True when parsing and validation succeeded.</summary>
    public bool Ok => Error is null && Value is not null;
}

/// <summary>
/// Parses and validates model replies by hand with System.Text.Json (plan section 6.2: never trust the model). Unknown
/// properties are ignored; missing or wrong required ones, bad enum values and out-of-range numbers are errors with a
/// JSON path, so the repair call can say exactly what to fix.
/// </summary>
public static class ResponseParser
{
    private const int MaxReportedErrors = 6;

    /// <summary>Parses a step reply (<see cref="StepResponse"/>).</summary>
    public static ParseResult<StepResponse> ParseStep(string? text)
    {
        if (!TryParseObject(text, out var root, out var error))
        {
            return new ParseResult<StepResponse>(null, error);
        }

        var v = new Validator();
        return v.Result(ParseStepObject(v, root, "$"));
    }

    /// <summary>
    /// Parses a verify reply (<see cref="VerifyResponse"/>, schema <see cref="VerifySchema"/>). <c>next_step</c> must be a
    /// valid step when the outcome is off_route or error_dialog, and is dropped for verified and not_yet.
    /// </summary>
    public static ParseResult<VerifyResponse> ParseVerify(string? text)
    {
        if (!TryParseObject(text, out var root, out var error))
        {
            return new ParseResult<VerifyResponse>(null, error);
        }

        var v = new Validator();
        var outcome = v.Enum<VerifyOutcome>(root, "outcome", "$", required: true) ?? VerifyOutcome.NotYet;
        var explanation = v.String(root, "explanation", "$", required: true) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(explanation))
        {
            v.Add("$.explanation", "must not be empty");
        }

        var needsStep = outcome is VerifyOutcome.OffRoute or VerifyOutcome.ErrorDialog;
        StepResponse? next = null;
        if (v.Object(root, "next_step", "$", required: needsStep) is { } nextStep && needsStep)
        {
            next = ParseStepObject(v, nextStep, "$.next_step");
        }

        return v.Result(new VerifyResponse { Outcome = outcome, Explanation = explanation.Trim(), NextStep = next });
    }

    /// <summary>Reads one step object at <paramref name="path"/>, collecting errors in <paramref name="v"/>.</summary>
    private static StepResponse ParseStepObject(Validator v, JsonElement root, string path)
    {
        var status = v.Enum<StepStatus>(root, "status", path, required: true) ?? StepStatus.Step;
        var instruction = v.String(root, "instruction", path, required: true) ?? string.Empty;
        if (status != StepStatus.Clarify && string.IsNullOrWhiteSpace(instruction))
        {
            v.Add($"{path}.instruction", "must not be empty");
        }

        var isStep = status == StepStatus.Step;
        var action = v.Enum<StepAction>(root, "action", path, required: isStep) ?? StepAction.Look;
        var target = ParseTarget(v, root, path, required: isStep);
        var question = v.String(root, "question", path, required: false);
        if (status == StepStatus.Clarify && string.IsNullOrWhiteSpace(question))
        {
            v.Add($"{path}.question", "must be a non-empty question when status is \"clarify\"");
        }

        return new StepResponse
        {
            Status = status,
            Instruction = instruction.Trim(),
            Why = v.String(root, "why", path, required: false),
            Target = target,
            Action = action,
            ActionDetail = v.String(root, "action_detail", path, required: false),
            Expected = ParseExpected(v, root, path),
            Question = question,
            Options = v.Strings(root, "options", path),
            Progress = ParseProgress(v, root, path),

            // Only a step can be done for the user; a proposal on clarify / complete / cannot_help is dropped.
            Proposal = isStep ? ParseProposal(v, root, path, target) : null,
        };
    }

    /// <summary>
    /// Reads the optional proposal (M7). Run and service need one complete, single-line command (no line breaks: one
    /// command per step, and no backtick continuation that would hide a second line from the card); invoke needs an
    /// invoke_kind, a value for set_value, and a uia target to act on. The safety policy runs later, in the engine.
    /// </summary>
    private static ActionProposal? ParseProposal(Validator v, JsonElement root, string parent, TargetSpec? target)
    {
        if (v.Object(root, "proposal", parent, required: false) is not { } proposal)
        {
            return null;
        }

        var path = $"{parent}.proposal";
        var kind = v.Enum<ActionKind>(proposal, "kind", path, required: true) ?? ActionKind.Run;
        var command = v.String(proposal, "command", path, required: kind != ActionKind.Invoke)?.Trim();
        var invokeKind = v.Enum<InvokeKind>(proposal, "invoke_kind", path, required: kind == ActionKind.Invoke);
        var value = v.ValueString(proposal, "value", path);
        var why = v.String(proposal, "why", path, required: true) ?? string.Empty;
        if (kind != ActionKind.Invoke)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                v.Add($"{path}.command", $"must be the complete command line when kind is \"{WireEnum<ActionKind>.ToWire(kind)}\"");
            }
            else if (command.IndexOfAny(['\r', '\n']) >= 0)
            {
                v.Add($"{path}.command", "must be a single line (one command per step)");
            }
        }
        else
        {
            if (invokeKind == InvokeKind.SetValue && value is null)
            {
                v.Add($"{path}.value", "is required when invoke_kind is \"set_value\"");
            }

            if (target is not { Kind: TargetKind.Uia })
            {
                v.Add($"{path}.kind", "\"invoke\" needs the step's target to be kind \"uia\" (an element id to act on)");
            }
        }

        return new ActionProposal
        {
            Kind = kind,
            Command = kind == ActionKind.Invoke ? null : command,
            WorkingDirectory = kind == ActionKind.Invoke ? null : v.String(proposal, "working_directory", path, required: false),
            NeedsElevation = kind != ActionKind.Invoke && (v.Bool(proposal, "needs_elevation", path, required: true) ?? false),
            Why = why.Trim(),
            Expected = ParseExpected(v, proposal, path),
            Risk = v.Enum<ActionRisk>(proposal, "risk", path, required: true) ?? ActionRisk.High,
            InvokeKind = kind == ActionKind.Invoke ? invokeKind : null,
            Value = kind == ActionKind.Invoke && invokeKind == InvokeKind.SetValue ? value : null,
        };
    }

    /// <summary>Parses a clarify reply (<see cref="ClarifyResponse"/>, schema <see cref="ClarifySchema"/>).</summary>
    public static ParseResult<ClarifyResponse> ParseClarify(string? text)
    {
        if (!TryParseObject(text, out var root, out var error))
        {
            return new ParseResult<ClarifyResponse>(null, error);
        }

        var v = new Validator();
        var chosen = v.String(root, "chosen_id", "$", required: false);
        var confidence = v.Number(root, "confidence", "$", required: chosen is not null, 0, 1) ?? 0;
        var question = v.String(root, "question", "$", required: false);
        if (string.IsNullOrWhiteSpace(chosen) && string.IsNullOrWhiteSpace(question))
        {
            v.Add("$", "set either \"chosen_id\" or \"question\"");
        }

        return v.Result(new ClarifyResponse
        {
            ChosenId = string.IsNullOrWhiteSpace(chosen) ? null : chosen,
            Confidence = confidence,
            Question = question,
            Options = v.Strings(root, "options", "$"),
        });
    }

    /// <summary>Validates a chat reply: a non-empty reply, a known action, and an argument when the action needs one.</summary>
    public static ParseResult<ChatReply> ParseChat(string? text)
    {
        if (!TryParseObject(text, out var root, out var error))
        {
            return new ParseResult<ChatReply>(null, error);
        }

        var v = new Validator();
        var reply = v.String(root, "reply", "$", required: true) ?? string.Empty;
        var action = v.Enum<ChatAction>(root, "action", "$", required: true) ?? ChatAction.None;
        var argument = v.String(root, "argument", "$", required: false) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reply))
        {
            v.Add("$.reply", "must not be empty");
        }

        if (action != ChatAction.None && string.IsNullOrWhiteSpace(argument))
        {
            v.Add("$.argument", $"must say what to {(action == ChatAction.Guide ? "guide" : "play")}");
        }

        return v.Result(new ChatReply { Text = reply.Trim(), Action = action, Argument = action == ChatAction.None ? string.Empty : argument.Trim() });
    }

    private static TargetSpec? ParseTarget(Validator v, JsonElement root, string parent, bool required)
    {
        if (v.Object(root, "target", parent, required) is not { } target)
        {
            return null;
        }

        var path = $"{parent}.target";
        var kind = v.Enum<TargetKind>(target, "kind", path, required: true) ?? TargetKind.None;
        var pointed = kind != TargetKind.None;
        var spec = new TargetSpec
        {
            Kind = kind,
            ElementId = v.String(target, "element_id", path, required: false),
            Text = v.String(target, "text", path, required: false),
            // A point is only meaningful for kind "point"; models sometimes echo pixel coordinates alongside a uia or text
            // target, and that must not fail an otherwise valid step (seen in a live call).
            Point = kind == TargetKind.Point ? ParsePoint(v, target, path, required: true) : null,
            WindowId = v.String(target, "window_id", path, required: false),
            Confidence = v.Number(target, "confidence", path, required: pointed, 0, 1) ?? 0,
        };

        if (kind == TargetKind.Uia && string.IsNullOrWhiteSpace(spec.ElementId))
        {
            v.Add($"{path}.element_id", "is required when kind is \"uia\" (copy an id from the element list)");
        }

        if (kind == TargetKind.Text && string.IsNullOrWhiteSpace(spec.Text))
        {
            v.Add($"{path}.text", "is required when kind is \"text\"");
        }

        return spec;
    }

    private static NormalizedPoint? ParsePoint(Validator v, JsonElement target, string path, bool required)
    {
        if (v.Object(target, "point", path, required) is not { } point)
        {
            return null;
        }

        var x = v.Number(point, "x", $"{path}.point", required: true, 0, 1);
        var y = v.Number(point, "y", $"{path}.point", required: true, 0, 1);
        return x is { } px && y is { } py ? new NormalizedPoint(px, py) : null;
    }

    private static ExpectedResult ParseExpected(Validator v, JsonElement root, string parent)
    {
        if (v.Object(root, "expected", parent, required: false) is not { } expected)
        {
            return new ExpectedResult();
        }

        var path = $"{parent}.expected";
        var checks = new List<ExpectedCheck>();
        if (v.Array(expected, "checks", path) is { } array)
        {
            var index = 0;
            foreach (var item in array.EnumerateArray())
            {
                var itemPath = $"{path}.checks[{index++}]";
                if (item.ValueKind != JsonValueKind.Object)
                {
                    v.Add(itemPath, "must be an object");
                    continue;
                }

                var type = v.String(item, "type", itemPath, required: true) ?? string.Empty;
                if (type.Length > 0 && !ExpectedCheck.KnownTypes.Contains(type, StringComparer.Ordinal))
                {
                    v.Add($"{itemPath}.type", $"\"{type}\" is not one of {string.Join(", ", ExpectedCheck.KnownTypes)}");
                }

                checks.Add(new ExpectedCheck
                {
                    Type = type,
                    Name = v.String(item, "name", itemPath, required: false),
                    ControlType = v.String(item, "control_type", itemPath, required: false),
                    Text = v.String(item, "text", itemPath, required: false),
                });
            }
        }

        return new ExpectedResult
        {
            Description = v.String(expected, "description", path, required: false) ?? string.Empty,
            Checks = checks,
        };
    }

    private static StepProgress? ParseProgress(Validator v, JsonElement root, string parent)
    {
        if (v.Object(root, "progress", parent, required: false) is not { } progress)
        {
            return null;
        }

        var done = v.Number(progress, "done", $"{parent}.progress", required: true, 0, 1000);
        var total = v.Number(progress, "estimated_total", $"{parent}.progress", required: true, 0, 1000);
        return done is { } d && total is { } t ? new StepProgress((int)d, (int)t) : null;
    }

    /// <summary>Finds the JSON object in a reply (tolerating code fences or stray prose around it).</summary>
    private static bool TryParseObject(string? text, out JsonElement root, out string error)
    {
        root = default;
        error = string.Empty;
        var trimmed = text?.Trim() ?? string.Empty;
        var start = trimmed.IndexOf('{', StringComparison.Ordinal);
        var end = trimmed.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            error = "the reply contains no JSON object";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(trimmed[start..(end + 1)]);
            root = document.RootElement.Clone();
            return true;
        }
        catch (JsonException ex)
        {
            error = $"the reply is not valid JSON ({ex.Message})";
            return false;
        }
    }

    /// <summary>Reads fields and collects errors with their JSON paths.</summary>
    private sealed class Validator
    {
        private readonly List<string> _errors = [];

        public void Add(string path, string problem) => _errors.Add($"{path}: {problem}");

        public ParseResult<T> Result<T>(T value)
            where T : class =>
            _errors.Count == 0
                ? new ParseResult<T>(value, null)
                : new ParseResult<T>(null, string.Join("; ", _errors.Take(MaxReportedErrors))
                    + (_errors.Count > MaxReportedErrors ? $" (and {_errors.Count - MaxReportedErrors} more)" : string.Empty));

        public string? String(JsonElement obj, string name, string path, bool required)
        {
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                if (required)
                {
                    Add($"{path}.{name}", "is required");
                }

                return null;
            }

            if (value.ValueKind != JsonValueKind.String)
            {
                Add($"{path}.{name}", $"must be a string, got {Describe(value)}");
                return null;
            }

            // The schema has no nullable strings (see StepSchema), so an optional text that is absent arrives as "".
            var text = value.GetString();
            return !required && string.IsNullOrEmpty(text) ? null : text;
        }

        /// <summary>A string where "" is a real value (set_value clearing a field), so it stays nullable in the schema.</summary>
        public string? ValueString(JsonElement obj, string name, string path) =>
            obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : String(obj, name, path, required: false);

        public T? Enum<T>(JsonElement obj, string name, string path, bool required)
            where T : struct, System.Enum
        {
            var text = String(obj, name, path, required);
            if (text is null)
            {
                return null;
            }

            if (WireEnum<T>.TryParse(text, out var parsed))
            {
                return parsed;
            }

            Add($"{path}.{name}", $"\"{text}\" is not one of {string.Join(", ", WireEnum<T>.All)}");
            return null;
        }

        public bool? Bool(JsonElement obj, string name, string path, bool required)
        {
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                if (required)
                {
                    Add($"{path}.{name}", "is required");
                }

                return null;
            }

            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                Add($"{path}.{name}", $"must be a boolean, got {Describe(value)}");
                return null;
            }

            return value.GetBoolean();
        }

        public double? Number(JsonElement obj, string name, string path, bool required, double min, double max)
        {
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                if (required)
                {
                    Add($"{path}.{name}", "is required");
                }

                return null;
            }

            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number))
            {
                Add($"{path}.{name}", $"must be a number, got {Describe(value)}");
                return null;
            }

            if (number < min || number > max)
            {
                Add($"{path}.{name}", string.Create(CultureInfo.InvariantCulture, $"must be between {min} and {max}, got {number}"));
                return null;
            }

            return number;
        }

        public JsonElement? Object(JsonElement obj, string name, string path, bool required)
        {
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                if (required)
                {
                    Add($"{path}.{name}", "is required");
                }

                return null;
            }

            if (value.ValueKind != JsonValueKind.Object)
            {
                Add($"{path}.{name}", $"must be an object, got {Describe(value)}");
                return null;
            }

            return value;
        }

        public JsonElement? Array(JsonElement obj, string name, string path)
        {
            if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                Add($"{path}.{name}", $"must be an array, got {Describe(value)}");
                return null;
            }

            return value;
        }

        public IReadOnlyList<string> Strings(JsonElement obj, string name, string path)
        {
            if (Array(obj, name, path) is not { } array)
            {
                return [];
            }

            var list = new List<string>();
            var index = 0;
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                {
                    list.Add(item.GetString()!.Trim());
                }
                else
                {
                    Add($"{path}.{name}[{index}]", "must be a non-empty string");
                }

                index++;
            }

            return list;
        }

        private static string Describe(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => "a string",
            JsonValueKind.Number => "a number",
            JsonValueKind.True or JsonValueKind.False => "a boolean",
            JsonValueKind.Array => "an array",
            JsonValueKind.Object => "an object",
            _ => "null",
        };
    }
}
