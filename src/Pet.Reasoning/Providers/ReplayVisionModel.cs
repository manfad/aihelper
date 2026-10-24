using System.Globalization;
using Pet.Common.Reasoning;

namespace Pet.Reasoning.Providers;

/// <summary>
/// A local, offline <see cref="IVisionModel"/> that replays hand-written or recorded steps from a scenario folder
/// (<c>tests/scenarios/&lt;name&gt;/step-&lt;N&gt;.json</c>, copied next to the app as <c>scenarios/&lt;name&gt;</c>). The step
/// returned is the one after the completed history, so Done and Skip advance while Back and "It's not there" repeat
/// the current step; past the last file it answers complete. Verifications replay <c>verify-&lt;N&gt;.json</c> when present.
/// Every file goes through <see cref="ResponseParser"/>, so a scenario must satisfy the same contract as a live model.
/// Nothing leaves the machine.
/// </summary>
public sealed class ReplayVisionModel : IVisionModel
{
    /// <summary>Provider name.</summary>
    public const string ProviderName = "Replay";

    /// <summary>The scenario used when settings name none.</summary>
    public const string DefaultScenario = "wallpaper-replay";

    private static readonly TimeSpan ThinkingDelay = TimeSpan.FromMilliseconds(400);

    private readonly string _folder;

    /// <summary>Replays the scenario in <paramref name="folder"/>.</summary>
    public ReplayVisionModel(string folder) => _folder = folder;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public bool SendsDataOffDevice => false;

    /// <summary>The scenario folder.</summary>
    public string Folder => _folder;

    /// <inheritdoc />
    public string? SetupProblem => StepFiles().Count == 0
        ? $"The replay scenario has no step-<N>.json files: {_folder}"
        : null;

    /// <summary>Where a scenario lives: an explicit folder, or <c>scenarios/&lt;name&gt;</c> next to the app.</summary>
    /// <param name="folder">Explicit folder from settings, or null.</param>
    /// <param name="scenario">Scenario name, or null for <see cref="DefaultScenario"/>.</param>
    public static string ResolveFolder(string? folder, string? scenario) =>
        !string.IsNullOrWhiteSpace(folder)
            ? folder
            : Path.Combine(AppContext.BaseDirectory, "scenarios", string.IsNullOrWhiteSpace(scenario) ? DefaultScenario : scenario);

    /// <inheritdoc />
    public async Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken)
    {
        // A short pause so the pet visibly thinks, as it would with a live model.
        await Task.Delay(ThinkingDelay, cancellationToken).ConfigureAwait(false);
        var files = StepFiles();
        if (files.Count == 0)
        {
            throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);
        }

        var index = request.History.Count;
        if (index >= files.Count)
        {
            return new StepResponse
            {
                Status = StepStatus.Complete,
                Instruction = "That was the last step of this replay. All done!",
                Action = StepAction.Look,
                Target = new TargetSpec { Kind = TargetKind.None },
                Progress = new StepProgress(files.Count, files.Count),
            };
        }

        var text = await File.ReadAllTextAsync(files[index], cancellationToken).ConfigureAwait(false);
        var parsed = ResponseParser.ParseStep(text);
        return parsed.Ok
            ? parsed.Value!
            : throw new VisionModelException(VisionModelError.Malformed, $"{Path.GetFileName(files[index])} does not fit the step contract ({parsed.Error}).");
    }

    /// <summary>
    /// Replays <c>verify-&lt;N&gt;.json</c> for the step being verified (N = completed steps + 1, the same numbering as
    /// <c>step-&lt;N&gt;.json</c>); without that file the step counts as verified. When the file answers off_route or
    /// error_dialog and the step under verification already is that file's <c>next_step</c>, it answers verified, so a
    /// replayed detour is taken once rather than forever.
    /// </summary>
    public async Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken)
    {
        await Task.Delay(ThinkingDelay, cancellationToken).ConfigureAwait(false);
        var verified = new VerifyResponse { Outcome = VerifyOutcome.Verified, Explanation = "Nice, that's done." };
        var path = Path.Combine(_folder, string.Create(CultureInfo.InvariantCulture, $"verify-{request.History.Count + 1}.json"));
        if (!File.Exists(path))
        {
            return verified;
        }

        var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        var parsed = ResponseParser.ParseVerify(text);
        if (!parsed.Ok)
        {
            throw new VisionModelException(VisionModelError.Malformed, $"{Path.GetFileName(path)} does not fit the verify contract ({parsed.Error}).");
        }

        var response = parsed.Value!;
        return response.NextStep is { } next && string.Equals(next.Instruction, request.Step.Instruction, StringComparison.Ordinal)
            ? verified
            : response;
    }

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new ClarifyResponse
        {
            Question = "Which one do you mean?",
            Options = [.. request.Candidates.Select(c => c.Label)],
        });

    private List<string> StepFiles()
    {
        if (!Directory.Exists(_folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(_folder, "step-*.json")
            .Select(path => (Path: path, Number: StepNumber(path)))
            .Where(f => f.Number > 0)
            .OrderBy(f => f.Number)
            .Select(f => f.Path)];
    }

    private static int StepNumber(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        return int.TryParse(stem.AsSpan("step-".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
