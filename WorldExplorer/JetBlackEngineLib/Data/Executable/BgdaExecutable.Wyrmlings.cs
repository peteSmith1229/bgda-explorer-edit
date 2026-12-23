// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Wyrmlings.cs
//
// White dragon wyrmlings: Ciraxis shrunk to a normal monster. Wyrmlings test 2 was played in the game on 12 December 2026
// ("This works much better now").
//
// What the patch does (wyrmling.py, version 2; the bytes in BgdaWyrmlingPatch.cs):
//   - which: the object factory's Dragon call (0x001227BC) goes to the patch, which runs the game's constructor and then
//     reads scale= (FUN_0012CB48: atoi, 0 without one). 0 or less, or 100, is Ciraxis; otherwise a wyrmling at that
//     percentage of his size (10-300; below 10 counts as 10, above 300 as 300), k = scale / 100;
//   - every Dragon gets its numbers in its object (+0x2AA, +0x2E8-0x2FF; Ciraxis his own, so he is the game's), which twenty
//     of his code's loads now read where they read his constants: the breath's and frost mist's start, the bone scale, the
//     stomp's and wing gust's reach, the claw's and gust's damage. A wyrmling is marked (+0x2A8) and drawn at 0.8 k, its
//     model, radius and four hit zones x k, its health and XP x k^2 (health at most 32,000), its stomp's damage x k;
//   - a wyrmling has none of his boss ways: no boss bar, boss music or its stop, no "ciraxisDead" (ICECAVE3's exit), no
//     camera pull-back (it goes when its death animation ends), no ice from the ceiling; its shakes are x k; its ice-armour
//     plates break at the same share of its health as his; its breath boulders are drawn x k, do 2-3 x its claw's damage
//     and spare any creature but a hero;
//   - with Aggressive Bosses (the feats patch), a wyrmling goes round its frost ring and its halved flight timers, as the
//     game does without them (version 2; version 1, test 1's, let it use them). Ciraxis keeps them.
//
// Where it lives: 22 stretches of the third pool (BgdaPool3.cs), none any spider version's or the Champions', 1,268 bytes;
// 38 hooks (18 calls into its code, 20 loads), none any other patch's: none of the words the feats patch writes or checks
// in the dragon's code. A test build's tripwires in a stretch (pool3.py) count as free. Taking it out puts the game's words
// and code back.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has White Dragon Wyrmlings.</summary>
public enum WyrmlingsState
{
    /// <summary>Not in: scale= does nothing and every Dragon is Ciraxis.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it (version 2).</summary>
    On,

    /// <summary>Something else is where the patch goes (or test 1's version): WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>What a wyrmling of a scale is like (<see cref="BgdaExecutable.WyrmlingStatsFor"/>).</summary>
/// <param name="Scale">The scale the patch uses (10-300, not 100).</param>
/// <param name="Health">Its health on Normal with one player (Ciraxis's 1500 x the square of scale / 100; the difficulty and
/// players scale it as his).</param>
/// <param name="Share">Its health and XP as a share of Ciraxis's (the square of scale / 100).</param>
/// <param name="Damage">Its claw's and wing gust's damage (Ciraxis's 10 x scale / 100, rounded).</param>
/// <param name="BoulderMin">Its breath boulders' least damage (2 x <paramref name="Damage"/>; Ciraxis's 20).</param>
/// <param name="BoulderMax">Their most (3 x <paramref name="Damage"/>; Ciraxis's 30).</param>
public sealed record WyrmlingStats(int Scale, int Health, double Share, int Damage, int BoulderMin, int BoulderMax);

/// <summary>What the game makes of a Dragon's properties (<see cref="BgdaExecutable.CheckDragon"/>).</summary>
/// <param name="Scale">The scale the patch uses, or null when the Dragon is Ciraxis himself.</param>
/// <param name="Note">What it is, in a sentence or two.</param>
/// <param name="Problems">What makes it other than the properties say, worst first; empty when nothing does.</param>
public sealed record WyrmlingCheck(int? Scale, string Note, IReadOnlyList<string> Problems);

public partial class BgdaExecutable
{
    /// <summary>The version of White Dragon Wyrmlings WorldExplorer writes.</summary>
    public const int WyrmlingsVersion = WyrmlingPatch.Version;

    /// <summary>The bytes of the third pool the wyrmlings take, and in how many of its stretches.</summary>
    public static int WyrmlingsBytes => WyrmlingPatch.Stretches.Sum(s => s.End - s.Start);

    public static int WyrmlingsStretches => WyrmlingPatch.Stretches.Length;

