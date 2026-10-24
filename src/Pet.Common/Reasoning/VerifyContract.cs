using System.Text.Json.Serialization;
using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.Common.Reasoning;

/// <summary>What the model made of the screen after the user acted (plan section 5.3 item 3).</summary>
[JsonConverter(typeof(WireEnumConverter<VerifyOutcome>))]
public enum VerifyOutcome
{
    /// <summary>The step was done; plan the next one.</summary>
    Verified,

    /// <summary>The user took a different route; <see cref="VerifyResponse.NextStep"/> continues from the current screen.</summary>
    OffRoute,

    /// <summary>The step is not done yet; keep waiting.</summary>
    NotYet,

    /// <summary>An unexpected dialog appeared; <see cref="VerifyResponse.NextStep"/> points at its safe choice.</summary>
    ErrorDialog,
}

/// <summary>Asks the model whether the step the user was shown has been done (plan section 6.1).</summary>
public sealed record VerifyRequest
{
    /// <summary>The user's task, as typed.</summary>
    public required string Task { get; init; }

    /// <summary>Completed (or skipped) steps before the one being verified, one line each, oldest first.</summary>
    public IReadOnlyList<string> History { get; init; } = [];

    /// <summary>The step being verified, as the model gave it.</summary>
    public required StepResponse Step { get; init; }

    /// <summary>The filtered screen model after the user acted.</summary>
    public required ScreenModel Screen { get; init; }

    /// <summary>The screenshot after the user acted.</summary>
    public required ModelImage Image { get; init; }

    /// <summary>
    /// The screen area <see cref="Image"/> shows when it is not the whole scope area: a close-up of a dialog that just
    /// opened (plan section 5.4). Point targets in the reply are then fractions of this area. Null: the scope area.
    /// </summary>
    public PixelRect? ImageArea { get; init; }

    /// <summary>Human label of the scope ("Screen", "Window: Settings").</summary>
    public required string ScopeLabel { get; init; }

    /// <summary>UI culture of the user (for example <c>en-US</c>).</summary>
    public string Locale { get; init; } = "en-US";

    /// <summary>What made the pet look again ("foreground changed", "menu opened", "screen changed", "user pressed Done", "timeout").</summary>
    public required string Trigger { get; init; }

    /// <summary>
    /// What became of the action the pet ran (or offered) for this step (M7): its decision, exit code and capped output.
    /// Null when no action was involved.
    /// </summary>
    public ActionOutcome? ActionOutcome { get; init; }
}

/// <summary>The model's verdict on a step.</summary>
public sealed record VerifyResponse
{
    /// <summary>verified | off_route | not_yet | error_dialog.</summary>
    [JsonPropertyName("outcome")]
    public VerifyOutcome Outcome { get; init; }

    /// <summary>One short sentence for the step card ("Nice, that's done", "Looks like you went to Colors instead…").</summary>
    [JsonPropertyName("explanation")]
    public string Explanation { get; init; } = string.Empty;

    /// <summary>The step to show next when the outcome is off_route or error_dialog; null otherwise.</summary>
    [JsonPropertyName("next_step")]
    public StepResponse? NextStep { get; init; }
}
