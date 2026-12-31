// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/WorldExplorer/LevelFishCheck.cs
//
// Fountain fish in the level view (LevelObjectPropertiesArea, AddObjectWindow, LevelView). Describe says where a spittingFish's jet
// lands (drop= and distance=), and whether the executable has the class at all. Patch is Spitting Fish (BgdaExecutable.Fish.cs) as
// LevelPatch puts it into the executable when a fish is added, pasted or duplicated, or has its changes applied. Its first version
// (whose fish came back as WaterSpouts) is updated. No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public static class LevelFishCheck
{
    /// <summary>
    /// What a spittingFish with <paramref name="properties"/> is in the level, checked against the executable
    /// <see cref="LevelItemPropCheck.FindExecutable"/> finds; when there is none, only how the properties are written is checked.
    /// </summary>
    public static ItemPropNote Describe(IReadOnlyList<string> properties, string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        FishCheck check;
        string tail;
        if (path == null)
        {
            check = BgdaExecutable.DescribeFish(properties);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 next to the game's data. " +
                   $"Adding a fish then puts {BgdaExecutable.SpittingFishName} into it.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            check = exe.CheckFish(properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeFish(properties);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        return new ItemPropNote(check.Note + tail, check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null);
    }

    /// <summary>Spitting Fish, as the level view puts it in for a spittingFish (the first version is updated).</summary>
    public static readonly LevelPatch Patch = new(BgdaExecutable.SpittingFishName, "fish", "SLES_506.72",
        "Without it, the game makes nothing of a spittingFish.",
        "A spittingFish is now a calm fountain jet, and stays one when the heroes leave the level and come back. drop= and distance= set " +
        "where it lands. The sewers' WaterSpouts are as they were; one placed in Town becomes a fish.",
        "Fountain fish now stay fish when the heroes leave the level and come back, instead of turning into WaterSpouts.",
        exe =>
        {
            var state = exe.GetSpittingFishState(out var detail);
            return (state switch
            {
                SpittingFishState.On => LevelPatchState.In,
                SpittingFishState.Off => LevelPatchState.Out,
                SpittingFishState.FirstVersion => LevelPatchState.OlderVersion,
                _ => LevelPatchState.CannotGoIn
            }, detail);
        },
        exe => exe.SetSpittingFish(true));
}
