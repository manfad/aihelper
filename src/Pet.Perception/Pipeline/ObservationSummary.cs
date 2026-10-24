using System.Globalization;

namespace Pet.Perception.Pipeline;

/// <summary>Human-readable summaries of an <see cref="Observation"/> (step card, ScanCli output).</summary>
public static class ObservationSummary
{
    /// <summary>A few lines: scope, foreground, counts, timings, JSON size and notes.</summary>
    /// <param name="observation">The observation.</param>
    /// <param name="jsonBytes">Size of the compact JSON model.</param>
    public static string Describe(Observation observation, int jsonBytes)
    {
        var model = observation.Model;
        var foreground = model.Foreground is { } fg ? $"{Shorten(fg.Title, 40)} ({fg.Process})" : "none in scope";
        var lines = new List<string>
        {
            $"Scope: {model.Scope.Label}",
            $"Foreground: {foreground}",
            $"Windows: {model.Windows.Count} · Elements: {model.ElementCount}",
            $"Scan {Ms(model.ScanElapsed)} · Capture {Ms(observation.CaptureElapsed)} · JSON {Kb(jsonBytes)}",
        };

        var notes = Notes(observation);
        if (notes.Count > 0)
        {
            lines.Add("Notes: " + string.Join(" · ", notes));
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>One line of key=value pairs for logs and the ScanCli summary file.</summary>
    public static string OneLine(Observation observation, int jsonBytes)
    {
        var model = observation.Model;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"scope=\"{model.Scope.Label}\" windows={model.Windows.Count} elements={model.ElementCount} " +
            $"scanMs={model.ScanElapsed.TotalMilliseconds:0} captureMs={observation.CaptureElapsed.TotalMilliseconds:0} " +
            $"jsonBytes={jsonBytes} excluded={observation.ExcludedWindows} redacted={observation.Redacted.Count} " +
            $"timedOut={model.Windows.Count(w => w.TimedOut)} truncated={model.Windows.Count(w => w.Truncated)} " +
            $"uiaUnavailable={model.Windows.Count(w => w.UiaUnavailable)} ocrLines={(model.Text is { } text ? text.Count.ToString(CultureInfo.InvariantCulture) : "off")} frame={observation.Frame.Rect.Width}x{observation.Frame.Rect.Height}");
    }

    private static List<string> Notes(Observation observation)
    {
        var windows = observation.Model.Windows;
        var notes = new List<string>();
        AddCount(notes, observation.ExcludedWindows, "excluded");
        AddCount(notes, windows.Count(w => w.TimedOut), "timed out");
        AddCount(notes, windows.Count(w => w.Truncated), "truncated");
        AddCount(notes, windows.Count(w => w.UiaUnavailable), "without UIA");
        return notes;
    }

    private static void AddCount(List<string> notes, int count, string label)
    {
        if (count > 0)
        {
            notes.Add($"{count} {label}");
        }
    }

    private static string Ms(TimeSpan elapsed) => string.Create(CultureInfo.InvariantCulture, $"{elapsed.TotalMilliseconds:0} ms");

    private static string Kb(int bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.0} KB");

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
