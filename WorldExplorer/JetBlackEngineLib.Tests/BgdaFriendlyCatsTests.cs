using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Friendly Cats (BgdaExecutable.Cats.cs) on the stock PAL executable in Test_files (skipped when it is not present), with every
/// other patch WorldExplorer writes, and a Cat's type= and color= as the game reads them (LevelObjects). Tested in the game
/// (PCSX2, 30 Nov 2026): the Tavern's cat with color=3 and type=1 got coat 2 (catc), sat and no longer stopped Pete talking to
/// the Tavern's people. 1 Dec 2026: with the sitting-cat parts in memory, a stand order (what cutscenes and conversations send)
/// sat a frozen type=1 cat down, and one sent during a sitting idle blended in. BGDA_patches/cat-friendly-2/tools/catpatch.py
/// writes the same bytes, and updates cat-friendly-1 executables as WorldExplorer does.
/// </summary>
[TestFixture]
public class BgdaFriendlyCatsTests
{
    private const int PatchFileOffset = 0x99BC0;

    /// <summary>The file offsets and lengths Friendly Cats writes: the constructor, the think's call, SetState, its jump table.</summary>
    private static readonly (int Offset, int Length)[] PatchRegions =
    {
        (PatchFileOffset, BgdaExecutable.FriendlyCatsLength), (0x99D24, 4), (0x9A200, 0x7C), (0x212F00, 0x10)
    };

    /// <summary>The stock executable with Friendly Cats, as catpatch.py (cat-friendly-2) writes it from the stock file.</summary>
    private const string FriendlyMd5 = "6d4b8ceb59ee18fb2496d16321c445a2";

    /// <summary>The stock executable with the first version of Friendly Cats (cat-friendly-1: the constructor only).</summary>
    private const string FirstVersionMd5 = "69ce6732fb8a599e4dbf7deeea9083d6";

    private string _stockPath = "";
    private byte[] _stockBytes = Array.Empty<byte>();
    private string _workDir = "";

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72")))
        {
            dir = dir.Parent;
        }

        if (dir == null)
        {
            Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        }

        _stockPath = Path.Combine(dir!.FullName, "Test_files", "SLES_506.72");
        _stockBytes = File.ReadAllBytes(_stockPath);
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaFriendlyCatsTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private BgdaExecutable Stock() => BgdaExecutable.Open(_stockPath);

    private (BgdaExecutable Exe, byte[] Bytes) SaveAndReopen(BgdaExecutable exe, string name)
    {
        var path = Path.Combine(_workDir, name);
        exe.Save(path);
        return (BgdaExecutable.Open(path), File.ReadAllBytes(path));
    }

    private BgdaExecutable FromBytes(byte[] bytes, string name)
    {
        var path = Path.Combine(_workDir, name);
        File.WriteAllBytes(path, bytes);
        return BgdaExecutable.Open(path);
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private static List<int> Differences(byte[] a, byte[] b) =>
        Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).ToList();

    private static bool InPatch(int offset) => PatchRegions.Any(r => offset >= r.Offset && offset < r.Offset + r.Length);

