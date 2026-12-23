using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// A Dark Alliance level's automap: the 16-colour <c>.tex</c> its <c>.world</c> carries at +0x6C. The buffer it is
/// drawn from is a multiple of 128 pixels each way. Up to 128 KB of buffer the picture is stored as plain rows of
/// 4-bit pixels; a bigger one is stored as the graphics chip's memory will hold it and sent as a 32-bit picture half as
/// wide and a quarter as high. All 48 stock maps come out of <see cref="Encode"/> byte for byte.
/// </summary>
public static class BgdaAutomapTex
{
    /// <summary>The biggest map either way, in pixels (the stock levels' biggest is 1,014).</summary>
    public const int MaxSide = 1024;

    private const int PlainBytes = 0x20000;

    /// <summary>The .tex of a map: <paramref name="index"/> holds a colour number (0–15) per pixel, row 0 the lowest y;
    /// <paramref name="palette"/> 16 colours of 4 bytes (alpha 0–0x80).</summary>
    public static byte[] Encode(byte[] index, int width, int height, IReadOnlyList<byte[]> palette)
    {
        if (width < 1 || height < 1 || width > MaxSide || height > MaxSide)
            throw new ArgumentException($"An automap is at most {MaxSide} pixels each way; this one would be {width} × {height}.");
        if (index.Length != width * height || palette.Count != 16) throw new ArgumentException("The picture's size or its palette is wrong.");
        int tw = Math.Max(6, Log2(width)), th = Math.Max(6, Log2(height));
        var (bufferWidth, bufferHeight) = Math.Max(width, height) <= 64 ? (64, 64) : (Up(width, 128), Up(height, 128));
        var tbw = bufferWidth / 64;
        var swizzled = bufferWidth * bufferHeight / 2 > PlainBytes;
        var pixels = swizzled ? ToMemory(index, width, height, bufferWidth, bufferHeight) : Pack(index);
        var tex0 = (uint)(tbw | (0x14 << 6) | (tw << 12) | (th << 16) | (1 << 20));

        var body = new List<byte>(pixels.Length + 0x100);
        void Quad(ulong low, ulong high)
        {
            body.AddRange(BitConverter.GetBytes(low));
            body.AddRange(BitConverter.GetBytes(high));
        }

        void Tag(int loop, int flag, int registers = 1, ulong which = 0xE) =>
            Quad((ulong)loop | 0x8000 | ((ulong)flag << 58) | ((ulong)(registers & 15) << 60), which);

        Tag(4, 0);
        Quad(1UL << 48, 0x50);
        Quad(0, 0x51);
        Quad(8 | (2UL << 32), 0x52);
        Quad(0, 0x53);
        Tag(4, 2, 0, 0);
        foreach (var colour in palette) body.AddRange(colour);
        Tag(3, 0);
        Quad(swizzled ? (ulong)(tbw / 2) << 48 : ((ulong)tbw << 48) | (0x14UL << 56), 0x50);
        Quad(swizzled ? (ulong)(bufferWidth / 2) | ((ulong)(bufferHeight / 4) << 32) : (ulong)width | ((ulong)height << 32), 0x52);
        Quad(0, 0x53);
        for (var at = 0; at < pixels.Length; at += 0x3FFF0)
        {
            var part = Math.Min(0x3FFF0, pixels.Length - at);
            Tag(part / 16, 2, 0, 0);
            body.AddRange(new ArraySegment<byte>(pixels, at, part));
        }

        var result = new byte[0x80 + body.Count];
        BitConverter.GetBytes((ushort)width).CopyTo(result, 0);
        BitConverter.GetBytes((ushort)height).CopyTo(result, 2);
        BitConverter.GetBytes((ushort)((bufferWidth * bufferHeight / 512) + 5)).CopyTo(result, 4);
        BitConverter.GetBytes((ushort)(body.Count / 16)).CopyTo(result, 6);
        BitConverter.GetBytes((ushort)0x2450).CopyTo(result, 8);
        BitConverter.GetBytes(tex0).CopyTo(result, 12);
        BitConverter.GetBytes(0x80).CopyTo(result, 16);
        body.CopyTo(result, 0x80);
        return result;
    }

