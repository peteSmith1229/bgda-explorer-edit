// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/PyMath.cs
//
// The arithmetic of the Python prototypes, bit for bit where it decides where things go:
// math.dist / math.hypot (CPython's corrected vector norm), floor division, round-half-even
// formatting, Python's slice rules for grid windows, and the cos/sin of the eight turns a
// monster group can take (the values glibc gives, so a seed lands everything in the same place).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace WorldExplorer.Randomizer;

internal static class PyMath
{
    // ═══════════════════════════════ distances ═══════════════════════════════

    /// <summary>CPython's vector_norm (Modules/mathmodule.c, 3.13): a correctly rounded hypotenuse in most cases.</summary>
    private static double VectorNorm(double a, double b)
    {
        var max = Math.Max(a, b);
        if (double.IsInfinity(max)) return max;
        if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
        if (max == 0.0) return max;
        var e = Math.ILogB(max) + 1;                // frexp: max = m * 2^e, 0.5 <= m < 1
        if (e < -1022) return Math.Sqrt((a * a) + (b * b));     // subnormal (never in a level)
        var scale = Math.ScaleB(1.0, -e);
        double csum = 1.0, frac1 = 0.0, frac2 = 0.0;
        Add(a * scale, a * scale);
        Add(b * scale, b * scale);
        var h = Math.Sqrt(csum - 1.0 + (frac1 + frac2));
        Add(-h, h);
        var xx = csum - 1.0 + (frac1 + frac2);
        h += xx / (2.0 * h);
        return h / scale;

        // dl_mul (x * y exactly, as hi + lo) then dl_fast_sum into csum
        void Add(double x, double y)
        {
            var hi = x * y;
            var lo = Math.FusedMultiplyAdd(x, y, -hi);
            var s = csum + hi;
            var z = s - csum;
            frac2 += hi - z;
            csum = s;
            frac1 += lo;
        }
    }

    /// <summary><c>math.dist((ax, ay), (bx, by))</c>.</summary>
    public static double Dist(double ax, double ay, double bx, double by) =>
        VectorNorm(Math.Abs(ax - bx), Math.Abs(ay - by));

    /// <summary><c>math.hypot(x, y)</c>.</summary>
    public static double Hypot(double x, double y) => VectorNorm(Math.Abs(x), Math.Abs(y));

    // ═══════════════════════════════ integers ═══════════════════════════════

    /// <summary>Python's <c>a // b</c> for ints (rounds toward minus infinity).</summary>
    public static int FloorDiv(int a, int b)
    {
        var q = a / b;
        if ((a % b != 0) && ((a < 0) != (b < 0))) q--;
        return q;
    }

    /// <summary>Python's <c>a % b</c> for ints (the sign of b).</summary>
    public static int Mod(int a, int b)
    {
        var r = a % b;
        if (r != 0 && ((r < 0) != (b < 0))) r += b;
        return r;
    }

    /// <summary><c>int((p - origin) // 4)</c>: the grid cell a world coordinate falls in.</summary>
    public static int Cell(double p, int origin) => (int)Math.Floor((p - origin) / 4.0);

    /// <summary>Python's slice bounds <c>[start:stop]</c> over a length (negative counts from the end, then clamped).</summary>
    public static (int Start, int Stop) Slice(int start, int stop, int length)
    {
        if (start < 0) start = Math.Max(0, start + length);
        else if (start > length) start = length;
        if (stop < 0) stop = Math.Max(0, stop + length);
        else if (stop > length) stop = length;
        return (start, Math.Max(start, stop));
    }

    /// <summary>A numpy index: negative counts from the end; past the end is an error, as in Python.</summary>
    public static int Index(int i, int length)
    {
        if (i < 0) i += length;
        if (i < 0 || i >= length) throw new IndexOutOfRangeException($"index {i} out of range {length}");
        return i;
    }

    // ═══════════════════════════════ angles ═══════════════════════════════

    private static double D(ulong bits) => BitConverter.Int64BitsToDouble((long)bits);

    /// <summary>cos and sin of turn * pi / 4 (turn 0-7), as Python computes them.</summary>
    public static readonly (double Cos, double Sin)[] Turns =
    {
        (D(0x3FF0000000000000UL), D(0x0000000000000000UL)),
        (D(0x3FE6A09E667F3BCDUL), D(0x3FE6A09E667F3BCCUL)),
        (D(0x3C91A62633145C07UL), D(0x3FF0000000000000UL)),
        (D(0xBFE6A09E667F3BCCUL), D(0x3FE6A09E667F3BCDUL)),
        (D(0xBFF0000000000000UL), D(0x3CA1A62633145C07UL)),
        (D(0xBFE6A09E667F3BCEUL), D(0xBFE6A09E667F3BCCUL)),
        (D(0xBCAA79394C9E8A0AUL), D(0xBFF0000000000000UL)),
        (D(0x3FE6A09E667F3BCBUL), D(0xBFE6A09E667F3BCEUL))
    };

