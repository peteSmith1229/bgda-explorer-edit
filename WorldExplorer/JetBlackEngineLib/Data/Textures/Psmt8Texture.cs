/*  Copyright (C) 2012 Ian Brown

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

using JetBlackEngineLib.Data.Models;
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Textures;

/// <summary>
/// A 256-colour (PSMT8) PS2 <c>.tex</c> read and written at the level of its palette indices, with no WPF.
///
/// <para>The pixels of a <c>.tex</c> are sent to the GS as one or more PSMCT32 image transfers (an A+D block
/// setting BITBLTBUF / TRXPOS / TRXREG, then an IMAGE GIF tag and its data). Small textures use one transfer;
/// big ones are split: <c>langmenu.tex</c> (640 x 512) and <c>dualshock2.tex</c> are sent as a 248-wide and a
/// 72-wide strip. <see cref="Write"/> rewrites every transfer, so the whole picture changes, not only the first
/// strip.</para>
///
/// <para>The palette held here is in display order (the 256-colour swizzle undone), with the PS2 alpha bytes as
/// stored. <see cref="ToBgra"/> shows alpha as the viewer does (<see cref="PalEntry.Argb"/>: 0x00 transparent up to
/// 0x7F opaque, 0x80 transparent), which is how the menu textures use it; some textures use alpha otherwise (the
/// pickups in EQUIPMNT.LMP add their alpha's share of what is behind them), so a writer that keeps the palette
/// (<see cref="EncodeKeepingPalette"/>) never has to choose.</para>
/// </summary>
public sealed class Psmt8Texture
{
    private const int BITBLTBUF = 0x50;
    private const int TRXPOS = 0x51;
    private const int TRXREG = 0x52;

    /// <summary>One PSMCT32 image transfer: where its data is in the file and where it goes in GS memory.</summary>
    public readonly record struct Transfer(int Dbp, int Dbw, int Sx, int Sy, int Rrw, int Rrh, int DataOffset, int DataLength);

    public int Width { get; }
    public int Height { get; }

    /// <summary>One palette index per pixel, row by row (<see cref="Width"/> x <see cref="Height"/>).</summary>
    public byte[] Indices { get; }

    /// <summary>256 entries of R, G, B, A (PS2 alpha) in display order.</summary>
    public byte[] Palette { get; }

    public IReadOnlyList<Transfer> Transfers => _transfers;

    private readonly List<Transfer> _transfers;
    private readonly int _paletteOffset;

    private Psmt8Texture(int width, int height, byte[] indices, byte[] palette, List<Transfer> transfers, int paletteOffset)
    {
        Width = width;
        Height = height;
        Indices = indices;
        Palette = palette;
        _transfers = transfers;
        _paletteOffset = paletteOffset;
    }

    /// <summary>True if <paramref name="tex"/> is a 256-colour texture this class can read and write.</summary>
    public static bool IsPsmt8(ReadOnlySpan<byte> tex)
    {
        try
        {
            return TryParse(tex, out _, out _, out var palLen, out var transfers) && palLen == 256 * 4 && transfers.Count > 0;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>Reads the palette and every pixel's index.</summary>
    public static Psmt8Texture Read(byte[] tex)
    {
        if (!TryParse(tex, out var width, out var palOff, out var palLen, out var transfers) || palLen != 256 * 4 ||
            transfers.Count == 0)
        {
            throw new NotSupportedException("Not a 256-colour (PSMT8) texture.");
        }

        var gs = new GsMemory();
        foreach (var t in transfers)
        {
            gs.WriteTexPSMCT32(t.Dbp, t.Dbw, t.Sx, t.Sy, t.Rrw, t.Rrh, tex, t.DataOffset);
        }

        int height = DataUtil.GetLeShort(tex, 2);
        var destWBytes = (width + 0x7f) & ~0x7f;
        var wide = gs.ReadTexPSMT8(transfers[0].Dbp, destWBytes / 0x40, 0, 0, destWBytes, height);
        var indices = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Buffer.BlockCopy(wide, y * destWBytes, indices, y * width, width);
        }

        var palette = new byte[256 * 4];
        Buffer.BlockCopy(tex, palOff, palette, 0, palette.Length);
        SwizzlePalette(palette); // the swizzle is its own inverse

        return new Psmt8Texture(width, height, indices, palette, transfers, palOff);
    }

    /// <summary>
    /// The texture <paramref name="templateTex"/> (the one this was read from) with this palette and these
    /// indices: every transfer and the palette are rewritten in place, every other byte kept.
    /// </summary>
    public byte[] Write(byte[] templateTex)
    {
        if (Indices.Length != Width * Height) throw new InvalidOperationException("Index count doesn't match the size.");
        if (Palette.Length != 256 * 4) throw new InvalidOperationException("The palette must have 256 entries.");

        // Load the template's own transfers first: any padding beyond the picture keeps its bytes.
        var gs = new GsMemory();
        foreach (var t in _transfers)
        {
            gs.WriteTexPSMCT32(t.Dbp, t.Dbw, t.Sx, t.Sy, t.Rrw, t.Rrh, templateTex, t.DataOffset);
        }

        var destWBytes = (Width + 0x7f) & ~0x7f;
        var wide = new byte[destWBytes * Height];
        for (var y = 0; y < Height; y++)
        {
            Buffer.BlockCopy(Indices, y * Width, wide, y * destWBytes, Width);
        }

        gs.WriteTexPSMT8(_transfers[0].Dbp, destWBytes / 0x40, 0, 0, destWBytes, Height, wide);

        var output = (byte[])templateTex.Clone();
        foreach (var t in _transfers)
        {
            var data = gs.ReadTexPSMCT32(t.Dbp, t.Dbw, t.Sx, t.Sy, t.Rrw, t.Rrh);
            if (data.Length != t.DataLength)
                throw new InvalidOperationException($"Transfer size {data.Length} != {t.DataLength} in the template.");
            Buffer.BlockCopy(data, 0, output, t.DataOffset, data.Length);
        }

        var palette = (byte[])Palette.Clone();
        SwizzlePalette(palette);
        Buffer.BlockCopy(palette, 0, output, _paletteOffset, palette.Length);
        return output;
    }

    /// <summary>The widest and highest a texture can be: the GS takes no more (the game's own go up to 1,022).</summary>
    public const int MaxSize = 1024;

    private const int BitbltAt = 0x470, SizeAt = 0x490, ImageTagAt = 0x4C0, DataAt = 0x4D0; // in what is sent to the GS, the same in every one of the game's

    /// <summary>Why a 256-colour texture can't be this size, or null when it can.</summary>
    public static string? SizeProblem(int width, int height)
    {
        if (width < 1 || height < 1) return "The picture is empty.";
        if (width > MaxSize || height > MaxSize) return $"A texture can be up to {MaxSize:N0} pixels wide and high, and this picture is {width:N0} x {height:N0}.";
        return DataAt / 16 + (width + 15) / 16 * 8 * ((height + 15) / 16 * 8) / 4 > TexHeader.MaxLines
            ? $"This picture ({width:N0} x {height:N0}) is bigger than any of the game's: 1,024 x 496, 720 x 720 and 512 x 1,008 are the most a texture can be."
            : null;
    }

    /// <summary>
    /// A texture of another size with <paramref name="template"/>'s settings and palette and every pixel 0, for <see cref="Read"/> and
    /// <see cref="Write"/> to put a picture in. Everything in the header that goes by the size is worked out (<see cref="TexHeader"/>).
    /// </summary>
    public static byte[] Resized(byte[] template, int width, int height)
    {
        if (SizeProblem(width, height) is { } problem) throw new NotSupportedException(problem);
        var gif = DataUtil.GetLeInt(template, 0x10);
        if (!IsPsmt8(template) || template.Length < gif + DataAt || DataUtil.GetLeInt(template, gif + BitbltAt + 8) != BITBLTBUF)
            throw new NotSupportedException("Not a 256-colour (PSMT8) texture laid out as the game's are.");

        // the pixels go as one rectangle of 32-bit ones, half as wide and high, in whole blocks (8 x 8 of them)
        var all = new Transfer(0, (width + 127) / 128, 0, 0, (width + 15) / 16 * 8, (height + 15) / 16 * 8, 0, 0);
        var data = all.Rrw * all.Rrh * 4;
        var tex = new byte[gif + DataAt + data];
        Array.Copy(template, tex, gif + DataAt);
        BitConverter.GetBytes((ulong)all.Dbw << 48).CopyTo(tex, gif + BitbltAt);
        for (var i = 0; i < 3; i++)
        {
            var at = gif + SizeAt + i * 16;
            var register = DataUtil.GetLeInt(tex, at + 8);
            if (register == TRXREG) BitConverter.GetBytes((uint)all.Rrw | (ulong)all.Rrh << 32).CopyTo(tex, at);
            else if (register == TRXPOS) BitConverter.GetBytes(0UL).CopyTo(tex, at);
        }

        var tag = BitConverter.ToUInt64(tex, gif + ImageTagAt);
        BitConverter.GetBytes(tag & ~0x7FFFUL | (uint)(data / 16)).CopyTo(tex, gif + ImageTagAt);

        BitConverter.GetBytes((ushort)width).CopyTo(tex, 0);
        BitConverter.GetBytes((ushort)height).CopyTo(tex, 2);
        BitConverter.GetBytes((ushort)(TexHeader.Blocks(new[] { all }) + 4)).CopyTo(tex, 4);
        BitConverter.GetBytes((ushort)((tex.Length - gif) / 16)).CopyTo(tex, 6);
        BitConverter.GetBytes(TexHeader.Drawn(BitConverter.ToUInt32(template, 0x0C), all.Dbw * 2, TexHeader.Psmt8, width, height)).CopyTo(tex, 0x0C);
        return tex;
    }

    /// <summary>
    /// <paramref name="template"/> with another picture, of any size: <paramref name="bgra"/>, and the same reduced to <paramref name="indices"/> into
    /// <paramref name="palette"/> (256 entries as <see cref="Palette"/> holds them).
    ///
    /// <para>Most characters' textures leave out the parts of the picture nothing uses, so what is painted there (a new part of a model's, say) has
    /// nowhere to go. When a picture has something new in such a place the texture is written whole; otherwise one of the same size keeps its
    /// layout.</para>
    /// </summary>
    public static byte[] WithPicture(byte[] template, int width, int height, byte[] bgra, byte[] palette, byte[] indices)
    {
        byte[] Put(byte[] into)
        {
            var tex = Read(into);
            palette.CopyTo(tex.Palette, 0);
            indices.CopyTo(tex.Indices, 0);
            return tex.Write(into);
        }

        var old = Read(template);
        if (width != old.Width || height != old.Height) return Put(Resized(template, width, height));
        var made = Put(template);
        if (SizeProblem(width, height) != null) return made; // (one of the game's own is too big to be written whole)
        var (shown, was) = (Read(made).Indices, old.ToBgra());
        for (var i = 0; i < indices.Length; i++)
        {
            if (shown[i] != indices[i] && !bgra.AsSpan(4 * i, 3).SequenceEqual(was.AsSpan(4 * i, 3))) return Put(Resized(template, width, height));
        }

        return made;
    }

    /// <summary>The colour of palette entry <paramref name="index"/> as straight-alpha B, G, R, A (as the viewer shows it).</summary>
    public (byte B, byte G, byte R, byte A) Bgra(int index)
    {
        var o = index * 4;
        return (Palette[o + 2], Palette[o + 1], Palette[o], ToStraightAlpha(Palette[o + 3]));
    }

    /// <summary>The picture as straight-alpha BGRA bytes, the way <see cref="TexDecoder"/> shows it.</summary>
    public byte[] ToBgra()
    {
        var bgra = new byte[Width * Height * 4];
        for (var i = 0; i < Indices.Length; i++)
        {
            var (b, g, r, a) = Bgra(Indices[i]);
            bgra[i * 4] = b;
            bgra[i * 4 + 1] = g;
            bgra[i * 4 + 2] = r;
            bgra[i * 4 + 3] = a;
        }

        return bgra;
    }

    /// <summary>
    /// Writes <paramref name="bgra"/> (straight alpha, the texture's size) into <paramref name="templateTex"/>
    /// keeping its palette: a pixel whose colour is unchanged keeps its index exactly, any other takes the
    /// nearest palette colour. Nothing outside the changed pixels moves, so an edit to part of a picture
    /// leaves the rest byte-identical.
    /// </summary>
    public static byte[] EncodeKeepingPalette(byte[] templateTex, byte[] bgra, out int changedPixels)
    {
        var tex = Read(templateTex);
        if (bgra.Length != tex.Width * tex.Height * 4)
            throw new ArgumentException($"The picture must be {tex.Width} x {tex.Height}.", nameof(bgra));

        var cache = new Dictionary<uint, byte>();
        changedPixels = 0;
        for (var i = 0; i < tex.Indices.Length; i++)
        {
            var (b0, g0, r0, a0) = tex.Bgra(tex.Indices[i]);
            byte b = bgra[i * 4], g = bgra[i * 4 + 1], r = bgra[i * 4 + 2], a = bgra[i * 4 + 3];
            if (b == b0 && g == g0 && r == r0 && a == a0) continue;

            changedPixels++;
            var key = (uint)((a << 24) | (r << 16) | (g << 8) | b);
            if (!cache.TryGetValue(key, out var index))
            {
                index = tex.Nearest(r, g, b, a);
                cache[key] = index;
            }

            tex.Indices[i] = index;
        }

        return tex.Write(templateTex);
    }

    /// <summary>The palette entry nearest a straight-alpha colour (weighted RGB, alpha weighted heavily).</summary>
    public byte Nearest(byte r, byte g, byte b, byte a)
    {
        var best = 0;
        var bestDist = long.MaxValue;
        for (var i = 0; i < 256; i++)
        {
            var (pb, pg, pr, pa) = Bgra(i);
            long dr = pr - r, dg = pg - g, db = pb - b, da = pa - a;
            // Fully transparent colours match any transparent entry.
            var dist = a == 0 && pa == 0 ? 0 : (2 * dr * dr) + (4 * dg * dg) + (3 * db * db) + (6 * da * da);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
                if (dist == 0) break;
            }
        }

        return (byte)best;
    }

    /// <summary>PS2 palette alpha → straight alpha, as <see cref="PalEntry.Argb"/> (0x80 is transparent).</summary>
    public static byte ToStraightAlpha(byte ps2) => ps2 == 0x80 ? (byte)0 : (byte)Math.Min(ps2 * 2, 0xFF);

    /// <summary>
    /// Straight alpha → PS2 palette alpha: the inverse of <see cref="ToStraightAlpha"/> (opaque is 0x7F, as the
    /// menu textures have it).
    /// </summary>
    public static byte ToPs2Alpha(byte straight)
    {
        if (straight == 0) return 0;
        return (byte)Math.Clamp((int)Math.Round(straight / 2.0, MidpointRounding.AwayFromZero), 1, 0x7F);
    }

    /// <summary>Swaps the middle two 8-entry blocks of every 32 (the PSMT8 CLUT layout); its own inverse.</summary>
    private static void SwizzlePalette(byte[] palette)
    {
        var tmp = new byte[8 * 4];
        for (var i = 0; i < 256; i += 32)
        {
            Buffer.BlockCopy(palette, (i + 8) * 4, tmp, 0, tmp.Length);
            Buffer.BlockCopy(palette, (i + 16) * 4, palette, (i + 8) * 4, tmp.Length);
            Buffer.BlockCopy(tmp, 0, palette, (i + 16) * 4, tmp.Length);
        }
    }

    private static bool TryParse(ReadOnlySpan<byte> t, out int width, out int paletteData, out int paletteLength,
        out List<Transfer> transfers)
    {
        transfers = new List<Transfer>();
        width = DataUtil.GetLeShort(t, 0);
        paletteData = 0;
        paletteLength = 0;
        var length = (DataUtil.GetLeShort(t, 6) & 0xFFFF) * 16;
        var off = DataUtil.GetLeInt(t, 16);
        if (width <= 0 || off <= 0 || off + GIFTag.Size > t.Length) return false;
        var end = Math.Min(off + length, t.Length);

        GIFTag setup = new();
        setup.Parse(t[off..]);
        if (setup.nloop != 4) return false; // 32-bit image-mode textures start with an nloop-3 tag
        off += setup.Length;

        GIFTag palTag = new();
        palTag.Parse(t[off..]);
        if (palTag.flg != 2) return false;
        paletteData = off + GIFTag.Size;
        paletteLength = palTag.nloop * 16;
        off += palTag.Length;

        int dbp = 0, dbw = 0, sx = 0, sy = 0, rrw = 0, rrh = 0;
        while (off + GIFTag.Size <= end)
        {
            GIFTag tag = new();
            tag.Parse(t[off..]);
            if (tag.Length <= 0) break;
            if (tag.flg == 2)
            {
                var dataLen = tag.nloop * 16;
                if (off + GIFTag.Size + dataLen > t.Length) return false;
                transfers.Add(new Transfer(dbp, dbw, sx, sy, rrw, rrh, off + GIFTag.Size, dataLen));
            }
            else if (tag.flg == 0)
            {
                for (var i = 0; i < tag.nloop; i++)
                {
                    var b = off + GIFTag.Size + (i * 16);
                    if (b + 16 > t.Length) return false;
                    switch (DataUtil.GetLeInt(t, b + 8))
                    {
                        case BITBLTBUF:
                            dbp = DataUtil.GetLeShort(t, b + 4) & 0x3FFF;
                            dbw = t[b + 6] & 0x3F;
                            break;
                        case TRXREG:
                            rrw = DataUtil.GetLeShort(t, b) & 0xFFF;
                            rrh = DataUtil.GetLeShort(t, b + 4) & 0xFFF;
                            break;
                        case TRXPOS:
                            sx = DataUtil.GetLeShort(t, b + 4) & 0x7FF;
                            sy = DataUtil.GetLeShort(t, b + 6) & 0x7FF;
                            break;
                    }
                }
            }

            off += tag.Length;
        }

        // Each transfer's data must be exactly its rectangle (4 bytes a pixel), or it can't be rewritten.
        return transfers.TrueForAll(x => x.Rrw * x.Rrh * 4 == x.DataLength);
    }
}
