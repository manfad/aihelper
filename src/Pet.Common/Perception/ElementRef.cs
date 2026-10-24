using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Common.Perception;

/// <summary>
/// Stable id of a UI element across rescans (plan section 4.2 item 6): a short hash of the owning process,
/// the top-level window class, the automation path (AutomationId or ControlType plus sibling index per level)
/// and the element name. The same control yields the same id as long as those do not change, so a target can be
/// re-found after the screen is scanned again. <see cref="ToString"/> is the <c>id</c> used in JSON.
/// </summary>
[JsonConverter(typeof(ElementRefJsonConverter))]
public readonly record struct ElementRef(string Value)
{
    /// <summary>Derives the id from the element's identity.</summary>
    /// <param name="process">Process name of the owning window (for example <c>SystemSettings</c>).</param>
    /// <param name="windowClass">Class name of the top-level window.</param>
    /// <param name="automationPath">Path from the window to the element, one segment per level.</param>
    /// <param name="name">The element's (resolved) name.</param>
    public static ElementRef Create(string process, string windowClass, string automationPath, string name)
    {
        var identity = string.Join('\u001F', process.ToUpperInvariant(), windowClass, automationPath, name);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(identity), hash);
        return new ElementRef("e" + Convert.ToHexString(hash[..4]).ToLowerInvariant());
    }

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}

/// <summary>Writes an <see cref="ElementRef"/> as its plain id string.</summary>
public sealed class ElementRefJsonConverter : JsonConverter<ElementRef>
{
    /// <inheritdoc />
    public override ElementRef Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetString() ?? string.Empty);

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ElementRef value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
