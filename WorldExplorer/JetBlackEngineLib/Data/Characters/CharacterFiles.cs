// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Characters/CharacterFiles.cs
//
// Which files of an archive have to change together when a character's model or a texture of one gets a new shape or size (AppearanceFiles says
// which belong together). A model places its textures by the pixel: when one grows, the model's texture coordinates have to grow with it, and so do
// the other textures drawn on that model (its costumes).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Equipment;

namespace JetBlackEngineLib.Data.Characters;

/// <summary>What else a texture's new size touches.</summary>
/// <param name="Models">The models the texture is drawn on; none when the archive has none for it.</param>
/// <param name="AlreadyFit">True when another texture of theirs has the new size already: the models have been changed for it.</param>
/// <param name="OtherTextures">The other textures drawn on them that don't have the new size.</param>
public sealed record TextureResize(IReadOnlyList<string> Models, bool AlreadyFit, IReadOnlyList<string> OtherTextures);

public static class CharacterFiles
{
    private static bool Is(string name, string extension) => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What changes with <paramref name="texture"/> when it goes to <paramref name="size"/>. <paramref name="sizeOf"/> gives a texture's size as it is
    /// now, before the change.
    /// </summary>
    /// <param name="held">True for EQUIPMNT.LMP, whose sets of models share a texture and are named otherwise.</param>
    public static TextureResize Resize(string texture, (int Width, int Height) size, IReadOnlyCollection<string> names,
        Func<string, (int Width, int Height)?> sizeOf, bool held = false)
    {
        if (held)
        {
            bool Exists(string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);
            return new TextureResize(names.Where(n => Is(n, ".vif") &&
                string.Equals(HeldTexture.NameFor(n, Exists), texture, StringComparison.OrdinalIgnoreCase)).ToList(), false, Array.Empty<string>());
        }

        if (AppearanceFiles.For(texture, names, sizeOf) is not { } look) return new TextureResize(Array.Empty<string>(), false, Array.Empty<string>());

        // a far copy's costumes are the far copies of the model's costumes
        var far = string.Equals(look.LowTexture, texture, StringComparison.OrdinalIgnoreCase);
        var model = far ? look.LowModel : look.Model;
        if (model == null) return new TextureResize(Array.Empty<string>(), false, Array.Empty<string>());
        var others = AppearanceFiles.All(names, sizeOf).Where(l => l.Model == look.Model).Select(l => far ? l.LowTexture : l.Texture).OfType<string>()
            .Where(t => !t.Equals(texture, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        return new TextureResize(new[] { model }, others.Any(t => sizeOf(t) == size), others.Where(t => sizeOf(t) != size).ToList());
    }

    /// <summary>
    /// The texture a model's coordinates go by: its own, or the first costume that is drawn on it, or for a far copy without a texture by its name the
    /// far copy of the model's. Null when the archive has none.
    /// </summary>
    public static string? TextureOf(string model, IReadOnlyCollection<string> names, Func<string, (int Width, int Height)?> sizeOf)
    {
        if (names.FirstOrDefault(n => n.Equals(model[..^4] + ".tex", StringComparison.OrdinalIgnoreCase)) is { } own) return own;
        foreach (var look in AppearanceFiles.All(names, sizeOf))
        {
            if (look.Model.Equals(model, StringComparison.OrdinalIgnoreCase)) return look.Texture;
            if (string.Equals(look.LowModel, model, StringComparison.OrdinalIgnoreCase) && look.LowTexture != null) return look.LowTexture;
        }

        return null;
    }

    /// <summary>A texture's picture as R, G, B, A, or null when it is of a kind that can't be read here.</summary>
    public static byte[]? Picture(byte[] tex) =>
        ArmorTexture.Problem(tex) == null ? new ArmorTexture(tex).ToRgba() : HeldTexture.Problem(tex) == null ? new HeldTexture(tex).ToRgba() : null;
}
