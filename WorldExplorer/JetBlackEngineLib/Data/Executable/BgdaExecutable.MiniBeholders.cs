// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.MiniBeholders.cs
//
// Mini beholders: a level's Beholder object with a scale= property (10-300, a percentage of Xantam's size; not
// 100) is an ordinary monster made from Xantam: his model, AI and attacks at that size, with none of his boss
// ways. Confirmed in the game (PCSX2, Cellar1 with four at scale=50, test 1 and test 2, 29 Nov 2026).
//
// What the patch does (minibeholder.py, version 2; the bytes in BgdaMiniBeholderPatch.cs):
//   - the object factory's Beholder case (0x001224FC) runs Xantam's constructor, then reads scale= (FUN_0012CB48).
//     With s = scale / 100: the draw scale (+0x168, 1.5, which the bones follow too) and the radius (+0x1C, 50) x s;
//     the health (+0x15A, 900 x the boss factor) and XP value (+0x164) x s squared; the bite's damage (+0x160) x s;
//     no immunity to magic; and a copy of his vtable as its mark;
//   - Xantam's boss ways are skipped for one: the boss bar (0x001E5544), and on dying the music stop, killedXantam,
//     the *xantamDeathTimer cutscene trigger and the Thieves' quest's removal from the quest logs (0x001E7CD8);
//   - its eye stalks blow off at the same share of its health as his (0x001E7EA0);
//   - a beholder's (Xantam's or a mini's) Magic Missiles, orbs and fire trails never hurt a monster (0x00190880,
//     0x001E8264, 0x001B0F18), as a hero's spells never hurt a hero; his Ball Lightning and bite already spare them.
//
// Where it lives: six of the feats patch's second-pool stretches that version 26 leaves free (92, 93, 95-98), game
// code nothing runs. The feats patch leaves them alone while this is in (PoolIsGame, RestorePool), so either can be
// put in or taken out with the other in; later feats versions must keep them free. Version 1 (test 1's, without the
// friendly-fire hooks) is recognized and brought up to date.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has the mini beholder patch.</summary>
public enum MiniBeholdersState
{
    /// <summary>Not in: every Beholder is Xantam himself.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it (version 2).</summary>
    On,

    /// <summary>In as version 1 (test 1's, whose beholders hurt each other): saving brings it up to date.</summary>
    Outdated,

    /// <summary>Something else is where the patch goes: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>What a mini beholder of a scale is like (<see cref="BgdaExecutable.MiniBeholderStatsFor"/>).</summary>
/// <param name="Scale">The scale the patch uses (10-300).</param>
/// <param name="DrawScale">Its draw scale (Xantam's 1.5 x scale / 100).</param>
/// <param name="Radius">Its radius (Xantam's 50 x scale / 100).</param>
/// <param name="Health">Its health on Normal with one player (Xantam's 900 x the square; the boss factor scales it as his).</param>
/// <param name="Share">Its health and XP as a share of Xantam's (the square of scale / 100).</param>
public sealed record MiniBeholderStats(int Scale, float DrawScale, float Radius, int Health, double Share);

/// <summary>What the game makes of a Beholder's properties (<see cref="BgdaExecutable.CheckBeholder"/>).</summary>
/// <param name="Scale">The scale the patch uses, or null when the Beholder is Xantam himself.</param>
/// <param name="Note">What it is, in a sentence or two.</param>
/// <param name="Problems">What makes it other than the properties say, worst first; empty when nothing does.</param>
public sealed record MiniBeholderCheck(int? Scale, string Note, IReadOnlyList<string> Problems);

public partial class BgdaExecutable
{
    /// <summary>The version of the mini beholder patch WorldExplorer writes.</summary>
    public const int MiniBeholdersVersion = MiniBeholderPatch.Version;

    /// <summary>The bytes of the feats pool kept for the mini beholders (its six stretches).</summary>
    public static int MiniBeholdersBytes => MiniBeholderPatch.Stretches.Sum(s => s.End - s.Start);

