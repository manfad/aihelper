namespace Pet.Common.Themes;

/// <summary>Where a theme comes from.</summary>
public enum ThemeSource
{
    /// <summary>Shipped with the app (<c>&lt;app&gt;\assets\themes</c>); read-only.</summary>
    BuiltIn,

    /// <summary>The user's own (<c>%LOCALAPPDATA%\aihelper\themes</c>); editable.</summary>
    User,

    /// <summary>A sprite pack's <c>theme.json</c>; read-only, listed as "&lt;pack&gt; (pack)".</summary>
    Pack,
}

/// <summary>One theme in the list: its name, where it comes from and its file.</summary>
/// <param name="Name">The name shown and stored in settings ("musume", "my-theme", "musume (pack)").</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="Path">Its file.</param>
/// <param name="OverridesBuiltIn">True for a user theme named like a built-in one (it wins; "Reset to built-in" removes it).</param>
public sealed record ThemeEntry(string Name, ThemeSource Source, string Path, bool OverridesBuiltIn = false)
{
    /// <summary>True when the theme cannot be saved over (built-in and pack themes).</summary>
    public bool IsReadOnly => Source != ThemeSource.User;

    /// <summary>The picker label: the name, with "(edited)" for a user copy of a built-in theme.</summary>
    public string Label => OverridesBuiltIn ? $"{Name} (edited)" : Name;
}

/// <summary>A loaded theme.</summary>
/// <param name="Entry">Its list entry.</param>
/// <param name="Tokens">Its tokens (repaired where the file was wrong).</param>
/// <param name="Problems">What was repaired while reading the file.</param>
public sealed record Theme(ThemeEntry Entry, ThemeTokens Tokens, IReadOnlyList<string> Problems)
{
    /// <summary>The theme's name.</summary>
    public string Name => Entry.Name;
}

/// <summary>The theme to show, and why it is not the one asked for (null when it is).</summary>
/// <param name="Theme">The theme to apply.</param>
/// <param name="Problem">Why <c>musume</c> is shown instead of the theme asked for, or null.</param>
public sealed record ThemeLoad(Theme Theme, string? Problem);

/// <summary>
/// The one place that knows where themes come from: the built-in files under <c>&lt;app&gt;\assets\themes\*.json</c>, the
/// user's under <c>%LOCALAPPDATA%\aihelper\themes\*.json</c>, and a <c>theme.json</c> inside any sprite pack folder
/// (listed as "&lt;pack&gt; (pack)"). A theme's name is its file name. A user theme named like a built-in one replaces
/// it in the list (that is how a built-in theme is "edited"), and removing the user file brings the built-in back.
/// Nothing here throws on a bad file: <see cref="Load"/> falls back to <c>musume</c> and says why.
/// </summary>
public sealed class ThemeRegistry
{
    /// <summary>The default theme.</summary>
    public const string Default = "musume";

    /// <summary>The default dark theme (follow-system picks it in dark mode).</summary>
    public const string DefaultDark = "musume-dark";

    /// <summary>The suffix of a sprite pack's theme in the list.</summary>
    public const string PackSuffix = " (pack)";

    /// <summary>A pack's theme file name.</summary>
    public const string PackThemeFile = "theme.json";

    /// <summary>At most this many themes are listed per folder (a folder of thousands of files is not a theme folder).</summary>
    private const int MaxPerFolder = 500;

    private readonly Func<IEnumerable<string>> _packFolders;

    /// <summary>Creates the registry over the given folders.</summary>
    /// <param name="builtInFolder">The built-in themes (read-only).</param>
    /// <param name="userFolder">The user's themes (created on the first save).</param>
    /// <param name="packFolders">Sprite pack folders to look for a <c>theme.json</c> in (none when null).</param>
    public ThemeRegistry(string builtInFolder, string userFolder, Func<IEnumerable<string>>? packFolders = null)
    {
        BuiltInFolder = builtInFolder;
        UserFolder = userFolder;
        _packFolders = packFolders ?? (() => []);
    }

    /// <summary><c>&lt;app&gt;\assets\themes</c>.</summary>
    public static string DefaultBuiltInFolder { get; } = Path.Combine(AppContext.BaseDirectory, "assets", "themes");

