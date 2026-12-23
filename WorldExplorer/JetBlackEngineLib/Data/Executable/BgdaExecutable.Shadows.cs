// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Shadows.cs
//
// Shadows: the crypt ghost made a fighting monster. Shadows test 1 was played in the game on 10 December 2026 ("Shadows are
// working perfectly").
//
// What the patch does (shadows.py, version 1; the bytes in BgdaShadowPatch.cs):
//   - which: the object factory's GhostMale call (0x00122C08) goes to the patch, which reads shadow= (FUN_0012CB48: atoi,
//     0 without one). The game's GhostMale constructor looks for its properties at +0x2C, where the factory never puts them,
//     so a ghost has none; the patch puts them there to read shadow=, and takes them away again from an ordinary ghost (the
//     game's ghost, byte for byte). Above 0 it is a Shadow, which keeps them (callName, deathScript and the rest work);
//   - a Shadow: the ghost's vtable with three methods of its own; not friendly, skipped or passed through (flags without
//     0x40005); undead (a disruption weapon slays it, as a skeleton or a zombie); the game's monster stats with factors of its
//     own (health 1.25, damage 1.2, XP 1.5);
//   - its think: the game's hit processing (no blood or gore), status effects and knock-back; it sees a hero within 400 with
//     a clear line, walks to him with the game's walk (collisions, round what is in the way), and in reach touches him every
//     40 to 80 frames with the game's blow (no swing: the ghost has no attack animation). What the touch takes from him heals
//     it, up to its full health, with a violet flash and a disruption weapon's crackle. 150 to 450 from him it blinks behind
//     him as the Phase Spiders do (every 4 to 6 seconds at most). When it dies (the game's death script and XP) it sparkles
//     and fades away over a second;
//   - its look: dark (the lights multiplied by 0.12, 0.10, 0.18) and see-through (0.55 of the scene; the ghost 0.3).
//
// Where it lives: 17 stretches of the fourth pool (BgdaPool4.cs), 3,220 bytes: its code in 15 of them, its vtable in
// ShatterSpell's unused vtable and its numbers in IceChunk's. More shop items' item names take pool 4's stretches from the
// bottom up and skip these; names already where the Shadows go are moved round them when the Shadows go in (as if the Shadows
// had been put in first), when there's room for them there. A test build's tripwires in a stretch (pool4.py) count as free. Taking it out puts the game's
// word and bytes back.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has the Shadows.</summary>
public enum ShadowsState
{
    /// <summary>Not in: shadow= does nothing and every ghost is the game's.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it (version 1).</summary>
    On,

    /// <summary>Something else is where the patch goes: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>What the game makes of an object's shadow= (<see cref="BgdaExecutable.CheckShadow"/>).</summary>
/// <param name="IsGhost">True when the class is the crypt ghost's (GhostMale), the one that reads shadow=.</param>
/// <param name="IsShadow">True when it is a Shadow with the patch in (a GhostMale with shadow= above 0).</param>
/// <param name="Note">What it is, in a sentence or two.</param>
/// <param name="Problems">What makes it other than the properties say, worst first; empty when nothing does.</param>
public sealed record ShadowCheck(bool IsGhost, bool IsShadow, string Note, IReadOnlyList<string> Problems);

public partial class BgdaExecutable
{
    /// <summary>The version of the Shadows WorldExplorer writes.</summary>
    public const int ShadowsVersion = ShadowPatch.Version;

    /// <summary>The bytes of the fourth pool the Shadows take, and in how many of its stretches.</summary>
    public static int ShadowsBytes => ShadowPatch.Stretches.Sum(s => s.End - s.Start);

    public static int ShadowsStretches => ShadowPatch.Stretches.Length;

    /// <summary>The starts of the fourth pool's stretches the Shadows take.</summary>
    public static IReadOnlyList<int> ShadowsStretchStarts => ShadowPatch.Stretches.Select(s => s.Start).ToList();

    /// <summary>The card's name on Executable Tuning's Enhancements tab, which the notes point to.</summary>
    public const string ShadowsCardName = "Shadows";

    /// <summary>A Shadow's health, damage and XP factors (of the game's monster stats; a skeleton's damage is 1.2 too, its XP
    /// 0.8), its speed (a skeleton chases at 100) and how far it sees.</summary>
    public const float ShadowHealth = ShadowPatch.Health, ShadowDamage = ShadowPatch.Damage, ShadowXp = ShadowPatch.Xp,
        ShadowSpeed = ShadowPatch.Speed, ShadowSight = ShadowPatch.Sight;

