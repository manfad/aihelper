using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Pet.SpriteCli;

/// <summary>
/// A small PNG encoder for 8-bit RGBA that compresses harder than System.Drawing's: fully transparent pixels are written
/// as transparent black, every row takes the filter (none, sub, up, average, Paeth) with the smallest sum of absolute
/// values, and the data goes through zlib at its smallest setting. Assets stay small in the repository.
/// </summary>
internal static class PngWriter
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static void Save(Argb image, string path) => File.WriteAllBytes(path, Encode(image));

    public static byte[] Encode(Argb image)
    {
        int w = image.Width, h = image.Height, stride = w * 4;
        var raw = new byte[h * stride];
        for (var i = 0; i < image.Pixels.Length; i++)
        {
            var p = (uint)image.Pixels[i];
            var a = (byte)(p >> 24);
            if (a == 0)
            {
                continue;
            }

            raw[(i * 4) + 0] = (byte)(p >> 16);
            raw[(i * 4) + 1] = (byte)(p >> 8);
            raw[(i * 4) + 2] = (byte)p;
            raw[(i * 4) + 3] = a;
        }

        var filtered = new MemoryStream();
        using (var z = new ZLibStream(filtered, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var candidate = new byte[5][];
            for (var f = 0; f < 5; f++)
            {
                candidate[f] = new byte[stride];
            }

            for (var y = 0; y < h; y++)
            {
                var best = 0;
                var bestScore = long.MaxValue;
                for (var f = 0; f < 5; f++)
                {
                    long score = 0;
                    for (var x = 0; x < stride; x++)
                    {
                        var cur = raw[(y * stride) + x];
                        var left = x >= 4 ? raw[(y * stride) + x - 4] : (byte)0;
                        var up = y > 0 ? raw[((y - 1) * stride) + x] : (byte)0;
                        var upLeft = x >= 4 && y > 0 ? raw[((y - 1) * stride) + x - 4] : (byte)0;
                        var value = f switch
                        {
                            1 => (byte)(cur - left),
                            2 => (byte)(cur - up),
                            3 => (byte)(cur - ((left + up) / 2)),
                            4 => (byte)(cur - Paeth(left, up, upLeft)),
                            _ => cur,
                        };
                        candidate[f][x] = value;
                        score += value < 128 ? value : 256 - value;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = f;
                    }
                }

                z.WriteByte((byte)best);
                z.Write(candidate[best]);
            }
        }

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, w);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), h);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", filtered.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static byte Paeth(byte a, byte b, byte c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        var crc = Crc(Crc(0xFFFFFFFF, typeBytes), data) ^ 0xFFFFFFFF;
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static uint Crc(uint crc, byte[] data)
    {
        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
