// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelWyrmlingCheck.cs
//
// What a Dragon object is, for the level view (LevelObjectPropertiesArea, AddObjectWindow): Ciraxis himself, or with a scale=
// property and White Dragon Wyrmlings in the executable (Executable Tuning: Enhancements; BgdaExecutable.Wyrmlings.cs) a
// wyrmling at that size, with its health, XP, claw and breath. The executable is the one LevelItemPropCheck finds (the one
// last opened or saved in Executable Tuning, or SLES_506.72 next to the game's data), read once and again only when it
// changes. LevelObjectChecks.Describe gives it as a Dragon's note. No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public static class LevelWyrmlingCheck
{
    /// <summary>
    /// What a Dragon with <paramref name="properties"/> is in the level, checked against the executable
    /// <see cref="LevelItemPropCheck.FindExecutable"/> finds; when there is none, only how the properties are written is checked.
    /// </summary>
    public static ItemPropNote Describe(IReadOnlyList<string> properties, string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        WyrmlingCheck check;
        string tail;
        if (path == null)
        {
            check = BgdaExecutable.DescribeDragon(properties, null);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to the " +
                   "game's data.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            check = exe.CheckDragon(properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeDragon(properties, null);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        return new ItemPropNote(check.Note + tail, check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null);
    }
}
