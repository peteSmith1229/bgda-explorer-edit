// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.MoreFlags.cs
//
// More story flags (SLES_506.72, PAL): up to 20 flags with names of their own after the game's 115, kept in the save
// like the game's. Played in the game on 19 December 2026 (Pete, Crypt 1: the levers set quest01, the door reads it,
// it stays set through a crystal save, quitting and loading, and a new game clears it).
//
// The game keeps its flags in one table of 115 {name, value} pairs at 0x002ACBB0, which can't grow where it is. Only
// four functions touch it: set by name (FUN_00189900), get by name (FUN_00189998), copy entry n (FUN_00189A30, the
// save) and clear all (FUN_00189A90, a new game). Everything else (dialogue @flag and #flag, key= and action=,
// deathScript=, setv/getv/addv, exclamation=) goes through the first two by name. The patch written here is
// moreflags.py "flags1", byte for byte (BgdaMoreFlagsPatch.cs is made from it):
//   - the first two words of each function become a jump to new code and a nop: code A (0x0020ECC4: FIND, SET, GET)
//     searches the game's table and then the new one, with the same results for every one of the game's names; code B
//     (0x0020B4FC: IDX, CLR) gives the save entry 115 + k as the new table's entry k and clears both tables;
//   - the new table (0x00207CD0): {name, 0} for each new flag, then {0, 0};
//   - the names, first fit, each 4-aligned with its zero, in 0x001E1328, 0x001EE678, 0x001F3D24, 0x002070A4 and
//     0x00211C24 (the 20 questNN names fit in the first).
// The save writes the new flags after the game's in the room its fixed part already has (45 more fit with two heroes
// without changing the save's size; three-player builds keep player 3 apart, so the same) and the load sets them back
// by name: an older executable loading a newer save ignores names it doesn't know, a newer one loading an older save
// leaves the new flags as they were. A renamed flag is a new one: a save that had the old name set loses it.
//
// WHERE IT GOES. Eight stretches of the feats patch's second pool (game code nothing runs), which version 26, the mini
// beholders, Wisdom & Charisma and "who may use it" leave free. Each holds the game's bytes or the feats pool's
// tripwire for it until the patch writes it; taking it out puts the game's bytes in every stretch it used. The feats
// patch leaves all eight alone while this is in (PoolIsGame, RestorePool), so either can be put in or taken out with
// the other in; later feats versions must keep them free.
//
// moreflags.py was fixed on 19 December 2026 to match what is written here (same bytes for every file it accepted):
// a name is matched whole, and install refuses when any of the eight stretches holds something else.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has more story flags (moreflags.py "flags1").</summary>
public enum MoreFlagsState
{
    /// <summary>Not in: the game's own 115 flags only. It can be put in unless <see cref="BgdaExecutable.MoreFlagsCantGoIn"/> says why not.</summary>
    Off,

    /// <summary>In, as WorldExplorer and moreflags.py write it.</summary>
    On,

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

    /// <summary>The names moreflags.py uses when it is given none: quest01 to quest20.</summary>
    public static IReadOnlyList<string> MoreFlagsDefaultNames { get; } =
        Enumerable.Range(1, MoreFlagsPatch.MaxFlags).Select(i => $"quest{i:00}").ToArray();

    private static readonly Lazy<byte[]> FlagsCodeA = new(() => Convert.FromBase64String(MoreFlagsPatch.CodeABase64));
    private static readonly Lazy<byte[]> FlagsCodeB = new(() => Convert.FromBase64String(MoreFlagsPatch.CodeBBase64));
    private static readonly Lazy<byte[]> FlagsFunctions = new(() => Convert.FromBase64String(MoreFlagsPatch.FunctionsBase64));
    private static readonly Lazy<byte[]> FlagsTable = new(() => Convert.FromBase64String(MoreFlagsPatch.TableBase64));
    private static readonly Lazy<byte[]> FlagsStrcmp = new(() => Convert.FromBase64String(MoreFlagsPatch.StrcmpBase64));
    private static readonly Lazy<byte[]> FlagsStrcpy = new(() => Convert.FromBase64String(MoreFlagsPatch.StrcpyBase64));

    /// <summary>moreflags.py reads a file shorter than this as not the game's.</summary>
    private const int MoreFlagsShortest = 0x00325000;

    private bool MoreFlagsFits => _data.Length >= FileOffset(MoreFlagsShortest);

    // ═══════════════════════════════ reading ═══════════════════════════════

