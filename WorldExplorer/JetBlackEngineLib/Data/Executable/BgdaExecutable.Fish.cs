// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Fish.cs
//
// Spitting Fish: the object class spittingFish, a calm fountain jet for Town's stone fish.
//
// The game's Town and CutTown place four spittingFish on the fountain (SHELLS1 one more), but the object factory FUN_00121648
// has no such class, so nothing came of them. The sewers' WaterSpout, whose spray is 30 to 57 units across, is the nearest it has.
//
// The patch gives the factory the class. It takes no new room: the WaterSpout's per-frame function FUN_0018BA38 (2,340 bytes) has
// the game's "random point in a ball" loop written out six times. Written once, with the numbers in tables, it does the same for the
// WaterSpout and leaves room for the fish. Three words elsewhere change (SpittingFishPatch.Hooks):
//   • 0x00123770  the factory's compare with "WaterSpout" also takes "spittingFish";
//   • 0x001237B0  the constructor call goes through the patch's, which makes the fish of a WaterSpout;
//   • 0x00197494  the constructor hands the object its properties (a WaterSpout none, as in the game).
//
// The fish: one soft blob of water a frame makes a thin arc, a glow every second frame makes light run down it, a faint cloud marks
// where it lands, and the water gets a ring every 32 frames. It lands after 50 frames, a second, whatever its properties say:
//   • drop=       how far below the mouth the water is (41 without it: Town's fountain);
//   • distance=   how far out it lands (50 without it).
// Both are whole numbers above 0; anything else counts as none. It spouts 0x6000 (135 degrees) on from its rotation, as the game's
// own four are turned.
//
// A class of its own: when a level is left, FUN_00120AD0 stores every object under the name in its class's type information, with the
// rotation at +0x34 and its properties, and FUN_00128100 builds the level from that on the way back. So the fish has its own method
// table and type information ("12spittingFish"). Version 1 (spitting-fish-1) hadn't: its fish were stored as WaterSpouts and came back
// as those. For saved games made then, and before, when Pete's Town had WaterSpouts, a WaterSpout in the level "town" becomes a fish.
//
// Played in the game (PCSX2, Pete's build, 31 December 2026): "working perfectly", in CutTown and Town, on coming back too. In an
// emulator the WaterSpout's particles, rings and sleeps are bit for bit the game's over 800 frames. BGDA_patches/spitting-fish-2
// (fishpatch.py) writes the same bytes. EU version only.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has Spitting Fish.</summary>
public enum SpittingFishState
{
    /// <summary>The game's object factory: it makes nothing of a spittingFish.</summary>
    Off,

    /// <summary>Spitting Fish is in: a spittingFish is a calm fountain jet.</summary>
    On,

    /// <summary>The code there isn't the game's, or this is a US file: WorldExplorer leaves it alone.</summary>
    Unknown,

    /// <summary>
    /// The first Spitting Fish (spitting-fish-1, 31 December 2026): the jet is the same, but coming back to a level turns its fish into
    /// WaterSpouts. Putting Spitting Fish in updates it.
    /// </summary>
    FirstVersion
}

/// <summary>What the game makes of a spittingFish's properties with an executable (<see cref="BgdaExecutable.CheckFish"/>).</summary>
/// <param name="Drop">How far below the mouth the jet lands.</param>
/// <param name="Distance">How far out it lands.</param>
/// <param name="Note">What the game makes of the fish, in a sentence or two.</param>
/// <param name="Problems">What would make the fish other than its properties say, worst first; empty when nothing does.</param>
public sealed record FishCheck(int Drop, int Distance, string Note, IReadOnlyList<string> Problems);

public partial class BgdaExecutable
{
    /// <summary>What the patch is called in the app.</summary>
    public const string SpittingFishName = "Spitting Fish";

    /// <summary>How far below its mouth and how far out a fish's jet lands without drop= and distance=: made for Town's fountain.</summary>
    public const int FishDrop = 41, FishDistance = 50;

    /// <summary>
    /// How far the jet falls in the second it takes if it leaves the mouth level: with a smaller drop= it leaves it upwards, with a bigger one
    /// downwards.
    /// </summary>
    public const int FishLevelDrop = 81;

