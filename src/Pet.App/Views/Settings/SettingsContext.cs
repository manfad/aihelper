using Pet.App.Theming;
using Pet.App.ViewModels;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>One page of the settings window: a title, when its changes apply, and the page itself (the control).</summary>
public interface ISettingsSection
{
    /// <summary>Title in the section list ("Provider").</summary>
    string Title { get; }

    /// <summary>When changes on this page take effect ("Applies at once", "Applies to the next session").</summary>
    string Applies { get; }

    /// <summary>Reads the current settings into the page (when it is shown, and after changes made elsewhere).</summary>
    void Refresh();
}

/// <summary>What every settings section may use: the settings, the shell's commands, and the shell's privacy services.</summary>
/// <param name="Settings">The settings store (sections write through it).</param>
/// <param name="Shell">The shell view model (consent review, frames, audit log, sessions).</param>
/// <param name="Audit">The audit log.</param>
/// <param name="Hotkeys">The global hotkeys and their registration status.</param>
public sealed record SettingsContext(SettingsStore Settings, ShellViewModel Shell, IAuditFile Audit, IHotkeyStatus Hotkeys)
{
    /// <summary>The app's themes (registry, live apply); set by the shell for the Appearance section.</summary>
    internal ThemeController? Themes { get; init; }
}
