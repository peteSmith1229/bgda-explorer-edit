// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.FeatPreview.cs
//
// The level-up screen's "Next Level:" line for the new feats.
//
// FUN_0017BC30(entry, index, player, x) draws what a feat's next rank gives, with a branch per feat of the game's; for the
// feats patch's fifteen it drew nothing after "Next Level:". With any of those spells in, it is replaced in place by a table
// of rows (BgdaFeatPreviewPatch.cs, from nextlevel.py): the game's feats draw exactly as before (compared in emulation for
// every feat, rank and language), and the new ones read their numbers from the feats patch's rank tables, so the
// Enhancements tab's own settings show. The words are ones GTEXT.LMP already has, in all five languages.
//
// It goes in and out with the spells (SetBorrowedSpells, RemoveBorrowedSpells) and takes no room in the pools: the function's
// own bytes are enough. A file whose spells were put in before this has the game's function; saving brings it in
// (NeedsFeatPreview). If something else has changed the function it is left alone.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.IO;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>What the level-up screen's "Next Level" function is.</summary>
public enum FeatPreviewState
{
    /// <summary>The game's: nothing for the new feats.</summary>
    Off,

    /// <summary>Ours: a line for each new feat.</summary>
    On,

    /// <summary>Something else: it is left alone.</summary>
    Unrecognized
}

public partial class BgdaExecutable
{
    private static byte[] CheckedPreview(string base64, string sha256)
    {
        var bytes = Convert.FromBase64String(base64);
        if (bytes.Length != FeatPreviewPatch.Size || Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != sha256)
            throw new InvalidDataException("The built-in feat preview data is damaged.");
        return bytes;
    }

    private static readonly Lazy<(byte[] Game, byte[] Patched)> FeatPreview = new(() =>
        (CheckedPreview(FeatPreviewPatch.GameBase64, FeatPreviewPatch.GameSha256),
         CheckedPreview(FeatPreviewPatch.PatchedBase64, FeatPreviewPatch.PatchedSha256)));

    /// <summary>Whose "Next Level" function this executable has.</summary>
    public FeatPreviewState GetFeatPreviewState()
    {
        if (_us != null || FileOffset(FeatPreviewPatch.Va) + FeatPreviewPatch.Size > _data.Length) return FeatPreviewState.Unrecognized;
        var caller = ReadU32(FileOffset(FeatPreviewPatch.CallerVa));
        if (caller == FeatPreviewPatch.CallerGame && BytesAre(FeatPreviewPatch.Va, FeatPreview.Value.Game)) return FeatPreviewState.Off;
        if (caller == FeatPreviewPatch.CallerPatched && BytesAre(FeatPreviewPatch.Va, FeatPreview.Value.Patched)) return FeatPreviewState.On;
        return FeatPreviewState.Unrecognized;
    }

    /// <summary>The new feats are in (the current version) but their "Next Level" lines aren't yet: saving the spells adds them.</summary>
    public bool NeedsFeatPreview =>
        GetFeatPreviewState() == FeatPreviewState.Off && GetBorrowedSpellsState() == BorrowedSpellsState.On && GetBorrowedSpells().Count > 0;

    /// <summary>Puts the lines in (<paramref name="on"/>) or the game's function back; nothing when something else is there.</summary>
    private void SetFeatPreview(bool on)
    {
        if (GetFeatPreviewState() == FeatPreviewState.Unrecognized) return;
        (on ? FeatPreview.Value.Patched : FeatPreview.Value.Game).CopyTo(_data, FileOffset(FeatPreviewPatch.Va));
        WriteInt(FileOffset(FeatPreviewPatch.CallerVa), (int)(on ? FeatPreviewPatch.CallerPatched : FeatPreviewPatch.CallerGame));
    }
}
