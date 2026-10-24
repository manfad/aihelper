using System.Diagnostics;
using System.Text;
using Pet.Common.Actions;
using Pet.Common.Reasoning;
using Pet.Perception.Uia;

namespace Pet.Perception.Actions;

/// <summary>
/// Runs an approved <c>invoke</c> proposal: operates the control the step points at through UI Automation
/// (<see cref="UiaScanner.OperateAsync"/>: Invoke, Toggle or SetValue; never synthetic mouse or keyboard input). The
/// element comes from the engine (<see cref="ActionProposal.Element"/>, the step's resolved target), never from the
/// model. It never needs elevation, and a missing element or pattern is a failed outcome with the reason, not an
/// exception. Exit code 0 means the pattern call was made; whether it had the intended effect is the verifier's call.
/// </summary>
public sealed class UiInvokeRunner : IActionRunner
{
    /// <summary>What the plan names as the "executable" (the audit log's runner name).</summary>
    public const string RunnerName = "uia";

    private readonly UiaScanner _scanner;

    /// <summary>Creates the runner over the app's UI Automation scanner (whose last scan remembers the target).</summary>
    public UiInvokeRunner(UiaScanner scanner) => _scanner = scanner;

    /// <inheritdoc />
    public ActionKind Kind => ActionKind.Invoke;

    /// <inheritdoc />
    public ActionPlan Plan(ActionProposal proposal)
    {
        var element = proposal.Element;
        var kind = proposal.InvokeKind ?? InvokeKind.Click;
        string? problem = element is null ? "There is no control on screen to operate for this step."
            : kind == InvokeKind.SetValue && proposal.Value is null ? "There is no text to enter."
            : null;
        var display = Capitalized(proposal.Display.Replace('_', ' '))
            + (element?.WindowTitle is { Length: > 0 } title ? $" in {title}" : string.Empty);
        IReadOnlyList<string> arguments = element is null
            ? [WireEnum<InvokeKind>.ToWire(kind)]
            : [WireEnum<InvokeKind>.ToWire(kind), element.Id.Value];
        return new ActionPlan(problem, Elevated: false, RunnerName, arguments, string.Empty, display);
    }

    /// <inheritdoc />
    public async Task<ActionOutcome> RunAsync(ActionProposal proposal, IProgress<string>? output, CancellationToken cancellationToken)
    {
        var plan = Plan(proposal);
        if (plan.Problem is not null || proposal.Element is not { } element)
        {
            return Outcome(proposal, exitCode: null, string.Empty, plan.Problem ?? "There is no control to operate.", TimeSpan.Zero);
        }

        var clock = Stopwatch.StartNew();
        try
        {
            var result = await _scanner.OperateAsync(element.Id, element.Window, proposal.InvokeKind ?? InvokeKind.Click, proposal.Value, cancellationToken)
                .ConfigureAwait(false);
            output?.Report(result.Message);
            return result.Succeeded
                ? Outcome(proposal, 0, result.Message, string.Empty, clock.Elapsed)
                : Outcome(proposal, 1, string.Empty, result.Message, clock.Elapsed);
        }
        catch (TimeoutException)
        {
            return Outcome(proposal, null, string.Empty, "The app did not answer in time.", clock.Elapsed) with { TimedOut = true };
        }
        catch (OperationCanceledException)
        {
            return Outcome(proposal, null, string.Empty, "Stopped before the control answered.", clock.Elapsed);
        }
    }

    private ActionOutcome Outcome(ActionProposal proposal, int? exitCode, string stdout, string stderr, TimeSpan duration) => new()
    {
        Kind = Kind,
        Command = proposal.Display,
        Decision = ActionDecision.Allowed,
        ExitCode = exitCode,
        Stdout = stdout,
        Stderr = stderr,
        Duration = duration,
        OutputBytes = Encoding.UTF8.GetByteCount(stdout) + Encoding.UTF8.GetByteCount(stderr),
    };

    private static string Capitalized(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
