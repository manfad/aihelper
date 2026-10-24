using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.Common.Reasoning;

/// <summary>An encoded screenshot as the model receives it.</summary>
/// <param name="Bytes">Encoded image bytes (never logged).</param>
/// <param name="MediaType">MIME type, for example <c>image/jpeg</c>.</param>
/// <param name="Size">Pixel size of the encoded image (after downscaling).</param>
public sealed record ModelImage(byte[] Bytes, string MediaType, PixelSize Size)
{
    /// <summary>Long-edge limit for images sent to a model (plan section 5.5).</summary>
    public const int MaxLongEdge = 1568;

    /// <summary>JPEG quality for images sent to a model (plan section 5.5).</summary>
    public const int JpegQuality = 80;

    /// <summary>The JPEG media type.</summary>
    public const string Jpeg = "image/jpeg";

    /// <summary>
    /// True when the opt-in redaction (blurred edit boxes, e-mail / phone / card numbers) ran on these pixels before
    /// encoding. Exclusion blackout always runs and is not counted here.
    /// </summary>
    public bool Redacted { get; init; }
}

/// <summary>Everything a provider needs to plan the next step (plan section 6.1).</summary>
public sealed record PlanRequest
{
    /// <summary>The user's task, as typed.</summary>
    public required string Task { get; init; }

    /// <summary>Completed (or skipped) steps, one line each, oldest first.</summary>
    public IReadOnlyList<string> History { get; init; } = [];

    /// <summary>The filtered screen model of this observation.</summary>
    public required ScreenModel Screen { get; init; }

    /// <summary>The screenshot of the scope area.</summary>
    public required ModelImage Image { get; init; }

    /// <summary>Human label of the scope ("Screen", "Window: Settings").</summary>
    public required string ScopeLabel { get; init; }

    /// <summary>UI culture of the user (for example <c>en-US</c>).</summary>
    public string Locale { get; init; } = "en-US";

    /// <summary>What happened after the last step (user note, "wants the previous step"), when there is something to say.</summary>
    public string? LastOutcome { get; init; }

    /// <summary>
    /// True when the user turned actions on (M7): only then may the step carry a run or service proposal. False (the
    /// default) means the model must set the proposal to null.
    /// </summary>
    public bool ActionsEnabled { get; init; }

    /// <summary>True when the user also allows the pet to operate controls (invoke proposals); only with <see cref="ActionsEnabled"/>.</summary>
    public bool UiInvokeEnabled { get; init; }

    /// <summary>What became of the last action proposal (declined, refused, or its exit code and output), or null.</summary>
    public ActionOutcome? ActionOutcome { get; init; }
}

/// <summary>One candidate the user or model can choose between.</summary>
/// <param name="Id">Element id (or another stable key).</param>
/// <param name="Label">What the candidate is called on screen.</param>
/// <param name="Rect">Where it is, physical screen pixels (null when unknown).</param>
public sealed record ClarifyCandidate(string Id, string Label, PixelRect? Rect = null);

/// <summary>Asks the model to pick between candidate targets for a step it was unsure about.</summary>
public sealed record ClarifyRequest
{
    /// <summary>The user's task.</summary>
    public required string Task { get; init; }

    /// <summary>The instruction of the step whose target is ambiguous.</summary>
    public required string Instruction { get; init; }

    /// <summary>The candidates found on screen.</summary>
    public required IReadOnlyList<ClarifyCandidate> Candidates { get; init; }

    /// <summary>The screen model the candidates came from.</summary>
    public required ScreenModel Screen { get; init; }

    /// <summary>The screenshot.</summary>
    public required ModelImage Image { get; init; }

    /// <summary>
    /// A close-up of the area around the candidates (plan section 6.2, the two-image trick): the same pixels at up to twice
    /// the scale of <see cref="Image"/>, so small labels can be read. Null when it could not be taken.
    /// </summary>
    public ModelImage? Crop { get; init; }

    /// <summary>The screen area <see cref="Crop"/> shows, physical pixels.</summary>
    public PixelRect? CropArea { get; init; }
}

/// <summary>The model's pick, or a question for the user when it cannot decide.</summary>
public sealed record ClarifyResponse
{
    /// <summary>Id of the chosen candidate, or null.</summary>
    public string? ChosenId { get; init; }

    /// <summary>Confidence 0–1 in the choice.</summary>
    public double Confidence { get; init; }

    /// <summary>A question for the user when no candidate is clearly right.</summary>
    public string? Question { get; init; }

    /// <summary>Answer chips for <see cref="Question"/>.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];
}
