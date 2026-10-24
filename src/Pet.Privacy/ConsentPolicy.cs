using Pet.Common.Reasoning;
using Pet.Common.Settings;

namespace Pet.Privacy;

/// <summary>
/// Consent to send screenshots off the device (plan section 7): asked per destination (provider name plus its configured
/// endpoint), so switching to another cloud provider or pointing one at a new endpoint asks again. Providers that keep
/// frames on the device (Replay, a local OpenAI-compatible server) need none. Pure functions over settings.
/// </summary>
public static class ConsentPolicy
{
    /// <summary>The settings key consent for <paramref name="model"/> is stored under (<c>Anthropic</c>, <c>name @ url</c>).</summary>
    public static string Key(IVisionModel model) =>
        string.IsNullOrWhiteSpace(model.Endpoint) ? model.Name : $"{model.Name} @ {model.Endpoint.Trim()}";

    /// <summary>True when <paramref name="model"/> sends frames off the device, so it needs consent.</summary>
    public static bool IsRequired(IVisionModel model) => model.SendsDataOffDevice;

    /// <summary>True when <paramref name="model"/> needs no consent or the user gave it.</summary>
    public static bool HasConsent(PetSettings settings, IVisionModel model) =>
        !IsRequired(model) || settings.CloudConsent.GetValueOrDefault(Key(model));

    /// <summary>The user accepted: consent for <paramref name="model"/>'s destination is stored.</summary>
    public static PetSettings Grant(PetSettings settings, IVisionModel model) => settings with
    {
        CloudConsent = new Dictionary<string, bool>(settings.CloudConsent) { [Key(model)] = true },
        FirstRunDone = true,
    };

    /// <summary>The user declined: no provider is chosen, so nothing is captured until they pick one.</summary>
    public static PetSettings Decline(PetSettings settings) => settings with { Provider = string.Empty, FirstRunDone = true };

    /// <summary>Consent for every destination is withdrawn (the user can review it again).</summary>
    public static PetSettings Revoke(PetSettings settings) => settings with { CloudConsent = new Dictionary<string, bool>() };

    /// <summary>What the pet says when a session would need consent it does not have.</summary>
    public static string MissingConsent(IVisionModel model) =>
        $"I need your OK before I send screenshots to {model.Name}. Start a task again to see what is sent, or pick another provider in Settings.";
}

/// <summary>
/// Decorates any <see cref="IVisionModel"/> so nothing reaches a cloud provider without consent: without it
/// <see cref="IVisionModel.SetupProblem"/> says so (the engine then captures nothing) and every call fails before the
/// provider sees the request. The prompt itself is the shell's job; this is the belt and braces. It never knows which
/// provider it wraps.
/// </summary>
/// <param name="inner">The provider (or the next decorator).</param>
/// <param name="settings">The current settings (consent is read on every check, so a grant applies at once).</param>
public sealed class ConsentGatedVisionModel(IVisionModel inner, Func<PetSettings> settings) : IVisionModel
{
    /// <inheritdoc />
    public string Name => inner.Name;

    /// <inheritdoc />
    public bool SendsDataOffDevice => inner.SendsDataOffDevice;

    /// <inheritdoc />
    public string? Endpoint => inner.Endpoint;

    /// <inheritdoc />
    public string? ModelLabel => inner.ModelLabel;

    /// <inheritdoc />
    public ModelUsage? LastUsage => inner.LastUsage;

    /// <inheritdoc />
    public string? SetupProblem => inner.SetupProblem ?? (ConsentPolicy.HasConsent(settings(), inner) ? null : ConsentPolicy.MissingConsent(inner));

    /// <inheritdoc />
    public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken)
    {
        ThrowIfNoConsent();
        return inner.PlanNextStepAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken)
    {
        ThrowIfNoConsent();
        return inner.VerifyAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken)
    {
        ThrowIfNoConsent();
        return inner.ResolveAmbiguityAsync(request, cancellationToken);
    }

    private void ThrowIfNoConsent()
    {
        if (!ConsentPolicy.HasConsent(settings(), inner))
        {
            throw new VisionModelException(VisionModelError.NotConfigured, ConsentPolicy.MissingConsent(inner));
        }
    }
}