    /// <summary>
    /// Whether more story flags are in: Off, On or Unrecognized; <paramref name="detail"/> says what was found, in a sentence or two.
    /// </summary>
    public MoreFlagsState GetMoreFlagsState(out string detail)
    {
        var (state, flags, why) = MoreFlagsRead();
        detail = state switch
        {
            MoreFlagsState.Off => $"Not in: the game's own {StoryFlagCount} story flags only.",
            MoreFlagsState.On => $"In ({MoreFlagsPatch.Version}): {flags!.Count} new story flag{(flags.Count == 1 ? "" : "s")} after the game's " +
                                 $"{StoryFlagCount}, kept in the save like the game's own.",
            _ => $"Not recognized: {why} WorldExplorer leaves it alone."
        };
        return state;
    }

    public MoreFlagsState GetMoreFlagsState() => MoreFlagsRead().State;

    /// <summary>True when more story flags are in, as WorldExplorer writes them.</summary>
    public bool HasMoreFlags => GetMoreFlagsState() == MoreFlagsState.On;

    /// <summary>The new flags' names in the order the save keeps them; empty when the patch isn't in (or isn't recognized).</summary>
    public IReadOnlyList<string> GetMoreFlags()
    {
        var (state, flags, _) = MoreFlagsRead();
        return state == MoreFlagsState.On ? flags! : Array.Empty<string>();
    }

    /// <summary>
    /// The game's own flags as this file's table names them, in table order (karneDead is in it twice: the game finds the first),
    /// or null when the table isn't the game's.
    /// </summary>
    public IReadOnlyList<string>? GetStoryFlagNames()
    {
        if (!MoreFlagsFits || !BytesAre(MoreFlagsPatch.Table, FlagsTable.Value)) return null;
        var names = new List<string>(StoryFlagCount);
        for (var i = 0; i < StoryFlagCount; i++)
        {
            if (FlagsCString(ReadU32(FileOffset(MoreFlagsPatch.Table) + 8 * i), int.MaxValue) is not { } name) return null;
            names.Add(name);
        }

        return names;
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

    /// <summary>moreflags.py's read(): the state, the new flags when On, and why when Unrecognized.</summary>
    private (MoreFlagsState State, List<string>? Flags, string Why) MoreFlagsRead()
    {
        static (MoreFlagsState, List<string>?, string) No(string why) => (MoreFlagsState.Unrecognized, null, why);

        if (!MoreFlagsFits) return No("the file is too short to be the game's executable.");
        var hooks = MoreFlagsPatch.Hooks;
        var words = hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!BytesAre(MoreFlagsPatch.Table, FlagsTable.Value)) return No($"the flag table at 0x{MoreFlagsPatch.Table:X8} isn't the game's.");
        if (hooks.Select((h, i) => words[i] == h.Game).All(x => x))
        {
            return BytesAre(MoreFlagsPatch.FunctionsStart, FlagsFunctions.Value)
                ? (MoreFlagsState.Off, null, "")
                : No($"the flag functions at 0x{MoreFlagsPatch.FunctionsStart:X8}-0x{MoreFlagsPatch.FunctionsEnd - 1:X8} aren't the game's.");
        }

        if (!hooks.Select((h, i) => words[i] == h.Patched).All(x => x))
            return No("the first words of the flag functions are neither the game's nor this patch's.");
        var rest = (byte[])FlagsFunctions.Value.Clone();
        foreach (var (va, _, patched) in hooks) BitConverter.GetBytes(patched).CopyTo(rest, va - MoreFlagsPatch.FunctionsStart);
        if (!BytesAre(MoreFlagsPatch.FunctionsStart, rest)) return No("the flag functions have changes this patch doesn't make.");

        // the new table, then its names
        var flags = new List<string>();
        var ended = false;
        for (var i = 0; i < MoreFlagsPatch.NewTableSize / 8; i++)
        {
            var p = ReadU32(FileOffset(MoreFlagsPatch.NewTable) + 8 * i);
            if (p == 0)
            {
                ended = true;
                break;
            }

            if (!MoreFlagsPatch.NameStretches.Any(s => s.Start <= p && p < s.Start + s.Size))
                return No($"a new flag's name pointer (0x{p:X8}) is outside the patch's room.");
            var at = FileOffset((int)p);
            var end = Array.IndexOf(_data, (byte)0, at, Math.Min(MoreFlagsPatch.NameMax + 1, _data.Length - at));
            if (end < 0) return No($"the name at 0x{p:X8} has no end within {MoreFlagsPatch.NameMax} characters.");
            if (_data.AsSpan(at, end - at).IndexOfAnyInRange((byte)0x80, (byte)0xFF) >= 0) return No($"the name at 0x{p:X8} isn't text.");
            flags.Add(Encoding.ASCII.GetString(_data, at, end - at));
        }

        if (!ended) return No("the new table has no end mark.");
        if (MoreFlagsNamesProblem(flags) is { } bad) return No("the new flags read back as invalid: " + bad);
        if (MoreFlagsLayout(flags) is not { } layout) return No("the new flags' names don't fit the patch's room.");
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

        return (MoreFlagsState.On, flags, "");
    }

