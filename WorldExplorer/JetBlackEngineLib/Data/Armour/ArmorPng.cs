// ═══════════════════════════════════════════════════════════════════════════════
// A PNG writer for the library (WorldExplorer's own PNG export goes through WPF): 8-bit RGBA,
// no filtering, zlib from System.IO.Compression. Used to put textures inside glTF files.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace JetBlackEngineLib.Data.Armour;

public static class ArmorPng
{
    private static readonly uint[] Crc = MakeCrc();

    /// <summary>A PNG of <paramref name="width"/> × <paramref name="height"/> RGBA pixels (row by row, 4 bytes each).</summary>
    public static byte[] Encode(byte[] rgba, int width, int height)
    {
        if (width <= 0 || height <= 0 || rgba.Length < width * height * 4)
        {
            throw new ArgumentException("The pixels don't fill the image.");
        }

        using var file = new MemoryStream();
        file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

        var header = new byte[13];
        WriteBig(header, 0, (uint)width);
        WriteBig(header, 4, (uint)height);
        header[8] = 8; // bits per channel
        header[9] = 6; // RGBA
        Chunk(file, "IHDR", header);

        using (var packed = new MemoryStream())
        {
            using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true))
            {
                for (var y = 0; y < height; y++)
                {
                    z.WriteByte(0); // no filter
                    z.Write(rgba, y * width * 4, width * 4);
                }
            }

            Chunk(file, "IDAT", packed.ToArray());
        }

        Chunk(file, "IEND", Array.Empty<byte>());
        return file.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var head = new byte[8];
        WriteBig(head, 0, (uint)data.Length);
        Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
        s.Write(head);
        s.Write(data);
        var crc = 0xFFFFFFFFu;
        for (var i = 4; i < 8; i++) crc = Crc[(crc ^ head[i]) & 0xFF] ^ (crc >> 8);
        foreach (var b in data) crc = Crc[(crc ^ b) & 0xFF] ^ (crc >> 8);
        var tail = new byte[4];
        WriteBig(tail, 0, crc ^ 0xFFFFFFFFu);
        s.Write(tail);
    }

    private static void WriteBig(byte[] b, int at, uint v)
    {
        b[at] = (byte)(v >> 24);
        b[at + 1] = (byte)(v >> 16);
        b[at + 2] = (byte)(v >> 8);
        b[at + 3] = (byte)v;
    }

    private static uint[] MakeCrc()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }

        return table;
    }
}
