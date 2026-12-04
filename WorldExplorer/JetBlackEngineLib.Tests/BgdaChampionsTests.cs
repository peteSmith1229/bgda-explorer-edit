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
/// Champion Monsters (BgdaExecutable.Champions.cs) on the stock PAL executable in Test_files (skipped when it is not present):
/// what WorldExplorer writes is champions.py's (version 1, Champion test 1's, played in the game on 4 December 2026), taking it
/// out gives the game's bytes back, a test build's tripwires count as free, it shares the third pool with the spiders (each in
/// stretches of its own), every other patch leaves it alone and it leaves them, and a monster's champion= is read as the game
/// reads it.
/// </summary>
[TestFixture]
public class BgdaChampionsTests
{
    /// <summary>The stock executable with the Champions, as champions.py writes it (make_worldexplorer_champions.py's
    /// StockChampionsMd5).</summary>
    private const string StockChampionsMd5 = "61857c030cff43154f970256564b6c2d";

    /// <summary>The stock executable with the spiders (version 3) and the Champions, in either order (SpidersChampionsMd5).</summary>
    private const string SpidersChampionsMd5 = "2966426ddbeff7a2195c53059695d451";

    /// <summary>pool3.py's tripwire file with the Champions (TripwiresChampionsMd5).</summary>
    private const string TripwiresChampionsMd5 = "2fc162d7961138df45f175763a03bd74";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaChampionsTests-" + Guid.NewGuid().ToString("N"));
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

