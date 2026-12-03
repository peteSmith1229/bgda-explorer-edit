using System;
using System.Threading;
using System.Threading.Tasks;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>
/// Paints over a region of a picture with pieces of the picture around it (exemplar-based inpainting, after
/// Criminisi, Pérez and Toyama 2004). The edge of the hole is filled one patch at a time, most confident and
/// most structured places first, each from the best-matching patch nearby, so lines and texture carry on
/// through the hole. Used to take a line of the title off the map behind it.
/// </summary>
public static class ExemplarInpainter
{
    /// <summary>
    /// Fills the pixels of <paramref name="hole"/> in <paramref name="rgb"/> (3 floats a pixel, changed in
    /// place) from the pixels outside it.
    /// </summary>
    /// <param name="patchRadius">Patches are (2r+1)².</param>
    /// <param name="searchRadius">How far from a patch its source is looked for (grows if nothing is found).</param>
    /// <param name="avoid">Pixels never copied from (other parts of a logo, such as the Forgotten Realms plaque).</param>
    public static void Fill(float[] rgb, int width, int height, bool[] hole, int patchRadius = 4, int searchRadius = 36,
        IProgress<double>? progress = null, CancellationToken cancel = default, bool[]? avoid = null)
    {
        if (rgb.Length != width * height * 3) throw new ArgumentException("Picture size doesn't match.", nameof(rgb));
        if (hole.Length != width * height) throw new ArgumentException("Hole size doesn't match.", nameof(hole));

        var r = patchRadius;
        var n = width * height;
        var toFill = (bool[])hole.Clone();
        var remaining = 0;
        foreach (var b in toFill) if (b) remaining++;
        if (remaining == 0) return;
        var total = remaining;

        var confidence = new float[n];
        var gray = new float[n];
        for (var i = 0; i < n; i++)
        {
            confidence[i] = toFill[i] ? 0 : 1;
            gray[i] = Luma(rgb, i);
        }

        // A source patch lies wholly in the picture and wholly outside the original hole (and what to avoid).
        var notSource = hole;
        if (avoid != null)
        {
            if (avoid.Length != hole.Length) throw new ArgumentException("Avoid size doesn't match.", nameof(avoid));
            notSource = new bool[hole.Length];
            for (var i = 0; i < hole.Length; i++) notSource[i] = hole[i] || avoid[i];
        }

        var sourceOk = SourceCentres(notSource, width, height, r);

        var isFront = new bool[n];
        var priority = new float[n];
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (!toFill[(y * width) + x]) continue;
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }

        UpdateFront(minX, minY, maxX, maxY);

        while (remaining > 0)
        {
            cancel.ThrowIfCancellationRequested();

            // The front pixel with the highest priority (first in scan order on ties).
            var best = -1;
            var bestPriority = float.NegativeInfinity;
            for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
            {
                var i = (y * width) + x;
                if (isFront[i] && priority[i] > bestPriority)
                {
                    bestPriority = priority[i];
                    best = i;
                }
            }

            if (best < 0) break; // can't happen while pixels remain, but never loop forever

            int px = best % width, py = best / width;
            var source = FindSource(px, py);
            if (source < 0)
            {
                // Nothing usable anywhere: fall back to the average of the known neighbours.
                CopyAverage(px, py);
            }
            else
            {
                CopyPatch(px, py, source % width, source / width, ConfidenceTerm(px, py));
            }

            UpdateFront(Math.Max(minX, px - (2 * r) - 1), Math.Max(minY, py - (2 * r) - 1),
                Math.Min(maxX, px + (2 * r) + 1), Math.Min(maxY, py + (2 * r) + 1));
            progress?.Report(1.0 - ((double)remaining / total));
        }

        return;

