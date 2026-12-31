// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelBeholderCheck.cs
//
// What a Beholder object is, for the level view (LevelObjectPropertiesArea, AddObjectWindow): Xantam himself, or with a
// scale= property and Mini Beholders in the executable (Executable Tuning: Enhancements; BgdaExecutable.MiniBeholders.cs) a
// mini beholder at that size, with its health, XP and bite. The executable is the one LevelItemPropCheck finds (the one last
// opened or saved in Executable Tuning, or SLES_506.72 next to the game's data), read once and again only when it changes.
// LevelObjectChecks.Describe gives the level view the note for any object: an ItemProp's, a Beholder's, a Dragon's
// (LevelWyrmlingCheck), a Cat's, a spider's, or none, with a ghost's shadow= (LevelShadowCheck) and a monster's champion=
// (LevelChampionCheck) added.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

public static class LevelBeholderCheck
{
    /// <summary>
    /// What a Beholder with <paramref name="properties"/> is in the level, checked against the executable
    /// <see cref="LevelItemPropCheck.FindExecutable"/> finds; when there is none, only how the properties are written is checked.
    /// </summary>
    public static ItemPropNote Describe(IReadOnlyList<string> properties, string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        MiniBeholderCheck check;
        string tail;
        if (path == null)
        {
            check = BgdaExecutable.DescribeBeholder(properties, null);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to the " +
                   "game's data.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            check = exe.CheckBeholder(properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeBeholder(properties, null);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        return new ItemPropNote(check.Note + tail, check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null);
    }
}

/// <summary>The level view's note under an object's properties, for the classes that have one.</summary>
public static class LevelObjectChecks
{
    /// <summary>
    /// The note for an object of <paramref name="className"/> with <paramref name="properties"/>: an ItemProp's item
    /// (LevelItemPropCheck), a Beholder's size (LevelBeholderCheck), a Dragon's (LevelWyrmlingCheck: Ciraxis or a wyrmling of a
    /// size), a Cat's ways, coat and talking (LevelCatCheck), where a spittingFish's jet lands (LevelFishCheck), a spider's
    /// kind (LevelSpiderCheck: Sword, Phase, both or ordinary); then, for a ghost or an object with a shadow=, whether it is a
    /// Shadow (LevelShadowCheck); then, for one of the kinds that can be Champions or an object with a champion=, what that
    /// makes it (LevelChampionCheck); null for any other object.
    /// </summary>
    public static ItemPropNote? Describe(string className, IReadOnlyList<string> properties, string? remembered,
        IReadOnlyList<string?> dataFolders) =>
        LevelChampionCheck.AddTo(LevelShadowCheck.AddTo(className switch
        {
            LevelObjects.ItemPropClass => LevelItemPropCheck.Describe(properties, remembered, dataFolders),
            LevelObjects.BeholderClass => LevelBeholderCheck.Describe(properties, remembered, dataFolders),
            LevelObjects.DragonClass => LevelWyrmlingCheck.Describe(properties, remembered, dataFolders),
            LevelObjects.CatClass => LevelCatCheck.Describe(properties, remembered, dataFolders),
            LevelObjects.FishClass => LevelFishCheck.Describe(properties, remembered, dataFolders),
            LevelObjects.SmallSpiderClass or LevelObjects.SpiderClass =>
                LevelSpiderCheck.Describe(className, properties, remembered, dataFolders),
            _ => null
        }, className, properties, remembered, dataFolders), className, properties, remembered, dataFolders);
}
