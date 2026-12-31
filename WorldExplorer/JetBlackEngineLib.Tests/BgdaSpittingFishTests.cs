using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Spitting Fish (BgdaExecutable.Fish.cs) on the stock PAL executable in Test_files (skipped when it is not present), a spittingFish's
/// drop= and distance= as the patch reads them (LevelObjects), and the app putting it and Friendly Cats into the executable when such an
/// object is added (LevelPatch). Played in the game (PCSX2, 31 Dec 2026): Town's and CutTown's fountain, and on coming back to Town.
/// BGDA_patches/spitting-fish-2/tools/fishpatch.py writes the same bytes, and updates spitting-fish-1 executables as WorldExplorer does.
/// </summary>
[TestFixture]
public class BgdaSpittingFishTests
{
    /// <summary>The file offsets and lengths Spitting Fish writes: the WaterSpout's per-frame function and the three words that lead to it.</summary>
    private static readonly (int Offset, int Length)[] PatchRegions =
    {
        (0x8CA38, 0x924), (0x24770, 4), (0x247B0, 4), (0x98494, 4)
    };

    /// <summary>The stock executable with Spitting Fish, as fishpatch.py (spitting-fish-2) writes it from the stock file.</summary>
    private const string FishMd5 = "48441313a6bd203bd35209b398f95563";

    /// <summary>What the first version (spitting-fish-1) wrote over the WaterSpout's per-frame function, compressed.</summary>
    private const string FirstVersion =
        "eNrtVO9vU2UUfnp7O+6wmstWsDV161i7dRFdYRJUGnZ36S77gTI3o8YIdDAni24Wh5/8UhtjkBBGilnAGFNqZ/DLisxETehW6ywzzsQQE79oikZGDIlZ" +
        "/BU+kFyf93Yb0/gH+IG3OTn3fc95n3PO8z4pUF4nzVxjFDNmD6ZMDRfMED40fThvBuJxdEFKOqC5PFgXHm6ucAovAWrP9OaGb2hzmVNj3cypO31AkrFx" +
        "3K/2EbH+RB2iagW2jN/Lu6KG+UCFM+BL2YVXkWn8iV7BpqIb9UUv/EUV7zcGNEhefNAI5GfDsH0hwW7oimwANlr+ZxlF/w3zS5cMJWDlB1N2ROORy60O" +
        "J+A/YZq9DVdNrUbU+96E6sPmhkqrfspUkMqKmiJf3Ps28/qYm/VPhxxOL+4vdkJK1EIPykv9FgIy+4XUAaQZS9qg++nT5KlEnkrkqUSeSuSppOCKPYZc" +
        "o8o5nAgUXWgosuYlGWcvKUhfkuDkHE4joToMFWsYVzh3JXPWGJqiGHG10gjzXON5hOeFh2VD0mVD7xKz38p5Ta3gPnWNuNdETWJf80AJ3zmobB0JV4b3" +
        "/960Nb5tbRjBY5F4K33oWAQ+zvt0HE4c97+TSYy51Q7UqZ3gd1Zy8SWRiPgQNyQ4iA3DBlEjepURQ8YLgd/MF9ejDsaDIdELcN20tQsv6gu/SO2A2jl3" +
        "RnGKPflTAz6f5IEjLM4u5if8jFscqeToylK+Qn2p1JrQWOBknjc3JkehP0SeN7mRzmrVEupCBWhu4T9HYA64a2+F8465tMT4GHWZ7ubbeFgvAkwWklXo" +
        "RlVa1N1PnWZY1wN7+K18/6xE/YQhkV97MaHCKLgh9gvcLyznf7SSf9Avo39WwYFZmwLyIhnEX6DgpPIc50vs25rHx3kWV+aZMIVeLl+gbkKCn4mSBM0r" +
        "7tw008eXeV7m4cZUYqyeWsvzfoj3g+TCg6qwlu9tAHYXZTxaVPAY9RQ5oaI9uQ4GJ9yVrEZH0oXO5Hp0JTegO3k39CRpyLJPP/WQdXOv0nvoBY+zexxO" +
        "H7V/D/TxX0zN5UVvg425i1OJ7B809pFl/VJwaSaNvcWe3Mf3kNDSYm8r/0PENWpCz8RyrWKXXxW/lQOU4/FW9al9sPFHNbSVrbxaWqasuPiuxepVxkc0" +
        "QarzbT0zbp7Z8PX8/A5hq/J2iPspxgX+ajyxBgcXrPgi43arvqaVIzENvrQuDpZz/1lfxD/WER9m/VhbtG8PTK7lqCrT+PpfnXXkuNUXHdQ91W/1Ga9s" +
        "HwC6j9LepW2gjRX+zK39rn5a2Pz8fC71bzypjFnGS7UJLIGZsuYejzxBjBjtDdpGGjGmJ3f9aNn1xz+Z7vmv/ui9zT88AszttPrj+ItWf9vbDy1hnV7B" +
        "2z0zuavfslddkzOvVE/oN055dwp+xNsPjAwcrgnWuCAJDs/x/dL622c+zYt3N/q6ttfeV7tNxJqebf7s15uH9b+CF/PizZ8Z3Lu9NlizzcZr8uhwGL73" +
        "9DePHt2xhSgDQ6NH+kcOPif6bRL7l1+Kie/R2NCRI0MjzxtDo4dwe91e/7P1NyJos34=";

