using System.Diagnostics;
using System.Text;
using Pet.Common.Actions;
using Pet.Common.Reasoning;
using Pet.Common.Settings;

namespace Pet.Actions;

/// <summary>
/// Runs an approved <c>run</c> proposal in PowerShell: <c>pwsh.exe</c> when installed and chosen, else Windows
/// PowerShell, with <c>-NoProfile -NonInteractive</c> and the approved text passed as the single <c>-Command</c>
/// argument. Nothing is added to or expanded in that text here. Output is streamed line by line and capped in the
/// outcome; the hard timeout from settings kills the whole process tree. An elevated proposal is started through the
/// shell with the <c>runas</c> verb (the Windows prompt is the user's second approval); its output cannot be piped, so
/// it is redirected to a temporary file that is read back and deleted.
/// </summary>
public sealed class PowerShellRunner : IActionRunner
{
    private static readonly string[] BaseArguments = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command"];

    private readonly ActionsSettings _settings;
    private readonly Func<string?> _userProfile;

    /// <summary>Creates the runner over the current settings.</summary>
    public PowerShellRunner(ActionsSettings settings, Func<string?>? userProfile = null)
    {
        _settings = settings;
        _userProfile = userProfile ?? (() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    /// <inheritdoc />
    public ActionKind Kind => ActionKind.Run;

    /// <inheritdoc />
    public ActionPlan Plan(ActionProposal proposal)
    {
        var command = proposal.Command?.Trim() ?? string.Empty;
        var executable = ResolveShell(_settings.Shell);
        var directory = ResolveDirectory(proposal.WorkingDirectory);
        var arguments = new List<string>(BaseArguments) { command };
        var display = $"{Path.GetFileName(executable)} {string.Join(' ', BaseArguments)} \"{command}\"";
        string? problem = null;
        if (command.Length == 0)
        {
            problem = "There is no command to run.";
        }
        else if (command.Contains('\n') || command.Contains('\r'))
        {
            problem = "Only one line can be run per step.";
        }
        else if (executable is null)
        {
            problem = "PowerShell was not found on this computer.";
        }
        else if (!Directory.Exists(directory))
        {
            problem = $"The working folder does not exist: {directory}";
        }

        return new ActionPlan(problem, proposal.NeedsElevation, executable ?? "powershell.exe", arguments, directory, display);
    }

    /// <inheritdoc />
    public async Task<ActionOutcome> RunAsync(ActionProposal proposal, IProgress<string>? output, CancellationToken cancellationToken)
    {
        var plan = Plan(proposal);
        var command = proposal.Command?.Trim() ?? string.Empty;
        if (plan.Problem is not null)
        {
            return new ActionOutcome { Kind = Kind, Command = command, Decision = ActionDecision.Allowed, Stderr = plan.Problem };
        }

        return plan.Elevated
            ? await RunElevatedAsync(plan, command, output, cancellationToken).ConfigureAwait(false)
            : await RunDirectAsync(plan, command, output, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ActionOutcome> RunDirectAsync(ActionPlan plan, string command, IProgress<string>? output, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(plan.Executable)
        {
            WorkingDirectory = plan.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in plan.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var stdout = new Capture(ActionOutcome.MaxStdout, output);
        var stderr = new Capture(ActionOutcome.MaxStderr, output);
        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => stdout.Add(e.Data);
        process.ErrorDataReceived += (_, e) => stderr.Add(e.Data);

        var clock = Stopwatch.StartNew();
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new ActionOutcome { Kind = Kind, Command = command, Decision = ActionDecision.Allowed, Stderr = $"Could not start PowerShell: {ex.Message}" };
        }

        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var (exitCode, timedOut) = await WaitAsync(process, _settings.Timeout, cancellationToken).ConfigureAwait(false);
        clock.Stop();
        return new ActionOutcome
        {
            Kind = Kind,
            Command = command,
            Decision = ActionDecision.Allowed,
            ExitCode = exitCode,
            Stdout = stdout.Text,
            Stderr = timedOut ? Join(stderr.Text, $"Stopped after {_settings.Timeout.TotalSeconds:0} s.") : stderr.Text,
            Duration = clock.Elapsed,
            TimedOut = timedOut,
            OutputBytes = stdout.Bytes + stderr.Bytes,
        };
    }

    private async Task<ActionOutcome> RunElevatedAsync(ActionPlan plan, string command, IProgress<string>? output, CancellationToken cancellationToken)
    {
        // Output of an elevated process cannot be redirected across the integrity boundary; the approved text runs
        // unchanged inside a script block whose streams go to a temp file this process can read afterwards.
        var log = Path.Combine(Path.GetTempPath(), $"aihelper-action-{Guid.NewGuid():N}.log");
        var wrapped = $"& {{ {command} }} *> '{log.Replace("'", "''")}'; exit $LASTEXITCODE";
        var start = new ProcessStartInfo(plan.Executable)
        {
            WorkingDirectory = plan.WorkingDirectory,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var argument in plan.Arguments.Take(plan.Arguments.Count - 1))
        {
            start.ArgumentList.Add(argument);
        }

        start.ArgumentList.Add(wrapped);

        var clock = Stopwatch.StartNew();
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("No process was started.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // ERROR_CANCELLED (1223): the user declined the elevation prompt.
            var declined = ex is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 };
            return new ActionOutcome
            {
                Kind = Kind,
                Command = command,
                Decision = declined ? ActionDecision.Denied : ActionDecision.Allowed,
                Stderr = declined ? "The elevation prompt was declined." : $"Could not start PowerShell as administrator: {ex.Message}",
                Duration = clock.Elapsed,
            };
        }

        using (process)
        {
            var (exitCode, timedOut) = await WaitAsync(process, _settings.Timeout, cancellationToken).ConfigureAwait(false);
            clock.Stop();
            var text = string.Empty;
            long bytes = 0;
            try
            {
                if (File.Exists(log))
                {
                    text = await File.ReadAllTextAsync(log, CancellationToken.None).ConfigureAwait(false);
                    bytes = new FileInfo(log).Length;
                    File.Delete(log);
                }
            }
            catch (IOException)
            {
                // The elevated process may still hold the file for a moment; the outcome is still reported.
            }

            foreach (var line in text.Split('\n'))
            {
                output?.Report(line.TrimEnd('\r'));
            }

            return new ActionOutcome
            {
                Kind = Kind,
                Command = command,
                Decision = ActionDecision.Allowed,
                ExitCode = exitCode,
                Stdout = ActionOutcome.Cap(text, ActionOutcome.MaxStdout),
                Stderr = timedOut ? $"Stopped after {_settings.Timeout.TotalSeconds:0} s." : string.Empty,
                Duration = clock.Elapsed,
                TimedOut = timedOut,
                OutputBytes = bytes,
            };
        }
    }

    /// <summary>Waits for exit, the timeout or cancellation; the last two kill the whole process tree.</summary>
    private static async Task<(int? ExitCode, bool TimedOut)> WaitAsync(Process process, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timer.Token).ConfigureAwait(false);
            return (process.ExitCode, false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Already gone.
            }

            var timedOut = !cancellationToken.IsCancellationRequested;
            return (null, timedOut);
        }
    }

    /// <summary>The PowerShell executable for the setting, or null when none is installed.</summary>
    public static string? ResolveShell(string shell)
    {
        if (string.Equals(shell, ActionsSettings.Pwsh, StringComparison.OrdinalIgnoreCase) && FindOnPath("pwsh.exe") is { } pwsh)
        {
            return pwsh;
        }

        var system = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        return File.Exists(system) ? system : FindOnPath("powershell.exe");
    }

    private string ResolveDirectory(string? requested)
    {
        var fallback = _userProfile() ?? Path.GetTempPath();
        if (string.IsNullOrWhiteSpace(requested))
        {
            return fallback;
        }

        var expanded = Environment.ExpandEnvironmentVariables(requested.Trim().Trim('"'));
        return Path.IsPathRooted(expanded) ? expanded : Path.Combine(fallback, expanded);
    }

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(folder.Trim(), fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // A malformed PATH entry; skip it.
            }
        }

        return null;
    }

    private static string Join(string first, string second) =>
        string.IsNullOrEmpty(first) ? second : first.TrimEnd() + Environment.NewLine + second;

    /// <summary>Collects a stream's lines, reports each, and keeps a capped tail.</summary>
    private sealed class Capture(int max, IProgress<string>? output)
    {
        private readonly StringBuilder _text = new();
        private readonly object _lock = new();

        public long Bytes { get; private set; }

        public string Text
        {
            get
            {
                lock (_lock)
                {
                    return ActionOutcome.Cap(_text.ToString().TrimEnd(), max);
                }
            }
        }

        public void Add(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_lock)
            {
                Bytes += Encoding.UTF8.GetByteCount(line) + 1;
                _text.AppendLine(line);
                if (_text.Length > max * 4)
                {
                    _text.Remove(0, _text.Length - max * 2);
                }
            }

            output?.Report(line);
        }
    }
}
