using System.Text.Json;

namespace Pet.Common.Reasoning;

/// <summary>
/// JSON schema of <see cref="StepResponse"/> (with its optional <see cref="ActionProposal"/>) for structured output.
/// Every property is required and optional values are nullable, so a constrained decoder always emits the full
/// contract. Enum lists come from <see cref="WireEnum{T}"/>, so the schema, the parser and the records share one
/// spelling. Range rules (confidence 0–1, point inside 0–1) and the per-kind rules of a proposal are not expressible in
/// the structured-output subset; <c>ResponseParser</c> enforces them.
/// </summary>
public static class StepSchema
{
    /// <summary>The schema as JSON text.</summary>
    public static string Json { get; } = Build();

    /// <summary>The schema parsed once.</summary>
    public static JsonElement Element { get; } = JsonDocument.Parse(Json).RootElement.Clone();

    /// <summary>The schema's top-level members, the shape SDKs take for a JSON output format.</summary>
    public static Dictionary<string, JsonElement> AsDictionary() =>
        Element.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);

    private static string Build()
    {
        var status = List(WireEnum<StepStatus>.All);
        var kind = List(WireEnum<TargetKind>.All);
        var action = List(WireEnum<StepAction>.All);
        var expected = Expected();
        var actionKind = List(WireEnum<ActionKind>.All);
        var risk = List(WireEnum<ActionRisk>.All);
        var invokeKind = List(WireEnum<InvokeKind>.All);
        return $$"""
            {
              "type": "object",
              "additionalProperties": false,
              "required": ["status", "instruction", "why", "target", "action", "action_detail", "expected", "question", "options", "progress", "proposal"],
              "properties": {
                "status": { "type": "string", "enum": {{status}} },
                "instruction": { "type": "string" },
                "why": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                "target": {
                  "type": "object",
                  "additionalProperties": false,
                  "required": ["kind", "element_id", "text", "point", "window_id", "confidence"],
                  "properties": {
                    "kind": { "type": "string", "enum": {{kind}} },
                    "element_id": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                    "text": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                    "point": {
                      "anyOf": [
                        {
                          "type": "object",
                          "additionalProperties": false,
                          "required": ["x", "y"],
                          "properties": { "x": { "type": "number" }, "y": { "type": "number" } }
                        },
                        { "type": "null" }
                      ]
                    },
                    "window_id": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                    "confidence": { "type": "number" }
                  }
                },
                "action": { "type": "string", "enum": {{action}} },
                "action_detail": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                "expected": {{expected}},
                "question": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                "options": { "type": "array", "items": { "type": "string" } },
                "progress": {
                  "anyOf": [
                    {
                      "type": "object",
                      "additionalProperties": false,
                      "required": ["done", "estimated_total"],
                      "properties": { "done": { "type": "integer" }, "estimated_total": { "type": "integer" } }
                    },
                    { "type": "null" }
                  ]
                },
                "proposal": {
                  "anyOf": [
                    {
                      "type": "object",
                      "additionalProperties": false,
                      "required": ["kind", "command", "working_directory", "needs_elevation", "why", "expected", "risk", "invoke_kind", "value"],
                      "properties": {
                        "kind": { "type": "string", "enum": {{actionKind}} },
                        "command": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                        "working_directory": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                        "needs_elevation": { "type": "boolean" },
                        "why": { "type": "string" },
                        "expected": {{expected}},
                        "risk": { "type": "string", "enum": {{risk}} },
                        "invoke_kind": { "anyOf": [ { "type": "string", "enum": {{invokeKind}} }, { "type": "null" } ] },
                        "value": { "anyOf": [ { "type": "string" }, { "type": "null" } ] }
                      }
                    },
                    { "type": "null" }
                  ]
                }
              }
            }
            """;
    }

    /// <summary>The expected-result object, shared by a step and its proposal.</summary>
    private static string Expected()
    {
        var checks = List(ExpectedCheck.KnownTypes);
        return $$"""
            {
              "type": "object",
              "additionalProperties": false,
              "required": ["description", "checks"],
              "properties": {
                "description": { "type": "string" },
                "checks": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "additionalProperties": false,
                    "required": ["type", "name", "control_type", "text"],
                    "properties": {
                      "type": { "type": "string", "enum": {{checks}} },
                      "name": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                      "control_type": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
                      "text": { "anyOf": [ { "type": "string" }, { "type": "null" } ] }
                    }
                  }
                }
              }
            }
            """;
    }

    private static string List(IEnumerable<string> values) => JsonSerializer.Serialize(values);
}