    /// <summary>Whether this executable has Spitting Fish; <paramref name="detail"/> says what that means in a sentence.</summary>
    public SpittingFishState GetSpittingFishState(out string detail)
    {
        if (NotOnUs("Spitting Fish isn't converted") is { } us)
        {
            detail = us;
            return SpittingFishState.Unknown;
        }

        var at = FileOffset(SpittingFishPatch.Va);
        if (at + SpittingFishPatch.Length > _data.Length)
        {
            detail = "The file is too short to be this build, so Spitting Fish can't go in.";
            return SpittingFishState.Unknown;
        }

        var game = WordsAre(SpittingFishPatch.Va, SpittingFishPatch.Game);
        var patched = !game && WordsAre(SpittingFishPatch.Va, SpittingFishWords);
        var first = !game && !patched &&
                    Convert.ToHexString(SHA256.HashData(_data.AsSpan(at, SpittingFishPatch.Length)))
                        .Equals(SpittingFishPatch.FirstVersionSha256, StringComparison.OrdinalIgnoreCase);
        if (!game && !patched && !first)
        {
            detail = $"The WaterSpout's code has been changed at 0x{SpittingFishPatch.Va:X8}-0x{SpittingFishPatch.Va + SpittingFishPatch.Length - 1:X8} " +
                     "by something else, so WorldExplorer leaves Spitting Fish alone.";
            return SpittingFishState.Unknown;
        }

        foreach (var hook in SpittingFishPatch.Hooks)
        {
            if (VaWord(hook.Va) == (game ? hook.Game : hook.Patch)) continue;
            detail = $"{char.ToUpperInvariant(hook.Name[0])}{hook.Name[1..]} (0x{hook.Va:X8}) isn't what goes with the WaterSpout's code there, so " +
                     "WorldExplorer leaves Spitting Fish alone.";
            return SpittingFishState.Unknown;
        }

        if (game)
        {
            detail = "The game's object factory: it makes nothing of a spittingFish, so Town's stone fish are dry.";
            return SpittingFishState.Off;
        }

        if (first)
        {
            detail = "The first version of Spitting Fish is in: a spittingFish is a calm fountain jet, but coming back to a level turns its fish " +
                     "into the sewers' WaterSpouts.";
            return SpittingFishState.FirstVersion;
        }

        detail = "Spitting Fish is in: a spittingFish is a calm fountain jet, and stays one when the heroes leave the level and come back.";
        return SpittingFishState.On;
    }

    public SpittingFishState GetSpittingFishState() => GetSpittingFishState(out _);

    /// <summary>True when Spitting Fish is in.</summary>
    public bool HasSpittingFish => GetSpittingFishState() == SpittingFishState.On;

    /// <summary>
    /// Puts Spitting Fish in (the WaterSpout's per-frame function and the three words that lead to it become the patch's; the first version is
    /// updated) or takes it out (the game's words go back).
    /// Throws <see cref="InvalidOperationException"/> when the code there isn't the game's (<see cref="SpittingFishState.Unknown"/>).
    /// </summary>
    public void SetSpittingFish(bool on)
    {
        if (GetSpittingFishState(out var detail) == SpittingFishState.Unknown) throw new InvalidOperationException(detail);
        WriteWords(SpittingFishPatch.Va, on ? SpittingFishWords : SpittingFishPatch.Game);
        foreach (var hook in SpittingFishPatch.Hooks) WriteU32(FileOffset(hook.Va), on ? hook.Patch : hook.Game);
    }

    /// <summary>The patch's words for the whole function: what it uses, then zeros.</summary>
    private static readonly uint[] SpittingFishWords = PadFishWords();

    private static uint[] PadFishWords()
    {
        var words = new uint[SpittingFishPatch.Length / 4];
        SpittingFishPatch.Patch.CopyTo(words, 0);
        return words;
    }

    /// <summary>What the game makes of a spittingFish with <paramref name="properties"/> with this executable.</summary>
    public FishCheck CheckFish(IReadOnlyList<string> properties)
    {
        var state = GetSpittingFishState(out var detail);
        var check = DescribeFish(properties);
        var problem = state switch
        {
            SpittingFishState.On => null,
            SpittingFishState.Off => "The executable hasn't Spitting Fish: the game makes nothing of this object. Adding a spittingFish, or applying " +
                                     "changes to one, puts it in.",
            SpittingFishState.FirstVersion => "The executable has the first version of Spitting Fish: coming back to the level turns this fish into a " +
                                              "WaterSpout. Adding a spittingFish, or applying changes to one, updates it.",
            _ => detail + " Unless that code makes fish, the game makes nothing of this object."
        };
        if (problem == null) return check;
        var problems = new List<string> { problem };
        problems.AddRange(check.Problems);
        return check with { Problems = problems };
    }

    /// <summary>What a spittingFish with <paramref name="properties"/> is with Spitting Fish in the executable.</summary>
    public static FishCheck DescribeFish(IReadOnlyList<string> properties)
    {
        var drop = LevelObjects.FishDropValue(properties) is > 0 and var d ? d : FishDrop;
        var distance = LevelObjects.FishDistanceValue(properties) is > 0 and var far ? far : FishDistance;
        static string From(string key, int value, int without) => value == without ? $"{key}={value}, as it is without one" : $"{key}={value}";
        var leaves = drop > FishLevelDrop ? " It leaves the mouth downwards, because it always lands after a second." : "";
        var note = $"A thin, smooth jet of water from the object's place. It lands {distance} units out ({From(LevelObjects.FishDistanceKey, distance, FishDistance)}) " +
                   $"and {drop} units lower ({From(LevelObjects.FishDropKey, drop, FishDrop)}): make that the height of the mouth above the water.{leaves} " +
                   "It spouts 135° on from its facing.";
        return new FishCheck(drop, distance, note, LevelObjects.FishUnread(properties));
    }
}
