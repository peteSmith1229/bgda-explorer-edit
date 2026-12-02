// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Spiders.cs
//
// Sword Spiders and Phase Spiders: a level's SmallSpider or Spider (the giant one) with sword=1 or phase=1 is a new enemy
// with the spider's own model. Sword Spiders confirmed in the game (PCSX2, Cellar1, test 1, 2 December 2026: "ruthless");
// test 2 (Phase Spiders, and the darker red Pete asked for) played the same day.
//
// What the patch does (spiders.py, version 2; the bytes in BgdaSpiderPatch.cs):
//   - every spider the factory makes (0x00123080, 0x001230D8) runs the game's constructor, then gets +0x294 from its
//     properties (FUN_0012CB48): bit 0 sword= above 0, bit 1 phase= above 0; +0x296, the blink's countdown, 0;
//   - a Sword Spider: health (+0x15A) and XP (+0x164) x 1.5; twice as fast: the AI's animation step (0x001ABCFC: its walk,
//     run, bite and every other animation), SetState's walk and run speeds (0x001AC3C4, 0x001AC49C) and half the pause
//     after a bite (0x001AC138). A chill still slows it and Shatter's freeze still stops it;
//   - a Phase Spider: in the animation step, the drow warrior's blink (Improved Enemy AI's) with its own countdown: chasing
//     a hero 150-450 away and within 64 up or down, it vanishes in Ilivarra's sparkle and appears behind him (or 45 or 90
//     degrees round when a wall or a drop is in the way), facing him, with Otiluke's shimmer; then 4-6 seconds before the
//     next;
//   - the look: the two spider vtables' draw (0x00314C24, 0x00314CD4) multiplies the lights by the spider's tint (FUN_00108018:
//     dark red, violet, or both) and puts them back after (FUN_00107F90). A chill, poison or a hit's flash still shows.
//
// Where it lives: 15 stretches of the third pool (BgdaPool3.cs: game code nothing runs, outside the feats patch's pools, which
// no other WorldExplorer patch uses), 1,568 bytes; its data block keeps version 1's place. A test build's tripwires in a
// stretch (pool3.py) count as free. Version 1 (test 1's: Sword Spiders only, a red added to the light) is recognized and
// brought up to date; taking either out gives the game's own bytes back.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has the Sword and Phase Spiders patch.</summary>
public enum SpidersState
{
    /// <summary>Not in: sword= and phase= do nothing; every spider is as the game has it.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it (version 2).</summary>
    On,

    /// <summary>In as version 1 (test 1's: Sword Spiders only): saving brings it up to date.</summary>
    Outdated,

    /// <summary>Something else is where the patch goes: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>What the game makes of a spider's properties (<see cref="BgdaExecutable.CheckSpider"/>).</summary>
/// <param name="Kind">What its properties make it, with the patch in.</param>
/// <param name="Giant">True for a Spider (the giant one), false for a SmallSpider.</param>
/// <param name="Note">What it is, in a sentence or two.</param>
/// <param name="Problems">What makes it other than the properties say, worst first; empty when nothing does.</param>
public sealed record SpiderCheck(SpiderKind Kind, bool Giant, string Note, IReadOnlyList<string> Problems);

/// <summary>What a stretch of the third pool holds.</summary>
public enum Pool3Holds
{
    /// <summary>The game's own code (nothing runs it).</summary>
    Game,

    /// <summary>A test build's tripwires (pool3.py tripwire).</summary>
    Tripwire,

    /// <summary>Something else: a patch's code.</summary>
    Other
}

public partial class BgdaExecutable
{
    /// <summary>The version of the spiders patch WorldExplorer writes.</summary>
    public const int SpidersVersion = SpiderPatch.Version;

    /// <summary>The bytes of the third pool the spiders take, and in how many of its stretches.</summary>
    public static int SpidersBytes => SpiderPatch.Stretches.Sum(s => s.End - s.Start);

    public static int SpidersStretches => SpiderPatch.Stretches.Length;

    /// <summary>The third pool: its bytes and stretches (BgdaPool3.cs).</summary>
    public static int Pool3Bytes => Pool3.Size;

    public static int Pool3Stretches => Pool3.Stretches.Length;

    /// <summary>A Sword Spider's haste, and its health and XP factors.</summary>
    public const float SwordSpiderHaste = SpiderPatch.Haste, SwordSpiderHealth = SpiderPatch.HealthFactor,
        SwordSpiderXp = SpiderPatch.XpFactor;

