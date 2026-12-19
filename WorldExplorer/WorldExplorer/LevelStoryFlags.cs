// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelStoryFlags.cs
//
// The story flags the executable adds (More story flags: Executable Tuning's Story Flags tab, BgdaExecutable.MoreFlags.cs), for
// the level check (LevelViewModel.MakeCheckInput), the dialogue editor (its warnings and flag lists) and the Code view (its Story
// flags list, the compiler's warnings and the templates). The executable is the one LevelItemPropCheck finds: the one last opened or
// saved in Executable Tuning, or else SLES_506.72 next to the game's data; read once and again only when the file changes.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public static class LevelStoryFlags
{
    private static readonly object Lock = new();
    private static (BgdaExecutable Exe, IReadOnlyList<string> Flags)? _last;

    /// <summary>
    /// The flags the executable adds after the game's 115, in the order the save keeps them (empty when it adds none); null when
    /// there is no executable to say (none found, or it can't be read), and only the game's own flags are known.
    /// </summary>
    public static IReadOnlyList<string>? Added(string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var path = LevelItemPropCheck.FindExecutable(remembered, dataFolders, out _);
        if (path == null) return null;
        var (exe, _) = LevelItemPropCheck.LoadExecutable(path);
        if (exe == null) return null;
        lock (Lock)
        {
            // LoadExecutable gives the same object until the file changes, so the flags are read once for each
            if (_last is { } last && ReferenceEquals(last.Exe, exe)) return last.Flags;
            var flags = exe.GetMoreFlags();
            _last = (exe, flags);
            return flags;
        }
    }
}
