using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>
/// The title of the language menu as a layer to put over any other picture: colour (premultiplied, display values)
/// and coverage per pixel, at the size of the frame as seen (woven).
///
/// <para>Best is <see cref="FromTexture"/>: the language menu's title is a copy of the main menu's title.tex, which
/// has the title on transparency as its artists made it (both crescents of the D whole, its inside open, a soft
/// dark edge round every letter).</para>
///
/// <para><see cref="Lift"/> takes it off the map instead, for new words and when title.tex isn't at hand. A letter
/// is its gold and red parts, plus black only where the black is the letter's own shading: closed in by the gold or
/// red, or tight against it. The map behind the title is full of dark ink (a coastline runs behind the crescent),
/// so "everything dark near a letter" would bring scraps of map along; where the D's bowl fades into dark map the
/// lift is rougher than the copy. The soft edge is then put back as title.tex has it rather than measured off the
/// map. The Forgotten Realms plaque (a dark stone plate) is taken whole.</para>
/// </summary>
public sealed class TitleLayer
{
    private TitleLayer(int width, int height, float[] color, float[] alpha)
    {
        Width = width;
        Height = height;
        Color = color;
        Alpha = alpha;
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>
    /// Premultiplied RGB in display values (sRGB, 0 to 1), 3 floats a pixel: the title is laid over a picture the
    /// way the PS2 blends it, colour + (1 − alpha) × picture, on display values.
    /// </summary>
    public float[] Color { get; }

    /// <summary>Coverage, 0 to 1.</summary>
    public float[] Alpha { get; }

    /// <summary>
    /// Lifts the title from <paramref name="composed"/> (the picture as <see cref="LogoTextEditor.Compose"/> gives
    /// it: premultiplied sRGB RGBA, woven) against <paramref name="plate"/> (the same with every line taken off).
    /// </summary>
    public static TitleLayer Lift(float[] composed, float[] plate, int w, int h, LogoPreset preset)
    {
        var n = w * h;
        var lum = new float[n];
        var colourful = new bool[n];
        var changed = new bool[n];
        for (var i = 0; i < n; i++)
        {
            float r = composed[4 * i] * 255, g = composed[(4 * i) + 1] * 255, b = composed[(4 * i) + 2] * 255;
            lum[i] = (0.299f * r) + (0.587f * g) + (0.114f * b);
            var sat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            colourful[i] = lum[i] > 60 || sat > 36 || r - g > 16;
            var d = 0f;
            for (var c = 0; c < 3; c++) d = Math.Max(d, Math.Abs(composed[(4 * i) + c] - plate[(4 * i) + c]));
            changed[i] = d > 4f / 255;
        }

        var score = new bool[n];
        for (var i = 0; i < n; i++) score[i] = colourful[i] || lum[i] < 14;

        // The plaque is never taken off the plate: find it in its own place.
        var plaqueBox = Mask(w, h, preset.NoSource, 2);
        var plaque = new bool[n];
        for (var i = 0; i < n; i++) plaque[i] = score[i] && plaqueBox[i];
        plaque = Morph.Close(plaque, w, h, Morph.Diamond(3));
        Morph.FillHoles(plaque, w, h);
        for (var i = 0; i < n; i++) plaque[i] &= plaqueBox[i];
        plaque = Morph.Dilate(plaque, w, h, Morph.Diamond(2));

        // First the title as it differs from the plate (soft edges, map scraps and all)...
        var marks = new List<Polygon>(preset.BaldursGateMarks);
        marks.AddRange(preset.DarkAllianceMarks);
        var markBox = Mask(w, h, marks, 0);
        var first = new bool[n];
        for (var i = 0; i < n; i++) first[i] = (score[i] && changed[i]) || (plaque[i] && score[i]);
        first = Morph.Close(first, w, h, Morph.Diamond(1));
        Morph.RemoveSmall(first, w, h, 60);
        for (var i = 0; i < n; i++) first[i] |= score[i] && changed[i] && markBox[i];

        // ...then, inside it, the letters' gold and red, and only their own black.
        var near = Morph.Dilate(first, w, h, Morph.Diamond(1));
        var core = new bool[n];
        for (var i = 0; i < n; i++) core[i] = colourful[i] && near[i];
        Morph.RemoveSmall(core, w, h, 12);
        var touching8 = Morph.Dilate(core, w, h, Morph.Square(1));
        var touching4 = Morph.Dilate(core, w, h, Morph.Diamond(1));
        var inside = Morph.Close(core, w, h, Morph.Disk(5));
        var snug = Morph.Close(core, w, h, Morph.Disk(3));
        var shape = new bool[n];
        for (var i = 0; i < n; i++)
        {
            if (!near[i]) continue;
            shape[i] = core[i]
                       || (lum[i] < 9 && (inside[i] || touching8[i]))
                       || (lum[i] < 14 && touching4[i])
                       || (lum[i] < 24 && snug[i]);
        }

        LogoTextEditor.FillSmallHoles(shape, w, h, 41);
        shape = Morph.Open(shape, w, h, Morph.Disk(1));
        for (var i = 0; i < n; i++) shape[i] |= core[i];

        // The plaque and the ™ signs keep the first shape.
        var keepFirst = Mask(w, h, preset.NoSource, 6);
        var markKeep = Mask(w, h, marks, 2);
        for (var i = 0; i < n; i++)
        {
            if (keepFirst[i] || markKeep[i]) shape[i] = first[i];
        }

        // Coverage: the shape, and round it the soft dark-brown edge the main menu's title has (title.tex: about 64 %
        // a pixel out, 22 % at two, 10 % at three, gone by five; reaching a little further below than above).
        var s = new float[n];
        for (var i = 0; i < n; i++) s[i] = shape[i] ? 1 : 0;
        var edge = Blur.Gaussian(s, w, h, 1, 0.94f, 0.94f);
        var low = Blur.Gaussian(s, w, h, 1, 1.21f, 1.21f);
        var color = new float[n * 3];
        var alpha = new float[n];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w) + x;
            if (shape[i])
            {
                alpha[i] = 1;
                var a = Math.Max(composed[(4 * i) + 3], 1e-6f);
                for (var c = 0; c < 3; c++) color[(3 * i) + c] = Math.Clamp(composed[(4 * i) + c] / a, 0, 1);
                continue;
            }

            var below = Sample(low, w, h, x, y - 1.45f);
            var halo = Math.Min(0.95f, Math.Max(2.26f * edge[i], below));
            alpha[i] = halo;
            for (var c = 0; c < 3; c++) color[(3 * i) + c] = HaloColour[c] * halo;
        }

