using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The light and shadow painted into a Dark Alliance level's textures (<see cref="BgdaWorldLight"/>): which
/// look a piece's flags give it, what a texel comes out as, and - on the stock CELLAR1.GOB and CELLAR1.TEX in
/// Test_files, skipped when they are not there - that the decoder draws a texture as worked out separately in
/// Python from the same files.
/// </summary>
[TestFixture]
public class BgdaWorldLightTests
{
    private static int Argb(int r, int g, int b, int a, WorldTextureLook look, bool opaque = true) =>
        BgdaWorldLight.Argb((byte)r, (byte)g, (byte)b, (byte)a, look, opaque);

    private static uint Colour(int alpha, int r, int g, int b) => (uint)((alpha << 24) | (r << 16) | (g << 8) | b);

    [Test]
    public void LookFor_FollowsThePiecesFlags()
    {
        var da = EngineVersion.DarkAlliance;
        Assert.That(BgdaWorldLight.LookFor(da, 0x0000), Is.EqualTo(WorldTextureLook.Shaded));
        Assert.That(BgdaWorldLight.LookFor(da, 0x0041), Is.EqualTo(WorldTextureLook.Shaded), "turn flags don't matter");
        Assert.That(BgdaWorldLight.LookFor(da, 0x0010), Is.EqualTo(WorldTextureLook.Glossy));
        Assert.That(BgdaWorldLight.LookFor(da, 0x0410), Is.EqualTo(WorldTextureLook.GlossyCutout));
        Assert.That(BgdaWorldLight.LookFor(da, 0x0200), Is.EqualTo(WorldTextureLook.Blended));
        Assert.That(BgdaWorldLight.LookFor(da, 0x0400), Is.EqualTo(WorldTextureLook.Cutout));
        Assert.That(BgdaWorldLight.LookFor(da, 0x0080), Is.EqualTo(WorldTextureLook.Flat), "water");
        Assert.That(BgdaWorldLight.LookFor(da, 0x0800), Is.EqualTo(WorldTextureLook.Flat), "model file");
        Assert.That(BgdaWorldLight.LookFor(EngineVersion.ReturnToArms, 0), Is.EqualTo(WorldTextureLook.Flat));
        Assert.That(BgdaWorldLight.LookFor(EngineVersion.BrotherhoodOfSteel, 0), Is.EqualTo(WorldTextureLook.Flat));
    }

    [Test]
    public void LookFor_IsFlatWhenTheSettingIsOff()
    {
        var was = BgdaWorldLight.Show;
        try
        {
            BgdaWorldLight.Show = false;
            Assert.That(BgdaWorldLight.LookFor(EngineVersion.DarkAlliance, 0), Is.EqualTo(WorldTextureLook.Flat));
            Assert.That(BgdaWorldLight.LookFor(EngineVersion.DarkAlliance, 0x10), Is.EqualTo(WorldTextureLook.Flat));
        }
        finally
        {
            BgdaWorldLight.Show = was;
        }
    }

    [Test]
    public void Shaded_AlphaIsDarkness()
    {
        // No alpha: the colour, brightened. Half alpha: half of that. Full alpha: black.
        Assert.That((uint)Argb(40, 60, 100, 0x00, WorldTextureLook.Shaded), Is.EqualTo(Colour(0xFF, 80, 120, 200)));
        Assert.That((uint)Argb(40, 60, 100, 0x40, WorldTextureLook.Shaded), Is.EqualTo(Colour(0xFF, 40, 60, 100)));
        Assert.That((uint)Argb(40, 60, 100, 0x80, WorldTextureLook.Shaded), Is.EqualTo(Colour(0xFF, 0, 0, 0)));
        Assert.That((uint)Argb(40, 60, 100, 0xFF, WorldTextureLook.Shaded), Is.EqualTo(Colour(0xFF, 0, 0, 0)),
            "alpha past the PS2's 0x80 is still black");

        // A colour can't go past white, and a shaded texel is solid whatever Force opaque says.
        Assert.That((uint)Argb(200, 128, 10, 0, WorldTextureLook.Shaded), Is.EqualTo(Colour(0xFF, 255, 255, 20)));
        Assert.That((uint)Argb(40, 60, 100, 0x40, WorldTextureLook.Shaded, opaque: false),
            Is.EqualTo(Colour(0xFF, 40, 60, 100)));
    }

    [Test]
    public void Glossy_KeepsItsColourWhateverTheAlpha()
    {
        foreach (var alpha in new[] { 0, 0x20, 0x60, 0x80 })
        {
            Assert.That((uint)Argb(40, 60, 100, alpha, WorldTextureLook.Glossy), Is.EqualTo(Colour(0xFF, 80, 120, 200)));
            Assert.That((uint)Argb(40, 60, 100, alpha, WorldTextureLook.Glossy, opaque: false),
                Is.EqualTo(Colour(0xFF, 80, 120, 200)));
        }

        // With a cut-out, the texels the game's alpha test drops go, unless everything is forced solid.
        var below = BgdaWorldLight.CutoutAlpha - 1;
        Assert.That((uint)Argb(40, 60, 100, below, WorldTextureLook.GlossyCutout, opaque: false) >> 24, Is.EqualTo(0xFF));
        Assert.That((uint)Argb(40, 60, 100, BgdaWorldLight.CutoutAlpha, WorldTextureLook.GlossyCutout, opaque: false) >> 24,
            Is.EqualTo(0));
        Assert.That((uint)Argb(40, 60, 100, BgdaWorldLight.CutoutAlpha, WorldTextureLook.GlossyCutout) >> 24,
            Is.EqualTo(0xFF));
    }

