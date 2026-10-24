using System.Text;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;
using Pet.Reasoning;
using Pet.Reasoning.Providers;

namespace Pet.EvalCli;

/// <summary>
/// The M4 artifact (plan section 6.3): scores the guidance loop offline over recorded scenarios, and turns a real run
/// into a scenario. The default is the replay provider: no network, no capture, no windows. A live provider runs only when
/// asked with <c>--provider</c> (and then needs the scenario's frames). See docs/TESTING.md.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Usage: Pet.EvalCli [--scenarios <folder>] [--only <name>]... [--out <folder>] [--provider Replay|<live provider>]
               Pet.EvalCli record --name <scenario> [--from <frames folder>] [--out <scenarios folder>] [--since <stem>] [--frames]

        Eval (default):
          --scenarios <folder>  scenario root (default: tests/scenarios found upward from here, else scenarios/ beside the tool)
          --only <name>         run only this scenario (repeatable)
          --out <folder>        where eval-report.json, eval-summary.md and audit.jsonl (one line per model call, as
                                the app's audit log writes them) go (default: eval-<timestamp> under the temp folder)
          --provider <name>     Replay (default; replays each scenario's step-N.json / verify-N.json, nothing leaves the
                                machine). Any other provider sends the scenario's frames to it: only when you mean to.

        Record (turn a real run into a scenario):
          --name <scenario>     the new scenario folder's name
          --from <folder>       the debug recordings (default %LOCALAPPDATA%\aihelper\frames)
          --out <folder>        the scenario root to write into (default: the eval's scenario root)
          --since <stem>        start at this recording time stem (yyyyMMdd-HHmmss-fff); default: the last task's run
          --frames              also copy the frames (real captures of your screen: keep them out of git)
        """;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            return args.Length > 0 && args[0] == "record" ? Record(args[1..]) : await EvalAsync(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }
    }

    private static async Task<int> EvalAsync(string[] args)
    {
        var options = Options.Parse(args, ["--scenarios", "--only", "--out", "--provider"], []);
        var root = options.Value("--scenarios") ?? Scenarios.DefaultRoot();
        var only = options.Values("--only");
        var folders = Scenarios.Find(root).Where(f => only.Count == 0 || only.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)).ToList();
        if (folders.Count == 0)
        {
            Console.Error.WriteLine($"No scenarios (folders with {Scenarios.FileName}) under {root}.");
            return 1;
        }

        var providerName = options.Value("--provider") ?? ReplayVisionModel.ProviderName;
        var replay = string.Equals(providerName, ReplayVisionModel.ProviderName, StringComparison.OrdinalIgnoreCase);
        IVisionModel? live = null;
        if (!replay)
        {
            live = VisionModelRegistry.Create(new SettingsStore(SettingsStore.DefaultPath).Load(), providerName);
            if (live.SetupProblem is { } problem)
            {
                Console.Error.WriteLine(problem);
                return 1;
            }

            Console.WriteLine($"Live provider {live.DestinationLabel()}: the scenarios' frames are sent to it.");

            // Real uploads also go to the user's own audit log.
            live = new AuditingVisionModel(live, new AuditLog(AuditLog.DefaultPath));
        }

        var outFolder = options.Value("--out")
            ?? Path.Combine(Path.GetTempPath(), "aihelper-eval-" + DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));

        // Every call of the run is audited beside the report (audit.jsonl), the same lines the app writes per upload.
        var runAudit = new AuditLog(Path.Combine(outFolder, "audit.jsonl"));
        runAudit.Clear();
        IVisionModel Audited(IVisionModel model) => new AuditingVisionModel(model, runAudit);

        // Replay answers from each scenario's own folder; a live provider is shared.
        var evaluator = live is null
            ? new Evaluator(Audited(new ReplayVisionModel(folders[0])), folder => Audited(new ReplayVisionModel(folder)))
            : new Evaluator(Audited(live));
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };

        var results = new List<ScenarioResult>();
        foreach (var folder in folders)
        {
            Console.WriteLine($"Running {Path.GetFileName(folder)}…");
            results.Add(await evaluator.RunAsync(folder, cancel.Token));
        }

        var (json, markdownPath, markdown) = await Report.WriteAsync(outFolder, live?.DestinationLabel() ?? "Replay, offline", results, cancel.Token);
        Console.WriteLine();
        Console.WriteLine(markdown);
        Console.WriteLine($"Wrote {Path.GetFullPath(json)} and {Path.GetFullPath(markdownPath)}");
        Console.WriteLine($"Audit: {runAudit.Count()} line(s) in {Path.GetFullPath(runAudit.FilePath)}");
        return results.Any(r => r.Metrics.Errors > 0) ? 1 : 0;
    }

    private static int Record(string[] args)
    {
        var options = Options.Parse(args, ["--name", "--from", "--out", "--since"], ["--frames"]);
        var name = options.Value("--name") ?? throw new ArgumentException("record needs --name <scenario>.");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"\"{name}\" is not a usable folder name.");
        }

        var from = options.Value("--from")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "frames");
        return Recorder.Run(from, name, options.Value("--out") ?? Scenarios.DefaultRoot(), options.Value("--since"), options.Has("--frames"));
    }

    /// <summary>Plain <c>--name value</c> / <c>--flag</c> parsing; unknown arguments are an error.</summary>
    private sealed class Options
    {
        private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);

        public static Options Parse(string[] args, IReadOnlyCollection<string> valued, IReadOnlyCollection<string> flags)
        {
            var options = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (flags.Contains(arg, StringComparer.OrdinalIgnoreCase))
                {
                    options.Add(arg, string.Empty);
                }
                else if (valued.Contains(arg, StringComparer.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    options.Add(arg, args[++i]);
                }
                else
                {
                    throw new ArgumentException($"Unknown or incomplete argument: {arg}");
                }
            }

            return options;
        }

        public string? Value(string name) => _values.TryGetValue(name, out var list) ? list[^1] : null;

        public IReadOnlyList<string> Values(string name) => _values.TryGetValue(name, out var list) ? list : [];

        public bool Has(string name) => _values.ContainsKey(name);

        private void Add(string name, string value)
        {
            if (!_values.TryGetValue(name, out var list))
            {
                _values[name] = list = [];
            }

            list.Add(value);
        }
    }
}
