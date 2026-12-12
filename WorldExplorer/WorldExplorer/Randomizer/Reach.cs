// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/Reach.cs
//
// Where a hero can go in a level, from the .world's collision (a port of the prototypes'
// hmap.py and reach.py): the top-down height map (each 4-unit cell takes the highest floor of
// the records over its centre), where a body can stand, the walk areas joined by drops and
// jumps (heroes jump onto things up to 50 higher: Sewer 1's crate wall), and the clearance
// round open floor (the 3x3 chamfer distance OpenCV's distanceTransform gives).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;

namespace WorldExplorer.Randomizer;

/// <summary>A 2D grid stored row by row (y, then x), as the prototypes' numpy arrays.</summary>
public sealed class Grid<T>
{
    public readonly int W, H;
    public readonly T[] A;

    public Grid(int w, int h, T fill = default!)
    {
        W = w;
        H = h;
        A = new T[w * h];
        if (!EqualityComparer<T>.Default.Equals(fill, default!)) Array.Fill(A, fill);
    }

    public Grid(int w, int h, T[] a)
    {
        W = w;
        H = h;
        A = a;
    }

    public T this[int y, int x]
    {
        get => A[(y * W) + x];
        set => A[(y * W) + x] = value;
    }

    public bool In(int y, int x) => y >= 0 && y < H && x >= 0 && x < W;

    /// <summary>The value at a numpy index (negative counts from the end).</summary>
    public T At(int y, int x) => A[(PyMath.Index(y, H) * W) + PyMath.Index(x, W)];

    public Grid<T> Copy() => new(W, H, (T[])A.Clone());

    /// <summary>The cells of the window [y0:y1, x0:x1] with Python's slice rules, row by row.</summary>
    public IEnumerable<(int Y, int X)> Window(int y0, int y1, int x0, int x1)
    {
        var (ya, yb) = PyMath.Slice(y0, y1, H);
        var (xa, xb) = PyMath.Slice(x0, x1, W);
        for (var y = ya; y < yb; y++)
        for (var x = xa; x < xb; x++)
            yield return (y, x);
    }
}

/// <summary>A .world's top-down height map on one grid for the whole level (hmap.HeightMap).</summary>
public sealed class HeightMap
{
    /// <summary>A collision cell's raw height (cell &gt;&gt; 4) that means no floor.</summary>
    public const int HoleRaw = -2000;

    /// <summary>What a hole reads as in the grid.</summary>
    public const double Hole = -20000.0;

    private const double U = 1.0 / 32767.0;

    public readonly int X0, Y0, W, H;
    private readonly Collision _col;

    /// <summary>Each record's cells: (grid index, height, flags, hole), in record order (records with flag 2 left out).</summary>
    private readonly List<(int Record, int[] Cells, int[] Heights, short[] Flags, bool[] Holes)> _parts = new();

    public HeightMap(Collision col)
    {
        _col = col;
        var recs = col.Records;
        X0 = PyMath.FloorDiv(recs.Min(r => r.MinX), 4) * 4;
        Y0 = PyMath.FloorDiv(recs.Min(r => r.MinY), 4) * 4;
        W = PyMath.FloorDiv(recs.Max(r => r.MaxX) - X0, 4) + 1;
        H = PyMath.FloorDiv(recs.Max(r => r.MaxY) - Y0, 4) + 1;
        foreach (var r in recs)
        {
            if ((r.Flags & 2) != 0) continue;
            _parts.Add(Raster(r));
        }
    }

