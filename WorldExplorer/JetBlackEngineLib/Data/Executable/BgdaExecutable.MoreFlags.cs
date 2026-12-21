// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.MoreFlags.cs
//
// More story flags (SLES_506.72, PAL): up to 45 flags with names of their own after the game's 115, kept in the save like
// the game's: the most the save has room for without changing its size. What is written is moreflags.py "flags2", byte
// for byte (21 December 2026; run in emulation, not yet played). Its first version, "flags1" (up to 20), was played in
// the game on 19 December 2026 (Pete, Crypt 1: the levers set quest01, the door reads it, it stays set through a crystal
// save, quitting and loading, and a new game clears it); an executable that has it is read (state Outdated), and becomes
// flags2 when its flags are changed. BgdaMoreFlagsPatch.cs is made from the two tools.
//
// The game keeps its flags in one table of 115 {name, value} pairs at 0x002ACBB0, which can't grow where it is. Only
// four functions touch it: set by name (FUN_00189900), get by name (FUN_00189998), copy entry n (FUN_00189A30, the
// save) and clear all (FUN_00189A90, a new game). Everything else (dialogue @flag and #flag, key= and action=,
// deathScript=, setv/getv/addv, exclamation=) goes through the first two by name. flags2:
//   - every table ends with {0, link}: the next table, or 0 after the last. The game's ends with {0, 0}; its link
//     (0x002ACF4C, which nothing else reads) is made the first new table's address;
//   - the first two words of each function become a jump to new code and a nop: code A (0x0020ECC4: FIND, SET, GET) and
//     code B (0x0020B4FC: IDX, CLR) walk the tables from the game's along the links, with the same results for every one
//     of the game's names;
//   - the data stretches (0x00207CD0, 0x002070A4, 0x00211C24, 0x001E1328, 0x001EE678, 0x001F3D24) hold the new tables,
//     one at the start of each until every flag has an entry (21, 21, then 3 for 45), and after them the names, byte by
//     byte, each in the first stretch with room (644 bytes for 45 flags: names of up to 12 characters always fit).
// flags1 has one new table (0x00207CD0), code that goes on from the game's table into it, and the names 4-aligned in the
// other five.
//
// The save writes the new flags after the game's in the room its fixed part already has (three-player builds keep player
// 3 apart, so the same) and the load sets them back by name: a save made with flags1 keeps its flags, an older executable
// loading a newer save ignores names it doesn't know, a newer one loading an older save leaves the new flags as they
// were. A renamed flag is a new one: a save that had the old name set loses it.
//
// WHERE IT GOES. Eight stretches of the feats patch's second pool (game code nothing runs), the same for both versions,
// which version 26, the mini beholders, Wisdom & Charisma and "who may use it" leave free. Each holds the game's bytes or
// the feats pool's tripwire for it until the patch writes it; taking it out puts the game's bytes in every stretch it
// used. The feats patch leaves all eight alone while this is in (PoolIsGame, RestorePool), so either can be put in or
// taken out with the other in; later feats versions must keep them free.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has more story flags (moreflags.py "flags2").</summary>
public enum MoreFlagsState
{
    /// <summary>Not in: the game's own 115 flags only. It can be put in unless <see cref="BgdaExecutable.MoreFlagsCantGoIn"/> says why not.</summary>
    Off,

    /// <summary>In, as WorldExplorer and moreflags.py write it.</summary>
    On,

    /// <summary>In, as the first version (flags1, up to 20 flags) writes it: its flags are read, and changing them writes the present one.</summary>
    Outdated,

    /// <summary>Something else is where the patch goes, or the game's flag code isn't as the patch expects: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

public partial class BgdaExecutable
{
    /// <summary>What the patch is called on the tab and in the patch notes.</summary>
    public const string MoreFlagsName = "More story flags";

    /// <summary>The version WorldExplorer writes, as moreflags.py names it.</summary>
    public const string MoreFlagsVersion = MoreFlagsPatch.Version;

    /// <summary>How many new flags it holds.</summary>
    public const int MoreFlagsMax = MoreFlagsPatch.MaxFlags;

    /// <summary>The longest name (the save copies a name into 32 bytes).</summary>
    public const int MoreFlagsNameMax = MoreFlagsPatch.NameMax;

    /// <summary>The game's own flags.</summary>
    public const int StoryFlagCount = MoreFlagsPatch.TableCount;

