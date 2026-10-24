using Pet.Common.Reasoning;

namespace Pet.Reasoning;

/// <summary>
/// Holds the provider in use and lets the shell replace it between sessions (a provider switch in Settings applies to the
/// next session, never in the middle of one). Every member reads the current provider once, so a call that started on
/// one provider finishes there. It never knows which provider it holds.
/// </summary>
/// <param name="initial">The provider to start with.</param>
public sealed class SwitchableVisionModel(IVisionModel initial) : IVisionModel
{
    private volatile IVisionModel _current = initial;

    /// <summary>The provider in use.</summary>
    public IVisionModel Current => _current;

    /// <inheritdoc />
    public string Name => _current.Name;

    /// <inheritdoc />
    public bool SendsDataOffDevice => _current.SendsDataOffDevice;

    /// <inheritdoc />
    public string? SetupProblem => _current.SetupProblem;

    /// <inheritdoc />
    public string? Endpoint => _current.Endpoint;

    /// <inheritdoc />
    public string? ModelLabel => _current.ModelLabel;

    /// <inheritdoc />
    public ModelUsage? LastUsage => _current.LastUsage;

    /// <summary>Uses <paramref name="next"/> from the next call on (the caller makes sure no session is running).</summary>
    public void Use(IVisionModel next) => _current = next;

    /// <inheritdoc />
    public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken) =>
        _current.PlanNextStepAsync(request, cancellationToken);

    /// <inheritdoc />
    public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
        _current.VerifyAsync(request, cancellationToken);

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
        _current.ResolveAmbiguityAsync(request, cancellationToken);
}