    /// <summary>cos and sin of facing / 65536 * 2 * pi for facings that are multiples of 8192 (-65536..65536).</summary>
    private static readonly (double Cos, double Sin)[] Facings =
    {
        (D(0x3FF0000000000000UL), D(0x3CB1A62633145C07UL)),
        (D(0x3FE6A09E667F3BCBUL), D(0x3FE6A09E667F3BCEUL)),
        (D(0xBCAA79394C9E8A0AUL), D(0x3FF0000000000000UL)),
        (D(0xBFE6A09E667F3BCEUL), D(0x3FE6A09E667F3BCCUL)),
        (D(0xBFF0000000000000UL), D(0xBCA1A62633145C07UL)),
        (D(0xBFE6A09E667F3BCCUL), D(0xBFE6A09E667F3BCDUL)),
        (D(0x3C91A62633145C07UL), D(0xBFF0000000000000UL)),
        (D(0x3FE6A09E667F3BCDUL), D(0xBFE6A09E667F3BCCUL)),
        (D(0x3FF0000000000000UL), D(0x0000000000000000UL)),
        (D(0x3FE6A09E667F3BCDUL), D(0x3FE6A09E667F3BCCUL)),
        (D(0x3C91A62633145C07UL), D(0x3FF0000000000000UL)),
        (D(0xBFE6A09E667F3BCCUL), D(0x3FE6A09E667F3BCDUL)),
        (D(0xBFF0000000000000UL), D(0x3CA1A62633145C07UL)),
        (D(0xBFE6A09E667F3BCEUL), D(0xBFE6A09E667F3BCCUL)),
        (D(0xBCAA79394C9E8A0AUL), D(0xBFF0000000000000UL)),
        (D(0x3FE6A09E667F3BCBUL), D(0xBFE6A09E667F3BCEUL)),
        (D(0x3FF0000000000000UL), D(0xBCB1A62633145C07UL))
    };

    /// <summary>cos and sin of an object's facing (65536 a turn).</summary>
    public static (double Cos, double Sin) Facing(int facing)
    {
        if (facing % 8192 == 0 && facing >= -65536 && facing <= 65536) return Facings[(facing / 8192) + 8];
        var a = facing / 65536.0 * 2 * Math.PI;
        return (Math.Cos(a), Math.Sin(a));
    }

    // ═══════════════════════════════ text ═══════════════════════════════

    /// <summary>Python's <c>f'{x:.0f}'</c> (round half to even; "-0" for small negatives).</summary>
    public static string F0(double x) => Math.Round(x, MidpointRounding.ToEven).ToString("F0", CultureInfo.InvariantCulture);

    /// <summary>Python's <c>f'{x:.1f}'</c>.</summary>
    public static string F1(double x) => x.ToString("F1", CultureInfo.InvariantCulture);

    /// <summary>Python's repr of a str.</summary>
    public static string Repr(string s)
    {
        var q = s.Contains('\'') && !s.Contains('"') ? '"' : '\'';
        var b = new StringBuilder();
        b.Append(q);
        foreach (var c in s)
        {
            if (c == '\\') b.Append("\\\\");
            else if (c == q) b.Append('\\').Append(c);
            else if (c == '\n') b.Append("\\n");
            else if (c == '\r') b.Append("\\r");
            else if (c == '\t') b.Append("\\t");
            else if (c < 32 || c == 127) b.Append("\\x").Append(((int)c).ToString("x2"));
            else if (c > 127 && c < 0xA0) b.Append("\\x").Append(((int)c).ToString("x2"));
            else b.Append(c);
        }

        b.Append(q);
        return b.ToString();
    }

    /// <summary>Python's sort order for str (code points).</summary>
    public static readonly IComparer<string> Ordinal = StringComparer.Ordinal;

    public static List<string> Sorted(IEnumerable<string> items) => items.OrderBy(s => s, StringComparer.Ordinal).ToList();

    /// <summary>Python's float(text) for the plain numbers objects.ob holds.</summary>
    public static double ParseFloat(string text) =>
        double.Parse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>Python's int(text).</summary>
    public static int ParseInt(string text) =>
        int.Parse(text.Trim().Replace("_", ""), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
}

/// <summary>A dictionary that keeps insertion order, as a Python dict (a key set again keeps its place).</summary>
public sealed class OrderedMap<TKey, TValue> where TKey : notnull
{
    private readonly Dictionary<TKey, TValue> _map = new();
    private readonly List<TKey> _order = new();

    public int Count => _order.Count;
    public IReadOnlyList<TKey> Keys => _order;
    public IEnumerable<TValue> Values => _order.Select(k => _map[k]);
    public IEnumerable<KeyValuePair<TKey, TValue>> Items => _order.Select(k => new KeyValuePair<TKey, TValue>(k, _map[k]));

    public TValue this[TKey key]
    {
        get => _map[key];
        set
        {
            if (!_map.ContainsKey(key)) _order.Add(key);
            _map[key] = value;
        }
    }

    public bool ContainsKey(TKey key) => _map.ContainsKey(key);
    public bool TryGetValue(TKey key, out TValue value) => _map.TryGetValue(key, out value!);

    /// <summary><c>d.setdefault(key, value)</c>.</summary>
    public void SetDefault(TKey key, TValue value)
    {
        if (!_map.ContainsKey(key)) this[key] = value;
    }
}
