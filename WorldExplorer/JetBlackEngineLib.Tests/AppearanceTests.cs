using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Edit Appearance: which files make up a look, the colour areas found on a character, and giving them new gradients.
/// The characters are the game's own archives in Test_files; tests skip themselves when one is not there.
/// </summary>
[TestFixture]
public class AppearanceTests
{
    // ───────────────────────────── which files ─────────────────────────────

    private static readonly string[] Patron =
        { "barpatron.anm", "barpatron.vif", "barpatron.tex", "bp_costume2.tex", "bp_costume3.tex", "lowbarpatron.vif", "lowbarpatron.tex", "lowbp_costume2.tex" };

    private static (int, int)? PatronSize(string name) => name.StartsWith("low") ? (128, 128) : name.EndsWith(".tex") ? (512, 512) : null;

    [TestCase("barpatron.vif", "barpatron.vif", "barpatron.tex", "lowbarpatron.vif", "lowbarpatron.tex")]
    [TestCase("barpatron.tex", "barpatron.vif", "barpatron.tex", "lowbarpatron.vif", "lowbarpatron.tex")]
    [TestCase("bp_costume2.tex", "barpatron.vif", "bp_costume2.tex", "lowbarpatron.vif", "lowbp_costume2.tex")]
    [TestCase("bp_costume3.tex", "barpatron.vif", "bp_costume3.tex", "lowbarpatron.vif", null)]
    [TestCase("lowbarpatron.vif", "barpatron.vif", "barpatron.tex", "lowbarpatron.vif", "lowbarpatron.tex")]
    [TestCase("lowbp_costume2.tex", "barpatron.vif", "bp_costume2.tex", "lowbarpatron.vif", "lowbp_costume2.tex")]
    [TestCase("BARPATRON.TEX", "barpatron.vif", "barpatron.tex", "lowbarpatron.vif", "lowbarpatron.tex")]
    public void AFileBelongsToALook(string file, string model, string texture, string? lowModel, string? lowTexture)
    {
        Assert.That(AppearanceFiles.For(file, Patron, PatronSize), Is.EqualTo(new AppearanceSet(model, texture, lowModel, lowTexture)));
    }

    [Test]
    public void AnAnimationIsNoLook() => Assert.That(AppearanceFiles.For("barpatron.anm", Patron, PatronSize), Is.Null);

    [Test]
    public void EveryLookIsListedOnce()
    {
        Assert.That(AppearanceFiles.All(Patron, PatronSize).Select(s => s.Texture), Is.EqualTo(new[] { "barpatron.tex", "bp_costume2.tex", "bp_costume3.tex" }));
    }

    [Test]
    public void ACostumeGoesToTheModelWhoseNameStartsLikeIt()
    {
        var names = new[] { "boulder.vif", "boulder.tex", "yeti.vif", "yeti.tex", "yetibrown.tex", "boulderbrown.tex" };
        (int, int)? Size(string n) => (256, 256);
        Assert.That(AppearanceFiles.For("yetibrown.tex", names, Size)?.Model, Is.EqualTo("yeti.vif"));
        Assert.That(AppearanceFiles.For("boulderbrown.tex", names, Size)?.Model, Is.EqualTo("boulder.vif"));
    }

    [Test]
    public void LowOnItsOwnIsAName()
    {
        // "lowland" is no low copy when there is no "land"
        var names = new[] { "lowland.vif", "lowland.tex" };
        Assert.That(AppearanceFiles.For("lowland.vif", names, _ => null), Is.EqualTo(new AppearanceSet("lowland.vif", "lowland.tex", null, null)));
    }

    [TestCase("bp_costume2.tex", ExpectedResult = "bp_costume4.tex")]
    [TestCase("barpatron.tex", ExpectedResult = "barpatron_2.tex")]
    public string ANewCostumeGetsTheNextFreeName(string texture) => AppearanceFiles.NextCostume(texture, n => Patron.Contains(n));

    // ───────────────────────────── gradients ─────────────────────────────

