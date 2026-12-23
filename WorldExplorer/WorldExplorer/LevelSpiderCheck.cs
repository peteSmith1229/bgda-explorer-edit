// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelSpiderCheck.cs
//
// What a SmallSpider or Spider object is, for the level view (LevelObjectPropertiesArea, AddObjectWindow): an ordinary spider,
// or with sword=1 or phase=1 and Sword, Phase & Broodmother Spiders in the executable (Executable Tuning: Enhancements;
// BgdaExecutable.Spiders.cs) a Sword Spider, a Phase Spider or both; a Spider with brood=1 a Broodmother (a Sword one too).
// The executable is the one LevelItemPropCheck finds (the one last opened or saved in Executable Tuning, or SLES_506.72 next
// to the game's data), read once and again only when it changes. No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public static class LevelSpiderCheck
{
    /// <summary>
    /// What a spider of <paramref name="className"/> with <paramref name="properties"/> is in the level, checked against the
    /// executable <see cref="LevelItemPropCheck.FindExecutable"/> finds; when there is none, only how the properties are written
    /// is checked.
    /// </summary>
    public static ItemPropNote Describe(string className, IReadOnlyList<string> properties, string? remembered,
        IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        SpiderCheck check;
        string tail;
        if (path == null)
        {
            check = BgdaExecutable.DescribeSpider(className, properties, null);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to the " +
                   "game's data.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            check = exe.CheckSpider(className, properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeSpider(className, properties, null);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        return new ItemPropNote(check.Note + tail, check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null);
    }
}
