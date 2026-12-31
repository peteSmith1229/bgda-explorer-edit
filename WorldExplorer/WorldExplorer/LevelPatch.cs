// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/WorldExplorer/LevelPatch.cs
//
// Some objects need a patch in the game's executable: a Cat (Friendly Cats, LevelCatCheck) and a spittingFish (Spitting Fish,
// LevelFishCheck). The level view puts it in when such an object is added, pasted or duplicated, or has its changes applied, so
// that a level never runs without the patch its objects need. PutIn is what both do: it finds the executable as LevelItemPropCheck
// does (the one last opened or saved in Executable Tuning, or the one next to the game's data), reads it fresh and writes it in
// place, but only when the patch isn't in it yet or is an older version. One WorldExplorer doesn't recognise is left alone.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

/// <summary>What putting an object's patch into the executable came to.</summary>
public enum LevelPatchOutcome
{
    /// <summary>The executable had the patch already: nothing was written.</summary>
    AlreadyIn,

    /// <summary>The patch was put into the executable, or its older version there was updated.</summary>
    PutIn,

    /// <summary>It couldn't be put in: there's no executable, it isn't one WorldExplorer patches, or it couldn't be written.</summary>
    NotPutIn
}

/// <summary>What happened, with a title and a message for a notification.</summary>
public sealed record LevelPatchResult(LevelPatchOutcome Outcome, string Title, string Message, string? Path);

/// <summary>Whether an executable has an object's patch.</summary>
public enum LevelPatchState
{
    Out,
    In,
    OlderVersion,
    CannotGoIn
}

/// <summary>An object's patch, and what to say of it.</summary>
/// <param name="Name">What the patch is called: "Friendly Cats".</param>
/// <param name="Object">The object that needs it, in a word: "cat".</param>
/// <param name="DiscNames">The executables it goes into, for a message: "SLES_506.72".</param>
/// <param name="Without">What happens without it, as a sentence.</param>
/// <param name="WhenPutIn">What it does, once it has been put in, as sentences.</param>
/// <param name="WhenUpdated">What is new, once its older version has been updated, as sentences.</param>
/// <param name="State">Whether an executable has it, and what that means in a sentence.</param>
/// <param name="Put">Puts it into an executable.</param>
public sealed record LevelPatch(string Name, string Object, string DiscNames, string Without, string WhenPutIn, string WhenUpdated,
    Func<BgdaExecutable, (LevelPatchState State, string Detail)> State, Action<BgdaExecutable> Put)
{
    /// <summary>Puts the patch into the executable <see cref="LevelItemPropCheck.FindExecutable"/> finds, unless it has it already.</summary>
    public LevelPatchResult PutIn(string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out var where);
        if (path == null)
        {
            return new LevelPatchResult(LevelPatchOutcome.NotPutIn, $"No executable for {Name}",
                $"There's no executable to put {Name} into: open yours in Executable Tuning (WorldExplorer remembers it), or " +
                $"keep {DiscNames} next to the game's data, then add the {Object} again or apply its changes. " + Without, null);
        }

        var file = Path.GetFileName(path);
        BgdaExecutable exe;
        try
        {
            exe = BgdaExecutable.Open(path);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return new LevelPatchResult(LevelPatchOutcome.NotPutIn, $"{Name} can't go into {file}", $"{path}: {ex.Message} {Without}", path);
        }

        var (state, detail) = State(exe);
        switch (state)
        {
            case LevelPatchState.In:
                return new LevelPatchResult(LevelPatchOutcome.AlreadyIn, $"{file} has {Name}", detail, path);
            case LevelPatchState.CannotGoIn:
                return new LevelPatchResult(LevelPatchOutcome.NotPutIn, $"{Name} can't go into {file}", $"{detail} ({path}) {Without}", path);
        }

        try
        {
            Put(exe);
            exe.Save(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var readOnly = ex is UnauthorizedAccessException && File.Exists(path) &&
                           File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)
                ? $" The file is read-only (as files copied from a disc are): clear Read-only in its Properties, then apply the {Object}'s changes again."
                : "";
            return new LevelPatchResult(LevelPatchOutcome.NotPutIn, $"Couldn't write {Name} into {file}",
                $"{path}: {ex.Message}{readOnly} {Without}", path);
        }

        var updated = state == LevelPatchState.OlderVersion;
        return new LevelPatchResult(LevelPatchOutcome.PutIn, updated ? $"{Name} updated in {file}" : $"{Name} put into {file}",
            $"{(updated ? WhenUpdated : WhenPutIn)} Written to {where}: {path}. Put it in your game image along with the level.", path);
    }
}