    private static readonly AreaGradient Brown = new((40, 24, 16), (100, 66, 44), (170, 130, 98));

    [Test]
    public void LabGoesThereAndBack()
    {
        for (var i = 0; i < 4096; i++)
        {
            byte r = (byte)((i & 15) * 17), g = (byte)((i >> 4 & 15) * 17), b = (byte)((i >> 8) * 17);
            Assert.That(Lab.FromRgb(r, g, b).ToRgb(), Is.EqualTo((r, g, b)));
        }
    }

    [Test]
    public void AGradientGoesThroughItsThreeColours()
    {
        Assert.That(Brown.Steps(3), Is.EqualTo(new[] { Brown.Dark, Brown.Middle, Brown.Light }));
    }

    [Test]
    public void AroundItsOwnMiddleAGradientHardlyChanges()
    {
        var same = Brown.Around(Brown.Middle);
        Assert.That(same.Middle, Is.EqualTo(Brown.Middle));
        Assert.That(Math.Abs(Lab.FromRgb(same.Dark.R, same.Dark.G, same.Dark.B).L - Lab.FromRgb(40, 24, 16).L), Is.LessThan(1));
        Assert.That(Math.Abs(Lab.FromRgb(same.Light.R, same.Light.G, same.Light.B).L - Lab.FromRgb(170, 130, 98).L), Is.LessThan(1));
    }

    [Test]
    public void AroundABrightColourTheHighlightStaysAColour()
    {
        var yellow = Brown.Around((250, 240, 90));
        Assert.That(yellow.Light.B, Is.LessThan(200), "not washed out to white");
        Assert.That(yellow.Dark.R, Is.LessThan(yellow.Middle.R));
    }

    [Test]
    public void AnEditStartsAsNoChange()
    {
        var edit = new AreaEdit(Brown);
        Assert.That(edit.Changes, Is.False);
        Assert.That(edit.PatternKept, Is.EqualTo(1));
        Assert.That((edit with { Hue = 40 }).Changes, Is.True);
        Assert.That((edit with { Hue = 40 }).PatternKept, Is.EqualTo(1));
        var blue = edit.With(new AreaGradient((0, 0, 40), (20, 30, 110), (90, 110, 200)));
        Assert.That(blue.PatternKept, Is.EqualTo(0.6));
        Assert.That((blue with { Hue = 20 }).With(Brown).Changes, Is.False);
    }