    /// <summary>A Phase Spider blinks while chasing a hero this near to this far away, within this much above or below.</summary>
    public const float PhaseSpiderNear = SpiderPatch.BlinkNear, PhaseSpiderFar = SpiderPatch.BlinkFar,
        PhaseSpiderLevel = SpiderPatch.BlinkLevel;

    /// <summary>The frames a Phase Spider waits after a blink: at least CountdownMin, at most CountdownMin + CountdownSpan - 1.</summary>
    public const int PhaseSpiderWaitMin = SpiderPatch.CountdownMin, PhaseSpiderWaitMax = SpiderPatch.CountdownMin + SpiderPatch.CountdownSpan - 1;

    private static readonly byte[] SpiderMark = Encoding.ASCII.GetBytes(SpiderPatch.Mark);

    private static readonly Lazy<(int Start, int End, byte[] Bytes)[]> SpiderCode =
        new(() => SpiderPatch.Stretches.Select(s => (s.Start, s.End, Convert.FromBase64String(s.Base64))).ToArray());

    private static readonly Lazy<(int Start, int End, byte[] Bytes)[]> SpiderV1Code =
        new(() => SpiderPatch.V1Stretches.Select(s => (s.Start, s.End, Convert.FromBase64String(s.Base64))).ToArray());

    private static readonly Lazy<Dictionary<int, (int Index, int End, byte[] Bytes)>> Pool3Game =
        new(() => Pool3.Stretches.Select((s, i) => (s, i))
            .ToDictionary(x => x.s.Start, x => (x.i, x.s.End, Convert.FromBase64String(x.s.Base64))));

    // ═══════════════════════════════ the third pool ═══════════════════════════════

    /// <summary>The game's bytes in the third pool's stretch starting at <paramref name="start"/>.</summary>
    internal static byte[] Pool3Original(int start) =>
        Pool3Game.Value.TryGetValue(start, out var s)
            ? s.Bytes
            : throw new ArgumentOutOfRangeException(nameof(start), $"0x{start:X8} isn't the start of a stretch of the third pool.");

    /// <summary>The tripwires a test build puts in the third pool's stretch starting at <paramref name="start"/> (pool3.py).</summary>
    internal static byte[] Pool3Tripwire(int start)
    {
        var (index, end, _) = Pool3Game.Value[start];
        var words = (end - start) / 4;
        var bytes = new byte[end - start];
        for (var i = 0; i < words - 1; i += 2)
        {
            var target = Pool3.TripwireBase + (uint)index * Pool3.TripwireStep + (uint)(i / 2) * Pool3.TripwirePair;
            BitConverter.GetBytes(0x08000000u | (target >> 2) & 0x03FFFFFF).CopyTo(bytes, 4 * i);
        }

        return bytes;
    }

    /// <summary>What the third pool's stretch starting at <paramref name="start"/> holds in this file.</summary>
    public Pool3Holds Pool3StretchHolds(int start)
    {
        if (BytesAre(start, Pool3Original(start))) return Pool3Holds.Game;
        return BytesAre(start, Pool3Tripwire(start)) ? Pool3Holds.Tripwire : Pool3Holds.Other;
    }

    // ═══════════════════════════════ the patch ═══════════════════════════════

    private bool SpidersFit =>
        Pool3.Stretches.All(s => FileOffset(s.End) <= _data.Length) &&
        SpiderPatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length);

    /// <summary>
    /// Whether the spiders patch is in: Off, On, Outdated (version 1, brought up to date on save) or Unrecognized;
    /// <paramref name="detail"/> says what was found, in a sentence.
    /// </summary>
    public SpidersState GetSpidersState(out string detail)
    {
        if (!SpidersFit)
        {
            detail = "The file is too short to be this game's executable.";
            return SpidersState.Unrecognized;
        }

        var marked = BytesAre(SpiderPatch.DataVa, SpiderMark);
        var hooks = SpiderPatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && SpiderPatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            detail = "Not in this executable: sword= and phase= do nothing, and every spider is as the game has it.";
            return SpidersState.Off;
        }

