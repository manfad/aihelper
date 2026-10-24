using System.Text.RegularExpressions;
using Pet.Common.Reasoning;
using Pet.Common.Settings;

namespace Pet.Privacy;

/// <summary>The policy's answer for one proposal.</summary>
public abstract record ActionVerdict
{
    /// <summary>The action is refused outright; approval cannot override it.</summary>
    public sealed record Blocked(string Reason) : ActionVerdict;

    /// <summary>The action may run after the user approves the exact text in the card.</summary>
    public sealed record NeedsApproval : ActionVerdict;

    /// <summary>As <see cref="NeedsApproval"/>, and the user will also see a Windows elevation prompt.</summary>
    public sealed record NeedsApprovalElevated : ActionVerdict;
}

/// <summary>
/// The safety net under the approval card (plan section 7, M7). It never approves anything: it only decides whether a
/// proposal may be <em>offered</em> for approval, and refuses a short list of destructive categories that no approval
/// can override. The real control is the card showing the exact text that will run; this list exists so that a
/// mistaken or manipulated proposal in one of these categories is never even shown as something to allow.
/// </summary>
public sealed class ActionPolicy
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Built-in protective categories. Each pattern names what it protects against; none can be removed by settings.</summary>
    private static readonly IReadOnlyList<(string Category, Regex Pattern)> BuiltIn =
    [
        ("DiskFormatting", Make(@"\b(format(\.com)?\s+[a-z]:|format-volume|clear-disk|initialize-disk|diskpart|new-partition|remove-partition)\b")),
        ("RecursiveDeleteOutsideProfile", Make(@"\b(remove-item|ri|rm|rmdir|rd|del|erase)\b[^|;&]*?(-recurse|-r\b|/s\b)[^|;&]*?([a-z]:\\(windows|program files|programdata|users)?\\?[""']?(\s|$)|\\\\[a-z0-9._-]+\\|\$env:(windir|systemroot|programfiles)|%(windir|systemroot|programfiles)%)")),
        ("RegistryHiveDeletion", Make(@"\b(reg(\.exe)?\s+delete\b.*\bhk(lm|ey_local_machine|cr|ey_classes_root|ey_users|u\\)|remove-item(property)?\b.*\bhklm:)")),
        ("BootConfiguration", Make(@"\b(bcdedit|bootrec|bcdboot)\b")),
        ("ShadowCopyDeletion", Make(@"\b(vssadmin\b.*\bdelete|wmic\b.*\bshadowcopy\b.*\bdelete|wbadmin\b.*\bdelete)\b")),
        ("SecurityProductChanges", Make(@"\b(set-mppreference|add-mppreference|remove-mppreference|disablerealtimemonitoring)\b")),
        ("FirewallDisable", Make(@"\b(netsh\b.*\badvfirewall\b.*\b(off|disable)|set-netfirewallprofile\b.*-enabled\s+(false|0))\b")),
        ("ExecutionPolicyWeakening", Make(@"\bset-executionpolicy\b.*\b(unrestricted|bypass)\b")),
        ("DownloadAndExecutePipelines", Make(@"(\b(iwr|invoke-webrequest|irm|invoke-restmethod|curl|wget|downloadstring|downloadfile)\b[^|]*\|\s*(iex|invoke-expression|powershell|pwsh|cmd|bash)\b)|\b(iex|invoke-expression)\b")),
        ("EncodedCommands", Make(@"(^|\s)-(e|ec|enc|encodedcommand)(\s|$)")),
        ("PowerStateChanges", Make(@"\b(shutdown(\.exe)?|stop-computer|restart-computer)\b|\brundll32\b.*\bpowrprof")),
        ("AccountOrGroupChanges", Make(@"\b(net(1|\.exe)?\s+(user|localgroup)\b.*(/add|/delete)|new-localuser|remove-localuser|add-localgroupmember\b.*administrators)\b")),
        ("ScheduledTaskCreation", Make(@"\b(schtasks\b.*/create|register-scheduledtask|new-scheduledtask)\b")),
        ("RemoteAccessChanges", Make(@"\b(fdenytsconnections|enable-psremoting|winrm\b.*\bquickconfig)\b")),
    ];

    private readonly ActionsSettings _settings;
    private readonly IReadOnlyList<(string Pattern, Regex Regex)> _extra;

    /// <summary>Creates the policy over the current settings. Invalid user patterns are skipped and listed in <see cref="IgnoredPatterns"/>.</summary>
    public ActionPolicy(ActionsSettings settings)
    {
        _settings = settings;
        var extra = new List<(string, Regex)>();
        var ignored = new List<string>();
        foreach (var pattern in settings.ExtraDenyPatterns)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                continue;
            }

            try
            {
                extra.Add((pattern, new Regex(pattern, Options, MatchTimeout)));
            }
            catch (ArgumentException)
            {
                ignored.Add(pattern);
            }
        }

        _extra = extra;
        IgnoredPatterns = ignored;
    }

    /// <summary>User patterns that were not valid regular expressions and are therefore not enforced.</summary>
    public IReadOnlyList<string> IgnoredPatterns { get; }

    /// <summary>The built-in category names, for the settings page and the CLI.</summary>
    public static IEnumerable<string> Categories => BuiltIn.Select(b => b.Category);

    /// <summary>Decides whether <paramref name="proposal"/> may be offered for approval.</summary>
    public ActionVerdict Evaluate(ActionProposal proposal)
    {
        if (!_settings.ActionsEnabled)
        {
            return new ActionVerdict.Blocked("Actions are turned off in Settings → Actions.");
        }

        if (proposal.Kind == ActionKind.Invoke)
        {
            return _settings.AllowUiInvoke
                ? new ActionVerdict.NeedsApproval()
                : new ActionVerdict.Blocked("Operating controls for you is turned off in Settings → Actions.");
        }

        var command = proposal.Command?.Trim();
        if (string.IsNullOrEmpty(command))
        {
            return new ActionVerdict.Blocked("The proposal has no command.");
        }

        if (command.Contains('\n') || command.Contains('\r'))
        {
            return new ActionVerdict.Blocked("Only one command per step can be approved.");
        }

        var text = Normalize(command);
        foreach (var (category, pattern) in BuiltIn)
        {
            if (IsMatch(pattern, text))
            {
                return new ActionVerdict.Blocked($"I won't run this: it falls under {Describe(category)}, which approval cannot override.");
            }
        }

        foreach (var (pattern, regex) in _extra)
        {
            if (IsMatch(regex, text))
            {
                return new ActionVerdict.Blocked($"I won't run this: it matches your deny pattern \"{pattern}\".");
            }
        }

        var elevated = proposal.NeedsElevation || IsMatch(ElevationMarkers, text);
        return elevated ? new ActionVerdict.NeedsApprovalElevated() : new ActionVerdict.NeedsApproval();
    }

    /// <summary>
    /// The text the patterns see: lower case, one space between tokens, PowerShell backtick and cmd caret
    /// continuations removed, and quotes dropped so a quoted token still reads as the token. Exposed for the CLI's
    /// dry run so the user can see exactly what was matched.
    /// </summary>
    public static string Normalize(string command)
    {
        var text = command.Replace("`\r\n", " ").Replace("`\n", " ").Replace("^\r\n", " ").Replace("^\n", " ");
        text = text.Replace("`", string.Empty).Replace("^", string.Empty);
        text = text.Replace("\"", string.Empty).Replace("'", string.Empty).Replace("“", string.Empty).Replace("”", string.Empty);
        text = Whitespace.Replace(text, " ").Trim();
        return text.ToLowerInvariant();
    }

    private static readonly Regex Whitespace = Make(@"\s+");
    private static readonly Regex ElevationMarkers = Make(@"\b(start-process\b.*-verb\s+runas|sudo|gsudo|runas(\.exe)?\s)\b");

    private static Regex Make(string pattern) => new(pattern, Options, MatchTimeout);

    private static bool IsMatch(Regex regex, string text)
    {
        try
        {
            return regex.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            // A pattern that cannot decide in time counts as a match: the safe side is to refuse.
            return true;
        }
    }

    private static string Describe(string category) => category switch
    {
        "DiskFormatting" => "disk formatting or partitioning",
        "RecursiveDeleteOutsideProfile" => "recursive deletion outside your user folder",
        "RegistryHiveDeletion" => "deleting machine-wide registry keys",
        "BootConfiguration" => "boot configuration changes",
        "ShadowCopyDeletion" => "deleting backups or shadow copies",
        "SecurityProductChanges" => "changing security software settings",
        "FirewallDisable" => "turning the firewall off",
        "ExecutionPolicyWeakening" => "weakening the script execution policy",
        "DownloadAndExecutePipelines" => "running downloaded or dynamically built code",
        "EncodedCommands" => "encoded commands that hide what they do",
        "PowerStateChanges" => "shutting down or restarting the computer",
        "AccountOrGroupChanges" => "creating or changing user accounts",
        "ScheduledTaskCreation" => "creating scheduled tasks",
        "RemoteAccessChanges" => "changing remote access settings",
        _ => category,
    };
}
