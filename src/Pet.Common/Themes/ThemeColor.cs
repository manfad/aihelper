using System.Globalization;

namespace Pet.Common.Themes;

/// <summary>
/// One colour of a theme, as written in a theme file: <c>#RRGGBB</c> (opaque) or <c>#AARRGGBB</c>. No UI framework
/// types: the app converts it to its own colour type.
/// </summary>
/// <param name="A">Alpha, 0 (transparent) to 255 (opaque).</param>
/// <param name="R">Red.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
public readonly record struct ThemeColor(byte A, byte R, byte G, byte B)
{
    /// <summary>Opaque black.</summary>
    public static readonly ThemeColor Black = new(255, 0, 0, 0);

    /// <summary>Opaque white.</summary>
    public static readonly ThemeColor White = new(255, 255, 255, 255);

    /// <summary>
    /// Reads <c>#RRGGBB</c> or <c>#AARRGGBB</c> (the <c>#</c> optional, surrounding spaces ignored, either case). False for
    /// anything else, including the 3- and 4-digit CSS short forms, which a theme file never uses.
    /// </summary>
    public static bool TryParse(string? text, out ThemeColor color)
    {
        color = default;
        if (text is null)
        {
            return false;
        }

        var hex = text.Trim();
        if (hex.StartsWith('#'))
        {
            hex = hex[1..];
        }

        if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        if (hex.Length == 6)
        {
            value |= 0xFF000000;
        }

        color = new ThemeColor((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    /// <summary>Reads a colour, or throws <see cref="FormatException"/>.</summary>
    public static ThemeColor Parse(string text) =>
        TryParse(text, out var color) ? color : throw new FormatException($"'{text}' is not a #RRGGBB or #AARRGGBB colour.");

    /// <summary>The same colour with alpha <paramref name="alpha"/>.</summary>
    public ThemeColor WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary>This colour drawn over <paramref name="background"/> (made opaque first): what the eye sees.</summary>
    public ThemeColor Over(ThemeColor background)
    {
        var a = A / 255.0;
        var under = background.A == 255 ? background : background.Over(White);
        byte Mix(byte top, byte bottom) => (byte)Math.Round((top * a) + (bottom * (1 - a)));
        return new ThemeColor(255, Mix(R, under.R), Mix(G, under.G), Mix(B, under.B));
    }

    /// <summary>WCAG relative luminance of the colour (alpha ignored), 0 (black) to 1 (white).</summary>
    public double Luminance
    {
        get
        {
            static double Channel(byte c)
            {
                var s = c / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * Channel(R)) + (0.7152 * Channel(G)) + (0.0722 * Channel(B));
        }
    }

    /// <summary>WCAG contrast ratio of two colours (alpha ignored), 1 (none) to 21 (black on white).</summary>
    public static double Contrast(ThemeColor a, ThemeColor b)
    {
        var (light, dark) = a.Luminance >= b.Luminance ? (a.Luminance, b.Luminance) : (b.Luminance, a.Luminance);
        return (light + 0.05) / (dark + 0.05);
    }

    /// <summary><c>#RRGGBB</c> when opaque, else <c>#AARRGGBB</c>, upper case (how theme files are written).</summary>
    public override string ToString() =>
        A == 255
            ? string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{A:X2}{R:X2}{G:X2}{B:X2}");
}
