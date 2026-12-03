using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>
/// The look of a line of the title (its gold faces, dark bevels, red rim and shadow), learned from the line's own
/// pixels so new words can be drawn the same way.
///
/// <para>Every pixel of the original letters is filed by how far it is from the letter's edge and which way that
/// edge faces. The typical colour of each (distance, direction) bin is the style: a pixel just inside an edge that
/// faces up gets the colour the original letters have just inside their top edges, and so on. The letters are cut
/// like chiselled metal, so this is what makes the bevels: an edge facing the light gets a lit facet, one facing
/// away a dark one. Drawing new letters is then a lookup per pixel (<see cref="LogoTextRenderer"/>), and the
/// result's brightness is matched to the spread of the original's (<see cref="ToneCurve"/>), so the faces are as
/// bright and the bevels as dark as the original's whatever the font.</para>
///
/// <para>Colours are premultiplied RGBA from 0 to 1. On an opaque picture (the language menu's map) the part
/// outside the letters is learned against the picture with the title taken off (<see cref="ExemplarInpainter"/>),
/// as how much it darkens or tints what is behind it.</para>
/// </summary>
public sealed class LogoStyle
{
    public const float DMin = -4f;
    public const float DMax = 12f;
    public const float DStep = 0.5f;
    public const int Angles = 16;
    public static readonly int DistanceBins = (int)((DMax - DMin) / DStep);
    public const int ToneSteps = 64;

    private readonly float[] _table; // [distance bin, angle bin, premultiplied R G B A]

    /// <summary>The typical width of the original strokes, in pixels.</summary>
    public float StrokeWidth { get; }

    /// <summary>How much the brightness of the original faces varies around the style (the grain of the metal).</summary>
    public float Grain { get; }

    /// <summary>
    /// The original letters' colours from darkest to brightest: <c>ToneSteps</c> evenly spaced quantiles of the
    /// solid letter pixels' luma, each with the average colour of the pixels that bright (luma, R, G, B, straight).
    /// The faces of new letters are mapped onto it rank for rank, so they get the original's spread of
    /// brightness and its colour at each brightness (black-brown bevels, bronze, pale highlights).
    /// </summary>
    public float[] ToneRamp { get; }

    private LogoStyle(float[] table, float strokeWidth, float grain, float[] toneRamp)
    {
        _table = table;
        StrokeWidth = strokeWidth;
        Grain = grain;
        ToneRamp = toneRamp;
    }

