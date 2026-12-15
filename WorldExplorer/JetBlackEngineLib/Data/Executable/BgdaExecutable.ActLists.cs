// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.ActLists.cs
//
// Act lists for new levels: saved state for a level the game doesn't list (actlists.py, version "acts1"; the constants in
// BgdaActListsPatch.cs). The delivered case (Act 3 gains shells1 with a block of 6,656) was checked in an emulator that runs the
// game's own boot pass, lookups and level-leaving code.
//
// Why: the game keeps a level's state (dead monsters, broken pots, opened chests, the explored automap) only for levels named in
// one of four act lists. A level in no list starts fresh every time it is entered. The lists' counts are at 0x002B0168 and their
// pointers at 0x002B0178 (acts 1-4); a list is a run of 8-byte entries (a pointer to the level's name, state bytes). At boot the
// game turns every entry's second word into its block, (bytes + 0x450 + 1000) & ~0x7F, and keeps the largest act's sum of blocks
// (0x00326204; 202,112 in the stock game): that number sizes the save file, so no act's sum may go above it. Acts 1 and 2 are
// at it already, so a level can only be added to Act 3 (195,456 of 202,112) or Act 4 (149,632), with at most 20 levels an act.
//
// What the patch does:
//   - for each act that gains a level, a new copy of the act's list (the stock entries, then the added ones) and the new names in
//     one stretch of the fourth pool (Pool4), and the act's count word and pointer word changed. The stock lists stay where they
//     are, untouched. An added entry's second word is block - 2104, so the boot pass turns it into block (a multiple of 128, at
//     least 2,176: the least a level's state needs);
//   - the placement rule: the acts in order 1-4; each changed act takes the first of the stretches 0x00208020 (96 bytes),
//     0x001966DC (92), 0x001E1098 (88) that is free in this file (the game's bytes or a test build's tripwires, and not taken by
//     an earlier act) and holds 8 x its entries + its names (each NUL-terminated, padded to a multiple of 4, in settings order,
//     straight after the list). Bytes of the stretch that aren't needed are left as they were;
//   - optionally (the fallback): two words of FUN_001FEE00 change so that the save/load screen's area-name function returns the
//     level's own name instead of "shizniterror" for a level that isn't in its name list. No code is added.
//
// Where it lives: up to three stretches of the fourth pool (BgdaPool4.cs), which More shop items' texts and the Shadows also use;
// each skips a stretch the other holds (Pool4StretchHolds). Taking it out gives every stretch the patch used the game's bytes back
// (Pool4Original), the counts and pointers their stock values and the fallback's two words the game's.
//
// What it refuses: a file whose loader, boot pass or stock lists aren't the game's (levelrows.py's / actlists.py's hash checks), a
// count or pointer word that is neither stock nor this patch's, a name that isn't 1-8 of a-z 0-9 _, a stock level's name (it is
// in a list already) or one given twice, a block that isn't a multiple of 128 or is under 2,176, an act over 20 levels or over
// 202,112 in its sum (so Acts 1 and 2 take none), and no free stretch that holds the list and names.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has act lists for new levels.</summary>
public enum ActListsState
{
    /// <summary>Not in: the four act lists, and the save/load screen's area-name function, are the game's.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it.</summary>
    On,

    /// <summary>Something else is where the patch goes (a count or pointer word, the fallback's words or a stretch isn't the game's or
    /// this patch's): WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>A level added to an act's list: which act (1-4), its name and its block in bytes (a multiple of 128, at least 2,176).</summary>
public sealed record ActListLevel(int Act, string Name, int Block);

/// <summary>
/// What the patch writes: the levels added to the acts' lists (acts are written in order 1-4, a level after the stock ones of its
/// act and after the earlier ones in this list), and the fallback that gives a level not in the game's name list its own name as the
/// save/load screen's text key. Nothing added and no fallback is the patch out.
/// </summary>
public sealed record ActListsSettings(bool OwnNameAsKey, IReadOnlyList<ActListLevel> Levels)
{
    public static ActListsSettings None { get; } = new(false, Array.Empty<ActListLevel>());

