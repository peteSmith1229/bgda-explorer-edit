using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Saved state for new levels (BgdaExecutable.ActLists.cs) on the stock PAL executable in Test_files (skipped when it is not
/// present): what WorldExplorer writes is actlists.py's (version acts2; its files are acts1's when Acts 1 and 2 aren't changed), the addresses are the ones worked out by hand in
/// actlists' expected_layout.json, taking it out gives the game's bytes back, the settings read back, every refusal leaves the
/// file as it was, a test build's tripwires count as free, and it works with the level settings and every other patch in
/// either order.
/// </summary>
[TestFixture]
public class BgdaActListsTests
{
    // The MD5s below were made by running actlists.py (acts1) with the settings of each case on the files named in each case's
    // comment: "python3 -B actlists.py install <file> <out> <settings.json>" and "... remove <file> <out>" (the oracle folder's
    // tool, run on the stock executable, MD5 34874fe1aaed80fe52ad3911a7f304aa), then md5sum of the output. The tripwire file is
    // pool3.py's tripwire for every one of its stretches and pool4.py's for every one of its stretches, written over the stock
    // file (MD5 37eb316d2d0d8648f7562f89f56ff1c6). The files with the level settings as well are levelrows.py's (rows1) and
    // actlists.py's, run one after the other in each order (they give one file).

    private const string StockMd5 = "34874fe1aaed80fe52ad3911a7f304aa";
    private const string TripwiresMd5 = "37eb316d2d0d8648f7562f89f56ff1c6";

    private const int FileOffset = 0xFF000;
    private const int Counts = 0x002B0168, Pointers = 0x002B0178, NameWord1 = 0x001FEE50, NameWord2 = 0x001FEE54;
    private const int Cap = 202112;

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaActListsTests-" + Guid.NewGuid().ToString("N"));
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

    private static string Tag(string s) => Md5(Encoding.UTF8.GetBytes(s));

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

    /// <summary>The stock file with the stretch at <paramref name="start"/> (pool 4) holding bytes that are neither the game's nor a tripwire.</summary>
    private byte[] WithStretchTaken(byte[] bytes, int start)
    {
        var c = (byte[])bytes.Clone();
        var size = Pool4.Stretches.Single(s => s.Start == start).End - start;
        for (var i = 0; i < size; i++) c[start - FileOffset + i] = (byte)((i * 7 + 3) & 0xFF);
        return c;
    }

    /// <summary>True when byte <paramref name="i"/> is one of the patch's words (counts, pointers, the area-name words) or lies in
    /// one of the three stretches it may use.</summary>
    private static bool InActLists(int i) =>
        (i >= Counts - FileOffset && i < Counts + 16 - FileOffset) || (i >= Pointers - FileOffset && i < Pointers + 16 - FileOffset) ||
        (i >= NameWord1 - FileOffset && i < NameWord2 + 4 - FileOffset) ||
        ActListsPatch.Candidates.Any(c => i >= Pool4.Stretches[c].Start - FileOffset && i < Pool4.Stretches[c].End - FileOffset);

    // ─────────────────────────────── the settings used ───────────────────────────────

    private static ActListLevel L(int act, string name, int block) => new(act, name, block);

    private static ActListsSettings S(bool key, params ActListLevel[] levels) => new(key, levels);

    /// <summary>The oracle folder's settings.json: shells1 in Act 3 at 6,656 (the most Act 3 has room for), the name option off.</summary>
    private static ActListsSettings Delivered() => S(false, L(3, "shells1", 6656));

    /// <summary>test_settings_full.json.</summary>
    private static ActListsSettings Full() =>
        S(true, L(3, "shells1", 2176), L(4, "q", 2176), L(4, "zz", 4224), L(4, "new", 8192));

    private static ActListsSettings FallbackOnly() => S(true);

    private static ActListsSettings Shells2176On() => S(true, L(3, "shells1", 2176));

    private static ActListsSettings Act4Three() => S(false, L(4, "a1", 2176), L(4, "a2", 8192), L(4, "a3", 40960));

    private static ActListsSettings Act3Two() => S(false, L(3, "big", 4480), L(3, "two", 2176));

    private static ActListsSettings ThreeChars() => S(true, L(3, "ab", 2176), L(4, "cde", 2304), L(4, "f", 4096));

    /// <summary>Each case: its settings; actlists.py's file on the stock executable; on the tripwire file; and the tripwire file
    /// with the patch taken out again.</summary>
    private static (string Name, ActListsSettings Settings, string StockMd5, string TripwiresInMd5, string TripwiresOutMd5)[] Cases() =>
        new[]
        {
            // settings.json: also the oracle's SLES_506.72_acts1 (the delivered build's act lists on the stock file)
            ("settings.json", Delivered(), "d3da3e14a11485510b418ec8f7c1c898", "1a7c54413e833d55cfe560c584cc0e2e", "3ab3af7c6653c0bfd0618115472eec92"),
            ("test_settings_full.json", Full(), "22b53c3ddc48d4056574d586a49f67e4", "0329d6f1b07b53c82396f0c6ea4e4841", "39614fc71234862c9846b6117c7070d1"),
            ("the name option alone", FallbackOnly(), "dd57a5c18f1c9cf7bc23bfa240481bbf", "d2470e6e3a9ae44180aa0dfc25b00f16", TripwiresMd5),
            ("shells1 in Act 3 at 2,176, the option on", Shells2176On(), "ddf0384b0b6bcd6fd8f52ac3aad380af", "6e782da7bebcba01a88c29af7f1f0f93", "3ab3af7c6653c0bfd0618115472eec92"),
            ("three levels in Act 4 up to the largest block", Act4Three(), "3ee7c4cd9f9cf223e24fa86112e0d647", "388bdb895f95643f26a82d97d6525386", "3ab3af7c6653c0bfd0618115472eec92"),
            ("two levels in Act 3 filling the cap", Act3Two(), "f40c2c073936a00ce287d069799131f5", "02189dae360000bb50385622b95156e7", "3ab3af7c6653c0bfd0618115472eec92"),
            ("names of 2, 3 and 1 characters", ThreeChars(), "329913a5ea60ef181b7fc51d0fea151a", "0b8acf361a88d30616b150bfab0fceda", "39614fc71234862c9846b6117c7070d1")
        };

    /// <summary>The game's four act lists: each level's name and the block the boot pass makes of its stored word (written out from
    /// the stock file by hand).</summary>
    private static readonly (string Name, int Block)[][] StockActs =
    {
        new[]
        {
            ("town", 11136), ("tavern", 6656), ("cellar1", 33664), ("sewer1", 28544), ("sewer2", 22144), ("crypt1", 26112), ("crypt2", 19456),
            ("thieves1", 16128), ("thieves2", 17152), ("thieves3", 12800), ("bthrone", 8320)
        },
        new[]
        {
            ("windwalk", 9600), ("minecamp", 8704), ("burneye1", 18816), ("burneye2", 12800), ("burneye3", 10624), ("burneye4", 15744),
            ("sigtower", 6272), ("smlcave1", 3456), ("smlcave2", 3712), ("smlcave3", 4608), ("smlcave4", 3200), ("mine1", 21632),
            ("mine2", 21248), ("mine3", 15104), ("snowpeak", 2560), ("burnfrst", 27520), ("icecave1", 4480), ("icecave2", 8064),
            ("icecave3", 3968)
        },
        new[]
        {
            ("chapel", 13952), ("swamp1", 12800), ("swamp2", 38016), ("chelimb1", 30848), ("chekeep1", 17664), ("chekeep2", 23168),
            ("bog1", 22528), ("temple1", 18432), ("gauntlet", 18048)
        },
        new[]
        {
            ("towerb", 25728), ("tower1", 29312), ("tower2", 28032), ("tower3", 27136), ("tower4", 17920), ("towerh", 13824), ("towert", 7680)
        }
    };

    // ─────────────────────────────── the stock file ───────────────────────────────

    [Test]
    public void StockHasTheGamesLists()
    {
        var exe = Stock();
        Assert.That(Md5(_stockBytes), Is.EqualTo(StockMd5));
        Assert.That(exe.GetActListsState(out var detail), Is.EqualTo(ActListsState.Off), detail);
        Assert.That(exe.HasActLists, Is.False);
        Assert.That(exe.ActListsCantGoIn(), Is.Null);
        Assert.That(exe.GetActListsSettings(), Is.EqualTo(ActListsSettings.None));
        Assert.That(exe.GetActListsSettings().IsEmpty, Is.True);
        Assert.That(exe.ActListsStretches(), Is.Empty);
        Assert.That(exe.ActListsBytes, Is.EqualTo(0));
        Assert.That(new[] { 0, 4, 8, 12 }.Select(i => Word(_stockBytes, Counts + i)), Is.EqualTo(new uint[] { 11, 19, 9, 7 }));
        Assert.That(new[] { 0, 4, 8, 12 }.Select(i => Word(_stockBytes, Pointers + i)), Is.EqualTo(new uint[] { 0x2AFFF8, 0x2B0050, 0x2B00E8, 0x2B0130 }));
        Assert.That((Word(_stockBytes, NameWord1), Word(_stockBytes, NameWord2)), Is.EqualTo((0x3C020032u, 0x2442E288u)));
        foreach (var c in ActListsPatch.Candidates)
            Assert.That(exe.Pool4StretchHolds(Pool4.Stretches[c].Start), Is.EqualTo(Pool4Holds.Game), $"0x{Pool4.Stretches[c].Start:X8}");

        var acts = exe.GetActLists();
        Assert.That(acts.Count, Is.EqualTo(4));
        for (var k = 0; k < 4; k++)
        {
            var a = acts[k];
            Assert.That(a.Act, Is.EqualTo(k + 1));
            Assert.That(a.Entries.Select(e => (e.Name, e.Block)), Is.EqualTo(StockActs[k]), $"Act {k + 1}");
            Assert.That(a.Entries.All(e => !e.Added), Is.True);
            Assert.That(a.Count, Is.EqualTo(StockActs[k].Length));
            Assert.That(a.StockList, Is.True);
            Assert.That(a.StretchStart, Is.Null);
            Assert.That(a.Sum, Is.EqualTo(StockActs[k].Sum(e => (long)e.Block)));
            Assert.That(a.RoomUnderCap, Is.EqualTo(Cap - a.Sum));
            Assert.That(a.SlotsLeft, Is.EqualTo(20 - StockActs[k].Length));
            Assert.That(a.CountWordAt, Is.EqualTo(Counts + 4 * k));
            Assert.That(a.PointerWordAt, Is.EqualTo(Pointers + 4 * k));
            Assert.That(BgdaExecutable.ActListsStockNames(k + 1), Is.EqualTo(StockActs[k].Select(e => e.Name)));
        }

        Assert.That(acts.Select(a => a.Sum), Is.EqualTo(new long[] { 202112, 202112, 195456, 149632 }), "the largest is the cap: acts 1 and 2 are full");
        var budget = exe.ActListsBudget(Delivered())!;
        Assert.That(budget.Select(b => (b.Act, b.Levels, b.Sum, b.RoomUnderCap, b.SlotsLeft)), Is.EqualTo(new[]
        {
            (1, 11, 202112L, 0L, 9), (2, 19, 202112L, 0L, 1), (3, 10, 202112L, 0L, 10), (4, 7, 149632L, 52480L, 13)
        }));
    }

    [Test]
    public void ItsConstantsAreTheOraclesAndThePoolsOwn()
    {
        Assert.That(BgdaExecutable.ActListsVersion, Is.EqualTo("acts2"));
        Assert.That(BgdaExecutable.ActListsCap, Is.EqualTo(202112));
        Assert.That(BgdaExecutable.ActListsMaxLevels, Is.EqualTo(20));
        Assert.That(BgdaExecutable.ActListsMinBlock, Is.EqualTo(2176));
        Assert.That(BgdaExecutable.ActListsBlockStep, Is.EqualTo(128));
        Assert.That(ActListsPatch.Add, Is.EqualTo(2104));
        Assert.That(ActListsPatch.Counts, Is.EqualTo(Counts));
        Assert.That(ActListsPatch.Pointers, Is.EqualTo(Pointers));
        Assert.That(ActListsPatch.StockCounts, Is.EqualTo(new[] { 11, 19, 9, 7 }));
        Assert.That(ActListsPatch.StockPointers, Is.EqualTo(new[] { 0x2AFFF8, 0x2B0050, 0x2B00E8, 0x2B0130 }));
        Assert.That((ActListsPatch.NameWord1, ActListsPatch.NameWord2), Is.EqualTo((NameWord1, NameWord2)));
        Assert.That((ActListsPatch.StockNameWord1, ActListsPatch.StockNameWord2), Is.EqualTo((0x3C020032u, 0x2442E288u)));
        Assert.That((ActListsPatch.OwnNameWord1, ActListsPatch.OwnNameWord2), Is.EqualTo((0x0240102Du, 0u)));

        // pool4.py's stretches 19, 8 and 15, in that order, as the oracle's candidates
        Assert.That(ActListsPatch.Candidates, Is.EqualTo(new[] { 19, 8, 15 }));
        Assert.That(ActListsPatch.Candidates.Select(c => Pool4.Stretches[c].Start), Is.EqualTo(new[] { 0x00208020, 0x001966DC, 0x001E1098 }));
        Assert.That(ActListsPatch.Candidates.Select(c => Pool4.Stretches[c].End - Pool4.Stretches[c].Start), Is.EqualTo(new[] { 96, 92, 88 }));

        // the words and ranges the patch depends on (the oracle's, computed independently from the stock file)
        Assert.That(ActListsPatch.Words.Select(w => (w.Va, w.Word)), Is.EqualTo(new[]
        {
            (0x00325210, 0x00000450u), (0x001F4B04, 0x2406FF80u), (0x001F4B08, 0x8F82B2A0u), (0x001F4B18, 0x244203E8u), (0x001F4F74, 0x2A220014u)
        }));
        var hashes = new (int From, int To, string Sha)[]
        {
            (0x001F4F00, 0x001F5038, "ab62245dee19117d380b7bd9231eb7d01325bab6e4b81cab690f6dfa345afde4"),
            (0x001F5318, 0x001F5400, "70fffcf95a0851ab24c45e161d8b75aeb7beaae24c8018edfdbb7d5c46644d07"),
            (0x001FBF28, 0x001FBF40, "1b624d6dafe4328106b4466b94686faec24cffadc149a2ed75af326c8e8bcd88"),
            (0x001FF0B0, 0x001FF158, "a4645b77f669fa14ce4c26c0ef66ce882ec39ce0025740297c67d9e6e12fb2ab"),
            (0x001FF4E0, 0x001FF594, "e95e61ad8c255b10e489b3aa14d26ec358c0360911a17cbf1f9dd9fe74eaa108"),
            (0x002AFFF8, 0x002B0168, "fa723917cd35fa36f75499a23b16171fd8aa53b6ed519d8f3e71487c3740383a")
        };
        var fallback = new (int From, int To, string Sha)[]
        {
            (0x002B0188, 0x002B0234, "cc24a7af1b9f58e0f0d5ad3d93efad03de0cc9e61478e741eb1ee7270f6f5169"),
            (0x001FEE00, 0x001FEE70, "81d2924a7b922b21afd5ab684e42d11fced5da054db4a9c8c94649fad21564e9")
        };
        Assert.That(ActListsPatch.Hashed.Select(h => (h.From, h.To, h.Sha256)), Is.EqualTo(hashes));
        Assert.That(ActListsPatch.NameFallbackHashed.Select(h => (h.From, h.To, h.Sha256)), Is.EqualTo(fallback));
        foreach (var (from, to, sha) in hashes.Concat(fallback))
        {
            var got = Convert.ToHexString(SHA256.HashData(_stockBytes.AsSpan(from - FileOffset, to - from))).ToLowerInvariant();
            Assert.That(got, Is.EqualTo(sha), $"0x{from:X8}-0x{to:X8} on the stock file");
        }
    }

    // ─────────────────────────────── what is written ───────────────────────────────

    [Test]
    public void FilesAreActlistsPys()
    {
        foreach (var (name, settings, md5, _, _) in Cases())
        {
            var exe = Stock();
            Assert.That(exe.ActListsProblem(settings), Is.Null, name);
            exe.SetActLists(settings);
            var (saved, bytes) = SaveAndReopen(exe, "py-" + Tag(name));
            Assert.That(Md5(bytes), Is.EqualTo(md5), name);
            Assert.That(saved.GetActListsState(out var detail), Is.EqualTo(ActListsState.On), name + ": " + detail);
            Assert.That(saved.HasActLists, Is.True);
            Assert.That(saved.ActListsCantGoIn(), Is.Null);
            Assert.That(Differences(bytes, _stockBytes).All(InActLists), Is.True, name + ": nothing outside its words and stretches changed");
        }
    }

    [Test]
    public void TheDeliveredFileIsTheOraclesActs1()
    {
        // exe/SLES_506.72_acts1, which actlists.py made from settings.json
        var exe = Stock();
        exe.SetActLists(Delivered());
        Assert.That(Md5(SaveAndReopen(exe, "delivered").Bytes), Is.EqualTo("d3da3e14a11485510b418ec8f7c1c898"));
    }

    /// <summary>One act of expected_layout.json: the stretch, its list's address, the entries, where each new level's name goes,
    /// the bytes of the stretch the patch leaves alone, the count and pointer words and the sum.</summary>
    private record Layout(int Act, int Stretch, int Size, int Entries, (string Name, int At)[] Names, int Unused, int Sum);

    [Test]
    public void ItPutsEverythingWhereTheHandWorkedLayoutSays()
    {
        // settings.json: Act 3 takes the first candidate (0x00208020, 96 bytes): 10 entries of 8 bytes, then "shells1" at 0x00208070
        CheckLayout(Stock(), Delivered(), "settings.json", false,
            new Layout(3, 0x00208020, 96, 10, new[] { ("shells1", 0x00208070) }, 8, 202112));
        // test_settings_full.json: Act 3 the first candidate, Act 4 the second (0x001966DC, 92 bytes), its names after its 10 entries
        CheckLayout(Stock(), Full(), "test_settings_full.json", true,
            new Layout(3, 0x00208020, 96, 10, new[] { ("shells1", 0x00208070) }, 8, 197632),
            new Layout(4, 0x001966DC, 92, 10, new[] { ("q", 0x0019672C), ("zz", 0x00196730), ("new", 0x00196734) }, 0, 164224));
        // names of 4 and 2 characters (8 and 4 bytes with their ends): the second name follows the first at +8, in actlists.py's file
        var abcd = Stock();
        abcd.SetActLists(S(false, L(4, "abcd", 2176), L(4, "ef", 2176)));
        Assert.That(Md5(SaveAndReopen(abcd, "abcd").Bytes), Is.EqualTo("bb64c9aa905ee395fba014dd87525c59"));
        CheckLayout(Stock(), S(false, L(4, "abcd", 2176), L(4, "ef", 2176)), "names of 4 and 2 characters", false,
            new Layout(4, 0x00208020, 96, 9, new[] { ("abcd", 0x00208068), ("ef", 0x00208070) }, 12, 153984));
        // the first candidate holds other bytes: Act 3 takes the second
        var taken = FromBytes(WithStretchTaken(_stockBytes, 0x00208020), "first-taken");
        CheckLayout(taken, Delivered(), "first candidate taken", false,
            new Layout(3, 0x001966DC, 92, 10, new[] { ("shells1", 0x0019672C) }, 4, 202112));
        // ... and with Act 4 as well: Act 3 the second, Act 4 the third (0x001E1098, 88 bytes)
        CheckLayout(taken, S(false, L(3, "shells1", 2176), L(4, "q", 2176)), "acts 3 and 4, first taken", false,
            new Layout(3, 0x001966DC, 92, 10, new[] { ("shells1", 0x0019672C) }, 4, 197632),
            new Layout(4, 0x001E1098, 88, 8, new[] { ("q", 0x001E10D8) }, 12, 151808));
    }

    private void CheckLayout(BgdaExecutable start, ActListsSettings settings, string what, bool key, params Layout[] layouts)
    {
        start.SetActLists(settings);
        var (saved, bytes) = SaveAndReopen(start, "layout-" + Tag(what));
        var acts = saved.GetActLists();
        foreach (var lay in layouts)
        {
            var a = acts[lay.Act - 1];
            Assert.That(a.StockList, Is.False, $"{what}: Act {lay.Act}");
            Assert.That(a.StretchStart, Is.EqualTo(lay.Stretch), $"{what}: Act {lay.Act}'s stretch");
            Assert.That(a.ListAt, Is.EqualTo(lay.Stretch), $"{what}: Act {lay.Act}'s list is at the start of its stretch");
            Assert.That(a.Count, Is.EqualTo(lay.Entries), $"{what}: Act {lay.Act}'s count");
            Assert.That(a.Sum, Is.EqualTo(lay.Sum), $"{what}: Act {lay.Act}'s sum");
            Assert.That(Word(bytes, Counts + 4 * (lay.Act - 1)), Is.EqualTo((uint)lay.Entries));
            Assert.That(Word(bytes, Pointers + 4 * (lay.Act - 1)), Is.EqualTo((uint)lay.Stretch));
            Assert.That(a.CountWordAt, Is.EqualTo(Counts + 4 * (lay.Act - 1)));
            Assert.That(a.PointerWordAt, Is.EqualTo(Pointers + 4 * (lay.Act - 1)));
            var stock = StockActs[lay.Act - 1];
            var added = settings.Levels.Where(l => l.Act == lay.Act).ToList();
            Assert.That(lay.Names.Select(n => n.Name), Is.EqualTo(added.Select(l => l.Name)), "(the expected names are the settings')");
            // the game's entries copied, then the new ones
            for (var j = 0; j < stock.Length; j++)
            {
                Assert.That(a.Entries[j].Name, Is.EqualTo(stock[j].Name));
                Assert.That(a.Entries[j].Added, Is.False);
                Assert.That(Word(bytes, lay.Stretch + 8 * j), Is.EqualTo(Word(_stockBytes, StockPointer(lay.Act) + 8 * j)), $"{stock[j].Name}'s name pointer is the game's");
                Assert.That(Word(bytes, lay.Stretch + 8 * j + 4), Is.EqualTo(Word(_stockBytes, StockPointer(lay.Act) + 8 * j + 4)));
            }

            for (var j = 0; j < added.Count; j++)
            {
                var e = a.Entries[stock.Length + j];
                Assert.That((e.Name, e.Block, e.Added), Is.EqualTo((added[j].Name, added[j].Block, true)));
                var at = lay.Stretch + 8 * (stock.Length + j);
                Assert.That(Word(bytes, at), Is.EqualTo((uint)lay.Names[j].At), $"{what}: {added[j].Name}'s name pointer");
                Assert.That(Word(bytes, at + 4), Is.EqualTo((uint)(added[j].Block - 2104)), $"{what}: {added[j].Name}'s stored word is its block less 2,104");
                var nameAt = lay.Names[j].At - FileOffset;
                Assert.That(Encoding.ASCII.GetString(bytes, nameAt, added[j].Name.Length), Is.EqualTo(added[j].Name));
                Assert.That(bytes[nameAt + added[j].Name.Length], Is.EqualTo((byte)0));
            }

            // the stretch's last bytes (the patch leaves them as they were)
            var size = lay.Size;
            var unusedFrom = lay.Stretch + size - lay.Unused;
            for (var b = unusedFrom; b < lay.Stretch + size; b++)
                Assert.That(bytes[b - FileOffset], Is.EqualTo(BgdaExecutable.Pool4Original(lay.Stretch)[b - lay.Stretch]), $"{what}: 0x{b:X8}");
            Assert.That(Pool4.Stretches.Single(s => s.Start == lay.Stretch).End - lay.Stretch, Is.EqualTo(lay.Size));
        }

        Assert.That(saved.GetActListsSettings().OwnNameAsKey, Is.EqualTo(key));
        Assert.That(Word(bytes, NameWord1), Is.EqualTo(key ? 0x0240102Du : 0x3C020032u));
        Assert.That(Word(bytes, NameWord2), Is.EqualTo(key ? 0u : 0x2442E288u));
        foreach (var k in Enumerable.Range(1, 4).Where(k => layouts.All(l => l.Act != k)))
        {
            Assert.That(acts[k - 1].StockList, Is.True, $"{what}: Act {k} untouched");
            Assert.That(Word(bytes, Pointers + 4 * (k - 1)), Is.EqualTo((uint)StockPointer(k)));
        }
    }

    private static int StockPointer(int act) => ActListsPatch.StockPointers[act - 1];

    [Test]
    public void TheSettingsReadBack()
    {
        foreach (var (name, settings, _, _, _) in Cases())
        {
            var exe = Stock();
            exe.SetActLists(settings);
            var (saved, _) = SaveAndReopen(exe, "back-" + Tag(name));
            var got = saved.GetActListsSettings();
            Assert.That(got.OwnNameAsKey, Is.EqualTo(settings.OwnNameAsKey), name);
            Assert.That(got.Levels.OrderBy(l => l.Act).ThenBy(l => l.Name), Is.EqualTo(settings.Levels.OrderBy(l => l.Act).ThenBy(l => l.Name)), name);
            // in each act's order
            for (var act = 1; act <= 4; act++)
                Assert.That(got.Levels.Where(l => l.Act == act), Is.EqualTo(settings.Levels.Where(l => l.Act == act)), $"{name}: Act {act}");
            foreach (var a in saved.GetActLists())
                Assert.That(a.Sum, Is.LessThanOrEqualTo(Cap), $"{name}: Act {a.Act} is within the cap");
            Assert.That(saved.GetActLists().Max(a => a.Sum), Is.EqualTo(Cap), "the largest act is still the cap");
            Assert.That(saved.ActListsStretches().Count, Is.EqualTo(settings.Levels.Select(l => l.Act).Distinct().Count()), name);
            Assert.That(saved.ActListsBytes, Is.EqualTo(saved.ActListsStretches().Sum(s => Pool4.Stretches.Single(p => p.Start == s).End - s)), name);
        }
    }

    [Test]
    public void ItComesOutLeavingTheGamesBytes()
    {
        foreach (var (name, settings, _, _, _) in Cases())
        {
            var exe = Stock();
            exe.SetActLists(settings);
            var (saved, _) = SaveAndReopen(exe, "out-" + Tag(name));
            saved.RemoveActLists();
            var (again, outBytes) = SaveAndReopen(saved, "out2-" + Tag(name));
            Assert.That(Md5(outBytes), Is.EqualTo(StockMd5), name);
            Assert.That(outBytes, Is.EqualTo(_stockBytes), name);
            Assert.That(again.GetActListsState(), Is.EqualTo(ActListsState.Off));

            // and an empty set of settings is the same
            var empty = FromBytes(SaveAndReopen(exe, "out3-" + Tag(name)).Bytes, "out4-" + Tag(name));
            empty.SetActLists(ActListsSettings.None);
            Assert.That(SaveAndReopen(empty, "out5-" + Tag(name)).Bytes, Is.EqualTo(_stockBytes), name);
        }

        var none = Stock();
        none.RemoveActLists();
        Assert.That(SaveAndReopen(none, "out-none").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void ChangingTheSettingsIsWritingThemAfresh()
    {
        var exe = Stock();
        exe.SetActLists(Full());
        exe.SetActLists(Delivered());
        Assert.That(Md5(SaveAndReopen(exe, "change-1").Bytes), Is.EqualTo(Cases()[0].StockMd5));
        exe.SetActLists(Full());
        Assert.That(Md5(SaveAndReopen(exe, "change-2").Bytes), Is.EqualTo(Cases()[1].StockMd5));
        exe.SetActLists(FallbackOnly());
        Assert.That(Md5(SaveAndReopen(exe, "change-3").Bytes), Is.EqualTo(Cases()[2].StockMd5));
        exe.SetActLists(Act3Two());
        Assert.That(Md5(SaveAndReopen(exe, "change-4").Bytes), Is.EqualTo(Cases()[5].StockMd5));
        exe.SetActLists(Act3Two());
        Assert.That(Md5(SaveAndReopen(exe, "change-5").Bytes), Is.EqualTo(Cases()[5].StockMd5), "the same again");
        exe.RemoveActLists();
        Assert.That(SaveAndReopen(exe, "change-6").Bytes, Is.EqualTo(_stockBytes));
    }

    // ─────────────────────────────── refusals ───────────────────────────────

    private void AssertRefuses(BgdaExecutable exe, byte[] before, ActListsSettings settings, string text, string why, Type type)
    {
        Assert.That(exe.ActListsProblem(settings), Does.Contain(text), why);
        var ex = type == typeof(ArgumentException)
            ? (Exception)Assert.Throws<ArgumentException>(() => exe.SetActLists(settings))
            : Assert.Throws<InvalidOperationException>(() => exe.SetActLists(settings));
        Assert.That(ex.Message, Does.Contain(text), why);
        var (_, after) = SaveAndReopen(exe, "refused");
        Assert.That(after, Is.EqualTo(before), why + ": nothing written");
    }

    [Test]
    public void ItRefusesSettingsItCantWrite()
    {
        var arg = typeof(ArgumentException);
        var cases = new (string Why, ActListsSettings Settings, string Text, Type Type)[]
        {
            ("Act 3 block 6,784 (over the cap by 128)", S(false, L(3, "shells1", 6784)), "over the", arg),
            ("a level added to Act 1", S(false, L(1, "newa", 2176)), "over the", arg),
            ("a level added to Act 2", S(false, L(2, "newa", 2176)), "over the", arg),
            ("block not a multiple of 128 (6,600)", S(false, L(3, "shells1", 6600)), "multiple of 128", arg),
            ("block 2,048 (under 2,176)", S(false, L(3, "shells1", 2048)), "under 2,176", arg),
            ("block 2,175", S(false, L(3, "shells1", 2175)), "multiple of 128", arg),
            ("block 6,657", S(false, L(3, "shells1", 6657)), "multiple of 128", arg),
            ("block 2,240 (a multiple of 64, not of 128)", S(false, L(3, "shells1", 2240)), "multiple of 128", arg),
            ("block 0", S(false, L(3, "shells1", 0)), "under 2,176", arg),
            ("block -128", S(false, L(3, "shells1", -128)), "under 2,176", arg),
            ("block -100", S(false, L(3, "shells1", -100)), "multiple of 128", arg),
            ("a 21st level in Act 4 (7 + 14)", S(false, Enumerable.Range(0, 14).Select(i => L(4, $"l{i}", 2176)).ToArray()), "at most 20", arg),
            ("a 9-character name", S(false, L(3, "abcdefghi", 2176)), "1 to 8 characters", arg),
            ("an upper-case name", S(false, L(3, "Shells1", 2176)), "1 to 8 characters", arg),
            ("a name with a trailing newline", S(false, L(3, "shells1\n", 2176)), "1 to 8 characters", arg),
            ("an empty name", S(false, L(3, "", 2176)), "1 to 8 characters", arg),
            ("a name with a space", S(false, L(3, "a b", 2176)), "1 to 8 characters", arg),
            ("a name with a hyphen", S(false, L(3, "a-b", 2176)), "1 to 8 characters", arg),
            ("a duplicate in one act", S(false, L(3, "dup", 2176), L(3, "dup", 2176)), "appears twice", arg),
            ("a duplicate across acts", S(false, L(3, "dup", 2176), L(4, "dup", 2176)), "appears twice", arg),
            ("a stock level's name in its own act (temple1 in Act 3)", S(false, L(3, "temple1", 2176)), "a stock level", arg),
            ("a stock level's name from another act (town in Act 4)", S(false, L(4, "town", 2176)), "a stock level", arg),
            ("act 0", S(false, L(0, "shells1", 2176)), "must be 1, 2, 3 or 4", arg),
            ("act 5", S(false, L(5, "shells1", 2176)), "must be 1, 2, 3 or 4", arg),
            ("two 8-character names (no candidate holds them)", S(false, L(3, "abcdefgh", 2176), L(3, "ijklmnop", 2176)), "none of the unused stretches", arg),
            ("the 20th level in Act 4 (7 + 13: allowed if the room is)", S(false, Enumerable.Range(0, 13).Select(i => L(4, $"l{i}", 2176)).ToArray()), "none of the unused stretches", arg)
        };
        foreach (var (why, settings, text, type) in cases)
        {
            var exe = Stock();
            AssertRefuses(exe, _stockBytes, settings, text, why, type);
            // and the same with the patch already in: it stays as it was
            var withIt = Stock();
            withIt.SetActLists(Delivered());
            var (reopened, before) = SaveAndReopen(withIt, "refuse-in-" + Tag(why));
            AssertRefuses(reopened, before, settings, text, why + " (patch in)", type);
            Assert.That(reopened.GetActListsSettings().Levels, Is.EqualTo(Delivered().Levels), why + ": still the same settings");
        }

        // the most that is allowed: block 2,176 (the least), 6,656 (the most for shells1 in Act 3), 8-character names, a 20th level
        foreach (var (settings, md5) in new[] { (S(false, L(3, "shells1", 2176)), "a3d65622acb93cfd58307ef2c7d3b3d2"), (Delivered(), "d3da3e14a11485510b418ec8f7c1c898") })
        {
            var exe = Stock();
            exe.SetActLists(settings);
            Assert.That(Md5(SaveAndReopen(exe, "edge-" + md5).Bytes), Is.EqualTo(md5));
        }
    }

    [Test]
    public void ItRefusesWhenNoStretchIsFree()
    {
        // every candidate taken
        var all = _stockBytes;
        foreach (var c in ActListsPatch.Candidates) all = WithStretchTaken(all, Pool4.Stretches[c].Start);
        var exe = FromBytes(all, "all-taken");
        Assert.That(exe.GetActListsState(), Is.EqualTo(ActListsState.Off));
        AssertRefuses(exe, all, Delivered(), "none of the unused stretches", "every candidate stretch taken", typeof(InvalidOperationException));
        Assert.That(exe.ActListsCantGoIn(), Does.Contain("none of the unused stretches"));

        // two of three taken: Act 3 has the third, Act 4 has none
        var two = WithStretchTaken(WithStretchTaken(_stockBytes, 0x00208020), 0x001966DC);
        var exe2 = FromBytes(two, "two-taken");
        AssertRefuses(exe2, two, S(false, L(3, "shells1", 2176), L(4, "q", 2176)), "none of the unused stretches", "all of two acts want stretches but only one is free", typeof(InvalidOperationException));
        exe2.SetActLists(S(false, L(3, "shells1", 2176)));
        Assert.That(exe2.GetActLists()[2].StretchStart, Is.EqualTo(0x001E1098));

        // the first taken: two 8-character names fit nowhere
        var first = WithStretchTaken(_stockBytes, 0x00208020);
        var exe3 = FromBytes(first, "first-taken-2");
        AssertRefuses(exe3, first, S(false, L(3, "abcdefgh", 2176), L(3, "ijklmnop", 2176)), "none of the unused stretches", "two 8-character names, first candidate taken", typeof(InvalidOperationException));
        // a file that other patches have used: shop items and shadows each take stretches of pool 4 and the act lists go round them
        Assert.That(FromBytes(first, "first-taken-3").Pool4StretchHolds(0x00208020), Is.EqualTo(Pool4Holds.Other));
        Assert.That(FromBytes(first, "first-taken-4").ActListsCantGoIn(), Is.Null);
    }

    [Test]
    public void ItRefusesAFileThatIsNotTheGames()
    {
        var good = Delivered();
        var cases = new List<(string Why, byte[] Bytes, ActListsSettings Settings, string Text)>();
        foreach (var (va, label) in new[]
                 {
                     (0x001F4B08, "the loader word at 0x001F4B08"),
                     (0x00325210, "the word 0x450 at 0x00325210"), (0x001F4B04, "0x001F4B04"), (0x001F4B18, "0x001F4B18")
                 })
            cases.Add(($"a changed word among the preconditions: {label}", Changed(_stockBytes, (va, 1)), good, $"0x{va:X8}"));
        foreach (var (va, label) in new[]
                 {
                     (0x001FBF2C, "FUN_001FBF28 (memset size)"), (0x001FF0B0 + 8, "FUN_001FF0B0"), (0x001FF4E0 + 8, "FUN_001FF4E0"),
                     (0x001F5318 + 8, "FUN_001F5318"), (0x001F4F00 + 8, "FUN_001F4F00"), (0x001F4F74, "FUN_001F4F00 (the directory bound)")
                 })
            cases.Add(($"a changed word among the preconditions: {label}", Changed(_stockBytes, (va, 1)), good, label.Split(' ')[0]));
        cases.Add(("both the storing function and a list", Changed(_stockBytes, (0x001F4F00 + 8, 1), (0x002AFFF8 + 4, 1)), good, "FUN_001F4F00"));
        cases.Add(("a changed word of the stock lists", Changed(_stockBytes, (0x002AFFF8 + 4, 1)), good, "four stock lists"));
        cases.Add(("a stock level's name changed", Changed(_stockBytes, ((int)Word(_stockBytes, 0x002AFFF8 + 8), 0x01)), good, "list of level names"));
        cases.Add(("Act 1's count word", Changed(_stockBytes, (Counts, 1)), good, "Act 1"));
        cases.Add(("Act 2's pointer word", Changed(_stockBytes, (Pointers + 4, 1)), good, "lies outside the file"));
        cases.Add(("with the name option on, FUN_001FEE00 is not stock", Changed(_stockBytes, (0x001FEE10, 1)), Full(), "FUN_001FEE00"));
        cases.Add(("with the name option on, the name word is foreign", WithWords((NameWord1, 0x12345678)), Full(), "0x001FEE50"));
        cases.Add(("the key list changed (option on)", Changed(_stockBytes, (0x002B0190, 1)), Full(), "key list"));
        cases.Add(("Act 3's pointer word is neither the game's nor the patch's", WithWords((Pointers + 8, 0x12345678)), good, "Act 3"));
        foreach (var (why, bytes, settings, text) in cases)
        {
            var exe = FromBytes(bytes, "refuse-" + Tag(why));
            AssertRefuses(exe, bytes, settings, text, why, typeof(InvalidOperationException));
            // (the one level CantGoIn asks about has the name option off, so a file that is wrong only for the option can take it)
            if (!settings.OwnNameAsKey) Assert.That(exe.ActListsCantGoIn(), Is.Not.Null, why);
        }

        // the key list is not looked at when the option is off; the name words too, but a foreign word there is not the game's file
        var keylist = FromBytes(Changed(_stockBytes, (0x002B0190, 1)), "keylist-off");
        Assert.That(keylist.ActListsProblem(Delivered()), Is.Null, "actlists.py does not look at the key list when the option is off");
        keylist.SetActLists(Delivered());
        Assert.That(keylist.GetActListsState(), Is.EqualTo(ActListsState.On));
        Assert.That(Md5(SaveAndReopen(keylist, "keylist-off-saved").Bytes), Is.EqualTo("13662a73a6a3e394a98ea3c58993a183"), "actlists.py's file on the same input");
    }

    [Test]
    public void AFileWithItsPatchChangedIsUnrecognizedAndLeftAlone()
    {
        var withIt = Stock();
        withIt.SetActLists(Delivered());
        var (_, good) = SaveAndReopen(withIt, "damage-base");
        var withKey = Stock();
        withKey.SetActLists(Full());
        var (_, goodFull) = SaveAndReopen(withKey, "damage-base-full");

        var damage = new (string Why, byte[] Bytes)[]
        {
            ("Act 3's pointer is neither the game's nor the patch's (a foreign pointer word)", WithWords((Pointers + 8, 0x12345678))),
            ("Act 3's pointer is in no stretch of the patch's", Changed(good, (Pointers + 8, 0x40))),
            ("the game's pointer with the patch's count", WithWords((Counts + 8, 10))),
            ("a stored word of the new level changed", Changed(good, (0x208020 + 8 * 9 + 4, 0x01))),
            ("the new level's name pointer changed", Changed(good, (0x208020 + 8 * 9, 0x04))),
            ("a game entry's stored word changed", Changed(good, (0x208020 + 4, 0x01))),
            ("a byte in the unused part of the stretch", Changed(good, (0x208020 + 90, 0x5A))),
            ("Act 3's pointer is another act's stock list (in no stretch of the patch's)", WithWords((Pointers + 8, 0x2B0050))),
            ("the count word of an act that was not changed", Changed(good, (Counts, 0x01))),
            ("the name words foreign (the option off)", WithWords((NameWord1, 0x12345678))),
            ("the name words foreign beside the patch", Changed(good, (NameWord1, 0x01))),
            ("one of the name words changed (the option on)", Changed(goodFull, (NameWord2, 0x01))),
            ("the key list changed (the option on)", Changed(goodFull, (0x002B0190, 1)))
        };
        // a changed letter of a new level's name is a different name (the same length, so the same layout), which the file says it is
        var renamed = FromBytes(Changed(good, (0x208070, 0x01)), "renamed");
        Assert.That(renamed.GetActListsState(), Is.EqualTo(ActListsState.On));
        Assert.That(renamed.GetActListsSettings().Levels, Is.EqualTo(new[] { L(3, "rhells1", 6656) }));

        // a pointer that is in none of the patch's stretches is said to be so (not only refused further on, for the bytes it lacks)
        var elsewhere = FromBytes(WithWords((Pointers + 8, 0x2B0050)), "pointer-elsewhere");
        Assert.That(elsewhere.GetActListsState(out var elsewhereDetail), Is.EqualTo(ActListsState.Unrecognized));
        Assert.That(elsewhereDetail, Does.Contain("neither the game's list nor in a stretch of this patch's"));

        foreach (var (why, bytes) in damage)
        {
            var exe = FromBytes(bytes, "damaged-" + Tag(why));
            Assert.That(exe.GetActListsState(out var detail), Is.EqualTo(ActListsState.Unrecognized), why + ": " + detail);
            Assert.That(exe.HasActLists, Is.False, why);
            Assert.That(() => exe.RemoveActLists(), Throws.InvalidOperationException, why);
            Assert.That(() => exe.SetActLists(Delivered()), Throws.InvalidOperationException, why);
            Assert.That(() => exe.GetActLists(), Throws.InvalidOperationException, why);
            Assert.That(exe.ActListsCantGoIn(), Is.Not.Null, why);
            Assert.That(SaveAndReopen(exe, "damaged-saved").Bytes, Is.EqualTo(bytes), why + ": nothing written");
        }
    }

    // ─────────────────────────────── test builds' tripwires ───────────────────────────────

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        var tripwires = StockWithTripwires();
        Assert.That(Md5(tripwires), Is.EqualTo(TripwiresMd5), "pool3.py's and pool4.py's tripwires on the stock file");
        var exe0 = FromBytes(tripwires, "tripwires");
        Assert.That(exe0.GetActListsState(), Is.EqualTo(ActListsState.Off));
        Assert.That(exe0.ActListsCantGoIn(), Is.Null);

        foreach (var (name, settings, _, inMd5, outMd5) in Cases())
        {
            var exe = FromBytes(tripwires, "tripwires-" + Tag(name));
            exe.SetActLists(settings);
            var (saved, bytes) = SaveAndReopen(exe, "tripwires-in-" + Tag(name));
            Assert.That(Md5(bytes), Is.EqualTo(inMd5), name + ": actlists.py on the tripwire file");
            Assert.That(saved.GetActListsState(out var detail), Is.EqualTo(ActListsState.On), detail);
            Assert.That(saved.GetActListsSettings().Levels, Is.EqualTo(settings.Levels), name);
            var used = saved.ActListsStretches();
            foreach (var s in Pool4.Stretches.Where(s => !used.Contains(s.Start)))
                Assert.That(saved.Pool4StretchHolds(s.Start), Is.EqualTo(Pool4Holds.Tripwire), $"{name}: 0x{s.Start:X8} keeps its tripwires");
            Assert.That(Differences(bytes, tripwires).All(InActLists), Is.True, name + ": only its words and stretches changed");

            // out: the stretches the patch held have the game's bytes (actlists.py's remove), every other tripwire stays
            saved.RemoveActLists();
            var (outAgain, outBytes) = SaveAndReopen(saved, "tripwires-out-" + Tag(name));
            Assert.That(Md5(outBytes), Is.EqualTo(outMd5), name + ": actlists.py's remove on its file");
            Assert.That(outAgain.GetActListsState(), Is.EqualTo(ActListsState.Off));
            foreach (var s in used) Assert.That(outAgain.Pool4StretchHolds(s), Is.EqualTo(Pool4Holds.Game), $"{name}: 0x{s:X8} has the game's bytes back");
            foreach (var s in Pool4.Stretches.Where(s => !used.Contains(s.Start)))
                Assert.That(outAgain.Pool4StretchHolds(s.Start), Is.EqualTo(Pool4Holds.Tripwire), $"{name}: 0x{s.Start:X8} keeps its tripwires");
            Assert.That(Differences(outBytes, tripwires).All(i => used.Any(s => i >= s - FileOffset && i < Pool4End(s) - FileOffset) ||
                                                                   (i >= NameWord1 - FileOffset && i < NameWord2 + 4 - FileOffset)),
                Is.True, name + ": everything else as the tripwire file");
            Assert.That(outBytes.Length, Is.EqualTo(tripwires.Length));
        }
    }

    private static int Pool4End(int start) => Pool4.Stretches.Single(s => s.Start == start).End;

    // ─────────────────────────────── with the level settings and the other patches ───────────────────────────────

    private static List<LevelRowSetting> Rows(string which) => which switch
    {
        "settings.json" => new() { LevelRowSetting.OwnRow("dwarfhse", "default", 0x00100020) },
        "full" => new()
        {
            LevelRowSetting.UsingRow("a", "tavern"), LevelRowSetting.UsingRow("dwf", "default"),
            LevelRowSetting.OwnRow("house", "default", 0x00100020), LevelRowSetting.OwnRow("dwarf_a", "default", 0x00100020),
            LevelRowSetting.OwnRow("townhse1", "town", 0x00100428), LevelRowSetting.OwnRow("campfire", "minecamp", 0x00080424)
        },
        _ => new()
        {
            LevelRowSetting.UsingRow("abcdefgh", "town"), LevelRowSetting.OwnRow("ijklmnop", "town", 0x00080428),
            LevelRowSetting.OwnRow("qrstuvwx", "chapel", 0x00200120), LevelRowSetting.OwnRow("yz012345", "default", 0x01200000),
            LevelRowSetting.UsingRow("a_b_c_d_", "mine3"), LevelRowSetting.OwnRow("zzzzzzzz", "tower1", 0x01200020)
        }
    };

    [Test]
    public void WithTheLevelSettingsInEitherOrder()
    {
        // levelrows.py (rows1) and actlists.py (acts1) run one after the other in either order give one file (MD5s from the oracle's tools)
        var both = new (string Name, List<LevelRowSetting> Rows, ActListsSettings Acts, string RowsOnly, string ActsOnly, string Both, string TripBoth)[]
        {
            ("settings.json both", Rows("settings.json"), Delivered(), "1b2a44ccb687755aca3228ca514f2a25", "d3da3e14a11485510b418ec8f7c1c898",
                "a32ee01604a4e7281ec0fc9f22f7e1bb", "b05da01c9a45e0e1dc7faec885d3f56e"),
            ("test_settings_full.json both", Rows("full"), Full(), "18e802d0e588dc64a72c309aebc83dac", "22b53c3ddc48d4056574d586a49f67e4",
                "6d27bd64502ab56d4b0f3d4483004f9e", "291e9305ab0da62314a07484d9415816"),
            ("six 8-character level names and three short act names", Rows("six"), ThreeChars(), "1023fbb9adf34db65863c9efdc2c5818",
                "329913a5ea60ef181b7fc51d0fea151a", "b32b163d1c01886525a4abdd0e5773fc", "34d39b2ee4d88017a0a8d7df8d128bb0")
        };
        var tripwires = StockWithTripwires();
        foreach (var (name, rows, acts, rowsOnly, actsOnly, bothMd5, tripBoth) in both)
        {
            foreach (var (baseBytes, expected, label) in new[] { (_stockBytes, bothMd5, "stock"), (tripwires, tripBoth, "tripwires") })
            {
                // level settings, then the act lists
                var a = FromBytes(baseBytes, $"both-a-{label}-{Tag(name)}");
                a.SetLevelRows(rows);
                var (aRows, aRowsBytes) = SaveAndReopen(a, $"both-a1-{label}-{Tag(name)}");
                if (label == "stock") Assert.That(Md5(aRowsBytes), Is.EqualTo(rowsOnly), name + ": the level settings alone");
                Assert.That(aRows.GetActListsState(), Is.EqualTo(ActListsState.Off), "the level settings don't touch the act lists");
                Assert.That(aRows.ActListsCantGoIn(), Is.Null);
                aRows.SetActLists(acts);
                var (aBoth, aBytes) = SaveAndReopen(aRows, $"both-a2-{label}-{Tag(name)}");
                Assert.That(Md5(aBytes), Is.EqualTo(expected), $"{name} on {label}: level settings then act lists");

                // act lists, then the level settings
                var b = FromBytes(baseBytes, $"both-b-{label}-{Tag(name)}");
                b.SetActLists(acts);
                var (bActs, bActsBytes) = SaveAndReopen(b, $"both-b1-{label}-{Tag(name)}");
                if (label == "stock") Assert.That(Md5(bActsBytes), Is.EqualTo(actsOnly), name + ": the act lists alone");
                Assert.That(bActs.GetLevelRowsState(), Is.EqualTo(LevelRowsState.Off));
                Assert.That(bActs.LevelRowsCantGoIn(), Is.Null);
                bActs.SetLevelRows(rows);
                var (bBoth, bBytes) = SaveAndReopen(bActs, $"both-b2-{label}-{Tag(name)}");
                Assert.That(bBytes, Is.EqualTo(aBytes), $"{name} on {label}: either order, one file");

                foreach (var exe in new[] { aBoth, bBoth })
                {
                    Assert.That(exe.GetLevelRowsState(), Is.EqualTo(LevelRowsState.On));
                    Assert.That(exe.GetActListsState(), Is.EqualTo(ActListsState.On));
                    Assert.That(exe.GetLevelRowSettings(), Is.EqualTo(rows));
                    Assert.That(exe.GetActListsSettings().Levels, Is.EqualTo(acts.Levels));
                    Assert.That(exe.GetActListsSettings().OwnNameAsKey, Is.EqualTo(acts.OwnNameAsKey));
                    // the two patches share no byte
                    Assert.That(exe.ActListsStretches().Any(s => exe.LevelRowsStretches().Contains(s)), Is.False);
                }

                // each out leaves the other, as the other alone
                var outActs = FromBytes(aBytes, $"both-o1-{label}-{Tag(name)}");
                outActs.RemoveActLists();
                var (_, outActsBytes) = SaveAndReopen(outActs, $"both-o2-{label}-{Tag(name)}");
                var rowsAlone = FromBytes(baseBytes, $"both-o3-{label}-{Tag(name)}");
                rowsAlone.SetLevelRows(rows);
                var rowsAloneBytes = SaveAndReopen(rowsAlone, $"both-o4-{label}-{Tag(name)}").Bytes;
                // on the tripwire file, taking the act lists out gives their stretches the game's bytes (actlists.py's remove), not tripwires
                if (label == "stock") Assert.That(outActsBytes, Is.EqualTo(rowsAloneBytes), $"{name}: act lists out leaves the level settings' file");
                else Assert.That(Differences(outActsBytes, rowsAloneBytes).All(InActLists), Is.True, $"{name} on {label}: act lists out leaves the level settings' file");
                var outRows = FromBytes(aBytes, $"both-o5-{label}-{Tag(name)}");
                outRows.RemoveLevelRows();
                var (_, outRowsBytes) = SaveAndReopen(outRows, $"both-o6-{label}-{Tag(name)}");
                var actsAlone = FromBytes(baseBytes, $"both-o7-{label}-{Tag(name)}");
                actsAlone.SetActLists(acts);
                var actsAloneBytes = SaveAndReopen(actsAlone, $"both-o8-{label}-{Tag(name)}").Bytes;
                if (label == "stock") Assert.That(outRowsBytes, Is.EqualTo(actsAloneBytes), $"{name}: level settings out leaves the act lists' file");
                else Assert.That(Differences(outRowsBytes, actsAloneBytes).All(i => (i >= 0x001828D8 - FileOffset && i < 0x001828D8 - FileOffset + 4) ||
                                                                                  LevelRowsPatch.Pool.Any(p => i >= p.Start - FileOffset && i < p.Start + p.Bytes - FileOffset)), Is.True,
                    $"{name} on {label}: level settings out leaves the act lists' file");
                outRows.RemoveActLists();
                Assert.That(SaveAndReopen(outRows, $"both-o9-{label}-{Tag(name)}").Bytes.Length, Is.EqualTo(baseBytes.Length));
                if (label == "stock") Assert.That(SaveAndReopen(outRows, $"both-o10-{Tag(name)}").Bytes, Is.EqualTo(_stockBytes), "both out: the game's bytes");
            }
        }

        // changing one while the other is in changes only the one
        var exe2 = Stock();
        exe2.SetLevelRows(Rows("full"));
        exe2.SetActLists(Full());
        exe2.SetLevelRows(Rows("settings.json"));
        var (swapped, swappedBytes) = SaveAndReopen(exe2, "both-swap");
        Assert.That(Md5(swappedBytes), Is.EqualTo(Md5(CombinedBytes(Rows("settings.json"), Full()))));
        Assert.That(swapped.GetActListsSettings().Levels, Is.EqualTo(Full().Levels));
    }

    private byte[] CombinedBytes(List<LevelRowSetting> rows, ActListsSettings acts)
    {
        var exe = Stock();
        exe.SetLevelRows(rows);
        exe.SetActLists(acts);
        return SaveAndReopen(exe, "combined-" + Tag(string.Join(",", rows.Select(r => r.Name)) + acts.Levels.Count)).Bytes;
    }

    private static ShopExtrasSettings Shops()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = false };
        s.Random[ShopStock.Bartley] = new(10, 10, 5);
        return s;
    }

    private static ShopExtrasSettings ManyShops()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = true };
        s.Items[ShopStock.Bartley] = Enumerable.Range(0, 40).Select(i => $"longsword+{1 + i % 5}")
            .Concat(Enumerable.Range(0, 40).Select(i => $"chainmail+{1 + i % 3}")).ToList();
        s.Items[ShopStock.Sleyvas] = Enumerable.Range(0, 30).Select(i => $"amulet+intelligence+{1 + i % 4}").ToList();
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
    }

    [Test]
    public void EveryOtherPatchLeavesItAndItLeavesThem()
    {
        // the others (all but the shop items, tested below) first, then the act lists
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetActListsState(out var detail), Is.EqualTo(ActListsState.Off), "no other patch touches its words: " + detail);
        Assert.That(others.ActListsCantGoIn(), Is.Null);
        var states = States(others);
        var shadowsStretches = ShadowPatch.Stretches.Select(x => x.Start).ToList();
        foreach (var c in ActListsPatch.Candidates)
            Assert.That(shadowsStretches.Contains(Pool4.Stretches[c].Start), Is.False, $"the shadows don't use 0x{Pool4.Stretches[c].Start:X8}");
        foreach (var (name, settings, _, _, _) in Cases())
        {
            var exe = FromBytes(othersBytes, "o-" + Tag(name));
            exe.SetActLists(settings);
            var (last, lastBytes) = SaveAndReopen(exe, "o-acts-" + Tag(name));
            Assert.That(last.GetActListsState(), Is.EqualTo(ActListsState.On), name);
            Assert.That(States(last), Is.EqualTo(states), name + ": the other patches are as they were");
            Assert.That(Differences(lastBytes, othersBytes).All(InActLists), Is.True, name + ": only its words and stretches differ");

            // the act lists first, then the others: the same file
            var second = Stock();
            second.SetActLists(settings);
            AllTheOthers(second);
            var (actsFirst, actsFirstBytes) = SaveAndReopen(second, "acts-o-" + Tag(name));
            Assert.That(actsFirst.GetActListsState(), Is.EqualTo(ActListsState.On), name);
            Assert.That(actsFirstBytes, Is.EqualTo(lastBytes), name + ": either order, one file");

            // out leaves the others' file
            last.RemoveActLists();
            Assert.That(SaveAndReopen(last, "o-out-" + Tag(name)).Bytes, Is.EqualTo(othersBytes), name + ": out leaves the others' bytes");
        }

        // the feats out and in again, three players off and on again and a model added keep it
        var kept = Stock();
        AllTheOthers(kept);
        kept.SetActLists(Full());
        kept.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>(), 0);
        Assert.That(kept.GetActListsState(), Is.EqualTo(ActListsState.On));
        kept.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        kept.DisableThreePlayers();
        kept.EnableThreePlayers();
        kept.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(kept.GetActListsState(), Is.EqualTo(ActListsState.On));
        Assert.That(kept.GetActListsSettings().Levels, Is.EqualTo(Full().Levels));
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
            neighbourFirst.SetActLists(Full());
            var (a, aBytes) = SaveAndReopen(neighbourFirst, "n-a-" + name);

            var actsFirst = Stock();
            actsFirst.SetActLists(Full());
            set(actsFirst);
            var (b, bBytes) = SaveAndReopen(actsFirst, "n-b-" + name);

            Assert.That(bBytes, Is.EqualTo(aBytes), name + ": either order, one file");
            foreach (var exe in new[] { a, b })
            {
                Assert.That(on(exe), Is.True, name);
                Assert.That(exe.GetActListsState(), Is.EqualTo(ActListsState.On), name);
                Assert.That(exe.GetActListsSettings().Levels, Is.EqualTo(Full().Levels), name);
            }

            a.RemoveActLists();
            Assert.That(SaveAndReopen(a, "n-out-" + name).Bytes, Is.EqualTo(aloneBytes), name + ": act lists out leaves the neighbour's file");
            Assert.That(Differences(aBytes, aloneBytes).All(InActLists), Is.True, name);
        }
    }

    [Test]
    public void ShopItemsAndActListsEachSkipAStretchTheOtherHolds()
    {
        // the shop items take stretches of pool 4 for their code and item names; the act lists want 19, 8 and 15 in that order
        var shops = Stock();
        shops.SetShopExtras(ManyShops());
        var (shopsOnly, shopsBytes) = SaveAndReopen(shops, "skip-shops");
        var shopStretches = shopsOnly.ShopExtrasStretches();
        Assert.That(shopStretches.Count, Is.GreaterThan(0));

        // the act lists put in afterwards take the first candidate the shop items don't hold
        var free = ActListsPatch.Candidates.Select(c => Pool4.Stretches[c].Start).Where(s => !shopStretches.Contains(s)).ToList();
        shopsOnly.SetActLists(Delivered());
        var (both, bothBytes) = SaveAndReopen(shopsOnly, "skip-shops-acts");
        Assert.That(both.GetActListsState(), Is.EqualTo(ActListsState.On));
        Assert.That(both.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        if (free.Count > 0) Assert.That(both.GetActLists()[2].StretchStart, Is.EqualTo(free[0]), "the first candidate the shop items don't hold");
        Assert.That(both.ActListsStretches().Any(s => both.ShopExtrasStretches().Contains(s)), Is.False, "no stretch is both's");
        Assert.That(both.ShopExtrasStretches(), Is.EqualTo(shopStretches), "the shop items' stretches are as they were");
        var shopItems = Stock();
        shopItems.SetShopExtras(ManyShops());
        Assert.That(both.GetShopExtras().ItemsOf(ShopStock.Bartley), Is.EqualTo(shopItems.GetShopExtras().ItemsOf(ShopStock.Bartley)));
        Assert.That(Differences(bothBytes, shopsBytes).All(InActLists), Is.True, "the act lists changed only their own bytes");

        // taking them out each leaves the other
        both.RemoveActLists();
        Assert.That(SaveAndReopen(both, "skip-out-acts").Bytes, Is.EqualTo(shopsBytes));

        // the act lists first: the shop items go round the stretch they hold
        var acts = Stock();
        acts.SetActLists(Delivered());
        var actStretch = acts.ActListsStretches().Single();
        Assert.That(actStretch, Is.EqualTo(0x00208020));
        acts.SetShopExtras(ManyShops());
        var (actsThenShops, actsThenShopsBytes) = SaveAndReopen(acts, "skip-acts-shops");
        Assert.That(actsThenShops.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        Assert.That(actsThenShops.GetActListsState(), Is.EqualTo(ActListsState.On));
        Assert.That(actsThenShops.ShopExtrasStretches(), Does.Not.Contain(actStretch), "the shop items skip the act lists' stretch");
        Assert.That(actsThenShops.GetActLists()[2].StretchStart, Is.EqualTo(actStretch), "and the act lists are where they were");
        Assert.That(actsThenShops.GetShopExtras().ItemsOf(ShopStock.Bartley), Is.EqualTo(shopItems.GetShopExtras().ItemsOf(ShopStock.Bartley)), "the same items");
        actsThenShops.RemoveActLists();
        Assert.That(actsThenShops.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        Assert.That(actsThenShops.ShopExtrasStretches(), Does.Not.Contain(actStretch), "its stretches stay where they were");

        // changing the shop items while the act lists are in keeps them
        var both2 = FromBytes(actsThenShopsBytes, "skip-change");
        both2.SetShopExtras(Shops());
        Assert.That(both2.GetActListsState(), Is.EqualTo(ActListsState.On));
        Assert.That(both2.ShopExtrasStretches(), Does.Not.Contain(actStretch));
        both2.SetShopExtras(new ShopExtrasSettings());
        Assert.That(both2.GetActListsSettings().Levels, Is.EqualTo(Delivered().Levels));
    }

    [Test]
    public void ShopItemsAndActListsGoRoundEachOthersStretches()
    {
        // (Act 4 has two short names, so that its list and names fit the third candidate, 88 bytes, as well)
        ActListsSettings Round() => S(true, L(3, "shells1", 2176), L(4, "q", 2176), L(4, "zz", 4224));

        // 110 extra shop items fill pool 4's stretches up to 0x001966DC (the act lists' second candidate), not 0x00208020 (the first)
        var shops = Stock();
        shops.SetShopExtras(ManyShops());
        var (shopsOnly, shopsBytes) = SaveAndReopen(shops, "round-shops");
        Assert.That(shopsOnly.ShopExtrasStretches(), Does.Contain(0x001966DC), "the shop items hold the second candidate");
        Assert.That(shopsOnly.ShopExtrasStretches(), Does.Not.Contain(0x00208020));
        Assert.That(shopsOnly.Pool4StretchHolds(0x001966DC), Is.EqualTo(Pool4Holds.Other));

        // the shop items first, then Act 3 and Act 4: Act 3 the first candidate, Act 4 goes round the shop items' stretch to the third
        shopsOnly.SetActLists(Round());
        var (shopsThenActs, shopsThenActsBytes) = SaveAndReopen(shopsOnly, "round-shops-acts");
        Assert.That(shopsThenActs.GetActLists()[2].StretchStart, Is.EqualTo(0x00208020));
        Assert.That(shopsThenActs.GetActLists()[3].StretchStart, Is.EqualTo(0x001E1098), "the second candidate is the shop items'");
        Assert.That(shopsThenActs.GetActListsSettings().Levels, Is.EqualTo(Round().Levels));
        Assert.That(shopsThenActs.ShopExtrasStretches(), Does.Contain(0x001966DC));
        Assert.That(shopsThenActs.ActListsStretches(), Is.EquivalentTo(new[] { 0x00208020, 0x001E1098 }));
        Assert.That(Differences(shopsThenActsBytes, shopsBytes).All(InActLists), Is.True);

        // the act lists first, then the shop items: the shop items go round the act lists' stretch and put the same items
        var acts = Stock();
        acts.SetActLists(Round());
        Assert.That(acts.ActListsStretches(), Is.EquivalentTo(new[] { 0x00208020, 0x001966DC }));
        acts.SetShopExtras(ManyShops());
        var (actsThenShops, actsThenShopsBytes) = SaveAndReopen(acts, "round-acts-shops");
        Assert.That(actsThenShops.ShopExtrasStretches(), Does.Not.Contain(0x001966DC), "the shop items skip the act lists' stretch");
        Assert.That(actsThenShops.ShopExtrasStretches(), Does.Not.Contain(0x00208020));
        Assert.That(actsThenShops.GetActListsSettings().Levels, Is.EqualTo(Round().Levels));
        Assert.That(actsThenShops.GetActLists()[3].StretchStart, Is.EqualTo(0x001966DC), "the act lists are where they were");
        Assert.That(actsThenShops.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        Assert.That(actsThenShops.GetShopExtras().ItemsOf(ShopStock.Bartley), Is.EqualTo(shopsOnly.GetShopExtras().ItemsOf(ShopStock.Bartley)), "the same items");
        Assert.That(actsThenShops.GetShopExtras().ItemsOf(ShopStock.Sleyvas), Is.EqualTo(shopsOnly.GetShopExtras().ItemsOf(ShopStock.Sleyvas)));
        Assert.That(actsThenShopsBytes, Is.Not.EqualTo(shopsThenActsBytes), "the stretches are taken in the order the patches went in, so the two files differ");

        // each out, and the shop items changed or out while the act lists are in
        var out1 = FromBytes(actsThenShopsBytes, "round-out-1");
        out1.RemoveActLists();
        Assert.That(out1.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        Assert.That(out1.GetShopExtras().ItemsOf(ShopStock.Bartley), Is.EqualTo(shopsOnly.GetShopExtras().ItemsOf(ShopStock.Bartley)));
        var out2 = FromBytes(actsThenShopsBytes, "round-out-2");
        out2.SetShopExtras(new ShopExtrasSettings());
        Assert.That(out2.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Off));
        Assert.That(out2.GetActListsSettings().Levels, Is.EqualTo(Round().Levels));
        Assert.That(out2.GetActLists()[3].StretchStart, Is.EqualTo(0x001966DC));
        out2.RemoveActLists();
        Assert.That(SaveAndReopen(out2, "round-out-3").Bytes, Is.EqualTo(_stockBytes), "both out: the game's bytes");
    }

    [Test]
    public void ActListsStayReadableWhenShopItemsAreTakenOutAfterwards()
    {
        // review M1: the shop items hold the second candidate when Act 4's list is written, so it goes to the third; taking the shop
        // items out frees the second, but the list is where it was written and must still read as On
        ActListsSettings Round() => S(true, L(3, "shells1", 2176), L(4, "q", 2176), L(4, "zz", 4224));
        var shops = Stock();
        shops.SetShopExtras(ManyShops());
        shops.SetActLists(Round());
        var (both, bothBytes) = SaveAndReopen(shops, "m1-both");
        Assert.That(both.GetActLists()[3].StretchStart, Is.EqualTo(0x001E1098));
        both.SetShopExtras(new ShopExtrasSettings());
        var (afterOut, _) = SaveAndReopen(both, "m1-shops-out");
        Assert.That(afterOut.Pool4StretchHolds(0x001966DC), Is.EqualTo(Pool4Holds.Game), "the shop items' stretch is free again");
        Assert.That(afterOut.GetActListsState(out var detail), Is.EqualTo(ActListsState.On), detail);
        Assert.That(afterOut.GetActListsSettings().Levels, Is.EqualTo(Round().Levels), "the same levels read back");
        Assert.That(afterOut.GetActLists()[3].StretchStart, Is.EqualTo(0x001E1098), "Act 4's list is still where it was written");
        afterOut.RemoveActLists();
        Assert.That(SaveAndReopen(afterOut, "m1-acts-out").Bytes, Is.EqualTo(_stockBytes), "and taking them out gives the stock executable");

        // changing a block moves the list to the first free candidate, as actlists.py's install (take out, then place) does
        var again = FromBytes(SaveAndReopen(both, "m1-again").Bytes, "m1-again2");
        again.SetActLists(S(true, L(3, "shells1", 2176), L(4, "q", 2176), L(4, "zz", 4096)));
        Assert.That(again.GetActLists()[3].StretchStart, Is.EqualTo(0x001966DC), "the first candidate that is free now");
        var fresh = Stock();
        fresh.SetActLists(S(true, L(3, "shells1", 2176), L(4, "q", 2176), L(4, "zz", 4096)));
        Assert.That(SaveAndReopen(again, "m1-again3").Bytes, Is.EqualTo(SaveAndReopen(fresh, "m1-fresh").Bytes), "the same file as a fresh install");
        Assert.That(bothBytes.Length, Is.EqualTo(_stockBytes.Length));
    }

    [Test]
    public void AListWrittenWhileAStretchWasHeldReadsAfterTheStretchIsFree()
    {
        // review M1, synthetic: 0x00208020 holds something else, so shells1 goes to 0x001966DC; then 0x00208020 has the game's bytes again
        var held = FromBytes(WithStretchTaken(_stockBytes, 0x00208020), "m1-held");
        held.SetActLists(Delivered());
        Assert.That(held.GetActLists()[2].StretchStart, Is.EqualTo(0x001966DC));
        var (writtenHeld, heldBytes) = SaveAndReopen(held, "m1-held-saved");
        var freed = (byte[])heldBytes.Clone();
        var size = Pool4.Stretches.Single(x => x.Start == 0x00208020).End - 0x00208020;
        Array.Copy(_stockBytes, 0x00208020 - FileOffset, freed, 0x00208020 - FileOffset, size);
        var reopened = FromBytes(freed, "m1-freed");
        Assert.That(reopened.GetActListsState(out var detail), Is.EqualTo(ActListsState.On), detail);
        Assert.That(reopened.GetActListsSettings().Levels, Is.EqualTo(Delivered().Levels));
        Assert.That(reopened.GetActLists()[2].StretchStart, Is.EqualTo(0x001966DC));
        Assert.That(writtenHeld.GetActListsState(), Is.EqualTo(ActListsState.On));

        // changing it installs afresh: the list moves to the first free candidate and the file is a fresh install's
        var changed = FromBytes(freed, "m1-freed-2");
        changed.SetActLists(S(false, L(3, "shells1", 4096)));
        Assert.That(changed.GetActLists()[2].StretchStart, Is.EqualTo(0x00208020));
        var fresh = Stock();
        fresh.SetActLists(S(false, L(3, "shells1", 4096)));
        Assert.That(SaveAndReopen(changed, "m1-freed-3").Bytes, Is.EqualTo(SaveAndReopen(fresh, "m1-freed-4").Bytes));

        // removing it gives the stock executable
        var removed = FromBytes(freed, "m1-freed-5");
        removed.RemoveActLists();
        Assert.That(SaveAndReopen(removed, "m1-freed-6").Bytes, Is.EqualTo(_stockBytes));

        // a list that isn't at the start of a candidate, or two acts in one stretch, is still not recognized
        var round = Stock();
        round.SetActLists(S(false, L(3, "shells1", 2176), L(4, "q", 2176)));
        var roundBytes = SaveAndReopen(round, "m1-round").Bytes;
        var shifted = (byte[])roundBytes.Clone();
        SetWord(shifted, Pointers + 12, Word(shifted, Pointers + 12) + 8);
        Assert.That(FromBytes(shifted, "m1-shifted").GetActListsState(out var d_m1_shifted), Is.EqualTo(ActListsState.Unrecognized), "a pointer inside a stretch");
        Assert.That(d_m1_shifted, Is.Not.Empty, "a pointer inside a stretch"); // refused while reading the entries, before the stretch check
        var shared = (byte[])roundBytes.Clone();
        SetWord(shared, Pointers + 12, Word(shared, Pointers + 8));
        Assert.That(FromBytes(shared, "m1-shared").GetActListsState(out var d_m1_shared), Is.EqualTo(ActListsState.Unrecognized), "two acts in one stretch");
        Assert.That(d_m1_shared, Is.Not.Empty, "two acts in one stretch"); // refused earlier: the second act's entries already name stock levels
        var wrongPlace = (byte[])roundBytes.Clone();
        SetWord(wrongPlace, Pointers + 12, (uint)Pool4.Stretches.Where((x, n) => !ActListsPatch.Candidates.Contains(n) && x.End - x.Start >= 64).First().Start);
        Assert.That(FromBytes(wrongPlace, "m1-wrong").GetActListsState(out var d_m1_wrong), Is.EqualTo(ActListsState.Unrecognized), "a pointer outside the candidates");
        Assert.That(d_m1_wrong, Is.Not.Empty, "a pointer outside the candidates"); // refused while reading the entries
    }

    [Test]
    public void ABudgetForAnActOutsideOneToFourIsIgnoredAndTheSettingsRefused()
    {
        // review S4
        var exe = Stock();
        foreach (var act in new[] { 0, 5, -1 })
        {
            var bad = S(false, L(act, "shells1", 6656));
            ActListsBudgetRow[]? rows = null;
            rows = exe.ActListsBudget(bad)?.ToArray(); // must not throw
            Assert.That(rows, Is.Not.Null);
            Assert.That(rows!.Select(r => (r.Levels, r.Sum)), Is.EqualTo(new[] { (11, 202112L), (19, 202112L), (9, 195456L), (7, 149632L) }), "the level isn't counted");
            Assert.That(BgdaExecutable.ActListsSettingsProblem(bad), Does.Contain("must be 1, 2, 3 or 4"));
            Assert.That(exe.ActListsProblem(bad), Does.Contain("must be 1, 2, 3 or 4"));
            Assert.Throws<ArgumentException>(() => exe.SetActLists(bad));
        }

        Assert.That(SaveAndReopen(exe, "s4").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void ThePatchNotesSayWhatTheFallbackDoes()
    {
        // review S1
        var with = Stock();
        with.SetActLists(S(true));
        var (saved, _) = SaveAndReopen(with, "fb-notes");
        var on = BgdaPatchNotes.Compare(Stock(), saved).Changes.Single(c => c.Title == BgdaExecutable.ActListsName);
        Assert.That(on.Lines, Is.EqualTo(new[] { "A level the game has no name for shows its own name on the save/load screen" }));
        var off = BgdaPatchNotes.Compare(saved, Stock()).Changes.Single(c => c.Title == BgdaExecutable.ActListsName);
        Assert.That(off.Lines, Is.EqualTo(new[] { "A level the game has no name for no longer shows its own name on the save/load screen" }));
    }

    [Test]
    public void ThePatchNotesListIt()
    {
        var stock = Stock();
        var with = Stock();
        with.SetActLists(Full());
        var (saved, _) = SaveAndReopen(with, "notes");
        var notes = BgdaPatchNotes.Compare(stock, saved);
        var feature = notes.Features.Single(f => f.Name == BgdaExecutable.ActListsName);
        Assert.That(feature.Changed && !feature.OnBefore && feature.OnAfter, Is.True, $"{feature.Before} -> {feature.After}");
        var section = notes.Changes.Single(c => c.Title == BgdaExecutable.ActListsName);
        Assert.That(section.Lines, Does.Contain("Act 3: shells1, block 2176"));
        Assert.That(section.Lines, Does.Contain("Act 4: new, block 8192"));
        Assert.That(section.Lines.Count, Is.EqualTo(5), "four levels and the name option");
        Assert.That(notes.Features.Any(f => f.Name == BgdaExecutable.LevelRowsName && f.Changed), Is.False);

        // both in, and out again
        var both = Stock();
        both.SetLevelRows(Rows("settings.json"));
        both.SetActLists(Delivered());
        var (savedBoth, _) = SaveAndReopen(both, "notes-both");
        var bothNotes = BgdaPatchNotes.Compare(stock, savedBoth);
        Assert.That(bothNotes.Features.Single(f => f.Name == BgdaExecutable.LevelRowsName).OnAfter, Is.True);
        Assert.That(bothNotes.Features.Single(f => f.Name == BgdaExecutable.ActListsName).OnAfter, Is.True);
        var back = BgdaPatchNotes.Compare(saved, stock);
        Assert.That(back.Changes.Single(c => c.Title == BgdaExecutable.ActListsName).Lines.Where(l => l.StartsWith("Act ")).All(l => l.EndsWith("(taken out)")), Is.True);
    }

    // ─────────────────────────────── Acts 1 and 2: room taken from the game's own levels ───────────────────────────────

    /// <summary>The docks' settings, as played on 24 December 2026.</summary>
    private static ActListsSettings Docks() => S(false, L(1, "docks1", 18432), L(3, "shells1", 6656)) with
    {
        Resized = new[] { L(1, "town", 9856), L(1, "crypt1", 19328), L(1, "crypt2", 13312), L(1, "thieves3", 8576) }
    };

    private static ActListsSettings EveryAct() =>
        S(true, L(1, "a", 2176), L(1, "bb", 2304), L(2, "ccc", 2176), L(3, "dddd", 4224), L(4, "eeeee", 2176), L(4, "ffffff", 30080)) with
        {
            Resized = new[] { L(1, "crypt1", 21632), L(2, "minecamp", 7552), L(2, "icecave3", 2944) }
        };

    private static ActListsSettings ToTheLastByte() => S(false, L(1, "abcdefgh", 2176), L(1, "b2345678", 2176), L(1, "x", 2176), L(2, "ijklmnop", 2176)) with
    {
        Resized = new[] { L(1, "crypt1", 19584), L(2, "burneye4", 13568) }
    };

    /// <summary>As <see cref="Cases"/>, made with actlists.py acts2.</summary>
    private static (string Name, ActListsSettings Settings, string StockMd5, string TripwiresInMd5, string TripwiresOutMd5)[] Acts1And2Cases() => new[]
    {
        ("the docks", Docks(), "1cf48526a74034a5869b445894672dfd", "d29a9914ad0c8cdbc40065175dba774e", "3ab3af7c6653c0bfd0618115472eec92"),
        ("one level in Act 2", S(false, L(2, "icy", 5248)) with { Resized = new[] { L(2, "burneye4", 10496) } },
            "3a6837b36c75eb960aeb8c22eed9e127", "24fdda8c871e47965fcc5b02f2f86e86", "3ab3af7c6653c0bfd0618115472eec92"),
        ("every act and the option", EveryAct(), "a01b74fde1c13264495302e23d55472a", "7109776d3f807e636e585d73ff1a5ea1", "39614fc71234862c9846b6117c7070d1"),
        ("a level made smaller and nothing added", S(false) with { Resized = new[] { L(1, "town", 9856) } },
            "fce54a9e615f9f37143cd76b83ec551a", "fb878074b6decf2115f38127a6a91384", "3ab3af7c6653c0bfd0618115472eec92"),
        ("the lists and names to the last byte", ToTheLastByte(), "6c13ab00d351c13448bfc40c0d7587f9", "6b76399dfa618ecfbbb47b193bf7e1bf", "3ab3af7c6653c0bfd0618115472eec92")
    };

    [Test]
    public void Acts1And2AreActlistsPys()
    {
        foreach (var (name, settings, md5, tripwiresIn, tripwiresOut) in Acts1And2Cases())
        {
            var exe = Stock();
            Assert.That(exe.ActListsProblem(settings), Is.Null, name);
            exe.SetActLists(settings);
            var (saved, bytes) = SaveAndReopen(exe, "py2-" + Tag(name));
            Assert.That(Md5(bytes), Is.EqualTo(md5), name);
            Assert.That(saved.GetActListsState(out var detail), Is.EqualTo(ActListsState.On), name + ": " + detail);
            Assert.That(Differences(bytes, _stockBytes).All(i => InActLists(i) || i >= 0x001F4F00 - FileOffset && i < 0x001F5038 - FileOffset ||
                                                                 i >= 0x002AFFF8 - FileOffset && i < 0x002B0130 - FileOffset), Is.True, name + ": nothing else changed");

            // it reads back as it was asked for, and says what each act holds
            var got = saved.GetActListsSettings();
            Assert.That((got.OwnNameAsKey, got.IsEmpty), Is.EqualTo((settings.OwnNameAsKey, false)), name);
            Assert.That(got.Levels, Is.EqualTo(settings.Levels), name);
            Assert.That(got.Resized, Is.EqualTo(settings.Resized), name + " (they are in the lists' order here)");
            var acts = saved.GetActLists();
            Assert.That(acts.Select(a => a.StockList), Is.EqualTo(new[] { false, false, false, settings.Levels.All(l => l.Act != 4) }), name);
            Assert.That(acts.Take(2).All(a => a.StretchStart == null), Is.True, name);
            Assert.That(saved.ActListsBudget(got)!.Select(b => (b.Levels, b.Sum, b.RoomUnderCap)), Is.EqualTo(acts.Select(a => (a.Count, a.Sum, a.RoomUnderCap))), name);
            Assert.That(acts.Max(a => a.Sum), Is.EqualTo(Cap), name);
            for (var k = 0; k < 4; k++)
            {
                foreach (var (e, j) in acts[k].Entries.Select((e, j) => (e, j)))
                {
                    if (j >= StockActs[k].Length)
                    {
                        Assert.That((e.Added, e.GameBlock), Is.EqualTo((true, 0)), $"{name}: {e.Name}");
                        Assert.That(settings.Levels, Does.Contain(L(k + 1, e.Name, e.Block)));
                        continue;
                    }

                    Assert.That((e.Name, e.GameBlock, e.Added), Is.EqualTo((StockActs[k][j].Name, StockActs[k][j].Block, false)), name);
                    Assert.That(e.Block, Is.EqualTo(settings.Resized.FirstOrDefault(l => l.Name == e.Name)?.Block ?? e.GameBlock), $"{name}: {e.Name}");
                }
            }

            // out again: the game's bytes, whatever the file started as
            saved.RemoveActLists();
            Assert.That(SaveAndReopen(saved, "py2-out").Bytes, Is.EqualTo(_stockBytes), name);
            var trip = FromBytes(StockWithTripwires(), "py2-trip");
            trip.SetActLists(settings);
            Assert.That(Md5(SaveAndReopen(trip, "py2-trip-in").Bytes), Is.EqualTo(tripwiresIn), name);
            trip.RemoveActLists();
            Assert.That(Md5(SaveAndReopen(trip, "py2-trip-out").Bytes), Is.EqualTo(tripwiresOut), name);
        }
    }

    [Test]
    public void TheDocksAreWhereTheHandWorkedLayoutSays()
    {
        var exe = Stock();
        exe.SetActLists(Docks());
        var (_, bytes) = SaveAndReopen(exe, "docks");
        Assert.That(new[] { 0, 4, 8, 12 }.Select(i => Word(bytes, Counts + i)), Is.EqualTo(new uint[] { 12, 19, 10, 7 }));
        Assert.That(new[] { 0, 4, 8, 12 }.Select(i => Word(bytes, Pointers + i)), Is.EqualTo(new uint[] { 0x2AFFF8, 0x2B0058, 0x208020, 0x2B0130 }));
        // Act 1's twelfth entry, its name after Act 2's nineteen, then nothing up to Act 4's list
        Assert.That((Word(bytes, 0x2B0050), Word(bytes, 0x2B0054)), Is.EqualTo((0x2B00F0u, 18432u - 2104)));
        Assert.That(Encoding.ASCII.GetString(bytes, 0x2B00F0 - FileOffset, 8), Is.EqualTo("docks1\0\0"));
        Assert.That(bytes.AsSpan(0x2B00F8 - FileOffset, 0x2B0130 - 0x2B00F8).ToArray().All(b => b == 0), Is.True);
        Assert.That(Word(bytes, 0x2AFFF8 + 4), Is.EqualTo(9856u - 2104), "the Town's");
        Assert.That(Word(bytes, 0x2AFFF8 + 12), Is.EqualTo(Word(_stockBytes, 0x2AFFF8 + 12)), "the Tavern's is the game's own word");
        // the storing function: its two inner calls go to its own helper after its end, the last word is empty
        Assert.That((Word(bytes, 0x1F4F2C), Word(bytes, 0x1F4F64)), Is.EqualTo((0x0C07D3FBu, 0x0C07D3FBu)), "jal 0x001F4FEC");
        Assert.That(Word(bytes, 0x1F5034), Is.EqualTo(0u));
        Assert.That(BgdaExecutable.ActListsStockLevels(1).Select(l => (l.Name, l.Block)), Is.EqualTo(StockActs[0]));
        Assert.That(BgdaExecutable.ActListsStockLevels(4).Select(l => (l.Name, l.Block)), Is.EqualTo(StockActs[3]));

        // from acts1 (Act 3 only) to acts2 and back
        var one = Stock();
        one.SetActLists(Delivered());
        one.SetActLists(Docks());
        Assert.That(SaveAndReopen(one, "docks-after").Bytes, Is.EqualTo(bytes));
        one.SetActLists(Delivered());
        Assert.That(Md5(SaveAndReopen(one, "docks-before").Bytes), Is.EqualTo(Cases()[0].StockMd5));

        // a level given its own size again isn't resized
        var same = Stock();
        same.SetActLists(S(false, L(3, "shells1", 6656)) with { Resized = new[] { L(1, "town", 11136), L(2, "mine1", 21632) } });
        Assert.That(Md5(SaveAndReopen(same, "docks-same").Bytes), Is.EqualTo(Cases()[0].StockMd5));
        Assert.That(same.GetActListsSettings().Resized, Is.Empty);
    }

    [Test]
    public void ItRefusesRoomItCantTake()
    {
        var arg = typeof(ArgumentException);
        ActListsSettings R(ActListsSettings s, params ActListLevel[] resized) => s with { Resized = resized };
        var cases = new (string Why, ActListsSettings Settings, string Text)[]
        {
            ("one of the game's levels made bigger", R(S(false), L(1, "town", 12800), L(1, "crypt1", 24448)), "can only be made smaller"),
            ("a level of Act 3 resized", R(S(false), L(3, "swamp2", 30080)), "Acts 1 and 2"),
            ("Act 2's level in Act 1", R(S(false), L(1, "minecamp", 4480)), "isn't one of Act 1's own levels"),
            ("a level resized twice", R(S(false), L(1, "town", 9856), L(1, "town", 9984)), "appears twice"),
            ("not a multiple of 128", R(S(false), L(1, "town", 9000)), "multiple of 128"),
            ("under 2,176", R(S(false), L(1, "town", 2048)), "under 2,176"),
            ("no act at the cap", R(S(false), L(1, "town", 9856), L(2, "minecamp", 7552)), "older save corrupted"),
            ("128 too little taken", R(S(false, L(1, "newa", 1408 + 2176)), L(1, "town", 7680)), "take 128 more from the act's other levels"),
            ("Act 2 to 21 levels", R(S(false, L(2, "newa", 2176), L(2, "newb", 2176)), L(2, "burneye4", 11392)), "at most 20"),
            ("one name more than fits", R(ToTheLastByte() with { Levels = ToTheLastByte().Levels.Append(L(1, "y", 2176)).ToList() }, L(1, "crypt1", 17408), L(2, "burneye4", 13568)), "there is room for 312")
        };
        foreach (var (why, settings, text) in cases)
        {
            AssertRefuses(Stock(), _stockBytes, settings, text, why, arg);
            var withIt = Stock();
            withIt.SetActLists(Docks());
            var (reopened, before) = SaveAndReopen(withIt, "room-in-" + Tag(why));
            AssertRefuses(reopened, before, settings, text, why + " (patch in)", arg);
        }

        // Act 3's list needs a stretch even with nothing added to it
        var all = _stockBytes;
        foreach (var c in ActListsPatch.Candidates) all = WithStretchTaken(all, Pool4.Stretches[c].Start);
        AssertRefuses(FromBytes(all, "room-taken"), all, S(false) with { Resized = new[] { L(1, "town", 9856) } }, "Act 3's list and names (72 bytes)", "every stretch taken", typeof(InvalidOperationException));
    }

    [Test]
    public void Acts1And2ChangedByHandAreUnrecognized()
    {
        var exe = Stock();
        exe.SetActLists(Docks());
        var (_, good) = SaveAndReopen(exe, "hand");
        foreach (var (why, bytes) in new (string, byte[])[]
                 {
                     ("a word of the storing function", Changed(good, (0x1F4F2C, 1))),
                     ("the game's storing function with the patch's lists", Enumerable.Range(0, 78).Aggregate((byte[])good.Clone(), (b, i) => { SetWord(b, 0x1F4F00 + 4 * i, Word(_stockBytes, 0x1F4F00 + 4 * i)); return b; })),
                     ("the patch's storing function with the game's lists", Enumerable.Range(0, 78).Aggregate((byte[])_stockBytes.Clone(), (b, i) => { SetWord(b, 0x1F4F00 + 4 * i, Word(good, 0x1F4F00 + 4 * i)); return b; })),
                     ("the empty room after the names", Changed(good, (0x2B0110, 1))),
                     ("Act 4's list", Changed(good, (0x2B0134, 1))),
                     ("a block that is too big for the act", Changed(good, (0x2B0055, 0x40))),
                     ("one of the game's levels bigger", Changed(good, (0x2AFFF8 + 5, 0x70), (0x2B0055, 0x20))),
                     ("Act 2's pointer", Changed(good, (Pointers + 4, 8))),
                     ("Act 3's pointer to the game's list", Enumerable.Range(0, 1).Aggregate((byte[])good.Clone(), (b, _) => { SetWord(b, Pointers + 8, 0x2B00E8); SetWord(b, Counts + 8, 9); return b; }))
                 })
        {
            var e = FromBytes(bytes, "hand-" + Tag(why));
            Assert.That(e.GetActListsState(out var detail), Is.EqualTo(ActListsState.Unrecognized), why);
            Assert.That(detail, Is.Not.Empty, why);
            Assert.That(e.ActListsCantGoIn(), Is.EqualTo(detail), why);
            Assert.Throws<InvalidOperationException>(() => e.RemoveActLists(), why);
            Assert.That(SaveAndReopen(e, "hand-after").Bytes, Is.EqualTo(bytes), why + ": left alone");
        }
    }

    [Test]
    public void ThePatchNotesSayWhoGaveRoom()
    {
        var before = Stock();
        before.SetActLists(Delivered());
        var after = Stock();
        after.SetActLists(Docks());
        IReadOnlyList<string> Lines(BgdaExecutable a, BgdaExecutable b) => BgdaPatchNotes.Compare(a, b).Changes.Single(c => c.Title == BgdaExecutable.ActListsName).Lines.ToList();
        Assert.That(Lines(before, after), Is.EqualTo(new[]
        {
            "Act 1: docks1, block 18432", "Act 1: town, block 11136 → 9856", "Act 1: crypt1, block 26112 → 19328", "Act 1: crypt2, block 19456 → 13312",
            "Act 1: thieves3, block 12800 → 8576"
        }));
        Assert.That(Lines(after, before)[0], Is.EqualTo("Act 1: docks1, block 18432 (taken out)"));
        Assert.That(Lines(after, before)[1], Is.EqualTo("Act 1: town, block 9856 → 11136"));
    }

    private static readonly uint[] WildWords = { 0xFFFFFFFF, 0x80000000, 0x90000000, 0xDEADBEEF, 0xFFFFFFF0, 100000, 0x7FFFFFFF, 0xFFFFFFFC };

    /// <summary>Every member that reads the file, on a file with a wild word in it: none may throw (the two documented Get... members only InvalidOperationException).</summary>
    private static string? ReadEverything(BgdaExecutable e)
    {
        try
        {
            e.GetActListsState(out _);
            e.GetLevelRowsState(out _);
            _ = e.HasActLists;
            _ = e.HasLevelRows;
            _ = e.ActListsStretches();
            _ = e.LevelRowsStretches();
            _ = e.ActListsBytes;
            _ = e.LevelRowsBytes;
            _ = e.GetLevelRowsRoom();
            _ = e.ActListsBudget(S(false, L(3, "shells1", 4096)));
            _ = e.ActListsProblem(S(false, L(3, "shells1", 4096)));
            _ = e.ActListsCantGoIn();
            _ = e.LevelRowsProblem(new List<LevelRowSetting> { LevelRowSetting.OwnRow("dwarfhse", "default", 0x00100020) });
            _ = e.LevelRowsCantGoIn();
            foreach (var read in new Action[] { () => e.GetActLists(), () => e.GetActListsSettings(), () => e.GetLevelRows(), () => e.GetLevelRowSettings() })
            {
                try { read(); }
                catch (InvalidOperationException) { }
            }

            return null;
        }
        catch (Exception x)
        {
            return x.GetType().Name + ": " + x.Message;
        }
    }

    [Test]
    public void AWildWordInTheFileGivesUnrecognizedNeverAnException()
    {
        // review R1: pointer, count, offset and N words of 0x80000000 and above, or huge, must not throw anywhere
        var stock = Stock();
        stock.SetLevelRows(new List<LevelRowSetting> { LevelRowSetting.OwnRow("dwarfhse", "default", 0x00100020), LevelRowSetting.UsingRow("a", "tavern") });
        stock.SetActLists(S(true, L(3, "shells1", 4096), L(4, "q", 2176)));
        var installed = SaveAndReopen(stock, "r1-installed").Bytes;
        var addrs = new List<int>();
        for (var k = 0; k < 4; k++)
        {
            addrs.Add(0x002B0168 + 4 * k);
            addrs.Add(0x002B0178 + 4 * k);
        }

        // ... and the same with Acts 1 and 2 written anew
        var both = Stock();
        both.SetActLists(EveryAct());
        var packed = SaveAndReopen(both, "r1-packed").Bytes;
        for (var va = 0x001F4F00; va < 0x001F5038; va += 32) addrs.Add(va);
        for (var va = 0x002B0050; va < 0x002B0130; va += 12) addrs.Add(va);

        var acts = FromBytes(installed, "r1-acts").GetActLists();
        foreach (var a in acts.Where(a => !a.StockList))
            for (var j = 0; j < a.Count * 2; j++) addrs.Add(a.ListAt + 4 * j);
        foreach (var at in new[] { 0x00208020, 0x001966DC, 0x001E1098 })
            for (var j = 0; j < 8; j++) addrs.Add(at + 4 * j);
        for (var j = 0; j < 19; j++) addrs.Add(0x001D49E0 + 4 * j);
        addrs.Add(0x001828D8);
        for (var r = 0; r < 46; r += 9) addrs.Add(0x002AB2D8 + 56 * r);
        foreach (var at in new[] { 0x00207EE0, 0x002084E0, 0x00207F60, 0x00208380 })
            for (var j = 0; j < 12; j++) addrs.Add(at + 4 * j);
        addrs.Add(0x002AFFF8);
        addrs.Add(0x002B0050);
        var bad = new List<string>();
        var n = 0;
        foreach (var (what, baseBytes) in new[] { ("stock", _stockBytes), ("installed", installed), ("Acts 1 and 2 changed", packed) })
            foreach (var at in addrs.Distinct())
                foreach (var w in WildWords)
                {
                    var c = (byte[])baseBytes.Clone();
                    SetWord(c, at, w);
                    var e = FromBytes(c, "r1-" + (n++ % 4));
                    if (ReadEverything(e) is { } problem) bad.Add($"{what}: word 0x{w:X8} at 0x{at:X8} -> {problem}");
                }

        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(10)));
        Assert.That(n, Is.GreaterThan(1000));
    }

    [Test]
    public void TheReviewersThreeWildWordsAreUnrecognizedWithASentence()
    {
        foreach (var (what, va, word) in new[] { ("a pointer of 0x90000000 in Act 3", 0x002B0178 + 8, 0x90000000u), ("a pointer of 0xFFFFFFF0 in Act 4", 0x002B0178 + 12, 0xFFFFFFF0u), ("a count of 0xFFFFFFFF", 0x002B0168, 0xFFFFFFFFu), ("a count of 100,000", 0x002B0168 + 4, 100000u) })
        {
            var e = FromBytes(WithWords((va, word)), "r1-three");
            Assert.That(e.GetActListsState(out var detail), Is.EqualTo(ActListsState.Unrecognized), what);
            Assert.That(detail, Is.Not.Empty, what);
            Assert.That(ReadEverything(e), Is.Null, what);
        }

        // a name pointer of 0xDEADBEEF in the list Act 1 has in the stock file
        var name = FromBytes(WithWords((0x002AFFF8, 0xDEADBEEFu)), "r1-name");
        Assert.That(name.GetActListsState(out var d), Is.EqualTo(ActListsState.Unrecognized));
        Assert.That(d, Does.Contain("outside the file"));
    }
}
