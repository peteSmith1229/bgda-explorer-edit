// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Champions.cs
//
// Champion monsters: rarer, stronger copies of the game's ordinary monsters. Champion test 1 was played in the game on
// 4 December 2026 ("Champions works great! This brings far more randomness to the game which will surprise experienced
// players").
//
// What the patch does (champions.py, version 1; the bytes in BgdaChampionPatch.cs):
//   - which: at the object factory's one way out (0x001280C8), when it made one of the 31 kinds Improved Enemy AI knows (the
//     32 but the Wisp: no boss, townsperson, ghost, gas spore or wisp), its champion= property (FUN_0012CB48: atoi, 0 without
//     one) decides: below 0 never; 2-9 a Champion with that power; 1 or 10 and up one with a power at random; 0 or none by
//     chance, by the difficulty (gp-0x4EE0): Easy 3%, Normal 5%, Hard 8%, Extreme 12%, the power then at random. The game
//     gives a GelCube and a Slime no properties, so they are Champions by chance only;
//   - its record at +0x2F0-0x2FF (the end of the pool block ALLOC clears, which no kind uses): the mark (its address ^
//     "CHMP"), the power, its loot's flag, its full health, the speed Swift last wrote;
//   - at birth: health x3 (1-32000), armour class x1.25, XP x3, drawn x1.3 as big, and its power's +0x3C bits (an element's
//     immunity; Stoneskin's resistances to blunt, bladed and ranged weapons);
//   - its blows (the damage dispatcher's entry, 0x0011F838; a projectile's owner too): x1.5, and an element power adds its
//     damage type to a share of them, so the game's own code burns, chills, stuns or poisons; Vampiric gets half a landed
//     blow back (0x00120A08); Swift steps its animations twice as fast and keeps its speed at twice the game's, and
//     Regenerating heals 8/256 of its full health every 64 frames when not hit for 150 frames (the animation step,
//     0x00129A60);
//   - dead, once: a second loot from the game's monster drop, its item picked with twice the budget (0x0011F5B0);
//   - its look: the creature draw (0x0010DBE0) wrapped in the lights' tint, its power's colour pulsing.
//
// Where it lives: 22 stretches of the third pool (BgdaPool3.cs), none any spider version's, 2,108 bytes; nine hooks, none any
// other patch's. A test build's tripwires in a stretch (pool3.py) count as free. Taking it out puts the game's words and code
// back.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has Champion Monsters.</summary>
public enum ChampionsState
{
    /// <summary>Not in: champion= does nothing and no monster is a Champion.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it (version 1).</summary>
    On,

    /// <summary>Something else is where the patch goes: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>What the game makes of a monster's champion= (<see cref="BgdaExecutable.CheckChampion"/>).</summary>
/// <param name="CanBe">True when the class is one of the kinds that can be Champions.</param>
/// <param name="Choice">What its properties make it, with the patch in.</param>
/// <param name="Power">With <see cref="ChampionChoice.Power"/>, the power (1 Fiery to 8 Stoneskin); else 0.</param>
/// <param name="Note">What it is, in a sentence or two.</param>
/// <param name="Problems">What makes it other than the properties say, worst first; empty when nothing does.</param>
public sealed record ChampionCheck(bool CanBe, ChampionChoice Choice, int Power, string Note, IReadOnlyList<string> Problems);

public partial class BgdaExecutable
{
    /// <summary>The version of Champion Monsters WorldExplorer writes.</summary>
    public const int ChampionsVersion = ChampionPatch.Version;

    /// <summary>The bytes of the third pool the Champions take, and in how many of its stretches.</summary>
    public static int ChampionsBytes => ChampionPatch.Stretches.Sum(s => s.End - s.Start);

    public static int ChampionsStretches => ChampionPatch.Stretches.Length;

    /// <summary>The card's name on Executable Tuning's Enhancements tab, which the notes point to.</summary>
    public const string ChampionsCardName = "Champion Monsters";

    /// <summary>A Champion's health, armour class, XP and size factors.</summary>
    public const float ChampionHealth = ChampionPatch.HealthFactor, ChampionArmour = ChampionPatch.ArmourFactor,
        ChampionXp = ChampionPatch.XpFactor, ChampionSize = ChampionPatch.SizeFactor;

    /// <summary>A Champion's damage factor (its blows, arrows and spells), and Swift's haste.</summary>
    public const float ChampionDamage = ChampionPatch.Damage / 256f, ChampionSwiftHaste = ChampionPatch.SwiftHaste;

