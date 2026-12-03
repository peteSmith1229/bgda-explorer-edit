using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Sword and Phase Spiders and Broodmothers (BgdaExecutable.Spiders.cs) and the third pool they live in (BgdaPool3.cs) on the
/// stock PAL executable in Test_files (skipped when it is not present): what WorldExplorer writes is spiders.py's (version 3,
/// Broodmother test 1's; versions 2 and 1, test 2's and test 1's, are brought up to date), taking it out gives the game's bytes
/// back, a test build's tripwires count as free, every other patch leaves it alone and it leaves them, and a spider's sword=,
/// phase= and brood= are read as the game reads them. Sword Spiders were confirmed in the game (PCSX2, Cellar1, test 1,
/// 2 December 2026), test 2 (Phase Spiders) played the same day, and Broodmother test 1 on 3 December 2026.
/// </summary>
[TestFixture]
public class BgdaSpidersTests
{
    /// <summary>The stock executable with version 3, as spiders.py writes it (make_worldexplorer_spiders.py's StockV3Md5).</summary>
    private const string StockV3Md5 = "fa4f33d411d121bf73825a38a3de2fac";

    /// <summary>The stock executable with version 2, as spiders_v2.py writes it (StockV2Md5).</summary>
    private const string StockV2Md5 = "5217cc55fc71d2983c60d340368b9788";

    /// <summary>The stock executable with version 1, as spiders_v1.py writes it (StockV1Md5).</summary>
    private const string StockV1Md5 = "c546e03ed6d894b83d0573091e754adc";

    /// <summary>
    /// The stock executable with pool3.py's tripwires in every stretch of the third pool, that with version 3, and that with
    /// version 2 brought up to date (version 2's piece that version 3 doesn't use holds the game's code, not its tripwires).
    /// </summary>
    private const string StockTripwiresMd5 = "51a0f5c61066f26275e84ff1174d69b9", StockTripwiresV3Md5 = "149e09a1b1567730fcb6f928a4cc62b8",
        StockTripwiresV2UpdatedMd5 = "1b51403dbff61d7e38162776ef615538";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaSpidersTests-" + Guid.NewGuid().ToString("N"));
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

    private static byte[] Slice(byte[] bytes, int start, int end) => bytes[(start - FileOffset)..(end - FileOffset)];

