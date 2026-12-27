// ═══════════════════════════════════════════════════════════════════════════════
// The explorer's Edit Appearance action for characters (Dark Alliance): new colours for hair, skin and clothes.
// Offered on a model that has a texture, and on a texture that has a model (AppearanceFiles); held equipment has its own
// Recolour in the same window. The edit is pending until the archive or GOB is saved.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib;
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.DataContainers;
using System;
using System.IO;
using System.Linq;
using WorldExplorer.TreeView;

namespace WorldExplorer;

internal partial class FileTreeViewContextManager
{
    /// <summary>A texture's width and height, from its first bytes.</summary>
    private static (int Width, int Height)? TextureSize(LmpFile lmp, string name) =>
        lmp.GetEntryBytes(name) is { Length: >= 0x20 } bytes ? (BitConverter.ToUInt16(bytes, 0), BitConverter.ToUInt16(bytes, 2)) : null;

    /// <summary>The look the entry belongs to, when Edit Appearance can be offered for it.</summary>
    private AppearanceSet? LookOf(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        if (ViewModel.EngineVersion != EngineVersion.DarkAlliance || lmp is ClpFile || entry.IsDeleted ||
            Path.GetFileNameWithoutExtension(lmp.Name).Equals("EQUIPMNT", StringComparison.OrdinalIgnoreCase)) return null;
        return AppearanceFiles.For(entry.Label, lmp.EffectiveEntryNames(), n => TextureSize(lmp, n));
    }

    private void BuildAppearanceItem(LmpEntryTreeViewModel entry)
    {
        if (LookOf(entry) != null) Add("Edit Appearance…", "Icon.Palette", () => EditAppearance(entry));
    }

    public void EditAppearance(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        if (LookOf(entry) is not { } look) return;
        if (AppearanceEditor.Problem(GetEntryBytes(lmp, look.Model), GetEntryBytes(lmp, look.Texture)) is { } problem)
        {
            ViewModel.Notifications.Info($"{look.Texture} can't be edited here", problem);
            return;
        }

        var costumes = AppearanceFiles.All(lmp.EffectiveEntryNames(), n => TextureSize(lmp, n))
            .Where(l => l.Model == look.Model).ToList();
        var window = new AppearanceEditWindow(look, costumes, n => GetEntryBytes(lmp, n), lmp.HasEntry) { Owner = _window };
        if (window.ShowDialog() != true || window.Result is not { } result) return;

        if (!result.IsNew)
        {
            var shared = SharedWith(lmp, result.Texture);
            lmp.ReplaceEntry(result.Texture, result.Bytes);
            if (result is { LowTexture: { } lowName, LowBytes: { } lowBytes }) lmp.ReplaceEntry(lowName, lowBytes);
            EditApplied();
            ViewModel.Notifications.Success($"New colours for {Path.GetFileNameWithoutExtension(look.Model)}",
                $"{result.Texture}{(result.LowTexture != null ? $" and {result.LowTexture}" : "")} changed. " +
                (shared.Count > 0 ? $"{string.Join(", ", shared)} shared its bytes and keeps the old colours. " : "") + PendingArchive);
            Reselect(entry);
            return;
        }

        lmp.AddEntry(result.Texture, result.Bytes);
        if (result is { LowTexture: { } newLow, LowBytes: { } newLowBytes }) lmp.AddEntry(newLow, newLowBytes);
        EditApplied();
        var node = FindArchiveNode(lmp);
        if (result.LowTexture != null) node?.ShowAddedEntry(result.LowTexture);
        if (node?.ShowAddedEntry(result.Texture) is { } added) _window.RevealAndSelect(added);
        ViewModel.Notifications.Success($"New costume: {result.Texture}",
            $"For {look.Model}{(result.LowTexture != null ? $", with {result.LowTexture} for when it is far away" : "")}. " +
            $"To put it in a level, add a model prop with it as the texture (Add Object). {PendingArchive}");
    }
}
