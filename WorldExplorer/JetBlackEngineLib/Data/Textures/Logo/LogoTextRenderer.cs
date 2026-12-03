using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>
/// The shape of a line of text, drawn by a font at <see cref="Scale"/> times the picture's resolution (the
/// extra resolution gives the letters smooth edges). Made by the app's font rasterizer; this library only reads it.
/// </summary>
public sealed class TextMask
{
    public TextMask(bool[] mask, int width, int height, int scale, float baseline)
    {
        if (mask.Length != width * height) throw new ArgumentException("Mask size doesn't match.", nameof(mask));
        if (scale < 1) throw new ArgumentOutOfRangeException(nameof(scale));
        Mask = mask;
        Width = width;
        Height = height;
        Scale = scale;
        Baseline = baseline;

        int x0 = width, y0 = height, x1 = -1, y1 = -1;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (!mask[(y * width) + x]) continue;
            x0 = Math.Min(x0, x);
            x1 = Math.Max(x1, x);
            y0 = Math.Min(y0, y);
            y1 = Math.Max(y1, y);
        }

        IsEmpty = x1 < 0;
        InkLeft = IsEmpty ? 0 : x0;
        InkRight = IsEmpty ? 0 : x1 + 1;
        InkTop = IsEmpty ? 0 : y0;
        InkBottom = IsEmpty ? 0 : y1 + 1;
    }

    /// <summary>True where the letters are, <see cref="Width"/> x <see cref="Height"/> mask pixels.</summary>
    public bool[] Mask { get; }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Mask pixels per picture pixel.</summary>
    public int Scale { get; }

    /// <summary>The text's baseline, in mask pixels from the top.</summary>
    public float Baseline { get; }

    public bool IsEmpty { get; }
    public int InkLeft { get; }
    public int InkRight { get; }
    public int InkTop { get; }
    public int InkBottom { get; }

    private SignedDistanceField? _sdf;

    /// <summary>The mask's signed distance field (mask pixels), computed once.</summary>
    public SignedDistanceField Sdf => _sdf ??= SignedDistanceField.Compute(Mask, Width, Height);

    /// <summary>The typical stroke width, in picture pixels (four times the mean distance inside the letters).</summary>
    public float StrokeWidth
    {
        get
        {
            double sum = 0;
            var n = 0;
            for (var i = 0; i < Mask.Length; i++)
            {
                if (!Mask[i]) continue;
                sum += Sdf.Distance[i] + 0.5;
                n++;
            }

            return n == 0 ? 0 : (float)(4 * sum / n / Scale);
        }
    }
}