        return new TitleLayer(w, h, color, alpha);
    }

    /// <summary>The colour of the soft edge round the main menu's title (display values).</summary>
    private static readonly float[] HaloColour = { 44 / 255f, 35 / 255f, 18 / 255f };

    /// <summary>
    /// The title copied from another texture (<paramref name="titleTex"/>, a PSMT8 texture with transparency) as
    /// <paramref name="copy"/> places it, sampled bilinearly. Its alpha is taken as the PS2 blends it (0x80 opaque).
    /// </summary>
    public static TitleLayer FromTexture(byte[] titleTex, int w, int h, TitleCopy copy)
    {
        var tex = Psmt8Texture.Read(titleTex);
        int tw = tex.Width, th = tex.Height;
        var bgra = tex.ToBgra(); // alpha doubled (0x7F shown as 254): the PS2's share is bgra / 256
        var src = new float[tw * th * 4];
        for (var i = 0; i < tw * th; i++)
        {
            var a = bgra[(4 * i) + 3] / 256f;
            src[4 * i] = bgra[(4 * i) + 2] / 255f * a;
            src[(4 * i) + 1] = bgra[(4 * i) + 1] / 255f * a;
            src[(4 * i) + 2] = bgra[4 * i] / 255f * a;
            src[(4 * i) + 3] = a;
        }

        var color = new float[w * h * 3];
        var alpha = new float[w * h];
        for (var y = 0; y < h; y++)
        {
            var ty = (y - copy.Y) / copy.ScaleY;
            var y0 = (int)MathF.Floor(ty);
            var fy = ty - y0;
            for (var x = 0; x < w; x++)
            {
                var tx = x - copy.X;
                var x0 = (int)MathF.Floor(tx);
                var fx = tx - x0;
                var i = (y * w) + x;
                for (var k = 0; k < 4; k++)
                {
                    int sx = x0 + (k & 1), sy = y0 + (k >> 1);
                    if (sx < 0 || sy < 0 || sx >= tw || sy >= th) continue;
                    var weight = ((k & 1) == 1 ? fx : 1 - fx) * ((k >> 1) == 1 ? fy : 1 - fy);
                    if (weight <= 0) continue;
                    var j = 4 * ((sy * tw) + sx);
                    for (var c = 0; c < 3; c++) color[(3 * i) + c] += src[j + c] * weight;
                    alpha[i] += src[j + 3] * weight;
                }
            }
        }

        return new TitleLayer(w, h, color, alpha);
    }

    /// <summary><paramref name="lifted"/> where <paramref name="useLifted"/> is set, <paramref name="copy"/> elsewhere.</summary>
    public static TitleLayer Combine(TitleLayer copy, TitleLayer lifted, bool[] useLifted)
    {
        var color = (float[])copy.Color.Clone();
        var alpha = (float[])copy.Alpha.Clone();
        for (var i = 0; i < alpha.Length; i++)
        {
            if (!useLifted[i]) continue;
            alpha[i] = lifted.Alpha[i];
            for (var c = 0; c < 3; c++) color[(3 * i) + c] = lifted.Color[(3 * i) + c];
        }

        return new TitleLayer(copy.Width, copy.Height, color, alpha);
    }

    /// <summary>Linear between rows (x is whole), 0 outside.</summary>
    private static float Sample(float[] data, int w, int h, int x, float y)
    {
        var y0 = (int)MathF.Floor(y);
        var f = y - y0;
        var a = y0 >= 0 && y0 < h ? data[(y0 * w) + x] : 0;
        var b = y0 + 1 >= 0 && y0 + 1 < h ? data[((y0 + 1) * w) + x] : 0;
        return (a * (1 - f)) + (b * f);
    }

    private static bool[] Mask(int w, int h, IEnumerable<Polygon> polygons, int grow)
    {
        var mask = new bool[w * h];
        foreach (var p in polygons)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var (px, py) in p.Points)
            {
                x0 = Math.Min(x0, px);
                y0 = Math.Min(y0, py);
                x1 = Math.Max(x1, px);
                y1 = Math.Max(y1, py);
            }

            for (var y = Math.Max(0, (int)y0 - grow); y < Math.Min(h, (int)Math.Ceiling(y1) + grow); y++)
            for (var x = Math.Max(0, (int)x0 - grow); x < Math.Min(w, (int)Math.Ceiling(x1) + grow); x++)
                mask[(y * w) + x] = true;
        }

        return mask;
    }
}