    /// <summary>The most new flags the save's fixed part has room for with two heroes, without changing its size.</summary>
    public static int MoreFlagsSaveMost => (MoreFlagsPatch.SaveFixed - MoreFlagsPatch.SaveBeforeFlagsTwoHeroes) / MoreFlagsPatch.SaveFlagBytes -
                                           StoryFlagCount - 1;

    /// <summary>The bytes of the feats pool kept for it while it is in (its eight stretches).</summary>
    public static int MoreFlagsBytes => MoreFlagsPatch.Stretches.Sum(s => s.Size);

    /// <summary>How many of the feats pool's stretches it keeps.</summary>
    public static int MoreFlagsStretchCount => MoreFlagsPatch.Stretches.Length;

    /// <summary>The names moreflags.py uses when it is given none: quest01 to quest45.</summary>
    public static IReadOnlyList<string> MoreFlagsDefaultNames { get; } =
        Enumerable.Range(1, MoreFlagsPatch.MaxFlags).Select(i => $"quest{i:00}").ToArray();

    private static readonly Lazy<byte[]> FlagsCodeA = new(() => Convert.FromBase64String(MoreFlagsPatch.CodeABase64));
    private static readonly Lazy<byte[]> FlagsCodeB = new(() => Convert.FromBase64String(MoreFlagsPatch.CodeBBase64));
    private static readonly Lazy<byte[]> Flags1CodeA = new(() => Convert.FromBase64String(MoreFlags1Patch.CodeABase64));
    private static readonly Lazy<byte[]> Flags1CodeB = new(() => Convert.FromBase64String(MoreFlags1Patch.CodeBBase64));
    private static readonly Lazy<byte[]> FlagsFunctions = new(() => Convert.FromBase64String(MoreFlagsPatch.FunctionsBase64));
    private static readonly Lazy<byte[]> FlagsTable = new(() => Convert.FromBase64String(MoreFlagsPatch.TableBase64));
    private static readonly Lazy<byte[]> FlagsStrcmp = new(() => Convert.FromBase64String(MoreFlagsPatch.StrcmpBase64));
    private static readonly Lazy<byte[]> FlagsStrcpy = new(() => Convert.FromBase64String(MoreFlagsPatch.StrcpyBase64));

    /// <summary>moreflags.py reads a file shorter than this as not the game's.</summary>
    private const int MoreFlagsShortest = 0x00325000;

    private bool MoreFlagsFits => _data.Length >= FileOffset(MoreFlagsShortest);

    // ═══════════════════════════════ reading ═══════════════════════════════

    /// <summary>
    /// Whether more story flags are in: Off, On, Outdated or Unrecognized; <paramref name="detail"/> says what was found, in a sentence or two.
    /// </summary>
    public MoreFlagsState GetMoreFlagsState(out string detail)
    {
        var (state, flags, why) = MoreFlagsRead();
        detail = state switch
        {
            MoreFlagsState.Off => $"Not in: the game's own {StoryFlagCount} story flags only.",
            MoreFlagsState.On => $"In ({MoreFlagsPatch.Version}): {flags!.Count} new story flag{(flags.Count == 1 ? "" : "s")} after the game's " +
                                 $"{StoryFlagCount}, kept in the save like the game's own.",
            MoreFlagsState.Outdated => $"In ({MoreFlags1Patch.Version}, the first version, up to {MoreFlags1Patch.MaxFlags}): {flags!.Count} new story " +
                                       $"flag{(flags.Count == 1 ? "" : "s")} after the game's {StoryFlagCount}, kept in the save like the game's own. " +
                                       $"Changing them writes {MoreFlagsPatch.Version}, up to {MoreFlagsPatch.MaxFlags}; saves keep their flags.",
            _ => $"Not recognized: {why} WorldExplorer leaves it alone."
        };
        return state;
    }

    public MoreFlagsState GetMoreFlagsState() => MoreFlagsRead().State;

    /// <summary>True when more story flags are in, in either version.</summary>
    public bool HasMoreFlags => GetMoreFlagsState() is MoreFlagsState.On or MoreFlagsState.Outdated;

