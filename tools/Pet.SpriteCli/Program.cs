using System.Globalization;
using System.Text;
using Pet.App.Animation;

namespace Pet.SpriteCli;

/// <summary>
/// Sprite pack tools: <c>prepare</c> processes a pack's images once (<see cref="Prepare"/>), <c>check</c> validates a
/// character and prints a report (<see cref="Check"/>), <c>sheet</c> renders a contact sheet of every state as the app draws
/// it (<see cref="Sheet"/>), <c>theme-sheet</c> renders a theme's preview (<see cref="ThemeSheet"/>), <c>draw</c> writes a
/// character whose art is code as a pack (<see cref="Draw"/>). Nothing here opens a window, captures the screen or calls a model.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Usage: Pet.SpriteCli prepare <pack-folder> [--max <px>] [--force]
               Pet.SpriteCli check <pack-folder | Placeholder> [--out <report.txt>]
               Pet.SpriteCli sheet <pack-folder | Placeholder> --out <png>
               Pet.SpriteCli theme-sheet <theme.json> --out <png>
               Pet.SpriteCli draw <character> --out <pack-folder> [--size <px>]

          prepare   one-time processing of a pack's PNGs, rewritten in place: white background removed when an image has
                    no transparency, poses cropped to their common box, squared and bottom-aligned, scaled to at most
                    --max pixels (default 640); edge images cropped to their own box at half that size. Skips a
                    pack that is already prepared unless --force.
          check     validates a character (idle present, images decode with alpha, one square size, blink pairs,
                    weights and anchors parse, anchors within 0-100) and prints how each state is drawn; exit code 1
                    on errors. --out also writes the report to a file.
          sheet     renders every state as the app draws it (pose, mirroring, effects at the anchors, reactions, M
                    size, plus S / M / L) to a PNG, off-screen through the app's own SpriteStage.
          theme-sheet
                    renders a theme as Settings → Appearance previews it (the app's ThemePreviewStrip: bubble, step
                    card, buttons, field, risk colours, ring and arrow), with its readability checks, what was repaired
                    while reading it and every colour token, to a PNG, off-screen.
          draw      draws a character whose art is code (tools/Pet.SpriteCli/Art; known: tinkerbell) into a pack
                    folder: every pose as a square PNG of --size pixels (default 448), plus anchors.json and
                    weights.json computed from the same geometry. pack.json, theme.json and the attribution are left
                    alone.

        <pack-folder> is a folder path, or the name of a folder under the app's assets\sprites; Placeholder is the
        built-in vector figure.
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length < 2)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var command = args[0];
        var target = args[1];
        var max = 640;
        var size = 448;
        var force = false;
        string? output = null;
        for (var i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--max" when i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m > 0:
                    max = m;
                    i++;
                    break;
                case "--size" when i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var px) && px is >= 16 and <= 4096:
                    size = px;
                    i++;
                    break;
                case "--out" when i + 1 < args.Length:
                    output = args[++i];
                    break;
                case "--force":
                    force = true;
                    break;
                default:
                    return Fail($"Unknown option '{args[i]}'.");
            }
        }

        return command switch
        {
            "prepare" => Prepare.Run(target, max, force),
            "check" => Check.Run(target, output),
            "sheet" when output is not null => RunSheet(target, output),
            "sheet" => Fail("sheet needs --out <png>."),
            "theme-sheet" when output is not null => ThemeSheet.Run(target, output),
            "theme-sheet" => Fail("theme-sheet needs --out <png>."),
            "draw" when output is not null => Draw.Run(target, output, size),
            "draw" => Fail("draw needs --out <pack-folder>."),
            _ => Fail($"Unknown command '{command}'."),
        };
    }

    /// <summary>A sheet of the character, loaded the way the app loads it (each cell gets a fresh copy, plain variants).</summary>
    private static int RunSheet(string target, string output)
    {
        var first = SpritePacks.Load(target, fixedVariants: true);
        if (first.Problem is { } problem)
        {
            Console.Error.WriteLine(problem);
            return 1;
        }

        var title = first.Name == SpritePacks.Placeholder ? SpritePacks.Placeholder : $"{first.Name} ({Path.GetFullPath(target)})";
        return Sheet.Run(title, () => SpritePacks.Load(target, fixedVariants: true).Source, output);
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
