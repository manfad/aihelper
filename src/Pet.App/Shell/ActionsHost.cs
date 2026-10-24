using System.IO;
using Pet.Actions;
using Pet.Common.Actions;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Perception.Actions;
using Pet.Perception.Uia;
using Pet.Privacy;

namespace Pet.App.Shell;

/// <summary>
/// The engine's actions for the settings in force (M7): the safety policy, the one runner registry (PowerShell, services,
/// UI invoke) and the audit, built again whenever the actions settings change. This is the only place that lists the
/// runners; adding a kind means a new runner and one line here.
/// </summary>
/// <param name="settings">The settings store.</param>
/// <param name="scanner">The UI Automation scanner whose last scan the invoke runner acts on.</param>
/// <param name="audit">The audit log every decided proposal is recorded in.</param>
internal sealed class ActionsHost(SettingsStore settings, UiaScanner scanner, AuditLog audit) : IActionAudit
{
    private ActionsSettings? _builtFor;
    private ActionServices? _current;

    /// <summary>The actions for the current settings (rebuilt only when they changed).</summary>
    public ActionServices Current()
    {
        var wanted = settings.Current.Actions;
        if (_current is null || !ReferenceEquals(_builtFor, wanted))
        {
            var shell = new PowerShellRunner(wanted);
            _current = new ActionServices(
                wanted,
                new ActionPolicy(wanted),
                new ActionRunners([shell, new ServiceRunner(shell), new UiInvokeRunner(scanner)]),
                this);
            _builtFor = wanted;
        }

        return _current;
    }

    /// <inheritdoc />
    public void Record(ActionProposal proposal, ActionPlan? plan, ActionOutcome outcome, bool elevated)
    {
        // The runner's name is its program ("pwsh", "powershell") or "uia"; never the command text.
        var runner = plan is { Executable.Length: > 0 } ? Path.GetFileNameWithoutExtension(plan.Executable).ToLowerInvariant() : "none";
        audit.Append(AuditEntry.ForAction(DateTimeOffset.Now, runner, proposal, outcome, elevated));
    }
}