    /// <summary>The new flags' names in the order the save keeps them; empty when the patch isn't in (or isn't recognized).</summary>
    public IReadOnlyList<string> GetMoreFlags()
    {
        return MoreFlagsRead().Flags ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <summary>
    /// The game's own flags as this file's table names them, in table order (karneDead is in it twice: the game finds the first),
    /// or null when the table isn't the game's.
    /// </summary>
    public IReadOnlyList<string>? GetStoryFlagNames()
    {
        if (!MoreFlagsFits || !MoreFlagsTableIsGame()) return null;
        var names = new List<string>(StoryFlagCount);
        for (var i = 0; i < StoryFlagCount; i++)
        {
            if (FlagsCString(ReadU32(FileOffset(MoreFlagsPatch.Table) + 8 * i), int.MaxValue) is not { } name) return null;
            names.Add(name);
        }

        return names;
    }

    /// <summary>The game's flag table and its end mark are the game's, but for the end mark's link, which the patch sets.</summary>
    private bool MoreFlagsTableIsGame()
    {
        const int size = MoreFlagsPatch.Link - MoreFlagsPatch.Table;
        return FlagsTable.Value.Length == size + 4 && _data.AsSpan(FileOffset(MoreFlagsPatch.Table), size).SequenceEqual(FlagsTable.Value.AsSpan(0, size));
    }

    /// <summary>The text at <paramref name="va"/> up to its zero (Latin-1), at most <paramref name="max"/> characters; null when there is none.</summary>
    private string? FlagsCString(uint va, int max)
    {
        if (va < VaToFile) return null;
        var at = FileOffset((int)va);
        if (at >= _data.Length) return null;
        var limit = (int)Math.Min((long)at + max + 1, _data.Length);
        var end = Array.IndexOf(_data, (byte)0, at, limit - at);
        return end < 0 ? null : Encoding.Latin1.GetString(_data, at, end - at);
    }

    /// <summary>moreflags.py's read(): the state, the new flags when On or Outdated, and why when Unrecognized.</summary>
    private (MoreFlagsState State, List<string>? Flags, string Why) MoreFlagsRead()
    {
        static (MoreFlagsState, List<string>?, string) No(string why) => (MoreFlagsState.Unrecognized, null, why);

        if (!MoreFlagsFits) return No("the file is too short to be the game's executable.");
        if (!MoreFlagsTableIsGame()) return No($"the flag table at 0x{MoreFlagsPatch.Table:X8} isn't the game's.");
        var link = ReadU32(FileOffset(MoreFlagsPatch.Link));
        if (link == 0 && MoreFlagsPatch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Game))
        {
            return BytesAre(MoreFlagsPatch.FunctionsStart, FlagsFunctions.Value)
                ? (MoreFlagsState.Off, null, "")
                : No($"the flag functions at 0x{MoreFlagsPatch.FunctionsStart:X8}-0x{MoreFlagsPatch.FunctionsEnd - 1:X8} aren't the game's.");
        }

        var first = link == 0 && MoreFlags1Patch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Patched);
        if (!first && !MoreFlagsPatch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Patched))
            return No($"the first words of the flag functions and the flag table's link are neither the game's, {MoreFlags1Patch.Version}'s " +
                      $"nor {MoreFlagsPatch.Version}'s.");
        var rest = (byte[])FlagsFunctions.Value.Clone();
        foreach (var (va, _, patched) in first ? MoreFlags1Patch.Hooks : MoreFlagsPatch.Hooks)
        {
            if (va < MoreFlagsPatch.FunctionsEnd) BitConverter.GetBytes(patched).CopyTo(rest, va - MoreFlagsPatch.FunctionsStart);
        }

        if (!BytesAre(MoreFlagsPatch.FunctionsStart, rest)) return No("the flag functions have changes this patch doesn't make.");

        var flags = new List<string>();
        if ((first ? MoreFlags1Names(flags) : MoreFlags2Names(flags)) is { } wrong) return No(wrong);
        if (MoreFlagsNamesProblem(flags, first) is { } bad) return No("the new flags read back as invalid: " + bad);
        var layout = MoreFlagsLayoutOf(flags, first)!; // they fit: MoreFlagsNamesProblem says so
        foreach (var (start, size, _) in MoreFlagsPatch.Stretches)
        {
            if (layout.TryGetValue(start, out var bytes))
            {
                if (!BytesAre(start, bytes)) return No($"the stretch at 0x{start:X8} isn't as this patch writes it for those flags.");
            }
            else if (!MoreFlagsStretchFree(start, size))
            {
                return No($"the stretch at 0x{start:X8}, which this patch may use, holds something else.");
            }
        }

