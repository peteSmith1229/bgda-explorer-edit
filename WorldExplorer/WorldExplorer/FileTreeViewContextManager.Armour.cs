// ═══════════════════════════════════════════════════════════════════════════════
// The explorer's Armour actions for ARMOR.YAK (Dark Alliance): export and import a
// child's texture (PNG), shape (OBJ) and model (glTF: any new shape, through
// ArmorModelWriter), recolour, reshape, choose the body parts it hides, switch the
// enchant glow on or off, copy an entry as a new look, and put children back as they
// were. Every edit is pending until the YAK is saved (File › Save, or the YAK's own menu). Who May Wear It… is the
// exception: it keeps the items that wear an entry to some heroes in the executable, and saves it there and then
// (ArmourWhoMayWear.cs).
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Textures;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using WorldExplorer.TreeView;

namespace WorldExplorer;

internal partial class FileTreeViewContextManager
{
    private const string PendingYak = "The change is pending — save the YAK to write it to disk.";

    private static bool IsArmorYak(YakFile yak) => yak.EngineVersion == EngineVersion.DarkAlliance;

    private void BuildYakItems(YakTreeViewModel node)
    {
        if (!IsArmorYak(node.YakFile)) return;
        Add($"Save {node.YakFile.Name}…", "Icon.Save", () => _window.SaveYak());
        AddSeparator();
        Add("Export All as PNG and OBJ…", "Icon.Export", () => ExportArmour(node.YakFile, null));
    }

    private void BuildYakEntryItems(YakTreeViewItem node)
    {
        var yak = node.YakFile;
        if (!IsArmorYak(yak)) return;
        var e = node.EntryIndex;
        Add("Copy as a New Look", "Icon.Duplicate", () => CopyAsNewLook(node));
        if (e == yak.EntryCount - 1 && e >= yak.OriginalEntryCount)
        {
            Add("Take Out This Added Entry", "Icon.Delete", () => RemoveAddedEntry(node));
        }

        AddSeparator();
        Add("Export as PNG and OBJ…", "Icon.Export", () => ExportArmour(yak, e));
        Add("Recolour…", "Icon.Palette", () => Recolour(yak, e, null));
        Add("Reshape…", "Icon.View.Model", () => Reshape(yak, e, null));
        var allGlow = Enumerable.Range(0, 4).All(c => ArmorModel.GlowsIn(yak.GetChild(e, c).Vif));
        Add(allGlow ? "Stop the Enchant Glow" : "Glow When Enchanted", "Icon.Light",
            () => SetGlow(yak, e, Enumerable.Range(0, 4).ToArray(), !allGlow));
        Add("Who May Wear It…", "Icon.People", () => WhoMayWear(node, yak, e, null));
        if (e < yak.OriginalEntryCount && Enumerable.Range(0, 4).Any(c => yak.IsChildEdited(e, c)))
        {
            Add("Revert to the Original", "Icon.Undo", () => RevertArmour(node, yak, e, null));
        }
    }

    private void BuildYakChildItems(YakChildTreeViewItem node)
    {
        var yak = node.YakFile;
        if (!IsArmorYak(yak)) return;
        Add("Export Texture as PNG…", "Icon.Export", () => ExportArmourPng(node));
        Add("Import PNG…", "Icon.Import", () => ImportArmourPng(node));
        AddSeparator();
        Add("Export Shape as OBJ…", "Icon.Export", () => ExportArmourObj(node));
        Add("Import Shape from OBJ…", "Icon.Import", () => ImportArmourObj(node));
        AddSeparator();
        Add("Export Model as glTF…", "Icon.Export", () => ExportArmourGltf(node, false));
        if (node.ChildIndex < 3)
        {
            Add("Export Model with the Character as glTF…", "Icon.Export", () => ExportArmourGltf(node, true));
        }

        Add("Import Model from glTF…", "Icon.Import", () => ImportArmourGltf(node));
        AddSeparator();
        Add("Recolour…", "Icon.Palette", () => Recolour(yak, node.EntryIndex, node.ChildIndex));
        Add("Reshape…", "Icon.View.Model", () => Reshape(yak, node.EntryIndex, node.ChildIndex));
        Add("Hidden Body Parts…", "Icon.View.Skeleton", () => EditHiddenParts(node));
        var glows = ArmorModel.GlowsIn(node.Value.Vif);
        Add(glows ? "Stop the Enchant Glow" : "Glow When Enchanted", "Icon.Light",
            () => SetGlow(yak, node.EntryIndex, new[] { node.ChildIndex }, !glows));
        Add("Who May Wear It…", "Icon.People", () => WhoMayWear(node, yak, node.EntryIndex, node.ChildIndex));
        if (node.EntryIndex < yak.OriginalEntryCount && yak.IsChildEdited(node.EntryIndex, node.ChildIndex))
        {
            AddSeparator();
            Add("Revert to the Original", "Icon.Undo", () => RevertArmour(node, yak, node.EntryIndex, node.ChildIndex));
        }
    }