    /// <summary>
    /// Learns the style of the letters <paramref name="silhouette"/> within <paramref name="region"/>.
    /// </summary>
    /// <param name="frame">The picture, premultiplied RGBA (4 floats a pixel).</param>
    /// <param name="plate">
    /// For an opaque picture: the picture with the title taken off (premultiplied RGBA), against which the
    /// shading outside the letters is measured. Null for a picture with its own transparency (title.tex).
    /// </param>
    public static LogoStyle Learn(float[] frame, float[]? plate, int width, int height, bool[] silhouette, bool[] region)
    {
        var sdf = SignedDistanceField.Compute(silhouette, width, height);
        var bins = DistanceBins;
        var samples = new List<(float L, float R, float G, float B, float A)>[bins * Angles];
        for (var i = 0; i < samples.Length; i++) samples[i] = new List<(float, float, float, float, float)>();
        double insideDistance = 0;
        var insideCount = 0;
        var tones = new List<(float L, float R, float G, float B)>();

        for (var i = 0; i < width * height; i++)
        {
            if (!region[i]) continue;
            var d = sdf.Distance[i];
            if (d < DMin || d >= DMax) continue;

            float pr, pg, pb, pa;
            var o = 4 * i;
            if (plate == null || silhouette[i])
            {
                // Over transparency (title.tex) the pixel is its own premultiplied colour; inside the letters of
                // an opaque picture it is the letter's colour, fully opaque.
                pr = frame[o];
                pg = frame[o + 1];
                pb = frame[o + 2];
                pa = plate == null ? frame[o + 3] : 1f;
            }
            else
            {
                // Outside the letters on an opaque picture: picture = P + (1 - a)·plate. Take a as how much darker
                // than the plate the pixel is, and P as what is left (a tint, or added light such as a red rim).
                var lc = Luma(frame[o], frame[o + 1], frame[o + 2]);
                var lb = Luma(plate[o], plate[o + 1], plate[o + 2]);
                pa = Math.Clamp(1f - (lc / Math.Max(lb, 1f / 255)), 0f, 1f);
                pr = Math.Max(0f, frame[o] - ((1 - pa) * plate[o]));
                pg = Math.Max(0f, frame[o + 1] - ((1 - pa) * plate[o + 1]));
                pb = Math.Max(0f, frame[o + 2] - ((1 - pa) * plate[o + 2]));
            }

            var bin = Math.Clamp((int)((d - DMin) / DStep), 0, bins - 1);
            var slot = (bin * Angles) + AngleBin(sdf.NormalX[i], sdf.NormalY[i]);
            samples[slot].Add((Luma(pr, pg, pb), pr, pg, pb, pa));
            if (silhouette[i])
            {
                insideDistance += d + 0.5;
                insideCount++;
                if (d >= 0.5f && pa >= 0.95f) tones.Add((Luma(pr, pg, pb) / pa, pr / pa, pg / pa, pb / pa));
            }
        }

        var table = BuildTable(samples);
        var strokeWidth = insideCount == 0 ? 8f : (float)(4 * insideDistance / insideCount);
        var toneRamp = Ramp(tones);
        var style = new LogoStyle(table, strokeWidth, 0, toneRamp);
        return new LogoStyle(table, strokeWidth, style.MeasureGrain(frame, width, height, silhouette, region, sdf), toneRamp);
    }

    /// <summary>The premultiplied colour at <paramref name="d"/> pixels inside an edge facing (nx, ny).</summary>
    public void Lookup(float d, float nx, float ny, out float r, out float g, out float b, out float a)
    {
        if (d < DMin)
        {
            r = g = b = a = 0;
            return;
        }

        // Linear between distance bins and between angle bins.
        var t = Math.Clamp(((d - DMin) / DStep) - 0.5f, 0f, DistanceBins - 1f);
        var i0 = (int)t;
        var i1 = Math.Min(i0 + 1, DistanceBins - 1);
        var ft = t - i0;
        var ang = ((MathF.Atan2(ny, nx) + MathF.PI) / (2 * MathF.PI) * Angles) - 0.5f;
        if (ang < 0) ang += Angles;
        var a0 = (int)ang % Angles;
        var a1 = (a0 + 1) % Angles;
        var fa = ang - MathF.Floor(ang);

        r = g = b = a = 0;
        Accumulate(i0, a0, (1 - ft) * (1 - fa), ref r, ref g, ref b, ref a);
        Accumulate(i0, a1, (1 - ft) * fa, ref r, ref g, ref b, ref a);
        Accumulate(i1, a0, ft * (1 - fa), ref r, ref g, ref b, ref a);
        Accumulate(i1, a1, ft * fa, ref r, ref g, ref b, ref a);
    }

    /// <summary>The original's luma and colour at quantile <paramref name="q"/> (0 darkest, 1 brightest).</summary>
    public void Tone(float q, out float luma, out float r, out float g, out float b)
    {
        var t = Math.Clamp(q, 0f, 1f) * (ToneSteps - 1);
        var i = Math.Min((int)t, ToneSteps - 2);
        var f = t - i;
        float At(int k, int c) => ToneRamp[(4 * k) + c];
        luma = At(i, 0) + ((At(i + 1, 0) - At(i, 0)) * f);
        r = At(i, 1) + ((At(i + 1, 1) - At(i, 1)) * f);
        g = At(i, 2) + ((At(i + 1, 2) - At(i, 2)) * f);
        b = At(i, 3) + ((At(i + 1, 3) - At(i, 3)) * f);
    }

