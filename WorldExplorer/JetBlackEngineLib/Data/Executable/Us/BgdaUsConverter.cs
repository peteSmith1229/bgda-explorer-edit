// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/Us/BgdaUsConverter.cs
//
// Carries changes made to the EU engine file over to the US one: every changed word goes to its US address, with the addresses
// inside it converted. The same rules as Knowledge_Base's eu2us.py, whose test build passed in the game on 23 December 2026:
//   code       jumps and calls, branches, variables off gp, and the two halves of an address (lui and addiu, a load or a store) by the
//              map; everything else as it is
//   tables     words that are addresses by the map, others as they are
//   text       as it is ("t18" and its end is 0x00383174, which looks just like an address)
//   numbers    as they are (a float can look like code, and XP like an address)
//   the game's data (everything after its code) as it is, but for a word that is an address in the game, which stays one
//
// A UsShape says what is what in the stretches a feature fills, and which places may change at all.
//
// It stops, with a UsConversionException, when a changed word has no place in the US file; when the US file doesn't have there what the
// EU one has; when an address has no US counterpart or a lui no partner; and when new code holds a number the US game has different
// (250 frames are 5 seconds at 50 a second, 4.2 at 60) that Settled doesn't settle. It never guesses.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>A change to the engine file that WorldExplorer can't carry over to the US version. The message says which and why, in a sentence.</summary>
public sealed class UsConversionException : InvalidOperationException
{
    public UsConversionException(string what)
        : base($"This can't be saved for the US version ({UsVersion.FileName}): {what}. Nothing was saved.") { }
}

/// <summary>What is what in the EU twin's changes (addresses are EU ones; an end is the first address after).</summary>
internal sealed class UsShape
{
    /// <summary>The places that may change: what is there, for the message when something else has.</summary>
    public List<(int Start, int End)> Allowed { get; } = new();

    public List<(int Start, int End)> Tables { get; } = new();
    public List<(int Start, int End)> Text { get; } = new();
    public List<(int Start, int End)> Numbers { get; } = new();

    /// <summary>
    /// The game's own instructions of which only the number is changed: the number goes into the US game's instruction, which can use another
    /// register (Eldrith's health does).
    /// </summary>
    public HashSet<int> InstructionNumbers { get; } = new();

    /// <summary>
    /// The two halves of one address: a lui and the instruction that adds the low half. With a lui of its own both are written when
    /// either changes; one that other instructions use too stays, and the address has to be in its reach.
    /// </summary>
    public List<(int Lui, int Low, bool Own)> Pairs { get; } = new();

    /// <summary>Stretches <see cref="Writes"/> does whole: their changes aren't converted.</summary>
    public List<(int Start, int End)> Done { get; } = new();

    /// <summary>Bytes made for the US file: the US address and what goes there.</summary>
    public List<(int UsVa, byte[] Bytes)> Writes { get; } = new();
}

internal static class UsConverter
{
    /// <summary>The game's code ends here in the EU file; its data follows.</summary>
    public const int CodeStart = 0x00100000, CodeEnd = 0x0022F524;

    /// <summary>
    /// Numbers in our own code and data that the US game needs different, or that only look like half of an address: the word's EU address, the EU
    /// word, the US one. Times are in frames, 50 a second in the EU game and 60 in the US one.
    /// </summary>
    private static readonly Dictionary<int, (uint Eu, uint Us)> Settled = new()
    {
        // the friendly cat's li a1, 250 (5 seconds) is 300, as in the US game's own cat
        [0x00199264] = (0x240500FA, 0x2405012C),

        // the saved state's lui v1, 0x31 isn't half of an address: a level name below 0x00310000 is an added one. In the US game too: its own level
        // names are above it, from 0x0031C3C0 on, and the places for the added ones below
        [0x001F4F94] = (0x3C030031, 0x3C030031),

        // "held still" (sltiu t2, t2, 50): how slowed a creature is (+0x248) goes up to 50 in the EU game and 60 in the US one (0x00129A74), so at
        // 50 a US one still moves: a Broodmother's waves, a Phase Spider's blink, a Shadow's
        [0x0010E194] = (0x2D4A0032, 0x2D4A003C),
        [0x0012ADE4] = (0x2D4A0032, 0x2D4A003C),
        [0x0019840C] = (0x2D4A0032, 0x2D4A003C),

        // the Phase Spiders' wait between blinks: 200 + 0 to 100 frames is 240 + 0 to 120 (4 to 6 seconds)
        [0x00222FD0] = (0x006500C8, 0x007900F0),

        // the Shadows': touches every 40 + 0 to 40 frames (0.8 to 1.6 seconds), 48 + 0 to 48; blinks as the Phase Spiders'; the fade of its death 50
        // (1 second), 60, and the glow 24, 29; the pause after a hit 12, 15 (as the US game has its own pauses of 12), and when stuck 50, 60; a
        // touch at least 30 after a blink, 36
        [0x00311790] = (0x00290028, 0x00310030),
        [0x00311794] = (0x006500C8, 0x007900F0),
        [0x00311798] = (0x00180032, 0x001D003C),
        [0x0031179C] = (0x0032000C, 0x003C000F),
        [0x003117A0] = (0x0000001E, 0x00000024)
    };