    private static string FileStem(int entry, int child) => $"{entry:00}_{ArmorYakInfo.Characters[child].Replace(" ", "").ToLowerInvariant()}";

    // ───────────────────────────── export ─────────────────────────────

    public void ExportArmour(YakFile yak, int? entry)
    {
        var folder = PickFolder(entry is { } only
            ? $"Folder for entry {only}'s textures (PNG) and shapes (OBJ)"
            : "Folder for every entry's textures (PNG) and shapes (OBJ)");
        if (folder == null) return;
        var count = 0;
        foreach (var e in entry is { } one ? new[] { one } : Enumerable.Range(0, yak.EntryCount))
        {
            for (var c = 0; c < 4; c++)
            {
                WriteArmourFiles(yak.GetChild(e, c), folder, FileStem(e, c));
                count++;
            }
        }

        ViewModel.Notifications.Success($"Exported {count} textures and shapes", folder);
    }

    private static void WriteArmourFiles(YakFile.Child child, string folder, string stem)
    {
        var texture = new ArmorTexture(child.Tex);
        ArmourImages.SavePng(Path.Combine(folder, stem + ".png"), texture.ToRgba(), texture.Width, texture.Height);
        File.WriteAllText(Path.Combine(folder, stem + ".mtl"), ArmorObj.WriteMtl(stem + ".png"));
        File.WriteAllText(Path.Combine(folder, stem + ".obj"),
            ArmorObj.Write(new ArmorModel(child.Vif), texture.Width, texture.Height, stem, stem + ".mtl"));
    }

    public void ExportArmourPng(YakChildTreeViewItem node)
    {
        var texture = new ArmorTexture(node.Value.Tex);
        var path = PromptSavePath(FileStem(node.EntryIndex, node.ChildIndex) + ".png", "PNG Image|*.png");
        if (path == null) return;
        ArmourImages.SavePng(path, texture.ToRgba(), texture.Width, texture.Height);
        ViewModel.Notifications.Success("Texture exported",
            $"{path}\nOpaque pixels are solid; transparent ones are see-through in the game. Keep the size when you edit it.");
    }

    public void ExportArmourObj(YakChildTreeViewItem node)
    {
        var path = PromptSavePath(FileStem(node.EntryIndex, node.ChildIndex) + ".obj", "OBJ Model|*.obj");
        if (path == null) return;
        var stem = Path.GetFileNameWithoutExtension(path);
        WriteArmourFiles(node.Value, Path.GetDirectoryName(path)!, stem);
        ViewModel.Notifications.Success("Shape exported",
            $"{path} (with its texture and material)\nMove vertices, but keep their number and order; then Import Shape from OBJ.");
    }

