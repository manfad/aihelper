using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Common.Geometry;

/// <summary>Reads and writes a <see cref="PixelRect"/> as the array <c>[left, top, right, bottom]</c>.</summary>
public sealed class PixelRectJsonConverter : JsonConverter<PixelRect>
{
    /// <inheritdoc />
    public override PixelRect Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected [left, top, right, bottom].");
        }

        Span<int> edges = stackalloc int[4];
        var count = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (count >= 4)
            {
                throw new JsonException("A rectangle has exactly four edges.");
            }

            edges[count++] = reader.GetInt32();
        }

        if (count != 4)
        {
            throw new JsonException("A rectangle has exactly four edges.");
        }

        return PixelRect.FromEdges(edges[0], edges[1], edges[2], edges[3]);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, PixelRect value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.Left);
        writer.WriteNumberValue(value.Top);
        writer.WriteNumberValue(value.Right);
        writer.WriteNumberValue(value.Bottom);
        writer.WriteEndArray();
    }
}
