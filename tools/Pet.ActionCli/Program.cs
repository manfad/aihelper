using System.Text;
using System.Text.Json;
using Pet.Actions;
using Pet.Common.Actions;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.ActionCli;

/// <summary>
/// The M7 artifact: shows what the app would do with an action proposal, without the app. <c>--dry-run</c> prints the
/// policy's verdict, the text the policy's patterns saw (<see cref="ActionPolicy.Normalize"/>) and the runner's plan
/// (<see cref="ActionPlan.DisplayCommandLine"/>); nothing runs. <c>--run … --yes</c> really runs it, for the user only:
/// the same policy refuses first, and the run is recorded in the audit log like one from the app. See docs/TESTING.md.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Usage: Pet.ActionCli --dry-run <proposal.json>
               Pet.ActionCli --run <proposal.json> --yes

          --dry-run <file>  print the policy verdict, the normalized text it matched against, and the plan
                            (the exact program, arguments and folder); nothing runs
          --run <file>      run the proposal after the policy allowed it; needs --yes (your approval, like Allow)
          --yes             confirms --run

        <file> is a proposal object as a step carries it ({"kind": "service", "command": "Get-Service -Name Spooler", ...})
        or a whole step JSON with a "proposal". Your Settings → Actions (shell, timeout, extra deny patterns) apply; the
        master switch is treated as on so the verdict is about the command itself (the app also needs it on). Invoke
        proposals need a live control from a scan and cannot be planned here.
        """;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = false };

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var (mode, file, yes) = Parse(args);
        if (mode is null || file is null)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        ActionProposal proposal;
        try
        {
            proposal = Load(file);
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not read {file}: {ex.Message}");
            return 2;
        }

        var configured = new SettingsStore(SettingsStore.DefaultPath).Load().Actions;
        var settings = configured with { ActionsEnabled = true, AllowUiInvoke = true };
        var policy = new ActionPolicy(settings);
        var shell = new PowerShellRunner(settings);
        var runners = new ActionRunners([shell, new ServiceRunner(shell)]);
        var verdict = policy.Evaluate(proposal);
        var plan = runners.Plan(proposal);

        Print(file, proposal, verdict, plan, configured, policy);
        if (mode == "--dry-run")
        {
            Console.WriteLine("Nothing was run (dry run).");
            return verdict is ActionVerdict.Blocked || plan.Problem is not null ? 1 : 0;
        }

        if (verdict is ActionVerdict.Blocked || plan.Problem is not null)
        {
            Console.WriteLine("Not run: the policy or the runner refused it.");
            Audit(plan, proposal, new ActionOutcome { Kind = proposal.Kind, Command = proposal.Display, Decision = ActionDecision.Blocked }, verdict);
            return 1;
        }

        if (!yes)
        {
            Console.WriteLine("Not run: add --yes to run exactly the command above.");
            return 1;
        }

        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        Console.WriteLine("Running… (Ctrl+C stops it)");
        var output = new Progress<string>(line => Console.WriteLine($"  | {line}"));
        var outcome = await runners.For(proposal.Kind)!.RunAsync(proposal, output, cancel.Token);
        Console.WriteLine(outcome.Describe());
        Audit(plan, proposal, outcome, verdict);
        return outcome.Succeeded ? 0 : 1;
    }

    private static void Print(string file, ActionProposal proposal, ActionVerdict verdict, ActionPlan plan, ActionsSettings configured, ActionPolicy policy)
    {
        Console.WriteLine($"Proposal:   {Path.GetFileName(file)}");
        Console.WriteLine($"  kind {WireEnum<ActionKind>.ToWire(proposal.Kind)}, risk {WireEnum<ActionRisk>.ToWire(proposal.Risk)}, needs_elevation {(proposal.NeedsElevation ? "true" : "false")}");
        Console.WriteLine($"  command:  {proposal.Display}");
        Console.WriteLine($"Normalized: {ActionPolicy.Normalize(proposal.Command ?? proposal.Display)}");
        Console.WriteLine(verdict switch
        {
            ActionVerdict.Blocked blocked => $"Verdict:    Blocked: {blocked.Reason}",
            ActionVerdict.NeedsApprovalElevated => "Verdict:    NeedsApprovalElevated (the card, then the Windows administrator prompt)",
            _ => "Verdict:    NeedsApproval (the card)",
        });
        Console.WriteLine($"Plan:       {plan.DisplayCommandLine}");
        Console.WriteLine($"  executable {plan.Executable}");
        Console.WriteLine($"  folder     {plan.WorkingDirectory}");
        Console.WriteLine($"  elevated   {(plan.Elevated ? "yes" : "no")}");
        if (plan.Problem is { } problem)
        {
            Console.WriteLine($"  problem    {problem}");
        }

        if (!configured.ActionsEnabled)
        {
            Console.WriteLine("Note:       actions are off in Settings → Actions, so the app would drop this proposal.");
        }

        if (policy.IgnoredPatterns.Count > 0)
        {
            Console.WriteLine($"Note:       not enforced (invalid patterns): {string.Join("  ", policy.IgnoredPatterns)}");
        }
    }

    private static void Audit(ActionPlan plan, ActionProposal proposal, ActionOutcome outcome, ActionVerdict verdict)
    {
        var runner = plan.Executable.Length > 0 ? Path.GetFileNameWithoutExtension(plan.Executable).ToLowerInvariant() : "none";
        var elevated = verdict is ActionVerdict.NeedsApprovalElevated || plan.Elevated;
        new AuditLog(AuditLog.DefaultPath).Append(AuditEntry.ForAction(DateTimeOffset.Now, runner, proposal, outcome, elevated));
    }

    /// <summary>A proposal object, or the "proposal" of a step.</summary>
    private static ActionProposal Load(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var element = document.RootElement.TryGetProperty("proposal", out var nested) && nested.ValueKind == JsonValueKind.Object
            ? nested
            : document.RootElement;
        return element.Deserialize<ActionProposal>(Json) ?? throw new InvalidDataException("No proposal in the file.");
    }

    private static (string? Mode, string? File, bool Yes) Parse(string[] args)
    {
        string? mode = null;
        string? file = null;
        var yes = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--dry-run" or "--run" when i + 1 < args.Length && mode is null:
                    mode = args[i];
                    file = args[++i];
                    break;
                case "--yes":
                    yes = true;
                    break;
                default:
                    return (null, null, false);
            }
        }

        return (mode, file, yes);
    }
}