    public void ExportArmourGltf(YakChildTreeViewItem node, bool withCharacter)
    {
        var path = PromptSavePath(FileStem(node.EntryIndex, node.ChildIndex) + ".glb", "glTF Binary|*.glb");
        if (path == null) return;
        var child = node.Value;
        string? problem = null;
        var wearer = node.ChildIndex < 3 ? ArmourScene.Find(node.ChildIndex, ViewModel.World?.DataPath, out problem)?.Models : null;
        try
        {
            File.WriteAllBytes(path, ArmorGltf.WritePiece(ArmorYakInfo.EntryName(node.EntryIndex), node.EntryIndex, child.Vif,
                child.Tex, node.ChildIndex, wearer, withCharacter));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ViewModel.Notifications.Warning("Couldn't export the model", ex.Message);
            return;
        }

        var missing = withCharacter && wearer == null ? $" The character isn't in it: {problem}." : "";
        ViewModel.Notifications.Success("Model exported",
            $"{path}\nOpen it in Blender (File › Import › glTF 2.0). Shape the armour or make new objects; weight them " +
            "to the game's bones (bone 00 … bone 63) and keep their UVs on the piece's texture. Objects named " +
            $"“{ArmorGltf.BodyPrefix}…” are the character, for reference: they aren't read back. Export as glTF (.glb), " +
            $"then use Import Model from glTF.{missing}");
    }

    // ───────────────────────────── import ─────────────────────────────

    public void ImportArmourPng(YakChildTreeViewItem node)
    {
        var child = node.Value;
        var texture = new ArmorTexture(child.Tex);
        var dialog = new OpenFileDialog
        {
            Title = $"Choose a {texture.Width}×{texture.Height} picture for {node.Label} ({YakTreeViewModel.EntryLabel(node.YakFile, node.EntryIndex)})",
            Filter = "PNG Image|*.png|All Files|*.*"
        };
        if (dialog.ShowDialog(_window) != true) return;

        var (rgba, width, height) = ArmourImages.LoadRgba(dialog.FileName);
        if (width != texture.Width || height != texture.Height)
        {
            ViewModel.Notifications.Warning("Couldn't import the picture",
                $"It is {width}×{height}; the texture is {texture.Width}×{texture.Height}. The game's layout and the model's " +
                "UVs depend on the size, so it must stay the same.");
            return;
        }

        var (changed, lost) = texture.FromRgba(rgba);
        node.YakFile.SetChild(node.EntryIndex, node.ChildIndex, child.Vif, texture.Data);
        EditApplied();
        ViewModel.Notifications.Success($"Imported into {node.Label}",
            $"{changed:N0} pixels changed" +
            (lost > 0 ? $" ({lost:N0} of them where the file stores nothing: the model never shows them)" : "") +
            ". " + PendingYak);
        Reselect(node);
    }

    public void ImportArmourObj(YakChildTreeViewItem node)
    {
        var child = node.Value;
        var dialog = new OpenFileDialog
        {
            Title = $"Choose the edited OBJ for {node.Label} ({YakTreeViewModel.EntryLabel(node.YakFile, node.EntryIndex)})",
            Filter = "OBJ Model|*.obj|All Files|*.*"
        };
        if (dialog.ShowDialog(_window) != true) return;

        var model = new ArmorModel(child.Vif);
        int moved;
        try
        {
            moved = model.EditPositions(ArmorObj.ReadPositions(model, File.ReadAllText(dialog.FileName)));
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException)
        {
            ViewModel.Notifications.Warning("Couldn't import the shape", ex.Message);
            return;
        }

        if (moved == 0)
        {
            ViewModel.Notifications.Info("Nothing moved", "The OBJ has the shape the model already has.");
            return;
        }

        node.YakFile.SetChild(node.EntryIndex, node.ChildIndex, model.Data, child.Tex);
        EditApplied();
        ViewModel.Notifications.Success($"New shape for {node.Label}",
            $"{moved:N0} vertices moved; their normals were worked out again. {PendingYak}");
        Reselect(node);
    }