    // ═══════════════════════════════ the names ═══════════════════════════════

    /// <summary>A name the game can keep: letters, digits and _, not starting with a digit (and up to <see cref="MoreFlagsNameMax"/>).</summary>
    private static bool IsFlagName(string name) =>
        name.Length > 0 && (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>
    /// Why <paramref name="names"/> can't be the new flags of this file (the first problem, in a sentence), or null: 1 to
    /// <see cref="MoreFlagsMax"/> names of letters, digits and _ (not starting with a digit), up to <see cref="MoreFlagsNameMax"/>
    /// characters, none of the game's own (in any capitals, as the file's table names them) and none twice (in any capitals).
    /// </summary>
    public string? MoreFlagsNamesProblem(IReadOnlyList<string> names)
    {
        if (names.Count == 0) return "There are no new flags (taking them all out takes the patch out).";
        if (names.Count > MoreFlagsPatch.MaxFlags)
            return $"There are {names.Count} new flags; this version holds at most {MoreFlagsPatch.MaxFlags}.";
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

        return null;
    }

    /// <summary>
    /// What the patch writes for <paramref name="names"/> (moreflags.py's layout): code A, code B, the new table and the name
    /// stretches it uses (first fit, each name 4-aligned with its zero; the rest of a stretch zero), by start; null when the
    /// names don't fit.
    /// </summary>
    private static Dictionary<int, byte[]>? MoreFlagsLayout(IReadOnlyList<string> names)
    {
        var layout = new Dictionary<int, byte[]>
        {
            [MoreFlagsPatch.CodeA] = FlagsCodeA.Value,
            [MoreFlagsPatch.CodeB] = FlagsCodeB.Value
        };
        var buffers = MoreFlagsPatch.NameStretches.ToDictionary(s => s.Start, s => new byte[s.Size]);
        var used = MoreFlagsPatch.NameStretches.ToDictionary(s => s.Start, _ => 0);
        var table = new byte[MoreFlagsPatch.NewTableSize];
        for (var i = 0; i < names.Count; i++)
        {
            var raw = Encoding.ASCII.GetBytes(names[i] + "\0");
            var need = (raw.Length + 3) & ~3;
            var placed = false;
            foreach (var (start, size) in MoreFlagsPatch.NameStretches)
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

        foreach (var (start, _) in MoreFlagsPatch.NameStretches)
        {
            if (used[start] > 0) layout[start] = buffers[start];
        }

        layout[MoreFlagsPatch.NewTable] = table;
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
        if (state == MoreFlagsState.On) return null;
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
    /// isn't; an empty list takes it out. Throws <see cref="ArgumentException"/> for names it can't take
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
            if (state == MoreFlagsState.On) MoreFlagsTakeOut(current!);
            if (MoreFlagsNamesProblem(names) is { } bad) throw new ArgumentException(bad, nameof(names));
            if (MoreFlagsFileProblem() is { } problem) throw new InvalidOperationException($"{MoreFlagsName} can't be put in: {problem}");
            var layout = MoreFlagsLayout(names) ??
                         throw new ArgumentException("The names don't fit the room the patch has: use shorter names.", nameof(names));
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
    /// Takes more story flags out: the game's words back at the four functions and the game's bytes in every stretch it used
    /// (Off does nothing). Throws <see cref="InvalidOperationException"/> when the file is <see cref="MoreFlagsState.Unrecognized"/>.
    /// </summary>
    public void RemoveMoreFlags()
    {
        var (state, current, why) = MoreFlagsRead();
        if (state == MoreFlagsState.Off) return;
        if (state == MoreFlagsState.Unrecognized) throw new InvalidOperationException($"{MoreFlagsName} can't be taken out: {why}");
        MoreFlagsTakeOut(current!);
    }

    private void MoreFlagsTakeOut(IReadOnlyList<string> current)
    {
        var layout = MoreFlagsLayout(current)!;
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