    [Test]
    public void Blended_AlphaIsHowSeeThrough()
    {
        // Seen through: the full colour, at the opacity the game blends it with.
        Assert.That((uint)Argb(40, 60, 100, 0x00, WorldTextureLook.Blended, opaque: false), Is.EqualTo(Colour(0xFF, 80, 120, 200)));
        Assert.That((uint)Argb(40, 60, 100, 0x40, WorldTextureLook.Blended, opaque: false), Is.EqualTo(Colour(0x80, 80, 120, 200)));
        Assert.That((uint)Argb(40, 60, 100, 0x80, WorldTextureLook.Blended, opaque: false) >> 24, Is.EqualTo(0));

        // Forced solid: what that blend gives over black.
        Assert.That((uint)Argb(40, 60, 100, 0x40, WorldTextureLook.Blended), Is.EqualTo(Colour(0xFF, 40, 60, 100)));

        // A cut-out drops a texel from the test's threshold up; below it, it blends.
        var at = BgdaWorldLight.CutoutAlpha;
        Assert.That((uint)Argb(40, 60, 100, at, WorldTextureLook.Cutout, opaque: false) >> 24, Is.EqualTo(0));
        Assert.That((uint)Argb(40, 60, 100, at - 1, WorldTextureLook.Cutout, opaque: false) >> 24,
            Is.EqualTo((0x80 - (at - 1)) * 2));
        Assert.That((uint)Argb(40, 60, 100, at, WorldTextureLook.Blended, opaque: false) >> 24,
            Is.EqualTo((0x80 - at) * 2));
    }

    // ── on the game's own files ──

    private static (byte[] World, WorldTexFile Tex) Cellar()
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        var texPath = Path.Combine(dir, "CELLAR1.TEX");
        if (!File.Exists(texPath)) Assert.Ignore("CELLAR1.TEX is not in Test_files.");
        return (BgdaWorldCollisionTests.World(dir, "CELLAR1.GOB"), new WorldTexFile(EngineVersion.DarkAlliance, texPath));
    }

    /// <summary>Where an element's texture cell starts in the .tex file (the table at +0x64 of the level).</summary>
    private static int Chunk(byte[] world, WorldElement element)
    {
        int lowerLeft = BitConverter.ToInt32(world, 0x58), table = BitConverter.ToInt32(world, 0x64);
        var cell = ((element.DataInfo!.TextureDiv - lowerLeft / 100) * 100) + element.DataInfo.TextureMod - lowerLeft % 100;
        return BitConverter.ToInt32(world, table + cell * 8);
    }

    private static long Sum(int[] pixels) =>
        pixels.Sum(p => (long)((p >> 16) & 0xFF) + ((p >> 8) & 0xFF) + (p & 0xFF));

    [Test]
    public void Cellar_ATextureIsDrawnAsWorkedOutInPython()
    {
        var (world, tex) = Cellar();
        var wasOpaque = PalEntry.ForceOpaque;
        try
        {
            PalEntry.ForceOpaque = true;
            var elements = BgdaWorldCollisionTests.Elements(world);

            // Element, the sum of its texture's colours as stored, and the sum as lit: 2 x colour x
            // (128 - alpha) / 128, each channel stopped at 255 - over the 16-pixel blocks the texture fills
            // (elements 0 and 2 leave some of their picture empty). From a separate Python decoder.
            foreach (var (index, stored, lit) in new[] { (0, 5700948L, 2571917L), (1, 1240530L, 849279L), (2, 5628676L, 2419962L) })
            {
                var element = elements[index];
                Assert.That(BgdaWorldLight.LookFor(EngineVersion.DarkAlliance, element.RawFlags),
                    Is.EqualTo(WorldTextureLook.Shaded));
                var chunk = Chunk(world, element);
                var at = chunk + element.DataInfo!.TextureNumber;

                var flat = tex.DecodePixels(at, chunk, WorldTextureLook.Flat, out var width, out var height)!;
                var shaded = tex.DecodePixels(at, chunk, WorldTextureLook.Shaded, out var litWidth, out var litHeight)!;
                Assert.That((litWidth, litHeight), Is.EqualTo((width, height)));
                Assert.That(flat.Length, Is.EqualTo(width * height));
                Assert.That(Sum(flat), Is.EqualTo(stored), $"element {index} as stored");
                Assert.That(Sum(shaded), Is.EqualTo(lit), $"element {index} lit");
                Assert.That(shaded.All(p => p == 0 || (uint)p >> 24 == 0xFF), Is.True,
                    "a shaded texel is solid (0 is a block the texture leaves empty)");
            }
        }
        finally
        {
            PalEntry.ForceOpaque = wasOpaque;
        }
    }

    [Test]
    public void Cellar_EachLookOfATextureIsKeptApart()
    {
        var (world, tex) = Cellar();
        var element = BgdaWorldCollisionTests.Elements(world)[0];
        var chunk = Chunk(world, element);
        var number = element.DataInfo!.TextureNumber;

        var flat = tex.GetBitmap(chunk, number);
        var shaded = tex.GetBitmap(chunk, number, WorldTextureLook.Shaded);
        Assert.That(flat != null && shaded != null, Is.True);
        Assert.That(ReferenceEquals(flat, shaded), Is.False, "the lit picture must not come back for the flat one");
        Assert.That(ReferenceEquals(shaded, tex.GetBitmap(chunk, number, WorldTextureLook.Shaded)), Is.True);
        Assert.That(ReferenceEquals(flat, tex.GetBitmap(chunk, number)), Is.True);
        Assert.That((shaded!.PixelWidth, shaded.PixelHeight), Is.EqualTo((flat!.PixelWidth, flat.PixelHeight)));
    }
}
