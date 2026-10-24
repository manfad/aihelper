using System.Text.Encodings.Web;
using System.Text.Json;

namespace Pet.Common.Perception;

/// <summary>The one place that turns a <see cref="ScreenModel"/> into JSON and back.</summary>
public static class ScreenModelJson
{
    private static readonly JsonSerializerOptions Compact = new()
    {
        // Titles and names are read by people and models; keep non-ASCII text readable instead of escaped.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions Indented = new(Compact) { WriteIndented = true };

    /// <summary>Serializes the model; compact by default (that is the form a model would receive).</summary>
    public static string Serialize(ScreenModel model, bool indented = false) =>
        JsonSerializer.Serialize(model, indented ? Indented : Compact);

    /// <summary>UTF-8 byte count of the compact form.</summary>
    public static int CompactSize(ScreenModel model) => JsonSerializer.SerializeToUtf8Bytes(model, Compact).Length;

    /// <summary>Reads a model written by <see cref="Serialize"/> (for recorded scenarios).</summary>
    public static ScreenModel? Deserialize(string json) => JsonSerializer.Deserialize<ScreenModel>(json, Compact);
}