    /// <summary>The starts of the third pool's stretches the wyrmlings take.</summary>
    public static IReadOnlyList<int> WyrmlingsStretchStarts => WyrmlingPatch.Stretches.Select(s => s.Start).ToList();

    /// <summary>The card's name on Executable Tuning's Enhancements tab, which the notes point to.</summary>
    public const string WyrmlingsCardName = "White Dragon Wyrmlings";

    /// <summary>What every wyrmling does, as a sentence or two starting "A wyrmling".</summary>
    public static string WyrmlingEveryText =>
        "A wyrmling is Ciraxis, the white dragon, shrunk and fighting as an ordinary monster. It has his model and his moves: " +
        "it stays where it is, claws a hero at its head, breathes ice boulders at one in front of it, jumps round with a stomp " +
        "at one behind it, and now and then takes off with a wing gust and lands somewhere else near a hero. Its ice-armour " +
        "plates break off as it weakens. Everything scales with its size: its claw and wing gust, its boulders (which spare " +
        "other monsters), its stomp and its shakes; its health and XP with the square of it. It has none of his boss ways: no " +
        "boss bar, no boss music, no ciraxisDead flag (killing it never opens ICECAVE3's exit), no camera pull-back and no ice " +
        "from the ceiling, and Aggressive Bosses leaves it alone.";

    /// <summary>Ciraxis's health on Normal with one player, his claw's and wing gust's damage, and his breath boulders' least
    /// and most, which a wyrmling's are k^2 or k times (k = scale / 100).</summary>
    public const int CiraxisHealth = WyrmlingPatch.CiraxisHealth, CiraxisDamage = WyrmlingPatch.CiraxisDamage,
        CiraxisBoulderMin = WyrmlingPatch.BoulderMin, CiraxisBoulderMax = WyrmlingPatch.BoulderMax;

    /// <summary>"At scale=33 it has ...": a wyrmling at Add Object's preset size against Ciraxis, in a sentence.</summary>
    public static string WyrmlingAtThirdText
    {
        get
        {
            var scale = LevelObjects.WyrmlingScale(LevelObjects.DragonScaleValue(new[] { LevelObjects.WyrmlingPreset }))!.Value;
            var st = WyrmlingStatsFor(scale);
            return $"At {LevelObjects.WyrmlingPreset} it has {st.Health:N0} health on Normal with one player (Ciraxis " +
                   $"{CiraxisHealth:N0}), {Share(st.Share)} of his XP, a claw and wing gust of {st.Damage} (his {CiraxisDamage}) and " +
                   $"breath boulders of {st.BoulderMin} to {st.BoulderMax} (his {CiraxisBoulderMin} to {CiraxisBoulderMax}).";
        }
    }

    private static readonly byte[] WyrmlingMark = Encoding.ASCII.GetBytes(WyrmlingPatch.Mark);

    private static readonly Lazy<(int Start, int End, byte[] Bytes)[]> WyrmlingCode =
        new(() => WyrmlingPatch.Stretches.Select(s => (s.Start, s.End, Convert.FromBase64String(s.Base64))).ToArray());

    // ═══════════════════════════════ the patch ═══════════════════════════════

    private bool WyrmlingsFit =>
        Pool3.Stretches.All(s => FileOffset(s.End) <= _data.Length) &&
        WyrmlingPatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length);

    /// <summary>Whether White Dragon Wyrmlings is in: Off, On or Unrecognized; <paramref name="detail"/> says what was found, in
    /// a sentence.</summary>
    public WyrmlingsState GetWyrmlingsState(out string detail)
    {
        if (NotOnUs("Wyrmlings aren't converted") is { } us)
        {
            detail = us;
            return WyrmlingsState.Unrecognized;
        }

        if (!WyrmlingsFit)
        {
            detail = "The file is too short to be this game's executable.";
            return WyrmlingsState.Unrecognized;
        }

        var marked = BytesAre(WyrmlingPatch.DataVa, WyrmlingMark);
        var hooks = WyrmlingPatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && WyrmlingPatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            detail = "Not in this executable: scale= does nothing, and every Dragon is Ciraxis.";
            return WyrmlingsState.Off;
        }