    /// <summary>"every 0.8 to 1.6 seconds": how often it touches a hero in reach.</summary>
    public static string ShadowTouchText =>
        $"every {ShadowPatch.TouchMin / 50.0:0.0#} to {(ShadowPatch.TouchMin + ShadowPatch.TouchSpan - 1) / 50.0:0.0#} seconds";

    /// <summary>What every Shadow does, as a sentence or two starting "A Shadow".</summary>
    public static string ShadowEveryText =>
        "A Shadow is the crypt ghost drawn dark and see-through, and it fights: within " +
        $"{ShadowSight:0} of a hero, with a clear line, it walks to him (round walls, not through them) and touches him " +
        $"{ShadowTouchText}, with no swing; what the touch takes from him heals it, up to its full health, with a violet flash " +
        $"and a crackle. From {ShadowPatch.BlinkNear:0} to {ShadowPatch.BlinkFar:0} away it blinks behind him, as the Phase " +
        $"Spiders do (every {ShadowPatch.BlinkMin / 50.0:0} to {(ShadowPatch.BlinkMin + ShadowPatch.BlinkSpan - 1) / 50.0:0} " +
        "seconds at most). It doesn't bleed; it is undead (a disruption weapon slays it at a blow); when it dies it sparkles " +
        $"and fades away. Against a skeleton of the same level it has {ShadowHealth / SkeletonHealth:0.##} times the health, " +
        (ShadowDamage == SkeletonDamage ? "the same damage" : $"{ShadowDamage / SkeletonDamage:0.##} times the damage") +
        $" and {ShadowXp / SkeletonXp:0.#} times the XP.";

    /// <summary>A skeleton's factors of the game's monster stats (FUN_0010D7C0 from its constructor), which the notes compare a
    /// Shadow's with.</summary>
    private const float SkeletonHealth = 1.0f, SkeletonDamage = 1.2f, SkeletonXp = 0.8f;

    private static readonly byte[] ShadowMark = Encoding.ASCII.GetBytes(ShadowPatch.Mark);

    private static readonly Lazy<(int Start, int End, byte[] Bytes)[]> ShadowCode =
        new(() => ShadowPatch.Stretches.Select(s => (s.Start, s.End, Convert.FromBase64String(s.Base64))).ToArray());

    // ═══════════════════════════════ the patch ═══════════════════════════════

    private bool ShadowsFit =>
        Pool4InFile && ShadowPatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length);

    /// <summary>Whether the Shadows are in: Off, On or Unrecognized; <paramref name="detail"/> says what was found, in a
    /// sentence.</summary>
    public ShadowsState GetShadowsState(out string detail)
    {
        if (NotOnUs("Shadows aren't converted") is { } us)
        {
            detail = us;
            return ShadowsState.Unrecognized;
        }

        if (!ShadowsFit)
        {
            detail = "The file is too short to be this game's executable.";
            return ShadowsState.Unrecognized;
        }

        var marked = BytesAre(ShadowPatch.DataVa, ShadowMark);
        var hooks = ShadowPatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && ShadowPatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            detail = "Not in this executable: shadow= does nothing, and every ghost is the game's.";
            return ShadowsState.Off;
        }

        if (marked)
        {
            var found = ReadU32(FileOffset(ShadowPatch.DataVa) + ShadowPatch.VersionAt);
            if (found == ShadowPatch.Version && ShadowPatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                ShadowCode.Value.All(c => BytesAre(c.Start, c.Bytes)))
            {
                detail = $"In (version {found}, in game code nothing runs): a {ShadowPatch.ClassName} with shadow=1 is a Shadow. " +
                         "It works with or without three players and the other cards.";
                return ShadowsState.On;
            }

            detail = "The executable has the Shadows' mark, but its code or hook isn't what WorldExplorer writes.";
            return ShadowsState.Unrecognized;
        }

