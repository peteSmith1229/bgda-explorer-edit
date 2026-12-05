using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Textures;

/// <summary>A picture in 256 colours: one palette index per pixel and the palette (R, G, B, A).</summary>
public sealed class QuantisedPicture
{
    public QuantisedPicture(int width, int height, byte[] indices, byte[] palette)
    {
        Width = width;
        Height = height;
        Indices = indices;
        Palette = palette;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Indices { get; }

    /// <summary>256 x (R, G, B, A), the alpha as it is stored on the PS2 (0x7F: opaque).</summary>
    public byte[] Palette { get; }

    /// <summary>The picture as it will be seen, BGRA.</summary>
    public byte[] ToBgra()
    {
        var bgra = new byte[Indices.Length * 4];
        for (var i = 0; i < Indices.Length; i++)
        {
            var p = Indices[i] * 4;
            bgra[4 * i] = Palette[p + 2];
            bgra[(4 * i) + 1] = Palette[p + 1];
            bgra[(4 * i) + 2] = Palette[p];
            bgra[(4 * i) + 3] = 255;
        }

        return bgra;
    }
}

/// <summary>
/// Makes a new 256-colour palette for an opaque picture, and dithers the picture into it.
///
/// <para>The palette: median cut on a colour histogram, then a few rounds of k-means; pixels can be given more weight
/// (the title, small bright things) so they get colours of their own. The dither: each pixel is a mix of its
/// nearest palette colour and the next one on the far side of it, chosen by a blue-noise threshold. With
/// <c>linePairs</c> the threshold is the same on both lines of each pair: an interlaced picture is shown one field
/// at a time, and a dither that differed between the fields would shimmer.</para>
/// </summary>
public static class PaletteQuantizer
{
    private const int Bits = 6;
    private const int Levels = 1 << Bits;

    public static QuantisedPicture Quantise(byte[] bgra, int width, int height, float[]? weights, bool linePairs, byte alpha = 0x7F)
    {
        var n = width * height;
        if (bgra.Length != n * 4) throw new ArgumentException("Size doesn't match the pixels.", nameof(bgra));
        var palette = MakePalette(bgra, n, weights);
        var noise = BlueNoise.Matrix;

        var indices = new byte[n];
        var cache = new Dictionary<int, (byte A, byte B, float Q)>();
        for (var y = 0; y < height; y++)
        {
            var ty = (linePairs ? y / 2 : y) % BlueNoise.Size;
            for (var x = 0; x < width; x++)
            {
                var i = (y * width) + x;
                int r = bgra[(4 * i) + 2], g = bgra[(4 * i) + 1], b = bgra[4 * i];
                var key = (r << 16) | (g << 8) | b;
                if (!cache.TryGetValue(key, out var pick))
                {
                    pick = Pair(palette, r, g, b);
                    cache[key] = pick;
                }

                var threshold = (noise[(ty * BlueNoise.Size) + (x % BlueNoise.Size)] * 0.98f) + 0.01f;
                indices[i] = pick.Q > threshold ? pick.B : pick.A;
            }
        }

        var pal = new byte[256 * 4];
        for (var k = 0; k < 256; k++)
        {
            pal[4 * k] = (byte)Math.Clamp((int)MathF.Round(palette[k].R), 0, 255);
            pal[(4 * k) + 1] = (byte)Math.Clamp((int)MathF.Round(palette[k].G), 0, 255);
            pal[(4 * k) + 2] = (byte)Math.Clamp((int)MathF.Round(palette[k].B), 0, 255);
            pal[(4 * k) + 3] = alpha;
        }

        return new QuantisedPicture(width, height, indices, pal);
    }

    /// <summary>The nearest colour, the nearest on the far side of the pixel from it, and how far towards the second.</summary>
    private static (byte A, byte B, float Q) Pair((float R, float G, float B)[] pal, int r, int g, int b)
    {
        var a = Nearest(pal, r, g, b);
        var (ar, ag, ab) = pal[a];
        float dr = r - ar, dg = g - ag, db = b - ab;
        var tr = Math.Clamp(r + dr + (MathF.Sign(dr) * 0.01f), 0, 255);
        var tg = Math.Clamp(g + dg + (MathF.Sign(dg) * 0.01f), 0, 255);
        var tb = Math.Clamp(b + db + (MathF.Sign(db) * 0.01f), 0, 255);
        var c = Nearest(pal, tr, tg, tb);
        var (cr, cg, cb) = pal[c];
        float er = cr - ar, eg = cg - ag, eb = cb - ab;
        var den = (er * er) + (eg * eg) + (eb * eb);
        var q = den > 0 ? ((dr * er) + (dg * eg) + (db * eb)) / den : 0;
        return ((byte)a, (byte)c, Math.Clamp(q, 0, 1));
    }

    private static int Nearest((float R, float G, float B)[] pal, float r, float g, float b)
    {
        var best = 0;
        var bestD = float.MaxValue;
        for (var k = 0; k < pal.Length; k++)
        {
            float dr = pal[k].R - r, dg = pal[k].G - g, db = pal[k].B - b;
            var d = (dr * dr) + (dg * dg) + (db * db);
            if (d < bestD)
            {
                bestD = d;
                best = k;
            }
        }

        return best;
    }

    private sealed class Bin
    {
        public int Key;
        public double W, R, G, B;
        public float Mr => (float)(R / W);
        public float Mg => (float)(G / W);
        public float Mb => (float)(B / W);
    }

