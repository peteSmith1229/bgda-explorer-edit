// ═══════════════════════════════════════════════════════════════════════════════
// Which files of an archive make up a character's look: its model, the textures drawn on it, and the low copies the
// game uses from further away.
//
//   • A model's own texture has its name: drunk.vif, drunk.tex.
//   • Costumes are more textures for the same model, under other names: bp_costume2.tex on barpatron.vif, catb.tex on
//     cata.vif, yetibrown.tex on yeti.vif. Nothing in the files pairs them: the size of the picture and the name do.
//   • The game draws a talking character's model "low" + its name (drunk.vif → lowdrunk.vif, lowdrunk.tex) beyond 240
//     units from the camera (FUN_001EEBB0), and a prop's with the props1 patch. A look has to change in both, or the
//     character changes clothes as the camera comes near. Bartley's low files have a name of their own (lowkeeper).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

/// <summary>A texture, the model it is drawn on, and the low copies of both (null when the archive has none).</summary>
public sealed record AppearanceSet(string Model, string Texture, string? LowModel, string? LowTexture)
{
    /// <summary>True when the archive has a low model and a low texture for this look.</summary>
    public bool HasLow => LowModel != null && LowTexture != null;
}

public static class AppearanceFiles
{
    private const string Low = "low";

    /// <summary>Low copies whose names don't come from the detailed file's.</summary>
    private static readonly Dictionary<string, string> LowStems = new(StringComparer.OrdinalIgnoreCase)
    {
        ["shopkeep1"] = "lowkeeper", // BARTLEY.LMP
        ["tor"] = "lowtorr", // TORRGEIR.LMP
        ["dragona"] = "lowdragon" // DRAGON.LMP
    };

    private static string Stem(string name) => name.LastIndexOf('.') is var dot and > 0 ? name[..dot] : name;

    private static bool Is(string name, string extension) => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The look a file of the archive belongs to: for a model, its own texture on it; for a texture, the model it is
    /// drawn on (the detailed one and its texture when the file is a low copy). Null when the archive has no pair for it.
    /// </summary>
    /// <param name="file">The .vif or .tex.</param>
    /// <param name="names">The archive's entries.</param>
    /// <param name="sizeOf">A texture's width and height, or null when it can't be read; only asked for costumes.</param>
    public static AppearanceSet? For(string file, IReadOnlyCollection<string> names, Func<string, (int Width, int Height)?> sizeOf)
    {
        string? Find(string name) => names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        var stem = Stem(file);

        // a low copy stands for its detailed file
        if (Detailed(stem, names) is { } detailed && Find(detailed + (Is(file, ".vif") ? ".vif" : ".tex")) is { } full)
        {
            return For(full, names, sizeOf);
        }

        string? model, texture;
        if (Is(file, ".vif"))
        {
            model = Find(file);
            texture = Find(stem + ".tex");
        }
        else if (Is(file, ".tex"))
        {
            texture = Find(file);
            model = Find(stem + ".vif") ?? CostumeModel(file, names, sizeOf);
        }
        else
        {
            return null;
        }

        if (model == null || texture == null) return null;
        return new AppearanceSet(model, texture, LowOf(model, names), LowOf(texture, names));
    }

    /// <summary>Every look in the archive, in the entries' order: each texture that has a model (low copies left out).</summary>
    public static IReadOnlyList<AppearanceSet> All(IReadOnlyCollection<string> names, Func<string, (int Width, int Height)?> sizeOf) =>
        names.Where(n => Is(n, ".tex") && Detailed(Stem(n), names) == null)
            .Select(n => For(n, names, sizeOf)).OfType<AppearanceSet>().ToList();

    /// <summary>The low copy of a file ("lowdrunk.tex" for "drunk.tex"), or null when the archive has none.</summary>
    public static string? LowOf(string name, IReadOnlyCollection<string> names)
    {
        var stem = Stem(name);
        var extension = name[stem.Length..];
        var low = LowStems.TryGetValue(stem, out var own) ? own : Low + stem;
        return names.FirstOrDefault(n => n.Equals(low + extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The name a low copy of <paramref name="name"/> must have for the game to find it.</summary>
    public static string LowName(string name) => Low + name;

    /// <summary>
    /// A name for another costume like <paramref name="texture"/> that the archive doesn't have yet: "bp_costume9.tex" after
    /// "bp_costume3.tex" when 4 to 8 are there, "drunk_2.tex" after "drunk.tex".
    /// </summary>
    public static string NextCostume(string texture, Func<string, bool> exists)
    {
        var stem = Stem(texture);
        var digits = stem.Length;
        while (digits > 0 && char.IsAsciiDigit(stem[digits - 1])) digits--;
        var numbered = digits < stem.Length && stem.Length - digits < 4;
        var start = numbered ? stem[..digits] : stem + "_";
        for (var n = numbered ? int.Parse(stem[digits..]) + 1 : 2;; n++)
        {
            var name = $"{start}{n}.tex";
            if (!exists(name) && !exists(LowName(name))) return name;
        }
    }

    /// <summary>The detailed file's stem when <paramref name="stem"/> is a low copy's, else null.</summary>
    private static string? Detailed(string stem, IReadOnlyCollection<string> names)
    {
        var own = LowStems.FirstOrDefault(p => p.Value.Equals(stem, StringComparison.OrdinalIgnoreCase)).Key;
        if (own != null) return own;
        if (!stem.StartsWith(Low, StringComparison.OrdinalIgnoreCase) || stem.Length == Low.Length) return null;
        var rest = stem[Low.Length..];
        return names.Any(n => Stem(n).Equals(rest, StringComparison.OrdinalIgnoreCase)) ? rest : null;
    }

    /// <summary>
    /// The model a costume is drawn on: among the models with a texture of their own, one whose texture has the same
    /// size; then one the same width; then the archive's only model. The name that starts most like the costume's wins
    /// among equals (boulderbrown on boulder, yetibrown on yeti).
    /// </summary>
    private static string? CostumeModel(string texture, IReadOnlyCollection<string> names, Func<string, (int Width, int Height)?> sizeOf)
    {
        var models = names.Where(n => Is(n, ".vif") && Detailed(Stem(n), names) == null).ToList();
        if (models.Count == 0 || sizeOf(texture) is not { } size) return null;
        var paired = models.Select(m => (Model: m, Size: names.FirstOrDefault(n => n.Equals(Stem(m) + ".tex", StringComparison.OrdinalIgnoreCase)) is { } own
            ? sizeOf(own) : null)).ToList();

        string? Best(IEnumerable<(string Model, (int, int)? Size)> among) => among
            .OrderByDescending(p => CommonStart(p.Model, texture)).Select(p => p.Model).FirstOrDefault();
        return Best(paired.Where(p => p.Size == size))
               ?? Best(paired.Where(p => p.Size is { } s && s.Width == size.Width))
               ?? (models.Count == 1 ? models[0] : null);
    }

    private static int CommonStart(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(b[n])) n++;
        return n;
    }
}