    public void ImportArmourGltf(YakChildTreeViewItem node)
    {
        var child = node.Value;
        var entryLabel = YakTreeViewModel.EntryLabel(node.YakFile, node.EntryIndex);
        var dialog = new OpenFileDialog
        {
            Title = $"Choose the glTF model for {node.Label} ({entryLabel})",
            Filter = "glTF Model|*.glb;*.gltf|All Files|*.*"
        };
        if (dialog.ShowDialog(_window) != true) return;

        var texture = new ArmorTexture(child.Tex);
        var folder = Path.GetDirectoryName(dialog.FileName) ?? "";
        byte[]? Neighbour(string relative)
        {
            var p = Path.GetFullPath(Path.Combine(folder, relative));
            return File.Exists(p) ? File.ReadAllBytes(p) : null;
        }

        var wearer = node.ChildIndex < 3 ? ArmourScene.Find(node.ChildIndex, ViewModel.World?.DataPath, out _)?.Models : null;
        var body = wearer != null ? ArmorMesh.FromModel(new ArmorModel(wearer.BodyVif)) : null;
        // what the game draws of the character, to check the file's copy of it against (and put moved armour back)
        var character = wearer != null ? new[] { body!, ArmorMesh.FromModel(new ArmorModel(wearer.HairVif)) } : null;
        ArmorGltf.Imported imported;
        ArmorModelWriter.Result written;
        try
        {
            imported = ArmorGltf.Read(File.ReadAllBytes(dialog.FileName), texture.Width, texture.Height, Neighbour, body,
                character);
            written = ArmorModelWriter.Write(imported.Mesh, child.Vif);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or
                                       System.Text.Json.JsonException or IOException or KeyNotFoundException or
                                       InvalidOperationException or IndexOutOfRangeException)
        {
            ViewModel.Notifications.Warning("Couldn't import the model", ex.Message);
            return;
        }

        var slot = ArmorYakInfo.SlotOf(node.EntryIndex);
        var size = ArmorYakInfo.ReadSize(written.Vif.Length + child.Tex.Length);
        var room = ArmorYakInfo.Capacity(slot);
        if (size > room)
        {
            ViewModel.Notifications.Warning("Too big for the game",
                $"The model needs {size:N0} bytes with its texture; the game's {slot.ToString().ToLowerInvariant()} " +
                $"buffer holds {room:N0}. Use fewer triangles or vertices ({written.Triangles:N0} triangles, " +
                $"{written.Vertices:N0} vertices now).");
            return;
        }

        var summary = $"Read from the file: {string.Join(", ", imported.Objects)}." +
                      (imported.Skipped.Count > 0 ? $"\nLeft out: {string.Join(", ", imported.Skipped)}." : "") +
                      (imported.WeightsFromWearer > 0
                          ? $"\n{imported.WeightsFromWearer:N0} vertices had no bone weights and took the nearest body vertex's."
                          : "") +
                      (imported.Body != null ? $"\n\n{imported.Body.Describe()}" : "") +
                      $"\n\n{written.Triangles:N0} triangles, {written.Vertices:N0} vertices, {written.Chunks:N0} chunks: " +
                      $"{size:N0} of the {room:N0} bytes the game has for it." +
                      $"\n\nReplace {node.Label} of {entryLabel} with this model? (The texture stays as it is.)";
        var icon = imported.Body is { LinesUp: false } ? MessageBoxImage.Warning : MessageBoxImage.Question;
        if (MessageBox.Show(_window, summary, "Import Model from glTF", MessageBoxButton.YesNo, icon) != MessageBoxResult.Yes) return;

        node.YakFile.SetChild(node.EntryIndex, node.ChildIndex, written.Vif, child.Tex);
        EditApplied();
        var movedBack = imported.Body is { Moved: true } ? " Moved back onto the game's character, as the file's had been moved." : "";
        ViewModel.Notifications.Success($"New model for {node.Label}",
            $"{written.Triangles:N0} triangles from {string.Join(", ", imported.Objects)}.{movedBack} {PendingYak}");
        Reselect(node);
    }

    // ───────────────────────────── dialogs ─────────────────────────────

    private void Recolour(YakFile yak, int entry, int? child)
    {
        var window = new ArmourRecolourWindow(yak, entry, child ?? 0, child == null, ViewModel.World?.DataPath) { Owner = _window };
        if (window.ShowDialog() != true) return;
        foreach (var (c, tex) in window.Results) yak.SetChild(entry, c, yak.GetChild(entry, c).Vif, tex);
        EditApplied();
        var notes = window.Notes.Count > 0 ? string.Join(" ", window.Notes) + " " : "";
        ViewModel.Notifications.Success("Recoloured", $"{CountOf(window.Results.Count, "character")} of entry {entry}. {notes}{PendingYak}");
        ReselectArmour(yak, entry);
    }

