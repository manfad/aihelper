using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Common.Reasoning;

/// <summary>
/// The wire spelling of the step-contract enums (plan section 5.2): snake_case lower (<c>cannot_help</c>,
/// <c>double_click</c>). One place, so the JSON schema, the parser and the serializer cannot disagree.
/// </summary>
/// <typeparam name="T">An enum of the step contract.</typeparam>
public static class WireEnum<T>
    where T : struct, Enum
{
    private static readonly Dictionary<string, T> ByName = Enum.GetValues<T>()
        .ToDictionary(v => ToWire(v), v => v, StringComparer.Ordinal);

    /// <summary>Every wire value, in declaration order.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Enum.GetValues<T>().Select(v => ToWire(v))];

    /// <summary>The wire spelling of <paramref name="value"/>.</summary>
    public static string ToWire(T value) => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    /// <summary>Reads a wire value (exact, case-sensitive).</summary>
    public static bool TryParse(string? text, out T value) => ByName.TryGetValue(text ?? string.Empty, out value);
}

/// <summary>Serializes a step-contract enum as its <see cref="WireEnum{T}"/> spelling.</summary>
/// <typeparam name="T">The enum.</typeparam>
public sealed class WireEnumConverter<T> : JsonStringEnumConverter<T>
    where T : struct, Enum
{
    /// <summary>Creates the converter (snake_case lower, no integer values).</summary>
    public WireEnumConverter()
        : base(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false)
    {
    }
}