/// <summary>
/// Draws a <see cref="TextMask"/> into a picture in a <see cref="LogoStyle"/>: for every mask pixel, its distance
/// from the letters' edge (made bolder or thinner by <c>bold</c> pixels) and the edge's direction pick the
/// learned colour; the mask pixels of a picture pixel are averaged, the solid letter pixels' brightness is matched
/// to the original letters', and the result is laid over the picture.
/// </summary>
public static class LogoTextRenderer
{
    /// <summary>
    /// Draws <paramref name="text"/> with its mask's top-left at picture pixel (<paramref name="originX"/>,
    /// <paramref name="originY"/>) over <paramref name="target"/> (premultiplied RGBA, 4 floats a pixel).
    /// </summary>
    /// <param name="bold">Pixels added to (or, negative, taken from) every stroke's edge.</param>
    /// <param name="grain">How much of the original's grain to give the faces (0 smooth, 1 as measured).</param>
    /// <param name="styleScale">
    /// The text's size against the original line's: bevels, rims and shadows are this much as wide, so a smaller
    /// subtitle looks like the title made smaller.
    /// </param>
    public static void Draw(float[] target, int width, int height, TextMask text, int originX, int originY,
        LogoStyle style, float bold, float grain, int seed = 1, float styleScale = 1f)
    {
        if (text.IsEmpty) return;
        var s = text.Scale;
        var sdf = text.Sdf;
        var cellsX = text.Width / s;
        var cellsY = text.Height / s;
        var cells = cellsX * cellsY;
        var scale = Math.Clamp(styleScale, 0.2f, 4f);
        var amount = style.Grain * 0.2f * Math.Clamp(grain, 0f, 2f);
        var noise = amount > 0 ? ValueNoise.Field(cellsX, cellsY, seed) : null;
        var inv = 1f / (s * s);

        // Pass 1: each picture pixel's colour from its mask pixels, how much of it is solid letter, and how far in.
        var colour = new float[cells * 4];
        var cover = new float[cells];
        var depth = new float[cells];
        for (var cy = 0; cy < cellsY; cy++)
        for (var cx = 0; cx < cellsX; cx++)
        {
            float sr = 0, sg = 0, sb = 0, sa = 0, sd = 0;
            var inside = 0;
            for (var sy = 0; sy < s; sy++)
            for (var sx = 0; sx < s; sx++)
            {
                var m = (((cy * s) + sy) * text.Width) + (cx * s) + sx;
                var d = (sdf.Distance[m] / s) + bold;
                if (d >= 0) inside++;
                d /= scale;
                sd += Math.Clamp(d, LogoStyle.DMin, LogoStyle.DMax);
                if (d < LogoStyle.DMin) continue;
                style.Lookup(d, sdf.NormalX[m], sdf.NormalY[m], out var r, out var g, out var b, out var a);
                sr += r;
                sg += g;
                sb += b;
                sa += a;
            }

            var c = (cy * cellsX) + cx;
            var k = noise == null ? 1f : Math.Clamp(1f + (amount * noise[c]), 0.5f, 1.6f);
            colour[4 * c] = sr * inv * k;
            colour[(4 * c) + 1] = sg * inv * k;
            colour[(4 * c) + 2] = sb * inv * k;
            colour[(4 * c) + 3] = sa * inv;
            cover[c] = inside * inv;
            depth[c] = sd * inv;
        }

        // Pass 2: the faces (a pixel or more inside the edge) take the original letters' brightness and colour,
        // rank for rank. The edge itself keeps the style's own colour (the red rim, the dark outline).
        var solid = new List<float>();
        for (var c = 0; c < cells; c++)
        {
            if (cover[c] >= 1f && colour[(4 * c) + 3] > 0.5f) solid.Add(Luma(colour, c) / colour[(4 * c) + 3]);
        }

        solid.Sort();
        for (var c = 0; c < cells && solid.Count > 1; c++)
        {
            var a = colour[(4 * c) + 3];
            if (cover[c] <= 0 || a <= 0) continue;
            var face = cover[c] * Smooth(Math.Clamp((depth[c] - 0.75f) / 1.25f, 0f, 1f));
            if (face <= 0) continue;
            var luma = Luma(colour, c) / a;
            var rank = solid.BinarySearch(luma);
            if (rank < 0) rank = ~rank;
            style.Tone(rank / (float)(solid.Count - 1), out _, out var tr, out var tg, out var tb);
            colour[4 * c] += face * ((tr * a) - colour[4 * c]);
            colour[(4 * c) + 1] += face * ((tg * a) - colour[(4 * c) + 1]);
            colour[(4 * c) + 2] += face * ((tb * a) - colour[(4 * c) + 2]);
        }

        // Pass 3: over the picture.
        for (var cy = 0; cy < cellsY; cy++)
        {
            var py = originY + cy;
            if (py < 0 || py >= height) continue;
            for (var cx = 0; cx < cellsX; cx++)
            {
                var px = originX + cx;
                if (px < 0 || px >= width) continue;
                var c = (cy * cellsX) + cx;
                float sr = colour[4 * c], sg = colour[(4 * c) + 1], sb = colour[(4 * c) + 2], sa = colour[(4 * c) + 3];
                if (sa <= 0 && sr <= 0 && sg <= 0 && sb <= 0) continue;
                var o = 4 * ((py * width) + px);
                var keep = 1f - Math.Clamp(sa, 0f, 1f);
                target[o] = Math.Clamp(sr + (keep * target[o]), 0f, 1f);
                target[o + 1] = Math.Clamp(sg + (keep * target[o + 1]), 0f, 1f);
                target[o + 2] = Math.Clamp(sb + (keep * target[o + 2]), 0f, 1f);
                target[o + 3] = Math.Clamp(sa + (keep * target[o + 3]), 0f, 1f);
            }
        }
    }

    private static float Smooth(float t) => t * t * (3 - (2 * t));

    private static float Luma(float[] colour, int c) =>
        LogoStyle.Luma(colour[4 * c], colour[(4 * c) + 1], colour[(4 * c) + 2]);
}

/// <summary>Smooth deterministic noise (three octaves of value noise), scaled to a standard deviation of 1.</summary>
public static class ValueNoise
{
    public static float[] Field(int width, int height, int seed)
    {
        var field = new float[width * height];
        (float Scale, float Weight)[] octaves = { (1f, 0.5f), (2.5f, 0.5f), (6f, 0.3f) };
        for (var o = 0; o < octaves.Length; o++)
        {
            var (scale, weight) = octaves[o];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                field[(y * width) + x] += weight * Sample(x / scale, y / scale, seed + (o * 7919));
            }
        }

        double sum = 0, sum2 = 0;
        foreach (var v in field)
        {
            sum += v;
            sum2 += v * v;
        }

        var n = Math.Max(1, field.Length);
        var mean = sum / n;
        var std = Math.Sqrt(Math.Max(1e-12, (sum2 / n) - (mean * mean)));
        for (var i = 0; i < field.Length; i++) field[i] = (float)((field[i] - mean) / std);
        return field;
    }

    private static float Sample(float x, float y, int seed)
    {
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = Smooth(x - x0);
        var fy = Smooth(y - y0);
        var a = Lerp(Hash(x0, y0, seed), Hash(x0 + 1, y0, seed), fx);
        var b = Lerp(Hash(x0, y0 + 1, seed), Hash(x0 + 1, y0 + 1, seed), fx);
        return Lerp(a, b, fy);
    }

    private static float Smooth(float t) => t * t * (3 - (2 * t));

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    /// <summary>A value in [-1, 1] for a lattice point.</summary>
    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)((x * 374761393) + (y * 668265263) + (seed * 362437));
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return ((h & 0xFFFF) / 32767.5f) - 1f;
        }
    }
}