    /// <summary>How many of the pool's stretches it takes.</summary>
    public static int MiniBeholdersStretches => MiniBeholderPatch.Stretches.Length;

    /// <summary>The scales a mini beholder can have (a percentage of Xantam's size; 100 is Xantam himself).</summary>
    public const int MiniBeholderScaleMin = MiniBeholderPatch.ScaleMin, MiniBeholderScaleMax = MiniBeholderPatch.ScaleMax;

    private static readonly byte[] MiniMark = Encoding.ASCII.GetBytes(MiniBeholderPatch.Mark);

    private static readonly Lazy<(int Va, byte[] Bytes)[]> MiniCode =
        new(() => MiniBeholderPatch.Code.Select(c => (c.Va, Convert.FromBase64String(c.Base64))).ToArray());

    private static readonly Lazy<(int Va, byte[] Bytes)[]> MiniV1Code =
        new(() => MiniBeholderPatch.V1Code.Select(c => (c.Va, Convert.FromBase64String(c.Base64))).ToArray());

    /// <summary>The data block of <paramref name="version"/>: "MINB", the version, a copy of this file's Xantam vtable, "scale".</summary>
    private byte[] MiniDataBlock(int version)
    {
        var block = new byte[MiniBeholderPatch.DataSize];
        MiniMark.CopyTo(block, 0);
        BitConverter.GetBytes(version).CopyTo(block, MiniBeholderPatch.VersionAt);
        _data.AsSpan(FileOffset(MiniBeholderPatch.XantamVTableVa), MiniBeholderPatch.VTableSize)
            .CopyTo(block.AsSpan(MiniBeholderPatch.VTableAt));
        Encoding.ASCII.GetBytes(MiniBeholderPatch.ScaleKey).CopyTo(block, MiniBeholderPatch.ScaleKeyAt);
        return block;
    }

    private bool MiniFits =>
        MiniBeholderPatch.Stretches.All(s => FileOffset(s.End) <= _data.Length) &&
        MiniBeholderPatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length) &&
        FileOffset(MiniBeholderPatch.XantamVTableVa) + MiniBeholderPatch.VTableSize <= _data.Length;

    /// <summary>
    /// Whether the mini beholder patch is in: Off, On, Outdated (version 1, brought up to date on save) or Unrecognized;
    /// <paramref name="detail"/> says what was found, in a sentence.
    /// </summary>
    public MiniBeholdersState GetMiniBeholdersState(out string detail)
    {
        if (NotOnUs("Mini Beholders aren't converted") is { } us)
        {
            detail = us;
            return MiniBeholdersState.Unrecognized;
        }

        if (!MiniFits)
        {
            detail = "The file is too short to be this game's executable.";
            return MiniBeholdersState.Unrecognized;
        }

        var marked = BytesAre(MiniBeholderPatch.DataVa, MiniMark);
        var hooks = MiniBeholderPatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && MiniBeholderPatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            detail = "Not in this executable: every Beholder in a level is Xantam himself, the boss.";
            return MiniBeholdersState.Off;
        }

        if (marked)
        {
            var version = ReadU32(FileOffset(MiniBeholderPatch.DataVa) + MiniBeholderPatch.VersionAt);
            if (version == MiniBeholderPatch.Version &&
                MiniBeholderPatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                MiniCode.Value.All(c => BytesAre(c.Va, c.Bytes)) && BytesAre(MiniBeholderPatch.DataVa, MiniDataBlock((int)version)))
            {
                detail = $"In (version {version}, in game code nothing runs): a Beholder with scale= is a mini beholder, whose " +
                         "attacks never hurt monsters. It works with or without three players and the other cards.";
                return MiniBeholdersState.On;
            }

            if (version == 1 && MiniV1Present())
            {
                detail = "In as version 1 (test 1's): its beholders' missiles, orbs and fire trails hurt each other. Saving " +
                         $"brings it up to date (version {MiniBeholderPatch.Version}: they never hurt monsters).";
                return MiniBeholdersState.Outdated;
            }

            detail = "The executable has the mini beholders' mark, but its code or hooks aren't what WorldExplorer writes.";
            return MiniBeholdersState.Unrecognized;
        }

