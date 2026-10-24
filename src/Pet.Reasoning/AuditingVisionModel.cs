using System.Text;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Privacy;

namespace Pet.Reasoning;

/// <summary>
/// Decorates any <see cref="IVisionModel"/> and appends one <see cref="AuditEntry"/> to the audit log per call, at the
/// point where the request leaves for the provider: purpose, scope kind, image count and bytes, packed element-list bytes,
/// whether redaction ran, how many requests carried it and the model that answered (from
/// <see cref="IVisionModel.LastUsage"/>), and how it ended. A failed call is logged too, because the frame may have left
/// before the error; a call the provider reports as never sent (zero requests) is not. It never knows which provider it
/// wraps, and it never records content.
/// </summary>
/// <param name="inner">The provider (or the next decorator).</param>
/// <param name="log">Where the lines go.</param>
/// <param name="clock">Time source (default: system time).</param>
public sealed class AuditingVisionModel(IVisionModel inner, AuditLog log, TimeProvider? clock = null) : IVisionModel
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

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
        AuditAsync("plan", request.Screen, [request.Image], () => inner.PlanNextStepAsync(request, cancellationToken));

    /// <inheritdoc />
    public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
        AuditAsync("verify", request.Screen, [request.Image], () => inner.VerifyAsync(request, cancellationToken));

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
        AuditAsync(
            "clarify",
            request.Screen,
            request.Crop is { } crop ? [request.Image, crop] : [request.Image],
            () => inner.ResolveAmbiguityAsync(request, cancellationToken));

    private async Task<T> AuditAsync<T>(string purpose, ScreenModel screen, IReadOnlyList<ModelImage> images, Func<Task<T>> call)
    {
        var outcome = "ok";
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (VisionModelException ex)
        {
            outcome = ex.Error.ToString();
            throw;
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
            throw;
        }
        catch (Exception ex)
        {
            outcome = ex.GetType().Name;
            throw;
        }
        finally
        {
            var usage = inner.LastUsage;
            if (usage is not { Requests: 0 })
            {
                log.Append(new AuditEntry
                {
                    Time = _clock.GetUtcNow(),
                    Provider = inner.Name,
                    OffDevice = inner.SendsDataOffDevice,
                    Endpoint = inner.Endpoint,
                    Model = usage?.Model,
                    FellBack = usage?.FellBack ?? false,
                    Purpose = purpose,
                    Scope = screen.Scope.Kind,
                    Images = images.Count,
                    ImageBytes = images.Sum(i => (long)i.Bytes.Length),
                    ElementBytes = Encoding.UTF8.GetByteCount(ScreenPacker.Pack(screen, PromptBuilder.DefaultScreenBudget).Json),
                    Redacted = images.Any(i => i.Redacted),
                    Requests = usage?.Requests,
                    Outcome = outcome,
                });
            }
        }
    }
}
