// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelCatCheck.cs
//
// Cats in the level view (LevelObjectPropertiesArea, AddObjectWindow, LevelView). Describe says what the game makes of a Cat's
// properties: whether it wanders or sits for good (type=), its coat (color=, read with Friendly Cats only) and whether it stops
// the heroes talking. PutFriendlyCatsIn puts Friendly Cats (BgdaExecutable.Cats.cs) into the executable when a cat is added,
// pasted or duplicated, or has its changes applied, so a level with cats never runs with cats that block talking. The
// executable is the one LevelItemPropCheck finds (the one last opened or saved in Executable Tuning, or SLES_506.72 next to the
// game's data). It is read fresh and written in place only when Friendly Cats isn't in it yet, or is the first version (which
// lets cutscenes and conversations stand a sitting cat up): that is updated. One WorldExplorer doesn't recognise is left alone.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

/// <summary>What <see cref="LevelCatCheck.PutFriendlyCatsIn"/> did.</summary>
public enum FriendlyCatsOutcome
{
    /// <summary>The executable had Friendly Cats already: nothing was written.</summary>
    AlreadyIn,

    /// <summary>Friendly Cats was put into the executable, or its first version there was updated.</summary>
    PutIn,

    /// <summary>It couldn't be put in: there's no executable, it isn't one WorldExplorer patches, or it couldn't be written.</summary>
    NotPutIn
}

/// <summary>What happened, with a title and a message for a notification.</summary>
public sealed record FriendlyCatsResult(FriendlyCatsOutcome Outcome, string Title, string Message, string? Path);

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

    /// <summary>
    /// Puts Friendly Cats into the executable <see cref="LevelItemPropCheck.FindExecutable"/> finds, unless it has it already, and
    /// updates the first version. The file is read fresh (not the level view's cached copy) and written in place.
    /// </summary>
    public static FriendlyCatsResult PutFriendlyCatsIn(string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        if (path == null)
        {
            return new FriendlyCatsResult(FriendlyCatsOutcome.NotPutIn, "No executable for Friendly Cats",
                "There's no executable to put Friendly Cats into: open yours in Executable Tuning (WorldExplorer remembers it), or " +
                "keep SLES_506.72 (US: SLUS_200.35) next to the game's data, then add the cat again or apply its changes. " + Blocks, null);
        }

        var name = Path.GetFileName(path);
        BgdaExecutable exe;
        try
        {
            exe = BgdaExecutable.Open(path);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return new FriendlyCatsResult(FriendlyCatsOutcome.NotPutIn, $"Friendly Cats can't go into {name}",
                $"{path}: {ex.Message} {Blocks}", path);
        }

        var state = exe.GetFriendlyCatsState(out var detail);
        switch (state)
        {
            case FriendlyCatsState.On:
                return new FriendlyCatsResult(FriendlyCatsOutcome.AlreadyIn, $"{name} has Friendly Cats", detail, path);
            case FriendlyCatsState.Unknown:
                return new FriendlyCatsResult(FriendlyCatsOutcome.NotPutIn, $"Friendly Cats can't go into {name}",
                    $"{detail} ({path}) {Blocks}", path);
        }

        try
        {
            exe.SetFriendlyCats(true);
            exe.Save(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var readOnly = ex is UnauthorizedAccessException && File.Exists(path) &&
                           File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)
                ? " The file is read-only (as files copied from a disc are): clear Read-only in its Properties, then apply the cat's changes again."
                : "";
            return new FriendlyCatsResult(FriendlyCatsOutcome.NotPutIn, $"Couldn't write Friendly Cats into {name}",
                $"{path}: {ex.Message}{readOnly} {Blocks}", path);
        }

        if (state == FriendlyCatsState.FirstVersion)
        {
            return new FriendlyCatsResult(FriendlyCatsOutcome.PutIn, $"Friendly Cats updated in {name}",
                "A sitting cat (type=1) now stays seated through cutscenes and conversations instead of standing up and " +
                "wandering, and no cat is left frozen after one. Cats still don't stop the heroes talking, and color= still picks " +
                $"the coat. Written to {where}: {path}. Put it in your game image along with the level.", path);
        }

        return new FriendlyCatsResult(FriendlyCatsOutcome.PutIn, $"Friendly Cats put into {name}",
            "Cats no longer stop the heroes talking to people near them, color=1 to 9 picks a cat's coat (cata to cati), and a " +
            "sitting cat (type=1) stays seated through cutscenes and conversations. " +
            $"Written to {where}: {path}. Put it in your game image along with the level.", path);
    }
}
