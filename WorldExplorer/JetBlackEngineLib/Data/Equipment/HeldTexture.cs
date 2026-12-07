// ═══════════════════════════════════════════════════════════════════════════════
// EQUIPMNT.LMP's textures: all 110 are PSMT4 sent as PSMT4 (flags 0x2010): a 16-colour palette (one IMAGE of 8 × 2
// PSMCT32, colours at half brightness, alpha = the share of the background added, not opacity: ALPHA_1 = 9) and the
// pixels as one IMAGE of width × height nibbles, row after row, low nibble first (odd widths too). Recolouring is a
// palette edit; the pixels and the layout stay as they are.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Equipment;

public sealed class HeldTexture
{
    private const int Bitbltbuf = 0x50, Trxreg = 0x52;

    /// <summary>The texture's bytes (a copy: edits make a new one).</summary>
    public byte[] Data { get; }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Offset of the 16 palette colours (RGBA, 64 bytes).</summary>
    public int PaletteOffset { get; }

    /// <summary>Offset of the pixels (width × height nibbles).</summary>
    public int PixelOffset { get; }

    public HeldTexture(byte[] tex)
    {
        if (Problem(tex, out var palette, out var pixels, out var width, out var height) is { } problem) throw new ArgumentException(problem);
        Data = (byte[])tex.Clone();
        PaletteOffset = palette;
        PixelOffset = pixels;
        Width = width;
        Height = height;
    }

    /// <summary>Why this isn't a 16-colour EQUIPMNT texture this class can read, or null.</summary>
    public static string? Problem(byte[] tex) => Problem(tex, out _, out _, out _, out _);

    private static string? Problem(byte[] tex, out int palette, out int pixels, out int width, out int height)
    {
        palette = pixels = width = height = -1;
        if (tex.Length < 0x20) return "Too short to be a texture.";
        var o = BitConverter.ToInt32(tex, 0x10);
        int rrw = 0, rrh = 0, dpsm = -1;
        while (o >= 0 && o + 16 <= tex.Length)
        {
            var tag = BitConverter.ToUInt64(tex, o);
            if (tag == 0) break;
            var nloop = (int)(tag & 0x7FFF);
            var flg = (int)((tag >> 58) & 3);
            var nreg = (int)((tag >> 60) & 15);
            if (nreg == 0) nreg = 16;
            o += 16;
            if (flg == 0)
            {
                for (var i = 0; i < nloop * nreg && o + 16 <= tex.Length; i++, o += 16)
                {
                    var data = BitConverter.ToUInt64(tex, o);
                    var reg = tex[o + 8];
                    if (reg == Bitbltbuf) dpsm = (int)((data >> 56) & 0x3F);
                    if (reg == Trxreg)
                    {
                        rrw = (int)(data & 0xFFF);
                        rrh = (int)((data >> 32) & 0xFFF);
                    }
                }
            }
            else if (flg == 2)
            {
                if (dpsm == 0 && rrw * rrh == 16 && palette < 0) palette = o;
                else if (dpsm == 0x14 && pixels < 0)
                {
                    pixels = o;
                    width = rrw;
                    height = rrh;
                }

                o += nloop * 16;
            }
            else
            {
                break;
            }
        }

        if (palette < 0 || palette + 64 > tex.Length) return "It has no 16-colour palette (only EQUIPMNT.LMP's 16-colour textures are read here).";
        if (pixels < 0 || width <= 0 || height <= 0) return "It has no 16-colour pixels.";
        if (pixels + (width * height + 1) / 2 > tex.Length) return "Its pixels run past its end.";
        return null;
    }

    /// <summary>The 16 colours, RGBA as stored (half brightness; alpha is the background's share).</summary>
    public byte[] Palette => Data.AsSpan(PaletteOffset, 64).ToArray();

    /// <summary>Palette index of a pixel.</summary>
    public int IndexAt(int x, int y)
    {
        var i = y * Width + x;
        var b = Data[PixelOffset + i / 2];
        return (i & 1) == 0 ? b & 15 : b >> 4;
    }

