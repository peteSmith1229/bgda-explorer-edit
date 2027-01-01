using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>A part of somebody in a cutscene: what is drawn with one texture.</summary>
/// <param name="Name">Where the texture is from ("karne.lmp/karne.tex"): the same for everybody who has it.</param>
public sealed record CutscenePart(PosedModel Model, string Name, byte[] Texture);

/// <summary>What the people and the things of a cutscene are drawn with.</summary>
public static class CutsceneModels
{
    /// <summary>The clothes a new hero wears, by their entries in ARMOR.YAK: body, boots and gloves.</summary>
    private static readonly int[] Clothes = { 0, 1, 2 };

    /// <summary>
    /// The parts of a member of the cast, or none with a <paramref name="problem"/> when a file is missing or can't be read.
    /// </summary>
    /// <param name="armour">ARMOR.YAK, for the clothes of the heroes' stand-ins; without it they wear nothing but their underwear.</param>
    public static IReadOnlyList<CutscenePart> Of(CutsceneMember member, CutsceneFiles files, YakFile? armour, out string? problem)
    {
        problem = null;
        var parts = new List<CutscenePart>();
        if (member.Model is not { } model) return parts;
        try
        {
            if (member.Character?.Hero is { } hero)
            {
                AddHero(parts, hero, model.Archive, files, armour);
            }
            else if (files.Bytes(model.Archive, model.Model) is { } vif)
            {
                var meshes = VifMeshOptions.Read(vif, model.Model)?.MeshesFor(member.Options) ?? ulong.MaxValue;
                Add(parts, vif, meshes, model.Archive, model.Texture, files.Bytes(model.Archive, model.Texture));
            }

            if (parts.Count == 0)
            {
                problem = files.Archive(model.Archive) == null
                    ? $"{member.Name} isn't shown: {model.Archive.ToUpperInvariant()} is neither in the level nor in the game's data folder (Settings)."
                    : $"{member.Name} isn't shown: {model.Archive} has no {model.Model} with its texture.";
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidOperationException or KeyNotFoundException)
        {
            parts.Clear();
            problem = $"{member.Name} isn't shown: {model.Model} can't be read ({ex.Message}).";
        }

        return parts;
    }

    private static void AddHero(List<CutscenePart> parts, int hero, string archive, CutsceneFiles files, YakFile? armour)
    {
        var (_, body, hair) = ArmorWearer.Files(hero);
        if (files.Bytes(archive, body + ".vif") is not { } bodyVif) return;
        ulong hidden = 0;
        foreach (var entry in Clothes)
        {
            if (armour == null || entry >= armour.EntryCount) continue;
            var piece = armour.GetChild(entry, hero);
            if (piece.Vif.Length < 0x30 || ArmorModel.Problem(piece.Vif) != null) continue;
            hidden |= BitConverter.ToUInt64(piece.Vif, 0);
            Add(parts, piece.Vif, ulong.MaxValue, "armor.yak", $"{entry}.{hero}", piece.Tex);
        }

        if (files.Bytes(archive, hair + ".vif") is { Length: >= 0x30 } hairVif)
        {
            hidden |= BitConverter.ToUInt64(hairVif, 0);
            Add(parts, hairVif, ulong.MaxValue, archive, hair + ".tex", files.Bytes(archive, hair + ".tex"));
        }

        Add(parts, bodyVif, ~hidden, archive, body + ".tex", files.Bytes(archive, body + ".tex"));
    }

    private static void Add(List<CutscenePart> parts, byte[] vif, ulong meshes, string archive, string name, byte[]? texture)
    {
        if (texture is not { Length: >= 4 }) return;
        var model = PosedModel.Read(vif, BitConverter.ToUInt16(texture, 0), BitConverter.ToUInt16(texture, 2), meshes);
        if (model.Points > 0) parts.Add(new CutscenePart(model, archive + "/" + name, texture));
    }
}
