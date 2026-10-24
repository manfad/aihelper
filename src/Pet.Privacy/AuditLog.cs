using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pet.Privacy;

/// <summary>
/// One line of the audit log: what left (or would have left) the device in one provider call. Sizes and kinds only:
/// never image content, never text from the screen, never a window title, never a key.
/// </summary>
public sealed record AuditEntry
{
    /// <summary>When the call ended.</summary>
    [JsonPropertyName("t")]
    public DateTimeOffset Time { get; init; }

    /// <summary>Provider name ("Anthropic", "Replay", a local model).</summary>
    [JsonPropertyName("provider")]
    public string Provider { get; init; } = string.Empty;

    /// <summary>True when the frame went off the device (a cloud provider).</summary>
    [JsonPropertyName("offDevice")]
    public bool OffDevice { get; init; }

    /// <summary>The configured endpoint, when the user set one.</summary>
    [JsonPropertyName("endpoint")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Endpoint { get; init; }

    /// <summary>The model that actually answered, when the provider reports it.</summary>
    [JsonPropertyName("model")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    /// <summary>True when a server-side fallback model answered instead of the one asked.</summary>
    [JsonPropertyName("fallback")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FellBack { get; init; }

    /// <summary><c>plan</c>, <c>verify</c> or <c>clarify</c>.</summary>
    [JsonPropertyName("purpose")]
    public string Purpose { get; init; } = string.Empty;

    /// <summary><c>screen</c>, <c>window</c> or <c>region</c>.</summary>
    [JsonPropertyName("scope")]
    public string Scope { get; init; } = string.Empty;

    /// <summary>Images in one request (a clarify call may add a close-up).</summary>
    [JsonPropertyName("images")]
    public int Images { get; init; }

    /// <summary>Encoded image bytes in one request.</summary>
    [JsonPropertyName("imageBytes")]
    public long ImageBytes { get; init; }

    /// <summary>UTF-8 bytes of the packed element list in one request.</summary>
    [JsonPropertyName("elementBytes")]
    public long ElementBytes { get; init; }

    /// <summary>True when the opt-in redaction ran on the image(s) before encoding.</summary>
    [JsonPropertyName("redacted")]
    public bool Redacted { get; init; }

    /// <summary>
    /// How many HTTP requests carried this frame (a repair call or a retry sends it again); null when the provider does not
    /// count (Replay sends nothing).
    /// </summary>
    [JsonPropertyName("requests")]
    public int? Requests { get; init; }

    /// <summary><c>ok</c>, <c>cancelled</c>, or the error kind (<c>RateLimited</c>, <c>Unavailable</c>, …).</summary>
    [JsonPropertyName("outcome")]
    public string Outcome { get; init; } = "ok";

    /// <summary>For an action line (purpose <c>action</c>): run, service or invoke; null for provider calls.</summary>
    [JsonPropertyName("action")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Action { get; init; }

    /// <summary>For an action line: the proposal's risk (low, medium, high).</summary>
    [JsonPropertyName("risk")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Risk { get; init; }

    /// <summary>For an action line: allowed, denied, edited or blocked.</summary>
    [JsonPropertyName("decision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Decision { get; init; }

    /// <summary>For an action line: whether it asked for administrator rights.</summary>
    [JsonPropertyName("elevated")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Elevated { get; init; }

    /// <summary>For an action line that ran: the exit code (null when it was killed or never ran).</summary>
    [JsonPropertyName("exitCode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ExitCode { get; init; }

    /// <summary>For an action line that ran: how long it ran, milliseconds.</summary>
    [JsonPropertyName("durationMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; init; }

    /// <summary>For an action line that ran: bytes of output it produced (never the output itself).</summary>
    [JsonPropertyName("outputBytes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OutputBytes { get; init; }

    /// <summary>
    /// One action line: kind, risk, decision, elevation, exit code, duration and output size of a proposal. Never the
    /// command text or its output (they can hold paths and names from the screen).
    /// </summary>
    /// <param name="time">When the decision (or the run) ended.</param>
    /// <param name="runner">Which runner it went to (<c>powershell</c>, <c>pwsh</c>, <c>uia</c>), or <c>none</c>.</param>
    /// <param name="proposal">The proposal.</param>
    /// <param name="outcome">What became of it.</param>
    /// <param name="elevated">Whether it asked for administrator rights.</param>
    public static AuditEntry ForAction(DateTimeOffset time, string runner, Pet.Common.Reasoning.ActionProposal proposal, Pet.Common.Reasoning.ActionOutcome outcome, bool elevated)
    {
        var ran = outcome.Decision is Pet.Common.Reasoning.ActionDecision.Allowed or Pet.Common.Reasoning.ActionDecision.Edited;
        return new AuditEntry
        {
            Time = time,
            Provider = runner,
            Purpose = "action",
            Scope = "none",
            Action = Pet.Common.Reasoning.WireEnum<Pet.Common.Reasoning.ActionKind>.ToWire(proposal.Kind),
            Risk = Pet.Common.Reasoning.WireEnum<Pet.Common.Reasoning.ActionRisk>.ToWire(proposal.Risk),
            Decision = Pet.Common.Reasoning.WireEnum<Pet.Common.Reasoning.ActionDecision>.ToWire(outcome.Decision),
            Elevated = elevated,
            ExitCode = ran ? outcome.ExitCode : null,
            DurationMs = ran ? (long)Math.Round(outcome.Duration.TotalMilliseconds) : null,
            OutputBytes = ran ? outcome.OutputBytes : null,
            Outcome = !ran ? "not run" : outcome.TimedOut ? "timeout" : outcome.ExitCode is null ? "stopped" : outcome.ExitCode == 0 ? "ok" : "failed",
        };
    }
}

/// <summary>
/// The local audit log (plan section 7): <c>%LOCALAPPDATA%\aihelper\audit.jsonl</c>, one JSON line per provider call
/// that carried a frame, so the user can review what left the machine. Always on (it holds no content); appending is
/// best effort and never breaks a session. Thread-safe.
/// </summary>
/// <param name="path">The file to append to.</param>
public sealed class AuditLog(string path)
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly object _lock = new();

    /// <summary><c>%LOCALAPPDATA%\aihelper\audit.jsonl</c>.</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "audit.jsonl");

    /// <summary>The file this log appends to.</summary>
    public string FilePath { get; } = path;

    /// <summary>Appends one line.</summary>
    /// <returns>False when the line could not be written.</returns>
    public bool Append(AuditEntry entry)
    {
        try
        {
            var line = JsonSerializer.Serialize(entry, Json);
            lock (_lock)
            {
                if (Path.GetDirectoryName(FilePath) is { Length: > 0 } folder)
                {
                    Directory.CreateDirectory(folder);
                }

                File.AppendAllText(FilePath, line + Environment.NewLine);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>How many lines the log holds (0 when it does not exist).</summary>
    public int Count()
    {
        try
        {
            lock (_lock)
            {
                return File.Exists(FilePath) ? File.ReadLines(FilePath).Count(l => l.Length > 0) : 0;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>Deletes the log.</summary>
    /// <returns>False when it could not be deleted (for example open in an editor that locks it).</returns>
    public bool Clear()
    {
        try
        {
            lock (_lock)
            {
                File.Delete(FilePath);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Formats a time the way the log writes it (for summaries).</summary>
    public static string Format(DateTimeOffset time) => time.ToString("O", CultureInfo.InvariantCulture);
}
