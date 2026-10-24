using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Common.Perception;

/// <summary>Reads and writes a window handle as a hex string (<c>"0x3A0C12"</c>), the form Spy++ and the plan use.</summary>
public sealed class HwndJsonConverter : JsonConverter<nint>
{
    /// <inheritdoc />
    public override nint Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString() ?? throw new JsonException("Expected a window handle string.");
        var digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        return long.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? (nint)value
            : throw new JsonException($"Not a window handle: {text}");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, nint value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Format(value));

    /// <summary>Formats a handle the way it appears in JSON and logs.</summary>
    public static string Format(nint hwnd) => "0x" + ((long)hwnd).ToString("X", CultureInfo.InvariantCulture);
}