        void UpdateFront(int x0, int y0, int x1, int y1)
        {
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                var i = (y * width) + x;
                var front = toFill[i] &&
                            ((x > 0 && !toFill[i - 1]) || (x < width - 1 && !toFill[i + 1]) ||
                             (y > 0 && !toFill[i - width]) || (y < height - 1 && !toFill[i + width]));
                isFront[i] = front;
                if (front) priority[i] = ConfidenceTerm(x, y) * (DataTerm(x, y) + 0.02f);
            }
        }

        float ConfidenceTerm(int x, int y)
        {
            float sum = 0;
            var count = 0;
            for (var dy = -r; dy <= r; dy++)
            {
                var yy = y + dy;
                if (yy < 0 || yy >= height) continue;
                for (var dx = -r; dx <= r; dx++)
                {
                    var xx = x + dx;
                    if (xx < 0 || xx >= width) continue;
                    sum += confidence[(yy * width) + xx];
                    count++;
                }
            }

            return count == 0 ? 0 : sum / count;
        }

        // How strongly a line in the known picture runs into the hole here: the strongest known gradient in the
        // patch, turned along its edge (the isophote), against the hole's edge normal.
        float DataTerm(int x, int y)
        {
            float nx = 0, ny = 0;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                int xx = x + dx, yy = y + dy;
                var v = xx < 0 || yy < 0 || xx >= width || yy >= height || toFill[(yy * width) + xx] ? 1f : 0f;
                var wgt = dx == 0 || dy == 0 ? 2f : 1f;
                nx += dx * v * wgt;
                ny += dy * v * wgt;
            }

            var nLen = MathF.Sqrt((nx * nx) + (ny * ny));
            if (nLen < 1e-6f) return 0;
            nx /= nLen;
            ny /= nLen;

            float bestMag = 0, gx = 0, gy = 0;
            for (var dy = -r; dy <= r; dy++)
            for (var dx = -r; dx <= r; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx < 1 || yy < 1 || xx >= width - 1 || yy >= height - 1) continue;
                var i = (yy * width) + xx;
                if (toFill[i] || toFill[i - 1] || toFill[i + 1] || toFill[i - width] || toFill[i + width]) continue;
                var ix = (gray[i + 1] - gray[i - 1]) * 0.5f;
                var iy = (gray[i + width] - gray[i - width]) * 0.5f;
                var mag = (ix * ix) + (iy * iy);
                if (mag > bestMag)
                {
                    bestMag = mag;
                    gx = ix;
                    gy = iy;
                }
            }

            // Isophote = gradient turned 90°.
            return MathF.Abs((-gy * nx) + (gx * ny));
        }

        int FindSource(int px, int py)
        {
            // The known pixels of the target patch.
            var offsets = new int[((2 * r) + 1) * ((2 * r) + 1)];
            var count = 0;
            for (var dy = -r; dy <= r; dy++)
            for (var dx = -r; dx <= r; dx++)
            {
                int xx = px + dx, yy = py + dy;
                if (xx < 0 || yy < 0 || xx >= width || yy >= height || toFill[(yy * width) + xx]) continue;
                offsets[count++] = (dy * width) + dx;
            }

            var target = (py * width) + px;
            for (var radius = searchRadius; ; radius *= 2)
            {
                int x0 = Math.Max(r, px - radius), x1 = Math.Min(width - 1 - r, px + radius);
                int y0 = Math.Max(r, py - radius), y1 = Math.Min(height - 1 - r, py + radius);
                var rows = Math.Max(0, y1 - y0 + 1);
                var rowBest = new (float Ssd, int Index)[rows];
                Parallel.For(0, rows, ry =>
                {
                    var sy = y0 + ry;
                    var bestSsd = float.PositiveInfinity;
                    var bestIndex = -1;
                    for (var sx = x0; sx <= x1; sx++)
                    {
                        var s = (sy * width) + sx;
                        if (!sourceOk[s]) continue;
                        float ssd = 0;
                        for (var k = 0; k < count && ssd < bestSsd; k++)
                        {
                            var a = 3 * (target + offsets[k]);
                            var b = 3 * (s + offsets[k]);
                            var d0 = rgb[a] - rgb[b];
                            var d1 = rgb[a + 1] - rgb[b + 1];
                            var d2 = rgb[a + 2] - rgb[b + 2];
                            ssd += (d0 * d0) + (d1 * d1) + (d2 * d2);
                        }

                        if (ssd < bestSsd)
                        {
                            bestSsd = ssd;
                            bestIndex = s;
                        }
                    }

                    rowBest[ry] = (bestSsd, bestIndex);
                });

                var found = -1;
                var foundSsd = float.PositiveInfinity;
                foreach (var (ssd, index) in rowBest)
                {
                    if (index >= 0 && ssd < foundSsd)
                    {
                        foundSsd = ssd;
                        found = index;
                    }
                }

                if (found >= 0) return found;
                if (radius > width + height) return -1;
            }
        }

        void CopyPatch(int px, int py, int sx, int sy, float conf)
        {
            for (var dy = -r; dy <= r; dy++)
            for (var dx = -r; dx <= r; dx++)
            {
                int tx = px + dx, ty = py + dy;
                if (tx < 0 || ty < 0 || tx >= width || ty >= height) continue;
                var t = (ty * width) + tx;
                if (!toFill[t]) continue;
                var s = ((sy + dy) * width) + sx + dx;
                rgb[3 * t] = rgb[3 * s];
                rgb[(3 * t) + 1] = rgb[(3 * s) + 1];
                rgb[(3 * t) + 2] = rgb[(3 * s) + 2];
                gray[t] = gray[s];
                confidence[t] = conf;
                toFill[t] = false;
                remaining--;
            }
        }

        void CopyAverage(int px, int py)
        {
            float sr = 0, sg = 0, sb = 0;
            var c = 0;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                int xx = px + dx, yy = py + dy;
                if (xx < 0 || yy < 0 || xx >= width || yy >= height) continue;
                var i = (yy * width) + xx;
                if (toFill[i]) continue;
                sr += rgb[3 * i];
                sg += rgb[(3 * i) + 1];
                sb += rgb[(3 * i) + 2];
                c++;
            }

            var t = (py * width) + px;
            if (c > 0)
            {
                rgb[3 * t] = sr / c;
                rgb[(3 * t) + 1] = sg / c;
                rgb[(3 * t) + 2] = sb / c;
            }

            gray[t] = Luma(rgb, t);
            confidence[t] = 0;
            toFill[t] = false;
            remaining--;
        }
    }

    private static float Luma(float[] rgb, int i) => (0.299f * rgb[3 * i]) + (0.587f * rgb[(3 * i) + 1]) + (0.114f * rgb[(3 * i) + 2]);

    /// <summary>Centres whose whole patch is in the picture and outside the hole (summed-area table).</summary>
    private static bool[] SourceCentres(bool[] hole, int w, int h, int r)
    {
        var sat = new int[(w + 1) * (h + 1)];
        for (var y = 0; y < h; y++)
        {
            var rowSum = 0;
            for (var x = 0; x < w; x++)
            {
                rowSum += hole[(y * w) + x] ? 1 : 0;
                sat[((y + 1) * (w + 1)) + x + 1] = sat[(y * (w + 1)) + x + 1] + rowSum;
            }
        }

        var ok = new bool[w * h];
        for (var y = r; y < h - r; y++)
        for (var x = r; x < w - r; x++)
        {
            int x0 = x - r, y0 = y - r, x1 = x + r + 1, y1 = y + r + 1;
            var count = sat[(y1 * (w + 1)) + x1] - sat[(y0 * (w + 1)) + x1] - sat[(y1 * (w + 1)) + x0] + sat[(y0 * (w + 1)) + x0];
            ok[(y * w) + x] = count == 0;
        }

        return ok;
    }
}
