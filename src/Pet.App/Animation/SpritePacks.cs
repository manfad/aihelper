using System.IO;

namespace Pet.App.Animation;

/// <summary>A loaded character, and why it is not the one asked for (null when it is).</summary>
/// <param name="Source">The pack to show.</param>
/// <param name="Name">The pack's name as listed (<see cref="SpritePacks.Placeholder"/> after a fall-back).</param>
/// <param name="Problem">Why the placeholder is shown instead of the pack asked for, or null.</param>
public sealed record SpritePackLoad(ISpriteSource Source, string Name, string? Problem);

/// <summary>
/// The one place that knows the list of characters: the built-in vector <see cref="Placeholder"/>, and every folder
/// under <c>&lt;app&gt;\assets\sprites\</c> that has an <c>idle.png</c> (a <see cref="PngSpritePack"/>). Adding a pack
/// is adding a folder. A pack that cannot be loaded falls back to the placeholder, with the reason.
/// </summary>
public static class SpritePacks
{
    /// <summary>The name of the built-in vector character.</summary>
    public const string Placeholder = "Placeholder";

    /// <summary>The bundled character (and the default setting).</summary>
    public const string Default = "musume";

    /// <summary>Where sprite pack folders live: <c>&lt;app&gt;\assets\sprites</c>.</summary>
    public static string Root { get; } = Path.Combine(AppContext.BaseDirectory, "assets", "sprites");

    /// <summary>Every selectable character: the placeholder first, then the pack folders by name.</summary>
    public static IReadOnlyList<string> Available(string? root = null)
    {
        root ??= Root;
        var folders = Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Where(SpritePackFiles.IsPack).Select(Path.GetFileName).OfType<string>().Order(StringComparer.OrdinalIgnoreCase)
            : Enumerable.Empty<string>();
        return [Placeholder, .. folders];
    }

    /// <summary>Every pack folder (the folders behind <see cref="Available"/>, without the placeholder).</summary>
    public static IReadOnlyList<string> Folders() =>
        Directory.Exists(Root) ? Directory.EnumerateDirectories(Root).Where(SpritePackFiles.IsPack).ToList() : [];

    /// <summary>
    /// Loads the character named <paramref name="name"/> (a folder under <paramref name="root"/>, or a folder path), or
    /// the placeholder with the reason when it cannot be loaded.
    /// </summary>
    /// <param name="name">A name from <see cref="Available"/>, or a pack folder path.</param>
    /// <param name="root">The packs folder; <see cref="Root"/> when null.</param>
    /// <param name="fixedVariants">Always show each pose's plain image (repeatable previews and contact sheets).</param>
    public static SpritePackLoad Load(string? name, string? root = null, bool fixedVariants = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Equals(Placeholder, StringComparison.OrdinalIgnoreCase))
        {
            return new SpritePackLoad(new VectorPlaceholderSprite(), Placeholder, null);
        }

        var folder = Path.IsPathRooted(name) || name.Contains(Path.DirectorySeparatorChar) || name.Contains(Path.AltDirectorySeparatorChar)
            ? Path.GetFullPath(name)
            : Path.Combine(root ?? Root, name);
        if (!Directory.Exists(folder))
        {
            return Fallback($"The character \"{name}\" was not found in {Path.GetDirectoryName(folder)}, so the placeholder is shown.");
        }

        var files = SpritePackFiles.Read(folder);
        if (!files.HasIdle)
        {
            return Fallback($"The character \"{files.Name}\" has no idle.png, so the placeholder is shown.");
        }

        try
        {
            return new SpritePackLoad(new PngSpritePack(files, fixedVariants: fixedVariants), files.Name, null);
        }
        catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return Fallback($"The character \"{files.Name}\" could not be loaded ({ex.Message}), so the placeholder is shown.");
        }
    }

    private static SpritePackLoad Fallback(string problem) => new(new VectorPlaceholderSprite(), Placeholder, problem);
}
