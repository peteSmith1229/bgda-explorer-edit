using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WorldExplorer;

// ═══════════════════════════════════════════════════════════════════════════════
// The parts of a model prop (UserParamProp) the game draws: its model's default meshes, and the ones its animMask= picks
// (VifMeshOptions). A bar patron (TMAN2.LMP) without animMask has no hat or tankard; animMask=16385 gives it the tankard and
// the wide-brimmed hat (confirmed in the game, Pete, 2 Dec 2026). The note under the object's properties says which parts it
// has and which values there are; Add Object offers the parts as choices. No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
public static class LevelModelPropCheck
{
    /// <summary>"Tankard" for a known part, "+8: adds mesh 5" for one of a model WorldExplorer doesn't know.</summary>
    public static string PartLabel(VifMeshOptions parts, VifMeshOption option) =>
        option.Name != null ? char.ToUpperInvariant(option.Name[0]) + option.Name[1..] : $"+{option.Value}: {parts.Describe(option)}";

    /// <summary>The parts and their values, as added up for animMask: "1 tankard · 2 short hair (set 1) · …".</summary>
    public static string PartsList(VifMeshOptions parts) =>
        string.Join(" · ", parts.Options.Select(o => $"{o.Value} {parts.Describe(o)}"));

    /// <summary>What the game draws of the model with <paramref name="animMask"/> (null: none given).</summary>
    public static string DrawnText(VifMeshOptions parts, uint? animMask) => animMask is { } mask and not 0
        ? $"With animMask={mask} the game draws {parts.DescribeMeshes(parts.MeshesFor(mask))}."
        : $"Without animMask the game draws only {parts.DescribeMeshes(parts.DefaultMeshes)}.";

    /// <summary>
    /// The parts <paramref name="animMask"/> asks for that a later one takes off again (two hats, two hair sets), or null:
    /// "The cap is taken off again by a later part: pick one hat and one hair set."
    /// </summary>
    public static string? TakenOff(VifMeshOptions parts, uint animMask)
    {
        var drawn = parts.MeshesFor(animMask);
        var gone = parts.Options
            .Where(o => (animMask & o.Value) != 0)
            .Where(o => (o.Show & ~parts.DefaultMeshes) != 0 && (o.Show & ~parts.DefaultMeshes & drawn) == 0)
            .Select(o => o.Name ?? $"+{o.Value}")
            .ToList();
        if (gone.Count == 0) return null;
        var names = gone.Count == 1 ? $"the {gone[0]} is" : $"{string.Join(", ", gone.Take(gone.Count - 1))} and {gone[^1]} are";
        return $"{char.ToUpperInvariant(names[0])}{names[1..]} taken off again by a later part: pick one hat and one hair set.";
    }

    /// <summary>
    /// The model a model prop with <paramref name="properties"/> shows (lump= and model=), from the level's GOB or, when the GOB
    /// doesn't hold the archive, from the disc (<paramref name="dataFolders"/>, as the game loads it); null when it can't be read.
    /// </summary>
    public static VifMeshOptions? FindModel(IReadOnlyList<string> properties, GobFile? gob, IReadOnlyList<string?> dataFolders)
    {
        var lump = First(properties, "lump")?.Trim();
        var model = First(properties, "model")?.Trim();
        if (string.IsNullOrEmpty(lump) || string.IsNullOrEmpty(model)) return null;

        var archive = gob?.Directory.FirstOrDefault(e => e.Key.Equals(lump, StringComparison.OrdinalIgnoreCase)).Value;
        try
        {
            if (archive == null)
            {
                var path = dataFolders.Where(f => !string.IsNullOrWhiteSpace(f))
                    .Select(f => Path.Combine(f!, lump.ToUpperInvariant()))
                    .FirstOrDefault(File.Exists);
                if (path == null) return null;
                var data = File.ReadAllBytes(path);
                archive = new LmpFile(EngineVersion.DarkAlliance, lump, data, 0, data.Length);
            }

            archive.EnsureDirectory();
            var name = archive.EffectiveEntryNames().FirstOrDefault(n => n.Equals(model, StringComparison.OrdinalIgnoreCase));
            var bytes = name == null ? null : archive.GetEntryBytes(name);
            return bytes == null ? null : VifMeshOptions.Read(bytes, name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                       IndexOutOfRangeException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The note for a model prop: which parts the game draws with its animMask, and the values its model offers; null when its
    /// model has no parts to pick (or can't be read) and nothing is wrong with animMask.
    /// </summary>
    public static ItemPropNote? Describe(IReadOnlyList<string> properties, GobFile? gob, IReadOnlyList<string?> dataFolders)
    {
        var problems = new List<string>(LevelObjects.AnimMaskUnread(properties));
        var parts = FindModel(properties, gob, dataFolders);
        var animMask = LevelObjects.AnimMaskValue(properties);
        if (parts == null || parts.Options.Count == 0)
        {
            return problems.Count == 0 && animMask is null or 0
                ? null
                : new ItemPropNote(parts == null
                        ? "animMask= picks which parts of the model are drawn."
                        : "Its model has no parts to pick, so animMask= changes nothing.",
                    problems.Count == 0 ? null : string.Join(" ", problems));
        }

        if (animMask is { } mask && mask != 0)
        {
            var unknown = parts.UnknownBits(mask);
            if (unknown != 0)
                problems.Add($"animMask={mask} has bits that are no part of this model ({unknown}): leave them out.");
            if (TakenOff(parts, mask) is { } off) problems.Add(off);
        }

        return new ItemPropNote(
            $"{DrawnText(parts, animMask)} Its parts, to add up for animMask=: {PartsList(parts)}.",
            problems.Count == 0 ? null : string.Join(" ", problems));
    }

    /// <summary>The first property named exactly <paramref name="key"/>, its value; null when there is none.</summary>
    private static string? First(IEnumerable<string> properties, string key)
    {
        foreach (var property in properties)
        {
            if (property.Length > key.Length && property.StartsWith(key, StringComparison.Ordinal) && property[key.Length] == '=')
                return property[(key.Length + 1)..];
        }

        return null;
    }
}
