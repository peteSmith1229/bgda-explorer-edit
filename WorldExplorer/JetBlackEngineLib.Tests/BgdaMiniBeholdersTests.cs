using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Mini beholders (BgdaExecutable.MiniBeholders.cs) on the stock PAL executable in Test_files (skipped when it is not present):
/// what WorldExplorer writes is minibeholder.py's (version 2, test 2's; version 1, test 1's, is brought up to date), taking it
/// out gives the game's bytes back, it and the feats patch share the feats pool without touching each other's stretches, every
/// other patch leaves it alone, and a Beholder's scale= is read as the game reads it. Both versions were confirmed in the game
/// (PCSX2, Cellar1 with four Beholders at scale=50, 29 Nov 2026): four mini beholders at half Xantam's size, and with version 2
/// their missiles, orbs and fire trails no longer hurt each other.
/// </summary>
[TestFixture]
public class BgdaMiniBeholdersTests
{
    /// <summary>The stock executable with version 2, as minibeholder.py writes it (make_worldexplorer_mini.py's StockV2Md5).</summary>
    private const string StockV2Md5 = "bde42543437895a53411cb2a04e73168";

    /// <summary>The stock executable with version 1, as minibeholder_v1.py writes it (StockV1Md5).</summary>
    private const string StockV1Md5 = "ec97d15bcd65a616eb9bd8d955c40f3b";

    private const int FileOffset = 0xFF000;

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaMiniBeholdersTests-" + Guid.NewGuid().ToString("N"));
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

    private static uint Word(byte[] bytes, int va) => BitConverter.ToUInt32(bytes, va - FileOffset);

    private static void SetWord(byte[] bytes, int va, uint word) => BitConverter.GetBytes(word).CopyTo(bytes, va - FileOffset);

