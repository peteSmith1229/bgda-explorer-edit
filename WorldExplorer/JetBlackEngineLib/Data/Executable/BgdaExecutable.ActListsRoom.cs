// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.ActListsRoom.cs
//
// Room for a new level in Act 1 or 2 (the patch itself is BgdaExecutable.ActLists.cs): what the game's own levels need of theirs, taking what
// is wanted from those that need theirs least, and what a change does to games that are saved already. Nothing here reads or writes the file.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

public partial class BgdaExecutable
{
    /// <summary>What a block has besides the level's objects: 0x18 bytes of headers and 0x450 of automap. (Floor marks fill what the objects leave.)</summary>
    public const int ActListsBlockOverhead = 0x18 + 0x450;

    /// <summary>
    /// The bytes of objects each level had stored after a quick playthrough with three heroes: some enemies killed, some barrels broken, chests opened
    /// and loot left. Read from the running game on 16 December 2026, at the end of Act 1 and of Act 2 (save-state-room.md). bthrone, smlcave1
    /// and burnfrst hadn't been visited.
    /// </summary>
    private static readonly Dictionary<string, int> ActListsMeasured = new()
    {
        ["town"] = 5164, ["tavern"] = 3640, ["cellar1"] = 30284, ["sewer1"] = 25144, ["sewer2"] = 16140, ["crypt1"] = 14196, ["crypt2"] = 7996,
        ["thieves1"] = 10832, ["thieves2"] = 11084, ["thieves3"] = 4900,
        ["windwalk"] = 7308, ["minecamp"] = 5740, ["burneye1"] = 13548, ["burneye2"] = 11020, ["burneye3"] = 8044, ["burneye4"] = 6644, ["sigtower"] = 3684,
        ["smlcave2"] = 2416, ["smlcave3"] = 1776, ["smlcave4"] = 1668, ["mine1"] = 19484, ["mine2"] = 19444, ["mine3"] = 13340, ["snowpeak"] = 440,
        ["icecave1"] = 2656, ["icecave2"] = 5896, ["icecave3"] = 1232
    };

    /// <summary>The levels people add characters to: they keep half again what they used, the others three tenths.</summary>
    private static readonly HashSet<string> ActListsHubs = new() { "town", "tavern", "minecamp" };

    /// <summary>The bytes of objects one of the game's levels in Act 1 or 2 had stored after a quick playthrough, or null when it wasn't measured.</summary>
    public static int? ActListsMeasuredUse(string level) => ActListsMeasured.TryGetValue(level, out var use) ? use : null;

    /// <summary>The smallest block <see cref="ActListsFindRoom"/> leaves a level: well above what it was measured to use. Null when it wasn't measured.</summary>
    public static int? ActListsCarefulBlock(string level)
    {
        if (ActListsMeasuredUse(level) is not { } use) return null;
        var bytes = (ActListsHubs.Contains(level) ? use * 3 / 2 : use * 13 / 10) + ActListsBlockOverhead;
        return Math.Max(ActListsPatch.MinBlock, (bytes + ActListsBlockStep - 1) / ActListsBlockStep * ActListsBlockStep);
    }

    /// <summary>
    /// Takes <paramref name="bytes"/> from an act's own levels: a step at a time from the one with the most room for what it was measured to use, never below
    /// <see cref="ActListsCarefulBlock"/>, and nothing from a level that wasn't measured.
    /// </summary>
    /// <param name="levels">The act's own levels with the blocks they have now.</param>
    /// <returns>The same levels with their new blocks, and the bytes that couldn't be found (0 when all were).</returns>
    public static (IReadOnlyList<ActListLevel> Levels, int Missing) ActListsFindRoom(IReadOnlyList<ActListLevel> levels, int bytes)
    {
        var blocks = levels.Select(l => l.Block).ToArray();
        while (bytes > 0)
        {
            var best = -1;
            var most = 0.0;
            for (var i = 0; i < blocks.Length; i++)
            {
                if (ActListsCarefulBlock(levels[i].Name) is not { } least || blocks[i] - ActListsBlockStep < least) continue;
                var room = (blocks[i] - ActListsBlockOverhead) / (double)ActListsMeasuredUse(levels[i].Name)!.Value;
                if (room > most) (best, most) = (i, room);
            }

            if (best < 0) break;
            blocks[best] -= ActListsBlockStep;
            bytes -= ActListsBlockStep;
        }

        return (levels.Select((l, i) => l with { Block = blocks[i] }).ToList(), Math.Max(0, bytes));
    }

    /// <summary>
    /// How far a game played with <paramref name="before"/> and then with <paramref name="after"/> can store past the end of an act's saved area, in bytes (0: not
    /// at all). A stored level keeps the block it was first stored with, whatever its list says later, and the rest are stored after it with the
    /// blocks they have now. So room given back by a level that is stored already is given out twice.
    /// </summary>
    public static long ActListsSavedGamesOverrun(ActListsSettings before, ActListsSettings after, int act)
    {
        var k = act - 1;
        var (addsBefore, addsAfter) = (ActListsAddsOf(before)[k], ActListsAddsOf(after)[k]);
        var (sizesBefore, sizesAfter) = (ActListsSizesOf(before), ActListsSizesOf(after));
        int Size(ActListLevel l, Dictionary<string, int> sizes) => sizes.TryGetValue(l.Name, out var size) ? size : l.Block;
        var game = ActListsStockLevels(act);
        long gone = addsBefore.Where(b => addsAfter.All(a => a.Name != b.Name)).Sum(b => (long)b.Block);
        long mostOfTheGames = game.Sum(l => (long)Math.Max(Size(l, sizesBefore), Size(l, sizesAfter)));
        long worst;
        if (ActListsPacks(ActListsAddsOf(after), sizesAfter))
        {
            // the patch's storing function leaves an added level out when a stored one has another block than its list says (one that is in no list
            // any more it doesn't see): either nothing differs and all are stored, or something does and no more are added
            var allStored = ActListsSumOf(k, ActListsAddsOf(after), sizesAfter) + gone;
            var noneAdded = mostOfTheGames + addsBefore.Sum(b => (long)b.Block);
            worst = Math.Max(allStored, noneAdded);
        }
        else
        {
            worst = mostOfTheGames + gone + addsAfter.Sum(a => (long)Math.Max(a.Block, addsBefore.FirstOrDefault(b => b.Name == a.Name).Block));
        }

        return Math.Max(0, worst - ActListsPatch.Cap);
    }
}
