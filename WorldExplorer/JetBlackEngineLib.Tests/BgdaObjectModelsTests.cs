using JetBlackEngineLib.Data.World;
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The models the level view draws Dark Alliance objects with (BgdaObjectModels, generated from the executable) and the
/// colour-coded markers for objects (BgdaObjectMarkers). The names were checked against the archives on the game's disc;
/// the test that the executable names them uses the stock SLES_506.72 in Test_files (skipped when it is not present).
/// </summary>
[TestFixture]
public class BgdaObjectModelsTests
{
    [Test]
    public void EveryClassWithAModelIsAClassTheGameCreates()
    {
        foreach (var name in BgdaObjectModels.ByClass.Keys)
        {
            Assert.That(BgdaObjectClasses.Find(name), Is.Not.Null, name);
        }
    }

    [Test]
    public void TheModelComesFromTheClassArchiveOnTheDisc()
    {
        foreach (var (name, model) in BgdaObjectModels.ByClass)
        {
            Assert.That(model.Archive, Is.EqualTo(BgdaObjectClasses.Find(name)!.Archive), name);
            Assert.That(BgdaObjectClasses.DiscArchives.ContainsKey(model.Archive), Is.True, $"{name}: {model.Archive}");
            Assert.That(model.Archive, Does.EndWith(".lmp"), name);
            Assert.That(model.Model, Does.EndWith(".vif"), name);
            Assert.That(model.Texture, Does.EndWith(".tex"), name);
        }
    }

    [TestCase("Lizardman", "lizardm.lmp", "lizardman.vif", "lizardman.tex")]
    [TestCase("TownMale1", "tman1.lmp", "man1.vif", "man1.tex")]
    [TestCase("TownFemale2", "twoman2.lmp", "woman2.vif", "woman2.tex")]
    [TestCase("FrostGiant", "fgiant.lmp", "frostg.vif", "frostg.tex")]
    [TestCase("Cat", "cat.lmp", "cata.vif", "cata.tex")]
    [TestCase("OnyxBarrel", "ox_plt.lmp", "onyx_barrel.vif", "onyx_barrel.tex")]
    [TestCase("Stonejar2", "stonejar.lmp", "stonejar2.vif", "stonejar2.tex")]
    [TestCase("Keledon", "keledon.lmp", "keledon.vif", "keledon.tex")]
    [TestCase("SaveCrystal", "crystal.lmp", "book.vif", "book.tex")]
    public void ClassesWithSeveralModelsInTheirArchiveGetTheirOwn(string name, string archive, string model, string texture)
    {
        Assert.That(BgdaObjectModels.Find(name), Is.EqualTo(new BgdaObjectModel(archive, model, texture)));
    }

    [TestCase("Player1")]
    [TestCase("Torch")]
    [TestCase("DoorSwing")]
    [TestCase("Blocker")]
    [TestCase("ForceField")]
    [TestCase("OnyxFlag3b")] // the game names banner2.vif, which onyxhr.lmp doesn't hold
    [TestCase("spittingFish")]
    public void ClassesWithNoModelOfTheirOwnHaveNone(string name)
    {
        Assert.That(BgdaObjectModels.Find(name), Is.Null);
    }

    [Test]
    public void TheExecutableNamesEveryArchiveModelAndTexture()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");

        var exe = File.ReadAllBytes(Path.Combine(dir!.FullName, "Test_files", "SLES_506.72"));
        bool Names(string s)
        {
            var needle = Encoding.ASCII.GetBytes("\0" + s + "\0");
            return exe.AsSpan().IndexOf(needle) >= 0;
        }

        foreach (var (name, model) in BgdaObjectModels.ByClass)
        {
            Assert.That(Names(model.Archive) && Names(model.Model) && Names(model.Texture), Is.True, name);
        }
    }

    // ─────────────────────────────── markers ───────────────────────────────

    [TestCase("Lizardman", BgdaMarkerKind.Monster)]
    [TestCase("Wisp", BgdaMarkerKind.Monster)]
    [TestCase("TownMale1", BgdaMarkerKind.Character)]
    [TestCase("NPC", BgdaMarkerKind.Character)]
    [TestCase("Cat", BgdaMarkerKind.Animal)]
    [TestCase("Player1", BgdaMarkerKind.PlayerStart)]
    [TestCase("PotA1", BgdaMarkerKind.Prop)]
    [TestCase("UserParamProp", BgdaMarkerKind.Prop)]
    [TestCase("Gold", BgdaMarkerKind.Item)]
    [TestCase("ItemProp", BgdaMarkerKind.Item)]
    [TestCase("Torch", BgdaMarkerKind.Effect)]
    [TestCase("Lantern", BgdaMarkerKind.Effect)]
    [TestCase("arrowShooter", BgdaMarkerKind.Trap)]
    [TestCase("DoorSwing", BgdaMarkerKind.Mechanism)]
    [TestCase("RollDoor", BgdaMarkerKind.Mechanism)]
    [TestCase("Blocker", BgdaMarkerKind.Logic)]
    [TestCase("PokeReflector", BgdaMarkerKind.Logic)]
    [TestCase("charAmbient_Light", BgdaMarkerKind.Light)]
    [TestCase("WaterSpout", BgdaMarkerKind.Effect)]
    [TestCase("spittingFish", BgdaMarkerKind.Effect)] // a class of Spitting Fish's (BgdaAddedClasses)
    [TestCase("Zap", BgdaMarkerKind.Unknown)]
    public void EachObjectHasTheMarkerForWhatItIs(string name, BgdaMarkerKind kind)
    {
        Assert.That(BgdaObjectMarkers.KindOf(name), Is.EqualTo(kind));
    }

    [Test]
    public void EveryClassTheGameCreatesHasAMarker()
    {
        foreach (var c in BgdaObjectClasses.All.Concat(BgdaAddedClasses.All))
        {
            Assert.That(BgdaObjectMarkers.KindOf(c.Name), Is.Not.EqualTo(BgdaMarkerKind.Unknown), c.Name);
        }
    }

    [Test]
    public void OnlyNpcAndWispAreCreaturesWithoutAModel()
    {
        // a class with no model is drawn as its marker in Rendered mode: none of them should be a creature
        var creatures = new[] { BgdaMarkerKind.Character, BgdaMarkerKind.Animal };
        var modelless = BgdaObjectClasses.All.Where(c => BgdaObjectModels.Find(c.Name) == null).Select(c => c.Name).ToList();
        Assert.That(modelless.Where(n => creatures.Contains(BgdaObjectMarkers.KindOf(n))), Is.EquivalentTo(new[] { "NPC" }));
        Assert.That(modelless.Where(n => BgdaObjectMarkers.KindOf(n) == BgdaMarkerKind.Monster), Is.EquivalentTo(new[] { "Wisp" }));
    }
}
