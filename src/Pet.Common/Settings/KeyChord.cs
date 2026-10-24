namespace Pet.Common.Settings;

/// <summary>Modifier keys of a <see cref="KeyChord"/>; the values are those of <c>RegisterHotKey</c>'s <c>MOD_*</c> flags.</summary>
[Flags]
public enum ChordModifiers
{
    /// <summary>No modifier.</summary>
    None = 0,

    /// <summary>Alt.</summary>
    Alt = 1,

    /// <summary>Ctrl.</summary>
    Ctrl = 2,

    /// <summary>Shift.</summary>
    Shift = 4,

    /// <summary>The Windows key.</summary>
    Win = 8,
}

/// <summary>
/// A global hotkey as stored in settings: modifiers plus one key name (a WPF <c>Key</c> name such as <c>P</c>,
/// <c>Space</c> or <c>Escape</c>), written <c>Ctrl+Alt+P</c>. Parsing and formatting only; the shell maps the key name to
/// a virtual key. A chord needs at least one modifier, so a plain key can never be grabbed system-wide.
/// </summary>
/// <param name="Modifiers">Modifier keys.</param>
/// <param name="Key">Key name.</param>
public readonly record struct KeyChord(ChordModifiers Modifiers, string Key)
{
    private static readonly (string Name, ChordModifiers Flag)[] Names =
    [
        ("Ctrl", ChordModifiers.Ctrl), ("Alt", ChordModifiers.Alt), ("Shift", ChordModifiers.Shift), ("Win", ChordModifiers.Win),
    ];

    /// <summary>Parses <c>Ctrl+Alt+P</c> (case-insensitive; <c>Control</c> and <c>Esc</c> are accepted too).</summary>
    /// <returns>False for blank text, an unknown modifier, no modifier, or no key.</returns>
    public static bool TryParse(string? text, out KeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = ChordModifiers.None;
        foreach (var part in parts[..^1])
        {
            var flag = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => ChordModifiers.Ctrl,
                "ALT" => ChordModifiers.Alt,
                "SHIFT" => ChordModifiers.Shift,
                "WIN" or "WINDOWS" => ChordModifiers.Win,
                _ => ChordModifiers.None,
            };
            if (flag == ChordModifiers.None)
            {
                return false;
            }

            modifiers |= flag;
        }

        var key = parts[^1];
        if (key.Equals("Esc", StringComparison.OrdinalIgnoreCase))
        {
            key = "Escape";
        }

        chord = new KeyChord(modifiers, key);
        return true;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        var modifiers = Modifiers;
        return string.Join('+', Names.Where(n => modifiers.HasFlag(n.Flag)).Select(n => n.Name).Append(Key));
    }
}