    private string _stockPath = "";
    private byte[] _stockBytes = Array.Empty<byte>();
    private string _workDir = "";

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) return; // the tests that need it say so (Stock)
        _stockPath = Path.Combine(dir.FullName, "Test_files", "SLES_506.72");
        _stockBytes = File.ReadAllBytes(_stockPath);
    }

    [SetUp]
    public void MakeWorkDirectory()
    {
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaSpittingFishTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [TearDown]
    public void RemoveWorkDirectory()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private BgdaExecutable Stock()
    {
        if (_stockPath.Length == 0) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        return BgdaExecutable.Open(_stockPath);
    }

    private static BgdaExecutable From(byte[] bytes) => BgdaExecutable.FromBytes((byte[])bytes.Clone(), "SLES_506.72");

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private static List<int> Differences(byte[] a, byte[] b) =>
        Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).ToList();

    private static bool InPatch(int offset) => PatchRegions.Any(r => offset >= r.Offset && offset < r.Offset + r.Length);

    /// <summary>The stock file with the first version of Spitting Fish.</summary>
    private byte[] FirstVersionBytes()
    {
        var exe = Stock();
        exe.SetSpittingFish(true); // the three words are the same in both
        var bytes = exe.ToArray();
        using var packed = new ZLibStream(new MemoryStream(Convert.FromBase64String(FirstVersion)), CompressionMode.Decompress);
        using var code = new MemoryStream();
        packed.CopyTo(code);
        Assert.That(code.Length, Is.EqualTo(PatchRegions[0].Length));
        code.ToArray().CopyTo(bytes, PatchRegions[0].Offset);
        return bytes;
    }

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockMakesNothingOfAFish()
    {
        Assert.That(Stock().GetSpittingFishState(out var detail), Is.EqualTo(SpittingFishState.Off));
        Assert.That(detail, Does.Contain("makes nothing of a spittingFish"));
        Assert.That(Stock().HasSpittingFish, Is.False);
    }

    [Test]
    public void ThePatchChangesTheWaterSpoutsCodeAndThreeWordsOnly()
    {
        var exe = Stock();
        exe.SetSpittingFish(true);
        var bytes = exe.ToArray();
        Assert.That(Md5(bytes), Is.EqualTo(FishMd5), "the same file fishpatch.py writes");
        Assert.That(bytes, Has.Length.EqualTo(_stockBytes.Length));
        var changed = Differences(_stockBytes, bytes);
        Assert.That(changed.Where(o => !InPatch(o)), Is.Empty);
        foreach (var (offset, length) in PatchRegions)
            Assert.That(changed.Any(o => o >= offset && o < offset + length), Is.True, $"0x{offset:X} is written");

        var again = From(bytes);
        Assert.That(again.GetSpittingFishState(), Is.EqualTo(SpittingFishState.On));
        Assert.That(again.HasSpittingFish, Is.True);
        again.SetSpittingFish(true);
        Assert.That(again.ToArray(), Is.EqualTo(bytes), "already in: nothing changes");

        again.SetSpittingFish(false);
        Assert.That(again.GetSpittingFishState(), Is.EqualTo(SpittingFishState.Off));
        Assert.That(again.ToArray(), Is.EqualTo(_stockBytes), "taking it out gives the stock file back");
    }

    [Test]
    public void TheFirstVersionIsUpdated()
    {
        var first = From(FirstVersionBytes());
        Assert.That(first.GetSpittingFishState(out var detail), Is.EqualTo(SpittingFishState.FirstVersion));
        Assert.That(detail, Does.Contain("first version"));
        Assert.That(first.HasSpittingFish, Is.False);
        Assert.That(first.CheckFish(Array.Empty<string>()).Problems, Has.Some.Contains("first version of Spitting Fish"));

        first.SetSpittingFish(true);
        Assert.That(Md5(first.ToArray()), Is.EqualTo(FishMd5), "the same as putting it into the stock file");

        var second = From(FirstVersionBytes());
        second.SetSpittingFish(false);
        Assert.That(second.ToArray(), Is.EqualTo(_stockBytes), "taking the first version out gives the stock file back");
    }

    [TestCase(0x0018BA38, "the first word the patch rewrites")]
    [TestCase(0x0018C358, "the last word the patch rewrites")]
    [TestCase(0x00123770, "the factory's compare")]
    [TestCase(0x001237B0, "the constructor call")]
    [TestCase(0x00197494, "the constructor's properties")]
    public void ChangedCodeIsLeftAlone(int va, string what)
    {
        Stock();
        foreach (var on in new[] { false, true })
        {
            var exe = Stock();
            exe.SetSpittingFish(on);
            var bytes = exe.ToArray();
            bytes[va - 0xFF000] ^= 0x01;
            var changed = From(bytes);
            Assert.That(changed.GetSpittingFishState(), Is.EqualTo(SpittingFishState.Unknown), what);
            Assert.Throws<InvalidOperationException>(() => changed.SetSpittingFish(true));
            Assert.Throws<InvalidOperationException>(() => changed.SetSpittingFish(false));
            Assert.That(changed.ToArray(), Is.EqualTo(bytes));
        }
    }

    [Test]
    public void EveryOtherPatchLeavesItAndItLeavesThem()
    {
        void AllTheOthers(BgdaExecutable exe)
        {
            exe.EnableThreePlayers();
            exe.SetHudLayout(HudLayout.Default);
            exe.SetCorrosive(CorrosiveSettings.Default);
            exe.SetGlowSettings(exe.GetGlowSettings());
            exe.SetBorrowedSpells(BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings), FeatPatch.EnemyAiParts);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
            exe.SetItemPropFix(true);
            exe.SetFriendlyCats(true);
            exe.SetMiniBeholders(true);
            exe.SetSpiders(true);
            exe.SetChampions(true);
            exe.SetShadows(true);
            exe.SetWyrmlings(true);
            exe.SetPropsAwake(true);
            exe.SetPropModels(true);
        }

        var first = Stock();
        AllTheOthers(first);
        var others = first.ToArray();
        Assert.That(first.GetSpittingFishState(), Is.EqualTo(SpittingFishState.Off), "no other patch touches the WaterSpout's code");
        first.SetSpittingFish(true);
        var fishLast = first.ToArray();
        Assert.That(Differences(others, fishLast).Where(o => !InPatch(o)), Is.Empty);

        var second = Stock();
        second.SetSpittingFish(true);
        AllTheOthers(second);
        Assert.That(second.GetSpittingFishState(), Is.EqualTo(SpittingFishState.On));
        Assert.That(second.ToArray(), Is.EqualTo(fishLast), "the same file in either order");
    }

    [Test]
    public void ThePatchNotesNameIt()
    {
        var exe = Stock();
        exe.SetSpittingFish(true);
        var notes = BgdaPatchNotes.Compare(Stock(), exe).Features.Where(f => f.OnAfter).Select(f => f.Name);
        Assert.That(notes, Is.EqualTo(new[] { BgdaExecutable.SpittingFishName }));
    }

    // ─────────────────────────────── drop= and distance= ───────────────────────────────

    [TestCase(new string[0], 41, 50)]
    [TestCase(new[] { "drop=60" }, 60, 50)]
    [TestCase(new[] { "distance=35", "drop=20", "callName=Fish" }, 20, 35)]
    [TestCase(new[] { "drop=20", "drop=60" }, 20, 50)]
    [TestCase(new[] { "drop=0", "distance=-5" }, 41, 50)]
    [TestCase(new[] { "drop=deep" }, 41, 50)]
    [TestCase(new[] { "drop=12.9" }, 12, 50)]
    [TestCase(new[] { "Drop=60", "distance =35" }, 41, 50)]
    public void TheJetLandsWhereThePropertiesSay(string[] properties, int drop, int distance)
    {
        var check = BgdaExecutable.DescribeFish(properties);
        Assert.That((check.Drop, check.Distance), Is.EqualTo((drop, distance)));
        Assert.That(check.Note, Does.Contain($"lands {distance} units out").And.Contain($"{drop} units lower"));
        Assert.That(check.Note.Contains("downwards"), Is.EqualTo(drop > BgdaExecutable.FishLevelDrop));
    }

    [Test]
    public void ADeepDropLeavesTheMouthDownwards()
    {
        Assert.That(BgdaExecutable.DescribeFish(new[] { "drop=81" }).Note, Does.Not.Contain("downwards"));
        Assert.That(BgdaExecutable.DescribeFish(new[] { "drop=82" }).Note, Does.Contain("downwards"));
    }

    [Test]
    public void PropertiesThePatchDoesNotReadAreNamed()
    {
        var problems = LevelObjects.FishUnread(new[] { "Drop=30", "drop=0", "distance =20", "distance=30", "distance=40" });
        Assert.That(problems, Has.Count.EqualTo(4));
        Assert.That(problems, Has.Some.Contains("\"Drop=30\""));
        Assert.That(problems, Has.Some.Contains("\"drop=0\" isn't a whole number above 0"));
        Assert.That(problems, Has.Some.Contains("\"distance =20\""));
        Assert.That(problems, Has.Some.Contains("Only the first distance= counts"));
        Assert.That(LevelObjects.FishUnread(new[] { "drop=30", "distance=20", "callName=Fish", "dropped=1" }), Is.Empty);
    }

    [Test]
    public void TheExecutableHasToHaveIt()
    {
        var exe = Stock();
        Assert.That(exe.CheckFish(new[] { "drop=30" }).Problems, Has.Count.EqualTo(1).And.Some.Contains("hasn't Spitting Fish"));
        exe.SetSpittingFish(true);
        Assert.That(exe.CheckFish(new[] { "drop=30" }).Problems, Is.Empty);
    }

    // ─────────────────────────────── the class ───────────────────────────────

    [Test]
    public void TheFishIsAClassBesideTheGamesOwn()
    {
        var fish = BgdaAddedClasses.Find("spittingFish");
        Assert.That(fish, Is.Not.Null);
        Assert.That(BgdaAddedClasses.Find("SpittingFish"), Is.Null, "class names are exact");
        Assert.That(fish!.Archive, Is.Null);
        Assert.That(fish.Kind, Is.EqualTo(BgdaObjectKind.Object));
        Assert.That(fish.Size, Is.EqualTo(BgdaObjectClasses.Find(LevelObjects.WaterSpoutClass)!.Size), "it is made as a WaterSpout is");
        foreach (var c in BgdaAddedClasses.All) Assert.That(BgdaObjectClasses.Find(c.Name), Is.Null, c.Name);
        Assert.That(BgdaObjectGroups.Of("spittingFish"), Is.EqualTo(BgdaObjectGroups.Of("WaterSpout")));

        var slots = BgdaLevelBudget.CountSlots(new[] { "spittingFish", "spittingFish", "Zap" }, players: 0);
        Assert.That((slots.Small, slots.Medium, slots.Large, slots.NotCreated), Is.EqualTo((2, 0, 0, 0)));
    }

    [Test]
    public void TheLevelCheckKnowsIt()
    {
        static ObjectData At(string name) => new(name, 0, new float[] { 10, 20, 30 }, new List<string>());
        var issues = BgdaLevelCheck.Run(new BgdaLevelCheckInput
        {
            LevelName = "town", Objects = new List<ObjectData> { At("spittingFish"), At("SpittingFish") }
        });
        var unknown = issues.Where(i => i.Text.Contains("makes nothing of the class")).Select(i => i.Text).ToList();
        Assert.That(unknown, Has.Count.EqualTo(1));
        Assert.That(unknown[0], Does.Contain("\"SpittingFish\""));
    }

    // ─────────────────────────────── put in when an object is added ───────────────────────────────

    /// <summary>A disc folder with an executable, and its BG/DATA, where the level view looks from.</summary>
    private (string Exe, string Data) Disc(byte[] executable)
    {
        var data = Path.Combine(_workDir, "BG", "DATA");
        Directory.CreateDirectory(data);
        var exe = Path.Combine(_workDir, "SLES_506.72");
        File.WriteAllBytes(exe, executable);
        return (exe, data);
    }

    [Test]
    public void AddingAFishPutsItIntoTheExecutable()
    {
        Stock();
        var (exe, data) = Disc(_stockBytes);
        var put = LevelFishCheck.Patch.PutIn("", new[] { data });
        Assert.That(put.Outcome, Is.EqualTo(LevelPatchOutcome.PutIn), put.Message);
        Assert.That(put.Title, Is.EqualTo("Spitting Fish put into SLES_506.72"));
        Assert.That(put.Message, Does.Contain(exe).And.Contain("Put it in your game image"));
        Assert.That(Md5(File.ReadAllBytes(exe)), Is.EqualTo(FishMd5));
        var note = LevelFishCheck.Describe(new[] { "drop=30" }, "", new[] { data });
        Assert.That(note.Problem, Is.Null);
        Assert.That(note.Note, Does.Contain("30 units lower"));

        var written = File.GetLastWriteTimeUtc(exe);
        var second = LevelFishCheck.Patch.PutIn("", new[] { data });
        Assert.That(second.Outcome, Is.EqualTo(LevelPatchOutcome.AlreadyIn));
        Assert.That(File.GetLastWriteTimeUtc(exe), Is.EqualTo(written), "nothing is written the second time");
    }

    [Test]
    public void AddingAFishUpdatesTheFirstVersion()
    {
        var (exe, data) = Disc(FirstVersionBytes());
        Assert.That(LevelFishCheck.Describe(Array.Empty<string>(), "", new[] { data }).Problem, Does.Contain("first version"));
        var put = LevelFishCheck.Patch.PutIn("", new[] { data });
        Assert.That(put.Outcome, Is.EqualTo(LevelPatchOutcome.PutIn), put.Message);
        Assert.That(put.Title, Is.EqualTo("Spitting Fish updated in SLES_506.72"));
        Assert.That(Md5(File.ReadAllBytes(exe)), Is.EqualTo(FishMd5));
    }

    [Test]
    public void AnExecutableItDoesNotKnowIsLeftAlone()
    {
        Stock();
        var bytes = (byte[])_stockBytes.Clone();
        bytes[PatchRegions[0].Offset + 8] ^= 0x01;
        var (exe, data) = Disc(bytes);
        var put = LevelFishCheck.Patch.PutIn("", new[] { data });
        Assert.That(put.Outcome, Is.EqualTo(LevelPatchOutcome.NotPutIn));
        Assert.That(put.Message, Does.Contain("makes nothing of a spittingFish"));
        Assert.That(File.ReadAllBytes(exe), Is.EqualTo(bytes));
    }

    [Test]
    public void WithNoExecutableItSaysSo()
    {
        foreach (var (patch, name) in new[] { (LevelFishCheck.Patch, "Spitting Fish"), (LevelCatCheck.Patch, "Friendly Cats") })
        {
            var put = patch.PutIn("", new[] { _workDir });
            Assert.That(put.Outcome, Is.EqualTo(LevelPatchOutcome.NotPutIn));
            Assert.That(put.Title, Is.EqualTo($"No executable for {name}"));
            Assert.That(put.Path, Is.Null);
        }

        Assert.That(LevelFishCheck.Describe(Array.Empty<string>(), "", new[] { _workDir }).Note, Does.Contain("no executable to check against"));
    }

    [Test]
    public void AddingACatStillPutsFriendlyCatsIn()
    {
        var (exe, data) = Disc(Stock().ToArray());
        var put = LevelCatCheck.Patch.PutIn("", new[] { data });
        Assert.That((put.Outcome, put.Title), Is.EqualTo((LevelPatchOutcome.PutIn, "Friendly Cats put into SLES_506.72")));
        LevelFishCheck.Patch.PutIn("", new[] { data });
        var both = BgdaExecutable.Open(exe);
        Assert.That((both.HasFriendlyCats, both.HasSpittingFish), Is.EqualTo((true, true)), "a level can have cats and fish");
        Assert.That(LevelCatCheck.Patch.PutIn("", new[] { data }).Outcome, Is.EqualTo(LevelPatchOutcome.AlreadyIn));
    }
}
