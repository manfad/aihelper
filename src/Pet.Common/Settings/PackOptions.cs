using System.Text.Json.Serialization;

namespace Pet.Common.Settings;

/// <summary>How often the character blinks at rest.</summary>
public enum BlinkRate
{
    /// <summary>Every 6–12 seconds.</summary>
    Slow,

    /// <summary>Every 3–7 seconds.</summary>
    Normal,

    /// <summary>Every 1.5–3.5 seconds.</summary>
    Fast,
}

/// <summary>Which side the raised hand is on in a pack's pointing image.</summary>
public enum HandSide
{
    /// <summary>From the image name (<c>_left</c> / <c>_right</c>), else from the <c>hand</c> anchor.</summary>
    Auto,

    /// <summary>The hand is on the left of the image (it is mirrored to point right).</summary>
    Left,

    /// <summary>The hand is on the right of the image.</summary>
    Right,
}

/// <summary>
/// Per-character options, as the user set them (in <see cref="PetSettings.PackOptions"/>, keyed by pack name) or as a
/// pack's <c>pack.json</c> suggests them (<c>defaults</c>). Every field is optional: null means "not set here", and
/// <see cref="PackBehaviour.Resolve"/> takes the user's value, else the pack's, else the app's default.
/// </summary>
public sealed record PackOptions
{
    /// <summary>How often the character blinks.</summary>
    public BlinkRate? BlinkRate { get; init; }

    /// <summary>About how often a pose with variants picks another one, in seconds.</summary>
    public int? VariantSeconds { get; init; }

    /// <summary>A heart rises on each click.</summary>
    public bool? HeartsOnClick { get; init; }

    /// <summary>Five clicks within three seconds make the character pout.</summary>
    public bool? PoutOnClicks { get; init; }

    /// <summary>The character looks up happily while the pointer is over it at rest.</summary>
    public bool? HoverReaction { get; init; }

    /// <summary>Now and then a short line while resting with no task.</summary>
    public bool? IdleChatter { get; init; }

    /// <summary>At most one idle line per this many minutes.</summary>
    public int? ChatterMinutes { get; init; }

    /// <summary>Which side the hand is on in the pointing image.</summary>
    public HandSide? PointingHand { get; init; }

    /// <summary>True when nothing is set.</summary>
    [JsonIgnore]
    public bool IsEmpty => this == new PackOptions();
}

/// <summary>
/// The options a character runs with, every value decided (<see cref="Resolve"/>), with the ranges the settings page and
/// <c>pack.json</c> are limited to.
/// </summary>
/// <param name="BlinkRate">How often it blinks.</param>
/// <param name="VariantSeconds">About how often a variant is re-picked, seconds.</param>
/// <param name="HeartsOnClick">Hearts on click.</param>
/// <param name="PoutOnClicks">Pout after five quick clicks.</param>
/// <param name="HoverReaction">Happy look on hover at rest.</param>
/// <param name="IdleChatter">Idle lines on.</param>
/// <param name="ChatterMinutes">Minutes between idle lines, at least.</param>
/// <param name="PointingHand">Hand side of the pointing image.</param>
public sealed record PackBehaviour(
    BlinkRate BlinkRate,
    int VariantSeconds,
    bool HeartsOnClick,
    bool PoutOnClicks,
    bool HoverReaction,
    bool IdleChatter,
    int ChatterMinutes,
    HandSide PointingHand)
{
    /// <summary>Allowed variant intervals, seconds.</summary>
    public const int MinVariantSeconds = 5, MaxVariantSeconds = 300;

    /// <summary>Allowed chatter intervals, minutes.</summary>
    public const int MinChatterMinutes = 5, MaxChatterMinutes = 240;

    /// <summary>The app's defaults (what the character did before options existed).</summary>
    public static PackBehaviour Default { get; } = new(BlinkRate.Normal, 30, true, true, true, false, 20, HandSide.Auto);

    /// <summary>The blink delay range for <see cref="BlinkRate"/>, seconds.</summary>
    public (double Min, double Max) BlinkSeconds => BlinkRate switch
    {
        BlinkRate.Slow => (6, 12),
        BlinkRate.Fast => (1.5, 3.5),
        _ => (3, 7),
    };

    /// <summary>The variant re-pick range: two thirds to four thirds of <see cref="VariantSeconds"/>.</summary>
    public (double Min, double Max) VariantRange => (VariantSeconds * 2 / 3.0, VariantSeconds * 4 / 3.0);

    /// <summary>
    /// The user's option, else the pack's, else the default; numbers limited to their ranges. <paramref name="idleChatter"/>
    /// is the general idle chatter setting, the default for a pack that sets nothing.
    /// </summary>
    public static PackBehaviour Resolve(PackOptions? user, PackOptions? pack, bool idleChatter)
    {
        var d = Default;
        return new PackBehaviour(
            user?.BlinkRate ?? pack?.BlinkRate ?? d.BlinkRate,
            Math.Clamp(user?.VariantSeconds ?? pack?.VariantSeconds ?? d.VariantSeconds, MinVariantSeconds, MaxVariantSeconds),
            user?.HeartsOnClick ?? pack?.HeartsOnClick ?? d.HeartsOnClick,
            user?.PoutOnClicks ?? pack?.PoutOnClicks ?? d.PoutOnClicks,
            user?.HoverReaction ?? pack?.HoverReaction ?? d.HoverReaction,
            user?.IdleChatter ?? pack?.IdleChatter ?? idleChatter,
            Math.Clamp(user?.ChatterMinutes ?? pack?.ChatterMinutes ?? d.ChatterMinutes, MinChatterMinutes, MaxChatterMinutes),
            user?.PointingHand ?? pack?.PointingHand ?? d.PointingHand);
    }
}
