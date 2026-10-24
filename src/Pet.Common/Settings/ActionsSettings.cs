namespace Pet.Common.Settings;

/// <summary>
/// Pet-performed actions (M7, plan section 5.6). Everything is off by default; even when on, nothing runs until the user
/// approves that exact action in a card, and the built-in deny list (<c>Pet.Privacy.ActionPolicy</c>) cannot be approved
/// away.
/// </summary>
public sealed record ActionsSettings
{
    /// <summary>The shell setting that prefers PowerShell 7 (<c>pwsh.exe</c>) when it is installed.</summary>
    public const string Pwsh = "pwsh";

    /// <summary>The shell setting that always uses Windows PowerShell (<c>powershell.exe</c>).</summary>
    public const string WindowsPowerShell = "powershell";

    /// <summary>Master switch: the pet may offer to run commands and manage services (each one approved in a card).</summary>
    public bool ActionsEnabled { get; init; }

    /// <summary>The pet may also offer to operate the control it points at (UI Automation Invoke / Toggle / SetValue).</summary>
    public bool AllowUiInvoke { get; init; }

    /// <summary>Hard timeout for one command; the process tree is killed after it.</summary>
    public int CommandTimeoutSeconds { get; init; } = 60;

    /// <summary>
    /// When on, a command identical to one the user approved earlier in the same session runs again without the card
    /// (never an elevated or high-risk one). Off by default.
    /// </summary>
    public bool RememberApprovalsForSession { get; init; }

    /// <summary>The user's own deny patterns (case-insensitive regular expressions), added to the built-in list.</summary>
    public IReadOnlyList<string> ExtraDenyPatterns { get; init; } = [];

    /// <summary><see cref="Pwsh"/> (PowerShell 7 when installed, else Windows PowerShell) or <see cref="WindowsPowerShell"/>.</summary>
    public string Shell { get; init; } = Pwsh;

    /// <summary>True once the one-time notice about the consent model was shown (the first time actions were enabled).</summary>
    public bool NoticeShown { get; init; }

    /// <summary>The timeout as a span, clamped to 5 s … 1 h.</summary>
    public TimeSpan Timeout => TimeSpan.FromSeconds(Math.Clamp(CommandTimeoutSeconds, 5, 3600));
}
