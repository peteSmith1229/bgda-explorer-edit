// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/PyRandom.cs
//
// The random numbers of Python's random.Random (the Mersenne Twister, seeded and drawn
// exactly as CPython 3.13 does), so a seed gives the same levels here as it did in the
// Python prototypes that were tested in the game (map-randomizer-1 to -8).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace WorldExplorer.Randomizer;

/// <summary>Python's <c>random.Random(seed)</c>: MT19937, <c>init_by_array</c> seeding, and the draws the randomizer uses.</summary>
public sealed class PyRandom
{
    private const int N = 624;
    private const int M = 397;
    private readonly uint[] _mt = new uint[N];
    private int _mti = N + 1;

    /// <summary>As <c>random.Random(seed)</c> with a non-negative int: its 32-bit words, low first, are the key.</summary>
    public PyRandom(ulong seed)
    {
        var key = new List<uint>();
        if (seed == 0) key.Add(0);
        while (seed != 0)
        {
            key.Add((uint)seed);
            seed >>= 32;
        }

        InitByArray(key.ToArray());
    }

    private void InitGenrand(uint s)
    {
        _mt[0] = s;
        for (_mti = 1; _mti < N; _mti++)
            _mt[_mti] = unchecked((1812433253U * (_mt[_mti - 1] ^ (_mt[_mti - 1] >> 30))) + (uint)_mti);
    }

    private void InitByArray(uint[] key)
    {
        InitGenrand(19650218U);
        int i = 1, j = 0;
        var k = N > key.Length ? N : key.Length;
        for (; k > 0; k--)
        {
            _mt[i] = unchecked((_mt[i] ^ ((_mt[i - 1] ^ (_mt[i - 1] >> 30)) * 1664525U)) + key[j] + (uint)j);
            i++;
            j++;
            if (i >= N)
            {
                _mt[0] = _mt[N - 1];
                i = 1;
            }

            if (j >= key.Length) j = 0;
        }

        for (k = N - 1; k > 0; k--)
        {
            _mt[i] = unchecked((_mt[i] ^ ((_mt[i - 1] ^ (_mt[i - 1] >> 30)) * 1566083941U)) - (uint)i);
            i++;
            if (i >= N)
            {
                _mt[0] = _mt[N - 1];
                i = 1;
            }
        }

        _mt[0] = 0x80000000U;
    }

    private uint GenrandUint32()
    {
        uint y;
        if (_mti >= N)
        {
            int kk;
            for (kk = 0; kk < N - M; kk++)
            {
                y = (_mt[kk] & 0x80000000U) | (_mt[kk + 1] & 0x7fffffffU);
                _mt[kk] = _mt[kk + M] ^ (y >> 1) ^ ((y & 1U) != 0 ? 0x9908b0dfU : 0U);
            }

            for (; kk < N - 1; kk++)
            {
                y = (_mt[kk] & 0x80000000U) | (_mt[kk + 1] & 0x7fffffffU);
                _mt[kk] = _mt[kk + (M - N)] ^ (y >> 1) ^ ((y & 1U) != 0 ? 0x9908b0dfU : 0U);
            }

            y = (_mt[N - 1] & 0x80000000U) | (_mt[0] & 0x7fffffffU);
            _mt[N - 1] = _mt[M - 1] ^ (y >> 1) ^ ((y & 1U) != 0 ? 0x9908b0dfU : 0U);
            _mti = 0;
        }

        y = _mt[_mti++];
        y ^= y >> 11;
        y ^= (y << 7) & 0x9d2c5680U;
        y ^= (y << 15) & 0xefc60000U;
        y ^= y >> 18;
        return y;
    }

    /// <summary><c>getrandbits(k)</c> for k up to 32.</summary>
    public uint GetRandBits(int k)
    {
        if (k <= 0) return 0;
        if (k > 32) throw new ArgumentOutOfRangeException(nameof(k));
        return GenrandUint32() >> (32 - k);
    }

    private static int BitLength(int n)
    {
        var k = 0;
        while (n > 0)
        {
            k++;
            n >>= 1;
        }

        return k;
    }

    /// <summary><c>_randbelow(n)</c>: 0 &lt;= r &lt; n, drawn with getrandbits and rejection.</summary>
    public int RandBelow(int n)
    {
        var k = BitLength(n);
        var r = GetRandBits(k);
        while (r >= (uint)n) r = GetRandBits(k);
        return (int)r;
    }

    /// <summary><c>shuffle(x)</c>.</summary>
    public void Shuffle<T>(IList<T> x)
    {
        for (var i = x.Count - 1; i >= 1; i--)
        {
            var j = RandBelow(i + 1);
            (x[i], x[j]) = (x[j], x[i]);
        }
    }

    /// <summary><c>randrange(start, stop, step)</c> for a positive step.</summary>
    public int RandRange(int start, int stop, int step)
    {
        var n = (stop - start + step - 1) / step;
        return start + (step * RandBelow(n));
    }

    /// <summary><c>sample(range(n), k)</c> for small n (the pool method, n &lt;= 21 or the table size).</summary>
    public int[] SampleRange(int n, int k)
    {
        var pool = new int[n];
        for (var i = 0; i < n; i++) pool[i] = i;
        var result = new int[k];
        for (var i = 0; i < k; i++)
        {
            var j = RandBelow(n - i);
            result[i] = pool[j];
            pool[j] = pool[n - i - 1];
        }

        return result;
    }
}