    /// <summary><c>%LOCALAPPDATA%\aihelper\themes</c>.</summary>
    public static string DefaultUserFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "themes");

    /// <summary>The built-in themes folder.</summary>
    public string BuiltInFolder { get; }

    /// <summary>The user's themes folder.</summary>
    public string UserFolder { get; }

    /// <summary>Every theme: built-in ones (<c>musume</c> first), then the user's, then the packs'.</summary>
    public IReadOnlyList<ThemeEntry> List()
    {
        var entries = JsonFiles(BuiltInFolder)
            .Select(path => new ThemeEntry(Path.GetFileNameWithoutExtension(path), ThemeSource.BuiltIn, path))
            .OrderBy(e => Rank(e.Name))
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var path in JsonFiles(UserFolder))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var builtIn = entries.FindIndex(e => e.Source == ThemeSource.BuiltIn && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (builtIn >= 0)
            {
                // Same name as a built-in theme: the user's copy takes its place.
                entries[builtIn] = new ThemeEntry(entries[builtIn].Name, ThemeSource.User, path, OverridesBuiltIn: true);
            }
            else
            {
                entries.Add(new ThemeEntry(name, ThemeSource.User, path));
            }
        }

        foreach (var folder in SafePackFolders())
        {
            var path = Path.Combine(folder, PackThemeFile);
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) + PackSuffix;
            if (File.Exists(path) && !entries.Any(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                entries.Add(new ThemeEntry(name, ThemeSource.Pack, path));
            }
        }

        return entries;
    }

    /// <summary>The entry named <paramref name="name"/> (any case), or null.</summary>
    public ThemeEntry? Find(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : List().FirstOrDefault(e => e.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>True when a built-in theme file named <paramref name="name"/> exists (a user theme may be overriding it).</summary>
    public bool HasBuiltIn(string name) => File.Exists(Path.Combine(BuiltInFolder, ThemeFile.SafeName(name) + ".json"));

    /// <summary>Reads the theme <paramref name="entry"/> names; null with the reason when its file cannot be used.</summary>
    public Theme? Read(ThemeEntry entry, out string? error)
    {
        var result = ThemeFile.Read(entry.Path);
        error = result.Error;
        return result.Tokens is { } tokens ? new Theme(entry, tokens, result.Problems) : null;
    }

    /// <summary>
    /// The theme named <paramref name="name"/>, or <c>musume</c> with the reason when it does not exist or cannot be read
    /// (and the built-in <c>musume</c> tokens when even its file is missing).
    /// </summary>
    public ThemeLoad Load(string? name)
    {
        var wanted = string.IsNullOrWhiteSpace(name) ? Default : name.Trim();
        var entry = Find(wanted);
        string? problem;
        if (entry is null)
        {
            problem = $"The theme \"{wanted}\" was not found, so {Default} is shown.";
        }
        else if (Read(entry, out var error) is { } theme)
        {
            return new ThemeLoad(theme, null);
        }
        else
        {
            problem = $"The theme \"{entry.Name}\" could not be used ({error}), so {Default} is shown.";
        }

        if (!wanted.Equals(Default, StringComparison.OrdinalIgnoreCase) && Find(Default) is { } musume && Read(musume, out _) is { } fallback)
        {
            return new ThemeLoad(fallback, problem);
        }

        var builtIn = new ThemeEntry(Default, ThemeSource.BuiltIn, Path.Combine(BuiltInFolder, Default + ".json"));
        return new ThemeLoad(new Theme(builtIn, ThemeTokens.Musume, []), problem);
    }

    /// <summary>
    /// Saves <paramref name="tokens"/> as the user theme <paramref name="name"/> (made a safe file name), replacing a user
    /// theme of that name. Returns its entry.
    /// </summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is read-only for this user.</exception>
    public ThemeEntry SaveUser(string name, ThemeTokens tokens)
    {
        var safe = ThemeFile.SafeName(name);
        var path = Path.Combine(UserFolder, safe + ".json");
        ThemeFile.Save(path, tokens, safe);
        return Find(safe) ?? new ThemeEntry(safe, ThemeSource.User, path);
    }

    /// <summary>Deletes the user theme <paramref name="name"/> (a built-in theme it overrode comes back). False when there is none.</summary>
    /// <exception cref="IOException">The file could not be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The file is read-only for this user.</exception>
    public bool DeleteUser(string name)
    {
        var path = Path.Combine(UserFolder, ThemeFile.SafeName(name) + ".json");
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    /// <summary>
    /// Copies the theme file at <paramref name="path"/> into the user folder after reading it (repaired tokens are written,
    /// so the copy is complete), named after its <c>name</c> or its file name, never replacing an existing theme.
    /// Returns the new entry and what was repaired.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not a usable theme (the message says why).</exception>
    /// <exception cref="IOException">The copy could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The user folder is read-only for this user.</exception>
    public (ThemeEntry Entry, IReadOnlyList<string> Problems) Import(string path)
    {
        var result = ThemeFile.Read(path);
        if (result.Tokens is not { } tokens)
        {
            throw new InvalidDataException(result.Error);
        }

        var name = UniqueName(string.IsNullOrWhiteSpace(result.DeclaredName) ? Path.GetFileNameWithoutExtension(path) : result.DeclaredName);
        return (SaveUser(name, tokens), result.Problems);
    }

    /// <summary>Writes <paramref name="tokens"/> as a complete theme file at <paramref name="path"/>, named <paramref name="name"/>.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is read-only for this user.</exception>
    public static void Export(string path, ThemeTokens tokens, string name) => ThemeFile.Save(path, tokens, ThemeFile.SafeName(name));

    /// <summary><paramref name="name"/> made safe, with " 2", " 3" … appended until no theme has that name.</summary>
    public string UniqueName(string name)
    {
        var safe = ThemeFile.SafeName(name);
        var taken = List().Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(safe))
        {
            return safe;
        }

        for (var i = 2; ; i++)
        {
            var candidate = ThemeFile.SafeName($"{safe} {i}");
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static int Rank(string name) => name.Equals(Default, StringComparison.OrdinalIgnoreCase) ? 0 : name.Equals(DefaultDark, StringComparison.OrdinalIgnoreCase) ? 1 : 2;

    private static IEnumerable<string> JsonFiles(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase).Take(MaxPerFolder).ToList()
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }

    private IEnumerable<string> SafePackFolders()
    {
        try
        {
            return _packFolders().ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }
}
