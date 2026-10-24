using System.Globalization;
using System.IO;
using System.Text.Json;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Reasoning;

namespace Pet.App.DebugScan;

/// <summary>
/// Decorates any <see cref="IVisionModel"/>: while "Save debug frames" is on, each planning and verification call also
/// writes <c>frame-&lt;ts&gt;.jpg</c> (what the model saw), <c>model-&lt;ts&gt;.json</c>, <c>request-&lt;ts&gt;.json</c> (the packed
/// text context, no image bytes, no key) and <c>response-&lt;ts&gt;.json</c> to the frames folder (verification stems end in
/// <c>-verify</c>), so real screens can become <c>tests/scenarios</c> later. Off, it only forwards. It never knows which
/// provider it wraps.
/// </summary>
internal sealed class RecordingVisionModel(IVisionModel inner, Func<bool> enabled, DebugFrameStore store) : IVisionModel
{
    private readonly PromptBuilder _prompts = new();

    /// <inheritdoc />
    public string Name => inner.Name;

    /// <inheritdoc />
    public bool SendsDataOffDevice => inner.SendsDataOffDevice;

    /// <inheritdoc />
    public string? SetupProblem => inner.SetupProblem;

    /// <inheritdoc />
    public string? Endpoint => inner.Endpoint;

    /// <inheritdoc />
    public string? ModelLabel => inner.ModelLabel;

    /// <inheritdoc />
    public ModelUsage? LastUsage => inner.LastUsage;

    /// <inheritdoc />
    public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken) =>
        RecordAsync(
            () => inner.PlanNextStepAsync(request, cancellationToken),
            StepJson.Serialize,
            new Exchange(Stem(string.Empty), request.Image, request.Screen, () => new
            {
                provider = inner.Name,
                task = request.Task,
                scope = request.ScopeLabel,
                locale = request.Locale,
                history = request.History,
                lastOutcome = request.LastOutcome,
                image = Describe(request.Image),
                system = "docs/PROMPTS.md#prompt:system",
                text = _prompts.BuildPlanText(request),
            }));

    /// <inheritdoc />
    public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
        RecordAsync(
            () => inner.VerifyAsync(request, cancellationToken),
            StepJson.Serialize,
            new Exchange(Stem("-verify"), request.Image, request.Screen, () => new
            {
                provider = inner.Name,
                task = request.Task,
                scope = request.ScopeLabel,
                locale = request.Locale,
                history = request.History,
                trigger = request.Trigger,
                step = request.Step,
                image = Describe(request.Image),
                system = "docs/PROMPTS.md#prompt:verify-system",
                text = _prompts.BuildVerifyText(request),
            }));

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
        inner.ResolveAmbiguityAsync(request, cancellationToken);

    private static string Stem(string suffix) =>
        DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + suffix;

    private static object Describe(ModelImage image) =>
        new { mediaType = image.MediaType, width = image.Size.Width, height = image.Size.Height, bytes = image.Bytes.Length };

    private async Task<T> RecordAsync<T>(Func<Task<T>> call, Func<T, string> serialize, Exchange exchange)
    {
        if (!enabled())
        {
            return await call();
        }

        try
        {
            var result = await call();
            await SaveAsync(exchange, serialize(result));
            return result;
        }
        catch (VisionModelException ex)
        {
            await SaveAsync(exchange, JsonSerializer.Serialize(new { error = ex.Error.ToString(), message = ex.Message }, StepJson.Options));
            throw;
        }
    }

    private async Task SaveAsync(Exchange exchange, string responseJson)
    {
        try
        {
            var requestJson = JsonSerializer.Serialize(exchange.Request(), StepJson.Options);
            await store.SaveExchangeAsync(exchange.Stem, exchange.Image.Bytes, ScreenModelJson.Serialize(exchange.Screen, indented: true), requestJson, responseJson);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Debug recording is best effort; never break a session over it.
        }
    }

    /// <summary>What one recorded call writes besides its response.</summary>
    private sealed record Exchange(string Stem, ModelImage Image, ScreenModel Screen, Func<object> Request);
}