    private enum Kind { Code, Data, Table, Raw }

    /// <summary>The addresses made in two halves: each low half's lui and what they make, and what each lui makes with its first low half.</summary>
    private sealed class Halves
    {
        public Dictionary<int, (int Lui, int Target)> Low { get; } = new();
        public Dictionary<int, int> High { get; } = new();

        public void Add(int lui, int low, int target)
        {
            if (Low.TryAdd(low, (lui, target))) High.TryAdd(lui, target);
        }
    }

    private static uint Word(byte[] data, int va) => BitConverter.ToUInt32(data, va - UsVersion.VaToFile);
    private static int S16(uint word) => (short)(word & 0xFFFF);
    private static bool In(List<(int Start, int End)> ranges, int va) => ranges.Any(r => va >= r.Start && va < r.End);
    private static UsConversionException No(string what) => new(what);

    /// <summary>
    /// Writes the changes from <paramref name="eu"/> (the stock EU file) to <paramref name="twin"/> into <paramref name="us"/> (the stock US
    /// file with what every saved one has besides); <paramref name="stockUs"/> is the US file they are checked against.
    /// </summary>
    public static void Convert(byte[] eu, byte[] twin, byte[] stockUs, byte[] us, UsShape shape)
    {
        if (eu.Length != twin.Length) throw No("the changes make the file longer or shorter");
        var halves = new Halves();
        var work = new SortedSet<int>();
        for (var at = 0; at + 4 <= eu.Length; at += 4)
        {
            if (BitConverter.ToUInt32(eu, at) == BitConverter.ToUInt32(twin, at)) continue;
            var va = at + UsVersion.VaToFile;
            if (va < CodeStart || !In(shape.Allowed, va)) throw No($"what is at 0x{va:X8} isn't converted for it yet");
            if (!In(shape.Done, va)) work.Add(va);
        }

        foreach (var (lui, low, own) in shape.Pairs)
        {
            halves.Add(lui, low, unchecked((int)(Word(twin, lui) << 16) + S16(Word(twin, low))));
            if (own && (work.Contains(lui) || work.Contains(low))) work.UnionWith(new[] { lui, low });
        }

        Kind KindOf(int va) =>
            In(shape.Text, va) || In(shape.Numbers, va) ? Kind.Raw : In(shape.Tables, va) ? Kind.Table : va >= CodeEnd ? Kind.Data : Kind.Code;

        // changed words up to 8 words apart are one block, so a lui and its partner stay together
        var blocks = new List<(int Start, int End, Kind Kind)>();
        foreach (var va in work)
        {
            var kind = KindOf(va);
            if (blocks.Count > 0 && va - blocks[^1].End <= 32 && blocks[^1].Kind == kind) blocks[^1] = (blocks[^1].Start, va + 4, kind);
            else blocks.Add((va, va + 4, kind));
        }

        foreach (var (start, end, kind) in blocks)
        {
            var to = UsVersion.ToUs(start) ?? throw No($"the US game has nothing like what is at 0x{start:X8}");
            for (var va = start; va < end; va += 4)
            {
                if (UsVersion.ToUs(va) != to + va - start) throw No($"what is at 0x{start:X8} isn't in one piece in the US game (at 0x{va:X8})");
            }

            if (kind == Kind.Code) FindPairs(twin, Math.Max(start - 64, CodeStart), Math.Min(end + 64, CodeEnd), halves);

            // the numbers in the code these words replace that the US game has different
            var tuned = new Dictionary<uint, uint>();
            for (var va = start; va < end; va += 4)
            {
                var (e, u) = (Word(eu, va), Word(stockUs, to + va - start));
                if (work.Contains(va) && e != u && UsVersion.Differs(va)) tuned[e] = u;
            }

            for (var va = start; va < end; va += 4)
            {
                if (!work.Contains(va)) continue;
                var at = to + va - start;
                var (old, there, word) = (Word(eu, va), Word(stockUs, at), Word(twin, va));
                if (shape.InstructionNumbers.Contains(va))
                {
                    if (word >> 16 != old >> 16) throw No($"the instruction at 0x{va:X8} isn't the game's any more");
                    if (old >> 26 != there >> 26 || (old & 0xFFFF) != (there & 0xFFFF))
                        throw No($"the US game has another number at 0x{at:X8} (0x{there:X8}) than the EU one (0x{old:X8})");
                    BitConverter.GetBytes(there & 0xFFFF0000 | word & 0xFFFF).CopyTo(us, at - UsVersion.VaToFile);
                    continue;
                }

                // (the levels' room for saved state differs, but us has the EU game's already)
                if (!UsVersion.Differs(va) && !Same(old, there, va, at) && Word(us, at) != old)
                    throw No($"the US game has something else at 0x{at:X8} (0x{there:X8}) than the EU one at 0x{va:X8} (0x{old:X8})");
                var settled = Settled.TryGetValue(va, out var known) && known.Eu == word ? known.Us : (uint?)null;
                var made = settled ?? kind switch
                {
                    Kind.Raw => word,
                    Kind.Table => UsVersion.IsEuAddress(word) ? (uint)ToUs((int)word, va) : word,
                    Kind.Data => old != there && UsVersion.ToUs(unchecked((int)old)) == unchecked((int)there) ? (uint)ToUs((int)word, va)
                        : old == there ? word
                        : throw No($"the US game has another number at 0x{at:X8} (0x{there:X8}) than the EU one (0x{old:X8})"),
                    _ => Code(twin, va, at, end, halves)
                };
                if (settled == null && kind == Kind.Code && tuned.TryGetValue(word, out var number))
                    throw No($"the new code at 0x{va:X8} holds 0x{word:X8}, which the US game has as 0x{number:X8}");

                BitConverter.GetBytes(made).CopyTo(us, at - UsVersion.VaToFile);
            }
        }

        foreach (var (at, bytes) in shape.Writes) bytes.CopyTo(us, at - UsVersion.VaToFile);

        // the halves of every address these changes touched must still make it
        foreach (var (low, (lui, target)) in halves.Low)
        {
            if (!work.Contains(low) && !work.Contains(lui)) continue;
            var full = ToUs(target, low);
            uint Half(int va) => Word(us, ToUs(va, va)) & 0xFFFF;
            if (Half(lui) != High(full) || Half(low) != ((uint)full & 0xFFFF))
                throw No($"what is at 0x{target:X8} is out of reach of the code at 0x{low:X8} in the US game");
        }
    }

