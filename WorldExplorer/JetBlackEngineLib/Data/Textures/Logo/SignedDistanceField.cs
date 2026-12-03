using System;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>
/// The exact Euclidean signed distance of every pixel to the edge of a shape (positive inside, negative outside,
/// the edge itself at about ±0.5), and the direction it faces: a unit vector pointing from the nearest edge into
/// the shape. Computed with the Felzenszwalb–Huttenlocher distance transform, keeping each pixel's nearest pixel
/// on the other side of the edge.
/// </summary>
public sealed class SignedDistanceField
{
    /// <summary>Returned for a pixel with nothing on the other side of the edge (the whole picture in or out).</summary>
    public const float Far = 1e6f;

    public int Width { get; }
    public int Height { get; }

    /// <summary>Distance in pixels: positive inside the shape, negative outside.</summary>
    public float[] Distance { get; }

    /// <summary>X of the unit vector pointing from the nearest edge into the shape.</summary>
    public float[] NormalX { get; }

    /// <summary>Y of the unit vector pointing from the nearest edge into the shape (down is +Y).</summary>
    public float[] NormalY { get; }

    private SignedDistanceField(int width, int height)
    {
        Width = width;
        Height = height;
        Distance = new float[width * height];
        NormalX = new float[width * height];
        NormalY = new float[width * height];
    }

    public static SignedDistanceField Compute(bool[] inside, int width, int height)
    {
        if (inside.Length != width * height) throw new ArgumentException("Mask size doesn't match.", nameof(inside));

        // Inside pixels: nearest outside pixel. Outside pixels: nearest inside pixel.
        Nearest(inside, width, height, false, out var dIn, out var fxIn, out var fyIn);
        Nearest(inside, width, height, true, out var dOut, out var fxOut, out var fyOut);

        var sdf = new SignedDistanceField(width, height);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var i = (y * width) + x;
            double d2;
            int nx, ny;
            if (inside[i])
            {
                d2 = dIn[i];
                nx = x - fxIn[i];
                ny = y - fyIn[i];
            }
            else
            {
                d2 = dOut[i];
                nx = fxOut[i] - x;
                ny = fyOut[i] - y;
            }

            if (double.IsPositiveInfinity(d2))
            {
                sdf.Distance[i] = inside[i] ? Far : -Far;
                continue;
            }

            var d = (float)(Math.Sqrt(d2) - 0.5);
            sdf.Distance[i] = inside[i] ? d : -d;
            var len = MathF.Sqrt((nx * nx) + (ny * ny));
            if (len > 0)
            {
                sdf.NormalX[i] = nx / len;
                sdf.NormalY[i] = ny / len;
            }
        }

        return sdf;
    }

    /// <summary>
    /// For every pixel, the squared distance to the nearest pixel whose mask value is <paramref name="feature"/>
    /// and that pixel's coordinates (infinity where there is none).
    /// </summary>
    private static void Nearest(bool[] mask, int w, int h, bool feature, out double[] d2, out int[] fx, out int[] fy)
    {
        // Pass 1, columns: the nearest feature row in each pixel's own column.
        var colD2 = new double[w * h];
        var colRow = new int[w * h];
        for (var x = 0; x < w; x++)
        {
            var last = -1;
            for (var y = 0; y < h; y++)
            {
                if (mask[(y * w) + x] == feature) last = y;
                colRow[(y * w) + x] = last;
            }

            last = -1;
            for (var y = h - 1; y >= 0; y--)
            {
                var i = (y * w) + x;
                if (mask[i] == feature) last = y;
                var above = colRow[i];
                var best = above;
                if (last >= 0 && (above < 0 || last - y < y - above)) best = last;
                colRow[i] = best;
                colD2[i] = best < 0 ? double.PositiveInfinity : (double)(y - best) * (y - best);
            }
        }

        // Pass 2, rows: lower envelope of the parabolas (x - q)² + colD2[q].
        d2 = new double[w * h];
        fx = new int[w * h];
        fy = new int[w * h];
        var v = new int[w];
        var z = new double[w + 1];
        for (var y = 0; y < h; y++)
        {
            var row = y * w;
            var k = -1;
            for (var q = 0; q < w; q++)
            {
                var fq = colD2[row + q];
                if (double.IsPositiveInfinity(fq)) continue;
                if (k < 0)
                {
                    k = 0;
                    v[0] = q;
                    z[0] = double.NegativeInfinity;
                    z[1] = double.PositiveInfinity;
                    continue;
                }

                double s;
                while (true)
                {
                    var p = v[k];
                    s = ((fq + ((double)q * q)) - (colD2[row + p] + ((double)p * p))) / (2.0 * (q - p));
                    if (s > z[k]) break;
                    k--;
                    if (k < 0) break;
                }

                if (k < 0)
                {
                    k = 0;
                    v[0] = q;
                    z[0] = double.NegativeInfinity;
                    z[1] = double.PositiveInfinity;
                    continue;
                }

                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = double.PositiveInfinity;
            }

            if (k < 0)
            {
                for (var x = 0; x < w; x++) d2[row + x] = double.PositiveInfinity;
                continue;
            }

            var j = 0;
            for (var x = 0; x < w; x++)
            {
                while (z[j + 1] < x) j++;
                var q = v[j];
                d2[row + x] = ((double)(x - q) * (x - q)) + colD2[row + q];
                fx[row + x] = q;
                fy[row + x] = colRow[row + q];
            }
        }
    }
}
