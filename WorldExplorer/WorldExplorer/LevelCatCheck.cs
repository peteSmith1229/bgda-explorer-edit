// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelCatCheck.cs
//
// Cats in the level view (LevelObjectPropertiesArea, AddObjectWindow, LevelView). Describe says what the game makes of a Cat's
// properties: whether it wanders or sits for good (type=), its coat (color=, read with Friendly Cats only) and whether it stops
// the heroes talking. Patch is Friendly Cats (BgdaExecutable.Cats.cs) as LevelPatch puts it into the executable when a cat is added,
// pasted or duplicated, or has its changes applied, so a level with cats never runs with cats that block talking. Its first version
// (which lets cutscenes and conversations stand a sitting cat up) is updated.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public static class LevelCatCheck
{
    private const string Blocks = "Without it, a cat stops the heroes talking to anyone near it (\"Cannot talk when monsters are near\").";

    /// <summary>
    /// What a Cat with <paramref name="properties"/> is in the level, checked against the executable
    /// <see cref="LevelItemPropCheck.FindExecutable"/> finds; when there is none, only how the properties are written is checked.
    /// </summary>
    public static ItemPropNote Describe(IReadOnlyList<string> properties, string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        CatCheck check;
        string tail;
        if (path == null)
        {
            check = BgdaExecutable.DescribeCat(properties, null);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to the " +
                   "game's data. Adding a cat then puts Friendly Cats into it.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            check = exe.CheckCat(properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeCat(properties, null);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        return new ItemPropNote(check.Note + tail, check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null);
    }

    /// <summary>Friendly Cats, as the level view puts it in for a cat (the first version is updated).</summary>
    public static readonly LevelPatch Patch = new("Friendly Cats", "cat", "SLES_506.72 (US: SLUS_200.35)", Blocks,
        "Cats no longer stop the heroes talking to people near them, color=1 to 9 picks a cat's coat (cata to cati), and a " +
        "sitting cat (type=1) stays seated through cutscenes and conversations.",
        "A sitting cat (type=1) now stays seated through cutscenes and conversations instead of standing up and " +
        "wandering, and no cat is left frozen after one. Cats still don't stop the heroes talking, and color= still picks " +
        "the coat.",
        exe =>
        {
            var state = exe.GetFriendlyCatsState(out var detail);
            return (state switch
            {
                FriendlyCatsState.On => LevelPatchState.In,
                FriendlyCatsState.Off => LevelPatchState.Out,
                FriendlyCatsState.FirstVersion => LevelPatchState.OlderVersion,
                _ => LevelPatchState.CannotGoIn
            }, detail);
        },
        exe => exe.SetFriendlyCats(true));
}
