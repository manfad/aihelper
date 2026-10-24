using System.Globalization;
using System.Windows.Media;

namespace Pet.App.Views.Controls;

/// <summary>Colours as hex text: <c>#RRGGBB</c> when opaque, <c>#AARRGGBB</c> otherwise (what the colour controls show and accept).</summary>
public static class ColorText
{
    /// <summary>The colour as <c>#RRGGBB</c> (opaque) or <c>#AARRGGBB</c>, upper case.</summary>
    public static string Format(Color color) =>
        color.A == 255
            ? string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}");

    /// <summary>Reads <c>#RRGGBB</c> or <c>#AARRGGBB</c> (the <c>#</c> optional, spaces around ignored).</summary>
    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        var hex = (text ?? string.Empty).Trim().TrimStart('#');
        if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        if (hex.Length == 6)
        {
            value |= 0xFF000000;
        }

        color = Color.FromArgb((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }
}