    /// <summary>The stock file with the first version of Friendly Cats: the patched constructor and nothing else.</summary>
    private byte[] FirstVersionBytes()
    {
        var exe = Stock();
        exe.SetFriendlyCats(true);
        var (_, patched) = SaveAndReopen(exe, "for-first-version");
        var bytes = (byte[])_stockBytes.Clone();
        Array.Copy(patched, PatchFileOffset, bytes, PatchFileOffset, BgdaExecutable.FriendlyCatsLength);
        return bytes;
    }

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesCat()
    {
        Assert.That(Stock().GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.Off));
        Assert.That(Stock().HasFriendlyCats, Is.False);
    }

    [Test]
    public void ThePatchChangesTheCatCodeOnly()
    {
        var exe = Stock();
        exe.SetFriendlyCats(true);
        var (reopened, bytes) = SaveAndReopen(exe, "on");
        Assert.That(reopened.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.On));
        Assert.That(reopened.HasFriendlyCats, Is.True);
        Assert.That(Md5(bytes), Is.EqualTo(FriendlyMd5), "the same file catpatch.py writes");
        Assert.That(bytes.Length, Is.EqualTo(_stockBytes.Length));
        var changed = Differences(_stockBytes, bytes);
        Assert.That(changed, Is.Not.Empty);
        Assert.That(changed.Where(o => !InPatch(o)), Is.Empty, "only the constructor, the think's call, SetState and its table");
        foreach (var (offset, length) in PatchRegions)
            Assert.That(changed.Any(o => o >= offset && o < offset + length), Is.True, $"0x{offset:X} is written");

        reopened.SetFriendlyCats(true); // already in: nothing changes
        var (_, again) = SaveAndReopen(reopened, "on-again");
        Assert.That(again, Is.EqualTo(bytes));

        reopened.SetFriendlyCats(false);
        var (off, offBytes) = SaveAndReopen(reopened, "off");
        Assert.That(off.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.Off));
        Assert.That(offBytes, Is.EqualTo(_stockBytes), "taking it out gives the stock file back");
    }

    [Test]
    public void TheFirstVersionIsUpdated()
    {
        var first = FromBytes(FirstVersionBytes(), "first");
        Assert.That(Md5(File.ReadAllBytes(Path.Combine(_workDir, "first"))), Is.EqualTo(FirstVersionMd5),
            "the file cat-friendly-1's catpatch.py writes");
        Assert.That(first.GetFriendlyCatsState(out var detail), Is.EqualTo(FriendlyCatsState.FirstVersion));
        Assert.That(detail, Does.Contain("first version"));
        Assert.That(first.HasFriendlyCats, Is.False);

        first.SetFriendlyCats(true);
        var (updated, updatedBytes) = SaveAndReopen(first, "first-updated");
        Assert.That(updated.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.On));
        Assert.That(Md5(updatedBytes), Is.EqualTo(FriendlyMd5), "the same as putting it into the stock file");

        var second = FromBytes(FirstVersionBytes(), "first-again");
        second.SetFriendlyCats(false);
        var (_, offBytes) = SaveAndReopen(second, "first-off");
        Assert.That(offBytes, Is.EqualTo(_stockBytes), "taking the first version out gives the stock file back");
    }

    [Test]
    public void TheSittingPartsWithoutTheConstructorAreLeftAlone()
    {
        var exe = Stock();
        exe.SetFriendlyCats(true);
        var (_, patched) = SaveAndReopen(exe, "for-mixed");
        Array.Copy(_stockBytes, PatchFileOffset, patched, PatchFileOffset, BgdaExecutable.FriendlyCatsLength);
        var mixed = FromBytes(patched, "mixed");
        Assert.That(mixed.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.Unknown));
        Assert.Throws<InvalidOperationException>(() => mixed.SetFriendlyCats(true));
    }

    [TestCase(0x00198AC0 + 0x6C, "a word of the constructor before the patch")]
    [TestCase(0x00198BC0 + 0x40, "a word the patch rewrites")]
    [TestCase(0x00199200 + 0x10, "the Cat's SetState handlers")]
    [TestCase(0x00311F04, "the Cat's SetState jump table")]
    [TestCase(0x00198D24, "the think's call of the layer fade")]
    [TestCase(0x00325418, "the \"color\" property name")]
    [TestCase(0x003253E0, "the \"type\" property name")]
    public void ChangedCodeIsLeftAlone(int va, string what)
    {
        var bytes = (byte[])_stockBytes.Clone();
        bytes[va - 0xFF000] ^= 0x01;
        var exe = FromBytes(bytes, "changed");
        Assert.That(exe.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.Unknown), what);
        Assert.Throws<InvalidOperationException>(() => exe.SetFriendlyCats(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetFriendlyCats(false));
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
            if (exe.GetMiniBeholdersState() == MiniBeholdersState.Off && exe.MiniBeholdersCantGoIn() == null) exe.SetMiniBeholders(true);
        }

        // the others first, then the cats
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.Off), "no other patch touches the Cat's code");
        var states = States(others);
        others.SetFriendlyCats(true);
        var (catsLast, catsLastBytes) = SaveAndReopen(others, "others-cats");
        Assert.That(catsLast.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.On));
        Assert.That(States(catsLast), Is.EqualTo(states), "the other patches are as they were");
        var changed = Differences(othersBytes, catsLastBytes);
        Assert.That(changed, Is.Not.Empty);
        Assert.That(changed.Where(o => !InPatch(o)), Is.Empty);

        // the cats first, then the others: the same file
        var second = Stock();
        second.SetFriendlyCats(true);
        AllTheOthers(second);
        var (catsFirst, catsFirstBytes) = SaveAndReopen(second, "cats-others");
        Assert.That(catsFirst.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.On));
        Assert.That(catsFirstBytes, Is.EqualTo(catsLastBytes));

        // three players off and on again keep it
        catsFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        catsFirst.DisableThreePlayers();
        Assert.That(catsFirst.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.On));
        catsFirst.EnableThreePlayers();
        Assert.That(catsFirst.GetFriendlyCatsState(), Is.EqualTo(FriendlyCatsState.On));
    }

    private static string States(BgdaExecutable exe) => string.Join(", ",
        exe.GetThreePlayerState(), exe.GetHudLayoutState(), exe.GetCorrosiveState(), exe.GetGlowStylesState(),
        exe.GetBorrowedSpellsState(), exe.GetDifficultyState(), exe.GetItemPropFixState(), exe.GetMiniBeholdersState());

    // ─────────────────────────────── type= and color= ───────────────────────────────

    [TestCase(new[] { "type=1" }, 1)]
    [TestCase(new[] { "type=0" }, 0)]
    [TestCase(new[] { "type=2", "type=0" }, 2)]
    [TestCase(new[] { "type= 3x" }, 3)]
    [TestCase(new[] { "type=yes" }, 0)]
    [TestCase(new[] { "Type=1" }, null)]
    [TestCase(new[] { "type =1" }, null)]
    [TestCase(new[] { "typeX=1" }, null)]
    [TestCase(new string[0], null)]
    public void TypeIsTheFirstTypePropertyAsAtoiReadsIt(string[] properties, int? expected)
    {
        Assert.That(LevelObjects.CatTypeValue(properties), Is.EqualTo(expected));
    }

    [TestCase(1, 0)]
    [TestCase(3, 2)]
    [TestCase(9, 8)]
    [TestCase(0, null)]
    [TestCase(10, null)]
    [TestCase(-1, null)]
    [TestCase(null, null)]
    public void ColorOneToNineIsCataToCati(int? color, int? coat)
    {
        Assert.That(LevelObjects.CatCoat(color), Is.EqualTo(coat));
    }

    [Test]
    public void TheFireplaceCatSitsInItsCoatAndDoesNotBlockTalking()
    {
        var exe = Stock();
        exe.SetFriendlyCats(true);
        var check = exe.CheckCat(new[] { "type=1", "color=3" });
        Assert.That(check.Sits, Is.True);
        Assert.That(check.Coat, Is.EqualTo(2));
        Assert.That(check.Problems, Is.Empty);
        Assert.That(check.Note, Does.Contain("catc.tex"));
        Assert.That(check.Note, Does.Contain("even through cutscenes and conversations"));
    }

    [Test]
    public void WithTheFirstVersionASittingCatStandsUpInCutscenes()
    {
        var check = FromBytes(FirstVersionBytes(), "first-check").CheckCat(new[] { "type=1", "color=3" });
        Assert.That(check.Sits, Is.True);
        Assert.That(check.Coat, Is.EqualTo(2), "the first version reads color= too");
        Assert.That(check.Note, Does.Contain("stand up and wander"));
        Assert.That(check.Note, Does.Not.Contain("stops the heroes talking"));
        Assert.That(check.Problems, Has.Some.Contains("first version of Friendly Cats"));
    }

    [Test]
    public void WithoutThePatchACatBlocksTalkingAndItsCoatIsRandom()
    {
        var check = Stock().CheckCat(new[] { "color=3" });
        Assert.That(check.Sits, Is.False);
        Assert.That(check.Coat, Is.Null);
        Assert.That(check.Problems, Has.Some.Contains("hasn't Friendly Cats"));
        Assert.That(check.Problems, Has.Some.Contains("doesn't read color="));
    }

    [Test]
    public void PropertiesTheGameDoesNotReadAreNamed()
    {
        var problems = LevelObjects.CatUnread(new[] { "Color=3", "type=yes", "color=12", "color=2", "type =1" });
        Assert.That(problems, Has.Some.Contains("\"Color=3\""));
        Assert.That(problems, Has.Some.Contains("\"type=yes\" has no number"));
        Assert.That(problems, Has.Some.Contains("\"color=12\" isn't 1 to 9"));
        Assert.That(problems, Has.Some.Contains("Only the first color= counts"));
        Assert.That(problems, Has.Some.Contains("\"type =1\""));
        Assert.That(LevelObjects.CatUnread(new[] { "type=1", "color=0" }), Is.Empty, "color=0 asks for a random coat");
    }
}
