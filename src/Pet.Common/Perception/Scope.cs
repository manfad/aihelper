using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Perception;

/// <summary>
/// What the pet observes (plan section 1): the whole primary monitor, one picked window, or a drawn region.
/// Serialized with a <c>kind</c> discriminator (<c>{"kind":"screen"}</c>, <c>{"kind":"window",...}</c>,
/// <c>{"kind":"region","rect":[l,t,r,b]}</c>). Session-only; never persisted.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Screen), "screen")]
[JsonDerivedType(typeof(Window), "window")]
[JsonDerivedType(typeof(Region), "region")]
public abstract record Scope
{
    private Scope()
    {
    }

    /// <summary>The default scope: the whole primary monitor.</summary>
    public static Scope WholeScreen { get; } = new Screen();

    /// <summary>Short human label for the scope toggle and summaries ("Screen", "Window: Settings", "Region 800×600").</summary>
    [JsonIgnore]
    public abstract string Label { get; }

    /// <summary>The whole primary monitor.</summary>
    public sealed record Screen : Scope
    {
        /// <inheritdoc />
        [JsonIgnore]
        public override string Label => "Screen";
    }

    /// <summary>One top-level window, picked by the user.</summary>
    /// <param name="Hwnd">The picked window.</param>
    /// <param name="Title">Its title when it was picked (for the label only).</param>
    public sealed record Window(
        [property: JsonPropertyName("hwnd"), JsonConverter(typeof(HwndJsonConverter))] nint Hwnd,
        [property: JsonPropertyName("title")] string Title) : Scope
    {
        /// <inheritdoc />
        [JsonIgnore]
        public override string Label => string.IsNullOrWhiteSpace(Title) ? "Window" : $"Window: {Title}";
    }

    /// <summary>A rectangle drawn by the user, in physical pixels.</summary>
    /// <param name="Rect">The region.</param>
    public sealed record Region([property: JsonPropertyName("rect")] PixelRect Rect) : Scope
    {
        /// <inheritdoc />
        [JsonIgnore]
        public override string Label => $"Region {Rect.Width}×{Rect.Height}";
    }
}
