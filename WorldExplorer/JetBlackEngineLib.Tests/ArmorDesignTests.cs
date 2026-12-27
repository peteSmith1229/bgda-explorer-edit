using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Recolouring ARMOR.YAK's pieces by part. Test_files/ARMOR.YAK may be the game's own file or one with armour added: what is
/// true of every piece is checked on all its entries. Skipped when it is not there.
/// </summary>
[TestFixture]
public class ArmorDesignTests
{
    private const int Human = 0, Elf = 1, Dwarf = 2;

    private YakFile? _yak;

    [OneTimeSetUp]
    public void FindArmorYak()
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "Test_files", "ARMOR.YAK");
            if (!File.Exists(path)) continue;
            _yak = new YakFile(EngineVersion.DarkAlliance, "ARMOR.YAK", File.ReadAllBytes(path));
            _yak.ReadEntries();
            return;
        }
    }

    private YakFile Yak()
    {
        if (_yak == null) Assert.Ignore("Test_files/ARMOR.YAK was not found above the test directory.");
        return _yak!;
    }

    private ArmorPiece Piece(int entry, int character, bool[]? own = null) =>
        new(character, Yak().GetChild(entry, character).Vif, Yak().GetChild(entry, character).Tex, own);

    private IReadOnlyList<ArmorDesign> Designs(int entry) => ArmorDesign.Find(Enumerable.Range(0, 4).Select(c => Piece(entry, c)));

    private static AreaEdit Painted(AreaGradient original, byte r, byte g, byte b) => new AreaEdit(original).With(original.Around((r, g, b)));

    private static (double R, double G, double B) Mean(byte[] tex, int[] partOf, int part)
    {
        var texture = new ArmorTexture(tex);
        var (palette, indices) = (texture.GetPalette(), texture.GetIndices());
        var texels = Enumerable.Range(0, indices.Length).Where(i => partOf[i] == part).ToList();
        double Of(int channel) => texels.Average(i => (double)palette[4 * indices[i] + channel]);
        return (Of(0), Of(1), Of(2));
    }

    // ───────────────────────────── who wears the same design ─────────────────────────────

    [TestCase(3, "0,2,3|1")] // leather body: the elf's is laid out in another way
    [TestCase(5, "0|1|2,3")] // leather boots: the dwarf's have the human's layout, but are painted differently
    [TestCase(19, "0,1,2,3")] // plate body: the elf's is a smaller copy
    [TestCase(23, "0,1,2,3")] // plate gloves: the same picture, of which she uses another half
    [TestCase(43, "0,1,2|3")] // scale body
    public void CharactersWithTheSamePictureShareADesign(int entry, string expected) =>
        Assert.That(string.Join("|", Designs(entry).Select(d => string.Join(",", d.Characters))), Is.EqualTo(expected));

    [Test]
    public void EveryPieceHasPartsThatCoverIt()
    {
        Assert.Multiple(() =>
        {
            for (var e = 0; e < Yak().Entries.Count; e++)
            {
                var designs = Designs(e);
                Assert.That(designs.SelectMany(d => d.Characters).Order(), Is.EqualTo(new[] { 0, 1, 2, 3 }), $"entry {e}");
                foreach (var design in designs)
                {
                    foreach (var c in design.Characters)
                    {
                        var parts = design.PartsOf(c);
                        var drawn = parts.AreaOf.Count(a => a >= 0);
                        Assert.That(parts.Areas.Sum(a => a.Texels), Is.EqualTo(drawn), $"entry {e}, character {c}");
                        Assert.That(parts.Areas.Sum(a => a.Share), Is.EqualTo(1).Within(1e-6), $"entry {e}, character {c}");
                        Assert.That(parts.Areas.Select(a => a.Name).Distinct().Count(), Is.EqualTo(parts.Areas.Count), $"entry {e}, character {c}: names");
                    }
                }
            }
        });
    }

    [Test]
    public void OnlyThePieceWithAHeadHasSkinAndHair()
    {
        // the elf's clothes are her whole body; a robe's collar is no head
        for (var e = 0; e < Yak().Entries.Count; e++)
        {
            foreach (var design in Designs(e))
            {
                var hasSkin = design.PartsOf(design.Characters[0]).Areas.Any(a => a.IsSkin || a.IsHair);
                Assert.That(hasSkin, Is.EqualTo(e == 0 && design.Characters[0] == Elf), $"entry {e}, character {design.Characters[0]}");
            }
        }
    }

    [Test]
    public void ABodyArmoursPartsAreNamedByWhereTheyAre()
    {
        var places = Designs(3)[0].PartsOf(Human).Areas.Select(a => a.Place).ToList();
        Assert.That(places, Does.Contain(BodyPlace.Torso).And.Contain(BodyPlace.Legs));
        Assert.That(places, Does.Not.Contain(BodyPlace.Head));
    }

    // ───────────────────────────── new colours ─────────────────────────────

    [Test]
    public void ThePickedColourIsWhatAPartLooksToHave()
    {
        var far = new List<double>();
        for (var e = 0; e < Yak().Entries.Count; e++)
        {
            foreach (var design in Designs(e))
            {
                foreach (var c in design.Characters)
                {
                    var parts = design.PartsOf(c);
                    var before = Yak().GetChild(e, c).Tex;
                    var (made, report) = design.Apply(c, new Dictionary<int, AreaEdit> { [0] = Painted(design.GradientOf(c, 0), 30, 60, 160) });
                    Assert.That(made.Length, Is.EqualTo(before.Length), $"entry {e}, character {c}");
                    Assert.That(ArmorTexture.Problem(made), Is.Null, $"entry {e}, character {c}");
                    var (r, g, b) = Mean(made, parts.AreaOf, 0);
                    far.Add(Math.Max(Math.Abs(r - 30), Math.Max(Math.Abs(g - 60), Math.Abs(b - 160))));
                    CheckKept(before, made, i => parts.AreaOf[i] > 0, report.KeptShift, $"entry {e}, character {c}");
                }
            }
        }

        far.Sort();
        Assert.That(far[far.Count / 2], Is.LessThan(3), "on most pieces, to a step or two of 255");
        Assert.That(far[far.Count * 9 / 10], Is.LessThan(8), "on nearly all, near enough");
    }

    private static void CheckKept(byte[] before, byte[] after, Func<int, bool> isKept, int most, string what)
    {
        var (x, y) = (new ArmorTexture(before), new ArmorTexture(after));
        var (px, py, ix, iy) = (x.GetPalette(), y.GetPalette(), x.GetIndices(), y.GetIndices());
        var moved = 0;
        for (var i = 0; i < ix.Length; i++)
        {
            if (!isKept(i)) continue;
            for (var k = 0; k < 3; k++) moved = Math.Max(moved, Math.Abs(px[4 * ix[i] + k] - py[4 * iy[i] + k]));
        }

        Assert.That(moved, Is.LessThanOrEqualTo(most), what);
    }

    [Test]
    public void OneChoiceColoursEveryCharacterOfTheDesign()
    {
        var plate = Designs(19).Single();
        var edits = new Dictionary<int, AreaEdit> { [0] = Painted(plate.GradientOf(Human, 0), 150, 40, 40) };
        foreach (var c in plate.Characters)
        {
            var (r, g, b) = Mean(plate.Apply(c, edits).Texture, plate.PartsOf(c).AreaOf, 0);
            Assert.That(r, Is.EqualTo(150).Within(8), $"character {c}");
            Assert.That(g, Is.EqualTo(40).Within(8), $"character {c}");
            Assert.That(b, Is.EqualTo(40).Within(8), $"character {c}");
        }
    }

    [Test]
    public void TurningHuesMovesEachCharactersOwnColours()
    {
        // the dwarf's clothes are the human's picture in greys: less vivid mustn't give them the human's greens
        var clothes = Designs(0)[0];
        Assert.That(clothes.Characters, Does.Contain(Human).And.Contain(Dwarf));
        var edit = new AreaEdit(clothes.GradientOf(Human, 0)) { Lightness = 10 };
        var was = Mean(Yak().GetChild(0, Dwarf).Tex, clothes.PartsOf(Dwarf).AreaOf, 0);
        var now = Mean(clothes.Apply(Dwarf, new Dictionary<int, AreaEdit> { [0] = edit }).Texture, clothes.PartsOf(Dwarf).AreaOf, 0);
        Assert.That(now.R, Is.GreaterThan(was.R + 5));
        Assert.That(now.R - now.B, Is.EqualTo(was.R - was.B).Within(6), "still as grey");
    }

    [Test]
    public void TheWearersOwnSkinStaysExactly()
    {
        // stands in for ELF.LMP: what looks like skin and hair on her clothes is taken to be her own
        var found = ArmorDesign.Find(new[] { Piece(0, Elf) }).Single().PartsOf(Elf);
        var own = found.AreaOf.Select(a => a >= 0 && (found.Areas[a].IsSkin || found.Areas[a].IsHair)).ToArray();
        var design = ArmorDesign.Find(new[] { Piece(0, Elf, own) }).Single();
        var parts = design.PartsOf(Elf);
        Assert.That(Enumerable.Range(0, own.Length).Where(i => own[i]).All(i => parts.AreaOf[i] < 0), Is.True, "her skin is in no part");

        // so many new colours that they can't all have their own
        var made = design.Apply(Elf, Enumerable.Range(0, parts.Areas.Count).ToDictionary(k => k,
            k => Painted(design.GradientOf(Elf, k), (byte)(40 + 25 * k), 90, (byte)(220 - 25 * k)))).Texture;
        CheckKept(Yak().GetChild(0, Elf).Tex, made, i => own[i], 0, "not one step");
    }

    // ───────────────────────────── more parts, and other designs ─────────────────────────────

    [Test]
    public void MorePartsOnlySplitThoseThereAre()
    {
        var design = Designs(3)[0];
        design.FindParts(4);
        var from = design.FindParts(9);
        Assert.That(from.Count, Is.EqualTo(design.PartsOf(Human).Areas.Count));
        Assert.That(from.Distinct().Order(), Is.EqualTo(Enumerable.Range(0, 4)));
        Assert.That(design.PartsOf(Dwarf).Areas.Count, Is.EqualTo(from.Count), "the same numbers on every character");
    }

    [Test]
    public void AnotherDesignGetsTheColoursOfThePartsLikeIts()
    {
        var leather = Designs(3);
        var (human, elf) = (leather[0], leather[1]);
        for (var k = 0; k < human.PartsOf(Human).Areas.Count; k++)
        {
            var edits = new Dictionary<int, AreaEdit> { [k] = Painted(human.GradientOf(Human, k), 30, 60, 160) };
            var matched = elf.Matching(human, edits);
            Assert.That(matched, Is.Not.Empty, $"part {k}: always something to start from");
            foreach (var (part, edit) in matched)
            {
                Assert.That(edit.Gradient.Middle, Is.EqualTo(((byte)30, (byte)60, (byte)160)));
                Assert.That(edit.Original, Is.EqualTo(elf.GradientOf(Elf, part)), "undoing gives her own colours back");
            }
        }

        Assert.That(elf.Matching(human, new Dictionary<int, AreaEdit>()), Is.Empty);
    }

    [Test]
    public void OnlySkinLooksLikeSkin()
    {
        static AppearanceArea Area(byte r, byte g, byte b, bool skin = false) => new("", 1, 1, (r, g, b), BodyPlace.Body, skin, false);
        Assert.Multiple(() =>
        {
            Assert.That(Area(94, 33, 31).LooksLike(Area(88, 25, 28)), Is.True, "two reds");
            Assert.That(Area(94, 33, 31).LooksLike(Area(55, 64, 81)), Is.False, "red and blue");
            Assert.That(Area(140, 100, 80).LooksLike(Area(140, 100, 80, skin: true)), Is.False, "leather and skin");
        });
    }
}
