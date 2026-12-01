using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pet.Common.Settings;
using Pet.Privacy;
using Pet.Reasoning;

namespace Pet.App.Views.Settings;

/// <summary>
/// Privacy settings: consent for the provider in use (review, withdraw), the default scope, the exclusion list, the
/// redaction toggles, debug frame storage, and the audit log.
/// </summary>
public partial class PrivacySection : UserControl, ISettingsSection
{
    private readonly SettingsContext _context;
    private bool _refreshing;

    /// <summary>Creates the section.</summary>
    public PrivacySection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        ScopeBox.ItemsSource = new[]
        {
            new { Value = DefaultScope.Screen, Label = "The whole screen" },
            new { Value = DefaultScope.AskEveryTime, Label = "Ask every time (screen, a window or a region)" },
        };
        ScopeBox.DisplayMemberPath = "Label";
        ScopeBox.SelectedValuePath = "Value";
    }

    /// <inheritdoc />
    public string Title => "Privacy";

    /// <inheritdoc />
    public string Applies => "Applies at once (from the next look at the screen).";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Privacy;

    /// <inheritdoc />
    public void Refresh()
    {
        _refreshing = true;
        var s = _context.Settings.Current;
        var model = VisionModelRegistry.Create(s);
        ConsentStatus.Text = model.SetupProblem is { } problem && string.IsNullOrWhiteSpace(s.Provider)
            ? problem
            : !ConsentPolicy.IsRequired(model)
                ? $"{model.Name} keeps frames on this computer: no consent needed."
                : ConsentPolicy.HasConsent(s, model)
                    ? $"You allowed sending screenshots to {model.Name}{(model.Endpoint is { } e ? $" at {e}" : string.Empty)} during sessions."
                    : $"You have not allowed {model.Name} yet; the consent window opens before the first session.";
        ScopeBox.SelectedValue = s.DefaultScope;
        ProcessNames.Text = string.Join(Environment.NewLine, s.Exclusions.ProcessNames);
        TitlePatterns.Text = string.Join(Environment.NewLine, s.Exclusions.TitlePatterns);
        RedactEdits.IsChecked = s.RedactEditControls;
        RedactPii.IsChecked = s.RedactPiiText;
        HidePet.IsChecked = s.HidePetFromCapture;
        SaveFrames.IsChecked = s.SaveDebugFrames;
        FramesFolder.Text = s.SaveDebugFrames
            ? $"Frames, screen models and transcripts are written to {DebugScan.DebugFrameStore.DefaultFolder} and the sessions folder next to it."
            : "Nothing captured is written to disk.";
        SaveTraining.IsChecked = s.SaveTrainingShots;
        TrainingFolder.Text = s.SaveTrainingShots
            ? $"Each step the pet points at is saved to {Training.TrainingShots.DefaultFolder} with a JSON of the step and how it ended. Excluded apps stay blacked out; nothing is uploaded."
            : string.Empty;
        TrainingFolder.Visibility = s.SaveTrainingShots ? Visibility.Visible : Visibility.Collapsed;
        var lines = _context.Audit.Count;
        AuditStatus.Text = $"{lines} upload(s) recorded in %LOCALAPPDATA%\\aihelper\\audit.jsonl: time, provider, sizes, never content.";
        _refreshing = false;
    }

    private async void OnReview(object sender, RoutedEventArgs e)
    {
        await _context.Shell.ConfirmProviderAsync(force: true);
        Refresh();
    }

    private void OnWithdraw(object sender, RoutedEventArgs e)
    {
        _context.Settings.Update(ConsentPolicy.Revoke);
        Status.Text = "Consent withdrawn. The consent window opens before the next cloud session.";
        Refresh();
    }

    private void OnScopeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_refreshing && ScopeBox.SelectedValue is DefaultScope scope)
        {
            _context.Settings.Update(s => s with { DefaultScope = scope });
        }
    }

    private void OnSaveExclusions(object sender, RoutedEventArgs e)
    {
        _context.Settings.Update(s => s with
        {
            Exclusions = new ExclusionRules { ProcessNames = Lines(ProcessNames.Text), TitlePatterns = Lines(TitlePatterns.Text) },
        });
        Status.Text = "Exclusion list saved. It applies from the next look at the screen.";
        Refresh();
    }

    private void OnRestoreExclusions(object sender, RoutedEventArgs e)
    {
        _context.Settings.Update(s => s with { Exclusions = new ExclusionRules() });
        Status.Text = "Suggested exclusions restored.";
        Refresh();
    }

    private static IReadOnlyList<string> Lines(string text) =>
        [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    private void OnRedactionChanged(object sender, RoutedEventArgs e) =>
        _context.Settings.Update(s => s with { RedactEditControls = RedactEdits.IsChecked == true, RedactPiiText = RedactPii.IsChecked == true });

    private void OnHidePetChanged(object sender, RoutedEventArgs e) =>
        _context.Settings.Update(s => s with { HidePetFromCapture = HidePet.IsChecked == true });

    private void OnSaveFramesChanged(object sender, RoutedEventArgs e)
    {
        _context.Settings.Update(s => s with { SaveDebugFrames = SaveFrames.IsChecked == true });
        Refresh();
    }

    private void OnOpenFrames(object sender, RoutedEventArgs e) => _context.Shell.OpenFramesFolderCommand.Execute(null);

    private void OnSaveTrainingChanged(object sender, RoutedEventArgs e)
    {
        _context.Settings.Update(s => s with { SaveTrainingShots = SaveTraining.IsChecked == true });
        Refresh();
    }

    private void OnOpenTraining(object sender, RoutedEventArgs e) => Training.TrainingShots.OpenFolder();

    private void OnDeleteFrames(object sender, RoutedEventArgs e)
    {
        _context.Shell.DeleteAllFramesCommand.Execute(null);
        Status.Text = "Frames deleted. The bubble asks about session transcripts and the audit log.";
    }

    private void OnOpenSessions(object sender, RoutedEventArgs e) => _context.Shell.OpenSessionsFolderCommand.Execute(null);

    private void OnOpenAudit(object sender, RoutedEventArgs e) => _context.Audit.Open();

    private void OnOpenAppLog(object sender, RoutedEventArgs e) => _context.Shell.OpenAppLogCommand.Execute(null);

    private void OnClearAudit(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            Window.GetWindow(this),
            "Clear the audit log? It only lists what was sent when (no content), but it is your record of uploads.",
            "Clear audit log",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            Status.Text = _context.Audit.Clear() ? "Audit log cleared." : "The audit log is open elsewhere; close it and try again.";
            Refresh();
        }
    }
}
