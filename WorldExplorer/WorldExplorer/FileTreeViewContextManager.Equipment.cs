// ═══════════════════════════════════════════════════════════════════════════════
// The explorer's actions for held equipment (EQUIPMNT.LMP, Dark Alliance): weapons, shields, bows and the shop,
// ground and inventory models. Export a model as glTF on its own or in a hero's hand (with its effect points, where
// Flaming flames and Shock arcs appear), import it back (any new shape, through ArmorModelWriter, the effect points
// kept before the mesh), recolour it by its parts, reshape it, and copy it as a new model. Every edit is pending until the archive
// is saved; a new model is then added to the executable's model table in Executable Tuning › Items › Models.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Equipment;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WorldExplorer.Controls;
using WorldExplorer.TreeView;

namespace WorldExplorer;

internal partial class FileTreeViewContextManager
{
    private const string PendingArchive = "The change is pending — save the archive to write it to disk.";

    /// <summary>True for a model in EQUIPMNT.LMP that the held-equipment actions can read.</summary>
    private static bool IsHeldModel(LmpEntryTreeViewModel entry, out byte[] vif)
    {
        vif = Array.Empty<byte>();
        var lmp = entry.LmpFileProperty;
        if (lmp is ClpFile || !entry.Label.EndsWith(".vif", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileNameWithoutExtension(lmp.Name).Equals("EQUIPMNT", StringComparison.OrdinalIgnoreCase) || entry.IsDeleted)
        {
            return false;
        }

        try
        {
            vif = GetEntryBytes(lmp, entry.Label);
            return ArmorModel.Problem(vif) == null;
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    private void BuildHeldItems(LmpEntryTreeViewModel entry)
    {
        if (!IsHeldModel(entry, out var vif)) return;
        Add("Export Model as glTF (for Blender)…", "Icon.Export", () => ExportHeldGltf(entry, null));
        if (HeldModel.Mount(vif) != HeldModel.NoMount)
        {
            AddSubmenu("Export Model in a Hero's Hand as glTF", "Icon.Export",
                HeldMounts.Heroes.Select(c => ($"{HeldMounts.HeroName(c)}…", (Action)(() => ExportHeldGltf(entry, c)))));
        }

        Add("Import Model from glTF…", "Icon.Import", () => ImportHeldGltf(entry));
        if (HeldLook(entry.LmpFileProperty, entry.Label) != null) Add("Recolour…", "Icon.Palette", () => RecolourHeld(entry));
        Add("Reshape…", "Icon.View.Model", () => ReshapeHeld(entry));
        Add("Copy as a New Model…", "Icon.Duplicate", () => CopyHeldAsNew(entry));
        AddSeparator();
    }

    /// <summary>Recolour, on a texture of EQUIPMNT.LMP that a model there is drawn with.</summary>
    private void BuildHeldTextureItem(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        if (lmp is ClpFile || !IsEquipment(lmp) || entry.IsDeleted) return;
        if (HeldLook(lmp, entry.Label) != null) Add("Recolour…", "Icon.Palette", () => RecolourHeld(entry));
    }

    /// <summary>A menu item with items of its own.</summary>
    private void AddSubmenu(string header, string iconKey, IEnumerable<(string Header, Action Action)> items)
    {
        var parent = new MenuItem
        {
            Header = header,
            Icon = new GeometryIcon { Data = _window.TryFindResource(iconKey) as Geometry }
        };
        foreach (var (childHeader, action) in items)
        {
            var item = new MenuItem { Header = childHeader };
            item.Click += (_, _) =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    ViewModel.ShowFailure($"{header} failed", ex);
                }
            };
            parent.Items.Add(item);
        }

        _menu.Items.Add(parent);
    }

    /// <summary>The texture the model is drawn with (its own name with .tex, or a set's shared one), or null.</summary>
    private static string? HeldTextureName(LmpFile lmp, string vifName) => HeldTexture.NameFor(vifName, lmp.HasEntry);

    /// <summary>
    /// A model with its texture, or a texture with the model it goes on: the one of its name, or for one more texture of a
    /// model (potionmana.tex, long_sword1_2.tex) the likeliest by size and name. Null when there is none.
    /// </summary>
    private static AppearanceSet? HeldLook(LmpFile lmp, string name)
    {
        if (name.EndsWith(".vif", StringComparison.OrdinalIgnoreCase))
        {
            return HeldTextureName(lmp, name) is { } texture ? new AppearanceSet(name, texture, null, null) : null;
        }

        return AppearanceFiles.For(name, lmp.EffectiveEntryNames(), n => TextureSize(lmp, n)) is { } look
            ? look with { LowModel = null, LowTexture = null } : null;
    }

    /// <summary>The heroes whose own models (HUMAN.LMP, ELF.LMP, DWARF.LMP) are found, and why the others aren't.</summary>
    private List<HeldGltf.Hero> FindHeroes(out List<string> problems)
    {
        var heroes = new List<HeldGltf.Hero>();
        problems = new List<string>();
        foreach (var c in HeldMounts.Heroes)
        {
            if (ArmourScene.Find(c, ViewModel.World?.DataPath, out var problem)?.Models is { } models) heroes.Add(new HeldGltf.Hero(c, models));
            else problems.Add($"{HeldMounts.HeroName(c)}: {problem}");
        }

        return heroes;
    }

    /// <summary>The other names that share this entry's bytes in the file (the game's archive lists some files twice).</summary>
    private static List<string> SharedWith(LmpFile lmp, string name)
    {
        if (lmp.IsAdded(name) || !lmp.Directory.TryGetValue(name, out var info)) return new List<string>();
        return lmp.Directory.Where(e => e.Key != name && e.Value.StartOffset == info.StartOffset && e.Value.Length == info.Length)
            .Select(e => e.Key).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    // ───────────────────────────── glTF ─────────────────────────────

    public void ExportHeldGltf(LmpEntryTreeViewModel entry, int? child)
    {
        var lmp = entry.LmpFileProperty;
        var vif = GetEntryBytes(lmp, entry.Label);
        var texName = HeldTextureName(lmp, entry.Label);
        var tex = texName != null ? GetEntryBytes(lmp, texName) : null;
        HeldGltf.Hero? hero = null;
        if (child is { } c)
        {
            if (ArmourScene.Find(c, ViewModel.World?.DataPath, out var problem)?.Models is not { } models)
            {
                ViewModel.Notifications.Warning($"Couldn't find {HeldMounts.HeroName(c)}", $"{problem}.");
                return;
            }

            hero = new HeldGltf.Hero(c, models);
        }

        var stem = Path.GetFileNameWithoutExtension(entry.Label) + (hero != null ? $"_{hero.Name.ToLowerInvariant()}" : "");
        var path = PromptSavePath(stem + ".glb", "glTF Binary|*.glb");
        if (path == null) return;
        try
        {
            File.WriteAllBytes(path, HeldGltf.Write(entry.Label, vif, tex, hero));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ViewModel.Notifications.Warning("Couldn't export the model", ex.Message);
            return;
        }

        var points = HeldModel.ReadEffectPoints(vif);
        var where = hero == null
            ? "on its own: the grip at the origin, the blade along +Y (Blender's axes are the game's)"
            : $"in {hero.Name}'s hand in the bind pose, with {hero.Name} (objects named “{ArmorGltf.BodyPrefix}…”, for reference: they aren't read back)";
        ViewModel.Notifications.Success("Model exported",
            $"{path}\nThe model is {where}. Open it in Blender (File › Import › glTF 2.0), shape it or model a new one, keep " +
            $"its UVs on the texture{(texName != null ? $" ({texName})" : "")}, then export as glTF (.glb) and use Import Model from glTF." +
            (points != null
                ? $" “{HeldGltf.PointsObject}” holds its {points.Count} effect points as diamonds: move, scale, duplicate or delete them " +
                  "(each separate diamond is one point)."
                : "") +
            (texName == null ? " No texture was found by its name, so the file has none." : ""));
    }

    public void ImportHeldGltf(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var vif = GetEntryBytes(lmp, entry.Label);
        var texName = HeldTextureName(lmp, entry.Label);
        if (texName == null)
        {
            ViewModel.Notifications.Warning("No texture for this model",
                $"{Path.GetFileNameWithoutExtension(entry.Label)}.tex isn't in {lmp.Name}, so the file's texture coordinates can't be read against it.");
            return;
        }

        var texture = new HeldTexture(GetEntryBytes(lmp, texName));
        var dialog = new OpenFileDialog
        {
            Title = $"Choose the glTF model for {entry.Label}",
            Filter = "glTF Model|*.glb;*.gltf|All Files|*.*"
        };
        if (dialog.ShowDialog(_window) != true) return;

        var folder = Path.GetDirectoryName(dialog.FileName) ?? "";
        byte[]? Neighbour(string relative)
        {
            var p = Path.GetFullPath(Path.Combine(folder, relative));
            return File.Exists(p) ? File.ReadAllBytes(p) : null;
        }

        var mount = HeldModel.Mount(vif);
        var oldPoints = HeldModel.ReadEffectPoints(vif);
        HeldGltf.Imported imported;
        ArmorModelWriter.Result written;
        List<EffectPoint>? points;
        string pointsText;
        try
        {
            imported = HeldGltf.Read(File.ReadAllBytes(dialog.FileName), texture.Width, texture.Height, mount, FindHeroes(out _), Neighbour);
            if (imported.Points is { Count: > 0 } fromFile)
            {
                points = fromFile;
                pointsText = $"{fromFile.Count} effect points from “{HeldGltf.PointsObject}”" +
                             (oldPoints != null ? $" (it had {oldPoints.Count})." : " (it had none).");
            }
            else if (oldPoints != null)
            {
                points = HeldModel.Fitted(oldPoints, HeldModel.Mesh(vif), imported.Mesh);
                pointsText = $"The file has no “{HeldGltf.PointsObject}”: its {oldPoints.Count} effect points were fitted to the new shape's size.";
            }
            else
            {
                points = null;
                pointsText = mount is 0 or 1 or 5 or 6
                    ? "It has no effect points, and the file has none: an item showing it can't be Flaming or Shock (the game would crash)."
                    : "";
            }

            written = HeldModel.Write(imported.Mesh, vif, points);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or
                                       System.Text.Json.JsonException or IOException or KeyNotFoundException or
                                       InvalidOperationException or IndexOutOfRangeException)
        {
            ViewModel.Notifications.Warning("Couldn't import the model", ex.Message);
            return;
        }

        var grows = written.Vif.Length - vif.Length;
        var summary = $"Read from the file: {string.Join(", ", imported.Objects)}." +
                      (imported.Skipped.Count > 0 ? $"\nLeft out: {string.Join(", ", imported.Skipped)}." : "") +
                      (imported.Hero != null ? $"\n\nIn {imported.Hero.Name}'s hand: taken back into the model's own space." : "") +
                      (imported.Body != null ? $"\n{imported.Body.Describe()}" : "") +
                      (pointsText.Length > 0 ? $"\n\n{pointsText}" : "") +
                      $"\n\n{written.Triangles:N0} triangles, {written.Vertices:N0} vertices: {written.Vif.Length:N0} bytes " +
                      $"(now {vif.Length:N0}). The game keeps {lmp.Name} in memory in every level, so that's " +
                      (grows >= 0 ? $"{grows:N0} bytes more" : $"{-grows:N0} bytes less") + " there." +
                      $"\n\nReplace {entry.Label} with this model? (Its texture, {texName}, stays as it is.)";
        var icon = imported.Body is { LinesUp: false } ? MessageBoxImage.Warning : MessageBoxImage.Question;
        if (MessageBox.Show(_window, summary, "Import Model from glTF", MessageBoxButton.YesNo, icon) != MessageBoxResult.Yes) return;

        var shared = SharedWith(lmp, entry.Label);
        lmp.ReplaceEntry(entry.Label, written.Vif);
        EditApplied();
        ViewModel.Notifications.Success($"New model for {entry.Label}",
            $"{written.Triangles:N0} triangles from {string.Join(", ", imported.Objects)}. " +
            (shared.Count > 0 ? $"{string.Join(", ", shared)} shared its bytes and keeps the old model. " : "") + PendingArchive);
        Reselect(entry);
    }

    // ───────────────────────────── recolour, reshape, copy ─────────────────────────────

    public void RecolourHeld(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        if (HeldLook(lmp, entry.Label) is not { } look) return;
        var vif = GetEntryBytes(lmp, look.Model);
        if (AppearanceEditor.Problem(vif, GetEntryBytes(lmp, look.Texture)) is { } problem)
        {
            ViewModel.Notifications.Info($"{look.Texture} can't be recoloured here", problem);
            return;
        }

        var textures = lmp.EffectiveEntryNames().Where(n => n.EndsWith(".tex", StringComparison.OrdinalIgnoreCase))
            .Select(n => HeldLook(lmp, n)).OfType<AppearanceSet>().Where(l => l.Model == look.Model).ToList();
        if (textures.All(t => t.Texture != look.Texture)) textures.Insert(0, look); // a set's shared texture
        var window = new AppearanceEditWindow(look, textures, n => GetEntryBytes(lmp, n), lmp.HasEntry, HeldPlace.For(vif, ViewModel.World?.DataPath))
        {
            Owner = _window
        };
        if (window.ShowDialog() != true || window.Result is not { } result) return;

        if (!result.IsNew)
        {
            var sharing = lmp.EffectiveEntryNames()
                .Where(n => n != look.Model && n.EndsWith(".vif", StringComparison.OrdinalIgnoreCase) && HeldTextureName(lmp, n) == result.Texture)
                .Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            lmp.ReplaceEntry(result.Texture, result.Bytes);
            EditApplied();
            ViewModel.Notifications.Success($"New colours for {Path.GetFileNameWithoutExtension(look.Model)}",
                $"{result.Texture} changed. " + (sharing.Count > 0 ? $"{string.Join(", ", sharing)} use it too. " : "") + PendingArchive);
            Reselect(entry);
            return;
        }

        lmp.AddEntry(result.Texture, result.Bytes);
        EditApplied();
        if (FindArchiveNode(lmp)?.ShowAddedEntry(result.Texture) is { } added) _window.RevealAndSelect(added);
        ViewModel.Notifications.Success($"New texture: {result.Texture}",
            $"To give it to an item, add {look.Model} with {result.Texture} to the model table (Executable Tuning › Items › Models › Add model) " +
            $"and point the item's model (and pickup model) at that row, with Looks 1. {PendingArchive}");
    }

    public void ReshapeHeld(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var tex = HeldTextureName(lmp, entry.Label) is { } texName ? GetEntryBytes(lmp, texName) : null;
        var window = new EquipmentReshapeWindow(entry.Label, GetEntryBytes(lmp, entry.Label), tex, ViewModel.World?.DataPath) { Owner = _window };
        if (window.ShowDialog() != true || window.ResultVif is not { } vif) return;
        lmp.ReplaceEntry(entry.Label, vif);
        EditApplied();
        ViewModel.Notifications.Success($"{entry.Label} reshaped", PendingArchive);
        Reselect(entry);
    }

    public void CopyHeldAsNew(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var stem = Path.GetFileNameWithoutExtension(entry.Label);
        var suggestion = Enumerable.Range(2, 98).Select(i => $"{stem}_{i}.vif")
            .FirstOrDefault(n => !lmp.HasEntry(n) && !lmp.HasEntry(Path.ChangeExtension(n, ".tex"))) ?? $"{stem}_new.vif";
        var nameDialog = new EntryNameDialog(suggestion) { Owner = _window, Title = "Name of the new model" };
        if (nameDialog.ShowDialog() != true) return;

        var vifName = nameDialog.EntryName;
        if (!vifName.EndsWith(".vif", StringComparison.OrdinalIgnoreCase)) vifName += ".vif";
        vifName = vifName.ToLowerInvariant();
        var texName = Path.ChangeExtension(vifName, ".tex");
        if (lmp.HasEntry(vifName) || lmp.HasEntry(texName))
        {
            ViewModel.Notifications.Warning("That name is taken",
                $"{lmp.Name} already has {(lmp.HasEntry(vifName) ? vifName : texName)}: choose another name for the new model.");
            return;
        }

        var sourceTex = HeldTextureName(lmp, entry.Label);
        lmp.AddEntry(vifName, GetEntryBytes(lmp, entry.Label));
        if (sourceTex != null) lmp.AddEntry(texName, GetEntryBytes(lmp, sourceTex));
        EditApplied();

        var node = FindArchiveNode(lmp);
        if (sourceTex != null) node?.ShowAddedEntry(texName);
        if (node?.ShowAddedEntry(vifName) is { } added) _window.RevealAndSelect(added);

        ViewModel.Notifications.Success($"{vifName} is a copy of {entry.Label}",
            (sourceTex != null ? $"With its own texture, {texName} (a copy of {sourceTex}). " : "It has no texture of its own: none was found by name. ") +
            "Change it with Import Model from glTF, Reshape and Recolour. To show it in the game, add it to the model table " +
            $"(Executable Tuning › Items › Models › Add model: {vifName}, {texName}) and point an item's model (and pickup " +
            $"model) at that row, with Looks 1. {PendingArchive}");
    }
}