        var odd = MiniBeholderPatch.Hooks.Where((h, i) => hooks[i] != h.Game).Select(h => h.Va).First();
        detail = $"The game's code at 0x{odd:X8}, where the mini beholders hook in, has been changed by something else, so " +
                 "WorldExplorer leaves it alone.";
        return MiniBeholdersState.Unrecognized;
    }

    public MiniBeholdersState GetMiniBeholdersState() => GetMiniBeholdersState(out _);

    /// <summary>True when the mini beholder patch is in, as WorldExplorer writes it.</summary>
    public bool HasMiniBeholders => GetMiniBeholdersState() == MiniBeholdersState.On;

    /// <summary>Version 1: its four hooks patched (the friendly-fire three the game's), its code and its data block.</summary>
    private bool MiniV1Present()
    {
        foreach (var (va, game, patched, _) in MiniBeholderPatch.Hooks)
        {
            var v1 = MiniBeholderPatch.V1Hooks.Any(h => h.Va == va);
            if (ReadU32(FileOffset(va)) != (v1 ? patched : game)) return false;
        }

        return MiniBeholderPatch.V1Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Patched) &&
               MiniV1Code.Value.All(c => BytesAre(c.Va, c.Bytes)) && BytesAre(MiniBeholderPatch.DataVa, MiniDataBlock(1));
    }

    /// <summary>
    /// Something of the mini beholders is in (any of its hooks isn't the game's word): the feats patch then leaves its stretches
    /// alone, so their code never goes from under a hook.
    /// </summary>
    private bool MiniKeepsStretches() =>
        MiniFits && (MiniBeholderPatch.Hooks.Any(h => ReadU32(FileOffset(h.Va)) != h.Game) ||
                     BytesAre(MiniBeholderPatch.DataVa, MiniMark));

    /// <summary>The stretch of the feats pool starting at <paramref name="start"/> is one of the mini beholders'.</summary>
    private static bool IsMiniStretch(int start) => MiniBeholderPatch.Stretches.Any(s => s.Start == start);

    /// <summary>A test build's tripwire ('j 0x0A0nn000', nn a stretch's number), which a free stretch may hold.</summary>
    private static bool IsTripwire(uint word) =>
        word >= MiniBeholderPatch.TripwireBase && (word - MiniBeholderPatch.TripwireBase) % MiniBeholderPatch.TripwireStep == 0 &&
        (word - MiniBeholderPatch.TripwireBase) / MiniBeholderPatch.TripwireStep < MiniBeholderPatch.TripwireCount;

    /// <summary>Every word of the stretch of the feats pool is the game's, or a test build's tripwire (and the nop beside one).</summary>
    private bool PoolStretchFree(int start, int end)
    {
        var game = PoolOriginal(start, end);
        var n = (end - start) / 4;
        var words = Enumerable.Range(0, n).Select(i => ReadU32(FileOffset(start) + 4 * i)).ToArray();
        for (var i = 0; i < n; i++)
        {
            var w = words[i];
            if (w == BitConverter.ToUInt32(game.Slice(4 * i, 4))) continue;
            if (IsTripwire(w)) continue;
            if (w == 0 && (i > 0 && IsTripwire(words[i - 1]) || i + 1 < n && IsTripwire(words[i + 1]))) continue;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Why the mini beholders can't be put in (the file is <see cref="MiniBeholdersState.Off"/> but something else is where they
    /// go), or null when they can or are in. Unrecognized: GetMiniBeholdersState's detail.
    /// </summary>
    public string? MiniBeholdersCantGoIn()
    {
        var state = GetMiniBeholdersState(out var detail);
        return state switch
        {
            MiniBeholdersState.Off => MiniBeholdersProblem(),
            MiniBeholdersState.Unrecognized => detail,
            _ => null
        };
    }

    /// <summary>Why the mini beholders can't go into this file (which doesn't have them), or null when they can.</summary>
    private string? MiniBeholdersProblem()
    {
        if (!MiniFits) return "The file is too short to be this game's executable.";
        foreach (var (va, game, _, what) in MiniBeholderPatch.Hooks)
        {
            if (ReadU32(FileOffset(va)) != game)
                return $"The game's code at 0x{va:X8} ({what}) has been changed by another patch.";
        }

        // the game's own segment loads the stretches (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        var last = MiniBeholderPatch.Stretches.Max(s => s.End);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(last))
            return "The executable's first program header isn't the game's.";
        foreach (var (start, end) in MiniBeholderPatch.Stretches)
        {
            if (!PoolStretchFree(start, end))
                return $"The unused game code at 0x{start:X8}-0x{end - 1:X8}, where the mini beholders go, holds something else: " +
                       "another patch uses it.";
        }

        return null;
    }

    /// <summary>
    /// Puts the mini beholder patch in (version 2; version 1 is brought up to date) or takes it out (the game's words back at its
    /// hooks and the game's own code back in its stretches). Throws <see cref="InvalidOperationException"/> when the file is
    /// <see cref="MiniBeholdersState.Unrecognized"/> or can't take it.
    /// </summary>
    public void SetMiniBeholders(bool on)
    {
        var state = GetMiniBeholdersState(out var detail);
        if (state == MiniBeholdersState.Unrecognized)
            throw new InvalidOperationException("The mini beholders can't be put in or taken out: " + detail);
        if (!on)
        {
            if (state != MiniBeholdersState.Off) RemoveMini();
            return;
        }

        if (state == MiniBeholdersState.On) return;
        var copy = (byte[])_data.Clone();
        if (state == MiniBeholdersState.Outdated) RemoveMini();
        if (MiniBeholdersProblem() is { } problem)
        {
            _data = copy;
            throw new InvalidOperationException("The mini beholders can't be put in: " + problem);
        }

        foreach (var (va, bytes) in MiniCode.Value) bytes.CopyTo(_data, FileOffset(va));
        MiniDataBlock(MiniBeholderPatch.Version).CopyTo(_data, FileOffset(MiniBeholderPatch.DataVa));
        foreach (var (va, _, patched, _) in MiniBeholderPatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>Takes the mini beholders out (Off does nothing).</summary>
    public void RemoveMiniBeholders() => SetMiniBeholders(false);

    private void RemoveMini()
    {
        foreach (var (va, game, _, _) in MiniBeholderPatch.Hooks) WriteU32(FileOffset(va), game);
        foreach (var (start, end) in MiniBeholderPatch.Stretches) PoolOriginal(start, end).CopyTo(_data.AsSpan(FileOffset(start)));
    }

    // ═══════════════════════════════ a Beholder's properties ═══════════════════════════════

    /// <summary>A mini beholder of <paramref name="scale"/> (10-300, not 100), as the patch makes it.</summary>
    public static MiniBeholderStats MiniBeholderStatsFor(int scale)
    {
        if (scale < MiniBeholderPatch.ScaleMin || scale > MiniBeholderPatch.ScaleMax || scale == MiniBeholderPatch.XantamScale)
            throw new ArgumentOutOfRangeException(nameof(scale), $"A mini beholder's scale is {MiniBeholderPatch.ScaleMin}-" +
                                                                 $"{MiniBeholderPatch.ScaleMax}, not {MiniBeholderPatch.XantamScale}.");
        // as the EE's single-precision sums: s = scale / 100, health = (int)(900 x s x s)
        var s = scale / 100f;
        var share = s * s;
        var health = Math.Clamp((int)(MiniBeholderPatch.XantamHealth * share), 1, MiniBeholderPatch.HealthMax);
        return new MiniBeholderStats(scale, MiniBeholderPatch.XantamDrawScale * s, MiniBeholderPatch.XantamRadius * s, health, share);
    }

    /// <summary>
    /// What a Beholder with <paramref name="properties"/> is with this executable: a mini beholder (its scale=, as the patch
    /// reads and clamps it) or Xantam himself, and what is wrong (no patch, a scale= the game doesn't read).
    /// </summary>
    public MiniBeholderCheck CheckBeholder(IReadOnlyList<string> properties)
    {
        var state = GetMiniBeholdersState();
        return DescribeBeholder(properties, state is MiniBeholdersState.On or MiniBeholdersState.Outdated,
            state == MiniBeholdersState.Outdated);
    }

    /// <summary>
    /// What a Beholder with <paramref name="properties"/> is: with <paramref name="patchIn"/> true the executable has the mini
    /// beholders, false it hasn't, null when there's no executable to say.
    /// </summary>
    public static MiniBeholderCheck DescribeBeholder(IReadOnlyList<string> properties, bool? patchIn, bool outdated = false)
    {
        var problems = LevelObjects.BeholderScaleUnread(properties).ToList();
        var typed = LevelObjects.BeholderScaleValue(properties);
        var scale = LevelObjects.MiniBeholderScale(typed);
        string note;
        if (scale is { } sc)
        {
            var st = MiniBeholderStatsFor(sc);
            var clamp = typed < MiniBeholderPatch.ScaleMin ? $" (scale={typed} counts as {MiniBeholderPatch.ScaleMin}, the least)"
                : typed > MiniBeholderPatch.ScaleMax ? $" (scale={typed} counts as {MiniBeholderPatch.ScaleMax}, the most)"
                : "";
            note = $"A mini beholder at {sc}% of Xantam's size{clamp}: {st.Health:N0} health on Normal with one player (Xantam " +
                   $"has 900; the difficulty and players scale it as his), {Share(st.Share)} of his XP and {sc}% of his bite. " +
                   "Spells hurt it, its attacks never hurt monsters, and it has none of Xantam's boss ways.";
            if (patchIn == false)
                problems.Insert(0, "The executable doesn't have Mini Beholders (Executable Tuning: Enhancements): without it the " +
                                   "game ignores scale= and this Beholder is Xantam himself, the boss.");
            else if (outdated)
                problems.Insert(0, "The executable has Mini Beholders' first test version, whose beholders hurt each other: save it " +
                                   "again in Executable Tuning to bring it up to date.");
            else if (patchIn == null)
                note += " It needs Mini Beholders in the executable (Executable Tuning: Enhancements).";
        }
        else
        {
            var why = typed == MiniBeholderPatch.XantamScale ? " (scale=100 is his own size)"
                : typed is { } t ? $" (scale={t} isn't a size)"
                : "";
            note = $"Xantam himself, the boss{why}: his boss bar, and when he dies the music stops, the Thieves' quest ends and his " +
                   "throne room plays Garik's cutscene. Give it scale= (for example scale=50, half his size) to make a mini " +
                   "beholder" + (patchIn == false ? ", with Mini Beholders in the executable (Executable Tuning: Enhancements)." : ".");
        }

        return new MiniBeholderCheck(scale, note, problems);
    }

    /// <summary>"a quarter", "a sixteenth", "9/16" or "2.25 times".</summary>
    private static string Share(double share) => share switch
    {
        _ when Math.Abs(share - 0.25) < 1e-6 => "a quarter",
        _ when Math.Abs(share - 0.0625) < 1e-6 => "a sixteenth",
        _ when Math.Abs(share - 0.5625) < 1e-6 => "nine sixteenths",
        _ when Math.Abs(share - 1.0 / 9) < 1e-6 => "a ninth",
        _ when Math.Abs(share - 4.0 / 9) < 1e-6 => "four ninths",
        _ when Math.Abs(share - 0.01) < 1e-6 => "a hundredth",
        > 1 => $"{share:0.##} times",
        _ => $"{share * 100:0.#}%"
    };
}
