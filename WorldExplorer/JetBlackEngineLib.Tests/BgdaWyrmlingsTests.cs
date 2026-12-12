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
/// White Dragon Wyrmlings (BgdaExecutable.Wyrmlings.cs) on the stock PAL executable in Test_files (skipped when it is not
/// present): what WorldExplorer writes is wyrmling.py's (version 2, wyrmlings test 2's, played in the game on 12 December
/// 2026), taking it out gives the game's bytes back, a test build's tripwires count as free, it shares the third pool with the
/// spiders and the Champions, every other patch leaves it alone and it leaves them, a Dragon's scale= is read as the game
/// reads it, and the level budget counts a Dragon's four hit zones.
/// </summary>
[TestFixture]
public class BgdaWyrmlingsTests
{
    /// <summary>The stock executable with the wyrmlings, as wyrmling.py writes it (make_worldexplorer_wyrmlings.py's
    /// StockWyrmlingsMd5).</summary>
    private const string StockWyrmlingsMd5 = "ab082ccedfb86e1195235658df23bf34";

    /// <summary>pool3.py's tripwire file with the wyrmlings (TripwiresWyrmlingsMd5).</summary>
    private const string TripwiresWyrmlingsMd5 = "3583e31838b3b970d1a14ec5c1fab0e5";

    /// <summary>The stock executable with the spiders (version 3), the Champions and the wyrmlings, in any order: wyrmling.py on
    /// BgdaChampionsTests' SpidersChampionsMd5 file.</summary>
    private const string AllThreeMd5 = "52f447f5705a1a503bc4b664390249f0";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaWyrmlingsTests-" + Guid.NewGuid().ToString("N"));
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

