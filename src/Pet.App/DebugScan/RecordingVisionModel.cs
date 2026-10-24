using System.Globalization;
using System.IO;
using System.Text.Json;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Reasoning;

namespace Pet.App.DebugScan;

/// <summary>
/// Decorates any <see cref="IVisionModel"/>: while "Save debug frames" is on, each planning call also writes
/// <c>frame-&lt;ts&gt;.jpg</c> (what the model saw), <c>model-&lt;ts&gt;.json</c>, <c>request-&lt;ts&gt;.json</c> (the packed text
/// context, no image bytes, no key) and <c>response-&lt;ts&gt;.json</c> to the frames folder, so real screens can become
/// <c>tests/scenarios</c> later. Off, it only forwards. It never knows which provider it wraps.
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
    public async Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken)
    {
        if (!enabled())
        {
            return await inner.PlanNextStepAsync(request, cancellationToken);
        }

        var stem = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string responseJson;
        try
        {
            var step = await inner.PlanNextStepAsync(request, cancellationToken);
            responseJson = StepJson.Serialize(step);
            await SaveAsync(stem, request, responseJson);
            return step;
        }
        catch (VisionModelException ex)
        {
            responseJson = JsonSerializer.Serialize(new { error = ex.Error.ToString(), message = ex.Message }, StepJson.Options);
            await SaveAsync(stem, request, responseJson);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
        inner.ResolveAmbiguityAsync(request, cancellationToken);

    private async Task SaveAsync(string stem, PlanRequest request, string responseJson)
    {
        var requestJson = JsonSerializer.Serialize(
            new
            {
                provider = inner.Name,
                task = request.Task,
                scope = request.ScopeLabel,
                locale = request.Locale,
                history = request.History,
                lastOutcome = request.LastOutcome,
                image = new { mediaType = request.Image.MediaType, width = request.Image.Size.Width, height = request.Image.Size.Height, bytes = request.Image.Bytes.Length },
                system = "docs/PROMPTS.md#prompt:system",
                text = _prompts.BuildPlanText(request),
            },
            StepJson.Options);
        try
        {
            await store.SaveExchangeAsync(stem, request.Image.Bytes, ScreenModelJson.Serialize(request.Screen, indented: true), requestJson, responseJson);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Debug recording is best effort; never break a session over it.
        }
    }
}