    private (int, int[], int[], short[], bool[]) Raster(CollisionRecord r)
    {
        var p = _col.Patches[r.Patch];
        var gy0 = Math.Max(0, PyMath.FloorDiv(r.MinY - Y0, 4));
        var gy1 = Math.Min(H - 1, PyMath.FloorDiv(r.MaxY - Y0, 4));
        var gx0 = Math.Max(0, PyMath.FloorDiv(r.MinX - X0, 4));
        var gx1 = Math.Min(W - 1, PyMath.FloorDiv(r.MaxX - X0, 4));
        var c = r.Cos * U;
        var sn = r.Sin * U;
        var mirrored = (r.Flags & 1) != 0;
        var cells = new List<int>();
        var hts = new List<int>();
        var fls = new List<short>();
        var holes = new List<bool>();
        for (var gy = gy0; gy <= gy1; gy++)
        for (var gx = gx0; gx <= gx1; gx++)
        {
            var dx = X0 + (gx * 4) + 2.0 - r.X;
            var dy = Y0 + (gy * 4) + 2.0 - r.Y;
            var lx = (dx * c) + (dy * sn);
            var ly = mirrored ? (dx * sn) - (dy * c) : (-dx * sn) + (dy * c);
            var col = (long)Math.Floor(lx * 0.25) - p.X0;
            var row = (long)Math.Floor(ly * 0.25) - p.Y0;
            if (col < 0 || col >= p.W || row < 0 || row >= p.H) continue;
            int v = p.Cells[(row * p.W) + col];
            cells.Add((gy * W) + gx);
            hts.Add((v >> 4) + r.Z);
            fls.Add((short)(v & 0xF));
            holes.Add((v >> 4) == HoleRaw);
        }

        return (r.Index, cells.ToArray(), hts.ToArray(), fls.ToArray(), holes.ToArray());
    }

    /// <summary>(heights with NaN where no record, flags of the highest record), records in skip left out.</summary>
    public (Grid<double> H, Grid<short> F) Build(ISet<int> skip)
    {
        var hm = new Grid<double>(W, H, double.NaN);
        var f = new Grid<short>(W, H);
        var hole = new bool[W * H];
        foreach (var (rec, cells, hts, fls, holes) in _parts)
        {
            if (skip.Contains(rec)) continue;
            for (var k = 0; k < cells.Length; k++)
            {
                var i = cells[k];
                // the highest wins; on a tie the later record (a stable sort by height, last write wins)
                if (double.IsNaN(hm.A[i]) || hts[k] >= hm.A[i])
                {
                    hm.A[i] = hts[k];
                    f.A[i] = fls[k];
                    hole[i] = holes[k];
                }
            }
        }

        // a winning hole reads far below any real floor (Burneye 1's floor is at -1096)
        for (var i = 0; i < hole.Length; i++)
            if (hole[i]) hm.A[i] = Hole;
        return (hm, f);
    }
}

/// <summary>Where a body stands, and the walk/drop/jump graph (reach.py).</summary>
public static class Reach
{
    public const int Step = 12;

    /// <summary>Heights below this are holes (HeightMap.Hole); real floors go below -1000 (Burneye 1).</summary>
    public const double NoFloor = -10000;

    public const int JumpUp = 50;
    public const int JumpLen = 12;
    public const int JumpFlat = 25;

    /// <summary>The (dx, dy) of a disc of radius r: dx² + dy² ≤ r² + r (reach._shifts), in its order.</summary>
    private static List<(int Dx, int Dy)> Disc(int r)
    {
        var o = new List<(int, int)>();
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
            if ((dx * dx) + (dy * dy) <= (r * r) + r)
                o.Add((dx, dy));
        return o;
    }

    /// <summary>
    /// Floor height a body stands at on each cell (NaN where it can't stand): it stands on the highest floor under it
    /// (radius rad) within a step of the cell's own floor; it can't stand where anything under it is a step or more
    /// above that floor, or flagged. A one-cell no-floor seam takes the highest real floor next to it.
    /// </summary>
    public static Grid<double> Stand(Grid<double> h, Grid<short> f, int rad = 2, int mask = 3)
    {
        int W = h.W, H = h.H;
        var real = new double[W * H];
        for (var i = 0; i < real.Length; i++) real[i] = h.A[i] < NoFloor ? double.NaN : h.A[i];
        var disc = Disc(rad);
        var output = new Grid<double>(W, H, double.NaN);
        Parallel.For(0, H, y =>
        {
            for (var x = 0; x < W; x++)
            {
                var i = (y * W) + x;
                // own floor: the cell's, or on a seam the highest real floor in the 3x3 round it
                var o = real[i];
                if (double.IsNaN(o))
                {
                    var m = double.NegativeInfinity;
                    for (var yy = Math.Max(0, y - 1); yy <= Math.Min(H - 1, y + 1); yy++)
                    for (var xx = Math.Max(0, x - 1); xx <= Math.Min(W - 1, x + 1); xx++)
                    {
                        var v = real[(yy * W) + xx];
                        if (v > m) m = v;          // NaN never compares greater
                    }

                    if (double.IsNegativeInfinity(m)) continue;
                    o = m;
                }

                var inside = y >= rad && y < H - rad && x >= rad && x < W - rad;
                var floor = o;
                foreach (var (dx, dy) in disc)
                {
                    int yy = y + dy, xx = x + dx;
                    if (!inside && (yy < 0 || yy >= H || xx < 0 || xx >= W)) continue;
                    var v = real[(yy * W) + xx];
                    if (v <= o + Step && v > floor) floor = v;
                }

                var blocked = false;
                foreach (var (dx, dy) in disc)
                {
                    int yy = y + dy, xx = x + dx;
                    if (!inside && (yy < 0 || yy >= H || xx < 0 || xx >= W)) continue;
                    var j = (yy * W) + xx;
                    if (real[j] >= floor + Step || (f.A[j] & mask) != 0)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked) output.A[i] = floor;
            }
        });
        return output;
    }