    /// <summary>The powers, 1 to 8 (champion=2 to 9).</summary>
    public static IReadOnlyList<string> ChampionPowerNames => ChampionPatch.PowerNames;

    /// <summary>Each power's colour, as the README and champion-colours.png name it.</summary>
    public static readonly IReadOnlyList<string> ChampionPowerColours = new[]
    {
        "orange", "ice blue", "yellow", "green", "bright white", "crimson", "teal", "dull stone"
    };

    /// <summary>What each power does, after "Its power, ".</summary>
    private static readonly string[] ChampionPowerDoes =
    {
        "half its blows set a hero alight (2 seconds, 1 if he resists fire), and it is immune to fire",
        "every blow chills and slows a hero (more for harder blows), as the ice arrows do, and it is immune to cold",
        "a quarter of its blows stun a hero (2 seconds, 1 if he resists), and it is immune to lightning",
        "half its blows poison a hero for 5 seconds (1 if he resists), and it is immune to acid and poison",
        "it moves and attacks twice as fast",
        "it heals by half the damage it deals (never above its full health)",
        "when it hasn't been hit for 3 seconds, it heals 3% of its full health every 1.3 seconds",
        "it takes half damage from swords, maces, axes and arrows (spells hurt it as normal)"
    };

    /// <summary>The chance a monster is a Champion on each difficulty (Easy, Normal, Hard, Extreme), in percent.</summary>
    public static IReadOnlyList<double> ChampionChances => ChampionPatch.Chance.Select(c => Math.Round(c * 100.0 / 65536, 1)).ToArray();

    /// <summary>"Easy 3%, Normal 5%, Hard 8%, Extreme 12%".</summary>
    public static string ChampionChanceText =>
        string.Join(", ", new[] { "Easy", "Normal", "Hard", "Extreme" }.Zip(ChampionChances, (d, p) => $"{d} {p:0.#}%"));

    /// <summary>"2 Fiery, 3 Frost, … 9 Stoneskin": the champion= that picks each power.</summary>
    public static string ChampionPowerList =>
        string.Join(", ", ChampionPatch.PowerNames.Select((n, i) => $"{i + 2} {n}"));

    /// <summary>What every Champion gets, as a sentence starting "Like every Champion it is".</summary>
    public static string ChampionEveryText =>
        $"Like every Champion it is drawn {ChampionSize:0.#} times as big and has {ChampionHealth:0.#} times the health and XP, " +
        $"{ChampionArmour:0.##} times the armour class and {ChampionDamage:0.#} times the damage (its arrows and spells too); " +
        "when it dies it drops a second, richer loot as well as its own: gold for sure, a potion (now and then arrows) and " +
        "usually an item.";

    /// <summary>"Fiery (orange): half its blows set a hero alight …" for power 1 to 8.</summary>
    public static string ChampionPowerText(int power) =>
        power is >= 1 and <= 8
            ? $"{ChampionPatch.PowerNames[power - 1]} ({ChampionPowerColours[power - 1]}): {ChampionPowerDoes[power - 1]}"
            : throw new ArgumentOutOfRangeException(nameof(power));

    private static readonly byte[] ChampionMark = Encoding.ASCII.GetBytes(ChampionPatch.Mark);

    private static readonly Lazy<(int Start, int End, byte[] Bytes)[]> ChampionCode =
        new(() => ChampionPatch.Stretches.Select(s => (s.Start, s.End, Convert.FromBase64String(s.Base64))).ToArray());

    // ═══════════════════════════════ the patch ═══════════════════════════════

    private bool ChampionsFit =>
        Pool3.Stretches.All(s => FileOffset(s.End) <= _data.Length) &&
        ChampionPatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length);

    /// <summary>Whether Champion Monsters is in: Off, On or Unrecognized; <paramref name="detail"/> says what was found, in a
    /// sentence.</summary>
    public ChampionsState GetChampionsState(out string detail)
    {
        if (NotOnUs("Champions aren't converted") is { } us)
        {
            detail = us;
            return ChampionsState.Unrecognized;
        }

        if (!ChampionsFit)
        {
            detail = "The file is too short to be this game's executable.";
            return ChampionsState.Unrecognized;
        }

        var marked = BytesAre(ChampionPatch.DataVa, ChampionMark);
        var hooks = ChampionPatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && ChampionPatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            detail = "Not in this executable: champion= does nothing, and no monster is a Champion.";
            return ChampionsState.Off;
        }

