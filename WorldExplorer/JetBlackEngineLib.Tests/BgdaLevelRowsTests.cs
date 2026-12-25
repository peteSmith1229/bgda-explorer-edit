using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Settings for new levels (BgdaExecutable.LevelRows.cs) on the stock PAL executable in Test_files (skipped when it is not
/// present): what WorldExplorer writes is levelrows.py's (version rows2; without an area level its files are rows1's), the addresses are the ones worked out by hand in
/// levelrows' expected_layout.json, taking it out gives the game's bytes back, the settings read back, every refusal leaves
/// the file as it was, a test build's tripwires count as free, and every other patch leaves it alone and it leaves them.
/// </summary>
[TestFixture]
public class BgdaLevelRowsTests
{
    // The MD5s below were made by running levelrows.py (rows1) with the settings of each case on the files named in each
    // case's comment: "python3 -B levelrows.py install <file> <out> <settings.json>" and "... remove <file> <out>" (the oracle
    // folder's tool, itself run on the stock executable, MD5 34874fe1aaed80fe52ad3911a7f304aa), then md5sum of the output. The
    // tripwire file is pool3.py's tripwire for every one of its stretches and pool4.py's for every one of its stretches,
    // written over the stock file (MD5 37eb316d2d0d8648f7562f89f56ff1c6).

    private const string StockMd5 = "34874fe1aaed80fe52ad3911a7f304aa";
    private const string TripwiresMd5 = "37eb316d2d0d8648f7562f89f56ff1c6";

    private const int FileOffset = 0xFF000;
    private const int HookAt = 0x001828D8, Code = 0x001D49E0, Table = 0x002AB2D8, RowSize = 56;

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaLevelRowsTests-" + Guid.NewGuid().ToString("N"));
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

    private static byte[] Changed(byte[] bytes, params (int Va, uint Xor)[] edits)
    {
        var c = (byte[])bytes.Clone();
        foreach (var (va, x) in edits) c[va - FileOffset] ^= (byte)x;
        return c;
    }

    private byte[] WithWords(params (int Va, uint Word)[] edits)
    {
        var c = (byte[])_stockBytes.Clone();
        foreach (var (va, w) in edits) SetWord(c, va, w);
        return c;
    }

    /// <summary>The stock file with pool3.py's and pool4.py's tripwires in every stretch of both pools (a test build).</summary>
    private byte[] StockWithTripwires()
    {
        var bytes = (byte[])_stockBytes.Clone();
        foreach (var (start, _, _) in Pool3.Stretches) BgdaExecutable.Pool3Tripwire(start).CopyTo(bytes, start - FileOffset);
        foreach (var (start, _, _) in Pool4.Stretches) BgdaExecutable.Pool4Tripwire(start).CopyTo(bytes, start - FileOffset);
        return bytes;
    }

    /// <summary>True when byte <paramref name="i"/> is the hook word or lies in one of the 15 stretches the patch may use.</summary>
    private static bool InLevelRows(int i) =>
        (i >= HookAt - FileOffset && i < HookAt - FileOffset + 4) ||
        LevelRowsPatch.Pool.Any(p => i >= p.Start - FileOffset && i < p.Start + p.Bytes - FileOffset);

    // ─────────────────────────────── the settings used ───────────────────────────────

    private static LevelRowSetting Own(string name, string baseRow, uint flags) => LevelRowSetting.OwnRow(name, baseRow, flags);

    private static LevelRowSetting Use(string name, string row) => LevelRowSetting.UsingRow(name, row);

    /// <summary>The oracle folder's settings.json: the one level Pete's build has.</summary>
    private static List<LevelRowSetting> Delivered() => new() { Own("dwarfhse", "default", 0x00100020) };

    /// <summary>test_settings_full.json: two levels that use stock rows, three own rows, one shared.</summary>
    private static List<LevelRowSetting> Full() => new()
    {
        Use("a", "tavern"), Use("dwf", "default"), Own("house", "default", 0x00100020), Own("dwarf_a", "default", 0x00100020),
        Own("townhse1", "town", 0x00100428), Own("campfire", "minecamp", 0x00080424)
    };

    /// <summary>Six different own rows, the most there is room for.</summary>
    private static List<LevelRowSetting> SixOwn() => new()
    {
        Own("row0", "default", 0x00100000), Own("row1", "town", 0x00100001), Own("row2", "minecamp", 0x00100002),
        Own("row3", "default", 0x00100003), Own("row4", "town", 0x00100004), Own("row5", "minecamp", 0x00100005)
    };

    private static List<LevelRowSetting> Tavern() => new() { Use("tavlvl", "tavern") };

    /// <summary>Six levels of eight characters, rows used and own.</summary>
    private static List<LevelRowSetting> SixNames() => new()
    {
        Use("abcdefgh", "town"), Own("ijklmnop", "town", 0x00080428), Own("qrstuvwx", "chapel", 0x00200120),
        Own("yz012345", "default", 0x01200000), Use("a_b_c_d_", "mine3"), Own("zzzzzzzz", "tower1", 0x01200020)
    };

    /// <summary>Each case: its settings; levelrows.py's file on the stock executable; on the tripwire file; and the tripwire
    /// file with the patch taken out again.</summary>
    private static (string Name, List<LevelRowSetting> Settings, string StockMd5, string TripwiresInMd5, string TripwiresOutMd5)[] Cases() =>
        new[]
        {
            // settings.json: also the oracle's SLES_506.72_rows1 (Pete's build with nothing else), MD5 1b2a44cc...
            ("settings.json", Delivered(), "1b2a44ccb687755aca3228ca514f2a25", "acb1145b5d74900da4823f03051579fe", "5193571a884c227f98062c07a715875b"),
            ("test_settings_full.json", Full(), "18e802d0e588dc64a72c309aebc83dac", "048bd4218f469bfde201e298291be4db", "782b69740562698f8c5c51e5373a29e5"),
            ("six own rows", SixOwn(), "c38e8e1862e045e254174b1649ba3893", "49eea36e345bbeed405a98a723b01612", "16e947a228d1370b55d729cc07a03563"),
            ("tavern, one level using a stock row", Tavern(), "ac5b53b4a56a1704a13f94e707e8b202", "7bac2b66d3cb63efdf495d42ec37bccb", "959f3d8c10df71e5b7c0acf70cad78d7"),
            ("six 8-character names", SixNames(), "1023fbb9adf34db65863c9efdc2c5818", "ff97c89f623e1ea67a1a8f9a1e0c1556", "089188fbe7b8edd79b2d8817ae1f30b6")
        };

    // ─────────────────────────────── the stock file ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(Md5(_stockBytes), Is.EqualTo(StockMd5));
        Assert.That(exe.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.Off), detail);
        Assert.That(detail, Does.Contain("default row"));
        Assert.That(exe.HasLevelRows, Is.False);
        Assert.That(exe.LevelRowsCantGoIn(), Is.Null);
        Assert.That(exe.GetLevelRows(), Is.Empty);
        Assert.That(exe.GetLevelRowSettings(), Is.Empty);
        Assert.That(exe.LevelRowsStretches(), Is.Empty);
        Assert.That(exe.LevelRowsBytes, Is.EqualTo(0));
        Assert.That(Word(_stockBytes, HookAt), Is.EqualTo(0x10000003u), "the loader's word the hook replaces");
        var room = exe.GetLevelRowsRoom()!;
        Assert.That((room.FreeBytes, room.TotalBytes, room.FreeRowSlots), Is.EqualTo((960, 960, 6)));
        foreach (var p in LevelRowsPatch.Pool) Assert.That(exe.Pool3StretchHolds(p.Start), Is.EqualTo(Pool3Holds.Game), $"0x{p.Start:X8}");
    }

    [Test]
    public void TheGamesTableIsRead()
    {
        var table = BgdaExecutable.LevelRowsStockTable;
        Assert.That(table.Count, Is.EqualTo(46));
        Assert.That(table[0].Name, Is.EqualTo("tutor"));
        Assert.That(table[45].Name, Is.EqualTo("default"));
        for (var i = 0; i < table.Count; i++)
        {
            Assert.That(table[i].Index, Is.EqualTo(i));
            Assert.That(table[i].Flags, Is.EqualTo(Word(_stockBytes, Table + i * RowSize + 0x34)), $"row {i}'s flags");
        }

        // the 45 names are the strings the rows point at
        for (var i = 0; i < 45; i++)
        {
            var p = (int)Word(_stockBytes, Table + i * RowSize);
            var raw = _stockBytes.AsSpan(p - FileOffset);
            Assert.That(Encoding.ASCII.GetString(raw[..raw.IndexOf((byte)0)]), Is.EqualTo(table[i].Name), $"row {i}");
        }

        Assert.That(Word(_stockBytes, Table + 45 * RowSize), Is.EqualTo(0u), "the default row has no name");
        Assert.That(BgdaExecutable.LevelRowsStockRowNamed("default")!.Index, Is.EqualTo(45));
        Assert.That(BgdaExecutable.LevelRowsStockRowNamed("town")!.Index, Is.EqualTo(2));
        Assert.That(BgdaExecutable.LevelRowsStockRowNamed("nosuchrow"), Is.Null);
        Assert.That(BgdaExecutable.LevelRowsActsOf(0x00100020), Is.EqualTo(new[] { 2 }));
        Assert.That(BgdaExecutable.LevelRowsActsOf(0x00380000), Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(BgdaExecutable.LevelRowsActsOf(0x01000020), Is.Empty);
    }

    [Test]
    public void ItsConstantsAreTheOraclesAndThePoolsOwn()
    {
        Assert.That(BgdaExecutable.LevelRowsVersion, Is.EqualTo("rows2"));
        Assert.That(BgdaExecutable.LevelRowsNameMax, Is.EqualTo(8));
        Assert.That(BgdaExecutable.LevelRowsPoolStretches, Is.EqualTo(15));
        Assert.That(BgdaExecutable.LevelRowsPoolBytes, Is.EqualTo(960));
        Assert.That(BgdaExecutable.LevelRowsMostOwnRows, Is.EqualTo(6));
        Assert.That(BgdaExecutable.LevelRowsMostLevels, Is.EqualTo(6));
        Assert.That(BgdaExecutable.LevelFlagPeaceful, Is.EqualTo(0x20u));
        Assert.That(BgdaExecutable.LevelFlagAct1, Is.EqualTo(0x00080000u));
        Assert.That(BgdaExecutable.LevelFlagAct2, Is.EqualTo(0x00100000u));
        Assert.That(BgdaExecutable.LevelFlagAct3, Is.EqualTo(0x00200000u));
        Assert.That(BgdaExecutable.LevelFlagNoRecall, Is.EqualTo(0x01000000u));

        // pool3.py's stretches 1, 3, 12, 16, 17, 31, 33, 34, 36, 38, 53, 56, 57, 60 and 64, each whole
        Assert.That(LevelRowsPatch.Pool.Select(p => p.Index), Is.EqualTo(new[] { 1, 3, 12, 16, 17, 31, 33, 34, 36, 38, 53, 56, 57, 60, 64 }));
        Assert.That(LevelRowsPatch.Pool.Select(p => p.Start), Is.EqualTo(new[]
        {
            0x00103204, 0x00108200, 0x00130FFC, 0x001388F4, 0x00138A90, 0x001AEE00, 0x001BFD70, 0x001C25B0, 0x001D49E0, 0x001E2234,
            0x00206FD8, 0x00207EE0, 0x00207F60, 0x00208380, 0x002084E0
        }));
        Assert.That(LevelRowsPatch.Pool.Select(p => p.Bytes), Is.EqualTo(new[] { 52, 48, 60, 44, 80, 80, 80, 80, 80, 52, 80, 80, 48, 48, 48 }));
        foreach (var p in LevelRowsPatch.Pool)
        {
            Assert.That(Pool3.Stretches[p.Index].Start, Is.EqualTo(p.Start), $"stretch {p.Index}");
            Assert.That(Pool3.Stretches[p.Index].End - Pool3.Stretches[p.Index].Start, Is.EqualTo(p.Bytes), $"stretch {p.Index}");
        }

        // the placement rule: the code in 36; own rows in 56, 53, 34, 33, 31, 12 (the slot of a stretch sits at its start + pad, which
        // is on the table's 56-byte grid); the list in the first of 64, 60, 57, 38, 17 that holds it
        Assert.That(LevelRowsPatch.CodeIndex, Is.EqualTo(36));
        Assert.That(LevelRowsPatch.RowOrder, Is.EqualTo(new[] { 56, 53, 34, 33, 31, 12 }));
        Assert.That(LevelRowsPatch.ListOrder, Is.EqualTo(new[] { 64, 60, 57, 38, 17 }));
        Assert.That(LevelRowsPatch.NameOrder, Is.EqualTo(new[] { 64, 60, 57, 38, 17, 16, 3, 1 }));
        foreach (var p in LevelRowsPatch.Pool.Where(p => p.Slots > 0))
        {
            Assert.That((p.Start + p.Pad - Table) % RowSize, Is.EqualTo(0), $"stretch {p.Index}'s slot is on the table's grid");
            Assert.That(p.Pad + RowSize, Is.LessThanOrEqualTo(p.Bytes), $"stretch {p.Index} holds its row");
        }

        // the hook's words as levelrows.py writes them, for the two list addresses of the oracle's expected layouts
        Assert.That(LevelRowsPatch.CodeWords, Is.EqualTo(19));
        Assert.That(LevelRowsPatch.Code, Is.EqualTo(Code));
        Assert.That(LevelRowsPatch.HookAt, Is.EqualTo(HookAt));
        Assert.That(LevelRowsPatch.StockHook, Is.EqualTo(0x10000003u));
        var expected = new uint[]
        {
            0, 0, 0x8d0a0000, 0x1140000d, 0x2508000c, 0x0280582d, 0x914c0000, 0x916d0000, 0x254a0001, 0x158dfff8, 0x256b0001, 0x1580fffa,
            0x00000000, 0x8d12fff8, 0x8d15fffc, 0x08060a41, 0x0240802d, 0x08060a3a, 0x00000000
        };
        Assert.That(LevelRowsPatch.HookTemplate.Skip(2), Is.EqualTo(expected.Skip(2)));
        foreach (var (list, hi, lo) in new[] { (0x002084E0, 0x3c080021u, 0x250884e0u), (0x00138A90, 0x3c080014u, 0x25088a90u) })
        {
            var bytes = Stock();
            bytes.SetLevelRows(list == 0x002084E0 ? Delivered() : Full());
            var (_, saved) = SaveAndReopen(bytes, $"hook-{list:X}");
            Assert.That(Word(saved, Code), Is.EqualTo(hi), $"list at 0x{list:X8}");
            Assert.That(Word(saved, Code + 4), Is.EqualTo(lo), $"list at 0x{list:X8}");
            for (var k = 2; k < 19; k++) Assert.That(Word(saved, Code + 4 * k), Is.EqualTo(expected[k]), $"word {k}");
            Assert.That(Word(saved, HookAt), Is.EqualTo(0x08075278u), "j 0x001D49E0");
        }
    }

    // ─────────────────────────────── what is written ───────────────────────────────

    [Test]
    public void FilesAreLevelrowsPys()
    {
        foreach (var (name, settings, md5, _, _) in Cases())
        {
            var exe = Stock();
            Assert.That(exe.LevelRowsProblem(settings), Is.Null, name);
            exe.SetLevelRows(settings);
            var (saved, bytes) = SaveAndReopen(exe, "py-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(Md5(bytes), Is.EqualTo(md5), name);
            Assert.That(saved.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.On), name + ": " + detail);
            Assert.That(saved.HasLevelRows, Is.True);
            Assert.That(saved.LevelRowsCantGoIn(), Is.Null);
            Assert.That(OnlyLevelRowsDiffer(bytes, _stockBytes), Is.True, name + ": nothing outside the hook and the 15 stretches changed");
        }
    }

    private static bool OnlyLevelRowsDiffer(byte[] a, byte[] b) => Differences(a, b).All(InLevelRows);

    [Test]
    public void TheDeliveredFileIsTheOraclesRows1()
    {
        // exe/SLES_506.72_rows1, which levelrows.py made from settings.json
        var exe = Stock();
        exe.SetLevelRows(Delivered());
        Assert.That(Md5(SaveAndReopen(exe, "delivered").Bytes), Is.EqualTo("1b2a44ccb687755aca3228ca514f2a25"));
    }

    /// <summary>expected_layout.json's addresses (worked out by hand from the placement rule, not produced by levelrows.py): the
    /// code, the list, and for each level where its name goes and, for an own row, where the row goes and the pointer it
    /// holds (the first level that uses it).</summary>
    private static (string Set, List<LevelRowSetting> Settings, int List, (string Name, int NameAt, int RowAt, int RowPtr)[] Levels)[] Layouts() => new[]
    {
        ("settings.json", Delivered(), 0x002084E0, new[] { ("dwarfhse", 0x00207EE0, 0x00207EF8, 0x00207EE0) }),
        ("test_settings_full.json", Full(), 0x00138A90, new[]
        {
            ("a", 0x00207EE0, 0, 0), ("dwf", 0x00207EE4, 0, 0), ("house", 0x00207EE8, 0x00207EF8, 0x00207EE8),
            ("dwarf_a", 0x00207EF0, 0x00207EF8, 0x00207EE8), ("townhse1", 0x00207018, 0x00206FE0, 0x00207018),
            ("campfire", 0x001C25B0, 0x001C25C0, 0x001C25B0)
        }),
        ("six own rows", SixOwn(), 0x00138A90, new[]
        {
            ("row0", 0x00207EE0, 0x00207EF8, 0x00207EE0), ("row1", 0x00207EE8, 0x00206FE0, 0x00207EE8),
            ("row2", 0x00207EF0, 0x001C25C0, 0x00207EF0), ("row3", 0x00206FD8, 0x001BFD80, 0x00206FD8),
            ("row4", 0x00207018, 0x001AEE08, 0x00207018), ("row5", 0x00207020, 0x00131000, 0x00207020)
        })
    };

    [Test]
    public void ItPutsEverythingWhereTheHandWorkedLayoutSays()
    {
        foreach (var (set, settings, list, levels) in Layouts())
        {
            var exe = Stock();
            exe.SetLevelRows(settings);
            var (saved, bytes) = SaveAndReopen(exe, "layout-" + Md5(Encoding.ASCII.GetBytes(set)));
            Assert.That(Word(bytes, HookAt), Is.EqualTo(0x08075278u), set);
            var listWord = (int)((Word(bytes, Code) << 16) + (uint)(short)Word(bytes, Code + 4));
            Assert.That(listWord, Is.EqualTo(list), $"{set}: the list's address (in the code's first two words)");
            var entries = saved.GetLevelRows();
            Assert.That(entries.Select(e => e.Name), Is.EqualTo(levels.Select(l => l.Name)), set);
            for (var k = 0; k < levels.Length; k++)
            {
                var (name, nameAt, rowAt, rowPtr) = levels[k];
                var e = entries[k];
                Assert.That(e.NameAt, Is.EqualTo(nameAt), $"{set}: {name}'s name");
                Assert.That(Encoding.ASCII.GetString(bytes.AsSpan(nameAt - FileOffset, name.Length)), Is.EqualTo(name));
                Assert.That(bytes[nameAt - FileOffset + name.Length], Is.EqualTo((byte)0), $"{set}: {name} ends");
                // the list's entry: the name, then the row's offset from the table and its number
                var at = list + 12 * k;
                Assert.That(Word(bytes, at), Is.EqualTo((uint)nameAt), $"{set}: entry {k}'s name pointer");
                Assert.That(Word(bytes, at + 4), Is.EqualTo((uint)(e.Index * RowSize)), $"{set}: entry {k}'s offset");
                Assert.That(Word(bytes, at + 8), Is.EqualTo((uint)e.Index), $"{set}: entry {k}'s row number");
                if (rowAt != 0)
                {
                    Assert.That(e.IsOwn, Is.True, name);
                    Assert.That(e.RowAt, Is.EqualTo(rowAt), $"{set}: {name}'s row");
                    Assert.That(Table + e.Index * RowSize, Is.EqualTo(rowAt), $"{set}: the row's number puts it at its address");
                    Assert.That(e.Index, Is.LessThan(0), "an own row lies below the table");
                    Assert.That(Word(bytes, rowAt), Is.EqualTo((uint)rowPtr), $"{set}: {name}'s row's name pointer");
                    Assert.That(Word(bytes, rowAt + 0x34), Is.EqualTo(e.Flags));
                    // the rest of the row is the base's
                    var baseRow = BgdaExecutable.LevelRowsStockRowNamed(e.Base!)!;
                    var want = _stockBytes.AsSpan(Table - FileOffset + baseRow.Index * RowSize, RowSize).ToArray();
                    var have = bytes.AsSpan(rowAt - FileOffset, RowSize).ToArray();
                    for (var b = 0; b < RowSize; b++)
                    {
                        if (b is < 4 or (>= 0x34 and < 0x38)) continue;
                        Assert.That(have[b], Is.EqualTo(want[b]), $"{set}: {name}'s row byte {b}");
                    }
                }
                else
                {
                    Assert.That(e.IsOwn, Is.False, name);
                    Assert.That(e.Index, Is.EqualTo(BgdaExecutable.LevelRowsStockRowNamed(e.Use!)!.Index), name);
                }
            }

            Assert.That(Word(bytes, list + 12 * levels.Length), Is.EqualTo(0u), $"{set}: the list ends");
            // the stretches used: the code's, the list's, the names' and the rows'
            foreach (var s in saved.LevelRowsStretches()) Assert.That(LevelRowsPatch.Pool.Any(p => p.Start == s), Is.True, $"0x{s:X8}");
            Assert.That(saved.LevelRowsStretches(), Does.Contain(Code), set);
        }
    }

    [Test]
    public void TheSettingsReadBack()
    {
        foreach (var (name, settings, _, _, _) in Cases())
        {
            var exe = Stock();
            exe.SetLevelRows(settings);
            var (saved, _) = SaveAndReopen(exe, "back-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(saved.GetLevelRowSettings(), Is.EqualTo(settings), name);
            var entries = saved.GetLevelRows();
            for (var k = 0; k < settings.Count; k++)
            {
                Assert.That(entries[k].Setting, Is.EqualTo(settings[k]), $"{name}: level {k}");
                Assert.That(entries[k].Flags, Is.EqualTo(settings[k].IsOwn ? settings[k].Flags : BgdaExecutable.LevelRowsStockRowNamed(settings[k].Use!)!.Flags));
            }

            var room = saved.GetLevelRowsRoom()!;
            Assert.That(room.TotalBytes, Is.EqualTo(960));
            Assert.That(room.FreeBytes, Is.LessThan(960));
            Assert.That(saved.LevelRowsBytes, Is.GreaterThan(0));
        }

        // levelrows.py's report on its own files: room left (bytes, row slots) for each
        var want = new[] { (800, 5), (592, 3), (424, 0), (860, 6), (512, 2) };
        var cases = Cases();
        for (var k = 0; k < cases.Length; k++)
        {
            var exe = Stock();
            exe.SetLevelRows(cases[k].Settings);
            var room = exe.GetLevelRowsRoom()!;
            Assert.That((room.FreeBytes, room.FreeRowSlots), Is.EqualTo(want[k]), cases[k].Name);
        }
    }

    [Test]
    public void ItComesOutLeavingTheGamesBytes()
    {
        foreach (var (name, settings, _, _, _) in Cases())
        {
            var exe = Stock();
            exe.SetLevelRows(settings);
            var (saved, _) = SaveAndReopen(exe, "out-" + Md5(Encoding.ASCII.GetBytes(name)));
            saved.RemoveLevelRows();
            var (out1, outBytes) = SaveAndReopen(saved, "out2-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(Md5(outBytes), Is.EqualTo(StockMd5), name);
            Assert.That(outBytes, Is.EqualTo(_stockBytes), name);
            Assert.That(out1.GetLevelRowsState(), Is.EqualTo(LevelRowsState.Off));
        }

        // taking out what is not in changes nothing
        var stock = Stock();
        stock.RemoveLevelRows();
        Assert.That(SaveAndReopen(stock, "out-none").Bytes, Is.EqualTo(_stockBytes));
        // an empty list of levels is taking it out
        var withLevels = Stock();
        withLevels.SetLevelRows(Delivered());
        withLevels.SetLevelRows(new List<LevelRowSetting>());
        Assert.That(SaveAndReopen(withLevels, "out-empty").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void FourLevelsFillTheirListStretchExactly()
    {
        // four levels' list is 4 x 12 + 4 = 52 bytes, the whole of stretch 38 (0x001E2234): the first of 64, 60, 57 and 38 that holds it;
        // levelrows.py's file for these levels (the names go in the stretches before it)
        var levels = new List<LevelRowSetting> { Use("l1", "town"), Use("l2", "tavern"), Use("l3", "default"), Use("l4", "mine1") };
        Assert.That(Pool3.Stretches[38].End - Pool3.Stretches[38].Start, Is.EqualTo(52));
        var exe = Stock();
        exe.SetLevelRows(levels);
        var (saved, bytes) = SaveAndReopen(exe, "four");
        Assert.That(Md5(bytes), Is.EqualTo("78df23caa6aa27b093d2d8d2975f8139"));
        Assert.That((Word(bytes, Code), Word(bytes, Code + 4)), Is.EqualTo((0x3c08001eu, 0x25082234u)));
        Assert.That(saved.GetLevelRowSettings(), Is.EqualTo(levels));
        Assert.That(saved.LevelRowsStretches(), Does.Contain(0x001E2234));
        Assert.That(Word(bytes, 0x001E2234 + 48), Is.EqualTo(0u), "the list ends with its last four bytes");
        saved.RemoveLevelRows();
        Assert.That(SaveAndReopen(saved, "four-out").Bytes, Is.EqualTo(_stockBytes));

        // three levels are 40 bytes: the first stretch, 64
        var three = Stock();
        three.SetLevelRows(levels.Take(3).ToList());
        var (savedThree, threeBytes) = SaveAndReopen(three, "three");
        Assert.That((Word(threeBytes, Code), Word(threeBytes, Code + 4)), Is.EqualTo((0x3c080021u, 0x250884e0u)));
        Assert.That(savedThree.GetLevelRowSettings(), Is.EqualTo(levels.Take(3).ToList()));
    }

    [Test]
    public void ARoomCountsOnlyWhatIsFree()
    {
        // a stretch (1) that another patch holds is not room: levelrows.py's "room left in the 15 stretches: 808 of 960 bytes; 6 row slots"
        // for the file below (the code's 76 bytes, the list's 16 and a name's 8 are taken, and stretch 1's 52 aren't free)
        var other = FromBytes(Changed(_stockBytes, (0x103208, 0x5A)), "room-other");
        var room0 = other.GetLevelRowsRoom()!;
        Assert.That((room0.FreeBytes, room0.TotalBytes, room0.FreeRowSlots), Is.EqualTo((908, 960, 6)));
        other.SetLevelRows(Tavern());
        var (saved, bytes) = SaveAndReopen(other, "room-other-saved");
        Assert.That(Md5(bytes), Is.EqualTo("55f390fb4897eb757e412796d545692b"), "levelrows.py's file");
        var room = saved.GetLevelRowsRoom()!;
        Assert.That((room.FreeBytes, room.TotalBytes, room.FreeRowSlots), Is.EqualTo((808, 960, 6)));
    }

    [Test]
    public void ChangingTheSettingsIsWritingThemAfresh()
    {
        var exe = Stock();
        exe.SetLevelRows(SixNames());
        exe.SetLevelRows(Delivered());
        Assert.That(Md5(SaveAndReopen(exe, "change-1").Bytes), Is.EqualTo(Cases()[0].StockMd5));
        exe.SetLevelRows(Full());
        Assert.That(Md5(SaveAndReopen(exe, "change-2").Bytes), Is.EqualTo(Cases()[1].StockMd5));
        exe.SetLevelRows(Tavern());
        Assert.That(Md5(SaveAndReopen(exe, "change-3").Bytes), Is.EqualTo(Cases()[3].StockMd5));
        exe.SetLevelRows(Tavern());
        Assert.That(Md5(SaveAndReopen(exe, "change-4").Bytes), Is.EqualTo(Cases()[3].StockMd5), "the same again");
        exe.RemoveLevelRows();
        Assert.That(SaveAndReopen(exe, "change-5").Bytes, Is.EqualTo(_stockBytes));
    }

    // ─────────────────────────────── the lookup rule and the warnings ───────────────────────────────

    /// <summary>Every level on the disc and the stock row the game's own lookup gives it (the first row, in table order, whose
    /// name the level's name contains; otherwise the default row), written out by hand from the table's names (oracle/new-area.md
    /// and levelrows' test DISC).</summary>
    private static readonly (string Level, string Row)[] DiscLevels =
    {
        ("bog1", "bog"), ("bthrone", "bthrone"), ("burneye1", "burneye1"), ("burneye2", "burneye2"), ("burneye3", "burneye3"),
        ("burneye4", "burneye4"), ("burnfrst", "burnfrst"), ("cellar1", "cellar"), ("chapel", "chapel"), ("chekeep1", "chekeep1"),
        ("chekeep2", "chekeep2"), ("chelimb1", "chelimb"), ("crypt1", "crypt1"), ("crypt2", "crypt2"), ("csewer1", "sewer1"),
        ("cuttown", "cuttown"), ("gauntlet", "gauntlet"), ("icecave1", "icecave1"), ("icecave2", "icecave2"), ("icecave3", "icecave3"),
        ("mine1", "mine1"), ("mine2", "mine2"), ("mine3", "mine3"), ("minecamp", "minecamp"), ("old", "default"), ("save", "default"),
        ("sewer1", "sewer1"), ("sewer2", "sewer2"), ("shells1", "default"), ("sigtower", "sigtower"), ("smlcave1", "smlcave"),
        ("smlcave2", "smlcave"), ("smlcave3", "smlcave"), ("smlcave4", "smlcave"), ("snowpeak", "snowpeak"), ("swamp1", "swamp1"),
        ("swamp2", "swamp2"), ("tavern", "tavern"), ("temple1", "temple"), ("test", "default"), ("thieves1", "thieves1"),
        ("thieves2", "thieves2"), ("thieves3", "thieves3"), ("tower1", "tower1"), ("tower2", "tower2"), ("tower3", "tower3"),
        ("tower4", "tower4"), ("towerb", "towerb"), ("towerh", "towerh"), ("towert", "towert"), ("town", "town"), ("tutor", "tutor"),
        ("windwalk", "windwalk")
    };

    [Test]
    public void TheLookupRuleGivesEveryDiscLevelItsRow()
    {
        Assert.That(DiscLevels.Length, Is.EqualTo(53));
        Assert.That(BgdaExecutable.LevelRowsDiscLevels, Is.EqualTo(DiscLevels.Select(d => d.Level).OrderBy(n => n, StringComparer.Ordinal)));
        foreach (var (level, row) in DiscLevels)
            Assert.That(BgdaExecutable.LevelRowsStockRowFor(level).Name, Is.EqualTo(row), level);

        // the first row in table order wins: "cuttown" holds "town" too but "cuttown" is first; "thieves10" holds "thieves1"
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("cuttown").Index, Is.EqualTo(1));
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("xtownx").Name, Is.EqualTo("town"));
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("thieves10").Name, Is.EqualTo("thieves1"));
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("xtutorcuttown").Name, Is.EqualTo("tutor"));
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("dwarfhse").Name, Is.EqualTo("default"));
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("dwarfhse").Index, Is.EqualTo(45));
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("Town").Name, Is.EqualTo("default"), "the lookup is case-sensitive");
        Assert.That(BgdaExecutable.LevelRowsStockRowFor("").Name, Is.EqualTo("default"));
    }

    [Test]
    public void ItWarnsOfNamesThatChangeAStockLevel()
    {
        // levelrows.py's warnings (S1 to S6): a stock row's name, a level on the disc, a name the game's lookup would have sent elsewhere
        var town = BgdaExecutable.LevelRowsNameWarnings("town").Single();
        Assert.That(town.Kind, Is.EqualTo(LevelRowsWarningKind.StockRowName));
        Assert.That(town.Text, Does.Contain("\"town\""));
        Assert.That(town.Text, Does.Contain("stock row"));
        var csewer = BgdaExecutable.LevelRowsNameWarnings("csewer1").Single();
        Assert.That(csewer.Kind, Is.EqualTo(LevelRowsWarningKind.DiscLevel));
        Assert.That(csewer.Text, Does.Contain("sewer1"));
        var xmine = BgdaExecutable.LevelRowsNameWarnings("xmine1x").Single();
        Assert.That(xmine.Kind, Is.EqualTo(LevelRowsWarningKind.StockLookup));
        Assert.That(xmine.Text, Does.Contain("mine1"));
        Assert.That(BgdaExecutable.LevelRowsNameWarnings("dwarfhse"), Is.Empty);
        Assert.That(BgdaExecutable.LevelRowsNameWarnings("dwf"), Is.Empty);

        // a disc level that is no row's name, and one that is
        foreach (var (level, row) in DiscLevels)
        {
            var w = BgdaExecutable.LevelRowsNameWarnings(level);
            Assert.That(w.Count, Is.EqualTo(1), level);
            var isRow = BgdaExecutable.LevelRowsStockRowNamed(level) != null;
            Assert.That(w[0].Kind, Is.EqualTo(isRow ? LevelRowsWarningKind.StockRowName : LevelRowsWarningKind.DiscLevel), level);
        }

        // they warn and write: they are not refusals
        var exe = Stock();
        Assert.That(exe.LevelRowsProblem(new List<LevelRowSetting> { Use("town", "tavern") }), Is.Null);
        exe.SetLevelRows(new List<LevelRowSetting> { Use("town", "tavern") });
        Assert.That(exe.GetLevelRowSettings().Single().Name, Is.EqualTo("town"));
    }

    // ─────────────────────────────── refusals ───────────────────────────────

    private void AssertRefuses(BgdaExecutable exe, byte[] before, IReadOnlyList<LevelRowSetting> settings, string text, string why, bool aboutSettings)
    {
        Assert.That(exe.LevelRowsProblem(settings), Does.Contain(text), why);
        if (aboutSettings) Assert.That(() => exe.SetLevelRows(settings), Throws.ArgumentException, why);
        else Assert.That(() => exe.SetLevelRows(settings), Throws.InvalidOperationException, why);
        var (_, after) = SaveAndReopen(exe, "refused");
        Assert.That(after, Is.EqualTo(before), why + ": nothing written");
    }

    [Test]
    public void ItRefusesSettingsItCantWrite()
    {
        var cases = new (string Why, List<LevelRowSetting> Levels, string Text)[]
        {
            ("F7 9-character name", new() { Own("dwarfhse1", "default", 0x00100020) }, "1 to 8 characters"),
            ("F8 upper-case name", new() { Own("Dwarfhse", "default", 0x00100020) }, "1 to 8 characters"),
            ("F9 duplicate name", new() { Own("dwarfhse", "default", 0x00100020), Use("dwarfhse", "town") }, "appears twice"),
            ("F10 unknown base", new() { Own("dwarfhse", "nosuchrow", 0x00100020) }, "no stock row"),
            ("F11 unknown use", new() { Use("abc", "nosuchrow") }, "no stock row"),
            ("F14 empty name", new() { Own("", "default", 0x00100020) }, "1 to 8 characters"),
            ("F15 both use and base", new() { new LevelRowSetting("abc", "town", "default", 1) }, "not both"),
            ("neither use nor base", new() { new LevelRowSetting("abc", null, null, 0) }, "not both and not neither"),
            ("F19 name with a trailing newline", new() { Own("abc\n", "default", 0x00100020) }, "1 to 8 characters"),
            ("a name with a hyphen", new() { Own("dwarf-hs", "default", 0x00100020) }, "1 to 8 characters"),
            ("a name with a space", new() { Own("dwarf hs", "default", 0x00100020) }, "1 to 8 characters"),
            ("a name with an accent", new() { Own("café", "default", 0x00100020) }, "1 to 8 characters"),
            ("F12 seven different own rows", Enumerable.Range(0, 7).Select(k => Own($"lv{k}", "default", 0x00100000u + (uint)k)).ToList(),
                "7 different rows"),
            ("F16 seven levels (the list would not fit)", Enumerable.Range(0, 7).Select(k => Use($"l{k}", "town")).ToList(), "88 bytes")
        };
        foreach (var (why, levels, text) in cases)
        {
            var exe = Stock();
            AssertRefuses(exe, _stockBytes, levels, text, why, aboutSettings: true);
            // and the same on a file with the patch already in: it stays as it was
            var withIt = Stock();
            withIt.SetLevelRows(Delivered());
            var (reopened, before) = SaveAndReopen(withIt, "refuse-in-" + Md5(Encoding.ASCII.GetBytes(why)));
            AssertRefuses(reopened, before, levels, text, why + " (patch in)", aboutSettings: true);
            Assert.That(reopened.GetLevelRowSettings(), Is.EqualTo(Delivered()), why + ": still the same settings");
        }

        // the most that is allowed: flags 0xFFFFFFFF, eight characters, six rows, six levels
        var ok = Stock();
        ok.SetLevelRows(new List<LevelRowSetting> { Own("12345678", "default", 0xFFFFFFFFu) });
        Assert.That(ok.GetLevelRowSettings().Single().Flags, Is.EqualTo(0xFFFFFFFFu));
        Assert.That(BgdaExecutable.LevelRowsNameProblem("a"), Is.Null);
        Assert.That(BgdaExecutable.LevelRowsNameProblem("a_1"), Is.Null);
        Assert.That(BgdaExecutable.LevelRowsNameProblem(null), Is.Not.Null);
    }

    [Test]
    public void ItRefusesAFileThatIsNotTheGames()
    {
        var good = Delivered();
        var full = Full();
        var cases = new (string Why, byte[] Bytes, List<LevelRowSetting> Levels, string Text)[]
        {
            ("F1 the hook word is already something else", WithWords((HookAt, 0x10000004)), good, "neither the game's own word nor"),
            ("F2 0x001828D4 changed", WithWords((0x001828D4, 0x2453B2D9)), good, "0x001828D4"),
            ("F3 list stretch (64) holds other bytes", Changed(_stockBytes, (0x2084E4, 0x5A)), good, "0x002084E0"),
            ("F4 row stretch (56) holds other bytes", Changed(_stockBytes, (0x207EE8, 0x5A)), good, "0x00207EE0"),
            ("F5 code stretch (36) holds other bytes", Changed(_stockBytes, (0x1D49E4, 0x5A)), good, "0x001D49E0"),
            ("F6 a table byte changed", Changed(_stockBytes, (Table + 5 * RowSize + 0x10, 0x5A)), good, "2,576 bytes"),
            ("F6b a table row's flags changed", Changed(_stockBytes, (Table + 3 * RowSize + 0x34, 0x01)), good, "2,576 bytes"),
            ("F6c a row's name pointer changed", Changed(_stockBytes, (Table, 1)), good, "2,576 bytes"),
            ("stretch 56 holds other bytes, three rows", Changed(_stockBytes, (0x207EE8, 0x5A)), full, "0x00207EE0"),
            ("stretch 17 (the list's) holds other bytes", Changed(_stockBytes, (0x138A94, 0x5A)), full, "0x00138A90")
        };
        foreach (var (why, bytes, levels, text) in cases)
        {
            var exe = FromBytes(bytes, "refuse-" + Md5(Encoding.ASCII.GetBytes(why)));
            AssertRefuses(exe, bytes, levels, text, why, aboutSettings: false);
            // a file whose loader, table, code stretch or list stretch isn't the game's can't take any settings (levelrows.py refuses
            // when a stretch it would use holds other bytes, and the list goes in 64 first); one whose row or name stretch is taken can take
            // the levels that don't need it
            var wholeFile = text is "neither the game's own word nor" or "0x001828D4" or "2,576 bytes" or "0x001D49E0" or "0x002084E0";
            if (wholeFile) Assert.That(exe.LevelRowsCantGoIn(), Is.Not.Null, why);
            else Assert.That(exe.LevelRowsCantGoIn(), Is.Null, why);
        }

        // a stretch the levels don't reach is not looked at: six 8-character names go round the rows and the list's stretch, so stretch 1
        // (the last the names may use) holding other bytes changes nothing (levelrows.py writes the file below)
        var oneTaken = FromBytes(Changed(_stockBytes, (0x103208, 0x5A)), "stretch-1");
        Assert.That(oneTaken.LevelRowsProblem(SixNames()), Is.Null);
        oneTaken.SetLevelRows(SixNames());
        Assert.That(Md5(SaveAndReopen(oneTaken, "stretch-1-saved").Bytes), Is.EqualTo("d43ae3464ebab1b9fdf797735ced9882"));
        Assert.That(oneTaken.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));

        // the ones that make the state Unrecognized say so, and take nothing out
        foreach (var bytes in new[] { WithWords((HookAt, 0x10000004)), WithWords((0x001828D4, 0x2453B2D9)), Changed(_stockBytes, (Table + 5 * RowSize + 0x10, 0x5A)) })
        {
            var exe = FromBytes(bytes, "unrecognized-" + Md5(bytes));
            Assert.That(exe.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.Unrecognized), detail);
            Assert.That(() => exe.RemoveLevelRows(), Throws.InvalidOperationException);
            Assert.That(() => exe.GetLevelRows(), Throws.InvalidOperationException);
            Assert.That(exe.LevelRowsStretches(), Is.Empty);
            Assert.That(exe.GetLevelRowsRoom(), Is.Null);
        }
    }

    [Test]
    public void AFileWithItsPatchChangedIsUnrecognizedAndLeftAlone()
    {
        var withIt = Stock();
        withIt.SetLevelRows(Delivered());
        var (_, good) = SaveAndReopen(withIt, "damage-base");
        Assert.That(withIt.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));

        var damage = new (string Why, byte[] Bytes)[]
        {
            ("F18 the hook's code no longer matches the template", Changed(good, (Code + 8, 0x01))),
            ("the hook jumps somewhere else", Changed(good, (HookAt, 0x01))),
            ("the code's first word isn't a lui", Changed(good, (Code + 3, 0x01))),
            ("a byte of the own row changed", Changed(good, (0x207EF8 + 0x10, 0x5A))),
            ("a byte of the list changed", Changed(good, (0x2084E0 + 5, 0x01))),
            ("the list's N changed", Changed(good, (0x2084E0 + 8, 0x01))),
            ("the name changed to something longer than its space", Changed(good, (0x207EE0 + 8, 0x41))),
            ("a byte in the unused part of a used stretch", Changed(good, (0x2084F4, 0x5A))),
            ("a byte in the unused part of the code's stretch", Changed(good, (0x1D4A2C, 0x5A))),
            ("a padding byte after the name", Changed(good, (0x207EE0 + 10, 0x5A))),
            ("a padding byte after the list's end word", Changed(good, (0x2084E0 + 14, 0x5A)))
        };
        foreach (var (why, bytes) in damage)
        {
            var exe = FromBytes(bytes, "damaged-" + Md5(Encoding.ASCII.GetBytes(why)));
            Assert.That(exe.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.Unrecognized), why + ": " + detail);
            Assert.That(exe.HasLevelRows, Is.False, why);
            Assert.That(() => exe.RemoveLevelRows(), Throws.InvalidOperationException, why);
            Assert.That(() => exe.SetLevelRows(Tavern()), Throws.InvalidOperationException, why);
            Assert.That(SaveAndReopen(exe, "damaged-saved").Bytes, Is.EqualTo(bytes), why + ": nothing written");
        }

        // a changed flag in the own row is a different flags setting, which is what the row says it is
        var flags = FromBytes(Changed(good, (0x207EF8 + 0x34, 0x01)), "flags-changed");
        Assert.That(flags.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
        Assert.That(flags.GetLevelRowSettings(), Is.EqualTo(new[] { Own("dwarfhse", "default", 0x00100021) }));
        // and so is a changed letter of the name (the same length, so the same layout)
        var renamed = FromBytes(Changed(good, (0x207EE0, 0x01)), "renamed");
        Assert.That(renamed.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
        Assert.That(renamed.GetLevelRowSettings().Single().Name, Is.EqualTo("ewarfhse"));

        // an F17: taking it out when the hook word is neither the game's nor the patch's
        var f17 = FromBytes(Changed(good, (HookAt, 0x01)), "f17");
        Assert.That(() => f17.RemoveLevelRows(), Throws.InvalidOperationException);
    }

    // ─────────────────────────────── test builds' tripwires ───────────────────────────────

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        var tripwires = StockWithTripwires();
        Assert.That(Md5(tripwires), Is.EqualTo(TripwiresMd5), "pool3.py's and pool4.py's tripwires on the stock file");
        var exe0 = FromBytes(tripwires, "tripwires");
        Assert.That(exe0.GetLevelRowsState(), Is.EqualTo(LevelRowsState.Off));
        Assert.That(exe0.LevelRowsCantGoIn(), Is.Null);
        var room0 = exe0.GetLevelRowsRoom()!;
        Assert.That((room0.FreeBytes, room0.TotalBytes, room0.FreeRowSlots), Is.EqualTo((960, 960, 6)));

        foreach (var (name, settings, _, inMd5, outMd5) in Cases())
        {
            var exe = FromBytes(tripwires, "tripwires-" + Md5(Encoding.ASCII.GetBytes(name)));
            exe.SetLevelRows(settings);
            var (saved, bytes) = SaveAndReopen(exe, "tripwires-in-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(Md5(bytes), Is.EqualTo(inMd5), name + ": levelrows.py on the tripwire file");
            Assert.That(saved.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.On), detail);
            Assert.That(saved.GetLevelRowSettings(), Is.EqualTo(settings), name);
            var used = saved.LevelRowsStretches();
            foreach (var p in LevelRowsPatch.Pool.Where(p => !used.Contains(p.Start)))
                Assert.That(saved.Pool3StretchHolds(p.Start), Is.EqualTo(Pool3Holds.Tripwire), $"{name}: 0x{p.Start:X8} keeps its tripwires");
            Assert.That(Differences(bytes, tripwires).All(InLevelRows), Is.True, name + ": only the hook and the stretches changed");

            // out: the stretches the patch held have the game's bytes (levelrows.py's remove), every other tripwire stays
            saved.RemoveLevelRows();
            var (outAgain, outBytes) = SaveAndReopen(saved, "tripwires-out-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(Md5(outBytes), Is.EqualTo(outMd5), name + ": levelrows.py's remove on its file");
            Assert.That(outAgain.GetLevelRowsState(), Is.EqualTo(LevelRowsState.Off));
            foreach (var s in used) Assert.That(outAgain.Pool3StretchHolds(s), Is.EqualTo(Pool3Holds.Game), $"{name}: 0x{s:X8} has the game's code back");
            Assert.That(Differences(outBytes, tripwires).All(i => i == HookAt - FileOffset + 0 || i == HookAt - FileOffset + 1 ||
                                                                   i == HookAt - FileOffset + 2 || i == HookAt - FileOffset + 3 ||
                                                                   used.Any(s => i >= s - FileOffset && i < s - FileOffset + Pool3.Stretches.Single(q => q.Start == s).End - s)),
                Is.True, name + ": everything else as the tripwire file, apart from the hook word's game value");
            Assert.That(Word(outBytes, HookAt), Is.EqualTo(0x10000003u));
        }
    }

    // ─────────────────────────────── with the other patches ───────────────────────────────

    private static ShopExtrasSettings Shops()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = false };
        s.Random[ShopStock.Bartley] = new(10, 10, 5);
        return s;
    }

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    private static string States(BgdaExecutable exe) =>
        $"3P {exe.GetThreePlayerState()} feats {exe.GetBorrowedSpellsState()} ai {exe.GetEnemyAi()} mini {exe.GetMiniBeholdersState()} " +
        $"cats {exe.GetFriendlyCatsState(out _)} wich {exe.GetWisdomCharismaState(out _)} who {exe.GetWhoMayUseState(out _)} " +
        $"itemprop {exe.GetItemPropFixState()} corrosive {exe.GetCorrosiveState()} spiders {exe.GetSpidersState()} " +
        $"champions {exe.GetChampionsState()} shadows {exe.GetShadowsState()} wyrmlings {exe.GetWyrmlingsState()} " +
        $"shops {exe.GetShopExtrasState()} models {exe.GetModelTableState()}";

    private static void AllTheOthers(BgdaExecutable exe)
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
        exe.SetSpiders(true);
        exe.SetChampions(true);
        exe.SetWyrmlings(true);
        exe.SetShadows(true);
        exe.SetShopExtras(Shops());
    }

    [Test]
    public void EveryOtherPatchLeavesItAndItLeavesThem()
    {
        // the others first, then the level settings
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.Off), "no other patch touches its hook: " + detail);
        Assert.That(others.LevelRowsCantGoIn(), Is.Null);
        foreach (var p in LevelRowsPatch.Pool) Assert.That(others.Pool3StretchHolds(p.Start), Is.EqualTo(Pool3Holds.Game), $"no other patch writes in 0x{p.Start:X8}");
        var states = States(others);
        foreach (var (name, settings, _, _, _) in Cases())
        {
            var exe = FromBytes(othersBytes, "o-" + Md5(Encoding.ASCII.GetBytes(name)));
            exe.SetLevelRows(settings);
            var (last, lastBytes) = SaveAndReopen(exe, "o-rows-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(last.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On), name);
            Assert.That(States(last), Is.EqualTo(states), name + ": the other patches are as they were");
            Assert.That(Differences(lastBytes, othersBytes).All(InLevelRows), Is.True, name + ": only the hook and its stretches differ");

            // the level settings first, then the others: the same file
            var second = Stock();
            second.SetLevelRows(settings);
            AllTheOthers(second);
            var (rowsFirst, rowsFirstBytes) = SaveAndReopen(second, "rows-o-" + Md5(Encoding.ASCII.GetBytes(name)));
            Assert.That(rowsFirst.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On), name);
            Assert.That(rowsFirstBytes, Is.EqualTo(lastBytes), name + ": either order, one file");
            Assert.That(rowsFirst.GetLevelRowSettings(), Is.EqualTo(settings));

            // out leaves the others' file
            last.RemoveLevelRows();
            Assert.That(SaveAndReopen(last, "o-out-" + Md5(Encoding.ASCII.GetBytes(name))).Bytes, Is.EqualTo(othersBytes), name + ": out leaves the others' bytes");
        }

        // the feats out and in again, three players off and on again and a model added keep it
        var kept = Stock();
        AllTheOthers(kept);
        kept.SetLevelRows(Full());
        kept.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>(), 0);
        Assert.That(kept.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
        kept.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        kept.DisableThreePlayers();
        kept.EnableThreePlayers();
        Assert.That(kept.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
        kept.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(kept.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
        Assert.That(kept.GetLevelRowSettings(), Is.EqualTo(Full()));
    }

    [Test]
    public void EachNeighbourInEitherOrder()
    {
        var setters = new (string Name, Action<BgdaExecutable> Set, Func<BgdaExecutable, bool> On)[]
        {
            ("spiders", e => e.SetSpiders(true), e => e.GetSpidersState() == SpidersState.On),
            ("champions", e => e.SetChampions(true), e => e.GetChampionsState() == ChampionsState.On),
            ("wyrmlings", e => e.SetWyrmlings(true), e => e.GetWyrmlingsState() == WyrmlingsState.On),
            ("shadows", e => e.SetShadows(true), e => e.GetShadowsState() == ShadowsState.On),
            ("shop items", e => e.SetShopExtras(Shops()), e => e.GetShopExtrasState() == ShopExtrasState.On)
        };
        foreach (var (name, set, on) in setters)
        {
            var alone = Stock();
            set(alone);
            var (_, aloneBytes) = SaveAndReopen(alone, "n-alone-" + name);

            var neighbourFirst = FromBytes(aloneBytes, "n-first-" + name);
            neighbourFirst.SetLevelRows(Full());
            var (a, aBytes) = SaveAndReopen(neighbourFirst, "n-a-" + name);

            var rowsFirst = Stock();
            rowsFirst.SetLevelRows(Full());
            set(rowsFirst);
            var (b, bBytes) = SaveAndReopen(rowsFirst, "n-b-" + name);

            Assert.That(bBytes, Is.EqualTo(aBytes), name + ": either order, one file");
            foreach (var exe in new[] { a, b })
            {
                Assert.That(on(exe), Is.True, name);
                Assert.That(exe.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On), name);
                Assert.That(exe.GetLevelRowSettings(), Is.EqualTo(Full()), name);
            }

            // each out leaves the other
            a.RemoveLevelRows();
            Assert.That(SaveAndReopen(a, "n-out-" + name).Bytes, Is.EqualTo(aloneBytes), name + ": level settings out leaves the neighbour's file");
            Assert.That(Differences(aBytes, aloneBytes).All(InLevelRows), Is.True, name);
        }

        // the three pool 3 patches together, in the six orders, then the level settings: one file each way round
        var three = new Action<BgdaExecutable>[] { e => e.SetSpiders(true), e => e.SetChampions(true), e => e.SetWyrmlings(true) };
        byte[]? file = null;
        foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } })
        {
            var exe = Stock();
            foreach (var i in order) three[i](exe);
            exe.SetLevelRows(SixOwn());
            var (saved, bytes) = SaveAndReopen(exe, "six-" + string.Join("", order));
            file ??= bytes;
            Assert.That(bytes, Is.EqualTo(file), string.Join(", ", order));
            Assert.That(saved.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
            Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.On));
            Assert.That(saved.GetChampionsState(), Is.EqualTo(ChampionsState.On));
            Assert.That(saved.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        }

        var rowsFirstAll = Stock();
        rowsFirstAll.SetLevelRows(SixOwn());
        foreach (var s in three) s(rowsFirstAll);
        Assert.That(SaveAndReopen(rowsFirstAll, "six-rows-first").Bytes, Is.EqualTo(file));
    }

    [Test]
    public void LevelSettingsDoNotDependOnWhatAStretchHeldWhenTheyWereWritten()
    {
        // review M1's question for the level settings. The placement is a fixed rule (it doesn't skip a stretch that holds something
        // else: it refuses), so a stretch the patch uses can't have held something else when it was written, and a stretch it doesn't
        // use doesn't matter to reading.
        foreach (var start in new[] { 0x002084E0, 0x00207EE0 })
        {
            var exe = FromBytes(Changed(_stockBytes, (start + 1, 0x5A)), "held-" + start);
            Assert.Throws<InvalidOperationException>(() => exe.SetLevelRows(Delivered()));
            Assert.That(SaveAndReopen(exe, "held-same-" + start).Bytes, Is.EqualTo(Changed(_stockBytes, (start + 1, 0x5A))));
        }

        // a stretch it doesn't use (stretch 1) held when written and free afterwards
        var held = FromBytes(Changed(_stockBytes, (0x103208, 0x5A)), "held-1");
        held.SetLevelRows(Delivered());
        var (_, written) = SaveAndReopen(held, "held-1-saved");
        var freed = (byte[])written.Clone();
        Array.Copy(_stockBytes, 0x00103204 - FileOffset, freed, 0x00103204 - FileOffset, 52);
        var reopened = FromBytes(freed, "held-1-freed");
        Assert.That(reopened.GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.On), detail);
        Assert.That(reopened.GetLevelRowSettings(), Is.EqualTo(Delivered()));
        reopened.RemoveLevelRows();
        Assert.That(SaveAndReopen(reopened, "held-1-out").Bytes, Is.EqualTo(_stockBytes));
    }

    // ─────────────────────────────── an area level of its own ───────────────────────────────

    /// <summary>The house and the docks, as played on 24 December 2026.</summary>
    private static List<LevelRowSetting> Docks() => new()
    {
        LevelRowSetting.OwnRow("dwarfhse", "default", 0x00100020), LevelRowSetting.OwnRow("docks1", "default", 0x00080000, 6)
    };

    [Test]
    public void AnAreaLevelIsLevelrowsPys()
    {
        // levelrows.py rows2 on the stock file and on the tripwire file
        var halves = new List<LevelRowSetting>
        {
            LevelRowSetting.OwnRow("a", "thieves1", 0x00080000, 7.5f), LevelRowSetting.OwnRow("b", "default", 0x00200000, 30), LevelRowSetting.OwnRow("c", "sewer1", 0x00080000, 1)
        };
        foreach (var (name, levels, md5) in new[] { ("docks", Docks(), "c6954c7f8642995837bb505e2b65ca96"), ("halves", halves, "03d2774fab9fa6c59e7ceab32ff6c3c9") })
        {
            var exe = Stock();
            exe.SetLevelRows(levels);
            var (saved, bytes) = SaveAndReopen(exe, "level-" + name);
            Assert.That(Md5(bytes), Is.EqualTo(md5), name);
            Assert.That(saved.GetLevelRows().Select(e => e.Level), Is.EqualTo(levels.Select(l => l.Level ?? 1)), name);
            foreach (var e in saved.GetLevelRows())
                Assert.That(BitConverter.ToSingle(bytes, e.RowAt + 4 - FileOffset), Is.EqualTo(e.Level), $"{name}: {e.Name}'s row");
            saved.SetLevelRows(saved.GetLevelRowSettings());
            Assert.That(SaveAndReopen(saved, "level-again").Bytes, Is.EqualTo(bytes), name + ": what is read writes the same");
            saved.RemoveLevelRows();
            Assert.That(SaveAndReopen(saved, "level-out").Bytes, Is.EqualTo(_stockBytes), name);
        }

        // sewer1's row differs from tutor's in its level alone besides bytes that differ too, so "c" is still sewer1's; a level that is the base's own is no change
        var back = Stock();
        back.SetLevelRows(Docks());
        Assert.That(back.GetLevelRowSettings(), Is.EqualTo(Docks()));
        Assert.That(back.GetLevelRows().Select(e => (e.Base, e.OwnLevel)), Is.EqualTo(new (string?, bool)[] { ("default", false), ("default", true) }));
        back.SetLevelRows(new List<LevelRowSetting> { LevelRowSetting.OwnRow("x", "default", 0x00080000, 1) });
        Assert.That(back.GetLevelRowSettings().Single(), Is.EqualTo(LevelRowSetting.OwnRow("x", "default", 0x00080000)));
        // two levels that differ in their area level alone have a row each
        back.SetLevelRows(new List<LevelRowSetting> { LevelRowSetting.OwnRow("x", "default", 0x00080000, 2), LevelRowSetting.OwnRow("y", "default", 0x00080000, 3), LevelRowSetting.OwnRow("z", "default", 0x00080000, 2) });
        Assert.That(back.GetLevelRows().Select(e => e.RowAt).Distinct().Count(), Is.EqualTo(2));
        Assert.That(back.GetLevelRows().Select(e => e.Level), Is.EqualTo(new[] { 2f, 3f, 2f }));
    }

    [Test]
    public void TheGamesAreaLevels()
    {
        var levels = BgdaExecutable.LevelRowsStockTable.ToDictionary(r => r.Name, r => r.Level);
        Assert.That(new[] { "cellar", "sewer1", "sewer2", "crypt1", "crypt2", "thieves1", "thieves2", "thieves3", "mine1", "burnfrst", "icecave3", "swamp1", "towert", "default" }
            .Select(n => levels[n]), Is.EqualTo(new[] { 1f, 2, 3, 4, 5, 6, 7, 8, 7, 10, 13, 2, 15, 1 }));
        foreach (var r in BgdaExecutable.LevelRowsStockTable)
            Assert.That(BitConverter.ToSingle(_stockBytes, Table + RowSize * r.Index + 4 - FileOffset), Is.EqualTo(r.Level), r.Name);
    }

    [Test]
    public void ItRefusesAreaLevelsOutOfRange()
    {
        foreach (var level in new[] { 0f, 0.5f, 30.5f, -1f, float.NaN, float.PositiveInfinity })
        {
            var exe = Stock();
            var bad = new List<LevelRowSetting> { LevelRowSetting.OwnRow("x", "default", 0x00080000, level) };
            Assert.That(exe.LevelRowsProblem(bad), Does.Contain("from 1 to 30"), level.ToString());
            Assert.Throws<ArgumentException>(() => exe.SetLevelRows(bad));
        }

        Assert.That(Stock().LevelRowsProblem(new[] { LevelRowSetting.UsingRow("x", "crypt1") with { Level = 6 } }), Does.Contain("as it is"));

        // one in a file is not what WorldExplorer writes
        var docks = Stock();
        docks.SetLevelRows(Docks());
        var (_, bytes) = SaveAndReopen(docks, "level-range");
        BitConverter.GetBytes(99f).CopyTo(bytes, docks.GetLevelRows()[1].RowAt + 4 - FileOffset);
        var path = Path.Combine(_workDir, "level-99");
        File.WriteAllBytes(path, bytes);
        Assert.That(BgdaExecutable.Open(path).GetLevelRowsState(out var detail), Is.EqualTo(LevelRowsState.Unrecognized));
        Assert.That(detail, Does.Contain("from 1 to 30"));
    }

    [Test]
    public void ThePatchNotesNameTheAreaLevel()
    {
        var with = Stock();
        with.SetLevelRows(Docks());
        var lines = BgdaPatchNotes.Compare(Stock(), with).Changes.Single(c => c.Title == BgdaExecutable.LevelRowsName).Lines;
        Assert.That(lines, Is.EqualTo(new[] { "dwarfhse: its own row, from default, flags 0x00100020", "docks1: its own row, from default, flags 0x00080000, area level 6" }));
    }

    [Test]
    public void ThePatchNotesListIt()
    {
        var stock = Stock();
        var with = Stock();
        with.SetLevelRows(Full());
        var (saved, _) = SaveAndReopen(with, "notes");
        var notes = BgdaPatchNotes.Compare(stock, saved);
        var feature = notes.Features.Single(f => f.Name == BgdaExecutable.LevelRowsName);
        Assert.That(feature.Changed && !feature.OnBefore && feature.OnAfter, Is.True, $"{feature.Before} -> {feature.After}");
        var section = notes.Changes.Single(c => c.Title == BgdaExecutable.LevelRowsName);
        Assert.That(section.Lines.Count, Is.EqualTo(6));
        Assert.That(section.Lines.Any(l => l.StartsWith("a: uses the row of tavern")), Is.True);
        Assert.That(section.Lines.Any(l => l.StartsWith("campfire: its own row, from minecamp, flags 0x00080424")), Is.True);
        Assert.That(notes.Features.Any(f => f.Name == BgdaExecutable.ActListsName && f.Changed), Is.False);

        // and out again
        var back = BgdaPatchNotes.Compare(saved, stock);
        Assert.That(back.Changes.Single(c => c.Title == BgdaExecutable.LevelRowsName).Lines.All(l => l.EndsWith("(taken out)")), Is.True);
    }
}
