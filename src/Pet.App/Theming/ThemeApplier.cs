using System.Collections;
using System.Windows;
using Pet.Common.Themes;

namespace Pet.App.Theming;

/// <summary>
/// Puts a theme's resources (<see cref="ThemeResources.Build"/>) into a resource dictionary, live: every
/// <c>{DynamicResource …}</c> that names one of <see cref="ThemeKeys"/> updates at once, in every open window. In the app
/// the target is <see cref="Application.Resources"/>; it applies whatever it is given, readable or not (the editor warns).
/// </summary>
/// <param name="target">The dictionary to fill (the application's resources).</param>
public sealed class ThemeApplier(ResourceDictionary target)
{
    /// <summary>The tokens applied last (the default theme until the first apply).</summary>
    public ThemeTokens Current { get; private set; } = ThemeTokens.Musume;

    /// <summary>Raised after a theme was applied (surfaces drawn in code, like the tray icon, redraw).</summary>
    public event EventHandler<ThemeTokens>? Applied;

    /// <summary>Applies <paramref name="tokens"/>.</summary>
    public void Apply(ThemeTokens tokens)
    {
        foreach (DictionaryEntry entry in ThemeResources.Build(tokens))
        {
            target[entry.Key] = entry.Value;
        }

        Current = tokens;
        Applied?.Invoke(this, tokens);
    }
}