        if (marked)
        {
            var found = ReadU32(FileOffset(ChampionPatch.DataVa) + ChampionPatch.VersionAt);
            if (found == ChampionPatch.Version && ChampionPatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                ChampionCode.Value.All(c => BytesAre(c.Start, c.Bytes)))
            {
                detail = $"In (version {found}, in game code nothing runs): an ordinary monster is a Champion by chance " +
                         $"({ChampionChanceText}) or by its champion= property. It works with or without three players and the " +
                         "other cards.";
                return ChampionsState.On;
            }

            detail = "The executable has the Champions' mark, but its code or hooks aren't what WorldExplorer writes.";
            return ChampionsState.Unrecognized;
        }

        var odd = ChampionPatch.Hooks.Where((h, i) => hooks[i] != h.Game).Select(h => h.Va).First();
        detail = $"The game's code at 0x{odd:X8}, where the Champions hook in, has been changed by something else, so " +
                 "WorldExplorer leaves it alone.";
        return ChampionsState.Unrecognized;
    }

    public ChampionsState GetChampionsState() => GetChampionsState(out _);

    /// <summary>True when Champion Monsters is in, as WorldExplorer writes it.</summary>
    public bool HasChampions => GetChampionsState() == ChampionsState.On;

    /// <summary>
    /// Why the Champions can't be put in (the file is <see cref="ChampionsState.Off"/> but something else is where they go), or
    /// null when they can or are in. Unrecognized: GetChampionsState's detail.
    /// </summary>
    public string? ChampionsCantGoIn()
    {
        var state = GetChampionsState(out var detail);
        return state switch
        {
            ChampionsState.Off => ChampionsProblem(),
            ChampionsState.Unrecognized => detail,
            _ => null
        };
    }

    /// <summary>Why the Champions can't go into this file (which doesn't have them), or null when they can.</summary>
    private string? ChampionsProblem()
    {
        if (!ChampionsFit) return "The file is too short to be this game's executable.";
        foreach (var (va, game, _, what) in ChampionPatch.Hooks)
        {
            if (ReadU32(FileOffset(va)) != game)
                return $"The game's code at 0x{va:X8} ({what}) has been changed by another patch.";
        }

        // the game's own segment loads the stretches (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        var last = ChampionPatch.Stretches.Max(s => s.End);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(last))
            return "The executable's first program header isn't the game's.";
        foreach (var (start, end, _) in ChampionPatch.Stretches)
        {
            if (Pool3StretchHolds(start) == Pool3Holds.Other)
                return $"The unused game code at 0x{start:X8}-0x{end - 1:X8}, where the Champions go, holds something else: " +
                       "another patch uses it.";
        }

        return null;
    }

    /// <summary>
    /// Puts Champion Monsters in (version 1) or takes it out (the game's words back at its hooks and the game's own code back in
    /// its stretches). Throws <see cref="InvalidOperationException"/> when the file is <see cref="ChampionsState.Unrecognized"/>
    /// or can't take it.
    /// </summary>
    public void SetChampions(bool on)
    {
        var state = GetChampionsState(out var detail);
        if (state == ChampionsState.Unrecognized)
            throw new InvalidOperationException("The Champions can't be put in or taken out: " + detail);
        if (!on)
        {
            if (state == ChampionsState.On)
            {
                foreach (var (va, game, _, _) in ChampionPatch.Hooks) WriteU32(FileOffset(va), game);
                foreach (var (start, _, _) in ChampionPatch.Stretches) Pool3Original(start).CopyTo(_data, FileOffset(start));
            }

            return;
        }

        if (state == ChampionsState.On) return;
        if (ChampionsProblem() is { } problem) throw new InvalidOperationException("The Champions can't be put in: " + problem);
        foreach (var (start, _, bytes) in ChampionCode.Value) bytes.CopyTo(_data, FileOffset(start));
        foreach (var (va, _, patched, _) in ChampionPatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>Takes the Champions out (Off does nothing).</summary>
    public void RemoveChampions() => SetChampions(false);

    // ═══════════════════════════════ a monster's champion= ═══════════════════════════════

    /// <summary>
    /// What a monster of <paramref name="className"/> with <paramref name="properties"/> is with this executable: a Champion
    /// with a power, one with a power at random, one by chance, never one, or a class that can't be one; and what is wrong
    /// (no patch, a property the game doesn't read).
    /// </summary>
    public ChampionCheck CheckChampion(string className, IReadOnlyList<string> properties)
    {
        var state = GetChampionsState(out var detail);
        var check = DescribeChampion(className, properties, state switch
        {
            ChampionsState.On => true,
            ChampionsState.Off => false,
            _ => null
        });
        if (state != ChampionsState.Unrecognized || !check.CanBe ||
            check.Choice is not (ChampionChoice.Power or ChampionChoice.AnyPower) || !LevelObjects.ReadsChampion(className))
            return check;
        var problems = new List<string> { detail + " Unless that code is the Champions patch, champion= does nothing." };
        problems.AddRange(check.Problems);
        return check with { Problems = problems };
    }

    /// <summary>
    /// What a monster of <paramref name="className"/> with <paramref name="properties"/> is: with <paramref name="patchIn"/>
    /// true the executable has Champion Monsters, false it hasn't, null when there's no executable to say.
    /// </summary>
    public static ChampionCheck DescribeChampion(string className, IReadOnlyList<string> properties, bool? patchIn)
    {
        var value = LevelObjects.ChampionValue(properties);
        var mentioned = LevelObjects.MentionsChampion(properties);
        if (!LevelObjects.IsChampionClass(className))
        {
            var never = new List<string>();
            if (mentioned)
                never.Add($"A {className} is never a Champion: only ordinary monsters can be (not bosses, townsfolk, ghosts, gas " +
                          "spores or wisps), so champion= does nothing on it.");
            return new ChampionCheck(false, ChampionChoice.Never, 0, $"A {className} is never a Champion.", never);
        }

        if (!LevelObjects.ReadsChampion(className))
        {
            // a GelCube or Slime: the game gives it no properties
            var chanceOnly = new List<string>();
            if (mentioned)
                chanceOnly.Add($"The game gives a {className} no properties, so champion= does nothing on it: it is a Champion " +
                               "only by chance.");
            var text = $"A {className} may be a Champion by chance each time the level loads ({ChampionChanceText}), with " +
                       "one of the eight powers at random; the game gives it no properties, so champion= can't make it one or " +
                       "stop it.";
            if (patchIn == false) text += $" The executable doesn't have {ChampionsCardName} (Executable Tuning: Enhancements), so it never is.";
            else if (patchIn == null) text += $" It needs {ChampionsCardName} in the executable (Executable Tuning: Enhancements).";
            return new ChampionCheck(true, ChampionChoice.Chance, 0, text, chanceOnly);
        }

        var (choice, power) = LevelObjects.ChampionChoiceOf(value);
        var problems = LevelObjects.ChampionUnread(properties).ToList();
        var spider = LevelObjects.IsSpiderClass(className)
            ? " A Sword, Phase or Broodmother spider can be a Champion too: the bonuses stack (a Swift Sword Spider is four times as fast)."
            : "";
        var note = choice switch
        {
            ChampionChoice.Power => $"Always a Champion, {ChampionPowerText(power)}. {ChampionEveryText}" + spider,
            ChampionChoice.AnyPower =>
                "Always a Champion, with one of the eight powers at random, picked again each time the level loads" +
                (value != 1 ? $" (champion={value}: above 9 counts as 1)" : "") + $". {ChampionEveryText}" + spider,
            ChampionChoice.Never => $"Never a Champion (champion={value}): an ordinary {className}, whatever the chance.",
            _ => $"A Champion by chance each time the level loads ({ChampionChanceText}), with one of the eight powers at random. " +
                 $"champion=1 makes it one always, with a power at random; 2 to 9 with that power ({ChampionPowerList}); " +
                 "-1 never."
        };
        var forced = choice is ChampionChoice.Power or ChampionChoice.AnyPower;
        if (patchIn == false)
        {
            if (forced)
                problems.Insert(0, $"The executable doesn't have {ChampionsCardName} (Executable Tuning: Enhancements): without it " +
                                   $"the game ignores champion= and this is an ordinary {className}.");
            else if (choice == ChampionChoice.Chance)
                note += $" The executable doesn't have {ChampionsCardName} yet (Executable Tuning: Enhancements), so there are no " +
                        "Champions.";
        }
        else if (patchIn == null && choice != ChampionChoice.Never)
        {
            note += $" It needs {ChampionsCardName} in the executable (Executable Tuning: Enhancements).";
        }

        return new ChampionCheck(true, choice, power, note, problems);
    }
}