    private static bool InWyrmlings(int i) =>
        WyrmlingPatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        WyrmlingPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset);

    /// <summary>True when every byte of the file outside the wyrmlings' hooks and stretches is as in <paramref name="other"/>.</summary>
    private static bool OnlyWyrmlingsDiffer(byte[] a, byte[] other) => Differences(a, other).All(InWyrmlings);

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetWyrmlingsState(out var detail), Is.EqualTo(WyrmlingsState.Off), detail);
        Assert.That(detail, Does.Contain("every Dragon is Ciraxis"));
        Assert.That(exe.HasWyrmlings, Is.False);
        Assert.That(exe.WyrmlingsCantGoIn(), Is.Null);
        foreach (var (va, game, _, what) in WyrmlingPatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
        foreach (var (start, _, _) in WyrmlingPatch.Stretches)
            Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), $"0x{start:X8}");
    }

    [Test]
    public void ItsStretchesAndHooksAreNoOtherPatchs()
    {
        Assert.That(WyrmlingPatch.Stretches.Length, Is.EqualTo(22));
        Assert.That(BgdaExecutable.WyrmlingsStretches, Is.EqualTo(22));
        Assert.That(BgdaExecutable.WyrmlingsBytes, Is.EqualTo(1268));
        Assert.That(BgdaExecutable.WyrmlingsStretchStarts, Is.EqualTo(WyrmlingPatch.Stretches.Select(s => s.Start).ToList()));
        foreach (var (start, end, b64) in WyrmlingPatch.Stretches)
        {
            Assert.That(Pool3.Stretches.Any(p => p.Start == start && p.End == end), Is.True, $"0x{start:X8} is a whole stretch");
            Assert.That(Convert.FromBase64String(b64).Length, Is.EqualTo(end - start), $"0x{start:X8} written whole");
        }

        // no spider version's stretch, no Champions' stretch
        var others = SpiderPatch.Stretches.Select(s => s.Start).Concat(SpiderPatch.V2Stretches.Select(s => s.Start))
            .Concat(SpiderPatch.V1Stretches.Select(s => s.Start)).Concat(ChampionPatch.Stretches.Select(s => s.Start)).ToHashSet();
        Assert.That(WyrmlingPatch.Stretches.Where(s => others.Contains(s.Start)), Is.Empty);

        // 38 words of the game's code, none any other patch writes, and none the feats patch checks
        Assert.That(WyrmlingPatch.Hooks.Length, Is.EqualTo(38));
        Assert.That(WyrmlingPatch.Hooks.Select(h => h.Va).Distinct().Count(), Is.EqualTo(38));
        var hooked = SpiderPatch.Hooks.Select(h => h.Va).Concat(SpiderPatch.V2Hooks.Select(h => h.Va))
            .Concat(SpiderPatch.V1Hooks.Select(h => h.Va)).Concat(ChampionPatch.Hooks.Select(h => h.Va))
            .Concat(ShadowPatch.Hooks.Select(h => h.Va)).Concat(MiniBeholderPatch.Hooks.Select(h => h.Va))
            .Concat(FeatPatch.Hooks.Select(h => h.Va)).Concat(FeatPatch.Checks.Select(c => c.Va)).ToHashSet();
        Assert.That(WyrmlingPatch.Hooks.Where(h => hooked.Contains(h.Va)).Select(h => $"0x{h.Va:X8}"), Is.Empty);

        // Aggressive Bosses' three words in the dragon's code are among the feats', not the wyrmlings'
        foreach (var va in new[] { 0x001D060C, 0x001D0830, 0x001D0C00 })
        {
            Assert.That(FeatPatch.Hooks.Any(h => h.Va == va), Is.True, $"0x{va:X8} is the feats'");
            Assert.That(WyrmlingPatch.Hooks.Any(h => h.Va == va), Is.False);
        }
    }

    [Test]
    public void TheDataIsWhatTheConstantsSay()
    {
        var data = Convert.FromBase64String(WyrmlingPatch.Stretches.Single(s => s.Start <= WyrmlingPatch.DataVa &&
                                                                                 WyrmlingPatch.DataVa < s.End).Base64);
        var at = WyrmlingPatch.DataVa - WyrmlingPatch.Stretches.Single(s => s.Start <= WyrmlingPatch.DataVa &&
                                                                         WyrmlingPatch.DataVa < s.End).Start;
        Assert.That(Encoding.ASCII.GetString(data, at, 4), Is.EqualTo(WyrmlingPatch.Mark));
        Assert.That(BitConverter.ToInt32(data, at + WyrmlingPatch.VersionAt), Is.EqualTo(WyrmlingPatch.Version));
        Assert.That(Encoding.ASCII.GetString(data, at + WyrmlingPatch.KeyAt, 6), Is.EqualTo(WyrmlingPatch.Key + "\0"));
        Assert.That(WyrmlingPatch.Version, Is.EqualTo(2));
        Assert.That(BgdaExecutable.WyrmlingsVersion, Is.EqualTo(2));

        // the level editor's rule is the patch's
        Assert.That(LevelObjects.DragonClass, Is.EqualTo(WyrmlingPatch.ClassName));
        Assert.That(LevelObjects.BeholderScaleKey, Is.EqualTo(WyrmlingPatch.Key));
        Assert.That(LevelObjects.WyrmlingScaleMin, Is.EqualTo(WyrmlingPatch.ScaleMin));
        Assert.That(LevelObjects.WyrmlingScaleMax, Is.EqualTo(WyrmlingPatch.ScaleMax));
        Assert.That(LevelObjects.CiraxisScale, Is.EqualTo(WyrmlingPatch.CiraxisScale));
        Assert.That(BgdaObjectClasses.Find(LevelObjects.DragonClass), Is.Not.Null);
    }

    [Test]
    public void PuttingItInIsWhatWyrmlingPyWrites()
    {
        var exe = Stock();
        exe.SetWyrmlings(true);
        var (saved, bytes) = SaveAndReopen(exe, "wyrmlings");
        Assert.That(Md5(bytes), Is.EqualTo(StockWyrmlingsMd5));
        Assert.That(saved.GetWyrmlingsState(out var detail), Is.EqualTo(WyrmlingsState.On), detail);
        Assert.That(detail, Does.Contain("version 2").And.Contain("scale="));
        Assert.That(saved.HasWyrmlings, Is.True);
        Assert.That(saved.WyrmlingsCantGoIn(), Is.Null);
        Assert.That(OnlyWyrmlingsDiffer(bytes, _stockBytes), Is.True);
        Assert.That(bytes[(WyrmlingPatch.DataVa - FileOffset)..(WyrmlingPatch.DataVa - FileOffset + 8)],
            Is.EqualTo(new byte[] { (byte)'W', (byte)'Y', (byte)'R', (byte)'M', 2, 0, 0, 0 }));
        foreach (var (va, _, patched, what) in WyrmlingPatch.Hooks) Assert.That(Word(bytes, va), Is.EqualTo(patched), what);
        Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.Off), "the spiders are as they were");
        Assert.That(saved.GetChampionsState(), Is.EqualTo(ChampionsState.Off), "the Champions are as they were");

        // again changes nothing
        saved.SetWyrmlings(true);
        Assert.That(Md5(SaveAndReopen(saved, "wyrmlings-again").Bytes), Is.EqualTo(StockWyrmlingsMd5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetWyrmlings(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.SetWyrmlings(false);
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.Off));

        // taking out a file without it changes nothing
        outAgain.RemoveWyrmlings();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in WyrmlingPatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, 0x0BADC0DE); // something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetWyrmlingsState(out var detail), Is.EqualTo(WyrmlingsState.Unrecognized), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(exe.WyrmlingsCantGoIn(), Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetWyrmlings(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetWyrmlings(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code, test 1's version or a later one: Unrecognized too
        var marked = Stock();
        marked.SetWyrmlings(true);
        var (saved, markedBytes) = SaveAndReopen(marked, "marked");
        var code = WyrmlingPatch.Stretches.First(s => !(s.Start <= WyrmlingPatch.DataVa && WyrmlingPatch.DataVa < s.End)).Start;
        var changed = (byte[])markedBytes.Clone();
        SetWord(changed, code, Word(changed, code) ^ 1);
        Assert.That(FromBytes(changed, "marked-changed").GetWyrmlingsState(out var other), Is.EqualTo(WyrmlingsState.Unrecognized));
        Assert.That(other, Does.Contain("mark"));
        var hookBack = (byte[])markedBytes.Clone();
        SetWord(hookBack, WyrmlingPatch.Hooks[5].Va, WyrmlingPatch.Hooks[5].Game); // the mark and its code, one hook the game's
        Assert.That(FromBytes(hookBack, "marked-hook").GetWyrmlingsState(out var half), Is.EqualTo(WyrmlingsState.Unrecognized));
        Assert.That(half, Does.Contain("hooks aren't what WorldExplorer writes"));
        var version1 = (byte[])markedBytes.Clone();
        SetWord(version1, WyrmlingPatch.DataVa + WyrmlingPatch.VersionAt, 1);
        var test1 = FromBytes(version1, "version1");
        Assert.That(test1.GetWyrmlingsState(out var earlier), Is.EqualTo(WyrmlingsState.Unrecognized));
        Assert.That(earlier, Does.Contain("test version 1").And.Contain("without the wyrmlings"));
        Assert.That(() => test1.SetWyrmlings(false), Throws.InvalidOperationException);
        var version3 = (byte[])markedBytes.Clone();
        SetWord(version3, WyrmlingPatch.DataVa + WyrmlingPatch.VersionAt, 3);
        Assert.That(FromBytes(version3, "version3").GetWyrmlingsState(out var later), Is.EqualTo(WyrmlingsState.Unrecognized));
        Assert.That(later, Does.Contain("mark"));
        Assert.That(saved.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
    }

    [Test]
    public void SomethingElseInItsStretchesKeepsItOut()
    {
        foreach (var (start, end, _) in WyrmlingPatch.Stretches)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, start + 4, Word(bytes, start + 4) ^ 0x00010000); // another patch's code
            var exe = FromBytes(bytes, "stretch");
            Assert.That(exe.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.Off), "its hooks are the game's");
            Assert.That(exe.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Other));
            Assert.That(exe.WyrmlingsCantGoIn(), Does.Contain($"0x{start:X8}"));
            Assert.That(() => exe.SetWyrmlings(true), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
            Assert.That(exe.SpidersCantGoIn(), Is.Null, "not one of the spiders' stretches");
            Assert.That(exe.ChampionsCantGoIn(), Is.Null, "not one of the Champions' stretches");
        }
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        var tripwires = (byte[])_stockBytes.Clone();
        foreach (var (start, _, _) in Pool3.Stretches) BgdaExecutable.Pool3Tripwire(start).CopyTo(tripwires, start - FileOffset);
        var exe = FromBytes(tripwires, "tripwires");
        Assert.That(exe.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.Off));
        Assert.That(exe.WyrmlingsCantGoIn(), Is.Null);
        exe.SetWyrmlings(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(Md5(savedBytes), Is.EqualTo(TripwiresWyrmlingsMd5), "wyrmling.py on the tripwire file");
        Assert.That(saved.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        foreach (var (start, _, _) in Pool3.Stretches.Where(p => WyrmlingPatch.Stretches.All(s => s.Start != p.Start)))
            Assert.That(saved.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Tripwire), $"0x{start:X8} keeps its tripwires");
        saved.SetWyrmlings(false);
        var (outAgain, outBytes) = SaveAndReopen(saved, "tripwires-out");
        foreach (var (start, _, _) in WyrmlingPatch.Stretches)
            Assert.That(outAgain.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), "the game's own code back in its stretches");
        Assert.That(Differences(outBytes, tripwires).All(i => WyrmlingPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset)),
            Is.True, "everything else as the tripwire file");
    }

    // ─────────────────────────────── with the spiders, the Champions and the other patches ───────────────────────────────

    [Test]
    public void TheSpidersTheChampionsAndTheWyrmlingsShareThePool()
    {
        // all three, in each of the six orders: the same file, wyrmling.py's on the spiders' and the Champions' file
        var setters = new (string Name, Action<BgdaExecutable> Set)[]
        {
            ("spiders", e => e.SetSpiders(true)), ("champions", e => e.SetChampions(true)), ("wyrmlings", e => e.SetWyrmlings(true))
        };
        byte[]? all = null;
        foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } })
        {
            var exe = Stock();
            foreach (var i in order)
            {
                var name = setters[i].Name;
                Assert.That(name == "spiders" ? exe.SpidersCantGoIn() : name == "champions" ? exe.ChampionsCantGoIn() : exe.WyrmlingsCantGoIn(),
                    Is.Null, $"{name} after {string.Join(", ", order.TakeWhile(j => j != i).Select(j => setters[j].Name))}");
                setters[i].Set(exe);
            }

            var (saved, bytes) = SaveAndReopen(exe, "all-" + string.Join("", order));
            Assert.That(Md5(bytes), Is.EqualTo(AllThreeMd5), string.Join(", ", order.Select(i => setters[i].Name)));
            Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.On));
            Assert.That(saved.GetChampionsState(), Is.EqualTo(ChampionsState.On));
            Assert.That(saved.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
            all = bytes;
        }

        // each out leaves the other two
        var noWyrmlings = FromBytes(all!, "all-1");
        noWyrmlings.SetWyrmlings(false);
        var (spidersChampions, scBytes) = SaveAndReopen(noWyrmlings, "no-wyrmlings");
        Assert.That(spidersChampions.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(spidersChampions.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(OnlyWyrmlingsDiffer(scBytes, all!), Is.True);
        foreach (var (start, _, _) in WyrmlingPatch.Stretches)
            Assert.That(spidersChampions.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game));
        var noSpiders = FromBytes(all!, "all-2");
        noSpiders.SetSpiders(false);
        noSpiders.SetChampions(false);
        Assert.That(Md5(SaveAndReopen(noSpiders, "wyrmlings-only").Bytes), Is.EqualTo(StockWyrmlingsMd5));

        // test 2's spiders (version 2) with the wyrmlings in: brought up to date, the wyrmlings kept
        var v2 = (byte[])_stockBytes.Clone();
        foreach (var (start, _, b64) in SpiderPatch.V2Stretches) Convert.FromBase64String(b64).CopyTo(v2, start - FileOffset);
        foreach (var (va, _, patched) in SpiderPatch.V2Hooks) SetWord(v2, va, patched);
        var test2 = FromBytes(v2, "v2");
        Assert.That(test2.WyrmlingsCantGoIn(), Is.Null, "test 2's spiders leave the wyrmlings room");
        test2.SetWyrmlings(true);
        test2.SetChampions(true);
        Assert.That(test2.GetSpidersState(), Is.EqualTo(SpidersState.Outdated));
        test2.SetSpiders(true);
        Assert.That(Md5(SaveAndReopen(test2, "v2-all").Bytes), Is.EqualTo(AllThreeMd5));
    }

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    private static string States(BgdaExecutable exe) =>
        $"3P {exe.GetThreePlayerState()} feats {exe.GetBorrowedSpellsState()} ai {exe.GetEnemyAi()} mini {exe.GetMiniBeholdersState()} " +
        $"cats {exe.GetFriendlyCatsState(out _)} wich {exe.GetWisdomCharismaState(out _)} who {exe.GetWhoMayUseState(out _)} " +
        $"itemprop {exe.GetItemPropFixState()} corrosive {exe.GetCorrosiveState()} spiders {exe.GetSpidersState()} " +
        $"champions {exe.GetChampionsState()} shadows {exe.GetShadowsState()} models {exe.GetModelTableState()}";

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
            exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts); // Aggressive Bosses' hooks in the dragon's code too
            exe.SetMiniBeholders(true);
            exe.SetFriendlyCats(true);
            exe.SetWisdomCharisma(true);
            exe.SetWhoMayUse(true);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
            exe.SetSpiders(true);
            exe.SetChampions(true);
            exe.SetShadows(true);
        }

        // the others first, then the wyrmlings
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetWyrmlingsState(out var detail), Is.EqualTo(WyrmlingsState.Off), "no other patch touches its hooks: " + detail);
        foreach (var (start, _, _) in WyrmlingPatch.Stretches)
            Assert.That(others.Pool3StretchHolds(start), Is.EqualTo(Pool3Holds.Game), $"no other patch writes in 0x{start:X8}");
        var states = States(others);
        others.SetWyrmlings(true);
        var (wyrmlingsLast, wyrmlingsLastBytes) = SaveAndReopen(others, "others-wyrmlings");
        Assert.That(wyrmlingsLast.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        Assert.That(States(wyrmlingsLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlyWyrmlingsDiffer(wyrmlingsLastBytes, othersBytes), Is.True);

        // the wyrmlings first, then the others: the same file
        var second = Stock();
        second.SetWyrmlings(true);
        AllTheOthers(second);
        var (wyrmlingsFirst, wyrmlingsFirstBytes) = SaveAndReopen(second, "wyrmlings-others");
        Assert.That(wyrmlingsFirst.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        Assert.That(wyrmlingsFirstBytes, Is.EqualTo(wyrmlingsLastBytes));

        // the feats out and in again (Aggressive Bosses' words beside its hooks), three players off and on again, and a model
        // added (the model table moves) keep it
        wyrmlingsFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>(), 0);
        Assert.That(wyrmlingsFirst.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        wyrmlingsFirst.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        Assert.That(wyrmlingsFirst.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        wyrmlingsFirst.DisableThreePlayers();
        Assert.That(wyrmlingsFirst.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        wyrmlingsFirst.EnableThreePlayers();
        Assert.That(wyrmlingsFirst.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        Assert.That(wyrmlingsFirst.ModelTableMoveProblem(), Is.Null);
        wyrmlingsFirst.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(wyrmlingsFirst.GetModelTableState(), Is.EqualTo(ModelTableState.Moved));
        Assert.That(wyrmlingsFirst.GetWyrmlingsState(), Is.EqualTo(WyrmlingsState.On));
        Assert.That(wyrmlingsFirst.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(wyrmlingsFirst.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(wyrmlingsFirst.GetShadowsState(), Is.EqualTo(ShadowsState.On));

        // taking it out leaves the others' file
        wyrmlingsLast.SetWyrmlings(false);
        Assert.That(SaveAndReopen(wyrmlingsLast, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    [Test]
    public void ThePatchNotesListIt()
    {
        var stock = Stock();
        var with = Stock();
        with.SetWyrmlings(true);
        var (saved, _) = SaveAndReopen(with, "notes");
        var feature = BgdaPatchNotes.Compare(stock, saved).Features.Single(f => f.Name == BgdaExecutable.WyrmlingsCardName);
        Assert.That(feature.Changed && !feature.OnBefore && feature.OnAfter, Is.True, $"{feature.Before} -> {feature.After}");
    }

    // ─────────────────────────────── a Dragon's scale= ───────────────────────────────

    [TestCase(new string[0], null, null)]
    [TestCase(new[] { "callName=Ciraxis", "wait=2" }, null, null)]
    [TestCase(new[] { "scale=0" }, 0, null)]
    [TestCase(new[] { "scale=-5" }, -5, null)]
    [TestCase(new[] { "scale=100" }, 100, null)]
    [TestCase(new[] { "scale=100x" }, 100, null)]
    [TestCase(new[] { "scale=abc" }, 0, null)]
    [TestCase(new[] { "Scale=33" }, null, null)]
    [TestCase(new[] { "scale =33" }, null, null)]
    [TestCase(new[] { "scales=33" }, null, null)]
    [TestCase(new[] { "scale=33" }, 33, 33)]
    [TestCase(new[] { "scale= 60" }, 60, 60)]
    [TestCase(new[] { "scale=+40" }, 40, 40)]
    [TestCase(new[] { "scale=5" }, 5, 10)]
    [TestCase(new[] { "scale=99" }, 99, 99)]
    [TestCase(new[] { "scale=101" }, 101, 101)]
    [TestCase(new[] { "scale=400" }, 400, 300)]
    [TestCase(new[] { "callName=wyrm1", "scale=33" }, 33, 33)]
    [TestCase(new[] { "scale=0", "scale=33" }, 0, null)]
    public void ScaleIsReadAsTheGameReadsIt(string[] properties, int? value, int? scale)
    {
        // wyrmling.py's emulation tests read these with the game's own atoi: 5 counts as 10, 400 as 300, "+40" and " 60" read
        Assert.That(LevelObjects.DragonScaleValue(properties), Is.EqualTo(value));
        Assert.That(LevelObjects.WyrmlingScale(LevelObjects.DragonScaleValue(properties)), Is.EqualTo(scale));
        Assert.That(BgdaExecutable.DescribeDragon(properties, true).Scale, Is.EqualTo(scale));
    }

    [TestCase(33, 163, 3, 6, 9)]
    [TestCase(10, 15, 1, 2, 3)]
    [TestCase(25, 94, 3, 6, 9)]
    [TestCase(50, 375, 5, 10, 15)]
    [TestCase(75, 844, 8, 16, 24)]
    [TestCase(99, 1470, 10, 20, 30)]
    [TestCase(150, 3375, 15, 30, 45)]
    [TestCase(300, 13500, 30, 60, 90)]
    public void ItsNumbersAreThePatchs(int scale, int health, int damage, int boulderMin, int boulderMax)
    {
        // as wyrmling.py's emulation tests found them (1500 health on Normal with one player; 10 x k + 0.5, truncated)
        var st = BgdaExecutable.WyrmlingStatsFor(scale);
        Assert.That(st.Scale, Is.EqualTo(scale));
        Assert.That(st.Health, Is.EqualTo(health));
        Assert.That(st.Damage, Is.EqualTo(damage));
        Assert.That(st.BoulderMin, Is.EqualTo(boulderMin));
        Assert.That(st.BoulderMax, Is.EqualTo(boulderMax));
        Assert.That(st.Share, Is.EqualTo(scale * scale / 10000.0).Within(1e-5));
    }

    [Test]
    public void OnlyAWyrmlingsScaleHasNumbers()
    {
        foreach (var scale in new[] { 0, 9, 100, 301, -1 })
            Assert.That(() => BgdaExecutable.WyrmlingStatsFor(scale), Throws.TypeOf<ArgumentOutOfRangeException>(), $"{scale}");
    }

    [Test]
    public void ThePresetAndWhatTheGameDoesNotRead()
    {
        Assert.That(LevelObjects.WyrmlingPreset, Is.EqualTo("scale=33"));
        Assert.That(LevelObjects.WyrmlingScale(LevelObjects.DragonScaleValue(new[] { LevelObjects.WyrmlingPreset })), Is.EqualTo(33));
        Assert.That(LevelObjects.IsDragonClass("Dragon"), Is.True);
        Assert.That(LevelObjects.IsDragonClass("DragonBody"), Is.False);
        Assert.That(LevelObjects.DragonScaleUnread(new[] { "scale=33" }), Is.Empty);
        Assert.That(LevelObjects.DragonScaleUnread(new[] { "Scale=33" }).Single(), Does.Contain("scale= exactly"));
        Assert.That(LevelObjects.DragonScaleUnread(new[] { "scale = 33" }).Single(), Does.Contain("scale= exactly"));
        Assert.That(LevelObjects.DragonScaleUnread(new[] { "scale=big" }).Single(), Does.Contain("Ciraxis himself"));
        Assert.That(LevelObjects.DragonScaleUnread(new[] { "scale=33", "scale=50" }).Single(), Does.Contain("Only the first"));

        // the Beholder's are as they were
        Assert.That(LevelObjects.BeholderScaleUnread(new[] { "scale=big" }).Single(), Does.Contain("Xantam himself"));
    }

    [Test]
    public void TheNoteSaysWhatItIs()
    {
        // a wyrmling, with the patch in
        var wyrm = BgdaExecutable.DescribeDragon(new[] { "scale=33" }, true);
        Assert.That(wyrm.Scale, Is.EqualTo(33));
        Assert.That(wyrm.Problems, Is.Empty);
        Assert.That(wyrm.Note, Does.Contain("33% of Ciraxis's size").And.Contain("163 health").And.Contain("claw and wing gust of 3")
            .And.Contain("6 to 9").And.Contain("ICECAVE3's exit"));

        // clamped
        Assert.That(BgdaExecutable.DescribeDragon(new[] { "scale=5" }, true).Note, Does.Contain("counts as 10, the least"));
        Assert.That(BgdaExecutable.DescribeDragon(new[] { "scale=500" }, true).Note, Does.Contain("counts as 300, the most"));

        // without the patch: Ciraxis, and why
        var off = BgdaExecutable.DescribeDragon(new[] { "scale=33" }, false);
        Assert.That(off.Problems.First(), Does.Contain(BgdaExecutable.WyrmlingsCardName).And.Contain("Ciraxis himself"));

        // no executable to say
        Assert.That(BgdaExecutable.DescribeDragon(new[] { "scale=33" }, null).Note, Does.Contain("It needs " + BgdaExecutable.WyrmlingsCardName));

        // Ciraxis
        var ciraxis = BgdaExecutable.DescribeDragon(new[] { "callName=Ciraxis", "wait=2" }, true);
        Assert.That(ciraxis.Scale, Is.Null);
        Assert.That(ciraxis.Problems, Is.Empty);
        Assert.That(ciraxis.Note, Does.StartWith("Ciraxis himself").And.Contain(LevelObjects.WyrmlingPreset));
        Assert.That(BgdaExecutable.DescribeDragon(new[] { "scale=100" }, true).Note, Does.Contain("his own size"));
        Assert.That(BgdaExecutable.DescribeDragon(new[] { "scale=-2" }, true).Note, Does.Contain("scale=-2 isn't a size"));
        Assert.That(BgdaExecutable.DescribeDragon(new[] { "Scale=33" }, true).Problems.Single(), Does.Contain("scale= exactly"));

        // against the executables
        var stock = Stock();
        Assert.That(stock.CheckDragon(new[] { "scale=33" }).Problems.First(), Does.Contain("doesn't have"));
        stock.SetWyrmlings(true);
        var (withIt, withBytes) = SaveAndReopen(stock, "note");
        Assert.That(withIt.CheckDragon(new[] { "scale=33" }).Problems, Is.Empty);
        var test1 = (byte[])withBytes.Clone();
        SetWord(test1, WyrmlingPatch.DataVa + WyrmlingPatch.VersionAt, 1);
        var odd = FromBytes(test1, "note-v1").CheckDragon(new[] { "scale=33" });
        Assert.That(odd.Problems.First(), Does.Contain("test version 1").And.Contain("Unless that code is the wyrmlings patch"));
        Assert.That(FromBytes(test1, "note-v1b").CheckDragon(Array.Empty<string>()).Problems, Is.Empty, "Ciraxis needs no patch");
    }

    [Test]
    public void TheSentencesSayTheNumbers()
    {
        Assert.That(BgdaExecutable.WyrmlingAtThirdText, Does.Contain("163 health").And.Contain("(Ciraxis 1,500)")
            .And.Contain("10.9% of his XP").And.Contain("claw and wing gust of 3 (his 10)").And.Contain("6 to 9 (his 20 to 30)"));
        Assert.That(BgdaExecutable.WyrmlingEveryText, Does.StartWith("A wyrmling").And.Contain("Aggressive Bosses leaves it alone"));
    }

    // ─────────────────────────────── the level budget ───────────────────────────────

    [Test]
    public void TheBudgetCountsADragonsHitZones()
    {
        var dragon = BgdaObjectClasses.Find(LevelObjects.DragonClass)!;
        Assert.That(dragon.Parts, Is.EqualTo(4));
        Assert.That(BgdaLevelBudget.PoolFor(dragon.PartSize), Is.EqualTo(BgdaPool.Medium), "a DragonBody (0x2A0) in the 768-byte pool");
        Assert.That(BgdaObjectClasses.All.Where(c => c.Parts > 0).Select(c => c.Name), Is.EqualTo(new[] { "Dragon" }));
        var one = BgdaLevelBudget.CountSlots(new[] { "Dragon" }, players: 0);
        Assert.That((one.Small, one.Medium, one.Large, one.NotCreated), Is.EqualTo((0, 5, 0, 0)));
        var four = BgdaLevelBudget.CountSlots(Enumerable.Repeat("Dragon", 4).Append("Kobold"), players: 0);
        Assert.That(four.Medium, Is.EqualTo(21));

        // a full pool: a Dragon still made (its own slot), its hit zones spill into the 1 KB pool
        var full = BgdaLevelBudget.CountSlots(Enumerable.Repeat("Kobold", 383).Append("Dragon"), players: 0);
        Assert.That((full.Medium, full.Large, full.NotCreated), Is.EqualTo((384, 4, 0)));
    }
}
