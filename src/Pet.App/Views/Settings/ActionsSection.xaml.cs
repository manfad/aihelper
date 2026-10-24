using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pet.Actions;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.App.Views.Settings;

/// <summary>
/// Actions settings (M7): the master switch (with a one-time notice the first time it is turned on), operating controls,
/// remembering approvals, the command timeout and shell, the user's extra deny patterns (with the ones that are not
/// valid and therefore not enforced), and the built-in refused categories as read-only text.
/// </summary>
public partial class ActionsSection : UserControl, ISettingsSection
{
    /// <summary>The one-time notice, shown the first time actions are turned on.</summary>
    internal const string Notice =
        "Turning this on lets the pet offer to do a step for you: run one PowerShell command, manage a Windows service, or "
        + "(if you also allow it) operate the control it points at.\n\n"
        + "• Nothing runs by itself. Each action appears in a card with the exact text that will run; it runs only when you "
        + "click Allow. You can edit it, deny it, or do the step by hand.\n"
        + "• Commands run as you. One that needs administrator rights also shows the Windows prompt, which is your second "
        + "approval.\n"
        + "• A short built-in list (and your own patterns) refuses some destructive commands outright. It is a safety net: "
        + "read the card.\n"
        + "• Each proposal adds one line to the audit log, never the command text or its output.\n\n"
        + "Turn actions on?";

    private readonly SettingsContext _context;
    private bool _refreshing;

    /// <summary>Creates the section.</summary>
    public ActionsSection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        ShellBox.ItemsSource = new[]
        {
            new { Value = ActionsSettings.Pwsh, Label = "PowerShell 7 (pwsh) when installed, else Windows PowerShell" },
            new { Value = ActionsSettings.WindowsPowerShell, Label = "Always Windows PowerShell (powershell.exe)" },
        };
        ShellBox.DisplayMemberPath = "Label";
        ShellBox.SelectedValuePath = "Value";
        Categories.Text = string.Join(Environment.NewLine, ActionPolicy.Categories.Select(c => "• " + Words(c)));
    }

    /// <inheritdoc />
    public string Title => "Actions";

    /// <inheritdoc />
    public string Applies => "Applies to the next proposal.";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Actions;

    /// <inheritdoc />
    public void Refresh()
    {
        _refreshing = true;
        var a = _context.Settings.Current.Actions;
        Enabled.IsChecked = a.ActionsEnabled;
        UiInvoke.IsChecked = a.AllowUiInvoke;
        UiInvoke.IsEnabled = a.ActionsEnabled;
        Remember.IsChecked = a.RememberApprovalsForSession;
        Remember.IsEnabled = a.ActionsEnabled;
        Timeout.Text = ((int)a.Timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        ShellBox.SelectedValue = string.Equals(a.Shell, ActionsSettings.WindowsPowerShell, StringComparison.OrdinalIgnoreCase)
            ? ActionsSettings.WindowsPowerShell
            : ActionsSettings.Pwsh;
        ShellPath.Text = PowerShellRunner.ResolveShell(a.Shell) is { } path ? $"Runs: {path}" : "PowerShell was not found on this computer.";
        Patterns.Text = string.Join(Environment.NewLine, a.ExtraDenyPatterns);
        var ignored = new ActionPolicy(a).IgnoredPatterns;
        Ignored.Text = ignored.Count == 0 ? string.Empty : "Not enforced (not valid regular expressions): " + string.Join("  ", ignored);
        _refreshing = false;
    }

    private void OnEnabledChanged(object sender, RoutedEventArgs e)
    {
        var on = Enabled.IsChecked == true;
        var current = _context.Settings.Current.Actions;
        if (on && !current.NoticeShown)
        {
            var answer = MessageBox.Show(Window.GetWindow(this), Notice, "Pet actions", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel);
            if (answer != MessageBoxResult.OK)
            {
                Refresh();
                return;
            }
        }

        _context.Settings.Update(s => s with { Actions = s.Actions with { ActionsEnabled = on, NoticeShown = s.Actions.NoticeShown || on } });
        Status.Text = on ? "Actions are on: the pet may offer to do a step; you approve each one." : "Actions are off: the pet only points.";
        Refresh();
    }

    private void OnTogglesChanged(object sender, RoutedEventArgs e) =>
        _context.Settings.Update(s => s with
        {
            Actions = s.Actions with { AllowUiInvoke = UiInvoke.IsChecked == true, RememberApprovalsForSession = Remember.IsChecked == true },
        });

    private void OnShellChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_refreshing && ShellBox.SelectedValue is string shell)
        {
            _context.Settings.Update(s => s with { Actions = s.Actions with { Shell = shell } });
            Refresh();
        }
    }

    private void OnApplyTimeout(object sender, RoutedEventArgs e)
    {
        var current = _context.Settings.Current.Actions.CommandTimeoutSeconds;
        var seconds = int.TryParse(Timeout.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? Math.Clamp(value, 5, 3600) : current;
        _context.Settings.Update(s => s with { Actions = s.Actions with { CommandTimeoutSeconds = seconds } });
        Status.Text = $"Commands stop after {seconds} s.";
        Refresh();
    }

    private void OnSavePatterns(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<string> patterns = [.. Patterns.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];
        _context.Settings.Update(s => s with { Actions = s.Actions with { ExtraDenyPatterns = patterns } });
        Status.Text = $"{patterns.Count} pattern(s) saved.";
        Refresh();
    }

    /// <summary>"DiskFormatting" → "Disk formatting".</summary>
    private static string Words(string category)
    {
        var spaced = Regex.Replace(category, "(?<=[a-z])(?=[A-Z])", " ");
        return spaced.Length == 0 ? spaced : spaced[0] + spaced[1..].ToLowerInvariant();
    }
}