    private void Reshape(YakFile yak, int entry, int? child)
    {
        var window = new ArmourReshapeWindow(yak, entry, child, ViewModel.World?.DataPath) { Owner = _window };
        if (window.ShowDialog() != true) return;
        var problems = new List<string>();
        var done = 0;
        foreach (var c in window.Characters)
        {
            var current = yak.GetChild(entry, c);
            // the same bytes the window's preview showed
            var (vif, problem) = window.ResultFor(c);
            if (problem != null)
            {
                problems.Add($"{ArmorYakInfo.Characters[c]}: {problem}");
                continue;
            }

            yak.SetChild(entry, c, vif, current.Tex);
            done++;
        }

        EditApplied();
        if (problems.Count > 0) ViewModel.Notifications.Warning("Some shapes weren't changed", string.Join("\n", problems));
        if (done > 0) ViewModel.Notifications.Success("Reshaped", $"{CountOf(done, "character")} of entry {entry}. {PendingYak}");
        ReselectArmour(yak, entry);
    }

    public void EditHiddenParts(YakChildTreeViewItem node)
    {
        var child = node.Value;
        var model = new ArmorModel(child.Vif);
        var window = new ArmourBodyPartsWindow(node.ChildIndex, model.HiddenBodyParts,
            $"{YakTreeViewModel.EntryLabel(node.YakFile, node.EntryIndex)}, {node.Label}") { Owner = _window };
        if (window.ShowDialog() != true || window.Mask == model.HiddenBodyParts) return;
        model.HiddenBodyParts = window.Mask;
        node.YakFile.SetChild(node.EntryIndex, node.ChildIndex, model.Data, child.Tex);
        EditApplied();
        ViewModel.Notifications.Success($"{node.Label} now hides: {ArmorYakInfo.MaskText(window.Mask, node.ChildIndex)}", PendingYak);
        Reselect(node);
    }

    /// <summary>
    /// Switches the enchant glow (<see cref="ArmorModel.GlowFlag"/>) on or off for these characters of an entry: worn,
    /// the piece then glows as an enchanted weapon does. Children already as asked are left alone.
    /// </summary>
    private void SetGlow(YakFile yak, int entry, IReadOnlyList<int> children, bool on)
    {
        var changed = 0;
        foreach (var c in children)
        {
            var child = yak.GetChild(entry, c);
            var model = new ArmorModel(child.Vif);
            if (model.Glows == on) continue;
            model.Glows = on;
            yak.SetChild(entry, c, model.Data, child.Tex);
            changed++;
        }

        if (changed == 0) return;
        EditApplied();
        var who = children.Count == 1 ? ArmorYakInfo.Characters[children[0]] : CountOf(changed, "character");
        if (on)
        {
            var note = ArmorYakInfo.GlowNote(entry) is { } n ? n + ". " : "";
            ViewModel.Notifications.Success($"Entry {entry} glows when enchanted ({who})",
                $"Worn, it glows as an enchanted weapon does when the item has power. {note}{PendingYak}");
        }
        else
        {
            ViewModel.Notifications.Info($"Entry {entry} no longer glows ({who})", PendingYak);
        }

        ReselectArmour(yak, entry);
    }

    // ───────────────────────────── entries ─────────────────────────────

