using Pet.Common.Reasoning;

namespace Pet.Common.Actions;

/// <summary>
/// What a runner would do for a proposal, without doing it. The card shows <see cref="DisplayCommandLine"/>, the CLI
/// prints it for a dry run, and <see cref="Problem"/> is the one reason it cannot run (null when it can).
/// </summary>
/// <param name="Problem">Why the proposal cannot run as given, or null.</param>
/// <param name="Elevated">True when Windows will show an elevation prompt before it runs.</param>
/// <param name="Executable">The program that will be started.</param>
/// <param name="Arguments">Its arguments, one per element, exactly as they will be passed.</param>
/// <param name="WorkingDirectory">Where it will run.</param>
/// <param name="DisplayCommandLine">A one-line rendering of the above for people to read.</param>
public sealed record ActionPlan(
    string? Problem,
    bool Elevated,
    string Executable,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    string DisplayCommandLine);

/// <summary>
/// Runs one kind of approved action. Runners never decide whether something may run: the policy and the user's
/// approval happen before <see cref="RunAsync"/> is called, and the text they approved is the text that runs.
/// </summary>
public interface IActionRunner
{
    /// <summary>The proposal kind this runner handles.</summary>
    ActionKind Kind { get; }

    /// <summary>Describes what would run, without running it.</summary>
    ActionPlan Plan(ActionProposal proposal);

    /// <summary>
    /// Runs the approved proposal. Output lines are reported as they arrive; cancelling <paramref name="cancellationToken"/>
    /// stops it (the process tree is killed). The returned outcome has <see cref="ActionOutcome.Decision"/> set to
    /// <see cref="ActionDecision.Allowed"/>; the caller changes it to <see cref="ActionDecision.Edited"/> when it applies.
    /// </summary>
    Task<ActionOutcome> RunAsync(ActionProposal proposal, IProgress<string>? output, CancellationToken cancellationToken);
}
