using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.Textures.Logo;
using System;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// A background of one's own on the language menu: the title lifted as a layer (<see cref="TitleLayer"/>), the
/// picture fitted and cut to 256 colours (<see cref="MenuPicture"/>, <see cref="PaletteQuantizer"/>) and written
/// into langmenu.tex. Needs LANGMENU.LMP in Test_files (and FRONTEND.LMP for the title copied from the main menu).
/// </summary>
[TestFixture]
public class MenuPictureTests
{
    private static LogoTextEditor PreparedStockEditor()
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), "LANGMENU.LMP");
        if (!File.Exists(path)) Assert.Ignore("LANGMENU.LMP is not in Test_files.");
        var bytes = File.ReadAllBytes(path);
        var tex = new LmpFile(EngineVersion.DarkAlliance, "LANGMENU.LMP", bytes, 0, bytes.Length).GetEntryBytes("langmenu.tex")!;
        var editor = LogoTextEditor.TryCreate("langmenu.tex", tex)!;
        Assert.That(editor.IsStock, Is.True);
        editor.Prepare();
        return editor;
    }

    /// <summary>title.tex from FRONTEND.LMP: the main menu's title, which the language menu's is a copy of.</summary>
    private static byte[] MainMenuTitle()
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), "FRONTEND.LMP");
        if (!File.Exists(path)) Assert.Ignore("FRONTEND.LMP is not in Test_files.");
        var bytes = File.ReadAllBytes(path);
        return new LmpFile(EngineVersion.DarkAlliance, "FRONTEND.LMP", bytes, 0, bytes.Length).GetEntryBytes("title.tex")!;
    }

    // Deep inside the D (between the red crescent and the D's gold bowl), see-through on the main menu's title.
    private const int DInsideX0 = 127, DInsideX1 = 134, DInsideY0 = 128, DInsideY1 = 152;

    /// <summary>A night-blue gradient with a few bright dots, 800 x 600 (another shape than the screen).</summary>
    private static BackgroundSettings Night()
    {
        const int w = 800, h = 600;
        var bgra = new byte[w * h * 4];
        var rng = new Random(9);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = 4 * ((y * w) + x);
            bgra[i] = (byte)(60 + (60 * y / h));
            bgra[i + 1] = (byte)(25 + (30 * y / h));
            bgra[i + 2] = (byte)(15 + (20 * y / h));
            bgra[i + 3] = 255;
        }

        for (var k = 0; k < 120; k++)
        {
            var i = 4 * ((rng.Next(h) * w) + rng.Next(w));
            bgra[i] = bgra[i + 1] = bgra[i + 2] = 240;
        }

        return new BackgroundSettings { Bgra = bgra, Width = w, Height = h, Name = "night" };
    }

    [Test]
    public void LiftedTitleIsTheLettersAndNoMap()
    {
        var editor = PreparedStockEditor();
        var layer = editor.LiftTitle(new LogoEdit());
        var original = LogoTextEditor.ToPremultiplied(editor.OriginalBgra());
        int w = editor.Width, h = editor.Height;

        // Nothing below the title (the languages are listed there).
        for (var y = 280; y < h; y++)
        for (var x = 0; x < w; x++)
            Assert.That(layer.Alpha[(y * w) + x], Is.EqualTo(0f));

        // Inside the letters the layer is the original picture.
        var solid = 0;
        var err = 0.0;
        for (var i = 0; i < w * h; i++)
        {
            if (layer.Alpha[i] < 0.999f) continue;
            solid++;
            for (var c = 0; c < 3; c++) err += Math.Abs(layer.Color[(3 * i) + c] - original[(4 * i) + c]);
        }

        Assert.That(solid, Is.GreaterThan(10000));
        Assert.That(err / (solid * 3), Is.LessThan(0.002));

        // Along the outside of the crescent, few solid pixels are the dull brown of the map's ink.
        var mapInk = 0;
        var crescent = 0;
        for (var y = 36; y < 256; y++)
        for (var x = 86; x < 118; x++)
        {
            var i = (y * w) + x;
            if (layer.Alpha[i] < 0.75f) continue;
            crescent++;
            float r = original[4 * i] * 255, g = original[(4 * i) + 1] * 255, b = original[(4 * i) + 2] * 255;
            var lum = (0.299f * r) + (0.587f * g) + (0.114f * b);
            var sat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            if (lum >= 10 && lum < 30 && sat < 30) mapInk++;
        }

        Assert.That(crescent, Is.GreaterThan(800));

        // The D's inside stays open, as on the main menu's title; so does the A's.
        var dInside = 0;
        for (var y = DInsideY0; y < DInsideY1; y++)
        for (var x = DInsideX0; x < DInsideX1; x++)
            if (layer.Alpha[(y * w) + x] >= 0.5f) dInside++;
        Assert.That(dInside, Is.LessThanOrEqualTo(8), "the D's inside");
        Assert.That(layer.Alpha[(128 * w) + 213], Is.LessThan(0.5f), "the A's inside");
        Assert.That((double)mapInk / crescent, Is.LessThan(0.08), $"{mapInk} of {crescent}");
    }

    [Test]
    public void TitleIsCopiedFromTheMainMenu()
    {
        var editor = PreparedStockEditor();
        Assert.That(editor.UseTitleTexture(MainMenuTitle()), Is.True);
        Assert.That(editor.HasTitleCopy, Is.True);
        var layer = editor.LiftTitle(new LogoEdit());
        var original = LogoTextEditor.ToPremultiplied(editor.OriginalBgra());
        int w = editor.Width, h = editor.Height;

        // Where the copy is solid it is the language menu's own title, to a couple of levels.
        var solid = 0;
        var err = 0.0;
        for (var i = 0; i < w * h; i++)
        {
            if (layer.Alpha[i] < 0.97f) continue;
            solid++;
            for (var c = 0; c < 3; c++) err += Math.Abs((layer.Color[(3 * i) + c] / layer.Alpha[i]) - original[(4 * i) + c]);
        }

        Assert.That(solid, Is.GreaterThan(15000));
        Assert.That(err / (solid * 3) * 255, Is.LessThan(3.0));

        // The D: its inside see-through, its bowl whole down to the dark edge facing that inside.
        for (var y = DInsideY0; y < DInsideY1; y++)
        for (var x = DInsideX0; x < DInsideX1; x++)
            Assert.That(layer.Alpha[(y * w) + x], Is.LessThan(0.01f), $"inside the D at {x}, {y}");
        var darkEdge = 0;
        for (var y = 110; y < 186; y++)
        for (var x = 140; x < 171; x++)
        {
            var i = (y * w) + x;
            if (layer.Alpha[i] < 0.95f) continue;
            float r = original[4 * i] * 255, g = original[(4 * i) + 1] * 255, b = original[(4 * i) + 2] * 255;
            if ((0.299f * r) + (0.587f * g) + (0.114f * b) < 24) darkEdge++;
        }

        Assert.That(darkEdge, Is.GreaterThan(500));

        // A soft edge round the letters, nothing below the title.
        Assert.That(layer.Alpha.Count(a => a > 0.05f && a < 0.9f), Is.GreaterThan(3000));
        for (var y = 280; y < h; y++)
        for (var x = 0; x < w; x++)
            Assert.That(layer.Alpha[(y * w) + x], Is.EqualTo(0f));

        // Only the disc's title.tex is taken.
        var other = LogoTextEditor.TryCreate("langmenu.tex", LanguageMenuTex())!;
        Assert.That(other.UseTitleTexture(LanguageMenuTex()), Is.False);
        Assert.That(other.HasTitleCopy, Is.False);
    }

    [Test]
    public void ChangedLinesAreLiftedTheRestIsCopied()
    {
        var editor = PreparedStockEditor();
        Assert.That(editor.UseTitleTexture(MainMenuTitle()), Is.True);
        var copy = editor.LiftTitle(new LogoEdit());
        var layer = editor.LiftTitle(new LogoEdit { EraseBaldursGate = true });
        int w = editor.Width;

        // "Baldur's Gate" (and its soft edge) is gone...
        var left = 0;
        for (var y = 57; y < 99; y++)
        for (var x = 216; x < 454; x++)
            if (layer.Alpha[(y * w) + x] > 0.1f) left++;
        Assert.That(left, Is.LessThan(40));

        // ...and "Dark Alliance", away from it, is still the copy, byte for byte.
        for (var y = 140; y < 190; y++)
        for (var x = 160; x < 560; x++)
        {
            var i = (y * w) + x;
            Assert.That(layer.Alpha[i], Is.EqualTo(copy.Alpha[i]));
            Assert.That(layer.Color[3 * i], Is.EqualTo(copy.Color[3 * i]));
        }
    }

    private static byte[] LanguageMenuTex()
    {
        var bytes = File.ReadAllBytes(Path.Combine(BgdaWorldCollisionTests.TestFiles(), "LANGMENU.LMP"));
        return new LmpFile(EngineVersion.DarkAlliance, "LANGMENU.LMP", bytes, 0, bytes.Length).GetEntryBytes("langmenu.tex")!;
    }

    [Test]
    public void NewBackgroundIsWrittenWithItsOwnPalette()
    {
        var editor = PreparedStockEditor();
        var background = Night();
        var (picture, tex) = editor.ComposeOnBackground(new LogoEdit(), background);

        Assert.That(picture.Palette.Where((_, k) => k % 4 == 3).All(a => a == 0x7F), Is.True);
        var back = Psmt8Texture.Read(tex);
        Assert.That(back.Transfers.Count, Is.EqualTo(2));
        // Stored as two fields: even lines on top, odd lines below.
        for (var y = 0; y < 256; y += 37)
        {
            Assert.That(back.Indices.AsSpan(y * 640, 640).ToArray(), Is.EqualTo(picture.Indices.AsSpan(2 * y * 640, 640).ToArray()));
            Assert.That(back.Indices.AsSpan((256 + y) * 640, 640).ToArray(), Is.EqualTo(picture.Indices.AsSpan(((2 * y) + 1) * 640, 640).ToArray()));
        }

        // Read back as the editor reads a texture, the picture is what was shown.
        var reread = LogoTextEditor.TryCreate("langmenu.tex", tex)!.OriginalBgra();
        var expected = picture.ToBgra();
        var worst = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            if (i % 4 == 3) Assert.That(reread[i], Is.GreaterThan(250)); // opaque (0x7F shows as 254)
            else worst = Math.Max(worst, Math.Abs(reread[i] - expected[i]));
        }

        Assert.That(worst, Is.LessThanOrEqualTo(1));

        // Close to the picture before it was cut to 256 colours (dithered, so on average).
        var composed = MenuPicture.Compose(editor.LiftTitle(new LogoEdit()), background, 640, 512);
        var shown = picture.ToBgra();
        double sum = 0;
        for (var i = 0; i < shown.Length; i++) if (i % 4 != 3) sum += Math.Abs(shown[i] - composed[i]);
        Assert.That(sum / (640 * 512 * 3), Is.LessThan(4.0));
    }

    [Test]
    public void DitherIsTheSameOnBothLinesOfAPair()
    {
        // A picture that is the same on every line: each pair of lines gets the same indices.
        const int w = 128, h = 64;
        var bgra = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = 4 * ((y * w) + x);
            bgra[i] = (byte)(x * 2);
            bgra[i + 1] = (byte)(255 - (x * 2));
            bgra[i + 2] = (byte)(x * 3 % 256);
            bgra[i + 3] = 255;
        }

        var q = PaletteQuantizer.Quantise(bgra, w, h, null, true);
        for (var y = 0; y < h; y += 2)
            Assert.That(q.Indices.AsSpan(y * w, w).ToArray(), Is.EqualTo(q.Indices.AsSpan((y + 1) * w, w).ToArray()));
    }

    [Test]
    public void FillCoversAndFitLeavesBars()
    {
        var bgra = Enumerable.Repeat(new byte[] { 255, 255, 255, 255 }, 100 * 50).SelectMany(p => p).ToArray();
        var wide = new BackgroundSettings { Bgra = bgra, Width = 100, Height = 50 };
        var fill = MenuPicture.Fitted(wide, 64, 64);
        Assert.That(fill.All(v => Math.Abs(v - 1) < 1e-4), Is.True);
        wide.Fit = BackgroundFit.Fit;
        var fit = MenuPicture.Fitted(wide, 64, 64);
        Assert.That(fit[0], Is.EqualTo(0f));                                  // top bar
        Assert.That(fit[((32 * 64) + 32) * 3], Is.EqualTo(1f).Within(1e-4));  // middle
    }
}
