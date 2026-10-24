namespace Pet.Common.Reasoning;

/// <summary>
/// The replaceable brain (plan sections 0.7 and 6.1). Providers know nothing about the engine or the UI; the engine
/// never knows which provider it has.
/// </summary>
public interface IVisionModel
{
    /// <summary>Provider name shown to the user ("Anthropic", "Replay").</summary>
    string Name { get; }

    /// <summary>True when frames leave the machine (drives the "Cloud" label and the consent notice).</summary>
    bool SendsDataOffDevice { get; }

    /// <summary>
    /// Why the provider cannot run right now (for example a missing API key), phrased for the user; null when ready.
    /// Checked before a session opens the capture gate, so nothing is captured for a provider that cannot answer.
    /// </summary>
    string? SetupProblem => null;

    /// <summary>
    /// Where requests go when the user configured it (a base URL), or null for the provider's built-in destination. Part
    /// of what the user consents to: a new endpoint asks again.
    /// </summary>
    string? Endpoint => null;

    /// <summary>
    /// The model in use in words for the capture indicator ("Sonnet 5.5"), or null when the provider's name already says it
    /// (a local server shows its model id as the name).
    /// </summary>
    string? ModelLabel => null;

    /// <summary>
    /// What the most recent call cost (requests sent, the model that actually answered, tokens), or null when the provider
    /// does not report it. Read right after a call returns or fails; the engine runs one call at a time.
    /// </summary>
    ModelUsage? LastUsage => null;

    /// <summary>Plans the next step from the current observation.</summary>
    /// <exception cref="VisionModelException">The provider failed (network, rate limit, malformed output).</exception>
    Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Decides whether the user completed the step (plan section 5.3 item 3): verified, off_route (with the next step from
    /// the current screen), not_yet, or error_dialog (with a step pointing at the dialog's safe choice). The engine calls it
    /// only after its deterministic checks failed or were inconclusive and the screen changed.
    /// </summary>
    /// <exception cref="VisionModelException">The provider failed.</exception>
    Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken);

    /// <summary>Picks between candidate targets, or returns a question for the user.</summary>
    /// <exception cref="VisionModelException">The provider failed.</exception>
    Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken);
}

/// <summary>Helpers over <see cref="IVisionModel"/> that need no provider knowledge.</summary>
public static class VisionModelExtensions
{
    /// <summary>Where frames go, for the capture indicator: "Cloud (Anthropic · Sonnet 5.5)" or "Local (Replay)".</summary>
    public static string DestinationLabel(this IVisionModel model) =>
        $"{(model.SendsDataOffDevice ? "Cloud" : "Local")} ({model.Name}{(model.ModelLabel is { Length: > 0 } label ? " · " + label : string.Empty)})";
}

/// <summary>What one provider call cost. Never contains content or keys.</summary>
/// <param name="Model">The model that actually answered (a server-side fallback may differ from the one asked), when known.</param>
/// <param name="Requests">HTTP requests that carried the request (and its image) to the provider: repairs and retries count.</param>
/// <param name="InputTokens">Input tokens over all requests, when reported.</param>
/// <param name="OutputTokens">Output tokens over all requests, when reported.</param>
/// <param name="FellBack">True when the provider answered with a fallback model instead of the one asked.</param>
public sealed record ModelUsage(string? Model, int Requests, long? InputTokens = null, long? OutputTokens = null, bool FellBack = false);

/// <summary>How a provider call failed, coarse enough for the engine to phrase a message.</summary>
public enum VisionModelError
{
    /// <summary>The provider is not set up (missing key, missing scenario).</summary>
    NotConfigured,

    /// <summary>Rate limited after the allowed retries.</summary>
    RateLimited,

    /// <summary>The service or the network is unavailable after the allowed retries.</summary>
    Unavailable,

    /// <summary>The reply did not match the step contract, even after the repair call.</summary>
    Malformed,

    /// <summary>Any other provider error.</summary>
    Failed,
}

/// <summary>A provider call failed. The message is safe to show the user: it never contains keys or image data.</summary>
public sealed class VisionModelException : Exception
{
    /// <summary>Creates the exception.</summary>
    public VisionModelException(VisionModelError error, string message, Exception? inner = null)
        : base(message, inner) => Error = error;

    /// <summary>What kind of failure.</summary>
    public VisionModelError Error { get; }
}