    /// <summary>A map's colour numbers and palette, from its <c>.tex</c> at an offset.</summary>
    public static (byte[] Index, int Width, int Height, byte[][] Palette) Decode(byte[] data, int at)
    {
        int width = BitConverter.ToUInt16(data, at), height = BitConverter.ToUInt16(data, at + 2), blocks = BitConverter.ToUInt16(data, at + 4);
        int o = at + BitConverter.ToInt32(data, at + 16), end = o + (BitConverter.ToUInt16(data, at + 6) * 16);
        var palette = new byte[16][];
        for (var k = 0; k < 16; k++) palette[k] = data.AsSpan(o + 0x60 + (k * 4), 4).ToArray();
        o += 0xA0;
        var plain = BitConverter.ToUInt64(data, o + 0x10) >> 56 == 0x14;
        o += 0x40;
        var pixels = new List<byte>();
        while (o < end)
        {
            var n = (BitConverter.ToUInt16(data, o) & 0x7FFF) * 16;
            pixels.AddRange(new ArraySegment<byte>(data, o + 16, n));
            o += 16 + n;
        }

        var raw = pixels.ToArray();
        var index = new byte[width * height];
        if (plain)
        {
            for (var k = 0; k < index.Length; k++) index[k] = (byte)((k & 1) == 0 ? raw[k >> 1] & 15 : raw[k >> 1] >> 4);
            return (index, width, height, palette);
        }

        var bufferWidth = (int)(BitConverter.ToUInt32(data, at + 12) & 63) * 64;
        var bufferHeight = (blocks - 5) * 512 / bufferWidth;
        var memory = new byte[bufferWidth * bufferHeight / 2];
        int w = bufferWidth / 2, h = bufferHeight / 4;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++) Array.Copy(raw, ((y * w) + x) * 4, memory, WordPlace(x, y, w) * 4, 4);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var n = NibblePlace(x, y, bufferWidth);
            index[(y * width) + x] = (byte)((n & 1) == 0 ? memory[n >> 1] & 15 : memory[n >> 1] >> 4);
        }

        return (index, width, height, palette);
    }

    /// <summary>How many bytes the map at an offset takes, its header included.</summary>
    public static int LengthAt(byte[] data, int at) => BitConverter.ToInt32(data, at + 16) + (BitConverter.ToUInt16(data, at + 6) * 16);

    /// <summary>The same map for a place in a file: its data starts on a multiple of 128 bytes, as in every stock level.</summary>
    public static byte[] For(byte[] tex, int at)
    {
        int old = BitConverter.ToInt32(tex, 16), now = (at & 0x7F) == 0x40 ? 0x40 : 0x80;
        if (old == now) return tex;
        var moved = new byte[tex.Length - old + now];
        Array.Copy(tex, moved, 0x20);
        BitConverter.GetBytes(now).CopyTo(moved, 16);
        Array.Copy(tex, old, moved, now, tex.Length - old);
        return moved;
    }

    private static int Up(int n, int to) => (n + to - 1) / to * to;

    private static int Log2(int n)
    {
        var log = 0;
        while (1 << log < n) log++;
        return log;
    }

    private static byte[] Pack(byte[] index)
    {
        var packed = new byte[Up((index.Length + 1) / 2, 16)];
        for (var k = 0; k < index.Length; k++) packed[k >> 1] |= (byte)((k & 1) == 0 ? index[k] : index[k] << 4);
        return packed;
    }

    private static byte[] ToMemory(byte[] index, int width, int height, int bufferWidth, int bufferHeight)
    {
        var memory = new byte[bufferWidth * bufferHeight / 2];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var n = NibblePlace(x, y, bufferWidth);
            memory[n >> 1] |= (byte)((n & 1) == 0 ? index[(y * width) + x] : index[(y * width) + x] << 4);
        }

        var raw = new byte[memory.Length];
        int w = bufferWidth / 2, h = bufferHeight / 4;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++) Array.Copy(memory, WordPlace(x, y, w) * 4, raw, ((y * w) + x) * 4, 4);
        return raw;
    }

    // ── where the graphics chip keeps a pixel: pages of 8 KB, blocks of 256 bytes, columns of 64 ──

    private static readonly byte[] Blocks4 =
    {
        0, 2, 8, 10, 1, 3, 9, 11, 4, 6, 12, 14, 5, 7, 13, 15, 16, 18, 24, 26, 17, 19, 25, 27, 20, 22, 28, 30, 21, 23, 29, 31,
    };

    private static readonly byte[] Blocks32 =
    {
        0, 1, 4, 5, 16, 17, 20, 21, 2, 3, 6, 7, 18, 19, 22, 23, 8, 9, 12, 13, 24, 25, 28, 29, 10, 11, 14, 15, 26, 27, 30, 31,
    };

    private static readonly byte[] Columns32 = { 0, 1, 4, 5, 8, 9, 12, 13, 2, 3, 6, 7, 10, 11, 14, 15 };

    // a column of 4-bit pixels: 8 places, the same again 2, 4 and 6 further on; every other pair of lines swaps the halves
    private static readonly int[] Line = { 0, 8, 32, 40, 64, 72, 96, 104 };
    private static readonly int[] LineAt = { 0, 16, 1, 17, 128, 144, 129, 145 };

    private static int NibblePlace(int x, int y, int bufferWidth)
    {
        var page = (y / 128 * (bufferWidth / 128)) + (x / 128);
        var block = Blocks4[(y % 128 / 16 * 4) + (x % 128 / 32)];
        int row = y % 16, col = x % 32, line = row % 8;
        var swapped = line is 2 or 3 or 4 or 5;
        var place = LineAt[line] + Line[swapped ? (col % 8) ^ 4 : col % 8] + (col / 8 * 2) + (row / 8 * 256);
        return (((page * 32) + block) * 512) + place;
    }

    private static int WordPlace(int x, int y, int width)
    {
        var page = (y / 32 * (width / 64)) + (x / 64);
        var block = Blocks32[(y % 32 / 8 * 8) + (x % 64 / 8)];
        return (((page * 32) + block) * 64) + (y % 8 / 2 * 16) + Columns32[(y % 2 * 8) + (x % 8)];
    }
}