    [Test]
    public void NoVividnessIsGrey()
    {
        foreach (var c in Brown.Adjust(0, 0, 0).Steps(5))
        {
            Assert.That(Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)), Is.LessThanOrEqualTo(2));
        }
    }

    [Test]
    public void ReadyMadeGradientsRunFromDarkToLight()
    {
        foreach (var p in AreaPresets.Hair.Concat(AreaPresets.Cloth).Concat(AreaPresets.Skin))
        {
            var l = new[] { p.Gradient.Dark, p.Gradient.Middle, p.Gradient.Light }.Select(c => Lab.FromRgb(c.R, c.G, c.B).L).ToList();
            Assert.That(l, Is.Ordered.Ascending, p.Name);
        }
    }

    // ───────────────────────────── the game's characters ─────────────────────────────

    private static readonly Dictionary<string, AppearanceEditor> Opened = new();

    private static LmpFile Archive(string name)
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "Test_files", name);
            if (!File.Exists(path)) continue;
            var data = File.ReadAllBytes(path);
            var lmp = new LmpFile(EngineVersion.DarkAlliance, name, data, 0, data.Length);
            lmp.ReadDirectory();
            return lmp;
        }

        Assert.Ignore($"Test_files/{name} was not found above the test directory.");
        throw new InvalidOperationException();
    }

    private static AppearanceEditor Open(string archive, string texture, out byte[] tex, out byte[]? low)
    {
        var lmp = Archive(archive);
        var set = AppearanceFiles.For(texture, lmp.Directory.Keys, n => lmp.GetEntryBytes(n) is { } b ? (BitConverter.ToInt16(b, 0), BitConverter.ToInt16(b, 2)) : null);
        Assert.That(set, Is.Not.Null);
        byte[]? Bytes(string? name) => name == null ? null : lmp.GetEntryBytes(name);
        tex = Bytes(set!.Texture)!;
        low = Bytes(set.LowTexture);
        var key = $"{archive}/{texture}";
        if (!Opened.TryGetValue(key, out var editor)) Opened[key] = editor = new AppearanceEditor(Bytes(set.Model)!, tex, Bytes(set.LowModel), low);
        editor.FindAreas(editor.SuggestedAreas);
        return editor;
    }

    private static Lab Mean(byte[] texture, int[] areaOf, Func<int, bool> area)
    {
        var tex = new ArmorTexture(texture);
        var (pal, idx) = (tex.GetPalette(), tex.GetIndices());
        double l = 0, a = 0, b = 0, n = 0;
        for (var i = 0; i < idx.Length; i++)
        {
            if (!area(areaOf[i])) continue;
            var c = Lab.FromRgb(pal[4 * idx[i]], pal[4 * idx[i] + 1], pal[4 * idx[i] + 2]);
            (l, a, b, n) = (l + c.L, a + c.A, b + c.B, n + 1);
        }

        return new Lab(l / n, a / n, b / n);
    }

    [TestCase("DRUNK.LMP", "drunk.tex")]
    [TestCase("BARTEND.LMP", "bartender.tex")]
    [TestCase("ETHON.LMP", "ethon.tex")]
    [TestCase("HOOCHIE.LMP", "hoochie.tex")]
    [TestCase("BARTLEY.LMP", "shopkeep1.tex")]
    public void ACharacterHasSkinAndOtherAreas(string archive, string texture)
    {
        var editor = Open(archive, texture, out _, out _);
        var areas = editor.Areas.Areas;
        Assert.That(areas.Count, Is.InRange(6, 14));
        Assert.That(areas.Select(a => a.Name).Distinct().Count(), Is.EqualTo(areas.Count), "names are told apart");
        Assert.That(areas.Sum(a => a.Share), Is.EqualTo(1).Within(1e-6));
        Assert.That(areas.Count(a => a.IsSkin), Is.EqualTo(1));
        Assert.That(editor.HasLow, Is.True);
    }

    [TestCase("DRUNK.LMP", "drunk.tex")]
    [TestCase("BARTEND.LMP", "bartender.tex")]
    [TestCase("HOOCHIE.LMP", "hoochie.tex")]
    public void HairIsFound(string archive, string texture) =>
        Assert.That(Open(archive, texture, out _, out _).Areas.Areas.Count(a => a.IsHair), Is.EqualTo(1));

    [Test]
    public void MoreAreasSplitTheOnesThereAre()
    {
        var editor = Open("DRUNK.LMP", "drunk.tex", out _, out _);
        editor.FindAreas(6);
        var before = editor.Areas;
        var from = editor.FindAreas(12);
        Assert.That(editor.Areas.Areas.Count, Is.GreaterThan(before.Areas.Count));
        Assert.That(from.Count, Is.EqualTo(editor.Areas.Areas.Count));
        long same = 0, all = 0;
        for (var i = 0; i < before.AreaOf.Length; i++)
        {
            if (before.AreaOf[i] < 0) continue;
            all++;
            if (from[editor.Areas.AreaOf[i]] == before.AreaOf[i]) same++;
        }

        Assert.That((double)same / all, Is.GreaterThan(0.95));
    }

    [Test]
    public void NoChangesGiveTheSameBytes()
    {
        var editor = Open("DRUNK.LMP", "drunk.tex", out var tex, out var low);
        Assert.That(editor.Apply(new Dictionary<int, AreaChange>()).Texture, Is.EqualTo(tex));
        Assert.That(editor.ApplyToLow(new Dictionary<int, AreaChange>())!.Value.Texture, Is.EqualTo(low));
    }

    [TestCase("DRUNK.LMP", "drunk.tex")]
    [TestCase("BARTEND.LMP", "bartender.tex")]
    [TestCase("NEBBISH.LMP", "nebbish.tex")]
    [TestCase("TMAN2.LMP", "bp_costume2.tex")]
    [TestCase("TWOMAN2.LMP", "woman2.tex")]
    [TestCase("WOLF.LMP", "wolf_regular.tex")]
    [TestCase("UHULK.LMP", "hulk1.tex")]
    public void AnAreaTakesItsNewColourAndTheOthersKeepTheirs(string archive, string texture)
    {
        var editor = Open(archive, texture, out var tex, out var low);
        var area = Enumerable.Range(0, editor.Areas.Areas.Count).First(a => !editor.Areas.Areas[a].IsSkin);
        var blue = AreaPresets.Cloth.First(p => p.Name == "Royal blue").Gradient;
        var was = editor.GradientOf(area);
        var changes = new Dictionary<int, AreaChange> { [area] = new AreaEdit(was).With(was.Fitted(blue)).ToChange() };

        var (made, report) = editor.Apply(changes);
        Check(tex, made, editor.Areas.AreaOf, report);
        Assert.That(Mean(made, editor.Areas.AreaOf, a => a == area).Hue, Is.InRange(255, 310), "blue");
        if (low == null) return;

        var (lowMade, lowReport) = editor.ApplyToLow(changes)!.Value;
        Check(low, lowMade, editor.LowAreas!.AreaOf, lowReport);
        Lab detailed = Mean(made, editor.Areas.AreaOf, a => a == area), far = Mean(lowMade, editor.LowAreas.AreaOf, a => a == area);
        Assert.That(Math.Sqrt(Math.Pow(detailed.L - far.L, 2) + Math.Pow(detailed.A - far.A, 2) + Math.Pow(detailed.B - far.B, 2)), Is.LessThan(12),
            "the low copy looks like the detailed one");

        void Check(byte[] before, byte[] after, int[] areaOf, RecolourReport what)
        {
            Assert.That(after.Length, Is.EqualTo(before.Length));
            Assert.That(ArmorTexture.Problem(after), Is.Null);
            var (x, y) = (new ArmorTexture(before), new ArmorTexture(after));
            var (px, py, ix, iy) = (x.GetPalette(), y.GetPalette(), x.GetIndices(), y.GetIndices());
            var most = 0;
            long moved = 0, others = 0;
            for (var i = 0; i < ix.Length; i++)
            {
                if (areaOf[i] < 0 || areaOf[i] == area) continue;
                others++;
                for (var c = 0; c < 3; c++)
                {
                    var step = Math.Abs(px[4 * ix[i] + c] - py[4 * iy[i] + c]);
                    most = Math.Max(most, step);
                    moved += step;
                }
            }

            Assert.That(most, Is.LessThanOrEqualTo(what.KeptShift), "no kept colour moved further than reported");
            Assert.That(moved / (3.0 * others), Is.LessThan(1.5), "and hardly any moved to be seen");
            var alpha = Enumerable.Range(0, ix.Length).Where(i => areaOf[i] >= 0).Max(i => Math.Abs(px[4 * ix[i] + 3] - py[4 * iy[i] + 3]));
            Assert.That(alpha, Is.LessThanOrEqualTo(8), "transparency stays, to a few of its 128 steps");
        }
    }

    [Test]
    public void TheAreaUnderAPointIsTheTexelsArea()
    {
        var editor = Open("DRUNK.LMP", "drunk.tex", out _, out _);
        var i = Array.FindIndex(editor.Areas.AreaOf, a => a == 2);
        Assert.That(editor.AreaAt((i % editor.Width + 0.5) / editor.Width, (i / editor.Width + 0.5) / editor.Height), Is.EqualTo(2));
    }

    [Test]
    public void AStubIsNoModel() => Assert.That(AppearanceEditor.Problem(new byte[0x20], new byte[0x20]), Is.Not.Null);
}