    private void Accumulate(int bin, int angle, float w, ref float r, ref float g, ref float b, ref float a)
    {
        var o = 4 * ((bin * Angles) + angle);
        r += w * _table[o];
        g += w * _table[o + 1];
        b += w * _table[o + 2];
        a += w * _table[o + 3];
    }

    private static int AngleBin(float nx, float ny)
    {
        var bin = (int)((MathF.Atan2(ny, nx) + MathF.PI) / (2 * MathF.PI) * Angles);
        return Math.Clamp(bin, 0, Angles - 1);
    }

    internal static float Luma(float r, float g, float b) => (0.299f * r) + (0.587f * g) + (0.114f * b);

    private static float[] Ramp(List<(float L, float R, float G, float B)> values)
    {
        var ramp = new float[ToneSteps * 4];
        if (values.Count == 0)
        {
            for (var i = 0; i < ToneSteps; i++)
            {
                var v = i / (ToneSteps - 1f);
                ramp[4 * i] = ramp[(4 * i) + 1] = ramp[(4 * i) + 2] = ramp[(4 * i) + 3] = v;
            }

            return ramp;
        }

        values.Sort((p, q) => p.L.CompareTo(q.L));
        var n = values.Count;
        var half = Math.Max(1, n / (2 * ToneSteps));
        for (var i = 0; i < ToneSteps; i++)
        {
            var at = (int)Math.Round(i / (ToneSteps - 1.0) * (n - 1));
            int from = Math.Max(0, at - half), to = Math.Min(n - 1, at + half);
            float sr = 0, sg = 0, sb = 0;
            for (var k = from; k <= to; k++)
            {
                sr += values[k].R;
                sg += values[k].G;
                sb += values[k].B;
            }

            var count = to - from + 1;
            ramp[4 * i] = values[at].L;
            ramp[(4 * i) + 1] = sr / count;
            ramp[(4 * i) + 2] = sg / count;
            ramp[(4 * i) + 3] = sb / count;
        }

        return ramp;
    }