/// <summary>sRGB ↔ linear light.</summary>
public static class Srgb
{
    public static float ToLinear(float v) =>
        v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);

    public static float FromLinear(float v)
    {
        if (v <= 0) return 0;
        return v <= 0.0031308f ? v * 12.92f : (1.055f * MathF.Pow(v, 1 / 2.4f)) - 0.055f;
    }
}

/// <summary>Separable Gaussian blur of float pictures (edges held).</summary>
public static class Blur
{
    public static float[] Gaussian(float[] data, int w, int h, int channels, float sigmaX, float sigmaY)
    {
        var tmp = Pass(data, w, h, channels, sigmaX, true);
        return Pass(tmp, w, h, channels, sigmaY, false);
    }

    private static float[] Pass(float[] src, int w, int h, int ch, float sigma, bool horizontal)
    {
        if (sigma <= 0) return (float[])src.Clone();
        var r = Math.Max(1, (int)Math.Ceiling(sigma * 4));
        var k = new float[(2 * r) + 1];
        var sum = 0f;
        for (var i = -r; i <= r; i++) sum += k[i + r] = MathF.Exp(-(i * i) / (2 * sigma * sigma));
        for (var i = 0; i < k.Length; i++) k[i] /= sum;
        var dst = new float[src.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        for (var c = 0; c < ch; c++)
        {
            var acc = 0f;
            for (var i = -r; i <= r; i++)
            {
                int sx = x, sy = y;
                if (horizontal) sx = Math.Clamp(x + i, 0, w - 1);
                else sy = Math.Clamp(y + i, 0, h - 1);
                acc += src[(((sy * w) + sx) * ch) + c] * k[i + r];
            }

            dst[(((y * w) + x) * ch) + c] = acc;
        }

        return dst;
    }
}

/// <summary>Binary morphology on masks, with small structuring elements given as offsets.</summary>
internal static class Morph
{
    public static (int X, int Y)[] Disk(int r)
    {
        var list = new List<(int, int)>();
        for (var y = -r; y <= r; y++)
        for (var x = -r; x <= r; x++)
            if ((x * x) + (y * y) <= (r * r) + 0.5)
                list.Add((x, y));
        return list.ToArray();
    }

