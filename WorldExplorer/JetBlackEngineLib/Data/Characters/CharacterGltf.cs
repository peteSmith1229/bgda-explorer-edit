// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Characters/CharacterGltf.cs
//
// A character's or a monster's model to Blender and back, as glTF: any model whose vertices the bones move (drunk.vif, barpatron.vif,
// woman2.vif). Armour (ArmorGltf) and held weapons (HeldGltf) have their own, on the same glTF and model writer.
//
// Such a model has up to 31 meshes, its parts: the body, hair, hats, a tankard. Which are drawn is the header's (VifMeshOptions). In the glTF
// each is an object, "part 00", "part 01 …", all of them on one skin of the game's 64 bones. The models hold no skeleton, that is in the .anm
// files: with some of those the bones are as they have them (AnimationGltf brings a movement back), else each is at the middle of what it moves.
// Coming back, an object goes by the number in its name; a part the file doesn't have stays as it was. Any shape will do: new vertices without
// weights take the nearest old vertex's.
//
// Texture coordinates are in the texture's own pixels, so they are read against its size as it is now. To make a texture bigger, export the
// model, import the bigger picture, then import the model: or have the model's coordinates scaled (ScaleUvs) with the picture.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Models;

namespace JetBlackEngineLib.Data.Characters;

/// <summary>What importing a character's model gave.</summary>
public sealed class CharacterImport
{
    internal CharacterImport(byte[] vif, IReadOnlyList<Part> parts) => (Vif, Parts) = (vif, parts);

    /// <summary>A part's triangles before and now, and whether the file had it.</summary>
    public sealed record Part(string Name, int Before, int Now, bool Changed);

    public byte[] Vif { get; }
    public IReadOnlyList<Part> Parts { get; }

    /// <summary>Vertices without weights, which took the nearest old vertex's.</summary>
    public int WeightsFromOldModel { get; internal init; }

    /// <summary>Objects left out, with why.</summary>
    public IReadOnlyList<string> Skipped { get; internal init; } = Array.Empty<string>();

    /// <summary>What was read, for the question before it goes in.</summary>
    public string Describe()
    {
        var changed = Parts.Where(p => p.Changed).ToList();
        var lines = new List<string>
        {
            $"{changed.Count} of the model's {Parts.Count} part{(Parts.Count == 1 ? "" : "s")}: " +
            string.Join(", ", changed.Select(p => $"{p.Name} ({p.Before:N0} to {p.Now:N0} triangles)")) + "."
        };
        var kept = Parts.Where(p => !p.Changed).Select(p => p.Name).ToList();
        if (kept.Count > 0) lines.Add($"Not in the file, so they stay as they are: {string.Join(", ", kept)}.");
        if (WeightsFromOldModel > 0) lines.Add($"{WeightsFromOldModel:N0} vertices had no weights and move as the nearest one of the old model does.");
        if (Skipped.Count > 0) lines.Add($"Left out: {string.Join(", ", Skipped)}.");
        lines.Add($"The model is {Vif.Length:N0} bytes.");
        return string.Join("\n", lines);
    }
}

public static class CharacterGltf
{
    /// <summary>Why a model can't be taken out and brought back, or null when it can: it must be moved by bones and drawn as the game's characters are.</summary>
    public static string? Problem(byte[] vif)
    {
        try
        {
            if (ArmorModel.Problem(vif) is { } problem) return problem;
            var model = new ArmorModel(vif);
            if (model.Chunks.Count == 0) return "The model has nothing in it.";
            return model.Chunks.Any(c => c.Program is not (66 or 68)) ? "The game draws this model in a way WorldExplorer can't write." : null;
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or InvalidDataException or OverflowException)
        {
            return "The model isn't laid out as the game's characters are.";
        }
    }

    /// <summary>A part's object name: "part 19 tankard", or "part 03" when what it is isn't known.</summary>
    public static string PartName(int mesh, VifMeshOptions? options)
    {
        var name = options?.MeshName(mesh) ?? "";
        return $"part {mesh:00}" + (name.Length == 0 || name == $"mesh {mesh}" ? "" : " " + name);
    }

