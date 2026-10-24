using System.IO;
using Pet.Common.Settings;

namespace Pet.App.Animation;

/// <summary>A loaded character, and why it is not the one asked for (null when it is).</summary>
/// <param name="Source">The pack to show.</param>
/// <param name="Name">The pack's name as listed (<see cref="SpritePacks.Placeholder"/> after a fall-back).</param>
/// <param name="Problem">Why the placeholder is shown instead of the pack asked for, or null.</param>
public sealed record SpritePackLoad(ISpriteSource Source, string Name, string? Problem);

/// <summary>
/// The one place that knows the list of characters: the built-in vector <see cref="Placeholder"/>, and every folder
/// under <c>&lt;app&gt;\assets\sprites\</c> (built-in) or <c>%LOCALAPPDATA%\aihelper\sprites\</c> (the user's, see
/// <see cref="Import"/>) that has an <c>idle.png</c> (a <see cref="PngSpritePack"/>). Adding a pack is adding a folder; a
/// built-in pack wins over a user pack of the same name. A pack that cannot be loaded falls back to the placeholder, with
/// the reason. Each pack's options come from <see cref="BehaviourFor"/>: the user's, else its <c>pack.json</c>, else the defaults.
/// </summary>
public static class SpritePacks
{
    /// <summary>The name of the built-in vector character.</summary>
    public const string Placeholder = "Placeholder";

    /// <summary>The bundled character (and the default setting).</summary>
    public const string Default = "musume";

    /// <summary>Where the built-in pack folders live: <c>&lt;app&gt;\assets\sprites</c>.</summary>
    public static string Root { get; } = Path.Combine(AppContext.BaseDirectory, "assets", "sprites");