    private static uint High(int address) => (uint)((address + 0x8000) >> 16) & 0xFFFF;

    private static int ToUs(int target, int from) =>
        UsVersion.ToUs(target) ?? throw No($"the US game has nothing like what is at 0x{target:X8}, which 0x{from:X8} uses");

    /// <summary>One instruction of new code for its US place.</summary>
    private static uint Code(byte[] twin, int va, int at, int end, Halves halves)
    {
        var word = Word(twin, va);
        var op = word >> 26;
        if (op is 2 or 3) return op << 26 | (uint)ToUs((int)((word & 0x03FFFFFF) << 2), va) >> 2;
        if (BranchTarget(word, va) is { } branch) return word & 0xFFFF0000 | (uint)((ToUs(branch, va) - at - 4) >> 2) & 0xFFFF;
        if (((word >> 21) & 31) == 28 && (op == 9 || IsLoadOrStore(op)))
            return word & 0xFFFF0000 | (uint)(ToUs(UsVersion.EuGp + S16(word), va) - UsVersion.UsGp) & 0xFFFF;
        if (halves.High.TryGetValue(va, out var made)) return word & 0xFFFF0000 | High(ToUs(made, va));
        if (halves.Low.TryGetValue(va, out var half)) return word & 0xFFFF0000 | (uint)ToUs(half.Target, va) & 0xFFFF;

        if (op == 15 && (word & 0xFFFF) is >= 0x10 and <= 0x64 && !NumberFollows(twin, va, end))
            throw No($"the code at 0x{va:X8} looks like half of an address, but its other half wasn't found");
        return word;
    }