    /// <summary>True when every byte of the file outside the mini beholders' hooks and stretches is as in <paramref name="other"/>.</summary>
    private static bool OnlyMiniDiffers(byte[] a, byte[] other) => Differences(a, other).All(i =>
        MiniBeholderPatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        MiniBeholderPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset));

    /// <summary>The stock file with version 1 written as minibeholder_v1.py writes it (test 1's).</summary>
    private byte[] StockWithVersion1()
    {
        var bytes = (byte[])_stockBytes.Clone();
        foreach (var (va, b64) in MiniBeholderPatch.V1Code) Convert.FromBase64String(b64).CopyTo(bytes, va - FileOffset);
        var block = new byte[MiniBeholderPatch.DataSize];
        Encoding.ASCII.GetBytes(MiniBeholderPatch.Mark).CopyTo(block, 0);
        BitConverter.GetBytes(1).CopyTo(block, MiniBeholderPatch.VersionAt);
        Array.Copy(_stockBytes, MiniBeholderPatch.XantamVTableVa - FileOffset, block, MiniBeholderPatch.VTableAt,
            MiniBeholderPatch.VTableSize);
        Encoding.ASCII.GetBytes(MiniBeholderPatch.ScaleKey).CopyTo(block, MiniBeholderPatch.ScaleKeyAt);
        block.CopyTo(bytes, MiniBeholderPatch.DataVa - FileOffset);
        foreach (var (va, _, patched) in MiniBeholderPatch.V1Hooks) SetWord(bytes, va, patched);
        return bytes;
    }

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.Off));
        Assert.That(exe.MiniBeholdersCantGoIn(), Is.Null);
        foreach (var (va, game, _, what) in MiniBeholderPatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
    }

    [Test]
    public void ItsSixStretchesAreWholeStretchesOfTheFeatsPool()
    {
        Assert.That(MiniBeholderPatch.Stretches.Length, Is.EqualTo(6));
        Assert.That(BgdaExecutable.MiniBeholdersBytes, Is.EqualTo(1296));
        foreach (var stretch in MiniBeholderPatch.Stretches)
            Assert.That(FeatPatch.Pool, Does.Contain(stretch), $"0x{stretch.Start:X8}");
        Assert.That(MiniBeholderPatch.DataVa, Is.EqualTo(0x00221950));
        Assert.That(MiniBeholderPatch.Stretches, Does.Contain((MiniBeholderPatch.DataVa, MiniBeholderPatch.DataVa + MiniBeholderPatch.DataSize)),
            "the data block is a whole stretch");
        // its code stays inside its stretches
        foreach (var (va, b64) in MiniBeholderPatch.Code.Concat(MiniBeholderPatch.V1Code))
        {
            var end = va + Convert.FromBase64String(b64).Length;
            Assert.That(MiniBeholderPatch.Stretches.Any(s => va >= s.Start && end <= s.End), Is.True, $"0x{va:X8}");
        }
    }

    [Test]
    public void PuttingItInIsWhatMinibeholderPyWrites()
    {
        var exe = Stock();
        exe.SetMiniBeholders(true);
        var (saved, bytes) = SaveAndReopen(exe, "mini");
        Assert.That(Md5(bytes), Is.EqualTo(StockV2Md5));
        Assert.That(saved.GetMiniBeholdersState(out var detail), Is.EqualTo(MiniBeholdersState.On), detail);
        Assert.That(saved.HasMiniBeholders, Is.True);
        Assert.That(OnlyMiniDiffers(bytes, _stockBytes), Is.True);

        // again changes nothing
        saved.SetMiniBeholders(true);
        Assert.That(Md5(SaveAndReopen(saved, "mini-again").Bytes), Is.EqualTo(StockV2Md5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetMiniBeholders(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.SetMiniBeholders(false);
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.Off));

        // taking out a file without it changes nothing
        outAgain.RemoveMiniBeholders();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void Version1IsBroughtUpToDate()
    {
        var v1 = StockWithVersion1();
        Assert.That(Md5(v1), Is.EqualTo(StockV1Md5), "minibeholder_v1.py's file");
        var exe = FromBytes(v1, "v1");
        Assert.That(exe.GetMiniBeholdersState(out var detail), Is.EqualTo(MiniBeholdersState.Outdated));
        Assert.That(detail, Does.Contain("version 1"));
        Assert.That(exe.CheckBeholder(new[] { "scale=50" }).Problems.First(), Does.Contain("first test version"));
        exe.SetMiniBeholders(true);
        Assert.That(Md5(SaveAndReopen(exe, "v1-v2").Bytes), Is.EqualTo(StockV2Md5));

        var off = FromBytes(v1, "v1-off");
        off.SetMiniBeholders(false);
        Assert.That(SaveAndReopen(off, "v1-out").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in MiniBeholderPatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, 0); // a nop: something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetMiniBeholdersState(out var detail), Is.EqualTo(MiniBeholdersState.Unrecognized), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetMiniBeholders(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetMiniBeholders(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code: Unrecognized too
        var marked = Stock();
        marked.SetMiniBeholders(true);
        var (saved, markedBytes) = SaveAndReopen(marked, "marked");
        var code = MiniBeholderPatch.Code[0].Va;
        SetWord(markedBytes, code, Word(markedBytes, code) ^ 1);
        Assert.That(FromBytes(markedBytes, "marked-changed").GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.Unrecognized));
        Assert.That(saved.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));
    }

    [Test]
    public void SomethingElseInItsStretchesKeepsItOut()
    {
        foreach (var (start, end) in MiniBeholderPatch.Stretches)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, start + 8, 0x27BDFFF0); // another patch's code (addiu sp, sp, -16)
            var exe = FromBytes(bytes, "stretch");
            Assert.That(exe.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.Off), "its hooks are the game's");
            Assert.That(exe.MiniBeholdersCantGoIn(), Does.Contain($"0x{start:X8}"));
            Assert.That(() => exe.SetMiniBeholders(true), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        // featpatch.py's test builds put 'j 0x0A0nn000' and a nop at the start of each free stretch
        var bytes = (byte[])_stockBytes.Clone();
        var n = 0;
        foreach (var (start, _) in MiniBeholderPatch.Stretches)
        {
            SetWord(bytes, start, MiniBeholderPatch.TripwireBase + MiniBeholderPatch.TripwireStep * (uint)(92 + n++ % 7));
            SetWord(bytes, start + 4, 0);
        }

        var exe = FromBytes(bytes, "tripwires");
        Assert.That(exe.MiniBeholdersCantGoIn(), Is.Null);
        exe.SetMiniBeholders(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(saved.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));
        Assert.That(OnlyMiniDiffers(savedBytes, _stockBytes), Is.True);
        saved.SetMiniBeholders(false);
        Assert.That(SaveAndReopen(saved, "tripwires-out").Bytes, Is.EqualTo(_stockBytes), "the game's own code back in its stretches");
    }

    // ─────────────────────────────── with the other patches ───────────────────────────────

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    [Test]
    public void TheFeatsLeaveItAndItLeavesThem()
    {
        // the feats, then the mini beholders
        var featsFirst = Stock();
        featsFirst.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        var (feats, featsBytes) = SaveAndReopen(featsFirst, "feats");
        foreach (var (start, end) in MiniBeholderPatch.Stretches)
            Assert.That(featsBytes[(start - FileOffset)..(end - FileOffset)], Is.EqualTo(_stockBytes[(start - FileOffset)..(end - FileOffset)]),
                $"the feats leave 0x{start:X8} free");
        feats.SetMiniBeholders(true);
        var (both, bothBytes) = SaveAndReopen(feats, "feats-mini");
        Assert.That(both.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));
        Assert.That(both.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.On));
        Assert.That(OnlyMiniDiffers(bothBytes, featsBytes), Is.True);

        // the mini beholders, then the feats: the same file
        var miniFirst = Stock();
        miniFirst.SetMiniBeholders(true);
        var (mini, _) = SaveAndReopen(miniFirst, "mini");
        Assert.That(mini.GetBorrowedSpellsState(out var detail), Is.EqualTo(BorrowedSpellsState.Off), detail);
        mini.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        var (both2, both2Bytes) = SaveAndReopen(mini, "mini-feats");
        Assert.That(both2Bytes, Is.EqualTo(bothBytes));

        // the feats out: the mini beholders stay
        both2.RemoveBorrowedSpells();
        var (miniAgain, miniAgainBytes) = SaveAndReopen(both2, "mini-again");
        Assert.That(Md5(miniAgainBytes), Is.EqualTo(StockV2Md5));
        Assert.That(miniAgain.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));

        // the mini beholders out: the feats stay
        both.SetMiniBeholders(false);
        Assert.That(SaveAndReopen(both, "feats-again").Bytes, Is.EqualTo(featsBytes));

        // one spell, then the feats' settings changed, with the mini beholders in
        var one = Stock();
        one.SetMiniBeholders(true);
        one.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>
            { [BorrowedSpell.XantamFire] = BorrowedSpells.TestSettings(BorrowedSpell.XantamFire) });
        one.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        Assert.That(SaveAndReopen(one, "one-all").Bytes, Is.EqualTo(bothBytes));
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
            exe.SetItemPropFix(true);
            exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        }

        // the others first, then the mini beholders
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.Off), "no other patch touches its hooks");
        var states = States(others);
        others.SetMiniBeholders(true);
        var (miniLast, miniLastBytes) = SaveAndReopen(others, "others-mini");
        Assert.That(miniLast.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));
        Assert.That(States(miniLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlyMiniDiffers(miniLastBytes, othersBytes), Is.True);

        // the mini beholders first, then the others: the same file
        var second = Stock();
        second.SetMiniBeholders(true);
        AllTheOthers(second);
        var (miniFirst, miniFirstBytes) = SaveAndReopen(second, "mini-others");
        Assert.That(miniFirst.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));
        Assert.That(miniFirstBytes, Is.EqualTo(miniLastBytes));

        // three players off and on again keep it
        miniFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        miniFirst.DisableThreePlayers();
        Assert.That(miniFirst.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));
        miniFirst.EnableThreePlayers();
        Assert.That(miniFirst.GetMiniBeholdersState(), Is.EqualTo(MiniBeholdersState.On));

        // taking it out leaves the others' file
        miniLast.SetMiniBeholders(false);
        Assert.That(SaveAndReopen(miniLast, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    private static string States(BgdaExecutable exe) => string.Join(", ",
        exe.GetThreePlayerState(), exe.GetHudLayoutState(), exe.GetCorrosiveState(), exe.GetGlowStylesState(),
        exe.GetItemPropFixState(), exe.GetBorrowedSpellsState(), exe.GetDifficultyState());

    // ─────────────────────────────── a Beholder's scale= ───────────────────────────────

    [TestCase(new[] { "scale=50" }, 50)]
    [TestCase(new[] { "callName=Mini1", "scale=25", "scale=75" }, 25)]
    [TestCase(new[] { "scale= 40" }, 40)]
    [TestCase(new[] { "scale=+60x" }, 60)]
    [TestCase(new[] { "scale=-20" }, -20)]
    [TestCase(new[] { "scale=abc" }, 0)]
    [TestCase(new[] { "scale=" }, 0)]
    [TestCase(new[] { "Scale=50" }, null)]
    [TestCase(new[] { "scale =50" }, null)]
    [TestCase(new[] { " scale=50" }, null)]
    [TestCase(new[] { "scales=50" }, null)]
    [TestCase(new string[0], null)]
    public void ScaleIsTheFirstScalePropertyAsAtoiReadsIt(string[] properties, int? expected)
    {
        Assert.That(LevelObjects.BeholderScaleValue(properties), Is.EqualTo(expected));
    }

    [TestCase(null, null)]
    [TestCase(0, null)]
    [TestCase(-20, null)]
    [TestCase(100, null)]
    [TestCase(5, 10)]
    [TestCase(10, 10)]
    [TestCase(50, 50)]
    [TestCase(99, 99)]
    [TestCase(101, 101)]
    [TestCase(300, 300)]
    [TestCase(400, 300)]
    public void TheScaleIsClampedAndNoneOr100IsXantam(int? value, int? expected)
    {
        Assert.That(LevelObjects.MiniBeholderScale(value), Is.EqualTo(expected));
    }

    [Test]
    public void ScalesTheGameDoesNotReadAreNamed()
    {
        Assert.That(LevelObjects.BeholderScaleUnread(new[] { "scale=50" }), Is.Empty);
        Assert.That(LevelObjects.BeholderScaleUnread(new[] { "scale=50", "scale=75" }).Single(), Does.Contain("Only the first"));
        Assert.That(LevelObjects.BeholderScaleUnread(new[] { "Scale=50" }).Single(), Does.Contain("scale= exactly"));
        Assert.That(LevelObjects.BeholderScaleUnread(new[] { "scale =50" }).Single(), Does.Contain("scale= exactly"));
        Assert.That(LevelObjects.BeholderScaleUnread(new[] { "scale=half" }).Single(), Does.Contain("no number"));
    }

    /// <summary>
    /// As minibeholder.py's code makes them in the emulator (test_mini.py's factory: health on Normal with one player,
    /// cut to a whole number as the EE's cvt.w.s does: 12.96 is 12).
    /// </summary>
    [TestCase(10, 9, 0.15f, 5f)]
    [TestCase(12, 12, 0.18f, 6f)]
    [TestCase(25, 56, 0.375f, 12.5f)]
    [TestCase(50, 225, 0.75f, 25f)]
    [TestCase(75, 506, 1.125f, 37.5f)]
    [TestCase(99, 882, 1.485f, 49.5f)]
    [TestCase(150, 2025, 2.25f, 75f)]
    [TestCase(199, 3564, 2.985f, 99.5f)]
    [TestCase(300, 8100, 4.5f, 150f)]
    public void AMiniBeholdersStatsGoByItsScale(int scale, int health, float drawScale, float radius)
    {
        var stats = BgdaExecutable.MiniBeholderStatsFor(scale);
        Assert.That(stats.Health, Is.EqualTo(health));
        Assert.That(stats.DrawScale, Is.EqualTo(drawScale).Within(1e-6f));
        Assert.That(stats.Radius, Is.EqualTo(radius).Within(1e-5f));
        Assert.That(() => BgdaExecutable.MiniBeholderStatsFor(100), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(() => BgdaExecutable.MiniBeholderStatsFor(9), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void ABeholderIsXantamOrAMiniBeholder()
    {
        var mini = BgdaExecutable.DescribeBeholder(new[] { "scale=50" }, true);
        Assert.That(mini.Scale, Is.EqualTo(50));
        Assert.That(mini.Note, Does.Contain("50% of Xantam's size").And.Contain("225 health").And.Contain("a quarter of his XP"));
        Assert.That(mini.Problems, Is.Empty);

        var noPatch = BgdaExecutable.DescribeBeholder(new[] { "scale=50" }, false);
        Assert.That(noPatch.Problems.First(), Does.Contain("doesn't have Mini Beholders"));

        var unknown = BgdaExecutable.DescribeBeholder(new[] { "scale=50" }, null);
        Assert.That(unknown.Problems, Is.Empty);
        Assert.That(unknown.Note, Does.Contain("needs Mini Beholders"));

        var clamped = BgdaExecutable.DescribeBeholder(new[] { "scale=500" }, true);
        Assert.That((clamped.Scale, clamped.Note.Contains("counts as 300")), Is.EqualTo(((int?)300, true)));

        var xantam = BgdaExecutable.DescribeBeholder(new[] { "callName=Xantam" }, true);
        Assert.That(xantam.Scale, Is.Null);
        Assert.That(xantam.Note, Does.StartWith("Xantam himself"));
        Assert.That(BgdaExecutable.DescribeBeholder(new[] { "scale=100" }, true).Note, Does.Contain("his own size"));

        // with the executable
        Assert.That(Stock().CheckBeholder(new[] { "scale=50" }).Problems.First(), Does.Contain("doesn't have Mini Beholders"));
        var exe = Stock();
        exe.SetMiniBeholders(true);
        Assert.That(exe.CheckBeholder(new[] { "scale=50" }).Problems, Is.Empty);
    }

    [Test]
    public void ABeholderKeepsItsScaleInObjectsOb()
    {
        var obj = LevelObjects.Create(LevelObjects.BeholderClass, 10, 20, 30, 90, new[] { LevelObjects.MiniBeholderPreset });
        Assert.That(obj.Name, Is.EqualTo("Beholder"));
        Assert.That(obj.Properties, Is.EqualTo(new[] { "scale=50" }));
        Assert.That(BgdaObjectClasses.Find(LevelObjects.BeholderClass)?.Archive, Is.EqualTo("beholder.lmp"));
    }
}