    /// <summary>Where the user's pack folders live: <c>%LOCALAPPDATA%\aihelper\sprites</c>.</summary>
    public static string UserRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "sprites");

    /// <summary>Every selectable character: the placeholder first, then the pack folders of both roots by name.</summary>
    /// <param name="root">Only this packs folder (tools); both roots when null.</param>
    public static IReadOnlyList<string> Available(string? root = null)
    {
        var names = (root is null ? Folders() : PacksIn(root))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);
        return [Placeholder, .. names];
    }

    /// <summary>Every pack folder, built-in first, then the user's whose names are not taken.</summary>
    public static IReadOnlyList<string> Folders()
    {
        var builtIn = PacksIn(Root);
        var taken = builtIn.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. builtIn, .. PacksIn(UserRoot).Where(f => !taken.Contains(Path.GetFileName(f)))];
    }

    /// <summary>The folder of the pack named <paramref name="name"/> (built-in first), or null when there is none.</summary>
    public static string? FolderOf(string name) =>
        Folders().FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when <paramref name="name"/> is one of the user's packs (it can be removed).</summary>
    public static bool IsUserPack(string name) =>
        FolderOf(name) is { } folder && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) is { } parent
        && string.Equals(Path.GetFullPath(parent), Path.GetFullPath(UserRoot), StringComparison.OrdinalIgnoreCase);

    /// <summary>The pack's <c>pack.json</c> (<see cref="PackManifest.None"/> for the placeholder or a missing pack).</summary>
    public static PackManifest ManifestOf(string name) => FolderOf(name) is { } folder ? PackManifest.Read(folder) : PackManifest.None;

    /// <summary>The options the pack named <paramref name="name"/> runs with under <paramref name="settings"/>.</summary>
    public static PackBehaviour BehaviourFor(string name, PetSettings settings) =>
        PackBehaviour.Resolve(settings.OptionsFor(name), ManifestOf(name).Defaults, settings.IdleChatter);

    /// <summary>
    /// Loads the character named <paramref name="name"/> (a pack in either root, or a folder path), or the placeholder with
    /// the reason when it cannot be loaded.
    /// </summary>
    /// <param name="name">A name from <see cref="Available"/>, or a pack folder path.</param>
    /// <param name="root">The packs folder to look in; both roots when null.</param>
    /// <param name="fixedVariants">Always show each pose's plain image (repeatable previews and contact sheets).</param>
    /// <param name="behaviour">Blink rate, variant interval and pointing hand; the defaults when null.</param>
    public static SpritePackLoad Load(string? name, string? root = null, bool fixedVariants = false, PackBehaviour? behaviour = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Equals(Placeholder, StringComparison.OrdinalIgnoreCase))
        {
            return new SpritePackLoad(new VectorPlaceholderSprite(), Placeholder, null);
        }

        var folder = Path.IsPathRooted(name) || name.Contains(Path.DirectorySeparatorChar) || name.Contains(Path.AltDirectorySeparatorChar)
            ? Path.GetFullPath(name)
            : root is not null ? Path.Combine(root, name) : FolderOf(name) ?? Path.Combine(Root, name);
        if (!Directory.Exists(folder))
        {
            var where = root is null && !Path.IsPathRooted(name) ? $"{Root} or {UserRoot}" : Path.GetDirectoryName(folder);
            return Fallback($"The character \"{name}\" was not found in {where}, so the placeholder is shown.");
        }

        var files = SpritePackFiles.Read(folder);
        if (!files.HasIdle)
        {
            return Fallback($"The character \"{files.Name}\" has no idle.png, so the placeholder is shown.");
        }

        try
        {
            return new SpritePackLoad(new PngSpritePack(files, fixedVariants: fixedVariants, behaviour: behaviour), files.Name, null);
        }
        catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return Fallback($"The character \"{files.Name}\" could not be loaded ({ex.Message}), so the placeholder is shown.");
        }
    }

    /// <summary>
    /// Checks the pack folder <paramref name="source"/> (<see cref="SpritePackCheck"/>) and copies it into
    /// <see cref="UserRoot"/> under its folder name (made unique): images, JSON, licence and text files only.
    /// Returns the new pack's name and the warnings.
    /// </summary>
    /// <exception cref="InvalidDataException">The pack has errors (the message lists them).</exception>
    /// <exception cref="IOException">The copy could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The user folder is read-only for this user.</exception>
    public static (string Name, IReadOnlyList<string> Warnings) Import(string source)
    {
        var findings = SpritePackCheck.Validate(source);
        var errors = findings.Where(f => f.IsError).Select(f => f.Text).ToList();
        if (errors.Count > 0)
        {
            throw new InvalidDataException(string.Join("; ", errors));
        }

        var name = UniqueName(Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(source))));
        var target = Path.Combine(UserRoot, name);
        var temp = target + ".importing";
        if (Directory.Exists(temp))
        {
            Directory.Delete(temp, recursive: true);
        }

        Directory.CreateDirectory(temp);
        var skipped = new List<string>();
        foreach (var file in Directory.GetFiles(source))
        {
            var fileName = Path.GetFileName(file);
            if (IsPackFile(fileName))
            {
                File.Copy(file, Path.Combine(temp, fileName));
            }
            else
            {
                skipped.Add(fileName);
            }
        }

        Directory.Move(temp, target);
        var warnings = findings.Where(f => !f.IsError).Select(f => f.Text).ToList();
        if (skipped.Count > 0)
        {
            warnings.Add($"not copied (not part of a pack): {string.Join(", ", skipped)}");
        }

        return (name, warnings);
    }

    /// <summary>Deletes the user's pack <paramref name="name"/>. False when it is not a user pack.</summary>
    /// <exception cref="IOException">A file is in use.</exception>
    /// <exception cref="UnauthorizedAccessException">A file is read-only for this user.</exception>
    public static bool Remove(string name)
    {
        if (!IsUserPack(name) || FolderOf(name) is not { } folder)
        {
            return false;
        }

        Directory.Delete(folder, recursive: true);
        return true;
    }

    private static bool IsPackFile(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension is ".png" or ".json" or ".md" or ".txt"
            || fileName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("COPYING", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A folder name for a new user pack: safe characters, not the placeholder, not a pack that exists.</summary>
    private static string UniqueName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim(' ', '.', '-');
        if (safe.Length == 0 || safe.Equals(Placeholder, StringComparison.OrdinalIgnoreCase))
        {
            safe = "pack";
        }

        var taken = Available().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(UserRoot))
        {
            taken.UnionWith(Directory.EnumerateDirectories(UserRoot).Select(Path.GetFileName).OfType<string>());
        }

        var candidate = safe;
        for (var i = 2; taken.Contains(candidate); i++)
        {
            candidate = $"{safe}-{i}";
        }

        return candidate;
    }

    private static List<string> PacksIn(string root)
    {
        try
        {
            return Directory.Exists(root)
                ? Directory.EnumerateDirectories(root).Where(SpritePackFiles.IsPack).Order(StringComparer.OrdinalIgnoreCase).ToList()
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static SpritePackLoad Fallback(string problem) => new(new VectorPlaceholderSprite(), Placeholder, problem);
}