    private static bool InChampions(int i) =>
        ChampionPatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        ChampionPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset);

    /// <summary>True when every byte of the file outside the Champions' hooks and stretches is as in <paramref name="other"/>.</summary>
    private static bool OnlyChampionsDiffer(byte[] a, byte[] other) => Differences(a, other).All(InChampions);

    /// <summary>The bytes of the Champions' stretches, one after another, and where each starts among them.</summary>
    private static (byte[] All, int[] Starts) Pieces()
    {
        var all = ChampionPatch.Stretches.SelectMany(s => Convert.FromBase64String(s.Base64)).ToArray();
        var starts = new int[ChampionPatch.Stretches.Length];
        for (var i = 1; i < starts.Length; i++)
            starts[i] = starts[i - 1] + ChampionPatch.Stretches[i - 1].End - ChampionPatch.Stretches[i - 1].Start;
        return (all, starts);
    }

    /// <summary>How many times <paramref name="block"/> is in the Champions' stretches (each searched by itself).</summary>
    private static int Found(byte[] block) => ChampionPatch.Stretches.Sum(s =>
    {
        var bytes = Convert.FromBase64String(s.Base64);
        return Enumerable.Range(0, Math.Max(0, bytes.Length - block.Length + 1))
            .Count(i => bytes.AsSpan(i, block.Length).SequenceEqual(block));
    });

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetChampionsState(out var detail), Is.EqualTo(ChampionsState.Off), detail);
        Assert.That(exe.HasChampions, Is.False);
        Assert.That(exe.ChampionsCantGoIn(), Is.Null);
        foreach (var (va, game, _, what) in ChampionPatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
        foreach (var (start, _, _) in ChampionPatch.Stretches)
            Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), $"0x{start:X8}");
    }

    [Test]
    public void ItsStretchesAreWholeStretchesOfTheThirdPoolNoSpidersUse()
    {
        Assert.That(ChampionPatch.Stretches.Length, Is.EqualTo(22));
        Assert.That(BgdaExecutable.ChampionsBytes, Is.EqualTo(2108));
        Assert.That(BgdaExecutable.ChampionsStretches, Is.EqualTo(22));
        var spiders = SpiderPatch.Stretches.Concat(SpiderPatch.V2Stretches).Concat(SpiderPatch.V1Stretches).Select(s => s.Start).ToHashSet();
        foreach (var (start, end, b64) in ChampionPatch.Stretches)
        {
            Assert.That(Pool3.Stretches.Any(p => p.Start == start && p.End == end), Is.True, $"0x{start:X8}");
            Assert.That(Convert.FromBase64String(b64).Length, Is.EqualTo(end - start), $"0x{start:X8} is written whole");
            Assert.That(spiders.Contains(start), Is.False, $"0x{start:X8} isn't any spider version's");
        }

        Assert.That(ChampionPatch.Stretches.Any(s => s.Start == ChampionPatch.DataVa), Is.True, "the data block is in a stretch of its own");
        Assert.That(ChampionPatch.Stretches.Select(s => s.Start).Distinct().Count(), Is.EqualTo(22));
        Assert.That(BgdaExecutable.Pool3Bytes - BgdaExecutable.SpidersBytes - BgdaExecutable.ChampionsBytes, Is.EqualTo(2328),
            "the room left in the third pool");

        // nine hooks, none of the spiders'
        Assert.That(ChampionPatch.Hooks.Length, Is.EqualTo(9));
        Assert.That(ChampionPatch.Hooks.Select(h => h.Va).Distinct().Count(), Is.EqualTo(9));
        foreach (var (va, _, _, what) in ChampionPatch.Hooks)
            Assert.That(SpiderPatch.Hooks.Any(h => h.Va == va), Is.False, what);
    }

    [Test]
    public void TheDataIsWhatTheConstantsSay()
    {
        var data = Convert.FromBase64String(ChampionPatch.Stretches.Single(s => s.Start == ChampionPatch.DataVa).Base64);
        Assert.That(Encoding.ASCII.GetString(data, 0, 4), Is.EqualTo(ChampionPatch.Mark));
        Assert.That(BitConverter.ToUInt32(data, ChampionPatch.VersionAt), Is.EqualTo((uint)ChampionPatch.Version));
        for (var d = 0; d < 4; d++)
            Assert.That(BitConverter.ToUInt16(data, ChampionPatch.ChanceAt + 2 * d), Is.EqualTo(ChampionPatch.Chance[d]));
        Assert.That(BitConverter.ToSingle(data, 0x10), Is.EqualTo(ChampionPatch.HealthFactor));
        Assert.That(BitConverter.ToSingle(data, 0x14), Is.EqualTo(ChampionPatch.ArmourFactor));
        Assert.That(BitConverter.ToSingle(data, 0x18), Is.EqualTo(ChampionPatch.XpFactor));
        Assert.That(BitConverter.ToSingle(data, 0x1C), Is.EqualTo(ChampionPatch.SizeFactor));
        Assert.That(BitConverter.ToSingle(data, 0x20), Is.EqualTo(ChampionPatch.SwiftHaste));
        Assert.That(BitConverter.ToSingle(data, 0x24), Is.EqualTo(ChampionPatch.Pulse));
        Assert.That(BitConverter.ToUInt16(data, 0x28), Is.EqualTo(ChampionPatch.Damage));
        Assert.That(BitConverter.ToUInt16(data, 0x2A), Is.EqualTo(ChampionPatch.Vampiric));
        Assert.That(BitConverter.ToUInt16(data, 0x2C), Is.EqualTo(ChampionPatch.Regenerate));
        Assert.That(BitConverter.ToUInt16(data, 0x2E), Is.EqualTo(ChampionPatch.RegenerateWait));
        Assert.That(BitConverter.ToUInt16(data, 0x30), Is.EqualTo(ChampionPatch.LootBudget));
        Assert.That(data[ChampionPatch.PowerCountAt], Is.EqualTo(ChampionPatch.RandomPowers.Length));
        Assert.That(data.Skip(ChampionPatch.PowerListAt).Take(ChampionPatch.RandomPowers.Length).Select(b => (int)b),
            Is.EqualTo(ChampionPatch.RandomPowers));
        Assert.That(Encoding.ASCII.GetString(data, ChampionPatch.KeyAt, 9), Is.EqualTo(ChampionPatch.Key + "\0"));
        Assert.That(Enumerable.Range(0, 6).Select(i => BitConverter.ToSingle(data, 0x48 + 4 * i)), Is.EqualTo(ChampionPatch.Loot));

        // the tables, each once in its stretches: the 31 kinds (u16 vtable - 0x00310000, then 0), the powers' rows and tints
        Assert.That(ChampionPatch.Kinds.Length, Is.EqualTo(31));
        Assert.That(ChampionPatch.KindVtables.Length, Is.EqualTo(31));
        var kinds = ChampionPatch.KindVtables.SelectMany(v => BitConverter.GetBytes((ushort)(v - 0x00310000))).Concat(new byte[2]).ToArray();
        Assert.That(Found(kinds), Is.EqualTo(1), "the kinds' table");
        var pow = ChampionPatch.Powers.SelectMany(p => BitConverter.GetBytes(p.Type).Concat(BitConverter.GetBytes(p.Chance))).ToArray();
        Assert.That(Found(pow), Is.EqualTo(1), "the powers' damage types and chances");
        var res = ChampionPatch.Powers.SelectMany(p => BitConverter.GetBytes(p.Resist)).ToArray();
        Assert.That(Found(res), Is.EqualTo(1), "the powers' resistances");
        var tints = ChampionPatch.Tints.SelectMany(t => new[] { t.R, t.G, t.B }).SelectMany(BitConverter.GetBytes).ToArray();
        Assert.That(Found(tints), Is.EqualTo(1), "the tints");
        Assert.That(ChampionPatch.PowerNames, Is.EqualTo(new[]
            { "Fiery", "Frost", "Shocking", "Venomous", "Swift", "Vampiric", "Regenerating", "Stoneskin" }));
        Assert.That(BgdaExecutable.ChampionPowerColours.Count, Is.EqualTo(8));
        Assert.That(BgdaExecutable.ChampionChanceText, Is.EqualTo("Easy 3%, Normal 5%, Hard 8%, Extreme 12%"));
        Assert.That(BgdaExecutable.ChampionPowerList, Does.StartWith("2 Fiery, 3 Frost").And.EndWith("9 Stoneskin"));
    }

    [Test]
    public void PuttingItInIsWhatChampionsPyWrites()
    {
        var exe = Stock();
        exe.SetChampions(true);
        var (saved, bytes) = SaveAndReopen(exe, "champions");
        Assert.That(Md5(bytes), Is.EqualTo(StockChampionsMd5));
        Assert.That(saved.GetChampionsState(out var detail), Is.EqualTo(ChampionsState.On), detail);
        Assert.That(detail, Does.Contain("version 1").And.Contain("Normal 5%"));
        Assert.That(saved.HasChampions, Is.True);
        Assert.That(saved.ChampionsCantGoIn(), Is.Null);
        Assert.That(OnlyChampionsDiffer(bytes, _stockBytes), Is.True);
        Assert.That(bytes[(ChampionPatch.DataVa - FileOffset)..(ChampionPatch.DataVa - FileOffset + 8)],
            Is.EqualTo(new byte[] { (byte)'C', (byte)'H', (byte)'M', (byte)'P', 1, 0, 0, 0 }));
        foreach (var (va, _, patched, what) in ChampionPatch.Hooks) Assert.That(Word(bytes, va), Is.EqualTo(patched), what);
        Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.Off), "the spiders are as they were");

        // again changes nothing
        saved.SetChampions(true);
        Assert.That(Md5(SaveAndReopen(saved, "champions-again").Bytes), Is.EqualTo(StockChampionsMd5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetChampions(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.SetChampions(false);
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetChampionsState(), Is.EqualTo(ChampionsState.Off));

        // taking out a file without it changes nothing
        outAgain.RemoveChampions();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in ChampionPatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, 0x0BADC0DE); // something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetChampionsState(out var detail), Is.EqualTo(ChampionsState.Unrecognized), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(exe.ChampionsCantGoIn(), Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetChampions(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetChampions(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code, or another version: Unrecognized too
        var marked = Stock();
        marked.SetChampions(true);
        var (saved, markedBytes) = SaveAndReopen(marked, "marked");
        var code = ChampionPatch.Stretches.First(s => s.Start != ChampionPatch.DataVa).Start;
        var changed = (byte[])markedBytes.Clone();
        SetWord(changed, code, Word(changed, code) ^ 1);
        Assert.That(FromBytes(changed, "marked-changed").GetChampionsState(), Is.EqualTo(ChampionsState.Unrecognized));
        var version2 = (byte[])markedBytes.Clone();
        SetWord(version2, ChampionPatch.DataVa + ChampionPatch.VersionAt, 2);
        Assert.That(FromBytes(version2, "version2").GetChampionsState(out var later), Is.EqualTo(ChampionsState.Unrecognized));
        Assert.That(later, Does.Contain("mark"));
        Assert.That(saved.GetChampionsState(), Is.EqualTo(ChampionsState.On));
    }

    [Test]
    public void SomethingElseInItsStretchesKeepsItOut()
    {
        foreach (var (start, end, _) in ChampionPatch.Stretches)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, start + 8, Word(bytes, start + 8) ^ 0x00010000); // another patch's code
            var exe = FromBytes(bytes, "stretch");
            Assert.That(exe.GetChampionsState(), Is.EqualTo(ChampionsState.Off), "its hooks are the game's");
            Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Other));
            Assert.That(exe.ChampionsCantGoIn(), Does.Contain($"0x{start:X8}"));
            Assert.That(() => exe.SetChampions(true), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
            Assert.That(exe.SpidersCantGoIn(), Is.Null, "not one of the spiders' stretches");
        }
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        var tripwires = (byte[])_stockBytes.Clone();
        foreach (var (start, _, _) in Pool3.Stretches) BgdaExecutable.Pool3Tripwire(start).CopyTo(tripwires, start - FileOffset);
        var exe = FromBytes(tripwires, "tripwires");
        Assert.That(exe.GetChampionsState(), Is.EqualTo(ChampionsState.Off));
        Assert.That(exe.ChampionsCantGoIn(), Is.Null);
        exe.SetChampions(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(Md5(savedBytes), Is.EqualTo(TripwiresChampionsMd5), "champions.py on the tripwire file");
        Assert.That(saved.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        foreach (var (start, _, _) in Pool3.Stretches.Where(p => ChampionPatch.Stretches.All(s => s.Start != p.Start)))
            Assert.That(saved.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Tripwire), $"0x{start:X8} keeps its tripwires");
        saved.SetChampions(false);
        var (outAgain, outBytes) = SaveAndReopen(saved, "tripwires-out");
        foreach (var (start, _, _) in ChampionPatch.Stretches)
            Assert.That(outAgain.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), "the game's own code back in its stretches");
        Assert.That(Differences(outBytes, tripwires).All(i => ChampionPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset)),
            Is.True, "everything else as the tripwire file");
    }

    // ─────────────────────────────── with the spiders and the other patches ───────────────────────────────

    [Test]
    public void TheSpidersAndTheChampionsShareThePool()
    {
        // the spiders, then the Champions; the Champions, then the spiders: the same file, as the scripts write it
        var spidersFirst = Stock();
        spidersFirst.SetSpiders(true);
        spidersFirst.SetChampions(true);
        var (both, bothBytes) = SaveAndReopen(spidersFirst, "spiders-champions");
        Assert.That(Md5(bothBytes), Is.EqualTo(SpidersChampionsMd5));
        var championsFirst = Stock();
        championsFirst.SetChampions(true);
        Assert.That(championsFirst.SpidersCantGoIn(), Is.Null, "the Champions leave the spiders room");
        championsFirst.SetSpiders(true);
        Assert.That(Md5(SaveAndReopen(championsFirst, "champions-spiders").Bytes), Is.EqualTo(SpidersChampionsMd5));
        Assert.That(both.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(both.GetChampionsState(), Is.EqualTo(ChampionsState.On));

        // either out leaves the other
        var noSpiders = FromBytes(bothBytes, "both-1");
        noSpiders.SetSpiders(false);
        Assert.That(Md5(SaveAndReopen(noSpiders, "no-spiders").Bytes), Is.EqualTo(StockChampionsMd5));
        var noChampions = FromBytes(bothBytes, "both-2");
        noChampions.SetChampions(false);
        var (spidersOnly, spidersOnlyBytes) = SaveAndReopen(noChampions, "no-champions");
        Assert.That(spidersOnly.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(OnlyChampionsDiffer(spidersOnlyBytes, bothBytes), Is.True);
        spidersOnly.SetSpiders(false);
        Assert.That(SaveAndReopen(spidersOnly, "neither").Bytes, Is.EqualTo(_stockBytes));

        // test 2's spiders (version 2) with the Champions in: brought up to date, the Champions kept
        var v2 = (byte[])_stockBytes.Clone();
        foreach (var (start, _, b64) in SpiderPatch.V2Stretches) Convert.FromBase64String(b64).CopyTo(v2, start - FileOffset);
        foreach (var (va, _, patched) in SpiderPatch.V2Hooks) SetWord(v2, va, patched);
        var test2 = FromBytes(v2, "v2");
        test2.SetChampions(true);
        Assert.That(test2.GetSpidersState(), Is.EqualTo(SpidersState.Outdated));
        test2.SetSpiders(true);
        Assert.That(Md5(SaveAndReopen(test2, "v2-champions").Bytes), Is.EqualTo(SpidersChampionsMd5));
    }

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    private static string States(BgdaExecutable exe) =>
        $"3P {exe.GetThreePlayerState()} feats {exe.GetBorrowedSpellsState()} mini {exe.GetMiniBeholdersState()} " +
        $"cats {exe.GetFriendlyCatsState(out _)} wich {exe.GetWisdomCharismaState(out _)} who {exe.GetWhoMayUseState(out _)} " +
        $"itemprop {exe.GetItemPropFixState()} corrosive {exe.GetCorrosiveState()} spiders {exe.GetSpidersState()} " +
        $"models {exe.GetModelTableState()}";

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
            exe.SetSpiders(true);
        }

        // the others first, then the Champions
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetChampionsState(out var detail), Is.EqualTo(ChampionsState.Off), "no other patch touches its hooks: " + detail);
        foreach (var (start, _, _) in ChampionPatch.Stretches)
            Assert.That(others.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), $"no other patch writes in 0x{start:X8}");
        var states = States(others);
        others.SetChampions(true);
        var (championsLast, championsLastBytes) = SaveAndReopen(others, "others-champions");
        Assert.That(championsLast.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(States(championsLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlyChampionsDiffer(championsLastBytes, othersBytes), Is.True);

        // the Champions first, then the others: the same file
        var second = Stock();
        second.SetChampions(true);
        AllTheOthers(second);
        var (championsFirst, championsFirstBytes) = SaveAndReopen(second, "champions-others");
        Assert.That(championsFirst.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(championsFirstBytes, Is.EqualTo(championsLastBytes));

        // three players and the feats off and on again keep it, and a model added (the model table moves)
        championsFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        championsFirst.DisableThreePlayers();
        Assert.That(championsFirst.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        championsFirst.EnableThreePlayers();
        Assert.That(championsFirst.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(championsFirst.ModelTableMoveProblem(), Is.Null);
        championsFirst.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(championsFirst.GetModelTableState(), Is.EqualTo(ModelTableState.Moved));
        Assert.That(championsFirst.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(championsFirst.GetSpidersState(), Is.EqualTo(SpidersState.On));

        // taking it out leaves the others' file
        championsLast.SetChampions(false);
        Assert.That(SaveAndReopen(championsLast, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    // ─────────────────────────────── a monster's champion= ───────────────────────────────

    [Test]
    public void TheKindsAreTheFactorysOrdinaryMonsters()
    {
        Assert.That(LevelObjects.ChampionClasses.Count, Is.EqualTo(31));
        foreach (var name in LevelObjects.ChampionClasses)
            Assert.That(BgdaObjectClasses.Find(name)?.Kind, Is.EqualTo(BgdaObjectKind.Monster), name);
        foreach (var name in new[] { "Beholder", "Dragon", "Eldrith", "GasSpore", "GhostMale", "Karne", "Lilivarra", "Sessth", "Wisp" })
            Assert.That(LevelObjects.IsChampionClass(name), Is.False, name);
        Assert.That(LevelObjects.IsChampionClass("kobold"), Is.False, "the factory compares the name exactly");
        Assert.That(BgdaObjectClasses.All.Where(c => c.Kind == BgdaObjectKind.Monster).Count(c => LevelObjects.IsChampionClass(c.Name)),
            Is.EqualTo(31));
        Assert.That(LevelObjects.ChampionClasses.Count(LevelObjects.ReadsChampion), Is.EqualTo(29));
        Assert.That(LevelObjects.ReadsChampion("GelCube"), Is.False);
        Assert.That(LevelObjects.ReadsChampion("Slime"), Is.False);
        Assert.That(LevelObjects.ReadsChampion("Kobold"), Is.True);
    }

    [TestCase(new string[0], ChampionChoice.Chance, 0)]
    [TestCase(new[] { "type=1" }, ChampionChoice.Chance, 0)]
    [TestCase(new[] { "champion=0" }, ChampionChoice.Chance, 0)]
    [TestCase(new[] { "champion=yes" }, ChampionChoice.Chance, 0)]
    [TestCase(new[] { "Champion=1" }, ChampionChoice.Chance, 0)]
    [TestCase(new[] { "champion =1" }, ChampionChoice.Chance, 0)]
    [TestCase(new[] { "champions=1" }, ChampionChoice.Chance, 0)]
    [TestCase(new[] { "champion=-1" }, ChampionChoice.Never, 0)]
    [TestCase(new[] { "champion=-9" }, ChampionChoice.Never, 0)]
    [TestCase(new[] { "champion=1" }, ChampionChoice.AnyPower, 0)]
    [TestCase(new[] { "champion=10" }, ChampionChoice.AnyPower, 0)]
    [TestCase(new[] { "champion=250" }, ChampionChoice.AnyPower, 0)]
    [TestCase(new[] { "champion=2" }, ChampionChoice.Power, 1)]
    [TestCase(new[] { "champion= 5" }, ChampionChoice.Power, 4)]
    [TestCase(new[] { "champion=6x" }, ChampionChoice.Power, 5)]
    [TestCase(new[] { "champion=9" }, ChampionChoice.Power, 8)]
    [TestCase(new[] { "champion=3", "champion=-1" }, ChampionChoice.Power, 2)]
    [TestCase(new[] { "sword=1", "champion=-1" }, ChampionChoice.Never, 0)]
    public void ChampionIsReadAsTheGameReadsIt(string[] properties, ChampionChoice choice, int power) =>
        Assert.That(LevelObjects.ChampionChoiceOf(LevelObjects.ChampionValue(properties)), Is.EqualTo((choice, power)));

    [Test]
    public void ThePresetsAndWhatTheGameDoesNotRead()
    {
        Assert.That(LevelObjects.ChampionPreset, Is.EqualTo("champion=1"));
        Assert.That(LevelObjects.ChampionPresetFor(0), Is.EqualTo("champion=1"));
        Assert.That(LevelObjects.ChampionPresetFor(1), Is.EqualTo("champion=2"));
        Assert.That(LevelObjects.ChampionPresetFor(8), Is.EqualTo("champion=9"));
        Assert.That(() => LevelObjects.ChampionPresetFor(9), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(LevelObjects.ChampionUnread(new[] { "champion=3", "type=1" }), Is.Empty);
        Assert.That(LevelObjects.ChampionUnread(new[] { "Champion=1" }).Single(), Does.Contain("champion= exactly"));
        Assert.That(LevelObjects.ChampionUnread(new[] { " champion=1" }).Single(), Does.Contain("champion= exactly"));
        Assert.That(LevelObjects.ChampionUnread(new[] { "champion=yes" }).Single(), Does.Contain("no number"));
        Assert.That(LevelObjects.ChampionUnread(new[] { "champion=2", "champion=3" }).Single(), Does.Contain("Only the first champion="));
        Assert.That(LevelObjects.MentionsChampion(new[] { "CHAMPION = 2" }), Is.True);
        Assert.That(LevelObjects.MentionsChampion(new[] { "champions=2", "sword=1" }), Is.False);
    }

    [Test]
    public void TheNoteSaysWhatItIs()
    {
        var on = Stock();
        on.SetChampions(true);
        var fiery = on.CheckChampion("Kobold", new[] { "champion=2" });
        Assert.That(fiery.CanBe, Is.True);
        Assert.That((fiery.Choice, fiery.Power), Is.EqualTo((ChampionChoice.Power, 1)));
        Assert.That(fiery.Note, Does.Contain("Always a Champion, Fiery (orange)").And.Contain("alight").And.Contain("3 times the health")
            .And.Contain("1.3 times as big").And.Contain("1.5 times the damage"));
        Assert.That(fiery.Problems, Is.Empty);
        Assert.That(on.CheckChampion("Ogre", new[] { "champion=9" }).Note, Does.Contain("Stoneskin (dull stone)"));
        var any = on.CheckChampion("Ogre", new[] { "champion=1" });
        Assert.That(any.Choice, Is.EqualTo(ChampionChoice.AnyPower));
        Assert.That(any.Note, Does.Contain("at random").And.Not.Contain("above 9"));
        Assert.That(on.CheckChampion("Ogre", new[] { "champion=12" }).Note, Does.Contain("champion=12: above 9 counts as 1"));
        var chance = on.CheckChampion("Gnoll", Array.Empty<string>());
        Assert.That(chance.Choice, Is.EqualTo(ChampionChoice.Chance));
        Assert.That(chance.Note, Does.Contain("Easy 3%, Normal 5%, Hard 8%, Extreme 12%").And.Contain("2 Fiery"));
        Assert.That(on.CheckChampion("Gnoll", new[] { "champion=-1" }).Note, Does.Contain("Never a Champion"));
        Assert.That(on.CheckChampion("Spider", new[] { "champion=6", "brood=1" }).Note, Does.Contain("Swift").And.Contain("bonuses stack"));
        Assert.That(on.CheckChampion("Kobold", new[] { "Champion=2" }).Problems.Single(), Does.Contain("champion= exactly"));

        // a GelCube or Slime: chance only
        var cube = on.CheckChampion("GelCube", new[] { "champion=2" });
        Assert.That(cube.CanBe, Is.True);
        Assert.That(cube.Choice, Is.EqualTo(ChampionChoice.Chance));
        Assert.That(cube.Problems.Single(), Does.Contain("no properties"));
        Assert.That(on.CheckChampion("Slime", Array.Empty<string>()).Problems, Is.Empty);

        // a class that can't be one
        var boss = on.CheckChampion("Beholder", new[] { "scale=50", "champion=1" });
        Assert.That(boss.CanBe, Is.False);
        Assert.That(boss.Problems.Single(), Does.Contain("never a Champion"));
        Assert.That(on.CheckChampion("Wisp", Array.Empty<string>()).Problems, Is.Empty);

        // without the patch
        var off = Stock();
        Assert.That(off.CheckChampion("Kobold", new[] { "champion=2" }).Problems.First(),
            Does.Contain("doesn't have " + BgdaExecutable.ChampionsCardName));
        Assert.That(off.CheckChampion("Kobold", Array.Empty<string>()).Problems, Is.Empty);
        Assert.That(off.CheckChampion("Kobold", Array.Empty<string>()).Note, Does.Contain("no Champions"));
        Assert.That(off.CheckChampion("Kobold", new[] { "champion=-1" }).Problems, Is.Empty);
        Assert.That(BgdaExecutable.DescribeChampion("Kobold", new[] { "champion=4" }, null).Note,
            Does.Contain("It needs " + BgdaExecutable.ChampionsCardName));

        // something else at a hook
        var hooked = (byte[])_stockBytes.Clone();
        SetWord(hooked, ChampionPatch.Hooks[0].Va, 0);
        var odd = FromBytes(hooked, "hooked");
        Assert.That(odd.CheckChampion("Kobold", new[] { "champion=4" }).Problems.First(), Does.Contain("changed by something else"));
        Assert.That(odd.CheckChampion("Kobold", Array.Empty<string>()).Problems, Is.Empty);
    }
}
