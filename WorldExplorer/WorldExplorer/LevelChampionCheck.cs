// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelChampionCheck.cs
//
// What a monster's champion= makes it, for the level view (LevelObjectPropertiesArea, AddObjectWindow): with Champion Monsters
// in the executable (Executable Tuning: Enhancements; BgdaExecutable.Champions.cs) one of the 31 ordinary kinds is a Champion
// by chance, always (with a power at random or the one champion= picks) or never. LevelObjectChecks.Describe adds it to the
// note an object has already (a spider's), or makes it the note; a class that can't be a Champion gets a problem only when
// its properties have a champion=. The executable is the one LevelItemPropCheck finds (the one last opened or saved in
// Executable Tuning, or SLES_506.72 next to the game's data), read once and again only when it changes. No WPF types, so it
// runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

public static class LevelChampionCheck
{
    /// <summary>
    /// <paramref name="own"/> (the note the object has already, or null) with what <paramref name="properties"/> make a
    /// monster of <paramref name="className"/>, checked against the executable <see cref="LevelItemPropCheck.FindExecutable"/>
    /// finds. Nothing is added for one of the kinds without a champion= when the executable hasn't the Champions, nor for any
    /// other class without one.
    /// </summary>
    public static ItemPropNote? AddTo(ItemPropNote? own, string className, IReadOnlyList<string> properties, string? remembered,
        IReadOnlyList<string?> dataFolders)
    {
        var mentioned = LevelObjects.MentionsChampion(properties);
        var kind = LevelObjects.IsChampionClass(className);
        if (!mentioned && !kind) return own;

        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        ChampionCheck check;
        string tail;
        var state = ChampionsState.Off;
        if (path == null)
        {
            check = BgdaExecutable.DescribeChampion(className, properties, null);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to the " +
                   "game's data.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            state = exe.GetChampionsState();
            check = exe.CheckChampion(className, properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeChampion(className, properties, null);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        // one of the kinds without a champion=: a note only when the Champions are in
        if (!mentioned && state != ChampionsState.On) return own;
        var problem = check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null;
        if (!kind)
        {
            // a class that can't be a Champion, with a champion=: the problem only
            if (own == null) return new ItemPropNote(check.Note + tail, problem);
            return own with { Problem = Join(own.Problem, problem) };
        }

        if (own == null) return new ItemPropNote(check.Note + tail, problem);

        // the note the object has already ends with the same tail (the same executable): the Champion's part goes before it
        var note = own.Note.EndsWith(tail)
            ? own.Note[..^tail.Length] + " " + check.Note + tail
            : own.Note + " " + check.Note;
        return new ItemPropNote(note, Join(own.Problem, problem));
    }

    private static string? Join(string? a, string? b) =>
        a == null ? b : b == null ? a : a + " " + b;
}