    /// <summary>True when nothing is added and the fallback is off: the patch is out.</summary>
    public bool IsEmpty => !OwnNameAsKey && Levels.Count == 0;
}

/// <summary>One level of an act's list as the boot pass will make it.</summary>
/// <param name="Name">The level's name.</param>
/// <param name="Block">Its block in bytes ((stored word + 0x450 + 1000) &amp; ~0x7F).</param>
/// <param name="Added">True for a level the patch added; false for one of the game's own.</param>
public sealed record ActListEntry(string Name, int Block, bool Added);

/// <summary>One act's list as <see cref="BgdaExecutable.GetActLists"/> reads it.</summary>
/// <param name="Act">1-4.</param>
/// <param name="Count">How many levels the list holds (its count word).</param>
/// <param name="ListAt">Where the list is.</param>
/// <param name="StockList">True when it is the game's own list in its own place.</param>
/// <param name="StretchStart">The start of the fourth pool's stretch the list is in (null for the game's own place).</param>
/// <param name="Entries">The levels, in order.</param>
/// <param name="Sum">The sum of the blocks.</param>
/// <param name="RoomUnderCap">202,112 less the sum.</param>
/// <param name="SlotsLeft">20 less the count.</param>
/// <param name="CountWordAt">The act's count word's address.</param>
/// <param name="PointerWordAt">The act's pointer word's address.</param>
public sealed record ActListAct(int Act, int Count, int ListAt, bool StockList, int? StretchStart, IReadOnlyList<ActListEntry> Entries,
    long Sum, long RoomUnderCap, int SlotsLeft, int CountWordAt, int PointerWordAt);

/// <summary>An act's budget as the settings would make it (<see cref="BgdaExecutable.ActListsBudget"/>); negative room means over the cap.</summary>
public sealed record ActListsBudgetRow(int Act, int Levels, long Sum, long RoomUnderCap, int SlotsLeft);

public partial class BgdaExecutable
{
    /// <summary>The patch's name in the patch notes and the New Areas tab.</summary>
    public const string ActListsName = "Saved state for new levels";

    /// <summary>The version of actlists.py the patch is (its constants are in BgdaActListsPatch.cs).</summary>
    public const string ActListsVersion = ActListsPatch.Version;

    /// <summary>The cap on an act's sum of blocks (it sizes the save file), the most levels an act keeps, the least block and its step.</summary>
    public const int ActListsCap = ActListsPatch.Cap, ActListsMaxLevels = ActListsPatch.MaxLevels, ActListsMinBlock = ActListsPatch.MinBlock,
        ActListsBlockStep = 128;

    /// <summary>The game's own level names in an act's list (act 1-4), in order.</summary>
    public static IReadOnlyList<string> ActListsStockNames(int act) => ActListsPatch.StockNames[act - 1];

    private sealed class ActListsRefused : Exception
    {
        /// <summary>True when the settings asked for are the trouble; false when the file is.</summary>
        public bool AboutSettings { get; }

        public ActListsRefused(string message, bool aboutSettings = false) : base(message) => AboutSettings = aboutSettings;
    }

    private sealed class ActListsActLayout
    {
        public int Stretch, ListAt, Entries, Need, Size;
        public List<(string Name, int At)> Names = new();
    }

    // ═══════════════════════════════ the settings ═══════════════════════════════