    private static (float R, float G, float B)[] MakePalette(byte[] bgra, int n, float[]? weights)
    {
        var map = new Dictionary<int, Bin>();
        for (var i = 0; i < n; i++)
        {
            int r = bgra[(4 * i) + 2], g = bgra[(4 * i) + 1], b = bgra[4 * i];
            var key = ((r >> (8 - Bits)) << (2 * Bits)) | ((g >> (8 - Bits)) << Bits) | (b >> (8 - Bits));
            if (!map.TryGetValue(key, out var bin)) map[key] = bin = new Bin { Key = key };
            var wgt = weights?[i] ?? 1f;
            bin.W += wgt;
            bin.R += r * wgt;
            bin.G += g * wgt;
            bin.B += b * wgt;
        }

        var bins = map.Values.Where(v => v.W > 0).ToList();
        var palette = new List<(float R, float G, float B)>();
        if (bins.Count <= 256)
        {
            palette.AddRange(bins.Select(v => (v.Mr, v.Mg, v.Mb)));
        }
        else
        {
            // Median cut: split the heaviest box that can be split, along its longest side, at the weighted median.
            var boxes = new List<List<Bin>> { bins };
            var boxWeights = new List<double> { bins.Sum(v => v.W) };
            while (boxes.Count < 256)
            {
                var pick = -1;
                var pickW = -1.0;
                for (var k = 0; k < boxes.Count; k++)
                {
                    if (boxes[k].Count < 2 || boxWeights[k] <= pickW) continue;
                    pickW = boxWeights[k];
                    pick = k;
                }

                if (pick < 0) break;
                var box = boxes[pick];
                var spanR = box.Max(v => v.Mr) - box.Min(v => v.Mr);
                var spanG = box.Max(v => v.Mg) - box.Min(v => v.Mg);
                var spanB = box.Max(v => v.Mb) - box.Min(v => v.Mb);
                Func<Bin, float> axis = spanG >= spanR && spanG >= spanB ? v => v.Mg : spanR >= spanB ? v => v.Mr : v => v.Mb;
                box.Sort((p, q) => axis(p).CompareTo(axis(q)));
                var half = pickW / 2;
                var acc = 0.0;
                var cut = 1;
                for (var k = 0; k < box.Count - 1; k++)
                {
                    acc += box[k].W;
                    cut = k + 1;
                    if (acc >= half) break;
                }

                boxes[pick] = box.GetRange(0, cut);
                boxes.Add(box.GetRange(cut, box.Count - cut));
                boxWeights[pick] = acc;
                boxWeights.Add(pickW - acc);
            }

            foreach (var box in boxes)
            {
                double w = 0, r = 0, g = 0, b = 0;
                foreach (var v in box)
                {
                    w += v.W;
                    r += v.R;
                    g += v.G;
                    b += v.B;
                }

                palette.Add(((float)(r / w), (float)(g / w), (float)(b / w)));
            }

            // A few rounds of k-means on the bins.
            var pal = palette.ToArray();
            for (var round = 0; round < 4; round++)
            {
                var sums = new double[pal.Length, 4];
                foreach (var v in bins)
                {
                    var k = Nearest(pal, v.Mr, v.Mg, v.Mb);
                    sums[k, 0] += v.W;
                    sums[k, 1] += v.R;
                    sums[k, 2] += v.G;
                    sums[k, 3] += v.B;
                }

                for (var k = 0; k < pal.Length; k++)
                {
                    if (sums[k, 0] > 0) pal[k] = ((float)(sums[k, 1] / sums[k, 0]), (float)(sums[k, 2] / sums[k, 0]), (float)(sums[k, 3] / sums[k, 0]));
                }
            }

            palette = pal.ToList();
        }

        while (palette.Count < 256) palette.Add(palette.Count > 0 ? palette[^1] : (0f, 0f, 0f));
        return palette.ToArray();
    }

    /// <summary>A 64 x 64 tile of thresholds spread evenly with no clumps (high-passed white noise, ranked).</summary>
    private static class BlueNoise
    {
        public const int Size = 64;
        public static readonly float[] Matrix = Make();

        private static float[] Make()
        {
            var rng = new Random(3);
            var v = new float[Size * Size];
            for (var i = 0; i < v.Length; i++) v[i] = (float)rng.NextDouble();
            for (var round = 0; round < 4; round++)
            {
                var low = WrapBlur(v, 1.5f);
                for (var i = 0; i < v.Length; i++) v[i] -= low[i];
                var order = Enumerable.Range(0, v.Length).OrderBy(i => v[i]).ToArray();
                for (var rank = 0; rank < order.Length; rank++) v[order[rank]] = (float)rank / v.Length;
            }

            return v;
        }

        private static float[] WrapBlur(float[] src, float sigma)
        {
            var r = (int)Math.Ceiling(sigma * 4);
            var k = new float[(2 * r) + 1];
            var sum = 0f;
            for (var i = -r; i <= r; i++) sum += k[i + r] = MathF.Exp(-(i * i) / (2 * sigma * sigma));
            for (var i = 0; i < k.Length; i++) k[i] /= sum;
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var acc = 0f;
                for (var i = -r; i <= r; i++) acc += src[(y * Size) + ((x + i + Size) % Size)] * k[i + r];
                tmp[(y * Size) + x] = acc;
            }

            for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var acc = 0f;
                for (var i = -r; i <= r; i++) acc += tmp[(((y + i + Size) % Size) * Size) + x] * k[i + r];
                dst[(y * Size) + x] = acc;
            }

            return dst;
        }
    }
}
