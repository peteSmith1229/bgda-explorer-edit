using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// ARMOR.YAK editing: the game's own file from Test_files (skipped when it is not there), read, rewritten,
/// and edited the ways the Armour menu does.
/// </summary>
[TestFixture]
public class ArmorYakTests
{
    private const string StockMd5 = "7c82d8ae0d07b535ef623ce34b045ca8";

    /// <summary>The first in-game test file (armour-yak/ARMOR.YAK, made by armoryak.py), confirmed by Pete.</summary>
    private const string TestFileMd5 = "ee1ea99b235597814fb23acb50751734";

    /// <summary>
    /// The second in-game test file (armour-yak-2/ARMOR.YAK, made by make_test2.py), confirmed by Pete: the enchant
    /// glow on worn armour and two added entries.
    /// </summary>
    private const string SecondTestFileMd5 = "263fd9ff4b56c38b6b716218251dd858";

    private byte[]? _stock;
    private string? _stockPath;

    [OneTimeSetUp]
    public void FindArmorYak()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "ARMOR.YAK")))
        {
            dir = dir.Parent;
        }

        if (dir == null) return;
        _stockPath = Path.Combine(dir.FullName, "Test_files", "ARMOR.YAK");
        _stock = File.ReadAllBytes(_stockPath);
    }

    /// <summary>Test_files/ARMOR.YAK's path; the character archives (HUMAN.LMP ...) are looked for next to it.</summary>
    private string ArmorYakPath()
    {
        Stock();
        return _stockPath!;
    }

    private byte[] Stock()
    {
        if (_stock == null) Assert.Ignore("Test_files/ARMOR.YAK was not found above the test directory.");
        Assert.That(Md5(_stock!), Is.EqualTo(StockMd5), "Test_files/ARMOR.YAK is not the game's own file.");
        return _stock!;
    }

    private YakFile Open()
    {
        var yak = new YakFile(EngineVersion.DarkAlliance, "ARMOR.YAK", Stock());
        yak.ReadEntries();
        return yak;
    }

    private static string Md5(byte[] data) => Convert.ToHexString(MD5.HashData(data)).ToLowerInvariant();

    [Test]
    public void TheGamesFile_HasItsEntriesAndNoProblems()
    {
        var yak = Open();
        Assert.That(yak.EntryCount, Is.EqualTo(ArmorYakInfo.ShippedEntries));
        Assert.That(YakFile.Problems(Stock()), Is.Empty);
        Assert.That(ArmorYakInfo.EntryName(0), Is.EqualTo("Clothes body"));
        Assert.That(ArmorYakInfo.EntryName(20), Is.EqualTo("Plate body (enchanted)"));
        Assert.That(ArmorYakInfo.EntryName(58), Is.EqualTo("Half-plate helmet (enchanted)"));
        Assert.That(ArmorYakInfo.EntryName(59), Is.EqualTo("Added entry"));
        Assert.That(ArmorYakInfo.SlotOf(25), Is.EqualTo(ArmorSlot.Helmet));
        // the largest shipped child: the elf's clothes, 0x33800 bytes read into the 0x34800 body buffer
        Assert.That(ArmorYakInfo.ReadSize(yak.GetChild(0, 1).Length), Is.EqualTo(0x33800));
    }

    [Test]
    public void AnUneditedFile_IsWrittenByteForByte()
    {
        var yak = Open();
        Assert.That(yak.IsDirty, Is.False);
        Assert.That(yak.Write(), Is.EqualTo(Stock()));
    }

    [Test]
    public void EveryTexture_ComesBackByteForByte()
    {
        var yak = Open();
        var partial = 0;
        for (var e = 0; e < yak.EntryCount; e++)
        {
            for (var c = 0; c < 4; c++)
            {
                var tex = yak.GetChild(e, c).Tex;
                var t = new ArmorTexture(tex);
                if (!t.Coverage().All(x => x)) partial++;
                var again = new ArmorTexture(tex);
                again.SetPalette(t.GetPalette());
                Assert.That(again.SetIndices(t.GetIndices()), Is.EqualTo(0));
                Assert.That(again.Data, Is.EqualTo(tex), $"entry {e} child {c}");
                var picture = new ArmorTexture(tex);
                Assert.That(picture.FromRgba(t.ToRgba()), Is.EqualTo((0, 0)), $"entry {e} child {c}");
                Assert.That(picture.Data, Is.EqualTo(tex), $"entry {e} child {c} as a picture");
            }
        }

        Assert.That(partial, Is.EqualTo(30));
    }

    [Test]
    public void EveryModel_ComesBackThroughObj()
    {
        var yak = Open();
        for (var e = 0; e < yak.EntryCount; e++)
        {
            for (var c = 0; c < 4; c++)
            {
                var child = yak.GetChild(e, c);
                Assert.That(ArmorModel.Problem(child.Vif), Is.Null, $"entry {e} child {c}");
                var m = new ArmorModel(child.Vif);
                var t = new ArmorTexture(child.Tex);
                var obj = ArmorObj.Write(m, t.Width, t.Height, $"{e}_{c}");
                var positions = ArmorObj.ReadPositions(m, obj);
                Assert.That(positions, Is.EqualTo(m.GetPositions()), $"entry {e} child {c}");
                Assert.That(m.EditPositions(positions), Is.EqualTo(0));
                Assert.That(m.Data, Is.EqualTo(child.Vif));
            }
        }
    }

    [Test]
    public void AnObjWithOtherVerticesOrOrder_IsRefused()
    {
        var yak = Open();
        var child = yak.GetChild(2, 1);
        var m = new ArmorModel(child.Vif);
        var obj = ArmorObj.Write(m, 64, 64, "gloves");
        var lines = obj.Split('\n').ToList();
        var vertices = lines.Where(l => l.StartsWith("v ")).ToList();
        var others = lines.Where(l => !l.StartsWith("v ")).ToList();

        var reversed = string.Join("\n", vertices.AsEnumerable().Reverse().Concat(others));
        Assert.That(() => ArmorObj.ReadPositions(m, reversed), Throws.TypeOf<InvalidDataException>());
        var oneLess = string.Join("\n", vertices.Skip(1).Concat(others));
        Assert.That(() => ArmorObj.ReadPositions(m, oneLess), Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public void AMovedObj_ChangesTheShapeNormalsAndBounds()
    {
        var yak = Open();
        var child = yak.GetChild(25, 0); // plate helmet, human
        var m = new ArmorModel(child.Vif);
        var obj = ArmorObj.Write(m, 128, 64, "helmet");
        // scale the OBJ by 1.2 about its centroid, as a modeller would
        var lines = obj.Split('\n');
        var v = lines.Where(l => l.StartsWith("v ")).Select(l => l.Split(' ').Skip(1).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray()).ToList();
        var centre = Enumerable.Range(0, 3).Select(a => v.Average(x => x[a])).ToArray();
        var k = 0;
        var edited = string.Join("\n", lines.Select(l => l.StartsWith("v ")
            ? FormattableString.Invariant($"v {centre[0] + (v[k][0] - centre[0]) * 1.2} {centre[1] + (v[k][1] - centre[1]) * 1.2} {centre[2] + (v[k++][2] - centre[2]) * 1.2}")
            : l));
        var moved = m.EditPositions(ArmorObj.ReadPositions(m, edited));
        Assert.That(moved, Is.EqualTo(597));
        var before = new ArmorModel(child.Vif).GetPositions();
        var after = m.GetPositions();
        double Extent(double[] p, int axis) => Enumerable.Range(0, p.Length / 3).Max(i => p[3 * i + axis]) -
                                              Enumerable.Range(0, p.Length / 3).Min(i => p[3 * i + axis]);
        for (var axis = 0; axis < 3; axis++)
        {
            Assert.That(Extent(after, axis) / Extent(before, axis), Is.EqualTo(1.2).Within(0.02));
        }

        // the header's box grows with it: -5,-7,64 .. 5,6,78 becomes -6,-8,63 .. 6,8,80
        Assert.That(m.Data.Skip(0x30).Take(6).Select(b => (int)(sbyte)b).ToArray(), Is.EqualTo(new[] { -6, -8, 63, 6, 8, 80 }));
        Assert.That(ArmorModel.Problem(m.Data), Is.Null);
    }

    [Test]
    public void MovedVertices_KeepTheHeadersMarginAndSamplePoints()
    {
        // the human's clothes body stores y from -10 although its vertices start at -9.0: that margin stays
        var child = Open().GetChild(0, 0);
        var m = new ArmorModel(child.Vif);
        Assert.That(m.Data.Skip(0x30).Take(6).Select(b => (int)(sbyte)b).ToArray(), Is.EqualTo(new[] { -18, -10, 4, 18, 8, 68 }));
        var p = m.GetPositions();
        for (var i = 0; i < p.Length / 3; i++) p[3 * i + 1] += 2;
        Assert.That(m.EditPositions(p), Is.EqualTo(m.VertexCount));
        Assert.That(m.Data.Skip(0x30).Take(6).Select(b => (int)(sbyte)b).ToArray(), Is.EqualTo(new[] { -18, -8, 4, 18, 10, 68 }));
        var before = child.Vif.Skip(0x40).Take(24).Select(b => (int)(sbyte)b).ToArray();
        var after = m.Data.Skip(0x40).Take(24).Select(b => (int)(sbyte)b).ToArray();
        for (var k = 0; k < 8; k++)
        {
            Assert.That(after[3 * k], Is.EqualTo(before[3 * k]));
            Assert.That(after[3 * k + 1], Is.EqualTo(before[3 * k + 1] + 2));
            Assert.That(after[3 * k + 2], Is.EqualTo(before[3 * k + 2]));
        }
    }

    [Test]
    public void Reshaped_IsWhatTheStepsWrite_AndLeavesTheModelAlone()
    {
        var yak = Open();
        foreach (var (entry, c) in new[] { (2, 0), (19, 1), (25, 2) }) // clothes gloves, plate body, plate helmet
        {
            var vif = yak.GetChild(entry, c).Vif;
            var m = new ArmorModel(vif);
            Assert.That(m.Reshaped(1, 1, 1, 0), Is.EqualTo(vif));

            // the steps Reshape ran before Reshaped existed (and make_test.py's gloves)
            var scaled = new ArmorModel(vif);
            scaled.EditPositions(m.ScaledPairs(1.2, 0.9, 1.1));
            scaled.EditPositions(scaled.Inflated(0.5));
            Assert.That(m.Reshaped(1.2, 0.9, 1.1, 0.5), Is.EqualTo(scaled.Data));
            Assert.That(m.Data, Is.EqualTo(vif));
            Assert.That(ArmorModel.Problem(scaled.Data), Is.Null);
        }

        // nothing within Reshape's sliders (50-250 %, -1..4 units) leaves the header's ±127-unit box (all 708 pieces
        // checked at the extremes); past them the human's clothes body at 250 % pushed out 16 units does, and is refused
        var body = new ArmorModel(yak.GetChild(0, 0).Vif);
        Assert.That(body.Reshaped(2.5, 2.5, 2.5, 4), Is.Not.EqualTo(body.Data));
        Assert.That(body.Reshaped(2.5, 2.5, 2.5, 12), Is.Not.EqualTo(body.Data));
        Assert.Throws<ArgumentException>(() => body.Reshaped(2.5, 2.5, 2.5, 16));
    }

    [Test]
    public void ABodyOrHelmet_IsScaledAsOnePiece_AndAPairSideBySide()
    {
        var yak = Open();
        foreach (var entry in new[] { 19, 25 }) // plate body, plate helmet (human): one piece across the middle
        {
            var m = new ArmorModel(yak.GetChild(entry, 0).Vif);
            var before = m.GetPositions();
            var after = m.ScaledPairs(1.5, 1, 1);
            var (min, max) = Box(before);
            var (newMin, newMax) = Box(after);
            Assert.That(newMax[0] - newMin[0], Is.EqualTo(1.5 * (max[0] - min[0])).Within(0.01), $"entry {entry}");
            // the middle stays joined: what was on the centre line is still on it (the piece is symmetric)
            for (var v = 0; v < m.VertexCount; v++)
            {
                if (Math.Abs(before[3 * v]) < 0.01) Assert.That(Math.Abs(after[3 * v]), Is.LessThan(0.25), $"entry {entry}, vertex {v}");
            }
        }

        // a pair of gloves (human plate gloves): each glove about its own centre, so the gap between them grows too
        var gloves = new ArmorModel(yak.GetChild(23, 0).Vif);
        var g0 = gloves.GetPositions();
        var g1 = gloves.ScaledPairs(1.5, 1, 1);
        double Side(double[] p, bool left, bool max) =>
            Enumerable.Range(0, p.Length / 3).Where(v => g0[3 * v] < 0 == left).Select(v => p[3 * v]).Aggregate(max ? Math.Max : Math.Min);
        foreach (var left in new[] { true, false })
        {
            Assert.That(Side(g1, left, true) - Side(g1, left, false),
                Is.EqualTo(1.5 * (Side(g0, left, true) - Side(g0, left, false))).Within(0.01));
            Assert.That((Side(g1, left, true) + Side(g1, left, false)) / 2,
                Is.EqualTo((Side(g0, left, true) + Side(g0, left, false)) / 2).Within(0.01));
        }
    }

    [Test]
    public void TheFirstTestFile_IsMadeByteForByte()
    {
        var yak = Open();
        MakeTheFirstTestFile(yak);
        var written = yak.Write();
        Assert.That(written.Length, Is.EqualTo(Stock().Length));
        Assert.That(YakFile.Problems(written), Is.Empty);
        Assert.That(Md5(written), Is.EqualTo(TestFileMd5));
    }

    [Test]
    public void TheSecondTestFile_IsMadeByteForByte()
    {
        // make_test2.py, on top of the first: the enchanted leather body glows (entry 4, children 0-2), and entries 59
        // and 60 are blackened copies of the plate body and its enchanted look
        var yak = Open();
        MakeTheFirstTestFile(yak);
        for (var c = 0; c < 3; c++)
        {
            var leather = yak.GetChild(4, c);
            var m = new ArmorModel(leather.Vif) { Glows = true };
            yak.SetChild(4, c, m.Data, leather.Tex);
        }

        Assert.That(yak.AddEntries(19, 1), Is.EqualTo(59));
        Assert.That(yak.AddEntries(20, 1), Is.EqualTo(60));
        foreach (var e in new[] { 59, 60 })
        {
            for (var c = 0; c < 3; c++)
            {
                var plate = yak.GetChild(e, c);
                var t = new ArmorTexture(plate.Tex);
                t.SetPalette(ArmorTexture.HueShift(t.GetPalette(), 0, 0, 360, 0.0, 0.15, 0.45));
                yak.SetChild(e, c, plate.Vif, t.Data);
            }
        }

        var written = yak.Write();
        Assert.That(written.Length, Is.EqualTo(11_162_192));
        Assert.That(YakFile.Problems(written), Is.Empty);
        Assert.That(Md5(written), Is.EqualTo(SecondTestFileMd5));
    }

    [Test]
    public void TheGlow_IsOneBitOfTheFlags()
    {
        var yak = Open();
        for (var e = 0; e < yak.EntryCount; e++)
        {
            for (var c = 0; c < 4; c++) Assert.That(ArmorModel.GlowsIn(yak.GetChild(e, c).Vif), Is.False, $"{e},{c}");
        }

        var vif = yak.GetChild(19, 0).Vif; // plate body, human: a metal piece
        var m = new ArmorModel(vif);
        Assert.That(m.Flags, Is.EqualTo(0x11));
        m.Glows = true;
        Assert.That(m.Flags, Is.EqualTo(0x31));
        Assert.That(ArmorModel.GlowsIn(m.Data), Is.True);
        Assert.That(Enumerable.Range(0, vif.Length).Where(i => vif[i] != m.Data[i]).ToArray(), Is.EqualTo(new[] { 0x10 }));
        Assert.That(ArmorModel.Problem(m.Data), Is.Null);
        m.Glows = false;
        Assert.That(m.Data, Is.EqualTo(vif));

        // a normal look shows only on items without a +N; an enchanted look needs no note
        Assert.That(ArmorYakInfo.GlowNote(20), Is.Null);
        Assert.That(ArmorYakInfo.GlowNote(19), Does.Contain("without a +N"));
        Assert.That(ArmorYakInfo.GlowNote(59), Does.Contain("added entry"));
    }

    [Test]
    public void TheWearers_AreTheCharactersOwnModels_InTheArmoursPose()
    {
        var yak = Open();
        var dir = Path.GetDirectoryName(ArmorYakPath())!;
        for (var c = 0; c < 4; c++)
        {
            var (archive, _, _) = ArmorWearer.Files(c);
            var path = Path.Combine(dir, archive);
            if (!File.Exists(path)) Assert.Ignore($"Test_files/{archive} was not found next to ARMOR.YAK.");
            var wearer = ArmorWearer.FromArchive(c, File.ReadAllBytes(path), out var problem);
            Assert.That(problem, Is.Null);
            Assert.That(wearer, Is.Not.Null);

            // one hidden-body-parts bit per body mesh, as the names have; the elf's ponytail hides her scalp
            Assert.That(wearer!.BodyMeshCount, Is.EqualTo(ArmorYakInfo.BodyParts(c).Count));
            Assert.That(wearer.HairHides, Is.EqualTo(c == 1 ? 0x2UL : 0UL));

            // every piece the character wears sits on that body (the same bind pose): within 4 units of its box
            var (min, max) = Box(new ArmorModel(wearer.BodyVif).GetPositions());
            for (var e = 0; e < yak.EntryCount; e++)
            {
                var (pmin, pmax) = Box(new ArmorModel(yak.GetChild(e, c).Vif).GetPositions());
                for (var a = 0; a < 3; a++)
                {
                    Assert.That(min[a] - pmin[a], Is.LessThan(4.0), $"{archive}, entry {e}, axis {a}");
                    Assert.That(pmax[a] - max[a], Is.LessThan(4.0), $"{archive}, entry {e}, axis {a}");
                }
            }
        }

        // ... which tells the characters apart: the human's plate helmet sits far above the dwarf
        var dwarf = ArmorWearer.FromArchive(2, File.ReadAllBytes(Path.Combine(dir, "DWARF.LMP")), out _)!;
        Assert.That(Box(new ArmorModel(yak.GetChild(25, 0).Vif).GetPositions()).Max[2] -
                    Box(new ArmorModel(dwarf.BodyVif).GetPositions()).Max[2], Is.GreaterThan(20.0));

        // the human's clothes leave the eyes, scalp, ears, upper arms, hands, feet, neck and face showing
        var human = ArmorWearer.FromArchive(0, File.ReadAllBytes(Path.Combine(dir, "HUMAN.LMP")), out _)!;
        var clothes = new ArmorModel(yak.GetChild(0, 0).Vif).HiddenBodyParts;
        Assert.That(human.VisibleMeshes(clothes, hair: true), Is.EqualTo(new[] { 0, 2, 3, 5, 6, 8, 9, 10 }));
        Assert.That(human.Describe(true), Does.Contain("HUMAN.LMP man.vif"));
        Assert.That(ArmorWearer.HairShownWith(19), Is.True);  // plate body
        Assert.That(ArmorWearer.HairShownWith(25), Is.False); // plate helmet
        Assert.That(ArmorWearer.HairShownWith(59), Is.True);  // an added entry: its slot is the item's
        Assert.That(ArmorWearer.FromArchive(0, File.ReadAllBytes(Path.Combine(dir, "ELF.LMP")), out var wrong), Is.Null);
        Assert.That(wrong, Does.Contain("man.vif"));
    }

    [Test]
    public void TheElfsClothes_AreHerOwnBody_AndRecolourAndReshapeLeaveItAlone()
    {
        var yak = Open();
        var wearers = Enumerable.Range(0, 4).Select(Wearer).ToArray();

        // only the elf's clothes body (entry 0) and gloves (entry 2) are partly the wearer's own body
        for (var c = 0; c < 4; c++)
        {
            for (var e = 0; e < yak.EntryCount; e++)
            {
                if (c == 1 && e is 0 or 2) continue;
                var child = yak.GetChild(e, c);
                Assert.That(wearers[c].OwnParts(child.Vif, child.Tex).Any, Is.False, $"entry {e}, child {c}");
            }
        }

        var clothes = yak.GetChild(0, 1);
        var own = wearers[1].OwnParts(clothes.Vif, clothes.Tex);
        Assert.That(own.TriangleCount, Is.EqualTo(2636)); // face, scalp, neck, chest, upper arms, thighs
        Assert.That(own.VertexCount, Is.EqualTo(2251));
        Assert.That(own.TexelCount, Is.EqualTo(11514));
        var gloves = yak.GetChild(2, 1);
        Assert.That(wearers[1].OwnParts(gloves.Vif, gloves.Tex).TriangleCount, Is.EqualTo(322)); // her fingers

        // her own texels are in the copy of elf.tex (390 × 162) at the top left of the clothes' 511 × 330, but for 13:
        // a flat skin swatch at (507, 0) and three triangles at the leotard's neckline that are her skin's colour
        var texture = new ArmorTexture(clothes.Tex);
        Assert.That(Enumerable.Range(0, own.Texels.Length)
            .Count(i => own.Texels[i] && !(i % texture.Width < 390 && i / texture.Width < 162)), Is.EqualTo(13));

        // recolouring keeps her own texels' colours exactly and gives the clothes the new ones: her skin shares 111 colours
        // with the clothes' painted skin tones and the palette has too few free entries to copy them all, so the nearest
        // new clothing colours share entries (within 16 of 255, nearly all exact); the gloves have room for exact copies
        byte[] Green(byte[] palette) => ArmorTexture.HueShift(palette, 120);
        var before = texture.ToRgba();
        var target = Green(texture.GetPalette());
        var indices = texture.GetIndices();
        var recoloured = new ArmorTexture(clothes.Tex);
        Assert.That(recoloured.Recolour(Green, own.Texels, own.Others), Is.EqualTo((111, 0, true)));
        Assert.That(ArmorTexture.Problem(recoloured.Data), Is.Null);
        var after = recoloured.ToRgba();
        var errors = new List<int>();
        for (var i = 0; i < own.Texels.Length; i++)
        {
            if (own.Texels[i])
            {
                Assert.That(after.AsSpan(4 * i, 4).SequenceEqual(before.AsSpan(4 * i, 4)), Is.True, $"own texel {i}");
            }
            else if (own.Others[i])
            {
                errors.Add(Enumerable.Range(0, 3).Max(k => Math.Abs(after[4 * i + k] - target[4 * indices[i] + k])));
                Assert.That(after[4 * i + 3], Is.EqualTo(ArmorTexture.PngAlpha(target[4 * indices[i] + 3])), $"alpha {i}");
            }
        }

        Assert.That(errors.Max(), Is.LessThanOrEqualTo(16));
        Assert.That(errors.Count(x => x <= 2), Is.GreaterThan(errors.Count * 95 / 100));
        var glovesTexture = new ArmorTexture(gloves.Tex);
        var glovesOwn = wearers[1].OwnParts(gloves.Vif, gloves.Tex);
        var glovesTarget = Green(glovesTexture.GetPalette());
        var glovesIndices = glovesTexture.GetIndices();
        Assert.That(glovesTexture.Recolour(Green, glovesOwn.Texels, glovesOwn.Others), Is.EqualTo((3, 0, false)));
        var glovesAfter = glovesTexture.ToRgba();
        for (var i = 0; i < glovesIndices.Length; i++)
        {
            if (!glovesOwn.Others[i]) continue;
            Assert.That(glovesAfter.AsSpan(4 * i, 3).SequenceEqual(glovesTarget.AsSpan(4 * glovesIndices[i], 3)), Is.True);
        }

        // with nothing kept it is the plain palette change
        var plain = new ArmorTexture(clothes.Tex);
        Assert.That(plain.Recolour(Green, null), Is.EqualTo((0, 0, false)));
        var reference = new ArmorTexture(clothes.Tex);
        reference.SetPalette(Green(reference.GetPalette()));
        Assert.That(plain.Data, Is.EqualTo(reference.Data));

        // reshaping leaves her own vertices where they are and changes the clothes, still joined to her
        var model = new ArmorModel(clothes.Vif);
        var start = model.GetPositions();
        var reshaped = new ArmorModel(model.Reshaped(1.3, 1.3, 1.1, 1, own.Vertices));
        Assert.That(ArmorModel.Problem(reshaped.Data), Is.Null);
        var end = reshaped.GetPositions();
        var moved = 0;
        for (var v = 0; v < model.VertexCount; v++)
        {
            var same = start[3 * v] == end[3 * v] && start[3 * v + 1] == end[3 * v + 1] && start[3 * v + 2] == end[3 * v + 2];
            if (own.Vertices[v]) Assert.That(same, Is.True, $"own vertex {v}");
            else if (!same) moved++;
        }

        Assert.That(moved, Is.GreaterThan(1000));

        // each bit of her clothes changes where it is: the wraps on her forearms stay round them (1.3 units further out)
        // rather than moving out with the whole piece (5.9 units, off her arms)
        double Reach(double[] p) => Enumerable.Range(0, model.VertexCount).Where(v => !own.Vertices[v]).Max(v => Math.Abs(p[3 * v]));
        Assert.That(Reach(end) - Reach(start), Is.LessThan(3.0));
        Assert.That(model.Reshaped(1.3, 1.3, 1.1, 1, new bool[model.VertexCount]),
            Is.EqualTo(model.Reshaped(1.3, 1.3, 1.1, 1)));
    }

    /// <summary>Character <paramref name="child"/>'s own models, from its archive next to Test_files/ARMOR.YAK.</summary>
    private ArmorWearer Wearer(int child)
    {
        var (archive, _, _) = ArmorWearer.Files(child);
        var path = Path.Combine(Path.GetDirectoryName(ArmorYakPath())!, archive);
        if (!File.Exists(path)) Assert.Ignore($"Test_files/{archive} was not found next to ARMOR.YAK.");
        return ArmorWearer.FromArchive(child, File.ReadAllBytes(path), out _)!;
    }

    private static (double[] Min, double[] Max) Box(double[] p)
    {
        var n = p.Length / 3;
        return (Enumerable.Range(0, 3).Select(a => Enumerable.Range(0, n).Min(i => p[3 * i + a])).ToArray(),
            Enumerable.Range(0, 3).Select(a => Enumerable.Range(0, n).Max(i => p[3 * i + a])).ToArray());
    }

    /// <summary>armoryak.py's make_test.py: entry 0 palette, entry 1 pixels, entry 2 shape, for children 0-2.</summary>
    private static void MakeTheFirstTestFile(YakFile yak)
    {
        var body = new (double Shift, double From, double To, double Sat, double Val)[]
        {
            (-105, 65, 135, 1.7, 1.15), (200, 45, 100, 1.1, 1.0), (-170, 180, 270, 1.2, 1.15)
        };
        for (var c = 0; c < 3; c++)
        {
            var b = yak.GetChild(0, c);
            var t = new ArmorTexture(b.Tex);
            var (shift, from, to, sat, val) = body[c];
            t.SetPalette(ArmorTexture.HueShift(t.GetPalette(), shift, from, to, 0.15, sat, val));
            yak.SetChild(0, c, b.Vif, t.Data);

            var boots = yak.GetChild(1, c);
            var bt = new ArmorTexture(boots.Tex);
            Assert.That(bt.FromRgba(Harlequin(bt.ToRgba(), bt.Width, bt.Height)).Lost, Is.EqualTo(0));
            yak.SetChild(1, c, boots.Vif, bt.Data);

            var gloves = yak.GetChild(2, c);
            var m = new ArmorModel(gloves.Vif);
            m.EditPositions(m.ScaledPairs(1.0, 1.8, 1.8));
            yak.SetChild(2, c, m.Data, gloves.Tex);
        }
    }

    /// <summary>make_test.py's harlequin: red and white diamonds over the boots' own shading.</summary>
    private static byte[] Harlequin(byte[] rgba, int w, int h, int cell = 12)
    {
        var output = (byte[])rgba.Clone();
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = 4 * (y * w + x);
                var lum = (0.30 * rgba[i] + 0.59 * rgba[i + 1] + 0.11 * rgba[i + 2]) / 255.0;
                lum = 0.35 + 0.9 * lum;
                var diamond = ((x + y) / cell + (x - y + 4096) / cell) % 2;
                var colour = diamond == 1 ? new[] { 200.0, 30, 40 } : new[] { 235.0, 230, 220 };
                for (var k = 0; k < 3; k++) output[i + k] = (byte)Math.Clamp(colour[k] * lum, 0, 255);
            }
        }

        return output;
    }

    [Test]
    public void AddedEntries_ShareTheirBytesUntilEdited()
    {
        var yak = Open();
        var first = yak.AddEntries(19);
        Assert.That(first, Is.EqualTo(59));
        Assert.That(yak.EntryCount, Is.EqualTo(61));
        Assert.That(yak.IsDirty, Is.True);
        var shared = yak.Write();
        Assert.That(shared.Length, Is.EqualTo(Stock().Length), "copies point at the bytes they copy");

        var t = new ArmorTexture(yak.GetChild(59, 0).Tex);
        t.SetPalette(ArmorTexture.HueShift(t.GetPalette(), 0, minSaturation: 0, saturationScale: 0, valueScale: 0.6));
        yak.SetChild(59, 0, yak.GetChild(59, 0).Vif, t.Data);
        var written = yak.Write();
        Assert.That(written.Length, Is.EqualTo(ArmorYakInfo.ReadSize(Stock().Length) + yak.GetChild(59, 0).Length));
        Assert.That(YakFile.Problems(written), Is.Empty);

        var back = new YakFile(EngineVersion.DarkAlliance, "ARMOR.YAK", written);
        back.ReadEntries();
        Assert.That(back.EntryCount, Is.EqualTo(61));
        Assert.That(back.GetChild(59, 0).Tex, Is.EqualTo(t.Data));
        Assert.That(back.GetChild(60, 1).Vif, Is.EqualTo(yak.GetChild(20, 1).Vif));
        var stock = Open();
        for (var e = 0; e < 59; e++)
        {
            for (var c = 0; c < 4; c++) Assert.That(back.Entries[e].Children[c]!.VifOffset, Is.EqualTo(stock.Entries[e].Children[c]!.VifOffset));
        }

        yak.RemoveLastAddedEntry();
        yak.RemoveLastAddedEntry();
        Assert.That(yak.IsDirty, Is.False);
        Assert.That(yak.Write(), Is.EqualTo(Stock()));
    }

    [Test]
    public void AChildThatGrows_MovesToTheEnd_AndOneTooBigIsReported()
    {
        var yak = Open();
        var helmet = yak.GetChild(25, 0);
        // a texture padded past the helmet's 0x6800 buffer
        var big = helmet.Tex.Concat(new byte[0x8000]).ToArray();
        yak.SetChild(25, 0, helmet.Vif, big);
        var written = yak.Write();
        Assert.That(written.Length, Is.GreaterThan(Stock().Length));
        var problems = YakFile.Problems(written);
        Assert.That(problems.Any(p => p.Contains("Entry 25") && p.Contains("helmet buffer")), Is.True);
    }

    [Test]
    public void SavedState_FollowsEditsAndSaves()
    {
        var yak = Open();
        Assert.That(yak.HasUnsavedChanges, Is.False);
        var child = yak.GetChild(9, 2);
        var m = new ArmorModel(child.Vif);
        m.HiddenBodyParts |= 1UL << 10;
        yak.SetChild(9, 2, m.Data, child.Tex);
        Assert.That(yak.HasUnsavedChanges, Is.True);
        Assert.That(yak.IsChildEdited(9, 2), Is.True);
        yak.MarkSaved();
        Assert.That(yak.HasUnsavedChanges, Is.False);
        Assert.That(yak.IsDirty, Is.True);
        yak.RevertChild(9, 2);
        Assert.That(yak.HasUnsavedChanges, Is.True);
        Assert.That(yak.IsDirty, Is.False);
        Assert.That(ArmorYakInfo.MaskText(new ArmorModel(yak.GetChild(25, 0).Vif).HiddenBodyParts, 0),
            Is.EqualTo("eyes, mouth, scalp, ears, face"));
    }

    [Test]
    public void HueShift_OnlyTouchesItsRange()
    {
        var palette = new byte[1024];
        palette[0] = 40; palette[1] = 160; palette[2] = 50; palette[3] = 1;   // green
        palette[4] = 200; palette[5] = 150; palette[6] = 120; palette[7] = 1; // skin
        var shifted = ArmorTexture.HueShift(palette, 180, 60, 180);
        Assert.That(shifted.Skip(4).Take(4).ToArray(), Is.EqualTo(new byte[] { 200, 150, 120, 1 }));
        Assert.That(shifted.Take(4).ToArray(), Is.Not.EqualTo(palette.Take(4).ToArray()));
        Assert.That(shifted[3], Is.EqualTo(1));
    }

    [Test]
    public void EveryModel_WrittenAgain_DrawsTheSameTriangles_InItsBuffer()
    {
        var yak = Open();
        long shipped = 0, written = 0;
        for (var e = 0; e < yak.EntryCount; e++)
        {
            for (var c = 0; c < 4; c++)
            {
                var child = yak.GetChild(e, c);
                var mesh = ArmorMesh.FromModel(new ArmorModel(child.Vif));
                var r = ArmorModelWriter.Write(mesh, child.Vif);
                var where = $"entry {e} child {c}";
                Assert.That(ArmorModel.Problem(r.Vif), Is.Null, where);
                Assert.That(ArmorMesh.FromModel(new ArmorModel(r.Vif)).TriangleKeys(), Is.EqualTo(mesh.TriangleKeys()), where);
                Assert.That(r.Triangles, Is.EqualTo(mesh.TriangleKeys().Count), where);

                // the header is the piece's own, box included; one mesh at 0x80, the file in 0x80s
                Assert.That(r.Vif.Take(0x28), Is.EqualTo(child.Vif.Take(0x28)), where);
                Assert.That(r.Vif.Skip(0x30).Take(8), Is.EqualTo(child.Vif.Skip(0x30).Take(8)), where);
                Assert.That(BitConverter.ToInt32(r.Vif, 0x38), Is.EqualTo(r.Triangles), where);
                Assert.That(r.Vif.Skip(0x3C).Take(4), Is.EqualTo(child.Vif.Skip(0x3C).Take(4)), where);
                Assert.That(BitConverter.ToInt32(r.Vif, 0x28), Is.EqualTo(0x80), where);
                Assert.That(BitConverter.ToInt32(r.Vif, 0x2C), Is.LessThanOrEqualTo(r.Vif.Length), where);
                Assert.That(r.Vif.Length % 0x80, Is.Zero, where);
                Assert.That(ArmorYakInfo.ReadSize(r.Vif.Length + child.Tex.Length),
                    Is.LessThanOrEqualTo(ArmorYakInfo.Capacity(ArmorYakInfo.SlotOf(e))), where);
                shipped += child.Vif.Length;
                written += r.Vif.Length;
            }
        }

        // about as tight as the game's own encoder: 5,560,064 bytes against 5,480,192
        Assert.That((double)written / shipped, Is.LessThan(1.02));
    }

    /// <summary>
    /// A wavy sheet of (nx + 1) × (ny + 1) vertices in front of the figure: two triangles a square, one to four bones a
    /// vertex by where it is, texture coordinates a quarter texel apart.
    /// </summary>
    private static ArmorMesh Sheet(int nx, int ny)
    {
        var mesh = new ArmorMesh();
        (int, int)[] Weights(int i, int j) => ((i + j) % 4) switch
        {
            0 => new[] { (i / 3 % 40, 255) },
            1 => new[] { (i % 64, 200), (j % 64 == i % 64 ? 63 - i % 64 : j % 64, 55) },
            2 => new[] { (3, 120), (17, 100), (40, 35) },
            _ => new[] { (5, 90), (6, 70), (7, 60), (8, 35) }
        };
        for (var j = 0; j <= ny; j++)
        {
            for (var i = 0; i <= nx; i++)
            {
                var a = i * 0.21;
                mesh.Vertices.Add(new ArmorMesh.Vertex(i * 0.37 - nx * 0.18, -8 + Math.Sin(a) * 2, j * 0.41,
                    Math.Cos(a) * 0.3, -0.95, 0.1, Weights(i, j)));
            }
        }

        int V(int i, int j) => j * (nx + 1) + i;
        ArmorMesh.Corner C(int i, int j) => new(V(i, j), i * 0.25, j * 0.25);
        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                mesh.Triangles.Add(new ArmorMesh.Triangle(C(i, j), C(i + 1, j), C(i + 1, j + 1)));
                mesh.Triangles.Add(new ArmorMesh.Triangle(C(i, j), C(i + 1, j + 1), C(i, j + 1)));
            }
        }

        return mesh;
    }

    [Test]
    public void ANewShape_IsWritten_AsItIs_ForClothAndMetal()
    {
        var yak = Open();
        var mesh = Sheet(60, 40);
        foreach (var (entry, program) in new[] { (0, 66), (19, 68) }) // clothes body, plate body
        {
            var template = yak.GetChild(entry, 1).Vif;
            var r = ArmorModelWriter.Write(mesh, template);
            var written = new ArmorModel(r.Vif);
            Assert.That(ArmorModel.Problem(r.Vif), Is.Null);
            Assert.That(written.Chunks.Select(c => c.Program).Distinct(), Is.EqualTo(new[] { program }));
            Assert.That(ArmorMesh.FromModel(written).TriangleKeys(false), Is.EqualTo(mesh.TriangleKeys(false)), $"program {program}");

            // the sheet's normals aren't unit length: they're stored the game's way (unit × 128), pointing the same way
            var back = ArmorMesh.FromModel(written);
            foreach (var v in back.Vertices)
            {
                var o = mesh.Vertices.First(x => Math.Round(x.X * 16) == Math.Round(v.X * 16) && Math.Round(x.Y * 16) == Math.Round(v.Y * 16) &&
                                                 Math.Round(x.Z * 16) == Math.Round(v.Z * 16));
                var cos = (o.NX * v.NX + o.NY * v.NY + o.NZ * v.NZ) /
                          Math.Sqrt((o.NX * o.NX + o.NY * o.NY + o.NZ * o.NZ) * (v.NX * v.NX + v.NY * v.NY + v.NZ * v.NZ));
                Assert.That(cos, Is.GreaterThan(Math.Cos(Math.PI / 180))); // within a degree
                Assert.That(Math.Sqrt(v.NX * v.NX + v.NY * v.NY + v.NZ * v.NZ) * 127, Is.InRange(126.5, 129.5));
            }
            Assert.That(r.Triangles, Is.EqualTo(4800));
            Assert.That(r.Vertices, Is.EqualTo(61 * 41));

            // the box is the sheet's, with the margin the piece had; the flags and alpha are the piece's
            var box = r.Vif.Skip(0x30).Take(6).Select(b => (int)(sbyte)b).ToArray();
            Assert.That(box[2], Is.LessThanOrEqualTo(0));
            Assert.That(box[5], Is.GreaterThanOrEqualTo(17));
            Assert.That(r.Vif.Skip(0x10).Take(0x18).Skip(4), Is.EqualTo(template.Skip(0x10).Take(0x18).Skip(4)));
        }
    }

    [Test]
    public void Weights_AreAtMostFourAddingTo255_AndABadMeshIsRefused()
    {
        Assert.That(ArmorModelWriter.NormalisedWeights(new[] { (2, 100), (1, 100), (3, 50) }),
            Is.EqualTo(new[] { (1, 102), (2, 102), (3, 51) }));
        Assert.That(ArmorModelWriter.NormalisedWeights(new[] { (9, 1), (4, 6), (4, 3), (7, 2), (8, 5), (1, 4) }),
            Is.EqualTo(new[] { (4, 114), (8, 64), (1, 51), (7, 26) })); // the heaviest takes the rounding
        Assert.That(ArmorModelWriter.NormalisedWeights(new[] { (12, 0), (5, 3) }), Is.EqualTo(new[] { (5, 255) }));

        var template = Open().GetChild(25, 0).Vif;
        ArmorMesh With(Func<ArmorMesh.Vertex, ArmorMesh.Vertex> change)
        {
            var mesh = Sheet(3, 3);
            mesh.Vertices[5] = change(mesh.Vertices[5]);
            return mesh;
        }

        Assert.That(() => ArmorModelWriter.Write(With(v => v with { Weights = Array.Empty<(int, int)>() }), template),
            Throws.ArgumentException.With.Message.Contains("no bone weights"));
        Assert.That(() => ArmorModelWriter.Write(With(v => v with { Weights = new[] { (64, 255) } }), template),
            Throws.ArgumentException.With.Message.Contains("bones are 0 to 63"));
        Assert.That(() => ArmorModelWriter.Write(With(v => v with { Z = 3000 }), template),
            Throws.ArgumentException.With.Message.Contains("out of range"));
        Assert.That(() => ArmorModelWriter.Write(new ArmorMesh(), template),
            Throws.ArgumentException.With.Message.Contains("no triangles"));
    }

    /// <summary>
    /// Reads a model's chunks the way the game's VU1 program does (66 at 801, 68 at 975; the same reading order), and
    /// says what it gets wrong. Weights: the entry after the current one is read ahead; a run (z = 0xFF) holds for
    /// count vertices, otherwise two bones (y + w = 255) or a second entry for the third and fourth (z = 0xFF: no
    /// fourth); the loop runs two passes past the last vertex. After it, the copy count is the last entry read, the
    /// copies follow, then the GIF tag. A copy riding on entry 2 + i is read before vertex i's slot is written
    /// (vertex i is written two passes after its position is read). <paramref name="copyTiming"/> counts copies that
    /// read a slot nothing has written yet (the shipped files have some; they are left out of the problems). Program 68
    /// stores an entry's copy after its vertex in the same pass, so a copy may never land on the entry's own slot.
    /// </summary>
    internal static List<string> GameReadProblems(byte[] vif, out int copyTiming)
    {
        var m = new ArmorModel(vif);
        var d = m.Data;
        var problems = new List<string>();
        var expected = m.GetWeights();
        var first = 0;
        var timing = 0;
        for (var n = 0; n < m.Chunks.Count; n++)
        {
            var ch = m.Chunks[n];
            var v = ch.VertexCount;
            var where = $"chunk {n}";
            (int X, int Y, int Z, int W) Q(int k)
            {
                if (k < ch.WeightCount)
                {
                    var o = ch.Weights + 4 * k;
                    return (d[o], d[o + 1], d[o + 2], d[o + 3]);
                }

                k -= ch.WeightCount;
                if (k < ch.ExtraSlotCount)
                {
                    var o = ch.ExtraSlots + 8 * k;
                    return (BitConverter.ToUInt16(d, o), BitConverter.ToUInt16(d, o + 2), BitConverter.ToUInt16(d, o + 4),
                        BitConverter.ToUInt16(d, o + 6));
                }

                return (-1, -1, -1, -1); // the GIF tag or beyond: never a weight
            }

            // the weights, as the program applies them
            var ptr = 0;
            var cur = Q(ptr++);
            var next = 1;
            var current = Array.Empty<(int, int)>();
            var applied = new List<(int Bone, int Weight)[]>();
            for (var j = 0; j < v + 2; j++)
            {
                var vi1 = j + 1;
                if (vi1 == next)
                {
                    if (cur.Z == 0xFF)
                    {
                        current = new[] { (cur.X / 4, 255) };
                        next = vi1 + cur.W;
                        cur = Q(ptr++);
                    }
                    else
                    {
                        var after = Q(ptr++);
                        next = vi1 + 1;
                        if (cur.Y + cur.W == 255)
                        {
                            current = new[] { (cur.X / 4, cur.Y), (cur.Z / 4, cur.W) };
                            cur = after;
                        }
                        else
                        {
                            current = after.Z == 0xFF
                                ? new[] { (cur.X / 4, cur.Y), (cur.Z / 4, cur.W), (after.X / 4, after.Y) }
                                : new[] { (cur.X / 4, cur.Y), (cur.Z / 4, cur.W), (after.X / 4, after.Y), (after.Z / 4, after.W) };
                            cur = Q(ptr++);
                        }
                    }
                }

                if (j < v) applied.Add(current);
            }

            if (ptr - 1 != ch.WeightCount)
            {
                problems.Add($"{where}: the copy count is read from entry {ptr - 1}, the copy list is at {ch.WeightCount}");
                first += v;
                continue;
            }

            for (var i = 0; i < v; i++)
            {
                var a = applied[i].OrderBy(x => x.Item1).ToArray();
                var b = expected[first + i].OrderBy(x => x.Bone).Select(x => (x.Bone, x.Weight)).ToArray();
                if (!a.SequenceEqual(b)) problems.Add($"{where}: vertex {i} gets other weights");
            }

            var count = BitConverter.ToUInt16(d, ch.ExtraSlots);
            if (1 + count != ch.ExtraSlotCount) problems.Add($"{where}: the GIF tag is read from the wrong place");

            // copies: from slots written before them
            var regs = ch.Program == 66 ? 3 : 4;
            var r = ch.Program == 66 ? 0 : 1;
            var written = new bool[ch.UvCount];
            int Slot(int address) => ((address & 0x7FFF) - r) / regs;
            void Copy(int src, int dst)
            {
                if ((src & 0x7FFF) == (dst & 0x7FFF)) return; // a slot onto itself (slot 0, or slot 1 for slot 0's vertex): no copy
                if (!written[Slot(src)]) timing++;
                written[Slot(dst)] = true;
            }

            for (var i = 0; i < v; i++)
            {
                var o = ch.Slots + 6 * (2 + i);
                // program 68 stores an entry's copy after its vertex: a copy onto the entry's own slot overwrites it
                // with what was there before (the shipped files never do it)
                if ((BitConverter.ToUInt16(d, o + 4) & 0x7FFF) == (BitConverter.ToUInt16(d, o) & 0x7FFF))
                {
                    problems.Add($"{where}: vertex {i}'s copy lands on its own slot");
                }

                Copy(BitConverter.ToUInt16(d, o + 2), BitConverter.ToUInt16(d, o + 4));
                written[Slot(BitConverter.ToUInt16(d, o))] = true;
            }

            for (var k = 0; k < count; k++)
            {
                var o = ch.ExtraSlots + 8 + 8 * k;
                int s1 = BitConverter.ToUInt16(d, o), d1 = BitConverter.ToUInt16(d, o + 2);
                int s2 = BitConverter.ToUInt16(d, o + 4), d2 = BitConverter.ToUInt16(d, o + 6);
                var before = (bool[])written.Clone(); // both sources are read before either is written
                Copy(s1, d1);
                var w1 = written;
                written = before;
                Copy(s2, d2);
                for (var x = 0; x < written.Length; x++) written[x] |= w1[x];
            }

            if (written.Contains(false)) problems.Add($"{where}: a slot is never written");
            var end = 3 * v + 2 + ch.WeightCount + ch.ExtraSlotCount + (ch.Program == 66 ? 1 : 2);
            if (end > 0x80) problems.Add($"{where}: inputs end at {end}");
            first += v;
        }

        copyTiming = timing;
        return problems;
    }

    [Test]
    public void EveryChunk_IsReadRightByTheGamesProgram_ShippedAndWritten()
    {
        var yak = Open();
        int shippedTiming = 0, writtenTiming = 0;
        for (var e = 0; e < yak.EntryCount; e++)
        {
            for (var c = 0; c < 4; c++)
            {
                var vif = yak.GetChild(e, c).Vif;
                Assert.That(GameReadProblems(vif, out var t), Is.Empty, $"shipped entry {e} child {c}");
                shippedTiming += t;
                var written = ArmorModelWriter.Write(ArmorMesh.FromModel(new ArmorModel(vif)), vif).Vif;
                Assert.That(GameReadProblems(written, out t), Is.Empty, $"written entry {e} child {c}");
                writtenTiming += t;
            }
        }

        Assert.That(writtenTiming, Is.Zero);
        TestContext.WriteLine($"copies reading a slot not yet written: shipped {shippedTiming}, written {writtenTiming}");
        foreach (var entry in new[] { 0, 19 })
        {
            var r = ArmorModelWriter.Write(Sheet(60, 40), yak.GetChild(entry, 1).Vif);
            Assert.That(GameReadProblems(r.Vif, out var t), Is.Empty);
            Assert.That(t, Is.Zero);
            Assert.That(BitConverter.ToInt32(r.Vif, 0x38), Is.EqualTo(4800)); // the triangle count
        }
    }

    // ───────────────────────────── glTF ─────────────────────────────

    /// <summary>A .glb's JSON and binary chunk, to change a file the way another tool would write it.</summary>
    private static (JsonObject Json, byte[] Bin) Unpack(byte[] glb)
    {
        var jsonLength = BitConverter.ToInt32(glb, 12);
        var json = JsonNode.Parse(Encoding.UTF8.GetString(glb, 20, jsonLength))!.AsObject();
        var binLength = BitConverter.ToInt32(glb, 20 + jsonLength);
        return (json, glb.AsSpan(28 + jsonLength, binLength).ToArray());
    }

    private static byte[] Pack(JsonObject json, byte[] bin)
    {
        var text = Encoding.UTF8.GetBytes(json.ToJsonString());
        var padded = (text.Length + 3) & ~3;
        var glb = new List<byte>();
        void U32(int v) => glb.AddRange(BitConverter.GetBytes(v));
        U32(0x46546C67);
        U32(2);
        U32(12 + 8 + padded + 8 + bin.Length);
        U32(padded);
        U32(0x4E4F534A);
        glb.AddRange(text);
        glb.AddRange(Enumerable.Repeat((byte)0x20, padded - text.Length));
        U32(bin.Length);
        U32(0x004E4942);
        glb.AddRange(bin);
        return glb.ToArray();
    }

    [Test]
    public void EveryModel_ComesBackThroughGltf_AndTheWriter()
    {
        var yak = Open();
        long normals = 0, exact = 0;
        for (var e = 0; e < yak.EntryCount; e++)
        {
            for (var c = 0; c < 4; c++)
            {
                var child = yak.GetChild(e, c);
                var texture = new ArmorTexture(child.Tex);
                var mesh = ArmorMesh.FromModel(new ArmorModel(child.Vif));
                var glb = ArmorGltf.Write(new[] { new ArmorGltf.Part("armour", mesh, texture.ToRgba(), texture.Width, texture.Height) },
                    ArmorGltf.BoneCentres(new[] { mesh }));
                var read = ArmorGltf.Read(glb, texture.Width, texture.Height);
                var where = $"entry {e} child {c}";
                Assert.That(read.Objects, Is.EqualTo(new[] { "armour" }), where);
                Assert.That(read.Mesh.TriangleKeys(false), Is.EqualTo(mesh.TriangleKeys(false)), where);

                // through the writer: the same triangles; normals (unit in glTF) back to the game's bytes or one step off
                var written = ArmorMesh.FromModel(new ArmorModel(ArmorModelWriter.Write(read.Mesh, child.Vif).Vif));
                Assert.That(written.TriangleKeys(false), Is.EqualTo(mesh.TriangleKeys(false)), where);
                var original = mesh.Vertices.ToLookup(v => (Math.Round(v.X * 16), Math.Round(v.Y * 16), Math.Round(v.Z * 16)));
                foreach (var v in written.Vertices)
                {
                    var step = original[(Math.Round(v.X * 16), Math.Round(v.Y * 16), Math.Round(v.Z * 16))].Min(o => new[]
                    {
                        Math.Abs(Math.Round(o.NX * 127) - Math.Round(v.NX * 127)), Math.Abs(Math.Round(o.NY * 127) - Math.Round(v.NY * 127)),
                        Math.Abs(Math.Round(o.NZ * 127) - Math.Round(v.NZ * 127))
                    }.Max());
                    Assert.That(step, Is.LessThanOrEqualTo(1), where);
                    normals++;
                    if (step == 0) exact++;
                }
            }
        }

        Assert.That((double)exact / normals, Is.GreaterThan(0.97)); // 97.9%
    }

    [Test]
    public void TheCharactersFile_ShowsWhatTheGameShows_AndOnlyTheArmourIsReadBack()
    {
        var yak = Open();
        var elf = Wearer(1);
        var padded = yak.GetChild(27, 1);
        var texture = new ArmorTexture(padded.Tex);
        var glb = ArmorGltf.WritePiece("Padded body", 27, padded.Vif, padded.Tex, 1, elf, true);
        var (json, _) = Unpack(glb);
        var names = json["nodes"]!.AsArray().Select(n => n!["name"]!.GetValue<string>()).ToList();

        // the padded body hides her chest and hips; her ponytail hides her scalp
        Assert.That(names, Does.Contain("armour: Padded body"));
        Assert.That(names, Does.Contain("body: face"));
        Assert.That(names, Does.Contain("body: hair"));
        Assert.That(names, Does.Not.Contain("body: chest and hips"));
        Assert.That(names, Does.Not.Contain("body: scalp"));
        Assert.That(names.Count(n => n.StartsWith("bone ")), Is.EqualTo(64));
        Assert.That(json["images"]!.AsArray().Count, Is.EqualTo(3)); // piece, body (shared by its parts), hair

        var read = ArmorGltf.Read(glb, texture.Width, texture.Height);
        Assert.That(read.Objects, Is.EqualTo(new[] { "armour: Padded body" }));
        Assert.That(read.Skipped.Count, Is.EqualTo(names.Count(n => n.StartsWith("body: "))));
        Assert.That(read.Mesh.TriangleKeys(false), Is.EqualTo(ArmorMesh.FromModel(new ArmorModel(padded.Vif)).TriangleKeys(false)));

        // the bones sit on her: the hips (bone 0) at her waist, the thighs (2 and 6) either side
        var bones = json["nodes"]!.AsArray().Where(n => n!["name"]!.GetValue<string>().StartsWith("bone "))
            .Select(n => n!["translation"]!.AsArray().Select(x => x!.GetValue<double>()).ToArray()).ToList();
        Assert.That(bones[0][1], Is.InRange(35.0, 42.0)); // glTF y = the game's height
        Assert.That(bones[2][0], Is.GreaterThan(1.0));
        Assert.That(bones[6][0], Is.LessThan(-1.0));

        // a helmet: no hair
        var helmet = yak.GetChild(25, 1);
        var helmetNames = Unpack(ArmorGltf.WritePiece("Plate helmet", 25, helmet.Vif, helmet.Tex, 1, elf, true)).Json["nodes"]!
            .AsArray().Select(n => n!["name"]!.GetValue<string>()).ToList();
        Assert.That(helmetNames, Does.Not.Contain("body: hair"));
    }

    [Test]
    public void ABlenderStyleFile_MeshesUnderTheArmature_ReadsTheSame()
    {
        // Blender puts the skinned objects under the armature and the armature at the root
        var yak = Open();
        var piece = yak.GetChild(19, 2);
        var texture = new ArmorTexture(piece.Tex);
        var mesh = ArmorMesh.FromModel(new ArmorModel(piece.Vif));
        var (json, bin) = Unpack(ArmorGltf.Write(new[] { new ArmorGltf.Part("Robe", mesh, null, texture.Width, texture.Height) },
            ArmorGltf.BoneCentres(new[] { mesh })));
        var nodes = json["nodes"]!.AsArray();
        var meshNode = nodes.Count - 1;
        nodes[0]!["children"]!.AsArray().Add(meshNode);
        json["scenes"]![0]!["nodes"] = new JsonArray(0);
        nodes[meshNode]!["translation"] = new JsonArray(100.0, 0.0, 0.0); // ignored for a skinned mesh
        var read = ArmorGltf.Read(Pack(json, bin), texture.Width, texture.Height);
        Assert.That(read.Objects, Is.EqualTo(new[] { "Robe" }));
        Assert.That(read.Mesh.TriangleKeys(false), Is.EqualTo(mesh.TriangleKeys(false)));
    }

    [Test]
    public void AnObjectWithoutWeights_TakesTheNearestBodyVertexs_AndBadFilesAreRefused()
    {
        var yak = Open();
        var elf = Wearer(1);
        var body = ArmorMesh.FromModel(new ArmorModel(elf.BodyVif));
        var piece = yak.GetChild(27, 1);
        var texture = new ArmorTexture(piece.Tex);
        var mesh = ArmorMesh.FromModel(new ArmorModel(piece.Vif));
        var glb = ArmorGltf.Write(new[] { new ArmorGltf.Part("New armour", mesh, null, texture.Width, texture.Height) },
            ArmorGltf.BoneCentres(new[] { body }));

        byte[] Changed(Action<JsonObject> change)
        {
            var (json, bin) = Unpack(glb);
            change(json);
            return Pack(json, bin);
        }

        // no skin: weights from the nearest body vertex (the node's transform still counts)
        var unskinned = Changed(j =>
        {
            var node = j["nodes"]!.AsArray().Last()!.AsObject();
            node.Remove("skin");
            var attributes = j["meshes"]![0]!["primitives"]![0]!["attributes"]!.AsObject();
            attributes.Remove("JOINTS_0");
            attributes.Remove("WEIGHTS_0");
        });
        var read = ArmorGltf.Read(unskinned, texture.Width, texture.Height, null, body);
        Assert.That(read.WeightsFromWearer, Is.EqualTo(read.Mesh.Vertices.Count));
        var v = read.Mesh.Vertices[0];
        var nearest = body.Vertices.MinBy(b => (b.X - v.X) * (b.X - v.X) + (b.Y - v.Y) * (b.Y - v.Y) + (b.Z - v.Z) * (b.Z - v.Z))!;
        Assert.That(v.Weights, Is.EqualTo(nearest.Weights));
        Assert.That(read.Mesh.TriangleKeys(false).Count, Is.EqualTo(mesh.TriangleKeys(false).Count));
        Assert.That(() => ArmorGltf.Read(unskinned, texture.Width, texture.Height),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("no bone moves"));

        // no texture coordinates; a bone that isn't the game's; nothing but the character
        Assert.That(() => ArmorGltf.Read(Changed(j => j["meshes"]![0]!["primitives"]![0]!["attributes"]!.AsObject().Remove("TEXCOORD_0")),
                texture.Width, texture.Height),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("no texture coordinates"));
        var used = mesh.Vertices[0].Weights[0].Bone;
        Assert.That(() => ArmorGltf.Read(Changed(j => j["nodes"]![1 + used]!["name"] = "Spine"), texture.Width, texture.Height),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("isn't one of the game's bones"));
        Assert.That(() => ArmorGltf.Read(Changed(j =>
            {
                j["nodes"]!.AsArray().Last()!["name"] = "body: robe";
                j["meshes"]![0]!["name"] = "body: robe";
            }), texture.Width, texture.Height),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("no armour"));
    }

    [Test]
    public void TheCharacterInTheFile_IsComparedWithTheGames_AndArmourOnAMovedRig_IsPutBack()
    {
        var yak = Open();
        var elf = Wearer(1);
        var body = ArmorMesh.FromModel(new ArmorModel(elf.BodyVif));
        var character = new[] { body, ArmorMesh.FromModel(new ArmorModel(elf.HairVif)) };
        var padded = yak.GetChild(27, 1);
        var texture = new ArmorTexture(padded.Tex);
        var original = ArmorMesh.FromModel(new ArmorModel(padded.Vif));
        var glb = ArmorGltf.WritePiece("Padded body", 27, padded.Vif, padded.Tex, 1, elf, true);

        // the rig's transform, as Blender writes an armature object that was moved, turned or scaled (glTF axes)
        byte[] Rig(double[]? translation = null, double[]? rotation = null, double[]? scale = null)
        {
            var (json, bin) = Unpack(glb);
            var armature = json["nodes"]!.AsArray().First(n => n!["name"]!.GetValue<string>() == "Armature")!.AsObject();
            if (translation != null) armature["translation"] = new JsonArray(translation.Select(x => (JsonNode)x).ToArray());
            if (rotation != null) armature["rotation"] = new JsonArray(rotation.Select(x => (JsonNode)x).ToArray());
            if (scale != null) armature["scale"] = new JsonArray(scale.Select(x => (JsonNode)x).ToArray());
            return Pack(json, bin);
        }

        ArmorGltf.Imported Read(byte[] file) => ArmorGltf.Read(file, texture.Width, texture.Height, null, body, character);

        // as exported: lines up, nothing changes
        var asIs = Read(glb);
        Assert.That(asIs.Body, Is.Not.Null);
        Assert.That(asIs.Body!.LinesUp, Is.True);
        Assert.That(asIs.Body.OnAsItIs, Is.EqualTo(asIs.Body.Points));
        Assert.That(asIs.Body.Describe(), Does.Contain("lines up"));
        Assert.That(asIs.Mesh.TriangleKeys(), Is.EqualTo(ArmorGltf.Read(glb, texture.Width, texture.Height).Mesh.TriangleKeys()));
        Assert.That(asIs.Mesh.TriangleKeys(false), Is.EqualTo(original.TriangleKeys(false)));

        // Pete's first round trip: the armature at (3.31, 1.71, -0.99) in Blender = glTF (3.31, -0.99, -1.71)
        var moved = Rig(translation: new[] { 3.3095, -0.9916, -1.7091 });
        Assert.That(ArmorGltf.Read(moved, texture.Width, texture.Height).Mesh.TriangleKeys(false),
            Is.Not.EqualTo(original.TriangleKeys(false))); // without the character: in the wrong place
        var back = Read(moved);
        Assert.That(back.Body!.Moved, Is.True);
        var (x, y, z) = back.Body.Location;
        Assert.That(x, Is.EqualTo(3.3095).Within(1e-4));
        Assert.That(y, Is.EqualTo(1.7091).Within(1e-4));
        Assert.That(z, Is.EqualTo(-0.9916).Within(1e-4));
        Assert.That(back.Body.Turn, Is.EqualTo(0.0));
        Assert.That(back.Body.Scale, Is.EqualTo(1.0));
        Assert.That(back.Body.Describe(), Does.Contain("moved to (3.31, 1.71, -0.99)"));
        Assert.That(back.Body.Describe(), Does.Contain("Alt+G"));
        Assert.That(back.Mesh.TriangleKeys(), Is.EqualTo(asIs.Mesh.TriangleKeys())); // normals untouched too

        // turned 30° about the up axis, scaled 1.1 and moved
        var half = 15 * Math.PI / 180;
        var turned = Read(Rig(new[] { -2.0, 0.5, 4.0 }, new[] { 0, Math.Sin(half), 0, Math.Cos(half) }, new[] { 1.1, 1.1, 1.1 }));
        Assert.That(turned.Body!.Moved, Is.True);
        Assert.That(turned.Body.Turn, Is.EqualTo(30.0).Within(0.01));
        Assert.That(turned.Body.Scale, Is.EqualTo(1.1).Within(1e-4));
        Assert.That(turned.Body.Describe(), Does.Contain("turned 30°"));
        Assert.That(turned.Body.Describe(), Does.Contain("scaled ×1.1"));
        Assert.That(turned.Mesh.TriangleKeys(false), Is.EqualTo(original.TriangleKeys(false)));
        var normalSteps = turned.Mesh.Vertices.Zip(asIs.Mesh.Vertices, (a, b) => new[]
            { Math.Abs(a.NX - b.NX), Math.Abs(a.NY - b.NY), Math.Abs(a.NZ - b.NZ) }.Max() * 127).Max();
        Assert.That(normalSteps, Is.LessThan(0.01));

        // lying down (as an export with the wrong up axis gives): a square turn the fit starts from
        var lying = Read(Rig(rotation: new[] { Math.Sin(Math.PI / 4), 0, 0, Math.Cos(Math.PI / 4) }));
        Assert.That(lying.Body!.Moved, Is.True);
        Assert.That(lying.Body.Turn, Is.EqualTo(90.0).Within(0.01));
        Assert.That(lying.Mesh.TriangleKeys(false), Is.EqualTo(original.TriangleKeys(false)));

        // stretched one way: no turn, scale and move puts it back, so it's reported and the armour left as it is
        var stretchedFile = Rig(scale: new[] { 1.0, 1.25, 1.0 });
        var stretched = Read(stretchedFile);
        Assert.That(stretched.Body!.Unmatched, Is.True);
        Assert.That(stretched.Body.Describe(), Does.StartWith("Warning"));
        Assert.That(stretched.Mesh.TriangleKeys(), Is.EqualTo(ArmorGltf.Read(stretchedFile, texture.Width, texture.Height).Mesh.TriangleKeys()));

        // no character to compare with, or no character in the file: no check
        Assert.That(ArmorGltf.Read(moved, texture.Width, texture.Height, null, body).Body, Is.Null);
        var pieceOnly = ArmorGltf.WritePiece("Padded body", 27, padded.Vif, padded.Tex, 1, elf, false);
        Assert.That(Read(pieceOnly).Body, Is.Null);
    }
}