    /// <summary>Whether a cell is within r (dx² + dy² ≤ r²) of a set cell: the cell's value in logic._dilate(m, r).</summary>
    public static bool Near(Grid<bool> m, int cx, int cy, int r)
    {
        if (cy < 0 || cy >= m.H || cx < 0 || cx >= m.W) return false;
        for (var dy = -r; dy <= r; dy++)
        {
            var yy = cy + dy;
            if (yy < 0 || yy >= m.H) continue;
            for (var dx = -r; dx <= r; dx++)
            {
                var xx = cx + dx;
                if (xx < 0 || xx >= m.W || (dx * dx) + (dy * dy) > r * r) continue;
                if (m.A[(yy * m.W) + xx]) return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Distance in cells from each set cell to the nearest unset one: the 3x3 chamfer distance (0.955 a side step,
    /// 1.3693 a diagonal) that OpenCV's distanceTransform(DIST_L2, 3) gives; outside the grid counts as set. Only
    /// ever compared with whole numbers, which no sum of steps comes within 0.009 of, so the rounding of the sums
    /// doesn't matter.
    /// </summary>
    public static Grid<double> Clearance(Grid<bool> m)
    {
        double a = 0.955f, b = 1.3693f;
        int W = m.W, H = m.H, S = W + 2;
        var t = new double[(H + 2) * S];
        Array.Fill(t, double.MaxValue);
        for (var y = 0; y < H; y++)
        for (var x = 0; x < W; x++)
        {
            var i = ((y + 1) * S) + x + 1;
            if (!m.A[(y * W) + x])
            {
                t[i] = 0;
                continue;
            }

            t[i] = Math.Min(Math.Min(t[i - S - 1] + b, t[i - S] + a), Math.Min(t[i - S + 1] + b, t[i - 1] + a));
        }

        var o = new Grid<double>(W, H);
        for (var y = H - 1; y >= 0; y--)
        for (var x = W - 1; x >= 0; x--)
        {
            var i = ((y + 1) * S) + x + 1;
            var v = t[i];
            v = Math.Min(v, Math.Min(Math.Min(t[i + S + 1] + b, t[i + S] + a), Math.Min(t[i + S - 1] + b, t[i + 1] + a)));
            t[i] = v;
            o.A[(y * W) + x] = v;
        }

        return o;
    }
}

/// <summary>
/// Standable cells joined by walking (both ways, under a step) into walk areas, and the areas joined one way by drops
/// and jumps (up to JumpUp higher within JumpLen cells, or a step higher within JumpFlat; nothing in between above
/// the higher end + a step; not past or into closed doors or flagged cells).
/// </summary>
public sealed class ReachGraph
{
    public readonly int W, H;

    /// <summary>Each cell's walk area (-1 where nobody stands).</summary>
    public readonly int[] Lab;

    private readonly Dictionary<int, List<int>> _fwd = new();
    private readonly Dictionary<int, List<int>> _bwd = new();

    public ReachGraph(Grid<double> s, Grid<double> h, Grid<bool>? noJump, Grid<bool>? flagged)
    {
        W = s.W;
        H = s.H;
        int w = W, hh = H, n = W * H;
        var ok = new bool[n];
        var sf = new double[n];
        for (var i = 0; i < n; i++)
        {
            ok[i] = !double.IsNaN(s.A[i]);
            sf[i] = ok[i] ? s.A[i] : -1e9;
        }

        // walk areas: neighbours under a step apart
        Lab = new int[n];
        Array.Fill(Lab, -1);
        var count = 0;
        var stack = new Stack<int>();
        for (var i0 = 0; i0 < n; i0++)
        {
            if (!ok[i0] || Lab[i0] >= 0) continue;
            Lab[i0] = count;
            stack.Push(i0);
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                var x = i % w;
                var a = sf[i];
                if (x + 1 < w) Join(i + 1);
                if (x > 0) Join(i - 1);
                if (i + w < n) Join(i + w);
                if (i - w >= 0) Join(i - w);

                void Join(int j)
                {
                    if (!ok[j] || Lab[j] >= 0 || Math.Abs(a - sf[j]) >= Reach.Step) return;
                    Lab[j] = count;
                    stack.Push(j);
                }
            }

            count++;
        }

        // one-way links between walk areas: drops and jumps
        var hr = new double[n];
        for (var i = 0; i < n; i++) hr[i] = double.IsNaN(h.A[i]) || h.A[i] < Reach.NoFloor ? -1e9 : h.A[i];
        // a jumping body is 2 cells round, so a gap in a wall narrower than that doesn't let it through
        var hb = new double[n];
        Parallel.For(0, hh, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var m = -1e9;
                for (var dy = -2; dy <= 2; dy++)
                {
                    var yy = y + dy;
                    if (yy < 0 || yy >= hh) continue;
                    var k = Math.Abs(dy) == 2 ? 1 : 2;     // dx² + dy² ≤ 6
                    for (var xx = Math.Max(0, x - k); xx <= Math.Min(w - 1, x + k); xx++)
                    {
                        var v = hr[(yy * w) + xx];
                        if (v > m) m = v;
                    }
                }

                hb[(y * w) + x] = m;
            }
        });
        if (noJump != null)
            for (var i = 0; i < n; i++)
                if (noJump.A[i])
                    hb[i] = 1e9;
        if (flagged != null)
        {
            var fl = flagged.A;
            Parallel.For(0, hh, y =>
            {
                for (var x = 0; x < w; x++)
                {
                    var any = false;
                    for (var yy = Math.Max(0, y - 1); yy <= Math.Min(hh - 1, y + 1) && !any; yy++)
                    for (var xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++)
                        if (fl[(yy * w) + xx])
                        {
                            any = true;
                            break;
                        }

                    if (any) hb[(y * w) + x] = 1e9;
                }
            });
        }

        // a cell whose whole 51x51 window holds no other walk area can't reach one: skip it (most of the floor)
        var reachL = Math.Max(Reach.JumpLen, Reach.JumpFlat);
        var lo = new int[n];
        var hi = new int[n];
        for (var i = 0; i < n; i++)
        {
            lo[i] = ok[i] ? Lab[i] : int.MaxValue;
            hi[i] = ok[i] ? Lab[i] : int.MinValue;
        }

        lo = SlidingWindow(lo, w, hh, reachL, true);
        hi = SlidingWindow(hi, w, hh, reachL, false);
        var nj = noJump?.A;
        var lab = Lab;
        (int Dy, int Dx)[] dirs = { (0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1) };
        var found = new ConcurrentBag<HashSet<long>>();
        Parallel.For(0, hh, () => new HashSet<long>(), (y, _, links) =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w) + x;
                var la = lab[i];
                if (la < 0 || (lo[i] == la && hi[i] == la)) continue;
                var a = sf[i];
                foreach (var (ddy, ddx) in dirs)
                {
                    // the furthest step along this line that stays on the grid
                    var lmax = reachL;
                    if (ddy > 0) lmax = Math.Min(lmax, hh - 1 - y);
                    if (ddy < 0) lmax = Math.Min(lmax, y);
                    if (ddx > 0) lmax = Math.Min(lmax, w - 1 - x);
                    if (ddx < 0) lmax = Math.Min(lmax, x);
                    var step = (ddy * w) + ddx;
                    var runMax = -1e9;
                    for (var l = 1; l <= lmax; l++)
                    {
                        if (l > 1)
                        {
                            // the cells passed over
                            var v = hb[i + (step * (l - 1))];
                            if (v > runMax) runMax = v;
                            // nothing further along can pass: a landing is at most JumpUp (then a step) above the take-off
                            if (runMax >= a + Reach.JumpUp + Reach.Step) break;
                            if (l > Reach.JumpLen && runMax >= a + Reach.Step + Reach.Step) break;
                        }

                        var j = i + (step * l);
                        var lb = lab[j];
                        if (lb < 0 || lb == la) continue;
                        var t = sf[j];
                        var up = t - a;
                        if (up > (l <= Reach.JumpLen ? Reach.JumpUp : Reach.Step)) continue;
                        if (!(runMax < Math.Max(a, t) + Reach.Step)) continue;
                        if (l == 1)
                        {
                            if (Math.Abs(up) < Reach.Step) continue;      // neighbours under a step are walking
                        }
                        else if (nj != null && nj[j])
                        {
                            continue;
                        }

                        links.Add(((long)la << 32) | (uint)lb);
                    }
                }
            }

            return links;
        }, links => found.Add(links));
        var all = new HashSet<long>();
        foreach (var set in found) all.UnionWith(set);
        foreach (var k in all.OrderBy(k => k))
        {
            var a = (int)(k >> 32);
            var b = (int)(k & 0xFFFFFFFF);
            if (!_fwd.TryGetValue(a, out var fl)) _fwd[a] = fl = new List<int>();
            fl.Add(b);
            if (!_bwd.TryGetValue(b, out var bl)) _bwd[b] = bl = new List<int>();
            bl.Add(a);
        }
    }

    /// <summary>The min (or max) over the (2r+1)² square round each cell (cells outside the grid left out).</summary>
    private static int[] SlidingWindow(int[] v, int w, int h, int r, bool min)
    {
        var rows = new int[v.Length];
        var line = new int[Math.Max(w, h)];
        var res = new int[Math.Max(w, h)];
        for (var y = 0; y < h; y++)
        {
            Array.Copy(v, y * w, line, 0, w);
            Slide1(line, w, r, min, res);
            Array.Copy(res, 0, rows, y * w, w);
        }

        var o = new int[v.Length];
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++) line[y] = rows[(y * w) + x];
            Slide1(line, h, r, min, res);
            for (var y = 0; y < h; y++) o[(y * w) + x] = res[y];
        }

        return o;
    }

    /// <summary>res[i] = min (or max) of a[i - r .. i + r] within 0..n-1 (a monotone queue).</summary>
    private static void Slide1(int[] a, int n, int r, bool min, int[] res)
    {
        var q = new int[n];
        int head = 0, tail = 0, next = 0;
        for (var i = 0; i < n; i++)
        {
            var hiEnd = Math.Min(n - 1, i + r);
            while (next <= hiEnd)
            {
                while (tail > head && (min ? a[q[tail - 1]] >= a[next] : a[q[tail - 1]] <= a[next])) tail--;
                q[tail++] = next++;
            }

            while (q[head] < i - r) head++;
            res[i] = a[q[head]];
        }
    }

    /// <summary>Cells reachable from the start cell (and back again when both).</summary>
    public Grid<bool> ReachFrom((int X, int Y) start, bool both = true, bool walkOnly = false)
    {
        var (sx, sy) = start;
        var c0 = Lab[(PyMath.Index(sy, H) * W) + PyMath.Index(sx, W)];
        if (c0 < 0)
        {
            var best = -1;
            for (var r = 1; r < 12 && best < 0; r++)
            {
                var (ya, yb) = PyMath.Slice(Math.Max(0, sy - r), sy + r + 1, H);
                var (xa, xb) = PyMath.Slice(Math.Max(0, sx - r), sx + r + 1, W);
                for (var y = ya; y < yb && best < 0; y++)
                for (var x = xa; x < xb; x++)
                    if (Lab[(y * W) + x] >= 0)
                    {
                        best = Lab[(y * W) + x];
                        break;
                    }
            }

            if (best < 0) return new Grid<bool>(W, H);
            c0 = best;
        }

        var output = new Grid<bool>(W, H);
        if (walkOnly)
        {
            for (var i = 0; i < Lab.Length; i++) output.A[i] = Lab[i] == c0;
            return output;
        }

        var f = Bfs(c0, _fwd);
        if (both) f.IntersectWith(Bfs(c0, _bwd));
        for (var i = 0; i < Lab.Length; i++) output.A[i] = Lab[i] >= 0 && f.Contains(Lab[i]);
        return output;
    }

    private static HashSet<int> Bfs(int c0, Dictionary<int, List<int>> adj)
    {
        var seen = new HashSet<int> { c0 };
        var st = new Stack<int>();
        st.Push(c0);
        while (st.Count > 0)
        {
            var c = st.Pop();
            if (!adj.TryGetValue(c, out var next)) continue;
            foreach (var d in next)
                if (seen.Add(d))
                    st.Push(d);
        }

        return seen;
    }
}