    /// <summary>
    /// Why these settings can't be written whatever the file is (actlists.py's parse_settings: an act that isn't 1-4, a name that
    /// isn't 1-8 of a-z 0-9 _, a stock level's name, a name twice, a block that isn't a multiple of 128 or is under 2,176), or null.
    /// The budget, the room and the file are <see cref="ActListsProblem"/>.
    /// </summary>
    public static string? ActListsSettingsProblem(ActListsSettings settings)
    {
        var seen = new HashSet<string>();
        var stock = ActListsPatch.StockNames.SelectMany(n => n).ToHashSet();
        foreach (var lv in settings.Levels)
        {
            if (lv.Act < 1 || lv.Act > 4) return $"A level's act must be 1, 2, 3 or 4, not {lv.Act}.";
            var name = lv.Name;
            if (name == null || name.Length is < 1 or > 8 || !name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
                return $"The level name \"{name}\" must be 1 to 8 characters from a-z, 0-9 and _.";
            if (stock.Contains(name)) return $"The level name \"{name}\" is a stock level, which is in an act list already.";
            if (!seen.Add(name)) return $"The level name \"{name}\" appears twice.";
            if (lv.Block % ActListsBlockStep != 0) return $"{name}: the block {lv.Block} is not a multiple of {ActListsBlockStep}.";
            if (lv.Block < ActListsPatch.MinBlock) return $"{name}: the block {lv.Block} is under {ActListsPatch.MinBlock:N0}, the least a level's state needs.";
        }

        return null;
    }

    private static List<(string Name, int Block)>[] ActListsAddsOf(ActListsSettings settings)
    {
        var adds = Enumerable.Range(0, 4).Select(_ => new List<(string, int)>()).ToArray();
        // an act outside 1-4 is a settings problem (ActListsSettingsProblem), not something the budget can count
        foreach (var lv in settings.Levels.Where(l => l.Act is >= 1 and <= 4)) adds[lv.Act - 1].Add((lv.Name, lv.Block));
        return adds;
    }

    // ═══════════════════════════════ reading the file ═══════════════════════════════

    private bool ActListsFit =>
        Pool4InFile &&
        _data.Length > FileOffset(Math.Max(ActListsPatch.Words.Max(w => w.Va), ActListsPatch.NameFallbackHashed.Max(h => h.To))) + 4 &&
        ActListsPatch.Hashed.All(h => FileOffset(h.To) <= _data.Length);

    private static uint ActListsBlockOf(uint word) => unchecked((word + (uint)ActListsPatch.Add) & ~0x7Fu);

    /// <summary>The number (in <see cref="Pool4.Stretches"/>) of the stretch holding the address, or -1 (actlists.py's stretch_of).</summary>
    private static int ActListsStretchOf(long va)
    {
        for (var i = 0; i < Pool4.Stretches.Length; i++)
        {
            if (Pool4.Stretches[i].Start <= va && va < Pool4.Stretches[i].End) return i;
        }

        return -1;
    }

    private string ActListsNameAt(long va)
    {
        if (va < VaToFile || va - VaToFile >= _data.Length) throw new ActListsRefused($"A level name at 0x{va:X8} lies outside the file.");
        var raw = _data.AsSpan(FileOffset((int)va));
        var z = raw.IndexOf((byte)0);
        if (z < 0) throw new ActListsRefused($"The level name at 0x{va:X8} has no end.");
        return Encoding.Latin1.GetString(raw[..z]);
    }

    /// <summary>0 the game's two words, 1 the patch's, 2 neither.</summary>
    private int ActListsNameState()
    {
        var w1 = VaWord(ActListsPatch.NameWord1);
        var w2 = VaWord(ActListsPatch.NameWord2);
        if (w1 == ActListsPatch.StockNameWord1 && w2 == ActListsPatch.StockNameWord2) return 0;
        return w1 == ActListsPatch.OwnNameWord1 && w2 == ActListsPatch.OwnNameWord2 ? 1 : 2;
    }

    private string ActListsSha(int from, int to) =>
        Convert.ToHexString(SHA256.HashData(_data.AsSpan(FileOffset(from), to - from))).ToLowerInvariant();

    /// <summary>
    /// What each act's list holds, read from the file as it is (names and the stored words), with no check that it is anything the
    /// patch writes; throws <see cref="ActListsRefused"/> when a list can't be read at all.
    /// </summary>
    private (int Count, int Ptr, List<(string Name, uint Word)> Levels)[] ActListsDecode()
    {
        var acts = new (int, int, List<(string, uint)>)[4];
        for (var k = 0; k < 4; k++)
        {
            var n = VaWord(ActListsPatch.Counts + 4 * k);
            var p = VaWord(ActListsPatch.Pointers + 4 * k);
            if (n > ActListsPatch.MaxLevels)
                throw new ActListsRefused($"Act {k + 1}'s count word holds {n}: the game keeps at most {ActListsPatch.MaxLevels} levels in an act.");
            if (p < VaToFile || (long)p - VaToFile + 8L * n > _data.Length)
                throw new ActListsRefused($"Act {k + 1}'s pointer word holds 0x{p:X8}, which isn't a list in this file.");
            var levels = new List<(string, uint)>();
            for (var j = 0; j < n; j++)
                levels.Add((ActListsNameAt(VaWord((int)p + 8 * j)), VaWord((int)p + 8 * j + 4)));
            acts[k] = ((int)n, (int)p, levels);
        }

        return acts;
    }

    /// <summary>actlists.py's take_out on this copy: each act's list put back (its stretch given the game's bytes, its count and pointer
    /// the stock values) and the fallback's words the game's. Refuses what is neither stock nor this patch's.</summary>
    private void ActListsTakeOut()
    {
        for (var k = 0; k < 4; k++)
        {
            var n = VaWord(ActListsPatch.Counts + 4 * k);
            var p = VaWord(ActListsPatch.Pointers + 4 * k);
            if (p == ActListsPatch.StockPointers[k])
            {
                if (n != ActListsPatch.StockCounts[k])
                    throw new ActListsRefused($"Act {k + 1}'s pointer is the game's but its count is {n}, not the game's {ActListsPatch.StockCounts[k]}.");
                continue;
            }

            var i = ActListsStretchOf(p);
            if (i < 0 || !ActListsPatch.Candidates.Contains(i))
                throw new ActListsRefused($"Act {k + 1}'s pointer (0x{p:X8}) is neither the game's list nor in a stretch of this patch's.");
            Pool4Original(Pool4.Stretches[i].Start).CopyTo(_data, FileOffset(Pool4.Stretches[i].Start));
            WriteU32(FileOffset(ActListsPatch.Counts + 4 * k), (uint)ActListsPatch.StockCounts[k]);
            WriteU32(FileOffset(ActListsPatch.Pointers + 4 * k), (uint)ActListsPatch.StockPointers[k]);
        }

        if (ActListsNameState() == 1)
        {
            WriteU32(FileOffset(ActListsPatch.NameWord1), ActListsPatch.StockNameWord1);
            WriteU32(FileOffset(ActListsPatch.NameWord2), ActListsPatch.StockNameWord2);
        }
    }

    /// <summary>A hashed range's name without the address range some of them carry (the message adds the range itself).</summary>
    private static string ActListsLabel(string name) => name.Contains(" (0x", StringComparison.Ordinal) ? name[..name.IndexOf(" (0x", StringComparison.Ordinal)] : name;

    /// <summary>actlists.py's check_stock on a file with the patch out: the game's code, lists and names where the patch depends on them.</summary>
    private void ActListsCheckStock(bool own)
    {
        if (!ActListsFit) throw new ActListsRefused("The file is too short to be this game's executable.");
        foreach (var (va, word) in ActListsPatch.Words)
        {
            if (VaWord(va) != word)
                throw new ActListsRefused($"The game's code at 0x{va:X8} holds {VaWord(va):X8}, not the game's own {word:X8}: another patch " +
                                          "has changed it, or this isn't the game's executable.");
        }

        for (var k = 0; k < 4; k++)
        {
            if (VaWord(ActListsPatch.Counts + 4 * k) != ActListsPatch.StockCounts[k] ||
                VaWord(ActListsPatch.Pointers + 4 * k) != ActListsPatch.StockPointers[k])
                throw new ActListsRefused($"Act {k + 1}'s count and pointer words aren't the game's.");
        }

        foreach (var (name, from, to, sha) in ActListsPatch.Hashed)
        {
            if (ActListsSha(from, to) != sha)
                throw new ActListsRefused($"{ActListsLabel(name)} (0x{from:X8}-0x{to - 1:X8}) isn't the game's own bytes: another patch has changed it, or this isn't " +
                                          "the game's executable.");
        }

        for (var k = 0; k < 4; k++)
        {
            var got = Enumerable.Range(0, ActListsPatch.StockCounts[k]).Select(j => ActListsNameAt(VaWord(ActListsPatch.StockPointers[k] + 8 * j))).ToList();
            if (!got.SequenceEqual(ActListsPatch.StockNames[k]))
                throw new ActListsRefused($"Act {k + 1}'s list of level names isn't the game's.");
        }

        if (!own) return;
        if (ActListsNameState() != 0)
            throw new ActListsRefused($"The two words at 0x{ActListsPatch.NameWord1:X8} and 0x{ActListsPatch.NameWord2:X8} (the save/load screen's area-name " +
                                      "function) are neither the game's nor this patch's.");
        foreach (var (name, from, to, sha) in ActListsPatch.NameFallbackHashed)
        {
            if (ActListsSha(from, to) != sha)
                throw new ActListsRefused($"{ActListsLabel(name)} (0x{from:X8}-0x{to - 1:X8}) isn't the game's own bytes, so the name fallback can't go in.");
        }
    }

    /// <summary>actlists.py's budget_check: the sums the acts would have; refuses over 20 levels, over the cap, or a largest sum that isn't the cap.</summary>
    private long[] ActListsBudgetCheck(List<(string Name, int Block)>[] adds)
    {
        var sums = new long[4];
        for (var k = 0; k < 4; k++)
        {
            long baseSum = 0;
            for (var j = 0; j < ActListsPatch.StockCounts[k]; j++)
                baseSum += ActListsBlockOf(VaWord(ActListsPatch.StockPointers[k] + 8 * j + 4));
            var s = baseSum + adds[k].Sum(a => (long)a.Block);
            var n = ActListsPatch.StockCounts[k] + adds[k].Count;
            if (n > ActListsPatch.MaxLevels)
                throw new ActListsRefused($"Act {k + 1} would have {n} levels; the game keeps at most {ActListsPatch.MaxLevels}.", aboutSettings: true);
            if (s > ActListsPatch.Cap)
                throw new ActListsRefused($"Act {k + 1}'s blocks would add up to {s:N0}, {s - ActListsPatch.Cap:N0} over the {ActListsPatch.Cap:N0} the save file is " +
                                          "sized for (the largest act's sum). Acts 1 and 2 are at it already, so a level can only go into Act 3 or Act 4.", aboutSettings: true);
            sums[k] = s;
        }

        if (sums.Max() != ActListsPatch.Cap)
            throw new ActListsRefused($"The largest act's sum would be {sums.Max():N0}, not {ActListsPatch.Cap:N0}.");
        return sums;
    }

    /// <summary>Where an act's list (its entries) and its added levels' names go in the stretch <paramref name="i"/>: the list at the start, the names after it.</summary>
    private static ActListsActLayout ActListsLayoutIn(int i, int entries, int need, List<(string Name, int Block)> added)
    {
        var (start, end, _) = Pool4.Stretches[i];
        var layout = new ActListsActLayout { Stretch = i, ListAt = start, Entries = entries, Need = need, Size = end - start };
        var at = start + 8 * entries;
        foreach (var (name, _) in added)
        {
            layout.Names.Add((name, at));
            at += Rnd4(name.Length + 1);
        }

        return layout;
    }

    /// <summary>
    /// The layout a file already has, from its pointer words: each act that has levels of the patch's has its list at the start of one of
    /// the candidate stretches, no two acts in the same one, and it holds the list and the names. The stretch an act was put in depends on
    /// what was free when it was written (More shop items' texts may have held an earlier candidate then and have gone since), so reading
    /// doesn't run the placement rule again; writing does, as actlists.py does.
    /// </summary>
    private Dictionary<int, ActListsActLayout> ActListsLayoutOfFile(List<(string Name, int Block)>[] adds, int[] pointers)
    {
        var used = new HashSet<int>();
        var result = new Dictionary<int, ActListsActLayout>();
        for (var k = 0; k < 4; k++)
        {
            if (adds[k].Count == 0) continue;
            var i = ActListsStretchOf(pointers[k]);
            if (i < 0 || !ActListsPatch.Candidates.Contains(i) || Pool4.Stretches[i].Start != pointers[k])
                throw new ActListsRefused($"Act {k + 1}'s list (0x{pointers[k]:X8}) isn't at the start of one of the three stretches this patch uses.");
            if (!used.Add(i))
                throw new ActListsRefused($"Two acts' lists are in the stretch at 0x{Pool4.Stretches[i].Start:X8}.");
            var entries = ActListsPatch.StockCounts[k] + adds[k].Count;
            var need = 8 * entries + adds[k].Sum(a => Rnd4(a.Name.Length + 1));
            var (start, end, _) = Pool4.Stretches[i];
            if (end - start < need)
                throw new ActListsRefused($"Act {k + 1}'s list and names ({need} bytes) don't fit the stretch at 0x{start:X8} ({end - start} bytes).");
            result[k] = ActListsLayoutIn(i, entries, need, adds[k]);
        }

        return result;
    }

    /// <summary>actlists.py's layout on a copy with the patch out: where each changed act's list and names go.</summary>
    private Dictionary<int, ActListsActLayout> ActListsPlan(List<(string Name, int Block)>[] adds)
    {
        var taken = new HashSet<int>();
        var result = new Dictionary<int, ActListsActLayout>();
        for (var k = 0; k < 4; k++)
        {
            if (adds[k].Count == 0) continue;
            var entries = ActListsPatch.StockCounts[k] + adds[k].Count;
            var need = 8 * entries + adds[k].Sum(a => Rnd4(a.Name.Length + 1));
            var why = new List<string>();
            var placed = false;
            foreach (var i in ActListsPatch.Candidates)
            {
                var (start, end, _) = Pool4.Stretches[i];
                if (taken.Contains(i)) why.Add($"0x{start:X8} is taken by an earlier act");
                else if (Pool4StretchHolds(start) == Pool4Holds.Other) why.Add($"0x{start:X8} holds something else");
                else if (end - start < need) why.Add($"0x{start:X8} holds {end - start} bytes, {need} are needed");
                else
                {
                    taken.Add(i);
                    result[k] = ActListsLayoutIn(i, entries, need, adds[k]);
                    placed = true;
                    break;
                }
            }

            if (!placed)
                throw new ActListsRefused($"Act {k + 1}'s list and names ({need} bytes) fit in none of the unused stretches the patch may use: " +
                                          string.Join("; ", why) + ".", aboutSettings: !why.Any(w => w.EndsWith("holds something else")));
        }

        return result;
    }

    /// <summary>The bytes the patch writes for a plan, on a copy with the patch out (the stock lists are read from it).</summary>
    private List<(int At, byte[] Bytes)> ActListsWrites(List<(string Name, int Block)>[] adds, Dictionary<int, ActListsActLayout> layout, bool own)
    {
        var writes = new List<(int, byte[])>();
        foreach (var (k, L) in layout.OrderBy(x => x.Key))
        {
            var list = new List<byte>();
            for (var j = 0; j < ActListsPatch.StockCounts[k]; j++)
            {
                list.AddRange(BitConverter.GetBytes(VaWord(ActListsPatch.StockPointers[k] + 8 * j)));
                list.AddRange(BitConverter.GetBytes(VaWord(ActListsPatch.StockPointers[k] + 8 * j + 4)));
            }

            foreach (var (name, block) in adds[k])
            {
                list.AddRange(BitConverter.GetBytes((uint)L.Names.First(n => n.Name == name).At));
                list.AddRange(BitConverter.GetBytes(unchecked((uint)(block - ActListsPatch.Add))));
            }

            writes.Add((L.ListAt, list.ToArray()));
            foreach (var (name, at) in L.Names)
            {
                var b = new byte[Rnd4(name.Length + 1)];
                Encoding.ASCII.GetBytes(name).CopyTo(b, 0);
                writes.Add((at, b));
            }

            writes.Add((ActListsPatch.Counts + 4 * k, BitConverter.GetBytes((uint)L.Entries)));
            writes.Add((ActListsPatch.Pointers + 4 * k, BitConverter.GetBytes((uint)L.ListAt)));
        }

        if (own)
        {
            writes.Add((ActListsPatch.NameWord1, BitConverter.GetBytes(ActListsPatch.OwnNameWord1)));
            writes.Add((ActListsPatch.NameWord2, BitConverter.GetBytes(ActListsPatch.OwnNameWord2)));
        }

        return writes;
    }

    /// <summary>
    /// Reads the patch back: the four lists as the file has them and, when the patch is in, a check that the file is what WorldExplorer
    /// would write for the levels it holds (the stock entries first, the names and words where the placement rule puts them, the
    /// rest of every stretch it uses the game's bytes or a test build's tripwires, the game's code and lists as the patch needs them).
    /// Returns whether it is in, the settings it holds and the fourth pool stretches it uses; throws <see cref="ActListsRefused"/> with a
    /// sentence when the file isn't something it recognizes.
    /// </summary>
    private (bool Installed, ActListsSettings Settings, int[] Used) ActListsRead()
    {
        if (!ActListsFit) throw new ActListsRefused("The file is too short to be this game's executable.");
        var name = ActListsNameState();
        if (name == 2)
            throw new ActListsRefused($"The two words at 0x{ActListsPatch.NameWord1:X8} and 0x{ActListsPatch.NameWord2:X8} (the save/load screen's area-name " +
                                      "function) are neither the game's nor this patch's: something else has changed them.");
        var acts = ActListsDecode();
        var installed = name == 1;
        for (var k = 0; k < 4; k++)
        {
            if (acts[k].Ptr == ActListsPatch.StockPointers[k])
            {
                if (acts[k].Count != ActListsPatch.StockCounts[k])
                    throw new ActListsRefused($"Act {k + 1}'s pointer is the game's but its count is {acts[k].Count}, not the game's {ActListsPatch.StockCounts[k]}.");
                continue;
            }

            var i = ActListsStretchOf(acts[k].Ptr);
            if (i < 0 || !ActListsPatch.Candidates.Contains(i))
                throw new ActListsRefused($"Act {k + 1}'s pointer (0x{acts[k].Ptr:X8}) is neither the game's list nor in a stretch of this patch's.");
            if (acts[k].Count <= ActListsPatch.StockCounts[k])
                throw new ActListsRefused($"Act {k + 1}'s list has no level of this patch's: it is {acts[k].Count} long, the game's is {ActListsPatch.StockCounts[k]}.");
            installed = true;
        }

        if (!installed) return (false, ActListsSettings.None, Array.Empty<int>());

        var levels = new List<ActListLevel>();
        for (var k = 0; k < 4; k++)
        {
            for (var j = ActListsPatch.StockCounts[k]; j < acts[k].Count; j++)
                levels.Add(new ActListLevel(k + 1, acts[k].Levels[j].Name, (int)ActListsBlockOf(acts[k].Levels[j].Word)));
        }

        var settings = new ActListsSettings(name == 1, levels);
        const string notAsWritten = "The act lists in the file aren't as WorldExplorer writes them: ";
        if (ActListsSettingsProblem(settings) is { } bad) throw new ActListsRefused(notAsWritten + bad);
        var work = new BgdaExecutable((byte[])_data.Clone(), FilePath);
        work.ActListsTakeOut();
        List<(int At, byte[] Bytes)> writes;
        Dictionary<int, ActListsActLayout> layout;
        try
        {
            work.ActListsCheckStock(settings.OwnNameAsKey);
            var adds = ActListsAddsOf(settings);
            work.ActListsBudgetCheck(adds);
            layout = work.ActListsLayoutOfFile(adds, acts.Select(a => a.Ptr).ToArray());
            writes = work.ActListsWrites(adds, layout, settings.OwnNameAsKey);
        }
        catch (ActListsRefused e)
        {
            throw new ActListsRefused(notAsWritten + e.Message);
        }

        foreach (var (at, bytes) in writes)
        {
            if (!BytesAre(at, bytes))
                throw new ActListsRefused($"{notAsWritten}the bytes at 0x{at:X8} aren't what WorldExplorer writes for the levels the file holds " +
                                          "(something else has changed them, or they were made some other way).");
        }

        foreach (var (_, L) in layout)
        {
            var (start, end, _) = Pool4.Stretches[L.Stretch];
            var game = Pool4Original(start);
            var trip = Pool4Tripwire(start);
            var isGame = true;
            var isTrip = true;
            for (var b = 0; b < end - start; b++)
            {
                if (writes.Any(w => start + b >= w.At && start + b < w.At + w.Bytes.Length)) continue;
                var have = _data[FileOffset(start + b)];
                isGame &= have == game[b];
                isTrip &= have == trip[b];
            }

            if (!isGame && !isTrip)
                throw new ActListsRefused($"{notAsWritten}the part of the stretch at 0x{start:X8} that the lists don't use holds something other than the " +
                                          "game's bytes: another patch has written in it.");
        }

        return (true, settings, layout.Values.Select(l => l.Stretch).OrderBy(i => i).ToArray());
    }

    /// <summary>Whether the patch is in: Off, On or Unrecognized; <paramref name="detail"/> says what was found, in a sentence.</summary>
    public ActListsState GetActListsState(out string detail)
    {
        try
        {
            var (installed, settings, _) = ActListsRead();
            if (!installed)
            {
                detail = "Not in this executable: the four act lists are the game's, and a level in none of them starts fresh every time it is entered.";
                return ActListsState.Off;
            }

            var parts = new List<string>();
            if (settings.Levels.Count > 0)
                parts.Add($"{settings.Levels.Count} level{(settings.Levels.Count == 1 ? "" : "s")} added to the act lists " +
                          $"({string.Join(", ", settings.Levels.Select(l => $"{l.Name} in Act {l.Act}"))})");
            if (settings.OwnNameAsKey) parts.Add("a level's own name as its name on the save/load screen when the game has none for it");
            detail = $"In ({ActListsVersion}, in game code nothing runs): {string.Join("; ", parts)}.";
            return ActListsState.On;
        }
        catch (ActListsRefused e)
        {
            detail = e.Message;
            return ActListsState.Unrecognized;
        }
    }

    public ActListsState GetActListsState() => GetActListsState(out _);

    /// <summary>True when the act lists patch is in, as WorldExplorer writes it.</summary>
    public bool HasActLists => GetActListsState() == ActListsState.On;

    /// <summary>
    /// The four acts' lists as the boot pass will make them: each level's name and block, the act's sum, the room left under
    /// 202,112 and the slots left of 20, where the list is and which levels were added. Works on a file with or without the patch;
    /// throws <see cref="InvalidOperationException"/> when the file is <see cref="ActListsState.Unrecognized"/>.
    /// </summary>
    public IReadOnlyList<ActListAct> GetActLists()
    {
        try
        {
            ActListsRead();
            var acts = ActListsDecode();
            var list = new List<ActListAct>();
            for (var k = 0; k < 4; k++)
            {
                var entries = acts[k].Levels.Select((l, j) => new ActListEntry(l.Name, (int)ActListsBlockOf(l.Word),
                    !(j < ActListsPatch.StockCounts[k] && l.Name == ActListsPatch.StockNames[k][j]))).ToList();
                var sum = entries.Sum(e => (long)e.Block);
                var stock = acts[k].Ptr == ActListsPatch.StockPointers[k];
                var stretch = stock ? (int?)null : Pool4.Stretches[ActListsStretchOf(acts[k].Ptr)].Start;
                list.Add(new ActListAct(k + 1, acts[k].Count, acts[k].Ptr, stock, stretch, entries, sum, ActListsPatch.Cap - sum,
                    ActListsPatch.MaxLevels - acts[k].Count, ActListsPatch.Counts + 4 * k, ActListsPatch.Pointers + 4 * k));
            }

            return list;
        }
        catch (ActListsRefused e)
        {
            throw new InvalidOperationException("The act lists can't be read: " + e.Message);
        }
    }

    /// <summary>The levels the patch added and whether the fallback is in, as the file has them (nothing when Off).</summary>
    public ActListsSettings GetActListsSettings()
    {
        try
        {
            return ActListsRead().Settings;
        }
        catch (ActListsRefused e)
        {
            throw new InvalidOperationException("The act lists can't be read: " + e.Message);
        }
    }

    /// <summary>The fourth pool's stretches the patch uses in this file, as their starts (none when it isn't in or isn't recognized).</summary>
    public IReadOnlyList<int> ActListsStretches()
    {
        try
        {
            return ActListsRead().Used.Select(i => Pool4.Stretches[i].Start).ToList();
        }
        catch (ActListsRefused)
        {
            return Array.Empty<int>();
        }
    }

    /// <summary>The bytes of pool 4 the patch takes in this file (the stretches it uses, whole: other patches treat them as taken).</summary>
    public int ActListsBytes => ActListsStretches().Sum(s => Pool4End(s) - s);

    /// <summary>
    /// What each act would hold with these settings added to the game's own lists: levels, sum of blocks, room under 202,112
    /// (negative when over) and slots left of 20. No refusals; null when the game's lists can't be read from this file.
    /// </summary>
    public IReadOnlyList<ActListsBudgetRow>? ActListsBudget(ActListsSettings settings)
    {
        if (!ActListsFit) return null;
        var adds = ActListsAddsOf(settings);
        try
        {
            return Enumerable.Range(0, 4).Select(k =>
            {
                long sum = adds[k].Sum(a => (long)a.Block);
                for (var j = 0; j < ActListsPatch.StockCounts[k]; j++)
                    sum += ActListsBlockOf(VaWord(ActListsPatch.StockPointers[k] + 8 * j + 4));
                var n = ActListsPatch.StockCounts[k] + adds[k].Count;
                return new ActListsBudgetRow(k + 1, n, sum, ActListsPatch.Cap - sum, ActListsPatch.MaxLevels - n);
            }).ToList();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // ═══════════════════════════════ writing ═══════════════════════════════

    /// <summary>
    /// What the file would be with these settings (actlists.py's install, or its remove for none): the patch that is in is taken out
    /// first. Throws <see cref="ActListsRefused"/> and changes nothing when the settings or the file can't do it.
    /// </summary>
    private byte[] ActListsApply(ActListsSettings settings)
    {
        if (ActListsSettingsProblem(settings) is { } bad) throw new ActListsRefused(bad, aboutSettings: true);
        var (installed, _, _) = ActListsRead();
        var work = new BgdaExecutable((byte[])_data.Clone(), FilePath);
        if (installed) work.ActListsTakeOut();
        if (settings.IsEmpty) return work._data;
        work.ActListsCheckStock(settings.OwnNameAsKey);
        var adds = ActListsAddsOf(settings);
        work.ActListsBudgetCheck(adds);
        var layout = work.ActListsPlan(adds);
        foreach (var (at, bytes) in work.ActListsWrites(adds, layout, settings.OwnNameAsKey)) bytes.CopyTo(work._data, FileOffset(at));
        return work._data;
    }

    /// <summary>
    /// Why these settings can't be written to this file (the settings, an act over its budget, no free stretch, a file that isn't
    /// recognized), or null. Empty settings take the patch out: only a file that isn't recognized can't.
    /// </summary>
    public string? ActListsProblem(ActListsSettings settings)
    {
        try
        {
            ActListsApply(settings);
            return null;
        }
        catch (ActListsRefused e)
        {
            return e.Message;
        }
    }

    /// <summary>
    /// Why the act lists can't be put in at all (the file is <see cref="ActListsState.Off"/> but isn't the game's where the patch
    /// depends on it, or no stretch is free; or the file isn't recognized), or null when they can or are in: the same check as for one
    /// level in Act 3 with the least block.
    /// </summary>
    public string? ActListsCantGoIn()
    {
        var state = GetActListsState(out var detail);
        return state switch
        {
            ActListsState.Unrecognized => detail,
            ActListsState.Off => ActListsProblem(new ActListsSettings(false, new[] { new ActListLevel(3, "a", ActListsPatch.MinBlock) })),
            _ => null
        };
    }

    /// <summary>
    /// Puts the act lists in with these settings, or changes them (the patch that is in is taken out first); nothing added and no
    /// fallback takes the patch out and gives every stretch it used the game's bytes back. Throws <see cref="ArgumentException"/> for
    /// settings that can't be written (a bad name, a block that isn't allowed, an act over its budget) and
    /// <see cref="InvalidOperationException"/> when the file isn't recognized or has no free stretch; in both cases nothing is written.
    /// </summary>
    public void SetActLists(ActListsSettings settings)
    {
        byte[] result;
        try
        {
            result = ActListsApply(settings);
        }
        catch (ActListsRefused e) when (e.AboutSettings)
        {
            throw new ArgumentException(e.Message);
        }
        catch (ActListsRefused e)
        {
            throw new InvalidOperationException("The act lists can't be written: " + e.Message);
        }

        result.CopyTo(_data, 0);
    }

    /// <summary>Takes the act lists out (Off does nothing).</summary>
    public void RemoveActLists() => SetActLists(ActListsSettings.None);
}