        if (marked)
        {
            var found = ReadU32(FileOffset(WyrmlingPatch.DataVa) + WyrmlingPatch.VersionAt);
            if (found == WyrmlingPatch.Version && WyrmlingPatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                WyrmlingCode.Value.All(c => BytesAre(c.Start, c.Bytes)))
            {
                detail = $"In (version {found}, in game code nothing runs): a {WyrmlingPatch.ClassName} with scale= is a wyrmling " +
                         "at that percentage of Ciraxis's size. It works with or without three players and the other cards.";
                return WyrmlingsState.On;
            }

            detail = found is >= 1 and < WyrmlingPatch.Version
                ? $"The executable has the wyrmlings' test version {found} (wyrmling.py), which WorldExplorer doesn't update: start " +
                  "from a build without the wyrmlings, and put them in here."
                : "The executable has the wyrmlings' mark, but their code or hooks aren't what WorldExplorer writes.";
            return WyrmlingsState.Unrecognized;
        }

        var odd = WyrmlingPatch.Hooks.Where((h, i) => hooks[i] != h.Game).Select(h => h.Va).First();
        detail = $"The game's code at 0x{odd:X8}, where the wyrmlings hook in, has been changed by something else, so " +
                 "WorldExplorer leaves it alone.";
        return WyrmlingsState.Unrecognized;
    }

    public WyrmlingsState GetWyrmlingsState() => GetWyrmlingsState(out _);

    /// <summary>True when White Dragon Wyrmlings is in, as WorldExplorer writes it.</summary>
    public bool HasWyrmlings => GetWyrmlingsState() == WyrmlingsState.On;

    /// <summary>
    /// Why the wyrmlings can't be put in (the file is <see cref="WyrmlingsState.Off"/> but something else is where they go), or
    /// null when they can or are in. Unrecognized: GetWyrmlingsState's detail.
    /// </summary>
    public string? WyrmlingsCantGoIn()
    {
        var state = GetWyrmlingsState(out var detail);
        return state switch
        {
            WyrmlingsState.Off => WyrmlingsProblem(),
            WyrmlingsState.Unrecognized => detail,
            _ => null
        };
    }

    /// <summary>Why the wyrmlings can't go into this file (which doesn't have them), or null when they can.</summary>
    private string? WyrmlingsProblem()
    {
        if (!WyrmlingsFit) return "The file is too short to be this game's executable.";
        foreach (var (va, game, _, what) in WyrmlingPatch.Hooks)
        {
            if (ReadU32(FileOffset(va)) != game)
                return $"The game's code at 0x{va:X8} ({what}) has been changed by another patch.";
        }

        // the game's own segment loads the stretches (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        var last = WyrmlingPatch.Stretches.Max(s => s.End);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(last))
            return "The executable's first program header isn't the game's.";
        foreach (var (start, end, _) in WyrmlingPatch.Stretches)
        {
            if (Pool3StretchHolds(start) == Pool3Holds.Other)
                return $"The unused game code at 0x{start:X8}-0x{end - 1:X8}, where the wyrmlings go, holds something else: " +
                       "another patch uses it.";
        }

        return null;
    }

    /// <summary>
    /// Puts White Dragon Wyrmlings in (version 2) or takes it out (the game's words back at its hooks and the game's own code
    /// back in its stretches). Throws <see cref="InvalidOperationException"/> when the file is
    /// <see cref="WyrmlingsState.Unrecognized"/> or can't take it.
    /// </summary>
    public void SetWyrmlings(bool on)
    {
        var state = GetWyrmlingsState(out var detail);
        if (state == WyrmlingsState.Unrecognized)
            throw new InvalidOperationException("The wyrmlings can't be put in or taken out: " + detail);
        if (!on)
        {
            if (state == WyrmlingsState.On)
            {
                foreach (var (va, game, _, _) in WyrmlingPatch.Hooks) WriteU32(FileOffset(va), game);
                foreach (var (start, _, _) in WyrmlingPatch.Stretches) Pool3Original(start).CopyTo(_data, FileOffset(start));
            }

            return;
        }

        if (state == WyrmlingsState.On) return;
        if (WyrmlingsProblem() is { } problem) throw new InvalidOperationException("The wyrmlings can't be put in: " + problem);
        foreach (var (start, _, bytes) in WyrmlingCode.Value) bytes.CopyTo(_data, FileOffset(start));
        foreach (var (va, _, patched, _) in WyrmlingPatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>Takes the wyrmlings out (Off does nothing).</summary>
    public void RemoveWyrmlings() => SetWyrmlings(false);

    // ═══════════════════════════════ a Dragon's scale= ═══════════════════════════════

    /// <summary>
    /// What a wyrmling of <paramref name="scale"/> is like, as the patch makes it in the EE's single precision: k = scale / 100,
    /// health (int)(1500 x k x k + 0.5) at most 32,000, damage (int)(10 x k + 0.5). Throws for a scale the patch never uses.
    /// </summary>
    public static WyrmlingStats WyrmlingStatsFor(int scale)
    {
        if (scale < WyrmlingPatch.ScaleMin || scale > WyrmlingPatch.ScaleMax || scale == WyrmlingPatch.CiraxisScale)
            throw new ArgumentOutOfRangeException(nameof(scale), $"A wyrmling's scale is {WyrmlingPatch.ScaleMin}-" +
                                                                 $"{WyrmlingPatch.ScaleMax}, not {WyrmlingPatch.CiraxisScale}.");
        var k = scale / 100f;
        var share = k * k;
        var health = Math.Min(32000, (int)(WyrmlingPatch.CiraxisHealth * share + 0.5f));
        var damage = (int)(WyrmlingPatch.CiraxisDamage * k + 0.5f);
        return new WyrmlingStats(scale, health, share, damage, 2 * damage, 3 * damage);
    }

    /// <summary>What a Dragon with <paramref name="properties"/> is with this executable: Ciraxis or a wyrmling of a size, and
    /// what is wrong (no patch, a property the game doesn't read).</summary>
    public WyrmlingCheck CheckDragon(IReadOnlyList<string> properties)
    {
        var state = GetWyrmlingsState(out var detail);
        var check = DescribeDragon(properties, state switch
        {
            WyrmlingsState.On => true,
            WyrmlingsState.Off => false,
            _ => null
        });
        if (state != WyrmlingsState.Unrecognized || check.Scale == null) return check;
        var problems = new List<string> { detail + " Unless that code is the wyrmlings patch, scale= does nothing." };
        problems.AddRange(check.Problems);
        return check with { Problems = problems };
    }

    /// <summary>
    /// What a Dragon with <paramref name="properties"/> is: with <paramref name="patchIn"/> true the executable has White Dragon
    /// Wyrmlings, false it hasn't, null when there's no executable to say.
    /// </summary>
    public static WyrmlingCheck DescribeDragon(IReadOnlyList<string> properties, bool? patchIn)
    {
        var problems = LevelObjects.DragonScaleUnread(properties).ToList();
        var typed = LevelObjects.DragonScaleValue(properties);
        var scale = LevelObjects.WyrmlingScale(typed);
        string note;
        if (scale is { } sc)
        {
            var st = WyrmlingStatsFor(sc);
            var clamp = typed < WyrmlingPatch.ScaleMin ? $" (scale={typed} counts as {WyrmlingPatch.ScaleMin}, the least)"
                : typed > WyrmlingPatch.ScaleMax ? $" (scale={typed} counts as {WyrmlingPatch.ScaleMax}, the most)"
                : "";
            note = $"A white dragon wyrmling at {sc}% of Ciraxis's size{clamp}: {st.Health:N0} health on Normal with one player " +
                   $"(Ciraxis has {CiraxisHealth:N0}; the difficulty and players scale it as his), {Share(st.Share)} of " +
                   $"his XP, a claw and wing gust of {st.Damage} (his {CiraxisDamage}) and breath boulders of " +
                   $"{st.BoulderMin} to {st.BoulderMax} (his {CiraxisBoulderMin} to {CiraxisBoulderMax}), which " +
                   "spare other monsters. It has none of his boss ways: no boss bar or music, and killing it never opens " +
                   "ICECAVE3's exit.";
            if (patchIn == false)
                problems.Insert(0, $"The executable doesn't have {WyrmlingsCardName} (Executable Tuning: Enhancements): without it " +
                                   "the game ignores scale= and this Dragon is Ciraxis himself, the boss.");
            else if (patchIn == null)
                note += $" It needs {WyrmlingsCardName} in the executable (Executable Tuning: Enhancements).";
        }
        else
        {
            var why = typed == WyrmlingPatch.CiraxisScale ? " (scale=100 is his own size)"
                : typed is { } t ? $" (scale={t} isn't a size)"
                : "";
            note = $"Ciraxis himself, the white dragon{why}: his boss bar and music, and when he dies the music stops and " +
                   "ciraxisDead is set (ICECAVE3's exit opens); outside ICECAVE3 the game draws him a quarter bigger. Give it scale= " +
                   $"(for example {LevelObjects.WyrmlingPreset}, a third of his size) to make a wyrmling" +
                   (patchIn == false ? $", with {WyrmlingsCardName} in the executable (Executable Tuning: Enhancements)." : ".");
        }

        return new WyrmlingCheck(scale, note, problems);
    }
}
