using System.Windows.Threading;
using Microsoft.Win32;
using Pet.Common.Settings;
using Pet.Common.Themes;

namespace Pet.App.Theming;

/// <summary>
/// Keeps the app's theme in line with the settings: the theme named in <see cref="PetSettings.Theme"/>, or, when
/// <see cref="PetSettings.ThemeFollowsSystem"/> is on, <c>musume</c> / <c>musume-dark</c> after the Windows app mode
/// (re-read whenever Windows reports a preference change). A theme that cannot be loaded shows <c>musume</c> and the
/// reason goes to <see cref="Notice"/>. The editor can also apply unsaved tokens (<see cref="Preview"/>) until the next
/// settings change.
/// </summary>
internal sealed class ThemeController : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly SettingsStore _settings;
    private readonly Dispatcher _dispatcher;
    private string? _appliedName;
    private bool? _systemDark;

    /// <summary>Creates the controller; call <see cref="ApplyFromSettings"/> once to apply the first theme.</summary>
    /// <param name="settings">The settings store (theme name, follow-system).</param>
    /// <param name="registry">Where themes come from.</param>
    /// <param name="applier">Applies tokens to the app's resources.</param>
    public ThemeController(SettingsStore settings, ThemeRegistry registry, ThemeApplier applier)
    {
        _settings = settings;
        _dispatcher = Dispatcher.CurrentDispatcher;
        Registry = registry;
        Applier = applier;
        Current = registry.Load(ThemeRegistry.Default).Theme;
        _systemDark = SystemUsesDarkMode();
        settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <summary>Raised with the reason when the theme asked for could not be shown.</summary>
    public event EventHandler<string>? Notice;

    /// <summary>Where themes come from.</summary>
    public ThemeRegistry Registry { get; }

    /// <summary>Applies tokens to the app.</summary>
    public ThemeApplier Applier { get; }

    /// <summary>The theme applied from settings last.</summary>
    public Theme Current { get; private set; }

    /// <summary>The theme name the settings ask for now (follow-system resolved).</summary>
    public string WantedName(PetSettings settings) =>
        settings.ThemeFollowsSystem ? (SystemUsesDarkMode() ? ThemeRegistry.DefaultDark : ThemeRegistry.Default) : settings.Theme;

    /// <summary>
    /// Loads and applies the theme the settings ask for (always, so an edited file is re-read). Returns why
    /// <c>musume</c> is shown instead, or null (also raised as <see cref="Notice"/>).
    /// </summary>
    public string? ApplyFromSettings()
    {
        var name = WantedName(_settings.Current);
        var load = Registry.Load(name);
        Current = load.Theme;
        _appliedName = name;
        Applier.Apply(load.Theme.Tokens);
        if (load.Problem is { } problem)
        {
            Notice?.Invoke(this, problem);
        }

        return load.Problem;
    }

    /// <summary>Applies <paramref name="tokens"/> as they are (the editor's Apply); the next settings change replaces them.</summary>
    public void Preview(ThemeTokens tokens) => Applier.Apply(tokens);

    /// <summary>True when Windows apps are set to dark mode (<c>AppsUseLightTheme</c> = 0); false when unknown.</summary>
    public static bool SystemUsesDarkMode()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Previous.Theme != e.Current.Theme
            || e.Previous.ThemeFollowsSystem != e.Current.ThemeFollowsSystem
            || !string.Equals(WantedName(e.Current), _appliedName, StringComparison.OrdinalIgnoreCase))
        {
            ApplyFromSettings();
        }
    }

    /// <summary>Windows raises this on its own thread for many reasons; only an app-mode change while following the system matters.</summary>
    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle))
        {
            return;
        }

        _dispatcher.BeginInvoke(() =>
        {
            var dark = SystemUsesDarkMode();
            if (dark == _systemDark)
            {
                return;
            }

            _systemDark = dark;
            if (_settings.Current.ThemeFollowsSystem)
            {
                ApplyFromSettings();
            }
        });
    }
}
