using System;
using System.Text;

namespace JetBlackEngineLib.Data.Video;

/// <summary>
/// The few facts about an MPEG-2 video elementary stream (<c>.m2v</c>) that the menu videos need: how many
/// pictures it holds, their coding types, the sequence header's values, and whether it is closed with an end code.
/// </summary>
public static class Mpeg2Stream
{
    private const byte PictureStart = 0x00;
    private const byte SequenceHeaderCode = 0xB3;
    private const byte SequenceEndCode = 0xB7;

    /// <summary>The values of a sequence header.</summary>
    /// <param name="BitRate">Bits a second.</param>
    /// <param name="VbvBufferBits">Size of the decoder's buffer, in bits.</param>
    public readonly record struct SequenceHeader(int Width, int Height, int AspectCode, int FrameRateCode, int BitRate,
        int VbvBufferBits);

    /// <summary>True if <paramref name="stream"/> starts with a sequence header (as every menu clip and chunk does).</summary>
    public static bool StartsWithSequenceHeader(ReadOnlySpan<byte> stream) =>
        stream.Length >= 4 && stream[0] == 0 && stream[1] == 0 && stream[2] == 1 && stream[3] == SequenceHeaderCode;

    /// <summary>True if <paramref name="stream"/> ends with a sequence end code.</summary>
    public static bool EndsWithEndCode(ReadOnlySpan<byte> stream) =>
        stream.Length >= 4 && stream[^4] == 0 && stream[^3] == 0 && stream[^2] == 1 && stream[^1] == SequenceEndCode;

    /// <summary><paramref name="stream"/> with a sequence end code after it, if it has none.</summary>
    public static byte[] WithEndCode(byte[] stream)
    {
        if (EndsWithEndCode(stream)) return stream;
        var closed = new byte[stream.Length + 4];
        stream.CopyTo(closed, 0);
        closed[^2] = 1;
        closed[^1] = SequenceEndCode;
        return closed;
    }

    /// <summary>How many pictures the stream holds (picture start codes).</summary>
    public static int CountPictures(ReadOnlySpan<byte> stream)
    {
        var count = 0;
        for (var i = 0; i + 3 < stream.Length; i++)
        {
            if (stream[i] != 0 || stream[i + 1] != 0 || stream[i + 2] != 1) continue;
            if (stream[i + 3] == PictureStart) count++;
            i += 2;
        }

        return count;
    }

    /// <summary>The coding type of every picture in stream order, as letters ("IPBB…").</summary>
    public static string PictureTypes(ReadOnlySpan<byte> stream)
    {
        var types = new StringBuilder();
        for (var i = 0; i + 5 < stream.Length; i++)
        {
            if (stream[i] != 0 || stream[i + 1] != 0 || stream[i + 2] != 1) continue;
            if (stream[i + 3] == PictureStart)
            {
                var type = (stream[i + 5] >> 3) & 7;
                types.Append(type switch { 1 => 'I', 2 => 'P', 3 => 'B', _ => '?' });
            }

            i += 2;
        }

        return types.ToString();
    }

    /// <summary>The first sequence header, or null if there is none.</summary>
    public static SequenceHeader? ReadSequenceHeader(ReadOnlySpan<byte> stream)
    {
        for (var i = 0; i + 11 < stream.Length; i++)
        {
            if (stream[i] != 0 || stream[i + 1] != 0 || stream[i + 2] != 1 || stream[i + 3] != SequenceHeaderCode) continue;
            var b = stream.Slice(i + 4, 8);
            var width = (b[0] << 4) | (b[1] >> 4);
            var height = ((b[1] & 0x0F) << 8) | b[2];
            var aspect = b[3] >> 4;
            var rate = b[3] & 0x0F;
            var bitRate = ((b[4] << 10) | (b[5] << 2) | (b[6] >> 6)) * 400;
            var vbv = (((b[6] & 0x1F) << 5) | (b[7] >> 3)) * 16384;
            return new SequenceHeader(width, height, aspect, rate, bitRate, vbv);
        }

        return null;
    }
}