    /// <summary>True when every byte of the file outside the spiders' hooks and stretches is as in <paramref name="other"/>.</summary>
    private static bool OnlySpidersDiffer(byte[] a, byte[] other) => Differences(a, other).All(i =>
        SpiderPatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        SpiderPatch.Stretches.Concat(SpiderPatch.V2Stretches).Concat(SpiderPatch.V1Stretches)
            .Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset));

    /// <summary>The stock file with version 1 written as spiders_v1.py writes it (test 1's).</summary>
    private byte[] StockWithVersion1()
    {
        var bytes = (byte[])_stockBytes.Clone();
        foreach (var (start, _, b64) in SpiderPatch.V1Stretches) Convert.FromBase64String(b64).CopyTo(bytes, start - FileOffset);
        foreach (var (va, _, patched) in SpiderPatch.V1Hooks) SetWord(bytes, va, patched);
        return bytes;
    }

    /// <summary>The stock file (or <paramref name="from"/>) with version 2 written as spiders_v2.py writes it (test 2's).</summary>
    private byte[] WithVersion2(byte[]? from = null)
    {
        var bytes = (byte[])(from ?? _stockBytes).Clone();
        foreach (var (start, _, b64) in SpiderPatch.V2Stretches) Convert.FromBase64String(b64).CopyTo(bytes, start - FileOffset);
        foreach (var (va, _, patched) in SpiderPatch.V2Hooks) SetWord(bytes, va, patched);
        return bytes;
    }

    /// <summary>The stock file with pool3.py's tripwires in every stretch of the third pool (room test 1's).</summary>
    private byte[] StockWithTripwires()
    {
        var bytes = (byte[])_stockBytes.Clone();
        foreach (var (start, _, _) in Pool3.Stretches) BgdaExecutable.Pool3Tripwire(start).CopyTo(bytes, start - FileOffset);
        return bytes;
    }

    // ─────────────────────────────── the third pool ───────────────────────────────

    [Test]
    public void ThePoolIsTheGamesCodeInTheStockExecutable()
    {
        Assert.That(Pool3.Stretches.Length, Is.EqualTo(87));
        Assert.That(BgdaExecutable.Pool3Bytes, Is.EqualTo(7204));
        Assert.That(Pool3.Stretches.Sum(s => s.End - s.Start), Is.EqualTo(Pool3.Size));
        var all = Pool3.Stretches.SelectMany(s => Convert.FromBase64String(s.Base64)).ToArray();
        Assert.That(Convert.ToHexString(SHA256.HashData(all)).ToLowerInvariant(), Is.EqualTo(Pool3.OriginalSha256));
        var exe = Stock();
        foreach (var (start, end, b64) in Pool3.Stretches)
        {
            Assert.That(end - start is >= 32 and <= 156 && (end - start) % 4 == 0, Is.True, $"0x{start:X8}: 32 to 156 bytes, whole words");
            Assert.That(Convert.FromBase64String(b64).Length, Is.EqualTo(end - start));
            Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), $"0x{start:X8}");
        }

        // none of them overlaps another or the feats patch's pools
        var sorted = Pool3.Stretches.OrderBy(s => s.Start).ToList();
        for (var i = 1; i < sorted.Count; i++) Assert.That(sorted[i].Start, Is.GreaterThanOrEqualTo(sorted[i - 1].End));
        foreach (var (start, end, _) in Pool3.Stretches)
            Assert.That(FeatPatch.Pool.Any(p => start < p.End && p.Start < end), Is.False, $"0x{start:X8} is outside the feats pools");
    }

    [Test]
    public void TripwiresAreAsPool3PyWritesThem()
    {
        var bytes = StockWithTripwires();
        Assert.That(Md5(bytes), Is.EqualTo(StockTripwiresMd5), "pool3.py tripwire's file");
        var exe = FromBytes(bytes, "tripwires");
        foreach (var (start, _, _) in Pool3.Stretches) Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Tripwire));
        // stretch 0 (0x00102BC4, 76 bytes): 'j 0x0B000000', nop, 'j 0x0B000010', nop, ... nop
        Assert.That(Word(bytes, 0x00102BC4), Is.EqualTo(0x08000000u | (0x0B000000u >> 2)));
        Assert.That(Word(bytes, 0x00102BCC), Is.EqualTo(0x08000000u | (0x0B000010u >> 2)));
        Assert.That(Word(bytes, 0x00102C0C), Is.EqualTo(0u), "it ends with a nop");
        // stretch 86 (the last): 'j 0x0B056000'
        Assert.That(Word(bytes, 0x0022D3D4), Is.EqualTo(0x08000000u | (0x0B056000u >> 2)));
    }

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetSpidersState(out var detail), Is.EqualTo(SpidersState.Off), detail);
        Assert.That(exe.SpidersCantGoIn(), Is.Null);
        foreach (var (va, game, _, what) in SpiderPatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
    }

    [Test]
    public void ItsStretchesAreWholeStretchesOfTheThirdPool()
    {
        Assert.That(SpiderPatch.Stretches.Length, Is.EqualTo(26));
        Assert.That(BgdaExecutable.SpidersBytes, Is.EqualTo(2768));
        Assert.That(SpiderPatch.V2Stretches.Length, Is.EqualTo(15));
        Assert.That(SpiderPatch.V1Stretches.Length, Is.EqualTo(6));
        foreach (var (start, end, b64) in SpiderPatch.Stretches.Concat(SpiderPatch.V2Stretches).Concat(SpiderPatch.V1Stretches))
        {
            Assert.That(Pool3.Stretches.Any(p => p.Start == start && p.End == end), Is.True, $"0x{start:X8}");
            Assert.That(Convert.FromBase64String(b64).Length, Is.EqualTo(end - start), $"0x{start:X8} is written whole");
        }

        Assert.That(SpiderPatch.Stretches.Any(s => s.Start == SpiderPatch.DataVa), Is.True, "the data block is in a stretch of its own");
        Assert.That(SpiderPatch.V2Stretches.Any(s => s.Start == SpiderPatch.DataVa), Is.True, "version 2's in the same place");
        Assert.That(SpiderPatch.V1Stretches.Any(s => s.Start == SpiderPatch.DataVa), Is.True, "version 1's in the same place");

        // version 3's hooks: version 2's eight (at the same places), then the Spider draw's scale and SetState 9's on-death call
        Assert.That(SpiderPatch.Hooks.Length, Is.EqualTo(10));
        Assert.That(SpiderPatch.Hooks.Take(8).Select(h => h.Va), Is.EqualTo(SpiderPatch.V2Hooks.Select(h => h.Va)));
        Assert.That(SpiderPatch.V1Hooks.Select(h => h.Va), Is.EqualTo(SpiderPatch.V2Hooks.Select(h => h.Va)));
        Assert.That(SpiderPatch.Hooks.Skip(8).Select(h => h.Va), Is.EqualTo(new[] { 0x001ABC1C, 0x001AC5D0 }));
        Assert.That(SpiderPatch.Tints.Length, Is.EqualTo(7), "a row for each of the bits 1-7");
        Assert.That(BgdaExecutable.BroodmotherMost, Is.EqualTo(10));
    }

    [Test]
    public void PuttingItInIsWhatSpidersPyWrites()
    {
        var exe = Stock();
        exe.SetSpiders(true);
        var (saved, bytes) = SaveAndReopen(exe, "spiders");
        Assert.That(Md5(bytes), Is.EqualTo(StockV3Md5));
        Assert.That(saved.GetSpidersState(out var detail, out var version), Is.EqualTo(SpidersState.On), detail);
        Assert.That(version, Is.EqualTo(3));
        Assert.That(detail, Does.Contain("Broodmother"));
        Assert.That(saved.HasSpiders, Is.True);
        Assert.That(OnlySpidersDiffer(bytes, _stockBytes), Is.True);
        Assert.That(Slice(bytes, SpiderPatch.DataVa, SpiderPatch.DataVa + 8),
            Is.EqualTo(new byte[] { (byte)'S', (byte)'P', (byte)'D', (byte)'R', 3, 0, 0, 0 }));

        // again changes nothing
        saved.SetSpiders(true);
        Assert.That(Md5(SaveAndReopen(saved, "spiders-again").Bytes), Is.EqualTo(StockV3Md5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetSpiders(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.SetSpiders(false);
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetSpidersState(), Is.EqualTo(SpidersState.Off));

        // taking out a file without it changes nothing
        outAgain.RemoveSpiders();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void Version1IsBroughtUpToDate()
    {
        var v1 = StockWithVersion1();
        Assert.That(Md5(v1), Is.EqualTo(StockV1Md5), "spiders_v1.py's file");
        var exe = FromBytes(v1, "v1");
        Assert.That(exe.GetSpidersState(out var detail, out var version), Is.EqualTo(SpidersState.Outdated));
        Assert.That(version, Is.EqualTo(1));
        Assert.That(detail, Does.Contain("version 1"));
        Assert.That(exe.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "phase=1" }).Problems.First(), Does.Contain("no Phase Spiders"));
        Assert.That(exe.CheckSpider(LevelObjects.SpiderClass, new[] { "sword=1" }).Problems.First(), Does.Contain("first test version"));
        Assert.That(exe.CheckSpider(LevelObjects.SpiderClass, new[] { "brood=1" }).Problems.First(), Does.Contain("no Broodmothers"));
        exe.SetSpiders(true);
        Assert.That(Md5(SaveAndReopen(exe, "v1-v3").Bytes), Is.EqualTo(StockV3Md5), "spiders.py's update gives the same file");

        var off = FromBytes(v1, "v1-off");
        off.SetSpiders(false);
        Assert.That(SaveAndReopen(off, "v1-out").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void Version2IsBroughtUpToDate()
    {
        var v2 = WithVersion2();
        Assert.That(Md5(v2), Is.EqualTo(StockV2Md5), "spiders_v2.py's file (WorldExplorer's of 2 December 2026)");
        var exe = FromBytes(v2, "v2");
        Assert.That(exe.GetSpidersState(out var detail, out var version), Is.EqualTo(SpidersState.Outdated), detail);
        Assert.That(version, Is.EqualTo(2));
        Assert.That(detail, Does.Contain("version 2").And.Contain("no Broodmothers"));
        Assert.That(exe.HasSpiders, Is.False);
        Assert.That(exe.CheckSpider(LevelObjects.SpiderClass, new[] { "brood=1" }).Problems.First(),
            Does.Contain("second test version").And.Contain("no Broodmothers"));
        Assert.That(exe.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "sword=1", "phase=1" }).Problems, Is.Empty,
            "version 2's Sword and Phase Spiders are version 3's");
        exe.SetSpiders(true);
        var (saved, bytes) = SaveAndReopen(exe, "v2-v3");
        Assert.That(Md5(bytes), Is.EqualTo(StockV3Md5), "spiders.py's update gives the same file");
        Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.On));

        var off = FromBytes(v2, "v2-off");
        off.SetSpiders(false);
        Assert.That(SaveAndReopen(off, "v2-out").Bytes, Is.EqualTo(_stockBytes));

        // version 2 with one of version 3's other hooks changed by something else: not version 2 as written
        var odd = (byte[])v2.Clone();
        SetWord(odd, 0x001AC5D0, 0);
        Assert.That(FromBytes(odd, "v2-odd").GetSpidersState(), Is.EqualTo(SpidersState.Unrecognized));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in SpiderPatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, 0); // something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetSpidersState(out var detail), Is.EqualTo(SpidersState.Unrecognized), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetSpiders(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetSpiders(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code: Unrecognized too
        var marked = Stock();
        marked.SetSpiders(true);
        var (saved, markedBytes) = SaveAndReopen(marked, "marked");
        var code = SpiderPatch.Stretches.First(s => s.Start != SpiderPatch.DataVa).Start;
        SetWord(markedBytes, code, Word(markedBytes, code) ^ 1);
        Assert.That(FromBytes(markedBytes, "marked-changed").GetSpidersState(), Is.EqualTo(SpidersState.Unrecognized));
        Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.On));
    }

    [Test]
    public void SomethingElseInItsStretchesKeepsItOut()
    {
        foreach (var (start, end, _) in SpiderPatch.Stretches)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, start + 8, 0x27BDFFF0); // another patch's code (addiu sp, sp, -16)
            var exe = FromBytes(bytes, "stretch");
            Assert.That(exe.GetSpidersState(), Is.EqualTo(SpidersState.Off), "its hooks are the game's");
            Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Other));
            Assert.That(exe.SpidersCantGoIn(), Does.Contain($"0x{start:X8}"));
            Assert.That(() => exe.SetSpiders(true), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        var tripwires = StockWithTripwires();
        var exe = FromBytes(tripwires, "tripwires");
        Assert.That(exe.GetSpidersState(), Is.EqualTo(SpidersState.Off));
        Assert.That(exe.SpidersCantGoIn(), Is.Null);
        exe.SetSpiders(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(Md5(savedBytes), Is.EqualTo(StockTripwiresV3Md5), "spiders.py on the tripwire file");
        Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.On));
        foreach (var (start, _, _) in Pool3.Stretches.Where(p => SpiderPatch.Stretches.All(s => s.Start != p.Start)))
            Assert.That(saved.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Tripwire), $"0x{start:X8} keeps its tripwires");
        saved.SetSpiders(false);
        var (outAgain, outBytes) = SaveAndReopen(saved, "tripwires-out");
        foreach (var (start, _, _) in SpiderPatch.Stretches)
            Assert.That(outAgain.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), "the game's own code back in its stretches");
        Assert.That(Differences(outBytes, tripwires).All(i => SpiderPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset)),
            Is.True, "everything else as the tripwire file");

        // test 2's file (the tripwire file with version 2), brought up to date
        var test2 = FromBytes(WithVersion2(tripwires), "tripwires-v2");
        Assert.That(test2.GetSpidersState(), Is.EqualTo(SpidersState.Outdated));
        test2.SetSpiders(true);
        Assert.That(Md5(SaveAndReopen(test2, "tripwires-v2-v3").Bytes), Is.EqualTo(StockTripwiresV2UpdatedMd5),
            "spiders.py's update of test 2's file");
    }

    // ─────────────────────────────── with the other patches ───────────────────────────────

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    private static string States(BgdaExecutable exe) =>
        $"3P {exe.GetThreePlayerState()} feats {exe.GetBorrowedSpellsState()} mini {exe.GetMiniBeholdersState()} " +
        $"cats {exe.GetFriendlyCatsState(out _)} wich {exe.GetWisdomCharismaState(out _)} who {exe.GetWhoMayUseState(out _)} " +
        $"itemprop {exe.GetItemPropFixState()} corrosive {exe.GetCorrosiveState()}";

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
            exe.SetMiniBeholders(true);
            exe.SetFriendlyCats(true);
            exe.SetWisdomCharisma(true);
            exe.SetWhoMayUse(true);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        }

        // the others first, then the spiders
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetSpidersState(out var detail), Is.EqualTo(SpidersState.Off), "no other patch touches its hooks: " + detail);
        foreach (var (start, _, _) in Pool3.Stretches)
            Assert.That(others.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), $"no other patch writes in 0x{start:X8}");
        var states = States(others);
        others.SetSpiders(true);
        var (spidersLast, spidersLastBytes) = SaveAndReopen(others, "others-spiders");
        Assert.That(spidersLast.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(States(spidersLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlySpidersDiffer(spidersLastBytes, othersBytes), Is.True);

        // the spiders first, then the others: the same file
        var second = Stock();
        second.SetSpiders(true);
        AllTheOthers(second);
        var (spidersFirst, spidersFirstBytes) = SaveAndReopen(second, "spiders-others");
        Assert.That(spidersFirst.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(spidersFirstBytes, Is.EqualTo(spidersLastBytes));

        // three players and the feats off and on again keep it
        spidersFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        spidersFirst.DisableThreePlayers();
        Assert.That(spidersFirst.GetSpidersState(), Is.EqualTo(SpidersState.On));
        spidersFirst.EnableThreePlayers();
        Assert.That(spidersFirst.GetSpidersState(), Is.EqualTo(SpidersState.On));

        // taking it out leaves the others' file
        spidersLast.SetSpiders(false);
        Assert.That(SaveAndReopen(spidersLast, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    // ─────────────────────────────── a spider's properties ───────────────────────────────

    [TestCase(new string[0], SpiderKind.Ordinary)]
    [TestCase(new[] { "type=1" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "sword=1" }, SpiderKind.Sword)]
    [TestCase(new[] { "sword=7" }, SpiderKind.Sword)]
    [TestCase(new[] { "sword= 1" }, SpiderKind.Sword)]
    [TestCase(new[] { "sword=0" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "sword=-1" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "sword=yes" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "Sword=1" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "swords=1" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "phase=1" }, SpiderKind.Phase)]
    [TestCase(new[] { "Phase=1" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "phase =1" }, SpiderKind.Ordinary)]
    [TestCase(new[] { "sword=1", "phase=1" }, SpiderKind.SwordAndPhase)]
    [TestCase(new[] { "phase=2", "type=1", "sword=3" }, SpiderKind.SwordAndPhase)]
    [TestCase(new[] { "phase=1", "sword=0" }, SpiderKind.Phase)]
    [TestCase(new[] { "sword=0", "sword=1" }, SpiderKind.Ordinary)]
    public void TheKindIsReadAsTheGameReadsIt(string[] properties, SpiderKind expected) =>
        Assert.That(LevelObjects.SpiderKindOf(properties), Is.EqualTo(expected));

    [TestCase("Spider", new[] { "brood=1" }, SpiderKind.Brood)]
    [TestCase("Spider", new[] { "brood=3", "type=1" }, SpiderKind.Brood)]
    [TestCase("Spider", new[] { "brood=1", "sword=1" }, SpiderKind.SwordBrood)]
    [TestCase("Spider", new[] { "sword=2", "brood=1" }, SpiderKind.SwordBrood)]
    [TestCase("Spider", new[] { "brood=1", "phase=1" }, SpiderKind.Brood)]
    [TestCase("Spider", new[] { "brood=1", "sword=1", "phase=1" }, SpiderKind.SwordBrood)]
    [TestCase("Spider", new[] { "brood=0", "phase=1" }, SpiderKind.Phase)]
    [TestCase("Spider", new[] { "brood=-1" }, SpiderKind.Ordinary)]
    [TestCase("Spider", new[] { "brood=yes" }, SpiderKind.Ordinary)]
    [TestCase("Spider", new[] { "Brood=1" }, SpiderKind.Ordinary)]
    [TestCase("Spider", new[] { "broods=1" }, SpiderKind.Ordinary)]
    [TestCase("Spider", new[] { "sword=1", "phase=1" }, SpiderKind.SwordAndPhase)]
    [TestCase("SmallSpider", new[] { "brood=1" }, SpiderKind.Ordinary)]
    [TestCase("SmallSpider", new[] { "brood=1", "sword=1" }, SpiderKind.Sword)]
    [TestCase("SmallSpider", new[] { "brood=1", "phase=1" }, SpiderKind.Phase)]
    public void ABroodmotherIsReadAsTheGameReadsHer(string className, string[] properties, SpiderKind expected) =>
        Assert.That(LevelObjects.SpiderKindOf(className, properties), Is.EqualTo(expected));

    [Test]
    public void PropertiesTheGameDoesNotReadAreNamed()
    {
        Assert.That(LevelObjects.SpiderUnread(new[] { "sword=1", "phase=1", "type=1" }), Is.Empty);
        Assert.That(LevelObjects.SpiderUnread(new[] { "Sword=1" }).Single(), Does.Contain("sword= exactly"));
        Assert.That(LevelObjects.SpiderUnread(new[] { " phase=1" }).Single(), Does.Contain("phase= exactly"));
        Assert.That(LevelObjects.SpiderUnread(new[] { "sword=yes" }).Single(), Does.Contain("no number"));
        Assert.That(LevelObjects.SpiderUnread(new[] { "phase=1", "phase=0" }).Single(), Does.Contain("Only the first phase="));
        Assert.That(LevelObjects.SpiderUnread(new[] { "brood=1", "sword=1" }), Is.Empty);
        Assert.That(LevelObjects.SpiderUnread(new[] { "Brood=1" }).Single(), Does.Contain("brood= exactly"));
        Assert.That(LevelObjects.SpiderUnread(new[] { "brood =1" }).Single(), Does.Contain("brood= exactly"));
        Assert.That(LevelObjects.SpiderUnread(new[] { "brood=yes" }).Single(), Does.Contain("isn't a Broodmother"));
        Assert.That(LevelObjects.SpiderUnread(new[] { "brood=1", "brood=0" }).Single(), Does.Contain("Only the first brood="));
    }

    [Test]
    public void TheNoteSaysWhatItIs()
    {
        var on = Stock();
        on.SetSpiders(true);
        var sword = on.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "sword=1" });
        Assert.That(sword.Kind, Is.EqualTo(SpiderKind.Sword));
        Assert.That(sword.Giant, Is.False);
        Assert.That(sword.Note, Does.Contain("Sword Spider").And.Contain("walks at 100").And.Contain("runs at 240").And.Contain("dark red"));
        Assert.That(sword.Problems, Is.Empty);
        var giant = on.CheckSpider(LevelObjects.SpiderClass, new[] { "sword=1", "phase=1" });
        Assert.That(giant.Giant, Is.True);
        Assert.That(giant.Note, Does.Contain("walks at 160").And.Contain("runs at 320").And.Contain("sparkle").And.Contain("crimson"));
        var phase = on.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "phase=1" });
        Assert.That(phase.Note, Does.Contain("150 to 450").And.Contain("violet"));
        var plain = on.CheckSpider(LevelObjects.SpiderClass, Array.Empty<string>());
        Assert.That(plain.Kind, Is.EqualTo(SpiderKind.Ordinary));
        Assert.That(plain.Note, Does.Contain("An ordinary giant spider"));
        Assert.That(plain.Problems, Is.Empty);

        var off = Stock();
        Assert.That(off.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "phase=1" }).Problems.First(),
            Does.Contain("doesn't have Sword, Phase & Broodmother Spiders"));
        Assert.That(off.CheckSpider(LevelObjects.SmallSpiderClass, Array.Empty<string>()).Problems, Is.Empty);
        Assert.That(BgdaExecutable.DescribeSpider(LevelObjects.SmallSpiderClass, new[] { "sword=1" }, null).Note,
            Does.Contain("It needs Sword, Phase & Broodmother Spiders"));
        Assert.That(on.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "Sword=1" }).Problems.Single(), Does.Contain("sword= exactly"));

        var hooked = (byte[])_stockBytes.Clone();
        SetWord(hooked, SpiderPatch.Hooks[0].Va, 0);
        Assert.That(FromBytes(hooked, "hooked").CheckSpider(LevelObjects.SmallSpiderClass, new[] { "sword=1" }).Problems.First(),
            Does.Contain("changed by something else"));
    }

    [Test]
    public void TheNoteSaysWhatABroodmotherIs()
    {
        var on = Stock();
        on.SetSpiders(true);
        var mother = on.CheckSpider(LevelObjects.SpiderClass, new[] { "brood=1" });
        Assert.That(mother.Kind, Is.EqualTo(SpiderKind.Brood));
        Assert.That(mother.Giant, Is.True);
        Assert.That(mother.Note, Does.Contain("A Broodmother").And.Contain("2 small spiders").And.Contain("4 more when she dies")
            .And.Contain("10 at most").And.Contain("2 times the health").And.Contain("sickly green"));
        Assert.That(mother.Problems, Is.Empty);
        var sword = on.CheckSpider(LevelObjects.SpiderClass, new[] { "brood=1", "sword=1" });
        Assert.That(sword.Kind, Is.EqualTo(SpiderKind.SwordBrood));
        Assert.That(sword.Note, Does.Contain("A Sword Broodmother").And.Contain("walks at 160").And.Contain("on top of the Sword Spider's")
            .And.Contain("reddish brown"));
        Assert.That(sword.Problems, Is.Empty);
        var blink = on.CheckSpider(LevelObjects.SpiderClass, new[] { "brood=1", "phase=1" });
        Assert.That(blink.Kind, Is.EqualTo(SpiderKind.Brood));
        Assert.That(blink.Problems.Single(), Does.Contain("doesn't blink"));
        var small = on.CheckSpider(LevelObjects.SmallSpiderClass, new[] { "brood=1" });
        Assert.That(small.Kind, Is.EqualTo(SpiderKind.Ordinary));
        Assert.That(small.Problems.Single(), Does.Contain("only a giant Spider"));
        Assert.That(on.CheckSpider(LevelObjects.SpiderClass, Array.Empty<string>()).Note, Does.Contain("brood=1 makes it a Broodmother"));
        Assert.That(on.CheckSpider(LevelObjects.SmallSpiderClass, Array.Empty<string>()).Note, Does.Not.Contain("brood="));

        var off = Stock();
        Assert.That(off.CheckSpider(LevelObjects.SpiderClass, new[] { "brood=1" }).Problems.First(),
            Does.Contain("doesn't have " + BgdaExecutable.SpidersCardName));
        Assert.That(BgdaExecutable.DescribeSpider(LevelObjects.SpiderClass, new[] { "brood=1" }, null).Note,
            Does.Contain("It needs " + BgdaExecutable.SpidersCardName));
        Assert.That(on.CheckSpider(LevelObjects.SpiderClass, new[] { "Brood=1" }).Problems.Single(), Does.Contain("brood= exactly"));
    }
}