    /// <summary>
    /// The model as a .glb: every part an object, those the game doesn't draw by default too (hats and hair to swap). <paramref name="rgba"/> is its
    /// texture's picture (null: none), of the size its coordinates go by. With <paramref name="movements"/>, animations of the model with one skeleton, the
    /// bones are that skeleton's and the file has each of them.
    /// </summary>
    public static byte[] Export(string modelName, byte[] vif, byte[]? rgba, int textureWidth, int textureHeight,
        IReadOnlyList<(string Name, BgdaAnimation Movement)>? movements = null)
    {
        if (Problem(vif) is { } problem) throw new InvalidDataException(problem);
        var model = new ArmorModel(vif);
        var options = VifMeshOptions.Read(vif, modelName);
        var parts = new List<ArmorGltf.Part>();
        for (var k = 0; k < model.MeshCount; k++)
        {
            var mesh = ArmorMesh.FromModel(model, k);
            if (mesh.Triangles.Count > 0) parts.Add(new ArmorGltf.Part(PartName(k, options), mesh, rgba, textureWidth, textureHeight));
        }

        var note = $"{modelName}: change the parts' shape as you like, keep their names' numbers, weight them to the game's bones and keep their UVs on this " +
                   "texture. Export with the armature at 0, unturned and unscaled.";
        return ArmorGltf.Write(parts, ArmorGltf.BoneCentres(parts.Select(p => p.Mesh)), note, movements);
    }

    /// <summary>
    /// The model with the shapes a glTF file has for its parts, their texture coordinates read against a texture of <paramref name="textureWidth"/> x
    /// <paramref name="textureHeight"/>. <paramref name="external"/> loads a .gltf's other files. Throws <see cref="InvalidDataException"/> or
    /// <see cref="ArgumentException"/> with what's wrong.
    /// </summary>
    public static CharacterImport Import(byte[] file, string modelName, byte[] vif, int textureWidth, int textureHeight, Func<string, byte[]?>? external = null)
    {
        if (Problem(vif) is { } problem) throw new InvalidDataException(problem);
        var model = new ArmorModel(vif);
        var options = VifMeshOptions.Read(vif, modelName);
        var old = Enumerable.Range(0, model.MeshCount).Select(k => ArmorMesh.FromModel(model, k)).ToList();
        var whole = new ArmorMesh();
        foreach (var mesh in old) whole.Vertices.AddRange(mesh.Vertices);

        // a model of one part takes the file's objects whatever they are called
        var one = model.MeshCount == 1;
        var read = ArmorGltf.Read(file, textureWidth, textureHeight, external, whole, parts: !one);
        var parts = one ? new Dictionary<int, ArmorMesh> { [0] = read.Mesh } : read.Parts.Where(p => p.Value.Triangles.Count > 0).ToDictionary(p => p.Key, p => p.Value);
        if (parts.Keys.FirstOrDefault(k => k >= model.MeshCount, -1) is var beyond and >= 0)
            throw new InvalidDataException($"The file has a part {beyond:00}; {modelName} has parts 00 to {model.MeshCount - 1:00}. A model can't gain parts: join new objects to one it has.");

        var made = ArmorModelWriter.WriteMeshes(Enumerable.Range(0, model.MeshCount).Select(k => parts.GetValueOrDefault(k)).ToList(), vif);
        if (ArmorModel.Problem(made.Vif) is { } wrong) throw new InvalidDataException("The model that came out isn't right: " + wrong);
        return new CharacterImport(made.Vif, old.Select((mesh, k) =>
            new CharacterImport.Part(PartName(k, options), mesh.Triangles.Count, parts.TryGetValue(k, out var now) ? now.Triangles.Count : mesh.Triangles.Count, parts.ContainsKey(k))).ToList())
        {
            WeightsFromOldModel = read.WeightsFromWearer,
            Skipped = read.Skipped
        };
    }

    /// <summary>
    /// The model with its texture coordinates multiplied, for a texture that has grown or shrunk. Everything else stays byte for byte. Throws
    /// <see cref="ArgumentException"/> when one would be out of range (2,047 pixels).
    /// </summary>
    public static byte[] ScaleUvs(byte[] vif, double across, double down)
    {
        if (Problem(vif) is { } problem) throw new InvalidDataException(problem);
        var model = new ArmorModel(vif);
        var scaled = (byte[])vif.Clone();
        foreach (var chunk in model.Chunks)
        {
            for (var i = 0; i < 2 * chunk.UvCount; i++)
            {
                var at = chunk.Uvs + 2 * i;
                var value = Math.Round(BitConverter.ToInt16(vif, at) * (i % 2 == 0 ? across : down));
                if (value is < short.MinValue or > short.MaxValue) throw new ArgumentException("The model's texture coordinates would be out of range.");
                BitConverter.TryWriteBytes(scaled.AsSpan(at, 2), (short)value);
            }
        }

        return scaled;
    }
}
