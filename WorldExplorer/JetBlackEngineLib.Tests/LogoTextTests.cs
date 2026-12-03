using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.Textures.Logo;
using System;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Edit Title Text (<see cref="LogoTextEditor"/>) and what it stands on: <see cref="Psmt8Texture"/> (256-colour
/// textures read and written at the index level, every GS transfer), <see cref="SignedDistanceField"/>,
/// <see cref="FieldWeave"/> and <see cref="ExemplarInpainter"/>. The tests on game files use LANGMENU.LMP,
/// FRONTEND.LMP and CONFIG.LMP in Test_files (skipped when they are not there).
/// </summary>
[TestFixture]
public class LogoTextTests
{
    private static byte[]? Entry(string archive, string entry)
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), archive);
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        var lmp = new LmpFile(EngineVersion.DarkAlliance, archive, bytes, 0, bytes.Length);
        return lmp.GetEntryBytes(entry);
    }

    private static byte[] RequireEntry(string archive, string entry) =>
        Entry(archive, entry) ?? throw new IgnoreException($"{archive} ({entry}) is not in Test_files.");

    // ── Signed distance field ────────────────────────────────────────────────

    [Test]
    public void DistanceFieldMatchesBruteForce()
    {
        const int w = 37, h = 29;
        var rng = new Random(5);
        var mask = new bool[w * h];
        // A few blobs.
        for (var k = 0; k < 6; k++)
        {
            int cx = rng.Next(w), cy = rng.Next(h), r = 2 + rng.Next(6);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (((x - cx) * (x - cx)) + ((y - cy) * (y - cy)) <= r * r) mask[(y * w) + x] = true;
        }

        var sdf = SignedDistanceField.Compute(mask, w, h);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w) + x;
            var best = double.MaxValue;
            for (var yy = 0; yy < h; yy++)
            for (var xx = 0; xx < w; xx++)
            {
                if (mask[(yy * w) + xx] == mask[i]) continue;
                best = Math.Min(best, Math.Sqrt(((x - xx) * (x - xx)) + ((y - yy) * (y - yy))));
            }

            var want = (float)(best - 0.5) * (mask[i] ? 1 : -1);
            Assert.That(sdf.Distance[i], Is.EqualTo(want).Within(1e-4), $"pixel {x},{y}");
            Assert.That((sdf.NormalX[i] * sdf.NormalX[i]) + (sdf.NormalY[i] * sdf.NormalY[i]), Is.EqualTo(1).Within(1e-4));
        }
    }

    [Test]
    public void DistanceFieldNormalPointsIntoTheShape()
    {
        // A vertical bar from x = 10 to 19: left of its middle the nearest edge is on the left, so the normal
        // points right (+x), and the other way round.
        const int w = 30, h = 10;
        var mask = new bool[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 10; x < 20; x++)
            mask[(y * w) + x] = true;
        var sdf = SignedDistanceField.Compute(mask, w, h);
        Assert.That(sdf.NormalX[(5 * w) + 11], Is.EqualTo(1f).Within(1e-4));
        Assert.That(sdf.NormalX[(5 * w) + 18], Is.EqualTo(-1f).Within(1e-4));
        Assert.That(sdf.NormalX[(5 * w) + 5], Is.EqualTo(1f).Within(1e-4), "outside, left of the bar");
        Assert.That(sdf.Distance[(5 * w) + 11], Is.EqualTo(1.5f).Within(1e-4));
    }

    // ── Field weave ──────────────────────────────────────────────────────────

    [Test]
    public void WeaveAndUnweaveAreInverse()
    {
        const int w = 3, h = 6;
        var stored = Enumerable.Range(0, w * h * 4).Select(i => (byte)i).ToArray();
        var frame = FieldWeave.Weave(stored, w, h);
        // Frame line 1 is stored line 3 (the first line of the bottom half).
        Assert.That(frame.Skip(w * 4).Take(w * 4), Is.EqualTo(stored.Skip(3 * w * 4).Take(w * 4)));
        Assert.That(FieldWeave.Unweave(frame, w, h), Is.EqualTo(stored));
    }

    // ── Alpha ────────────────────────────────────────────────────────────────

    [Test]
    public void PaletteAlphaFollowsTheViewer()
    {
        // As the viewer reads it, and as the menu textures use it: 0x00 transparent, 0x7F opaque.
        Assert.That(Psmt8Texture.ToPs2Alpha(255), Is.EqualTo(0x7F));
        Assert.That(Psmt8Texture.ToPs2Alpha(0), Is.EqualTo(0x00));
        Assert.That(Psmt8Texture.ToStraightAlpha(0x7F), Is.EqualTo(254));
        Assert.That(Psmt8Texture.ToStraightAlpha(0x80), Is.EqualTo(0), "0x80 reads as transparent");
        for (var a = 0; a < 256; a++)
        {
            var back = Psmt8Texture.ToStraightAlpha(Psmt8Texture.ToPs2Alpha((byte)a));
            Assert.That(Math.Abs(back - a), Is.LessThanOrEqualTo(2), $"alpha {a}");
        }
    }

    // ── 256-colour textures ──────────────────────────────────────────────────

    [TestCase("LANGMENU.LMP", "langmenu.tex", 2)]
    [TestCase("FRONTEND.LMP", "title.tex", 1)]
    [TestCase("CONFIG.LMP", "dualshock2.tex", 2)]
    public void Psmt8RoundTripIsByteIdentical(string archive, string entry, int transfers)
    {
        var tex = RequireEntry(archive, entry);
        var t = Psmt8Texture.Read(tex);
        Assert.That(t.Transfers, Has.Count.EqualTo(transfers));
        Assert.That(t.Write(tex), Is.EqualTo(tex));
        Assert.That(Psmt8Texture.EncodeKeepingPalette(tex, t.ToBgra(), out var changed), Is.EqualTo(tex));
        Assert.That(changed, Is.Zero);
    }

    [Test]
    public void Psmt8MatchesTheViewer()
    {
        var tex = RequireEntry("LANGMENU.LMP", "langmenu.tex");
        var viewer = TexDecoder.Decode(tex)!;
        var bgra = new byte[viewer.PixelWidth * viewer.PixelHeight * 4];
        viewer.CopyPixels(bgra, viewer.PixelWidth * 4, 0);
        Assert.That(Psmt8Texture.Read(tex).ToBgra(), Is.EqualTo(bgra));
    }

    [Test]
    public void TheSecondTransferIsWritten()
    {
        // langmenu.tex is sent as a 248-wide and a 72-wide strip of 32-bit pixels: a change at the right of the
        // picture lives in the second one, which the old encoder never wrote.
        var tex = RequireEntry("LANGMENU.LMP", "langmenu.tex");
        var t = Psmt8Texture.Read(tex);
        var bgra = t.ToBgra();
        var target = t.Bgra(t.Indices[0]);
        for (var y = 400; y < 420; y++)
        for (var x = 600; x < 630; x++)
        {
            var o = 4 * ((y * t.Width) + x);
            (bgra[o], bgra[o + 1], bgra[o + 2], bgra[o + 3]) = target;
        }

        var written = Psmt8Texture.EncodeKeepingPalette(tex, bgra, out var changed);
        Assert.That(changed, Is.GreaterThan(0));
        var back = Psmt8Texture.Read(written);
        Assert.That(back.ToBgra(), Is.EqualTo(bgra));
        Assert.That(written.Length, Is.EqualTo(tex.Length));
    }

    // ── Inpainting ───────────────────────────────────────────────────────────

    [Test]
    public void InpaintingFillsTheHoleFromThePicture()
    {
        // Vertical stripes 4 pixels wide, two colours; a 12 x 12 hole.
        const int w = 64, h = 48;
        var rgb = new float[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var v = (x / 4) % 2 == 0 ? 0.2f : 0.8f;
            rgb[3 * ((y * w) + x)] = v;
            rgb[(3 * ((y * w) + x)) + 1] = v;
            rgb[(3 * ((y * w) + x)) + 2] = v;
        }

        var original = (float[])rgb.Clone();
        var hole = new bool[w * h];
        for (var y = 18; y < 30; y++)
        for (var x = 26; x < 38; x++)
        {
            hole[(y * w) + x] = true;
            for (var c = 0; c < 3; c++) rgb[(3 * ((y * w) + x)) + c] = 0.5f;
        }

        ExemplarInpainter.Fill(rgb, w, h, hole);
        for (var i = 0; i < w * h; i++)
        {
            if (!hole[i])
            {
                Assert.That(rgb[3 * i], Is.EqualTo(original[3 * i]), "known pixels stay");
                continue;
            }

            Assert.That(rgb[3 * i], Is.EqualTo(0.2f).Or.EqualTo(0.8f), "filled from the picture");
        }

        // Stripes carry on through the hole.
        var wrong = Enumerable.Range(0, w * h).Count(i => hole[i] && rgb[3 * i] != original[3 * i]);
        Assert.That(wrong, Is.LessThan(12), "the stripes run on through the hole");
    }

    // ── Layout ───────────────────────────────────────────────────────────────

    [TestCase("Dark Alliance", true, "ark Alliance", true)]
    [TestCase("dark alliance", true, "ark alliance", true)]
    [TestCase("Dark Alliance", false, "Dark Alliance", false)]
    [TestCase("Three Alliance", true, "Three Alliance", false)]
    [TestCase("", true, "", false)]
    public void TheCrescentIsTheDOnlyBeforeAD(string text, bool crescentAsD, string draw, bool keep)
    {
        Assert.That(LogoLayout.MainLine(text, crescentAsD), Is.EqualTo((draw, keep)));
    }

    [Test]
    public void TextIsPlacedOnTheBaseline()
    {
        // 4x mask, ink from mask x 40 to 120, baseline at mask y 80.
        const int s = 4, w = 160, h = 100;
        var m = new bool[w * h];
        for (var y = 40; y < 80; y++)
        for (var x = 40; x < 120; x++)
            m[(y * w) + x] = true;
        var mask = new TextMask(m, w, h, s, 80);
        var anchor = LogoPreset.LanguageMenu.Anchors[LogoLine.Subtitle];
        var (cx, cy) = LogoLayout.Place(mask, anchor, false);
        Assert.That(cx + (80 / s), Is.EqualTo(anchor.CenterX), "ink centred");
        Assert.That(cy + (80 / s), Is.EqualTo(anchor.Baseline));
        var (lx, _) = LogoLayout.Place(mask, anchor, true, 3, 0);
        Assert.That(lx + (40 / s), Is.EqualTo(anchor.LeftX + 3), "ink starts at the left edge, nudged");
    }

    // ── The editor on the real pictures ──────────────────────────────────────

    [Test]
    public void LanguageMenuIsFound()
    {
        var tex = RequireEntry("LANGMENU.LMP", "langmenu.tex");
        var editor = LogoTextEditor.TryCreate("langmenu.tex", tex);
        Assert.That(editor, Is.Not.Null);
        Assert.That(editor!.Preset, Is.SameAs(LogoPreset.LanguageMenu));
        Assert.That(editor.IsStock, Is.True, "the PAL disc's texture");
        Assert.That(LogoTextEditor.TryCreate("dualshock2.tex", RequireEntry("CONFIG.LMP", "dualshock2.tex")), Is.Null);
    }

    [Test]
    public void EditingTheLanguageMenuOnlyChangesTheTitle()
    {
        var tex = RequireEntry("LANGMENU.LMP", "langmenu.tex");
        var editor = LogoTextEditor.TryCreate("langmenu.tex", tex)!;
        editor.Prepare();
        Assert.That(editor.DarkAllianceStyle!.StrokeWidth, Is.InRange(6f, 20f));
        Assert.That(editor.BaldursGateStyle!.StrokeWidth, Is.InRange(4f, 14f));

        // Nothing asked: the very same texture.
        Assert.That(editor.Encode(editor.Compose(new LogoEdit()), out var none), Is.EqualTo(tex));
        Assert.That(none, Is.Zero);

        // Take "Dark Alliance" off and draw a bar under the title: only those places change.
        var edit = new LogoEdit { EraseDarkAlliance = true };
        const int s = 4, mw = 200 * s, mh = 30 * s;
        var bar = new bool[mw * mh];
        for (var y = 10 * s; y < 20 * s; y++)
        for (var x = 10 * s; x < 190 * s; x++)
            bar[(y * mw) + x] = true;
        var mask = new TextMask(bar, mw, mh, s, 20 * s);
        var (ox, oy) = LogoLayout.Place(mask, editor.Preset.Anchors[LogoLine.Subtitle], false);
        edit.Texts.Add(new PlacedText(mask, ox, oy, editor.DarkAllianceStyle, 0, 0.5f, 1, 0.4f));
        var frame = editor.Compose(edit);
        var before = editor.OriginalBgra();
        var after = LogoTextEditor.ToBgra(frame);

        var region = editor.Preset.DarkAlliance;
        var marks = editor.Preset.DarkAllianceMarks;
        int inTitle = 0, inBar = 0;
        for (var y = 0; y < editor.Height; y++)
        for (var x = 0; x < editor.Width; x++)
        {
            var o = 4 * ((y * editor.Width) + x);
            var same = before.AsSpan(o, 4).SequenceEqual(after.AsSpan(o, 4));
            if (same) continue;
            var nearBar = x >= ox - 6 && x < ox + (mw / s) + 6 && y >= oy - 6 && y < oy + (mh / s) + 6;
            var inRegion = region.Contains(x, y) || marks.Any(m => m.Contains(x, y));
            Assert.That(nearBar || inRegion, Is.True, $"pixel {x},{y} changed outside the edit");
            if (nearBar) inBar++;
            else inTitle++;
        }

        Assert.That(inTitle, Is.GreaterThan(5000), "Dark Alliance was taken off");
        Assert.That(inBar, Is.GreaterThan(1000), "the bar was drawn");

        // Written back: the same size, and what is read back is what was drawn (to the palette's nearest colour).
        var written = editor.Encode(frame, out var changed);
        Assert.That(written.Length, Is.EqualTo(tex.Length));
        Assert.That(changed, Is.EqualTo(inTitle + inBar));
        var reread = FieldWeave.Weave(Psmt8Texture.Read(written).ToBgra(), editor.Width, editor.Height);
        double diff = 0;
        for (var i = 0; i < reread.Length; i++) diff += Math.Abs(reread[i] - after[i]);
        Assert.That(diff / reread.Length, Is.LessThan(2.0), "palette colours close to the drawn ones");
    }

    [Test]
    public void TitleTexErasesToTransparency()
    {
        var tex = RequireEntry("FRONTEND.LMP", "title.tex");
        var editor = LogoTextEditor.TryCreate("title.tex", tex)!;
        Assert.That(editor.Preset, Is.SameAs(LogoPreset.Title));
        editor.Prepare();
        var frame = editor.Compose(new LogoEdit { EraseBaldursGate = true, EraseDarkAlliance = true, EraseCrescent = true });
        var bgra = LogoTextEditor.ToBgra(frame);
        // Only the Forgotten Realms plaque is left.
        for (var y = 30; y < editor.Height; y++)
        for (var x = 0; x < editor.Width; x++)
            Assert.That(bgra[(4 * ((y * editor.Width) + x)) + 3], Is.Zero, $"pixel {x},{y}");
    }

    [Test]
    public void AnEditedArchiveSavesAndReadsBack()
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), "LANGMENU.LMP");
        if (!File.Exists(path)) Assert.Ignore("LANGMENU.LMP is not in Test_files.");
        var bytes = File.ReadAllBytes(path);
        var lmp = new LmpFile(EngineVersion.DarkAlliance, "LANGMENU.LMP", bytes, 0, bytes.Length);
        var tex = lmp.GetEntryBytes("langmenu.tex")!;
        var editor = LogoTextEditor.TryCreate("langmenu.tex", tex)!;
        editor.Prepare();
        var written = editor.Encode(editor.Compose(new LogoEdit { EraseBaldursGate = true }), out _);
        lmp.ReplaceEntry("langmenu.tex", written);
        var packed = LmpWriter.Pack(lmp);
        Assert.That(packed.Length, Is.EqualTo(bytes.Length), "same size as the original archive");
        var reopened = new LmpFile(EngineVersion.DarkAlliance, "LANGMENU.LMP", packed, 0, packed.Length);
        Assert.That(reopened.GetEntryBytes("langmenu.tex"), Is.EqualTo(written));
    }
}
