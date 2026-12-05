using JetBlackEngineLib.Data;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Textures.Logo;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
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

        /// <summary>The background picture last chosen, and whether it was used.</summary>
        public BackgroundSettings? Background { get; set; }
        public bool UseBackground { get; set; }

        /// <summary>The entry's bytes as this session last left them (changed elsewhere since: start afresh).</summary>
        public required byte[] Current { get; set; }
    }

    private static readonly ConditionalWeakTable<LmpFile, Dictionary<string, LogoSession>> LogoSessions = new();

    /// <summary>Where the disc's own LANGMENU.LMP was last found (its letters are learned from it).</summary>
    private const string OriginalLanguageMenuSetting = "Files.OriginalLanguageMenu";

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

            if (!editor.IsStock && editor.CanChangeBackground)
            {
                // Already changed (a background of its own, perhaps): the letters are learned from the disc's picture.
                var original = OriginalLanguageMenu(entry.Label, out var cancelled);
                if (cancelled) return;
                if (original != null) editor = original;
            }

            session = new LogoSession { Editor = editor, Current = current };
            sessions[entry.Label] = session;
        }

        var window = new LogoTextWindow(session.Editor, session.Looks, session.Background, session.UseBackground) { Owner = _window };
        var applied = window.ShowDialog() == true && window.ResultTex != null;
        session.Background = window.BackgroundPicture;
        if (!applied) return;

        session.Looks = window.Looks;
        session.UseBackground = window.UseBackground;
        session.Current = window.ResultTex!;
        lmp.ReplaceEntry(entry.Label, window.ResultTex!);
        EditApplied();
        var pending = window.SaveArchiveAfter ? "" : " The change is pending — save the archive to write it to disk.";
        ViewModel.Notifications.Success(
            window.UseBackground ? $"New picture in '{entry.Label}'" : $"New title text in '{entry.Label}'",
            (window.UseBackground
                ? $"The title on {window.BackgroundPicture!.Name}, with a palette of its own."
                : $"{window.ChangedPixels:N0} pixels changed, the rest kept byte for byte.") + pending);
        Reselect(entry);
        if (window.SaveArchiveAfter) _window.SaveArchive(lmp);
    }

    /// <summary>
    /// An editor on the disc's own <paramref name="entryName"/>, from the LANGMENU.LMP used last time or one the user
    /// picks. Null to carry on with the texture as it is; <paramref name="cancelled"/> if the user backed out.
    /// </summary>
    private LogoTextEditor? OriginalLanguageMenu(string entryName, out bool cancelled)
    {
        cancelled = false;
        var remembered = App.Settings.Get(OriginalLanguageMenuSetting, "") ?? "";
        if (remembered.Length > 0 && StockEditorFrom(remembered, entryName) is { } known) return known;

        var answer = MessageBox.Show(_window,
            $"This {entryName} is not the picture on the disc (it may already have a background of its own). Edit Title Text " +
            "learns the title's letters from the disc's picture, where they stand on the map.\n\n" +
            "Open the disc's own LANGMENU.LMP to learn them from? (No: carry on with this picture as it is.)",
            "Edit Title Text", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel)
        {
            cancelled = true;
            return null;
        }

        if (answer != MessageBoxResult.Yes) return null;
        var dialog = new OpenFileDialog
        {
            Title = "The disc's own LANGMENU.LMP",
            Filter = "Language menu|LANGMENU.LMP|LMP Archive|*.lmp"
        };
        if (dialog.ShowDialog(_window) != true)
        {
            cancelled = true;
            return null;
        }

        var editor = StockEditorFrom(dialog.FileName, entryName);
        if (editor == null)
        {
            ViewModel.Notifications.Warning("Not the disc's picture",
                $"{entryName} in {Path.GetFileName(dialog.FileName)} isn't the one on the PAL disc either; carrying on with the picture as it is.");
            return null;
        }

        App.Settings[OriginalLanguageMenuSetting] = dialog.FileName;
        return editor;
    }

    private static LogoTextEditor? StockEditorFrom(string archivePath, string entryName)
    {
        try
        {
            if (!File.Exists(archivePath)) return null;
            var bytes = File.ReadAllBytes(archivePath);
            var lmp = new LmpFile(JetBlackEngineLib.EngineVersion.DarkAlliance, Path.GetFileName(archivePath), bytes, 0, bytes.Length);
            var tex = lmp.GetEntryBytes(entryName);
            var editor = tex == null ? null : LogoTextEditor.TryCreate(entryName, tex);
            return editor is { IsStock: true } ? editor : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
