using System.Text.Json;

namespace Pet.Reasoning;

/// <summary>JSON schema of a chat reply (<c>reply</c>, <c>action</c>, <c>argument</c>).</summary>
public static class ChatSchema
{
    /// <summary>The schema as JSON text.</summary>
    public const string Json =
        """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["reply", "action", "argument"],
          "properties": {
            "reply": { "type": "string" },
            "action": { "type": "string", "enum": ["none", "guide", "play_music"] },
            "argument": { "type": "string" }
          }
        }
        """;

    private static readonly JsonElement Element = JsonDocument.Parse(Json).RootElement.Clone();

    /// <summary>The schema's top-level members, the shape SDKs take for a JSON output format.</summary>
    public static Dictionary<string, JsonElement> AsDictionary() =>
        Element.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
}
