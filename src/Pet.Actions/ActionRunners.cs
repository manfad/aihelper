using Pet.Common.Actions;
using Pet.Common.Reasoning;

namespace Pet.Actions;

/// <summary>
/// The one place that maps a proposal kind to its runner. The shell supplies the runners (so this project needs no
/// reference to UI Automation for the invoke runner); adding a kind touches the new runner and the shell's list.
/// </summary>
public sealed class ActionRunners
{
    private readonly IReadOnlyDictionary<ActionKind, IActionRunner> _byKind;

    /// <summary>Creates the registry from the supplied runners; a later runner for the same kind replaces the earlier one.</summary>
    public ActionRunners(IEnumerable<IActionRunner> runners)
    {
        var map = new Dictionary<ActionKind, IActionRunner>();
        foreach (var runner in runners)
        {
            map[runner.Kind] = runner;
        }

        _byKind = map;
    }

    /// <summary>The kinds that have a runner.</summary>
    public IEnumerable<ActionKind> Kinds => _byKind.Keys;

    /// <summary>The runner for <paramref name="kind"/>, or null when none is registered.</summary>
    public IActionRunner? For(ActionKind kind) => _byKind.GetValueOrDefault(kind);

    /// <summary>Plans <paramref name="proposal"/> with its runner; a missing runner is reported as the plan's problem.</summary>
    public ActionPlan Plan(ActionProposal proposal) =>
        For(proposal.Kind)?.Plan(proposal)
        ?? new ActionPlan($"Nothing can run a {proposal.Kind} action on this computer.", false, string.Empty, [], string.Empty, string.Empty);
}
