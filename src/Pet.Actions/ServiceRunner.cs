using Pet.Common.Actions;
using Pet.Common.Reasoning;

namespace Pet.Actions;

/// <summary>
/// Runs an approved <c>service</c> proposal. The command is the PowerShell service cmdlet the model proposed; this
/// runner only checks that it is one of the service cmdlets, marks everything except <c>Get-Service</c> as needing
/// elevation, and hands the unchanged text to the PowerShell runner.
/// </summary>
public sealed class ServiceRunner : IActionRunner
{
    private static readonly string[] ReadOnly = ["get-service"];
    private static readonly string[] Changing = ["start-service", "stop-service", "restart-service", "set-service", "suspend-service", "resume-service"];

    private readonly PowerShellRunner _shell;

    /// <summary>Creates the runner over the shared PowerShell runner.</summary>
    public ServiceRunner(PowerShellRunner shell) => _shell = shell;

    /// <inheritdoc />
    public ActionKind Kind => ActionKind.Service;

    /// <inheritdoc />
    public ActionPlan Plan(ActionProposal proposal)
    {
        var plan = _shell.Plan(Classify(proposal));
        if (plan.Problem is null && Verb(proposal.Command) is null)
        {
            return plan with { Problem = "A service step must start with Get-Service, Start-Service, Stop-Service, Restart-Service, Set-Service, Suspend-Service or Resume-Service." };
        }

        return plan;
    }

    /// <inheritdoc />
    public Task<ActionOutcome> RunAsync(ActionProposal proposal, IProgress<string>? output, CancellationToken cancellationToken)
    {
        var plan = Plan(proposal);
        if (plan.Problem is not null)
        {
            return Task.FromResult(new ActionOutcome
            {
                Kind = Kind,
                Command = proposal.Command?.Trim() ?? string.Empty,
                Decision = ActionDecision.Allowed,
                Stderr = plan.Problem,
            });
        }

        return RunAsServiceAsync(Classify(proposal), output, cancellationToken);
    }

    private async Task<ActionOutcome> RunAsServiceAsync(ActionProposal proposal, IProgress<string>? output, CancellationToken cancellationToken)
    {
        var outcome = await _shell.RunAsync(proposal, output, cancellationToken).ConfigureAwait(false);
        return outcome with { Kind = Kind };
    }

    /// <summary>The proposal with <see cref="ActionProposal.NeedsElevation"/> set from the cmdlet (the model's flag is only ever raised, never lowered).</summary>
    private static ActionProposal Classify(ActionProposal proposal)
    {
        var verb = Verb(proposal.Command);
        var changes = verb is not null && Changing.Contains(verb);
        return proposal with { NeedsElevation = proposal.NeedsElevation || changes };
    }

    private static string? Verb(string? command)
    {
        var first = command?.TrimStart().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
        return first is not null && (ReadOnly.Contains(first) || Changing.Contains(first)) ? first : null;
    }
}