    /// <summary>|x| + |y| ≤ r (repeated 4-neighbour growth).</summary>
    public static (int X, int Y)[] Diamond(int r)
    {
        var list = new List<(int, int)>();
        for (var y = -r; y <= r; y++)
        for (var x = -r; x <= r; x++)
            if (Math.Abs(x) + Math.Abs(y) <= r)
                list.Add((x, y));
        return list.ToArray();
    }

    public static (int X, int Y)[] Square(int r)
    {
        var list = new List<(int, int)>();
        for (var y = -r; y <= r; y++)
        for (var x = -r; x <= r; x++)
            list.Add((x, y));
        return list.ToArray();
    }

    public static bool[] Dilate(bool[] m, int w, int h, (int X, int Y)[] se)
    {
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            if (!m[(y * w) + x]) continue;
            foreach (var (dx, dy) in se)
            {
                int px = x + dx, py = y + dy;
                if ((uint)px < (uint)w && (uint)py < (uint)h) o[(py * w) + px] = true;
            }
        }

        return o;
    }

    public static bool[] Erode(bool[] m, int w, int h, (int X, int Y)[] se)
    {
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var all = true;
            foreach (var (dx, dy) in se)
            {
                int px = x + dx, py = y + dy;
                if ((uint)px >= (uint)w || (uint)py >= (uint)h || !m[(py * w) + px])
                {
                    all = false;
                    break;
                }
            }

            o[(y * w) + x] = all;
        }

        return o;
    }

    public static bool[] Close(bool[] m, int w, int h, (int X, int Y)[] se) => Erode(Dilate(m, w, h, se), w, h, se);

    public static bool[] Open(bool[] m, int w, int h, (int X, int Y)[] se) => Dilate(Erode(m, w, h, se), w, h, se);

    /// <summary>Sets every unset pixel not 4-connected to the picture's edge.</summary>
    public static void FillHoles(bool[] m, int w, int h)
    {
        var outside = new bool[m.Length];
        var stack = new Stack<int>();
        void Seed(int i)
        {
            if (m[i] || outside[i]) return;
            outside[i] = true;
            stack.Push(i);
        }

        for (var x = 0; x < w; x++)
        {
            Seed(x);
            Seed(((h - 1) * w) + x);
        }

        for (var y = 0; y < h; y++)
        {
            Seed(y * w);
            Seed((y * w) + w - 1);
        }

        while (stack.Count > 0)
        {
            var p = stack.Pop();
            int x = p % w, y = p / w;
            if (x > 0) Seed(p - 1);
            if (x < w - 1) Seed(p + 1);
            if (y > 0) Seed(p - w);
            if (y < h - 1) Seed(p + w);
        }

        for (var i = 0; i < m.Length; i++) m[i] |= !outside[i];
    }

    /// <summary>Clears 8-connected groups smaller than <paramref name="minSize"/>.</summary>
    public static void RemoveSmall(bool[] m, int w, int h, int minSize) => LogoTextEditor.RemoveSpecks(m, w, h, minSize);
}
