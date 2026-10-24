using System.Globalization;
using System.Text;

namespace Pet.SpriteCli;

/// <summary>
/// Sprite pack tools. <c>prepare</c> processes a pack's images once (see <see cref="Prepare"/>). Nothing here opens a
/// window, captures the screen or calls a model.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Usage: Pet.SpriteCli prepare <pack-folder> [--max <px>] [--force]

          prepare   one-time processing of a pack's PNGs, rewritten in place: white background removed when an image has
                    no transparency, poses cropped to their common box, squared and bottom-aligned, scaled to at most
                    --max pixels (default 640); edge images cropped to their own box at half that size. Skips a
                    pack that is already prepared unless --force.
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
        var folder = args[1];
        var max = 640;
        var force = false;
        for (var i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--max" when i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m > 0:
                    max = m;
                    i++;
                    break;
                case "--force":
                    force = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown option '{args[i]}'.");
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }

        return command switch
        {
            "prepare" => Prepare.Run(folder, max, force),
            _ => Fail($"Unknown command '{command}'."),
        };
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
