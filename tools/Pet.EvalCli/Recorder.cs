using System.Globalization;
using System.Text.Json;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Engine.Targeting;
using Pet.Reasoning;

namespace Pet.EvalCli;

/// <summary>
/// Turns the debug recordings of a real run (written while "Save debug frames" is on: <c>request-&lt;stem&gt;.json</c>,
/// <c>response-&lt;stem&gt;.json</c>, <c>model-&lt;stem&gt;.json</c>, <c>frame-&lt;stem&gt;.jpg</c> in
/// <c>%LOCALAPPDATA%\aihelper\frames</c>; verification stems end in <c>-verify</c>) into a scenario folder: the planned
/// steps become <c>step-N.json</c> and the verdicts <c>verify-N.json</c> (N = completed steps + 1, the replay numbering),
/// the screen models <c>screen-N.json</c> / <c>screen-vN.json</c>, and <c>scenario.json</c> lists the calls in order with
/// the screen after each step. Expected targets are what the resolver found at recording time, marked
/// <c>"source": "resolver at recording time, review me"</c>: check them before trusting the scores. Frames are copied
/// only with <c>--frames</c>, because they are real captures of the user's screen; never commit those.
/// </summary>
internal static class Recorder
{
    private const string ReviewMe = "resolver at recording time, review me";

    public static int Run(string from, string name, string outRoot, string? since, bool frames)
    {
        if (!Directory.Exists(from))
        {
            Console.Error.WriteLine($"No recordings folder: {from}");
            return 1;
        }

        var exchanges = Directory.EnumerateFiles(from, "request-*.json")
            .Select(path => Path.GetFileNameWithoutExtension(path)["request-".Length..])
            .Select(stem => Read(from, stem))
            .Where(e => e is not null)
            .Select(e => e!)
            .OrderBy(e => e.Time, StringComparer.Ordinal)
            .ThenBy(e => e.Verify)
            .ToList();
        if (since is not null)
        {
            exchanges = [.. exchanges.Where(e => string.CompareOrdinal(e.Time, since) >= 0)];
        }
        else if (exchanges.Count > 0)
        {
            // The last session: the run of exchanges at the end that share the last task.
            var task = exchanges[^1].Task;
            var start = exchanges.Count - 1;
            while (start > 0 && exchanges[start - 1].Task == task)
            {
                start--;
            }

            exchanges = exchanges.GetRange(start, exchanges.Count - start);
        }

        if (exchanges.Count == 0)
        {
            Console.Error.WriteLine($"No recorded model calls in {from} (turn on \"Save debug frames\" and run a task first).");
            return 1;
        }

        var folder = Path.Combine(outRoot, name);
        Directory.CreateDirectory(folder);
        var resolver = new TargetResolver();
        var entries = new List<(ScenarioStep Entry, string Key)>();
        foreach (var exchange in exchanges)
        {
            var n = exchange.History + 1;
            var key = string.Create(CultureInfo.InvariantCulture, $"{(exchange.Verify ? "verify" : "step")}-{n}");
            var screenFile = exchange.Verify ? $"screen-v{n}.json" : $"screen-{n}.json";
            File.Copy(exchange.ModelPath, Path.Combine(folder, screenFile), overwrite: true);
            File.WriteAllText(Path.Combine(folder, key + ".json"), exchange.Response);
            string? frameFile = null;
            if (frames && exchange.FramePath is { } framePath)
            {
                frameFile = exchange.Verify ? $"frame-v{n}.jpg" : $"frame-{n}.jpg";
                File.Copy(framePath, Path.Combine(folder, frameFile), overwrite: true);
            }

            var screen = ScreenModelJson.Deserialize(exchange.ModelText);
            var entry = new ScenarioStep
            {
                Call = exchange.Verify ? "verify" : "plan",
                Screen = screenFile,
                Frame = frameFile,
                Answer = key + ".json",
                Trigger = exchange.Trigger,
                Expected = screen is null ? null : Expect(exchange, screen, resolver),
            };

            // A step planned again for the same history (Back, "It's not there") replaces the earlier one.
            var earlier = entries.FindIndex(e => e.Key == key);
            if (earlier >= 0)
            {
                entries.RemoveAt(earlier);
            }

            entries.Add((entry, key));
        }

        // Each plan step's checks run on the screen of the call after it.
        var steps = entries.Select((e, i) => e.Entry.Call == "plan" && i + 1 < entries.Count
            ? e.Entry with { After = entries[i + 1].Entry.Screen }
            : e.Entry).ToList();
        var scenario = new ScenarioFile
        {
            Task = exchanges[0].Task,
            Scope = exchanges[0].Scope,
            Description = $"Recorded from {exchanges[0].Time} to {exchanges[^1].Time}. Expected targets come from the resolver at recording time: review them.",
            Steps = steps,
        };
        File.WriteAllText(Path.Combine(folder, Scenarios.FileName), JsonSerializer.Serialize(scenario, Scenarios.Json));
        Console.WriteLine($"Wrote {steps.Count} calls to {Path.GetFullPath(folder)}{(frames ? " (with frames: real captures, do not commit them)" : " (no frames)")}.");
        Console.WriteLine("Review the \"expected\" entries in scenario.json, then run the eval.");
        return 0;
    }

