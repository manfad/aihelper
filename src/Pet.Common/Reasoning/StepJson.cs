using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Common.Reasoning;

/// <summary>Serializes step-contract records (replay scenarios, debug recordings, PlanCli artifacts).</summary>
public static class StepJson
{
    /// <summary>Indented, readable non-ASCII, nulls kept (the contract lists every field).</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>Writes <paramref name="value"/> as indented JSON.</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