    /// <summary>The picture as RGBA, colours at full brightness and opaque (how it shows on the model).</summary>
    public byte[] ToRgba() => ToRgba(Palette);

    private byte[] ToRgba(byte[] palette)
    {
        var rgba = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var c = IndexAt(x, y) * 4;
                var o = (y * Width + x) * 4;
                for (var k = 0; k < 3; k++) rgba[o + k] = (byte)Math.Min(255, palette[c + k] * 2);
                rgba[o + 3] = 255;
            }
        }

        return rgba;
    }

    /// <summary>The texture with another palette (16 × RGBA as stored).</summary>
    public byte[] WithPalette(byte[] palette)
    {
        if (palette.Length != 64) throw new ArgumentException("A palette is 16 colours of 4 bytes.");
        var copy = (byte[])Data.Clone();
        palette.CopyTo(copy, PaletteOffset);
        return copy;
    }

    /// <summary>
    /// The palette recoloured: hue turned by <paramref name="hueDegrees"/>, saturation and brightness multiplied (1 is
    /// as it is); each colour's alpha (the background's share) kept. The same settings give the palette back unchanged.
    /// </summary>
    public byte[] RecolouredPalette(double hueDegrees, double saturation, double brightness)
    {
        var p = Palette;
        for (var i = 0; i < 16; i++)
        {
            var o = 4 * i;
            // in the stored values (the game's colours go up to about 0x9C: brighter than the picture at 0x80)
            var (h, s, v) = ToHsv(p[o] / 255.0, p[o + 1] / 255.0, p[o + 2] / 255.0);
            h = ((h + hueDegrees) % 360 + 360) % 360;
            s = Math.Clamp(s * saturation, 0, 1);
            v = Math.Clamp(v * brightness, 0, 1);
            var (r, g, b) = FromHsv(h, s, v);
            p[o] = Stored(r);
            p[o + 1] = Stored(g);
            p[o + 2] = Stored(b);
        }

        return p;
    }

    /// <summary>The texture recoloured (<see cref="RecolouredPalette"/>).</summary>
    public byte[] Recoloured(double hueDegrees, double saturation, double brightness) =>
        WithPalette(RecolouredPalette(hueDegrees, saturation, brightness));

    /// <summary>The picture as RGBA with a recoloured palette, for previews.</summary>
    public byte[] RecolouredRgba(double hueDegrees, double saturation, double brightness) =>
        ToRgba(RecolouredPalette(hueDegrees, saturation, brightness));

    private static byte Stored(double c) => (byte)Math.Clamp(Math.Round(c * 255), 0, 255);

    private static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        double h = 0;
        if (d > 1e-9)
        {
            if (max == r) h = 60 * ((g - b) / d % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }

        return ((h + 360) % 360, max <= 0 ? 0 : d / max, max);
    }

    private static (double R, double G, double B) FromHsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        return (r + m, g + m, b + m);
    }

    /// <summary>The EQUIPMNT texture a model is drawn with when it can be told from the names: the model's own name with
    /// .tex, or for a set's shop picture (pk…_boot, _glov, _helm) the set's shared accessory texture (pk…_acc.tex).</summary>
    public static string? NameFor(string vifName, Func<string, bool> exists)
    {
        var dot = vifName.LastIndexOf('.');
        var stem = dot < 0 ? vifName : vifName[..dot];
        if (exists(stem + ".tex")) return stem + ".tex";
        foreach (var piece in new[] { "_boot", "_glov", "_helm" })
        {
            if (stem.EndsWith(piece, StringComparison.OrdinalIgnoreCase) && exists(stem[..^piece.Length] + "_acc.tex"))
                return stem[..^piece.Length] + "_acc.tex";
        }

        return null;
    }

    /// <summary>The pixels' share of each palette colour, for showing which colours matter.</summary>
    public int[] ColourUse()
    {
        var use = new int[16];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
            use[IndexAt(x, y)]++;
        return use;
    }

    /// <summary>Distinct sizes, for messages.</summary>
    public override string ToString() => $"{Width}×{Height}, 16 colours";

    internal static IEnumerable<int> Indices() => System.Linq.Enumerable.Range(0, 16);
}