        if (marked)
        {
            var version = ReadU32(FileOffset(SpiderPatch.DataVa) + SpiderPatch.VersionAt);
            if (version == SpiderPatch.Version && SpiderPatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                SpiderCode.Value.All(c => BytesAre(c.Start, c.Bytes)))
            {
                detail = $"In (version {version}, in game code nothing runs): a spider with sword=1 is a Sword Spider, with " +
                         "phase=1 a Phase Spider. It works with or without three players and the other cards.";
                return SpidersState.On;
            }

            if (version == 1 && SpiderV1Present())
            {
                detail = "In as version 1 (test 1's): Sword Spiders only, in test 1's brighter red. Saving brings it up to date " +
                         $"(version {SpiderPatch.Version}: Phase Spiders too, and a darker red).";
                return SpidersState.Outdated;
            }

            detail = "The executable has the spiders' mark, but its code or hooks aren't what WorldExplorer writes.";
            return SpidersState.Unrecognized;
        }

        var odd = SpiderPatch.Hooks.Where((h, i) => hooks[i] != h.Game).Select(h => h.Va).First();
        detail = $"The game's code at 0x{odd:X8}, where the spiders hook in, has been changed by something else, so WorldExplorer " +
                 "leaves it alone.";
        return SpidersState.Unrecognized;
    }

    public SpidersState GetSpidersState() => GetSpidersState(out _);

    /// <summary>True when the spiders patch is in, as WorldExplorer writes it.</summary>
    public bool HasSpiders => GetSpidersState() == SpidersState.On;

    /// <summary>Version 1: its hooks and its six stretches as it writes them (its data block, "SPDR" version 1, among them).</summary>
    private bool SpiderV1Present() =>
        SpiderPatch.V1Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Patched) &&
        SpiderV1Code.Value.All(c => BytesAre(c.Start, c.Bytes));

    /// <summary>
    /// Why the spiders can't be put in (the file is <see cref="SpidersState.Off"/> but something else is where they go), or null
    /// when they can or are in. Unrecognized: GetSpidersState's detail.
    /// </summary>
    public string? SpidersCantGoIn()
    {
        var state = GetSpidersState(out var detail);
        return state switch
        {
            SpidersState.Off => SpidersProblem(),
            SpidersState.Unrecognized => detail,
            _ => null
        };
    }

    /// <summary>Why the spiders can't go into this file (which doesn't have them), or null when they can.</summary>
    private string? SpidersProblem()
    {
        if (!SpidersFit) return "The file is too short to be this game's executable.";
        foreach (var (va, game, _, what) in SpiderPatch.Hooks)
        {
            if (ReadU32(FileOffset(va)) != game)
                return $"The game's code at 0x{va:X8} ({what}) has been changed by another patch.";
        }

        // the game's own segment loads the stretches (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        var last = SpiderPatch.Stretches.Max(s => s.End);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(last))
            return "The executable's first program header isn't the game's.";
        foreach (var (start, end, _) in SpiderPatch.Stretches)
        {
            if (Pool3StretchHolds(start) == Pool3Holds.Other)
                return $"The unused game code at 0x{start:X8}-0x{end - 1:X8}, where the spiders go, holds something else: another " +
                       "patch uses it.";
        }

        return null;
    }

    /// <summary>
    /// Puts the spiders patch in (version 2; version 1 is brought up to date) or takes it out (the game's words back at its hooks
    /// and the game's own code back in its stretches). Throws <see cref="InvalidOperationException"/> when the file is
    /// <see cref="SpidersState.Unrecognized"/> or can't take it.
    /// </summary>
    public void SetSpiders(bool on)
    {
        var state = GetSpidersState(out var detail);
        if (state == SpidersState.Unrecognized)
            throw new InvalidOperationException("The spiders can't be put in or taken out: " + detail);
        if (!on)
        {
            if (state != SpidersState.Off) RemoveSpiderCode(state);
            return;
        }

        if (state == SpidersState.On) return;
        var copy = (byte[])_data.Clone();
        if (state == SpidersState.Outdated) RemoveSpiderCode(state);
        if (SpidersProblem() is { } problem)
        {
            _data = copy;
            throw new InvalidOperationException("The spiders can't be put in: " + problem);
        }

        foreach (var (start, _, bytes) in SpiderCode.Value) bytes.CopyTo(_data, FileOffset(start));
        foreach (var (va, _, patched, _) in SpiderPatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>Takes the spiders out (Off does nothing).</summary>
    public void RemoveSpiders() => SetSpiders(false);

    private void RemoveSpiderCode(SpidersState state)
    {
        foreach (var (va, game, _, _) in SpiderPatch.Hooks) WriteU32(FileOffset(va), game);
        var stretches = state == SpidersState.Outdated
            ? SpiderPatch.V1Stretches.Select(s => s.Start)
            : SpiderPatch.Stretches.Select(s => s.Start);
        foreach (var start in stretches) Pool3Original(start).CopyTo(_data, FileOffset(start));
    }

    // ═══════════════════════════════ a spider's properties ═══════════════════════════════

    /// <summary>
    /// What a spider of <paramref name="className"/> (SmallSpider or Spider) with <paramref name="properties"/> is with this
    /// executable: a Sword Spider, a Phase Spider, both or an ordinary one, and what is wrong (no patch, a property the game
    /// doesn't read).
    /// </summary>
    public SpiderCheck CheckSpider(string className, IReadOnlyList<string> properties)
    {
        var state = GetSpidersState(out var detail);
        var check = DescribeSpider(className, properties, state switch
        {
            SpidersState.On or SpidersState.Outdated => true,
            SpidersState.Off => false,
            _ => null
        }, state == SpidersState.Outdated);
        if (state != SpidersState.Unrecognized || check.Kind == SpiderKind.Ordinary) return check;
        var problems = new List<string> { detail + " Unless that code is the spiders patch, sword= and phase= do nothing." };
        problems.AddRange(check.Problems);
        return check with { Problems = problems };
    }

    /// <summary>
    /// What a spider of <paramref name="className"/> with <paramref name="properties"/> is: with <paramref name="patchIn"/> true
    /// the executable has the spiders patch (<paramref name="outdated"/>: test 1's version), false it hasn't, null when there's
    /// no executable to say.
    /// </summary>
    public static SpiderCheck DescribeSpider(string className, IReadOnlyList<string> properties, bool? patchIn, bool outdated = false)
    {
        var giant = className == LevelObjects.SpiderClass;
        var kind = LevelObjects.SpiderKindOf(properties);
        var problems = LevelObjects.SpiderUnread(properties).ToList();
        var what = giant ? "giant spider" : "small spider";
        var walk = giant ? 80 : 50;
        var run = giant ? 160 : 120;
        var haste = SpiderPatch.Haste;
        var sword = $"twice as fast (it walks at {walk * haste:0} and runs at {run * haste:0}, the game's {walk} and {run}; every " +
                    "animation, its bite too, plays twice as fast, and it pauses half as long after a bite), with " +
                    $"{SpiderPatch.HealthFactor:0.#} times the health and XP";
        var phase = $"while chasing a hero {SpiderPatch.BlinkNear:0} to {SpiderPatch.BlinkFar:0} away (and no more than " +
                    $"{SpiderPatch.BlinkLevel:0} above or below), it vanishes in a sparkle and appears behind him, or at his side " +
                    $"when a wall or a drop is in the way, then waits 4 to 6 seconds before it can blink again";
        var note = kind switch
        {
            SpiderKind.Sword => $"A Sword Spider ({what}): {sword}. Tinted dark red.",
            SpiderKind.Phase => $"A Phase Spider ({what}): {phase}. Otherwise an ordinary {what}; tinted violet.",
            SpiderKind.SwordAndPhase => $"A Sword and Phase Spider ({what}): {sword}; and {phase}. Tinted crimson.",
            _ => $"An ordinary {what}. sword=1 makes it a Sword Spider (hasted and tougher), phase=1 a Phase Spider (it blinks " +
                 "behind the hero it chases); both together are allowed."
        };
        if (kind != SpiderKind.Ordinary)
        {
            if (patchIn == false)
                problems.Insert(0, "The executable doesn't have Sword & Phase Spiders (Executable Tuning: Enhancements): without " +
                                   $"it the game ignores sword= and phase= and this is an ordinary {what}.");
            else if (outdated)
                problems.Insert(0, (kind.HasFlag(SpiderKind.Phase)
                                       ? "The executable has the spiders' first test version, which has no Phase Spiders: phase= " +
                                         "does nothing there. "
                                       : "The executable has the spiders' first test version, in its brighter red. ") +
                                   "Save it again in Executable Tuning to bring it up to date.");
            else if (patchIn == null)
                note += " It needs Sword & Phase Spiders in the executable (Executable Tuning: Enhancements).";
        }
        else if (patchIn == false)
        {
            note += " The executable doesn't have Sword & Phase Spiders yet (Executable Tuning: Enhancements).";
        }

        return new SpiderCheck(kind, giant, note, problems);
    }
}