    private void CopyAsNewLook(YakTreeViewItem node)
    {
        var yak = node.YakFile;
        var e = node.EntryIndex;
        // a look and its enchanted look (the next entry); clothes have none, so the look is copied twice
        int first, second;
        var shipped = ArmorYakInfo.ShippedEntry(e);
        if (shipped is { Enchanted: true }) (first, second) = (e - 1, e);
        else if (shipped != null && e >= 3) (first, second) = (e, e + 1);
        else if (shipped == null && (e - ArmorYakInfo.ShippedEntries) % 2 == 1) (first, second) = (e - 1, e);
        else if (shipped == null && e + 1 < yak.EntryCount) (first, second) = (e, e + 1);
        else (first, second) = (e, e);

        if (yak.EntryCount + 2 > ArmorYakInfo.MaxEntries)
        {
            ViewModel.Notifications.Warning("No room for a new look",
                $"The game reads at most {ArmorYakInfo.MaxEntries} entries; this file has {yak.EntryCount}.");
            return;
        }

        var added = yak.AddEntries(first, 1);
        yak.AddEntries(second, 1);
        (node.Parent as YakTreeViewModel)?.SyncEntries();
        EditApplied();
        ViewModel.Notifications.Success($"Entries {added} and {added + 1} are a new look",
            $"Copies of {first} and {second}; they share their bytes until you change them. Point an item's model at " +
            $"{added} (its enchanted look is {added + 1}) in Executable Tuning › Items. {PendingYak}");
    }

    private void RemoveAddedEntry(YakTreeViewItem node)
    {
        var yak = node.YakFile;
        yak.RemoveLastAddedEntry();
        if (node.Parent is YakTreeViewModel root)
        {
            if (ReferenceEquals(ViewModel.SelectedNode, node) ||
                ViewModel.SelectedNode is TreeViewItemViewModel { Parent: var parent } && ReferenceEquals(parent, node))
                root.IsSelected = true;
            root.SyncEntries();
        }

        EditApplied();
        ViewModel.Notifications.Info($"Entry {node.EntryIndex} taken out");
    }

    private void RevertArmour(TreeViewItemViewModel node, YakFile yak, int entry, int? child)
    {
        foreach (var c in child is { } one ? new[] { one } : Enumerable.Range(0, 4)) yak.RevertChild(entry, c);
        EditApplied();
        ViewModel.Notifications.Info("Back as it was when the file was opened", PendingYak);
        ReselectArmour(yak, entry);
        Reselect(node);
    }

    /// <summary>
    /// Who May Wear It… (ArmourWhoMayWear.cs): ticks for the four heroes on each item that wears <paramref name="entry"/>, kept in
    /// the executable WorldExplorer remembers (or SLES_506.72 next to the game's data), with the refusal's texts in GTEXT.LMP
    /// (ARMOR.YAK's folder first). Saved there and then; ARMOR.YAK doesn't change.
    /// </summary>
    public void WhoMayWear(TreeViewItemViewModel node, YakFile yak, int entry, int? child)
    {
        var dataFolders = new[] { ViewModel.World?.DataPath, App.Settings.Get("Files.DataPath", "") };
        var exe = LevelItemPropCheck.FindExecutable(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), dataFolders, out var where);
        var names = ItemEditorModel.FindGameFile("GTEXT.LMP",
            dataFolders.Append(exe == null ? null : Path.GetDirectoryName(exe)));
        var title = YakTreeViewModel.EntryLabel(yak, entry) +
                    (child is { } c ? $", {ArmorYakInfo.Characters[c]} ({ArmourWhoMayWear.HeroOf(c)})" : "");
        var window = new ArmourWhoMayWearWindow(entry, child, title, exe, where, names, ViewModel.World?.DataPath) { Owner = _window };
        if (window.ShowDialog() != true || window.Result is not { } result) return;
        if (result.IsWarning) ViewModel.Notifications.Warning(result.Title, result.Message);
        else ViewModel.Notifications.Success(result.Title, result.Message);
        // the selected look's Details say who may wear its entry (an item wears two entries: its look and its enchanted look)
        if (ViewModel.SelectedNode is YakChildTreeViewItem selected && ReferenceEquals(selected.YakFile, yak)) Reselect(selected);
    }

    /// <summary>Re-displays the selected child when it belongs to <paramref name="entry"/>, so the preview shows the edit.</summary>
    private void ReselectArmour(YakFile yak, int entry)
    {
        if (ViewModel.SelectedNode is YakChildTreeViewItem selected && ReferenceEquals(selected.YakFile, yak) &&
            selected.EntryIndex == entry)
        {
            Reselect(selected);
        }
    }

    private static string CountOf(int count, string noun) => Infrastructure.Plural.Of(count, noun);
}
