using System.Text.Json;

namespace Pet.Reasoning;

/// <summary>JSON schema of a clarify reply (<c>chosen_id</c>, <c>confidence</c>, <c>question</c>, <c>options</c>).</summary>
public static class ClarifySchema
{
    /// <summary>The schema as JSON text.</summary>
    public const string Json =
        """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["chosen_id", "confidence", "question", "options"],
          "properties": {
            "chosen_id": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
            "confidence": { "type": "number" },
            "question": { "anyOf": [ { "type": "string" }, { "type": "null" } ] },
            "options": { "type": "array", "items": { "type": "string" } }
          }
        }
        """;

    private static readonly JsonElement Element = JsonDocument.Parse(Json).RootElement.Clone();

    /// <summary>The schema's top-level members, the shape SDKs take for a JSON output format.</summary>
    public static Dictionary<string, JsonElement> AsDictionary() =>
        Element.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
}
