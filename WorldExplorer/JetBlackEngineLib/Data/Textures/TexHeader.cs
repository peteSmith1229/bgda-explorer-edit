// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Textures/TexHeader.cs
//
// What a .tex header says about the size of its picture, beside the width and height at +0 and +2. Needed for a texture of a new size.
//
//   +0x04 u16   the GS memory it takes, in blocks of 256 bytes: up to the last block its pixels reach, and 4 more for a 256-colour palette
//   +0x06 u16   the length of what is sent to the GS, in 16-byte lines (from the offset at +0x10 to the end)
//   +0x0C u32   how the game draws it, bits 14-45 of the GS's TEX0 register: buffer width / 64 (6 bits), format (6), log2 of width and height (4 + 4),
//               then the palette's settings, which don't go by the size
//
// Read off the 414 different textures of the PAL disc's levels and archives (25 December 2026): each of the 298 with 256 colours and the 6 with
// 32-bit pixels follows these, but for the TEX0 size of one scrolling water and three 32-bit pictures, which say more than the picture has.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Textures;

internal static class TexHeader
{
    /// <summary>The formats at +0x0C: 32-bit pixels and 256 colours.</summary>
    public const int Psmct32 = 0, Psmt8 = 0x13;

    /// <summary>The most lines a texture may be sent as: the length has 16 bits, and no texture of the game's needs the sixteenth (32,455 is the most).</summary>
    public const int MaxLines = 0x7FFF;

    /// <summary>The order of the GS's 32 blocks (8 x 8 pixels) in a page of 32-bit pixels (64 x 32).</summary>
    private static readonly int[,] BlockOrder =
    {
        { 0, 1, 4, 5, 16, 17, 20, 21 }, { 2, 3, 6, 7, 18, 19, 22, 23 }, { 8, 9, 12, 13, 24, 25, 28, 29 }, { 10, 11, 14, 15, 26, 27, 30, 31 }
    };

    /// <summary>The GS blocks up to the last one these rectangles of 32-bit pixels reach.</summary>
    public static int Blocks(IEnumerable<Psmt8Texture.Transfer> transfers)
    {
        var last = 0;
        foreach (var t in transfers)
        {
            for (var y = t.Sy / 8; y <= (t.Sy + t.Rrh - 1) / 8; y++)
            for (var x = t.Sx / 8; x <= (t.Sx + t.Rrw - 1) / 8; x++)
                last = Math.Max(last, t.Dbp + (y / 4 * t.Dbw + x / 8) * 32 + BlockOrder[y % 4, x % 8]);
        }

        return last + 1;
    }

    /// <summary><paramref name="old"/> (+0x0C) for a picture of another size, its buffer <paramref name="bufferWidth"/> x 64 pixels wide.</summary>
    public static uint Drawn(uint old, int bufferWidth, int format, int width, int height) =>
        old & ~0xFFFFFu | (uint)bufferWidth | (uint)format << 6 | (uint)Log2(width) << 12 | (uint)Log2(height) << 16;

    private static int Log2(int n)
    {
        var log = 0;
        while (1 << log < n) log++;
        return log;
    }
}