        var odd = ShadowPatch.Hooks.Where((h, i) => hooks[i] != h.Game).Select(h => h.Va).First();
        detail = $"The game's code at 0x{odd:X8}, where the Shadows hook in, has been changed by something else, so " +
                 "WorldExplorer leaves it alone.";
        return ShadowsState.Unrecognized;
    }

    public ShadowsState GetShadowsState() => GetShadowsState(out _);

    /// <summary>True when the Shadows are in, as WorldExplorer writes them.</summary>
    public bool HasShadows => GetShadowsState() == ShadowsState.On;

    /// <summary>
    /// Why the Shadows can't be put in (the file is <see cref="ShadowsState.Off"/> but something else is where they go), or
    /// null when they can or are in. Unrecognized: GetShadowsState's detail.
    /// </summary>
    public string? ShadowsCantGoIn()
    {
        var state = GetShadowsState(out var detail);
        return state switch
        {
            ShadowsState.Off => ShadowsProblem(),
            ShadowsState.Unrecognized => detail,
            _ => null
        };
    }

    /// <summary>Why the Shadows can't go into this file (which doesn't have them), or null when they can.</summary>
    private string? ShadowsProblem()
    {
        if (!ShadowsFit) return "The file is too short to be this game's executable.";
        foreach (var (va, game, _, what) in ShadowPatch.Hooks)
        {
            if (ReadU32(FileOffset(va)) != game)
                return $"The game's code at 0x{va:X8} ({what}) has been changed by another patch.";
        }

        // the game's own segment loads the stretches (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        var last = ShadowPatch.Stretches.Max(s => s.End);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(last))
            return "The executable's first program header isn't the game's.";
        var names = ShopNamesWhereShadowsGo();
        foreach (var (start, end, _) in ShadowPatch.Stretches)
        {
            if (Pool4StretchHolds(start) != Pool4Holds.Other || names.Contains(start)) continue;
            return $"The unused game code at 0x{start:X8}-0x{end - 1:X8}, where the Shadows go, holds something else: another " +
                   "patch uses it.";
        }

        return names.Count == 0 ? null : WithShopNamesMoved(out _);
    }

    /// <summary>
    /// The stretches where the Shadows go that hold More shop items' item names (none when the patch isn't in): putting the
    /// Shadows in moves the names round them (<see cref="ShadowsMoveShopNames"/>). The shops' patch's own three stretches (its
    /// code and header) are never the Shadows' (BgdaShadowsTests), so only names are ever moved.
    /// </summary>
    private IReadOnlyList<int> ShopNamesWhereShadowsGo()
    {
        var shops = ShopExtrasStretches();
        return ShadowPatch.Stretches.Select(s => s.Start)
            .Where(start => shops.Contains(start) && Pool4StretchHolds(start) == Pool4Holds.Other)
            .ToList();
    }

    /// <summary>True when putting the Shadows in moves More shop items' item names round them: some are where they go.</summary>
    public bool ShadowsMoveShopNames => GetShadowsState() == ShadowsState.Off && ShopNamesWhereShadowsGo().Count > 0;

    /// <summary>
    /// This file with the Shadows in and More shop items' item names placed round them, in <paramref name="data"/> (the same
    /// as putting the Shadows in first, then the shops' items); or why the names don't fit round them.
    /// </summary>
    private string? WithShopNamesMoved(out byte[] data)
    {
        var settings = GetShopExtras();
        var work = new BgdaExecutable((byte[])_data.Clone(), FilePath);
        work.TakeShopExtrasOut();
        work.WriteShadows();
        data = work._data;
        if (work.ShopExtrasProblem(settings) is { } problem)
            return $"{ShopExtrasName}' item names are where the Shadows go, and they don't fit round them ({problem}): take " +
                   "some of the shops' extra items out (Items tab, Shops page), or use shorter text.";
        work.SetShopExtras(settings);
        data = work._data;
        return null;
    }

    /// <summary>The Shadows' stretches and hook, written.</summary>
    private void WriteShadows()
    {
        foreach (var (start, _, bytes) in ShadowCode.Value) bytes.CopyTo(_data, FileOffset(start));
        foreach (var (va, _, patched, _) in ShadowPatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>
    /// Puts the Shadows in (version 1) or takes them out (the game's word back at the hook and the game's own bytes back in the
    /// stretches). More shop items' item names where the Shadows go are moved round them. Throws <see cref="InvalidOperationException"/> when the file is <see cref="ShadowsState.Unrecognized"/> or
    /// can't take them.
    /// </summary>
    public void SetShadows(bool on)
    {
        var state = GetShadowsState(out var detail);
        if (state == ShadowsState.Unrecognized)
            throw new InvalidOperationException("The Shadows can't be put in or taken out: " + detail);
        if (!on)
        {
            if (state == ShadowsState.On)
            {
                foreach (var (va, game, _, _) in ShadowPatch.Hooks) WriteU32(FileOffset(va), game);
                foreach (var (start, _, _) in ShadowPatch.Stretches) Pool4Original(start).CopyTo(_data, FileOffset(start));
            }

            return;
        }

        if (state == ShadowsState.On) return;
        if (ShadowsProblem() is { } problem) throw new InvalidOperationException("The Shadows can't be put in: " + problem);
        if (ShopNamesWhereShadowsGo().Count > 0)
        {
            WithShopNamesMoved(out var moved);
            _data = moved;
            return;
        }

        WriteShadows();
    }

    /// <summary>Takes the Shadows out (Off does nothing).</summary>
    public void RemoveShadows() => SetShadows(false);

    // ═══════════════════════════════ an object's shadow= ═══════════════════════════════

    /// <summary>
    /// What an object of <paramref name="className"/> with <paramref name="properties"/> is with this executable: a Shadow, a
    /// ghost, or a class shadow= means nothing to; and what is wrong (no patch, a property the game doesn't read).
    /// </summary>
    public ShadowCheck CheckShadow(string className, IReadOnlyList<string> properties)
    {
        var state = GetShadowsState(out var detail);
        var check = DescribeShadow(className, properties, state switch
        {
            ShadowsState.On => true,
            ShadowsState.Off => false,
            _ => null
        });
        if (state != ShadowsState.Unrecognized || !check.IsGhost || !LevelObjects.IsShadow(properties)) return check;
        var problems = new List<string> { detail + " Unless that code is the Shadows patch, shadow= does nothing." };
        problems.AddRange(check.Problems);
        return check with { Problems = problems };
    }

    /// <summary>
    /// What an object of <paramref name="className"/> with <paramref name="properties"/> is: with <paramref name="patchIn"/>
    /// true the executable has the Shadows, false it hasn't, null when there's no executable to say.
    /// </summary>
    public static ShadowCheck DescribeShadow(string className, IReadOnlyList<string> properties, bool? patchIn)
    {
        var mentioned = LevelObjects.MentionsShadow(properties);
        if (!LevelObjects.IsGhostClass(className))
        {
            var problems = new List<string>();
            if (mentioned)
                problems.Add($"Only a {LevelObjects.GhostClass} (the crypt ghost) can be a Shadow, so shadow= does nothing on a " +
                             $"{className}.");
            return new ShadowCheck(false, false, $"A {className} is never a Shadow.", problems);
        }

        var value = LevelObjects.ShadowValue(properties);
        var shadow = value > 0;
        var unread = LevelObjects.ShadowUnread(properties).ToList();
        var others = properties.Any(p => !LevelObjects.MentionsShadow(new[] { p }) && p.Trim().Length > 0);
        string note;
        if (shadow)
        {
            note = $"A Shadow ({LevelObjects.ShadowKey}={value}). {ShadowEveryText} Unlike an ordinary ghost it gets its " +
                   "properties, so callName and deathScript work on it.";
            if (patchIn == false)
                unread.Insert(0, $"The executable doesn't have {ShadowsCardName} (Executable Tuning: Enhancements): without it the " +
                                 $"game ignores shadow= and this is an ordinary ghost, harmless and without its properties.");
            else if (patchIn == null)
                note += $" It needs {ShadowsCardName} in the executable (Executable Tuning: Enhancements).";
        }
        else
        {
            note = "An ordinary ghost: it drifts about, harmless, and the heroes can't target or hit it. The game gives a ghost " +
                   "none of its properties, so callName and the rest do nothing on it. " +
                   (value is { } v ? $"shadow={v} isn't above 0, so it isn't a Shadow. " : "") +
                   $"shadow=1 makes it a Shadow, with {ShadowsCardName} in the executable (Executable Tuning: Enhancements)" +
                   (patchIn == false ? ", which this executable doesn't have yet." : ".");
            if (others)
                unread.Add("A ghost that isn't a Shadow gets none of its properties: the game ignores them all.");
        }

        return new ShadowCheck(true, shadow && patchIn != false, note, unread);
    }
}
