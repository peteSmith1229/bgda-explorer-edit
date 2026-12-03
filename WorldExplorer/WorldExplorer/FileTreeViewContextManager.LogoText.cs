using JetBlackEngineLib.Data;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Textures.Logo;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using WorldExplorer.TreeView;

namespace WorldExplorer;

/// <summary>Edit Title Text: new words for the Baldur's Gate: Dark Alliance title (<see cref="LogoTextWindow"/>).</summary>
internal partial class FileTreeViewContextManager
{
    /// <summary>
    /// Per archive and entry: the texture as it was before the first edit with the window, its prepared editor and
    /// the settings last applied. Editing again starts from the original picture with those settings, so changes
    /// don't pile up on each other.
    /// </summary>
    private sealed class LogoSession
    {
        public required LogoTextEditor Editor { get; init; }
        public IReadOnlyDictionary<LogoLine, LogoLineLook>? Looks { get; set; }

        /// <summary>The entry's bytes as this session last left them (changed elsewhere since: start afresh).</summary>
        public required byte[] Current { get; set; }
    }

    private static readonly ConditionalWeakTable<LmpFile, Dictionary<string, LogoSession>> LogoSessions = new();

    /// <summary>True if <paramref name="entry"/> is a texture showing the title that the window knows.</summary>
    public static bool IsLogoTexture(LmpEntryTreeViewModel entry)
    {
        if (entry.LmpFileProperty is ClpFile) return false;
        if (!LogoPreset.All.Any(p => string.Equals(p.EntryName, entry.Label, StringComparison.OrdinalIgnoreCase)))
            return false;
        var bytes = entry.LmpFileProperty.GetEntryBytes(entry.Label);
        if (bytes == null || bytes.Length < 4) return false;
        return LogoPreset.Find(entry.Label, DataUtil.GetLeShort(bytes, 0), DataUtil.GetLeShort(bytes, 2)) != null;
    }

    public void EditLogoText(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var sessions = LogoSessions.GetOrCreateValue(lmp);
        var current = GetEntryBytes(lmp, entry.Label);
        if (!sessions.TryGetValue(entry.Label, out var session) || !session.Current.AsSpan().SequenceEqual(current))
        {
            var editor = LogoTextEditor.TryCreate(entry.Label, current);
            if (editor == null)
            {
                ViewModel.Notifications.Info("Not a title texture",
                    "Edit Title Text works on langmenu.tex (LANGMENU.LMP) and title.tex (FRONTEND.LMP).");
                return;
            }

            session = new LogoSession { Editor = editor, Current = current };
            sessions[entry.Label] = session;
        }

        var window = new LogoTextWindow(session.Editor, session.Looks) { Owner = _window };
        if (window.ShowDialog() != true || window.ResultTex == null) return;

        session.Looks = window.Looks;
        session.Current = window.ResultTex;
        lmp.ReplaceEntry(entry.Label, window.ResultTex);
        EditApplied();
        ViewModel.Notifications.Success($"New title text in '{entry.Label}'",
            $"{window.ChangedPixels:N0} pixels changed, the rest kept byte for byte." +
            (window.SaveArchiveAfter ? "" : " The change is pending — save the archive to write it to disk."));
        Reselect(entry);
        if (window.SaveArchiveAfter) _window.SaveArchive(lmp);
    }
}
