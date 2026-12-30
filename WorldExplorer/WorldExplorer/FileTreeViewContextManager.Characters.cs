// ═══════════════════════════════════════════════════════════════════════════════
// The explorer's actions for a character's or a monster's model and its movements (Dark Alliance): out to Blender with the game's bones and back
// (CharacterGltf, AnimationGltf), a copy of it as the far one the game draws from a distance, and what goes with a texture of a new size (CharacterFiles). Held equipment and armour
// have their own (FileTreeViewContextManager.Equipment.cs, .Armour.cs). Every edit is pending until the archive or GOB is saved.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib;
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.Characters;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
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
    /// <summary>The size a model's coordinates are read by when its archive has no texture for it: the same out and back is all that counts.</summary>
    private const int NoTextureSize = 256;

    private static bool IsEquipment(LmpFile lmp) => Path.GetFileNameWithoutExtension(lmp.Name).Equals("EQUIPMNT", StringComparison.OrdinalIgnoreCase);

    private bool IsCharacterEntry(LmpEntryTreeViewModel entry) =>
        ViewModel.EngineVersion == EngineVersion.DarkAlliance && entry.LmpFileProperty is not ClpFile && !entry.IsDeleted && !IsEquipment(entry.LmpFileProperty);

    private void BuildCharacterItems(LmpEntryTreeViewModel entry)
    {
        if (!IsCharacterEntry(entry) || !entry.Label.EndsWith(".vif", StringComparison.OrdinalIgnoreCase) ||
            CharacterGltf.Problem(GetEntryBytes(entry.LmpFileProperty, entry.Label)) != null) return;
        Add("Export Model with Its Bones as glTF (for Blender)…", "Icon.Export", () => ExportCharacterGltf(entry));
        Add("Import Model from glTF…", "Icon.Import", () => ImportCharacterGltf(entry));
        BuildFarCopyItem(entry);
        AddSeparator();
    }

    private void BuildAnimationItems(LmpEntryTreeViewModel entry)
    {
        if (!IsCharacterEntry(entry) || BgdaAnimation.Problem(GetEntryBytes(entry.LmpFileProperty, entry.Label)) != null) return;
        Add("Export Movement with Its Model as glTF (for Blender)…", "Icon.Export", () => ExportMovementGltf(entry));
        Add("Import Movement from glTF…", "Icon.Import", () => ImportMovementGltf(entry));
        if (AnimationSounds.Problem(GetEntryBytes(entry.LmpFileProperty, entry.Label)) == null) Add("Sounds…", "Icon.Play", () => EditSounds(entry));
        AddSeparator();
    }

    /// <summary>Offered on a model or a texture that has no far copy yet and isn't one.</summary>
    private void BuildFarCopyItem(LmpEntryTreeViewModel entry)
    {
        if (!IsCharacterEntry(entry) || LookOf(entry) is not { } look || AppearanceFiles.LowOf(entry.Label, entry.LmpFileProperty.EffectiveEntryNames()) != null ||
            string.Equals(entry.Label, look.LowModel, StringComparison.OrdinalIgnoreCase) || string.Equals(entry.Label, look.LowTexture, StringComparison.OrdinalIgnoreCase)) return;
        Add($"Copy as the Far One ({AppearanceFiles.LowName(entry.Label)})", "Icon.Duplicate", () => CopyAsFar(entry));
    }

    private void CopyAsFar(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var name = AppearanceFiles.LowName(entry.Label);
        lmp.AddSecondName(entry.Label, name);
        EditApplied();
        FindArchiveNode(lmp)?.ShowAddedEntry(name);
        ViewModel.Notifications.Success($"'{name}' added to {lmp.Name}",
            $"The game draws it in place of {entry.Label} beyond {BgdaExecutable.PropModelsNear} units from the camera: for people the heroes can talk to always, for " +
            $"one put in a level as a model with “{BgdaExecutable.PropModelsCardName}” on (Executable Tuning › Enhancements). It needs both a model and a " +
            $"texture. The archive keeps the file once, under both names. {PendingArchive}");
    }

    /// <summary>
    /// Second Name…: the file is found under another name too, without a second copy. For a class of the game that asks for
    /// files by names of its own (Thief1 wants thief_1.vif from thief1.lmp).
    /// </summary>
    public void GiveSecondName(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var nameDialog = new EntryNameDialog(entry.Label) { Owner = _window, Title = $"Second Name of {entry.Label}" };
        if (nameDialog.ShowDialog() != true) return;
        var name = nameDialog.EntryName;
        if (lmp.HasEntry(name))
        {
            ViewModel.Notifications.Warning("Not added", $"{lmp.Name} already has {lmp.AddedEntryName(name)}.");
            return;
        }

        lmp.AddSecondName(entry.Label, name);
        EditApplied();
        if (FindArchiveNode(lmp)?.ShowAddedEntry(name) is { } node) _window.RevealAndSelect(node);
        ViewModel.Notifications.Success($"'{name}' is {entry.Label} too",
            $"The archive keeps the file once, and the game loads it once. Replace either of them later, and they are two files again. {PendingArchive}");
    }

    public void ExportCharacterGltf(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var movements = CharacterFiles.MovementsOf(entry.Label, lmp.EffectiveEntryNames().ToList(), n => GetEntryBytes(lmp, n));
        if (ExportToBlender(lmp, entry.Label, Path.GetFileNameWithoutExtension(entry.Label), movements) is not { } done) return;
        ViewModel.Notifications.Success("Model exported",
            $"{done.Path}\nOpen it in Blender (File › Import › glTF 2.0). Each part of the model is an object (“part 00 …”), those the game only draws for some " +
            "people too: keep the number in its name, its weights on the game's bones and its UVs" + (done.Texture != null ? $" on {done.Texture}" : "") +
            ". Change its shape as you like; a part you delete stays as it was. Then export as glTF (.glb) and use Import Model from glTF." +
            (movements.Count > 0
                ? $" Its {(movements.Count == 1 ? "movement is" : $"{movements.Count:N0} movements are")} in the file too, as {(movements.Count == 1 ? "an action" : "actions")}: Import Movement from glTF, on the .anm, brings one back."
                : "") +
            (done.Texture == null ? " No texture was found for it in the archive, so the file has none." : ""));
    }

    /// <summary>Asks where to, and writes a model with its texture and movements. Null when nothing was written.</summary>
    private (string Path, string? Texture)? ExportToBlender(LmpFile lmp, string model, string name, IReadOnlyList<(string Name, BgdaAnimation Movement)> movements)
    {
        var texName = CharacterFiles.TextureOf(model, lmp.EffectiveEntryNames(), n => TextureSize(lmp, n));
        var size = (texName != null ? TextureSize(lmp, texName) : null) ?? (Width: NoTextureSize, Height: NoTextureSize);
        var path = PromptSavePath(name + ".glb", "glTF Binary|*.glb");
        if (path == null) return null;
        try
        {
            var picture = texName != null ? CharacterFiles.Picture(GetEntryBytes(lmp, texName)) : null;
            File.WriteAllBytes(path, CharacterGltf.Export(model, GetEntryBytes(lmp, model), picture, size.Width, size.Height, movements));
            return (path, texName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            ViewModel.Notifications.Warning("Couldn't export the model", ex.Message);
            return null;
        }
    }

    public void ExportMovementGltf(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var name = Path.GetFileNameWithoutExtension(entry.Label);
        var movement = BgdaAnimation.Read(GetEntryBytes(lmp, entry.Label));
        var models = lmp.EffectiveEntryNames().Where(n => n.EndsWith(".vif", StringComparison.OrdinalIgnoreCase)).Select(n => (Name: n, Vif: GetEntryBytes(lmp, n)))
            .Where(m => CharacterGltf.Problem(m.Vif) == null).Select(m => new AnimationModels.Candidate(m.Name, CharacterFiles.HighestBone(m.Vif) + 1, m.Vif.Length)).ToList();
        if (AnimationModels.Pick(entry.Label, movement.Bones, models) is not { } model)
        {
            ViewModel.Notifications.Warning("Couldn't export the movement", $"{lmp.Name} has no model that {entry.Label} could move ({movement.Bones} bones), and Blender needs one to hang the bones on.");
            return;
        }

        if (ExportToBlender(lmp, model, name, new[] { (name, movement) }) is not { } done) return;
        ViewModel.Notifications.Success("Movement exported",
            $"{done.Path}\nIt has {model}, its bones and the action “{name}”, {movement.Frames:N0} frames at {BgdaAnimation.FramesPerSecond} a second. In Blender set the scene to " +
            $"{BgdaAnimation.FramesPerSecond} frames a second (Output › Format) before importing it (File › Import › glTF 2.0), and keep the numbers at the end of the bones' names. " +
            "Only turns and places can be animated, not sizes. In a loop the last frame is the first again. Then export as glTF (.glb) with Animation ticked, and use " +
            "Import Movement from glTF on the .anm it is for.");
    }

    public void ImportMovementGltf(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var old = GetEntryBytes(lmp, entry.Label);
        if (ChooseGltf($"Choose the glTF file with the movement for {entry.Label}") is not { } chosen) return;
        AnimationImport made;
        try
        {
            var file = File.ReadAllBytes(chosen.Path);
            var names = AnimationGltf.Movements(file);
            var which = AnimationGltf.Pick(names, entry.Label);
            if (which < 0 && names.Count > 0)
            {
                ViewModel.Notifications.Warning("Which movement?",
                    $"The file has {names.Count} movements ({string.Join(", ", names)}) and none is called “{Path.GetFileNameWithoutExtension(entry.Label)}”. Give the one you want that name " +
                    "in Blender (Dope Sheet › Action Editor), or export only that one, and import it again.");
                return;
            }

            made = AnimationGltf.Import(file, which, old, chosen.Neighbour);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or System.Text.Json.JsonException or IOException or
                                       KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            ViewModel.Notifications.Warning("Couldn't import the movement", ex.Message);
            return;
        }

        if (MessageBox.Show(_window, made.Describe() + $"\n\nReplace {entry.Label} with this movement?", "Import Movement from glTF", MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var shared = SharedWith(lmp, entry.Label);
        lmp.ReplaceEntry(entry.Label, made.Anm);
        EditApplied();
        ViewModel.Notifications.Success($"New movement for {entry.Label}",
            (shared.Count > 0 ? $"{string.Join(", ", shared)} shared its bytes and keeps the old movement. " : "") + PendingArchive);
        Reselect(entry);
    }

    /// <summary>Which sounds are heard while an animation plays, and when.</summary>
    private void EditSounds(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var old = GetEntryBytes(lmp, entry.Label);
        var names = lmp.EffectiveEntryNames().ToList();
        var sounds = AnimationSounds.Read(old);
        var frames = BgdaAnimation.Read(old).Frames;
        var window = new AnimationSoundsWindow(entry.Label, frames, sounds,
            names.Where(n => n.EndsWith(".vag", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Append(AnimationSounds.Step).ToList()) { Owner = _window };
        if (window.ShowDialog() != true || window.Sounds.SequenceEqual(sounds)) return;
        var shared = SharedWith(lmp, entry.Label);
        lmp.ReplaceEntry(entry.Label, AnimationSounds.Write(old, window.Sounds));
        EditApplied();
        var notes = AnimationSounds.Notes(window.Sounds, frames, names);
        ViewModel.Notifications.Success($"New sounds for {entry.Label}",
            string.Join(" ", notes) + (notes.Count > 0 ? " " : "") + (shared.Count > 0 ? $"{string.Join(", ", shared)} shared its bytes and keeps the old sounds. " : "") + PendingArchive);
        Reselect(entry);
    }

    /// <summary>Asks for a glTF file; with it, how to load the files a .gltf names beside it. Null when none was chosen.</summary>
    private (string Path, Func<string, byte[]?> Neighbour)? ChooseGltf(string title)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = "glTF Model|*.glb;*.gltf|All Files|*.*" };
        if (dialog.ShowDialog(_window) != true) return null;
        var folder = Path.GetDirectoryName(dialog.FileName) ?? "";
        return (dialog.FileName, relative =>
        {
            var p = Path.GetFullPath(Path.Combine(folder, relative));
            return File.Exists(p) ? File.ReadAllBytes(p) : null;
        });
    }

    public void ImportCharacterGltf(LmpEntryTreeViewModel entry)
    {
        var lmp = entry.LmpFileProperty;
        var vif = GetEntryBytes(lmp, entry.Label);
        var names = lmp.EffectiveEntryNames().ToList();
        var texName = CharacterFiles.TextureOf(entry.Label, names, n => TextureSize(lmp, n));
        var size = (texName != null ? TextureSize(lmp, texName) : null) ?? (Width: NoTextureSize, Height: NoTextureSize);
        if (ChooseGltf($"Choose the glTF model for {entry.Label}") is not { } chosen) return;

        CharacterImport made;
        try
        {
            made = CharacterGltf.Import(File.ReadAllBytes(chosen.Path), entry.Label, vif, size.Width, size.Height, chosen.Neighbour);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or System.Text.Json.JsonException or IOException or
                                       KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            ViewModel.Notifications.Warning("Couldn't import the model", ex.Message);
            return;
        }

        var low = AppearanceFiles.LowOf(entry.Label, names);
        var question = made.Describe() + $" It was {vif.Length:N0}." +
                       (texName != null ? $"\n\nIts texture is {texName} ({size.Width} x {size.Height}), which stays as it is." : "") +
                       (low != null ? $"\n\nFrom a distance the game draws {low}, which stays as it is." : "") +
                       $"\n\nReplace {entry.Label} with this model?";
        if (MessageBox.Show(_window, question, "Import Model from glTF", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        var shared = SharedWith(lmp, entry.Label);
        lmp.ReplaceEntry(entry.Label, made.Vif);
        EditApplied();
        ViewModel.Notifications.Success($"New model for {entry.Label}",
            (shared.Count > 0 ? $"{string.Join(", ", shared)} shared its bytes and keeps the old model. " : "") + PendingArchive);
        Reselect(entry);
    }

    /// <summary>
    /// Asks what to do about the models a texture is drawn on when its picture has a new size. False: don't import it. <paramref name="models"/> gets
    /// the models with their coordinates changed, <paramref name="note"/> what to tell the user after.
    /// </summary>
    private bool AskAboutNewSize(LmpEntryTreeViewModel entry, (int Width, int Height) old, (int Width, int Height) now, List<(string Name, byte[] Vif)> models,
        out string note)
    {
        var lmp = entry.LmpFileProperty;
        note = "";
        var plan = CharacterFiles.Resize(entry.Label, now, lmp.EffectiveEntryNames().ToList(), n => TextureSize(lmp, n), IsEquipment(lmp));
        var sizes = $"The picture is {now.Width} x {now.Height} and {entry.Label} is {old.Width} x {old.Height}.";
        if (plan.Models.Count == 0)
        {
            return MessageBox.Show(_window,
                sizes + "\n\nThe game places most pictures by the pixel, and this archive has no model for this one that could be changed to go with it. In a menu a " +
                "picture of another size will be cut off or out of place.\n\nImport it all the same?",
                "Import PNG", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        var list = string.Join(", ", plan.Models);
        var rest = plan.OtherTextures.Count == 0 ? "" : $"{string.Join(", ", plan.OtherTextures)} {(plan.OtherTextures.Count == 1 ? "is" : "are")} drawn on {list} too and " +
                                                        $"must be {now.Width} x {now.Height} as well: import a bigger picture for each.";
        if (plan.AlreadyFit)
        {
            note = $"{list} already goes by a texture of this size. {rest}";
            return true;
        }

        var answer = MessageBox.Show(_window,
            sizes + $"\n\nA model places its texture by the pixel. Change the texture coordinates of {list} to go with the new size?\n\n" +
            "Yes: they are multiplied by the difference (right for the same picture, bigger or smaller).\n" +
            "No: only the texture changes (right when the model has been changed already)." + (rest.Length > 0 ? "\n\n" + rest : ""),
            "Import PNG", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.Yes)
        {
            foreach (var model in plan.Models)
            {
                models.Add((model, CharacterGltf.ScaleUvs(GetEntryBytes(lmp, model), (double)now.Width / old.Width, (double)now.Height / old.Height)));
            }

            note = $"The texture coordinates of {list} changed with it. ";
        }

        note += rest;
        return true;
    }
}