    /// <summary>What the recorded answer pointed at on its own screen (to be reviewed), or the recorded verdict.</summary>
    private static ScenarioExpected? Expect(Exchange exchange, ScreenModel screen, TargetResolver resolver)
    {
        StepResponse? step;
        string? outcome = null;
        if (exchange.Verify)
        {
            var verdict = ResponseParser.ParseVerify(exchange.Response);
            if (!verdict.Ok)
            {
                return null;
            }

            outcome = WireEnum<VerifyOutcome>.ToWire(verdict.Value!.Outcome);
            step = verdict.Value.NextStep;
        }
        else
        {
            var parsed = ResponseParser.ParseStep(exchange.Response);
            step = parsed.Ok ? parsed.Value : null;
        }

        if (step is not { Status: StepStatus.Step, Target: { Kind: not TargetKind.None } target })
        {
            return outcome is null ? null : new ScenarioExpected { Outcome = outcome, Source = "recorded verdict" };
        }

        var resolution = resolver.Resolve(target, screen, afterRescan: false);
        if (resolution is TargetResolution.NeedsRescan)
        {
            resolution = resolver.Resolve(target, screen, afterRescan: true);
        }

        return resolution switch
        {
            TargetResolution.Found found => new ScenarioExpected
            {
                Element = found.Match.ElementId,
                Text = target.Text,
                Rect = found.Rect,
                Outcome = outcome,
                Source = ReviewMe,
            },
            TargetResolution.Ambiguous => new ScenarioExpected { Text = target.Text, Clarify = true, Outcome = outcome, Source = ReviewMe },
            _ => new ScenarioExpected { Text = target.Text, Outcome = outcome, Source = "resolver found nothing at recording time; fill in the rect" },
        };
    }

    private static Exchange? Read(string folder, string stem)
    {
        var request = Path.Combine(folder, $"request-{stem}.json");
        var response = Path.Combine(folder, $"response-{stem}.json");
        var model = Path.Combine(folder, $"model-{stem}.json");
        if (!File.Exists(response) || !File.Exists(model))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(request));
            var root = doc.RootElement;
            var responseText = File.ReadAllText(response);
            using (var answer = JsonDocument.Parse(responseText))
            {
                if (answer.RootElement.TryGetProperty("error", out _))
                {
                    // A failed call has nothing to replay.
                    return null;
                }
            }

            var verify = stem.EndsWith("-verify", StringComparison.Ordinal);
            var frame = Path.Combine(folder, $"frame-{stem}.jpg");
            return new Exchange(
                Time: verify ? stem[..^"-verify".Length] : stem,
                Verify: verify,
                Task: root.TryGetProperty("task", out var task) ? task.GetString() ?? string.Empty : string.Empty,
                Scope: root.TryGetProperty("scope", out var scope) ? scope.GetString() ?? "Screen" : "Screen",
                History: root.TryGetProperty("history", out var history) && history.ValueKind == JsonValueKind.Array ? history.GetArrayLength() : 0,
                Trigger: root.TryGetProperty("trigger", out var trigger) ? trigger.GetString() : null,
                Response: responseText,
                ModelPath: model,
                ModelText: File.ReadAllText(model),
                FramePath: File.Exists(frame) ? frame : null);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One recorded model call.</summary>
    private sealed record Exchange(
        string Time,
        bool Verify,
        string Task,
        string Scope,
        int History,
        string? Trigger,
        string Response,
        string ModelPath,
        string ModelText,
        string? FramePath);
}
