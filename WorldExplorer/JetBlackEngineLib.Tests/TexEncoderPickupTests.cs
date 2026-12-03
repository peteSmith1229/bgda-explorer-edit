using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Textures;
using System;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Import PNG into EQUIPMNT.LMP's textures (the items' models): 16-colour textures the game sends as 16-colour pixels, and
/// the game's alpha kept for a picture exported with Force Opaque. Against Test_files/EQUIPMNT.LMP (skipped when it is not
/// there).
/// </summary>
[TestFixture]
public class TexEncoderPickupTests
{
    private LmpFile? _equipment;

    [OneTimeSetUp]
    public void FindEquipment()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "EQUIPMNT.LMP"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/EQUIPMNT.LMP was not found above the test directory.");
        var bytes = File.ReadAllBytes(Path.Combine(dir!.FullName, "Test_files", "EQUIPMNT.LMP"));
        _equipment = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", bytes, 0, bytes.Length);
        _equipment.ReadDirectory();
    }

    /// <summary>The texture's pixels as the viewer shows them, with or without Force Opaque.</summary>
    private static byte[] Pixels(byte[] tex, bool opaque)
    {
        var was = PalEntry.ForceOpaque;
        PalEntry.ForceOpaque = opaque;
        try
        {
            var bmp = TexDecoder.Decode(tex)!;
            var pixels = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
            bmp.CopyPixels(pixels, bmp.PixelWidth * 4, 0);
            return pixels;
        }
        finally
        {
            PalEntry.ForceOpaque = was;
        }
    }

    /// <summary>Exported with Force Opaque (the default) and imported again.</summary>
    private static byte[] RoundTrip(byte[] tex)
    {
        var was = PalEntry.ForceOpaque;
        PalEntry.ForceOpaque = true;
        try
        {
            return TexEncoder.Encode(tex, TexDecoder.Decode(tex)!);
        }
        finally
        {
            PalEntry.ForceOpaque = was;
        }
    }

    [TestCase("pickup_leather_body.tex")]
    [TestCase("pickup_leather_boots.tex")]
    [TestCase("pickup_leather_gloves.tex")]
    [TestCase("pickup_leather_helmet.tex")]
    [TestCase("pickup_chain_body.tex")]
    [TestCase("potionmana.tex")]
    public void PickupTextures_ComeBackAsTheyWere(string name)
    {
        var tex = _equipment!.GetEntryBytes(name)!;
        Assert.That(TexEncoder.CanEncodeInto(tex), Is.True);
        var back = RoundTrip(tex);
        Assert.That(back.Length, Is.EqualTo(tex.Length));
        Assert.That(Pixels(back, opaque: true), Is.EqualTo(Pixels(tex, opaque: true)), "the colours");
        Assert.That(Pixels(back, opaque: false), Is.EqualTo(Pixels(tex, opaque: false)), "and the game's alpha (1 for solid, more for the shine)");
    }

    [Test]
    public void EveryEquipmentTexture_KeepsItsColours()
    {
        var names = _equipment!.Directory.Keys.Where(k => k.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.That(names.Count, Is.GreaterThan(100));
        foreach (var name in names)
        {
            var tex = _equipment.GetEntryBytes(name)!;
            var back = RoundTrip(tex);
            Assert.That(back.Length, Is.EqualTo(tex.Length), name);
            Assert.That(Pixels(back, opaque: true), Is.EqualTo(Pixels(tex, opaque: true)), name);
        }
    }

    [Test]
    public void ANewOpaqueColour_IsSolidInTheGame()
    {
        var tex = _equipment!.GetEntryBytes("pickup_leather_gloves.tex")!;
        var was = PalEntry.ForceOpaque;
        PalEntry.ForceOpaque = true;
        byte[] back;
        try
        {
            var bmp = TexDecoder.Decode(tex)!;
            var pixels = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
            bmp.CopyPixels(pixels, bmp.PixelWidth * 4, 0);
            for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)200, (byte)40, (byte)10);
            back = TexEncoder.Encode(tex, Bitmap(bmp.PixelWidth, bmp.PixelHeight, pixels));
        }
        finally
        {
            PalEntry.ForceOpaque = was;
        }

        // the palette is the 16 words before the pixels' GIF data; every entry used is the new colour, alpha 0 (nothing behind added)
        var pixelsBack = Pixels(back, opaque: false);
        Assert.That(Enumerable.Range(0, pixelsBack.Length / 4).All(i => pixelsBack[i * 4 + 3] == 0 && pixelsBack[i * 4 + 2] == 10 && pixelsBack[i * 4] == 200),
                    Is.True, "PalEntry shows alpha 0 for 0 (TexDecoder's opacity view); the game draws 0 solid");
    }

    private static System.Windows.Media.Imaging.BitmapSource Bitmap(int w, int h, byte[] bgra) =>
        System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, bgra, w * 4);
}
