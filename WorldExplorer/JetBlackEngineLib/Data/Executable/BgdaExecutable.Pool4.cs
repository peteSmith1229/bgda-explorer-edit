// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Pool4.cs
//
// The fourth pool (BgdaPool4.cs): 33 stretches, 5,652 bytes of game code and data that nothing uses, outside the feats
// patch's two pools and the third pool, kept for the next new enemies and features. More shop items
// (BgdaExecutable.ShopExtras.cs) is the first to write there: its code and header in three stretches, its item texts in
// as many more as they need.
//
// What is in it (room.md, hidden-areas.md):
//   - the code and vtables of three classes the game never builds: IceChunk (an earlier version of the frozen death, which
//     the game's LooseIceChunk replaced), ShatterSpell (the cut monster spell) and ShopDaemon (a cut shop restocker: only
//     its vtable, as the three-player patch writes into its functions);
//   - functions nothing calls that the third pool's survey left out (the largest a 792-byte movement helper at 0x0010C000;
//     Sony library code at 0x00206EBC-0x0022E720).
//
// How it was checked: dead in eight files (stock, ADRIANNA26, the acid-icon test, both bases with every patch the library
// has, both with every patch but the spiders and the Champions, and a hero-sets build); 32 bytes or more from anything a
// patch writes; not reached or named by any three-player version; Ghidra's references; vtcheck.py (none of the 165
// classes the game builds has a method in a stretch or its vtable over one; the survey's first version had the Black
// Steel Golem's, and room test 2 was withdrawn for it); PCSX2's memory; and room test 3 (5 December 2026): every stretch
// tripwired, played through in PCSX2 with no stop, the data stretches' tripwires read back unchanged.
//
// A patch that takes stretches of it checks each with Pool4StretchHolds (the game's bytes, or a test build's tripwires,
// count as free) and puts Pool4Original back when it comes out, as the spiders and the Champions do in the third pool.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>What a stretch of the fourth pool holds.</summary>
public enum Pool4Holds
{
    /// <summary>The game's own bytes (nothing uses them).</summary>
    Game,

    /// <summary>A test build's tripwires (pool4.py tripwire, room test 3's).</summary>
    Tripwire,

    /// <summary>Something else: a patch's code or data.</summary>
    Other
}

public partial class BgdaExecutable
{
    /// <summary>The fourth pool: its bytes, its stretches and the largest of them (BgdaPool4.cs).</summary>
    public static int Pool4Bytes => Pool4.Size;

    public static int Pool4Stretches => Pool4.Stretches.Length;

    public static int Pool4Largest => Pool4.Stretches.Max(s => s.End - s.Start);

    /// <summary>The starts of the fourth pool's stretches, in address order.</summary>
    public static IReadOnlyList<int> Pool4Starts => Pool4.Stretches.Select(s => s.Start).ToList();

    /// <summary>Whether the fourth pool's stretch starting at <paramref name="start"/> is data (a vtable in .rodata), not code.
    /// The game's segment is readable, writable and runnable, so it can hold code too.</summary>
    public static bool Pool4IsData(int start) => Pool4.DataStarts.Contains(start);

    private static readonly Lazy<Dictionary<int, (int Index, int End, byte[] Bytes)>> Pool4Game =
        new(() => Pool4.Stretches.Select((s, i) => (s, i))
            .ToDictionary(x => x.s.Start, x => (x.i, x.s.End, Convert.FromBase64String(x.s.Base64))));

    /// <summary>The end (exclusive) of the fourth pool's stretch starting at <paramref name="start"/>.</summary>
    public static int Pool4End(int start) => Pool4Entry(start).End;

    /// <summary>The game's bytes in the fourth pool's stretch starting at <paramref name="start"/>.</summary>
    internal static byte[] Pool4Original(int start) => Pool4Entry(start).Bytes;

    /// <summary>The tripwires a test build puts in the fourth pool's stretch starting at <paramref name="start"/> (pool4.py).</summary>
    internal static byte[] Pool4Tripwire(int start)
    {
        var (index, end, _) = Pool4Entry(start);
        var words = (end - start) / 4;
        var bytes = new byte[end - start];
        for (var i = 0; i < words - 1; i += 2)
        {
            var target = Pool4.TripwireBase + (uint)index * Pool4.TripwireStep + (uint)(i / 2) * Pool4.TripwirePair;
            BitConverter.GetBytes(0x08000000u | (target >> 2) & 0x03FFFFFF).CopyTo(bytes, 4 * i);
        }

        return bytes;
    }

    private static (int Index, int End, byte[] Bytes) Pool4Entry(int start) =>
        Pool4Game.Value.TryGetValue(start, out var s)
            ? s
            : throw new ArgumentOutOfRangeException(nameof(start), $"0x{start:X8} isn't the start of a stretch of the fourth pool.");

    /// <summary>Whether the whole fourth pool lies within this file.</summary>
    public bool Pool4InFile => Pool4.Stretches.All(s => FileOffset(s.End) <= _data.Length);

    /// <summary>What the fourth pool's stretch starting at <paramref name="start"/> holds in this file.</summary>
    public Pool4Holds Pool4StretchHolds(int start)
    {
        if (BytesAre(start, Pool4Original(start))) return Pool4Holds.Game;
        return BytesAre(start, Pool4Tripwire(start)) ? Pool4Holds.Tripwire : Pool4Holds.Other;
    }

    /// <summary>The bytes of the fourth pool that hold the game's bytes or a test build's tripwires in this file: free for a
    /// patch to take.</summary>
    public int Pool4FreeBytes =>
        Pool4.Stretches.Where(s => Pool4StretchHolds(s.Start) != Pool4Holds.Other).Sum(s => s.End - s.Start);
}
