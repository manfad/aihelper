using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Common.Perception;

/// <summary>Reads and writes a <see cref="TimeSpan"/> as whole milliseconds.</summary>
public sealed class MillisecondsJsonConverter : JsonConverter<TimeSpan>
{
    /// <inheritdoc />
    public override TimeSpan Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        TimeSpan.FromMilliseconds(reader.GetInt64());

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, TimeSpan value, JsonSerializerOptions options) =>
        writer.WriteNumberValue((long)Math.Round(value.TotalMilliseconds));
}
