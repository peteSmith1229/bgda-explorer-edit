using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The fourth pool (BgdaPool4.cs, BgdaExecutable.Pool4.cs) on the stock PAL executable in Test_files (skipped when it is not
/// present): its stretches hold the game's bytes, overlap nothing else WorldExplorer uses, its tripwires are pool4.py's (room
/// test 3's, played through in PCSX2 on 5 December 2026 with no stop), and every patch the library has but More
/// shop items (BgdaShopExtrasTests.cs) and the Shadows (BgdaShadowsTests.cs), which use it, leaves it alone.
/// </summary>
[TestFixture]
public class BgdaPool4Tests
{
    /// <summary>The stock executable with pool4.py's tripwires in every stretch (make_worldexplorer_pool4.py prints it).</summary>
    private const string StockTripwiresMd5 = "7525b68ba70218f6db3fbe98d7e614b5";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaPool4Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private BgdaExecutable Stock() => BgdaExecutable.Open(_stockPath);

    private BgdaExecutable FromBytes(byte[] bytes, string name)
    {
        var path = Path.Combine(_workDir, name);
        File.WriteAllBytes(path, bytes);
        return BgdaExecutable.Open(path);
    }

    private BgdaExecutable SaveAndReopen(BgdaExecutable exe, string name)
    {
        var path = Path.Combine(_workDir, name);
        exe.Save(path);
        return BgdaExecutable.Open(path);
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private static uint Word(byte[] bytes, int va) => BitConverter.ToUInt32(bytes, va - FileOffset);

    private static uint Jump(uint target) => 0x08000000u | (target >> 2) & 0x03FFFFFF;

    /// <summary>The stock file with pool4.py's tripwires in every stretch (room test 3's).</summary>
    private byte[] StockWithTripwires()
    {
        var bytes = (byte[])_stockBytes.Clone();
        foreach (var (start, _, _) in Pool4.Stretches) BgdaExecutable.Pool4Tripwire(start).CopyTo(bytes, start - FileOffset);
        return bytes;
    }

    [Test]
    public void ThePoolIsTheGamesBytesInTheStockExecutable()
    {
        Assert.That(Pool4.Stretches.Length, Is.EqualTo(33));
        Assert.That(BgdaExecutable.Pool4Stretches, Is.EqualTo(33));
        Assert.That(BgdaExecutable.Pool4Bytes, Is.EqualTo(5652));
        Assert.That(BgdaExecutable.Pool4Largest, Is.EqualTo(792));
        Assert.That(Pool4.Stretches.Sum(s => s.End - s.Start), Is.EqualTo(Pool4.Size));
        var all = Pool4.Stretches.SelectMany(s => Convert.FromBase64String(s.Base64)).ToArray();
        Assert.That(Convert.ToHexString(SHA256.HashData(all)).ToLowerInvariant(), Is.EqualTo(Pool4.OriginalSha256));

        var exe = Stock();
        Assert.That(exe.Pool4InFile, Is.True);
        Assert.That(exe.Pool4FreeBytes, Is.EqualTo(5652));
        foreach (var (start, end, b64) in Pool4.Stretches)
        {
            Assert.That(end - start is >= 32 and <= 792 && (end - start) % 4 == 0 && start % 4 == 0, Is.True,
                $"0x{start:X8}: 32 to 792 bytes, whole words");
            Assert.That(Convert.FromBase64String(b64).Length, Is.EqualTo(end - start));
            Assert.That(BgdaExecutable.Pool4End(start), Is.EqualTo(end));
            Assert.That(exe.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Game), $"0x{start:X8}");
            if (BgdaExecutable.Pool4IsData(start))
                Assert.That(start >= 0x00302A80 && end <= 0x00321E28, Is.True, $"0x{start:X8} is in .rodata");
            else
                Assert.That(start >= 0x00100000 && end <= 0x0022F524, Is.True, $"0x{start:X8} is in .text");
        }

        Assert.That(Pool4.DataStarts, Is.EqualTo(new[] { 0x0030D250, 0x00311740, 0x0031B410 }));
        Assert.That(BgdaExecutable.Pool4Starts, Is.Ordered);
        Assert.That(() => BgdaExecutable.Pool4End(0x00103114), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void NoStretchOverlapsAnotherOrTheOtherPools()
    {
        var sorted = Pool4.Stretches.OrderBy(s => s.Start).ToList();
        for (var i = 1; i < sorted.Count; i++) Assert.That(sorted[i].Start, Is.GreaterThanOrEqualTo(sorted[i - 1].End));
        foreach (var (start, end, _) in Pool4.Stretches)
        {
            Assert.That(FeatPatch.Pool.Any(p => start < p.End && p.Start < end), Is.False, $"0x{start:X8} is outside the feats pools");
            Assert.That(Pool3.Stretches.Any(p => start < p.End && p.Start < end), Is.False, $"0x{start:X8} is outside the third pool");
        }

        // the Black Steel Golem's methods and tables, which room test 2's first pool held by mistake, are not in it
        foreach (var va in new[] { 0x001C3A98, 0x001C3AB0, 0x001C3E68, 0x001C3F10, 0x001C3F90, 0x001C4120, 0x001C41F0, 0x00318210, 0x00318390 })
            Assert.That(Pool4.Stretches.Any(s => s.Start <= va && va < s.End), Is.False, $"0x{va:X8}");
    }

    [Test]
    public void TripwiresAreAsPool4PyWritesThem()
    {
        var bytes = StockWithTripwires();
        Assert.That(Md5(bytes), Is.EqualTo(StockTripwiresMd5), "pool4.py tripwire's file");
        var exe = FromBytes(bytes, "tripwires");
        foreach (var (start, _, _) in Pool4.Stretches) Assert.That(exe.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Tripwire));
        Assert.That(exe.Pool4FreeBytes, Is.EqualTo(5652), "a test build's tripwires count as free");

        // stretch 0 (0x00103110, 144 bytes): 'j 0x0C000000', nop, 'j 0x0C000010', nop, ... nop
        Assert.That(Word(bytes, 0x00103110), Is.EqualTo(Jump(0x0C000000)));
        Assert.That(Word(bytes, 0x00103114), Is.EqualTo(0u));
        Assert.That(Word(bytes, 0x00103118), Is.EqualTo(Jump(0x0C000010)));
        Assert.That(Word(bytes, 0x0010319C), Is.EqualTo(0u), "it ends with a nop");
        // stretch 32 (the last: ShatterSpell's vtable at 0x0031B410): 'j 0x0C020000', which read as data is 0x0B008000
        Assert.That(Word(bytes, 0x0031B410), Is.EqualTo(Jump(0x0C020000)));
        Assert.That(Word(bytes, 0x0031B410), Is.EqualTo(0x0B008000u));
        // as PCSX2 showed them in room test 3's running game
        Assert.That(Convert.ToHexString(bytes, 0x0030D250 - FileOffset, 16).ToLowerInvariant(), Is.EqualTo("0078000b000000000478000b00000000"));
        Assert.That(Convert.ToHexString(bytes, 0x0022E6B0 - FileOffset, 16).ToLowerInvariant(), Is.EqualTo("0074000b000000000474000b00000000"));

        // and back: the game's bytes in every stretch are the stock file
        foreach (var (start, _, _) in Pool4.Stretches) BgdaExecutable.Pool4Original(start).CopyTo(bytes, start - FileOffset);
        Assert.That(bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AnythingElseInAStretchIsOther()
    {
        var bytes = (byte[])_stockBytes.Clone();
        bytes[0x0010C000 + 100 - FileOffset] ^= 0x01;
        var tripped = StockWithTripwires();
        tripped[0x00311740 + 4 - FileOffset] = 0x01; // a word written over one of the data stretch's nops
        foreach (var (name, file, changed, size) in new[] { ("game", bytes, 0x0010C000, 792), ("tripwire", tripped, 0x00311740, 128) })
        {
            var exe = FromBytes(file, name);
            Assert.That(exe.Pool4StretchHolds(changed), Is.EqualTo(Pool4Holds.Other), name);
            Assert.That(exe.Pool4FreeBytes, Is.EqualTo(5652 - size), name);
            foreach (var (start, _, _) in Pool4.Stretches.Where(s => s.Start != changed))
                Assert.That(exe.Pool4StretchHolds(start), Is.Not.EqualTo(Pool4Holds.Other), $"{name}: 0x{start:X8}");
        }
    }

    [Test]
    public void NoPatchWritesInIt()
    {
        var exe = Stock();
        exe.EnableThreePlayers();
        exe.SetHudLayout(HudLayout.Default);
        exe.SetCorrosive(CorrosiveSettings.Default);
        exe.SetGlowSettings(exe.GetGlowSettings());
        exe.SetItemPropFix(true);
        exe.SetBorrowedSpells(BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings), FeatPatch.EnemyAiParts);
        exe.SetMiniBeholders(true);
        exe.SetFriendlyCats(true);
        exe.SetSpittingFish(true);
        exe.SetWisdomCharisma(true);
        exe.SetWhoMayUse(true);
        exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        exe.SetSpiders(true);
        exe.SetChampions(true);
        Assert.That(exe.ModelTableMoveProblem(), Is.Null);
        exe.AddItemModel("pk_test.vif", "pk_test.tex");
        var saved = SaveAndReopen(exe, "everything");
        Assert.That(saved.GetModelTableState(), Is.EqualTo(ModelTableState.Moved));
        foreach (var (start, _, _) in Pool4.Stretches)
            Assert.That(saved.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Game), $"no patch writes in 0x{start:X8}");
        Assert.That(saved.Pool4FreeBytes, Is.EqualTo(5652));
    }
}