    private static bool IsLoadOrStore(uint op) => op is >= 0x20 and < 0x40 and not (0x2F or 0x33) or 0x1A or 0x1B or 0x1E or 0x1F;

    private static int? BranchTarget(uint word, int va) =>
        word >> 26 is 1 or 4 or 5 or 6 or 7 or 20 or 21 or 22 or 23 || (word >> 26 == 0x11 && ((word >> 21) & 31) == 8) ? va + 4 + S16(word) * 4 : null;

    /// <summary>The general register an instruction writes, or -1 (enough to follow a lui).</summary>
    private static int Written(uint word)
    {
        var op = word >> 26;
        return op switch
        {
            0 => (int)((word >> 11) & 31),
            >= 8 and <= 15 or 24 or 25 or 0x1A or 0x1B or 0x1E or >= 0x20 and <= 0x27 or 0x37 => (int)((word >> 16) & 31),
            3 => 31,
            _ => -1
        };
    }

    /// <summary>
    /// The addresses made in two halves in [start, end), unless the shape has named them: a lui, then every instruction up to 23 on that adds
    /// to its register or loads or stores off it, until something else is put in the register (a table's row added to it doesn't count).
    /// </summary>
    private static void FindPairs(byte[] twin, int start, int end, Halves halves)
    {
        for (var va = start; va < end; va += 4)
        {
            var word = Word(twin, va);
            if (word >> 26 != 15) continue;
            var reg = (word >> 16) & 31;
            for (var k = va + 4; k < Math.Min(va + 24 * 4, end); k += 4)
            {
                var next = Word(twin, k);
                var op = next >> 26;
                var from = (next >> 21) & 31;
                if (from == reg && (op is 9 or 0x19 || IsLoadOrStore(op)))
                {
                    var target = unchecked((word << 16) + (uint)S16(next));
                    if (UsVersion.IsEuAddress(target)) halves.Add(va, k, (int)target);
                }

                if (op == 0 && (next & 0x3F) is 0x21 or 0x2D && ((next >> 11) & 31) == reg && (from == reg || ((next >> 16) & 31) == reg)) continue; // a table's row
                if ((op == 13 && from == reg) || Written(next) == (int)reg) break; // lui and ori make a number; or the register is used again
            }
        }
    }

    /// <summary>Whether the lui at <paramref name="va"/> is the top of a number (an ori adds the rest).</summary>
    private static bool NumberFollows(byte[] twin, int va, int end)
    {
        var reg = (Word(twin, va) >> 16) & 31;
        for (var k = va + 4; k < Math.Min(va + 12 * 4, end); k += 4)
        {
            var next = Word(twin, k);
            if (next >> 26 == 13 && ((next >> 21) & 31) == reg) return true;
            if (Written(next) == (int)reg) return false;
        }

        return false;
    }

    /// <summary>Whether two stock words are the same thing in the two games: equal, or equal but for an address the map converts.</summary>
    private static bool Same(uint eu, uint us, int va, int at)
    {
        if (eu == us || UsVersion.ToUs(unchecked((int)eu)) == unchecked((int)us)) return true;
        var op = eu >> 26;
        if (op != us >> 26) return false;
        if (op is 2 or 3) return UsVersion.ToUs((int)((eu & 0x03FFFFFF) << 2)) == (int)((us & 0x03FFFFFF) << 2);
        if (eu >> 16 != us >> 16) return false;
        if (((eu >> 21) & 31) == 28) return UsVersion.ToUs(UsVersion.EuGp + S16(eu)) == UsVersion.UsGp + S16(us);
        if (BranchTarget(eu, va) is { } branch) return UsVersion.ToUs(branch) == BranchTarget(us, at);
        return op is 15 or 9 || IsLoadOrStore(op); // half of an address: the map was checked for these when it was made
    }
}