        return (first ? MoreFlagsState.Outdated : MoreFlagsState.On, flags, "");
    }

    /// <summary>Reads flags2's names into <paramref name="flags"/>, along the tables' links; why it can't, or null.</summary>
    private string? MoreFlags2Names(List<string> flags)
    {
        var stretches = MoreFlagsPatch.DataStretches;
        var at = (uint)stretches[0].Start; // the link is a hook: checked
        for (var t = 0; at != 0; t++)
        {
            if (t >= stretches.Length || at != stretches[t].Start) return $"a table's link (0x{at:X8}) isn't where this patch puts its tables.";
            var ended = false;
            for (var i = 0; i < stretches[t].Size / 8; i++)
            {
                var entry = FileOffset(stretches[t].Start) + 8 * i;
                var p = ReadU32(entry);
                if (p == 0)
                {
                    at = ReadU32(entry + 4);
                    ended = true;
                    break;
                }

                if (flags.Count >= MoreFlagsPatch.MaxFlags) return $"there are more than {MoreFlagsPatch.MaxFlags} new flags.";
                if (MoreFlagsReadName(p, stretches, flags) is { } wrong) return wrong;
            }

            if (!ended) return $"the new table at 0x{at:X8} has no end mark.";
        }

        return null;
    }

    /// <summary>Reads flags1's names into <paramref name="flags"/>; why it can't, or null.</summary>
    private string? MoreFlags1Names(List<string> flags)
    {
        for (var i = 0; i < MoreFlags1Patch.NewTableSize / 8; i++)
        {
            var p = ReadU32(FileOffset(MoreFlags1Patch.NewTable) + 8 * i);
            if (p == 0) return null;
            if (MoreFlagsReadName(p, MoreFlags1Patch.NameStretches, flags) is { } wrong) return wrong;
        }

        return "the new table has no end mark.";
    }

    /// <summary>Adds the name at <paramref name="p"/>, which must start in one of <paramref name="room"/>; why it can't, or null.</summary>
    private string? MoreFlagsReadName(uint p, (int Start, int Size)[] room, List<string> flags)
    {
        if (!room.Any(s => s.Start <= p && p < s.Start + s.Size)) return $"a new flag's name pointer (0x{p:X8}) is outside the patch's room.";
        var at = FileOffset((int)p);
        var end = Array.IndexOf(_data, (byte)0, at, Math.Min(MoreFlagsPatch.NameMax + 1, _data.Length - at));
        if (end < 0) return $"the name at 0x{p:X8} has no end within {MoreFlagsPatch.NameMax} characters.";
        if (_data.AsSpan(at, end - at).IndexOfAnyInRange((byte)0x80, (byte)0xFF) >= 0) return $"the name at 0x{p:X8} isn't text.";
        flags.Add(Encoding.ASCII.GetString(_data, at, end - at));
        return null;
    }

    // ═══════════════════════════════ the names ═══════════════════════════════

    /// <summary>A name the game can keep: letters, digits and _, not starting with a digit (and up to <see cref="MoreFlagsNameMax"/>).</summary>
    private static bool IsFlagName(string name) =>
        name.Length > 0 && (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>
    /// Why <paramref name="names"/> can't be the new flags of this file (the first problem, in a sentence), or null: 1 to
    /// <see cref="MoreFlagsMax"/> names of letters, digits and _ (not starting with a digit), up to <see cref="MoreFlagsNameMax"/>
    /// characters, none of the game's own (in any capitals, as the file's table names them), none twice (in any capitals), and
    /// all of them in the room there is (<see cref="MoreFlagsNameRoom"/>).
    /// </summary>
    public string? MoreFlagsNamesProblem(IReadOnlyList<string> names) => MoreFlagsNamesProblem(names, false);

    /// <summary>The same for the present version or, with <paramref name="first"/>, for flags1.</summary>
    private string? MoreFlagsNamesProblem(IReadOnlyList<string> names, bool first)
    {
        var most = first ? MoreFlags1Patch.MaxFlags : MoreFlagsPatch.MaxFlags;
        if (names.Count == 0) return "There are no new flags (taking them all out takes the patch out).";
        if (names.Count > most) return $"There are {names.Count} new flags; this version holds at most {most}.";
        var stock = GetStoryFlagNames();
        if (stock == null) return $"The flag table at 0x{MoreFlagsPatch.Table:X8} isn't the game's.";
        var low = new HashSet<string>(stock.Select(s => s.ToLowerInvariant()));
        var seen = new HashSet<string>();
        foreach (var name in names)
        {
            if (name == null || !IsFlagName(name))
                return $"\"{name}\" isn't a name: use letters, digits and _, not starting with a digit.";
            if (name.Length > MoreFlagsPatch.NameMax)
                return $"\"{name}\" is {name.Length} characters; the game keeps at most {MoreFlagsPatch.NameMax}.";
            if (low.Contains(name.ToLowerInvariant()))
                return $"\"{name}\" is the game's own flag" + (stock.Contains(name) ? "." : $" ({stock.First(s => s.Equals(name, StringComparison.OrdinalIgnoreCase))}, in other capitals).");
            if (!seen.Add(name.ToLowerInvariant()))
                return $"\"{name}\" is in the list twice" + (names.Count(n => n == name) > 1 ? "." : " (in other capitals).");
        }

        if (MoreFlagsLayoutOf(names, first) != null) return null;
        if (first) return "The names don't fit the room the patch has.";
        var (used, room) = MoreFlagsNameRoom(names);
        return used > room
            ? $"The names take {used:N0} bytes (a character each, and one more a name) and there is room for {room:N0}: use shorter names."
            : $"The names take {used:N0} of the {room:N0} bytes there are, but in pieces they don't all fit into: use a few shorter names.";
    }

    /// <summary>
    /// The bytes <paramref name="names"/> take (each with its ending zero) and the bytes there are for that many flags' names. The
    /// room is in up to six pieces and a name goes whole into one, so names that take nearly all of it may not fit.
    /// </summary>
    public static (int Used, int Room) MoreFlagsNameRoom(IReadOnlyList<string> names)
    {
        var tables = MoreFlagsTables(Math.Min(names.Count, MoreFlagsPatch.MaxFlags));
        return (names.Sum(n => n.Length + 1),
            MoreFlagsPatch.DataStretches.Select((s, i) => s.Size - (i < tables.Count ? 8 * (tables[i] + 1) : 0)).Sum());
    }

    /// <summary>The entries of each new table for <paramref name="flags"/> flags: table i is at the start of data stretch i.</summary>
    private static List<int> MoreFlagsTables(int flags)
    {
        var tables = new List<int>();
        foreach (var (_, size) in MoreFlagsPatch.DataStretches)
        {
            if (flags == 0) break;
            var entries = Math.Min(size / 8 - 1, flags);
            tables.Add(entries);
            flags -= entries;
        }

        return tables;
    }

    private static Dictionary<int, byte[]>? MoreFlagsLayoutOf(IReadOnlyList<string> names, bool first) =>
        first ? MoreFlags1Layout(names) : MoreFlagsLayout(names);

    /// <summary>
    /// What the patch writes for <paramref name="names"/> (moreflags.py's layout), by stretch: code A, code B, and the data
    /// stretches it uses: the new tables, each linked to the next, and the names byte by byte after them, first fit (the rest of a
    /// stretch zero); null when the names don't fit.
    /// </summary>
    private static Dictionary<int, byte[]>? MoreFlagsLayout(IReadOnlyList<string> names)
    {
        var stretches = MoreFlagsPatch.DataStretches;
        var tables = MoreFlagsTables(names.Count);
        var buffers = stretches.Select(s => new byte[s.Size]).ToArray();
        var next = stretches.Select((_, i) => i < tables.Count ? 8 * (tables[i] + 1) : 0).ToArray(); // where the next name goes
        var empty = (int[])next.Clone();
        int table = 0, entry = 0;
        foreach (var name in names)
        {
            var raw = Encoding.ASCII.GetBytes(name + "\0");
            var s = 0;
            while (s < stretches.Length && next[s] + raw.Length > stretches[s].Size) s++;
            if (s == stretches.Length) return null;
            raw.CopyTo(buffers[s], next[s]);
            if (entry == tables[table])
            {
                table++;
                entry = 0;
            }

            BitConverter.GetBytes((uint)(stretches[s].Start + next[s])).CopyTo(buffers[table], 8 * entry++);
            next[s] += raw.Length;
        }

        for (var i = 0; i + 1 < tables.Count; i++)
            BitConverter.GetBytes((uint)stretches[i + 1].Start).CopyTo(buffers[i], 8 * tables[i] + 4);

        var layout = new Dictionary<int, byte[]>
        {
            [MoreFlagsPatch.CodeA] = FlagsCodeA.Value,
            [MoreFlagsPatch.CodeB] = FlagsCodeB.Value
        };
        for (var i = 0; i < stretches.Length; i++)
        {
            if (i < tables.Count || next[i] > empty[i]) layout[stretches[i].Start] = buffers[i];
        }

        return layout;
    }

    /// <summary>
    /// What flags1 writes for <paramref name="names"/> (moreflags1.py's layout): its code A and B, its one table, and the name
    /// stretches it uses (first fit, each name 4-aligned with its zero; the rest of a stretch zero); null when they don't fit.
    /// </summary>
    private static Dictionary<int, byte[]>? MoreFlags1Layout(IReadOnlyList<string> names)
    {
        var layout = new Dictionary<int, byte[]>
        {
            [MoreFlagsPatch.CodeA] = Flags1CodeA.Value,
            [MoreFlagsPatch.CodeB] = Flags1CodeB.Value
        };
        var buffers = MoreFlags1Patch.NameStretches.ToDictionary(s => s.Start, s => new byte[s.Size]);
        var used = MoreFlags1Patch.NameStretches.ToDictionary(s => s.Start, _ => 0);
        var table = new byte[MoreFlags1Patch.NewTableSize];
        for (var i = 0; i < names.Count; i++)
        {
            var raw = Encoding.ASCII.GetBytes(names[i] + "\0");
            var need = (raw.Length + 3) & ~3;
            var placed = false;
            foreach (var (start, size) in MoreFlags1Patch.NameStretches)
            {
                if (used[start] + need > size) continue;
                raw.CopyTo(buffers[start], used[start]);
                BitConverter.GetBytes((uint)(start + used[start])).CopyTo(table, 8 * i);
                used[start] += need;
                placed = true;
                break;
            }

            if (!placed) return null;
        }

        foreach (var (start, _) in MoreFlags1Patch.NameStretches)
        {
            if (used[start] > 0) layout[start] = buffers[start];
        }

        layout[MoreFlags1Patch.NewTable] = table;
        return layout;
    }

    // ═══════════════════════════════ the stretches ═══════════════════════════════

    /// <summary>The feats pool's tripwire for the stretch at <paramref name="start"/> as the test builds have it: its word and 0 in turn, ending with the 0.</summary>
    private static byte[] MoreFlagsTripwire(int start, int size, int number)
    {
        var bytes = new byte[size];
        var word = MoreFlagsPatch.TripwireBase + (uint)number * MoreFlagsPatch.TripwireStep;
        var n = size / 4;
        for (var i = 0; i < n; i++)
        {
            if ((n - 1 - i) % 2 == 1) BitConverter.GetBytes(word).CopyTo(bytes, 4 * i);
        }

        return bytes;
    }

    /// <summary>The stretch at <paramref name="start"/> holds the game's bytes or the feats pool's tripwire for it.</summary>
    private bool MoreFlagsStretchFree(int start, int size)
    {
        var number = MoreFlagsPatch.Stretches.First(s => s.Start == start).Tripwire;
        return BytesAre(start, PoolOriginal(start, start + size)) || BytesAre(start, MoreFlagsTripwire(start, size, number));
    }

    /// <summary>
    /// Something of the patch is in (a hook isn't the game's word): the feats patch then leaves all eight of its stretches alone,
    /// so its code, table and names never go from under a hook.
    /// </summary>
    private bool MoreFlagsKeepsStretches() =>
        MoreFlagsFits && MoreFlagsPatch.Hooks.Any(h => ReadU32(FileOffset(h.Va)) != h.Game);

    /// <summary>The stretch of the feats pool starting at <paramref name="start"/> is one of the eight this patch may use.</summary>
    private static bool IsMoreFlagsStretch(int start) => MoreFlagsPatch.Stretches.Any(s => s.Start == start);

    // ═══════════════════════════════ writing ═══════════════════════════════

    /// <summary>
    /// Why more story flags can't be put in or changed in this file, or null when they can (they are in, or are off and the room
    /// is free): it isn't recognized, the game's strcmp or strcpy (which the new code calls) has been changed, or a stretch it
    /// may use holds something else.
    /// </summary>
    public string? MoreFlagsCantGoIn()
    {
        var (state, _, why) = MoreFlagsRead();
        if (state == MoreFlagsState.Unrecognized) return "Not recognized: " + why;
        if (state != MoreFlagsState.Off) return null;
        return MoreFlagsFileProblem();
    }

    /// <summary>What in this file (whose flags are out) stops the patch going in, or null.</summary>
    private string? MoreFlagsFileProblem()
    {
        foreach (var (va, bytes, name) in new[] { (MoreFlagsPatch.StrcmpVa, FlagsStrcmp.Value, "strcmp"), (MoreFlagsPatch.StrcpyVa, FlagsStrcpy.Value, "strcpy") })
        {
            if (!BytesAre(va, bytes)) return $"The game's {name} (0x{va:X8}), which the new code calls, has been changed.";
        }

        foreach (var (start, size, _) in MoreFlagsPatch.Stretches)
        {
            if (!MoreFlagsStretchFree(start, size))
                return $"The unused game code at 0x{start:X8}-0x{start + size - 1:X8}, where more story flags go, holds something else: " +
                       "another patch uses it.";
        }

        return null;
    }

    /// <summary>
    /// Makes <paramref name="names"/> the new flags (in this order: the order the save keeps them), putting the patch in when it
    /// isn't and bringing flags1 up to the present version; an empty list takes it out. Throws <see cref="ArgumentException"/> for names it can't take
    /// (<see cref="MoreFlagsNamesProblem"/>) and <see cref="InvalidOperationException"/> when the file can't take the patch
    /// (<see cref="MoreFlagsCantGoIn"/>); either way the file is left as it was.
    /// </summary>
    public void SetMoreFlags(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count == 0)
        {
            RemoveMoreFlags();
            return;
        }

        var (state, current, why) = MoreFlagsRead();
        if (state == MoreFlagsState.Unrecognized) throw new InvalidOperationException($"{MoreFlagsName} can't be put in: {why}");
        // as moreflags.py: an executable that has them is taken back to the game's bytes and checked again, even for the same names
        var copy = (byte[])_data.Clone();
        try
        {
            if (state != MoreFlagsState.Off) MoreFlagsTakeOut(current!, state == MoreFlagsState.Outdated);
            if (MoreFlagsNamesProblem(names) is { } bad) throw new ArgumentException(bad, nameof(names));
            if (MoreFlagsFileProblem() is { } problem) throw new InvalidOperationException($"{MoreFlagsName} can't be put in: {problem}");
            var layout = MoreFlagsLayout(names)!; // they fit: MoreFlagsNamesProblem says so
            foreach (var (va, _, patched) in MoreFlagsPatch.Hooks) WriteU32(FileOffset(va), patched);
            foreach (var (start, bytes) in layout) bytes.CopyTo(_data, FileOffset(start));
        }
        catch
        {
            _data = copy;
            throw;
        }
    }

    /// <summary>
    /// Takes more story flags out, either version: the game's words back at the four functions and the table's link, and the game's bytes in every stretch it used
    /// (Off does nothing). Throws <see cref="InvalidOperationException"/> when the file is <see cref="MoreFlagsState.Unrecognized"/>.
    /// </summary>
    public void RemoveMoreFlags()
    {
        var (state, current, why) = MoreFlagsRead();
        if (state == MoreFlagsState.Off) return;
        if (state == MoreFlagsState.Unrecognized) throw new InvalidOperationException($"{MoreFlagsName} can't be taken out: {why}");
        MoreFlagsTakeOut(current!, state == MoreFlagsState.Outdated);
    }

    private void MoreFlagsTakeOut(IReadOnlyList<string> current, bool first)
    {
        var layout = MoreFlagsLayoutOf(current, first)!;
        foreach (var (va, game, _) in MoreFlagsPatch.Hooks) WriteU32(FileOffset(va), game);
        foreach (var (start, size, _) in MoreFlagsPatch.Stretches)
        {
            if (layout.ContainsKey(start)) PoolOriginal(start, start + size).CopyTo(_data.AsSpan(FileOffset(start)));
        }
    }

    // ═══════════════════════════════ the save ═══════════════════════════════

    /// <summary>
    /// The bytes of the save's fixed part (0x88D0) the flags leave with <paramref name="heroes"/> (1 or 2: a three-player save
    /// keeps player 3 apart) and <paramref name="newFlags"/> new flags; below zero, flags would be written past its end and lost.
    /// </summary>
    public static int MoreFlagsSaveRoom(int heroes, int newFlags)
    {
        var used = (0x30 + heroes * (14 + 0x38E0) + 3) & ~3;
        used += (StoryFlagCount + newFlags + 1) * MoreFlagsPatch.SaveFlagBytes;
        return MoreFlagsPatch.SaveFixed - used;
    }
}
