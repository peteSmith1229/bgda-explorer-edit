namespace JetBlackEngineLib.Data.World;

/// <summary>
/// How a Dark Alliance level piece puts its texture on screen. The piece's
/// flags pick one of these in the game's draw routine (FUN_0014b660, PAL),
/// and the same texel means something different in each.
/// </summary>
public enum WorldTextureLook
{
    /// <summary>The colours as stored, with no light applied (and every other game).</summary>
    Flat,

    /// <summary>
    /// An ordinary piece: the texel's alpha is how dark it is. The game draws
    /// colour x (1 - alpha/128), so this is where a level's painted light and
    /// shadow live.
    /// </summary>
    Shaded,

    /// <summary>
    /// Flag 0x10: drawn in two layers, and the texel's alpha is how much of
    /// the layer underneath shows through as a sheen. The colour goes on in
    /// full; its shading is painted into the colour itself.
    /// </summary>
    Glossy,

    /// <summary>Flags 0x10 and 0x400: glossy, with texels cut away as in <see cref="Cutout"/>.</summary>
    GlossyCutout,

    /// <summary>Flag 0x200: the texel's alpha is how see-through it is.</summary>
    Blended,

    /// <summary>
    /// Flag 0x400: as <see cref="Blended"/>, and a texel whose alpha reaches
    /// <see cref="BgdaWorldLight.CutoutAlpha"/> isn't drawn at all (leaves, grass, railings).
    /// </summary>
    Cutout,
}

/// <summary>
/// The light and shadow painted into a Dark Alliance level's textures.
///
/// A level has no lights of its own for its scenery: each piece's texture was
/// painted with the light already on it, which is why two copies of one model
/// carry different textures. The colour holds the surface and the alpha holds
/// how dark it is - the game sets the blend to colour x (1 - alpha/128) for an
/// ordinary piece. Read as plain opacity, as every other texture is, that
/// alpha makes the lit parts see-through and the shadows solid; ignored, it
/// leaves every surface evenly lit with the shadows missing.
/// </summary>
public static class BgdaWorldLight
{
    /// <summary>
    /// Draw Dark Alliance level textures as the game lights them. The
    /// "Show a level's painted light and shadow" setting; on unless turned off.
    /// </summary>
    public static bool Show = true;

    /// <summary>
    /// How much the game brightens a texel on top of the texture's own light.
    /// Matched by eye against the running game (Cellar 1); the game adds its
    /// moving lights - torches, spells - on top of this, which a still view
    /// doesn't have.
    /// </summary>
    public const int Brightness = 2;

    /// <summary>The game's alpha test for flag 0x400: a texel is drawn only while its alpha is below this.</summary>
    public const int CutoutAlpha = 0x2F;

    /// <summary>Which look the game gives a piece with these flags (the low 16 bits of the element's flags).</summary>
    public static WorldTextureLook LookFor(EngineVersion engineVersion, int elementFlags)
    {
        if (!Show || engineVersion != EngineVersion.DarkAlliance) return WorldTextureLook.Flat;

        // Water (0x80) and pieces drawn from a model file (0x800) go through
        // routines of their own, which this doesn't describe.
        if ((elementFlags & 0x880) != 0) return WorldTextureLook.Flat;

        var cutout = (elementFlags & 0x400) != 0;
        if ((elementFlags & 0x10) != 0) return cutout ? WorldTextureLook.GlossyCutout : WorldTextureLook.Glossy;
        if (cutout) return WorldTextureLook.Cutout;
        return (elementFlags & 0x200) != 0 ? WorldTextureLook.Blended : WorldTextureLook.Shaded;
    }

    /// <summary>
    /// The colour to draw for one texel, as 0xAARRGGBB with straight alpha.
    /// <paramref name="opaque"/> is the "Force opaque" setting: with it on,
    /// see-through and cut-away texels are drawn solid, as they'd look over black.
    /// Not for <see cref="WorldTextureLook.Flat"/>, which keeps the stored colour.
    /// </summary>
    public static int Argb(byte r, byte g, byte b, byte a, WorldTextureLook look, bool opaque)
    {
        // The PS2 counts alpha to 0x80, not 0xFF.
        var dark = Math.Min((int)a, 0x80);
        var light = 0x80 - dark;

        switch (look)
        {
            case WorldTextureLook.Glossy:
                return Pack(0xFF, r, g, b, 0x80);

            case WorldTextureLook.GlossyCutout:
                return Pack(opaque || dark < CutoutAlpha ? 0xFF : 0, r, g, b, 0x80);

            case WorldTextureLook.Blended:
            case WorldTextureLook.Cutout:
                if (opaque) return Pack(0xFF, r, g, b, light);
                if (look == WorldTextureLook.Cutout && dark >= CutoutAlpha) return Pack(0, r, g, b, 0x80);
                return Pack(Math.Min(light * 2, 0xFF), r, g, b, 0x80);

            default:
                return Pack(0xFF, r, g, b, light);
        }
    }

    private static int Pack(int alpha, byte r, byte g, byte b, int light)
    {
        return (alpha << 24) | (Lit(r, light) << 16) | (Lit(g, light) << 8) | Lit(b, light);
    }

    private static int Lit(byte colour, int light)
    {
        return Math.Min(colour * Brightness * light / 0x80, 0xFF);
    }
}