    /// <summary>
    /// Each bin's typical colour: the average of the samples around its median brightness. (A plain average
    /// would mix a lit face and a dark bevel that fall in the same bin into a muddy brown.)
    /// </summary>
    private static float[] BuildTable(List<(float L, float R, float G, float B, float A)>[] samples)
    {
        var bins = DistanceBins;
        var mean = new float[bins * Angles * 4];
        var rowHave = new bool[bins];
        var counts = new int[bins];
        var totalInside = 0;
        for (var bin = 0; bin < bins; bin++)
        {
            var row = new List<(float L, float R, float G, float B, float A)>();
            for (var a = 0; a < Angles; a++) row.AddRange(samples[(bin * Angles) + a]);
            counts[bin] = row.Count;
            if (DMin + (bin * DStep) >= 0) totalInside += row.Count;
            if (row.Count == 0) continue;
            rowHave[bin] = true;
            var rowTypical = Typical(row);
            for (var a = 0; a < Angles; a++)
            {
                var s = (bin * Angles) + a;
                // A direction no original pixel (or too few) faced takes the typical colour of its distance.
                var typical = samples[s].Count >= 3 ? Typical(samples[s]) : rowTypical;
                typical.CopyTo(mean, 4 * s);
            }
        }

        // Distances with no samples at all copy their nearest neighbour.
        for (var bin = 1; bin < bins; bin++)
        {
            if (!rowHave[bin] && rowHave[bin - 1])
            {
                Array.Copy(mean, 4 * (bin - 1) * Angles, mean, 4 * bin * Angles, 4 * Angles);
                rowHave[bin] = true;
            }
        }

        for (var bin = bins - 2; bin >= 0; bin--)
        {
            if (!rowHave[bin] && rowHave[bin + 1])
            {
                Array.Copy(mean, 4 * (bin + 1) * Angles, mean, 4 * bin * Angles, 4 * Angles);
                rowHave[bin] = true;
            }
        }

        // A light smoothing around the circle of directions.
        var smooth = new float[mean.Length];
        for (var bin = 0; bin < bins; bin++)
        for (var a = 0; a < Angles; a++)
        for (var c = 0; c < 4; c++)
        {
            float At(int aa) => mean[(4 * ((bin * Angles) + ((aa + Angles) % Angles))) + c];
            smooth[(4 * ((bin * Angles) + a)) + c] = (At(a - 1) + (2 * At(a)) + At(a + 1)) / 4;
        }

        mean = smooth;

        // Deep inside, past where the original strokes had enough pixels, blend to the faces' typical colour: a
        // bolder font than the original then gets plain gold in the middle rather than a few odd pixels.
        var minCount = Math.Max(20, totalInside * 0.02);
        var cap = -1;
        for (var bin = 0; bin < bins; bin++)
        {
            if (DMin + (bin * DStep) >= 0 && counts[bin] >= minCount) cap = bin;
        }

        if (cap >= 0)
        {
            var face = new float[4];
            var faceFrom = Math.Min((int)((2.5f - DMin) / DStep), cap);
            var faceRows = 0;
            for (var bin = faceFrom; bin <= cap; bin++, faceRows++)
            for (var a = 0; a < Angles; a++)
            for (var c = 0; c < 4; c++)
                face[c] += mean[(4 * ((bin * Angles) + a)) + c];

            for (var c = 0; c < 4; c++) face[c] /= Math.Max(1, faceRows * Angles);
            for (var bin = cap + 1; bin < bins; bin++)
            {
                var w = Math.Min(1f, (bin - cap) / 4f);
                for (var a = 0; a < Angles; a++)
                for (var c = 0; c < 4; c++)
                {
                    var o = (4 * ((bin * Angles) + a)) + c;
                    mean[o] = ((1 - w) * mean[(4 * ((cap * Angles) + a)) + c]) + (w * face[c]);
                }
            }
        }

        // Fade to nothing at the outer end, so the shadow has no hard edge.
        for (var bin = 0; bin < 3; bin++)
        {
            var w = bin / 3f;
            for (var k = 0; k < 4 * Angles; k++) mean[(4 * bin * Angles) + k] *= w;
        }

        return mean;
    }

    /// <summary>The average of the samples in the middle fifth of brightness (around the median).</summary>
    private static float[] Typical(List<(float L, float R, float G, float B, float A)> samples)
    {
        var sorted = new List<(float L, float R, float G, float B, float A)>(samples);
        sorted.Sort((p, q) => p.L.CompareTo(q.L));
        var n = sorted.Count;
        var from = (int)(n * 0.4);
        var to = Math.Max(from + 1, (int)Math.Ceiling(n * 0.6));
        var sum = new float[4];
        for (var i = from; i < to; i++)
        {
            sum[0] += sorted[i].R;
            sum[1] += sorted[i].G;
            sum[2] += sorted[i].B;
            sum[3] += sorted[i].A;
        }

        for (var c = 0; c < 4; c++) sum[c] /= to - from;
        return sum;
    }

    /// <summary>The spread of the faces' brightness around the style's own colour (the grain of the gold).</summary>
    private float MeasureGrain(float[] frame, int width, int height, bool[] silhouette, bool[] region, SignedDistanceField sdf)
    {
        double sum = 0, sum2 = 0;
        var n = 0;
        for (var i = 0; i < width * height; i++)
        {
            if (!region[i] || !silhouette[i] || sdf.Distance[i] < 1.5f) continue;
            Lookup(sdf.Distance[i], sdf.NormalX[i], sdf.NormalY[i], out var r, out var g, out var b, out _);
            var o = 4 * i;
            var rel = (Luma(frame[o], frame[o + 1], frame[o + 2]) + 0.02) / (Luma(r, g, b) + 0.02);
            sum += rel;
            sum2 += rel * rel;
            n++;
        }

        if (n < 2) return 0.3f;
        var mean = sum / n;
        return (float)Math.Sqrt(Math.Max(0, (sum2 / n) - (mean * mean)));
    }
}
