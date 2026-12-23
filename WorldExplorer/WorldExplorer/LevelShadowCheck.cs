// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelShadowCheck.cs
//
// What a GhostMale's shadow= makes it, for the level view (LevelObjectPropertiesArea, AddObjectWindow): with Shadows in the
// executable (Executable Tuning: Enhancements; BgdaExecutable.Shadows.cs) shadow= above 0 makes the crypt ghost a Shadow, a
// fighting monster that gets its properties; without it, or below 1, it is the game's harmless ghost, which gets none.
// LevelObjectChecks.Describe adds it to the note an object has already, or makes it the note; another class gets a problem only
// when its properties have a shadow=. The executable is the one LevelItemPropCheck finds (the one last opened or saved in
// Executable Tuning, or SLES_506.72 next to the game's data), read once and again only when it changes. No WPF types, so it
// runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

public static class LevelShadowCheck
{
    /// <summary>
    /// <paramref name="own"/> (the note the object has already, or null) with what <paramref name="properties"/> make an
    /// object of <paramref name="className"/>, checked against the executable <see cref="LevelItemPropCheck.FindExecutable"/>
    /// finds: for a GhostMale, whether it is a Shadow; for another class, a problem when it has a shadow=. Nothing is added for
    /// another class without one.
    /// </summary>
    public static ItemPropNote? AddTo(ItemPropNote? own, string className, IReadOnlyList<string> properties, string? remembered,
        IReadOnlyList<string?> dataFolders)
    {
        var ghost = LevelObjects.IsGhostClass(className);
        if (!ghost && !LevelObjects.MentionsShadow(properties)) return own;

        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        ShadowCheck check;
        string tail;
        if (path == null)
        {
            check = BgdaExecutable.DescribeShadow(className, properties, null);
            tail = " There is no executable to check against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to the " +
                   "game's data.";
        }
        else if (LevelItemPropCheck.LoadExecutable(path) is ({ } exe, _))
        {
            check = exe.CheckShadow(className, properties);
            tail = $" Checked against {where} ({path}).";
        }
        else
        {
            check = BgdaExecutable.DescribeShadow(className, properties, null);
            tail = $" It can't be checked against {path}: {LevelItemPropCheck.LoadExecutable(path).Error}";
        }

        var problem = check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null;
        if (!ghost)
        {
            // another class, with a shadow=: the problem only
            if (own == null) return new ItemPropNote(check.Note + tail, problem);
            return own with { Problem = Join(own.Problem, problem) };
        }

        if (own == null) return new ItemPropNote(check.Note + tail, problem);
        var note = own.Note.EndsWith(tail)
            ? own.Note[..^tail.Length] + " " + check.Note + tail
            : own.Note + " " + check.Note;
        return new ItemPropNote(note, Join(own.Problem, problem));
    }

    private static string? Join(string? a, string? b) =>
        a == null ? b : b == null ? a : a + " " + b;
}
