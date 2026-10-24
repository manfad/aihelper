using System.Text.Json;

namespace Pet.Common.Reasoning;

/// <summary>
/// JSON schema of <see cref="VerifyResponse"/> for structured output, in the style of <see cref="StepSchema"/>: every
/// property required, optional values nullable through <c>anyOf</c> with null. <c>next_step</c> is the full step schema
/// (or null); <c>ResponseParser</c> enforces that it is present for off_route and error_dialog.
/// </summary>
public static class VerifySchema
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
        var outcome = JsonSerializer.Serialize(WireEnum<VerifyOutcome>.All);
        return $$"""
            {
              "type": "object",
              "additionalProperties": false,
              "required": ["outcome", "explanation", "next_step"],
              "properties": {
                "outcome": { "type": "string", "enum": {{outcome}} },
                "explanation": { "type": "string" },
                "next_step": { "anyOf": [ {{StepSchema.Json}}, { "type": "null" } ] }
              }
            }
            """;
    }
}
