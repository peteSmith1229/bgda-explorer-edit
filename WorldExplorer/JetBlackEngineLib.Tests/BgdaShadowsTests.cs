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
/// The Shadows (BgdaExecutable.Shadows.cs) on the stock PAL executable in Test_files (skipped when it is not present): what
/// WorldExplorer writes is shadows.py's (version 1, Shadows test 1's, played in the game on 10 December 2026), taking it out
/// gives the game's bytes back, a test build's tripwires count as free, it shares the fourth pool with More shop items (whose
/// item names go round it, and are moved round it when they are where it goes), every other patch leaves it alone and it
/// leaves them, and a ghost's shadow= is read as the game reads it.
/// </summary>
[TestFixture]
public class BgdaShadowsTests
{
    /// <summary>The stock executable with the Shadows, as shadows.py writes it (make_worldexplorer_shadows.py's
    /// StockShadowsMd5).</summary>
    private const string StockShadowsMd5 = "e5cf49d7e286422e68ec30d4571b4bd4";

    /// <summary>pool4.py's tripwire file (TripwiresMd5), and with the Shadows (TripwiresShadowsMd5).</summary>
    private const string TripwiresMd5 = "7525b68ba70218f6db3fbe98d7e614b5";

    private const string TripwiresShadowsMd5 = "5af5920c892c889ab8d082c1c70ff78b";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaShadowsTests-" + Guid.NewGuid().ToString("N"));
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

    private static bool InShadows(int i) =>
        ShadowPatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        ShadowPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset);

    /// <summary>True when every byte of the file outside the Shadows' hook and stretches is as in <paramref name="other"/>.</summary>
    private static bool OnlyShadowsDiffer(byte[] a, byte[] other) => Differences(a, other).All(InShadows);

    private static byte[] Bytes(int start) => Convert.FromBase64String(ShadowPatch.Stretches.Single(s => s.Start == start).Base64);

    /// <summary>Enough extra items for their names to fill pool 4's stretches below the Shadows' first and go on into it, but
    /// few enough to fit round the Shadows.</summary>
    private static ShopExtrasSettings Some()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = true };
        s.Items[ShopStock.Bartley] = Enumerable.Range(0, 40).Select(i => $"longsword+{1 + i % 5}")
            .Concat(Enumerable.Range(0, 30).Select(i => $"chainmail+{1 + i % 3}")).ToList();
        s.Items[ShopStock.Sleyvas] = Enumerable.Range(0, 6).Select(i => $"amulet+intelligence+{1 + i % 4}").ToList();
        return s;
    }

    /// <summary>More than fits round the Shadows (BgdaShopExtrasTests' Many: 110 extra items).</summary>
    private static ShopExtrasSettings Many()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = true };
        s.Items[ShopStock.Bartley] = Enumerable.Range(0, 40).Select(i => $"longsword+{1 + i % 5}")
            .Concat(Enumerable.Range(0, 40).Select(i => $"chainmail+{1 + i % 3}")).ToList();
        s.Items[ShopStock.Sleyvas] = Enumerable.Range(0, 30).Select(i => $"amulet+intelligence+{1 + i % 4}").ToList();
        return s;
    }

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetShadowsState(out var detail), Is.EqualTo(ShadowsState.Off), detail);
        Assert.That(exe.HasShadows, Is.False);
        Assert.That(exe.ShadowsCantGoIn(), Is.Null);
        Assert.That(exe.ShadowsMoveShopNames, Is.False);
        foreach (var (va, game, _, what) in ShadowPatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
        foreach (var (start, _, _) in ShadowPatch.Stretches)
            Assert.That(exe.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Game), $"0x{start:X8}");
    }

    [Test]
    public void ItsStretchesAreWholeStretchesOfTheFourthPoolTheShopsPatchDoesNotNeed()
    {
        Assert.That(ShadowPatch.Stretches.Length, Is.EqualTo(17));
        Assert.That(BgdaExecutable.ShadowsBytes, Is.EqualTo(3220));
        Assert.That(BgdaExecutable.ShadowsStretches, Is.EqualTo(17));
        var numbers = ShadowPatch.Stretches.Select(s => Array.FindIndex(Pool4.Stretches, p => p.Start == s.Start)).ToList();
        Assert.That(numbers, Is.EqualTo(new[] { 9, 10, 11, 13, 14, 16, 17, 20, 21, 22, 24, 25, 26, 27, 29, 31, 32 }));
        foreach (var (start, end, b64) in ShadowPatch.Stretches)
        {
            Assert.That(Pool4.Stretches.Any(p => p.Start == start && p.End == end), Is.True, $"0x{start:X8}");
            Assert.That(Convert.FromBase64String(b64).Length, Is.EqualTo(end - start), $"0x{start:X8} is written whole");
            Assert.That(start is ShopExtrasPatch.CodeVa or ShopExtrasPatch.GuardVa or ShopExtrasPatch.HeaderVa, Is.False,
                "not one of the shops' patch's own stretches");
        }

        Assert.That(ShadowPatch.Stretches.Any(s => s.Start == ShadowPatch.DataVa), Is.True, "the data block is a stretch");
        Assert.That(ShadowPatch.Stretches.Any(s => s.Start == ShadowPatch.VtableVa), Is.True, "the vtable is a stretch");
        Assert.That(BgdaExecutable.Pool4Bytes - BgdaExecutable.ShadowsBytes, Is.EqualTo(2432), "the room left in the fourth pool");

        // one hook, none of the other patches'
        Assert.That(ShadowPatch.Hooks.Length, Is.EqualTo(1));
        Assert.That(ShadowPatch.Hooks[0].Va, Is.EqualTo(0x00122C08));
        Assert.That(ShadowPatch.Hooks[0].Game, Is.EqualTo(0x0C0670CEu), "jal 0x0019C338");
        Assert.That(ShadowPatch.Hooks[0].Patched >> 26, Is.EqualTo(3u), "a jal");
        var target = (int)((ShadowPatch.Hooks[0].Patched & 0x03FFFFFF) << 2);
        Assert.That(ShadowPatch.Stretches.Any(s => target >= s.Start && target < s.End && s.Start != ShadowPatch.DataVa &&
                                                   s.Start != ShadowPatch.VtableVa), Is.True, "the hook calls the patch's code");
        Assert.That(ChampionPatch.Hooks.Any(h => h.Va == ShadowPatch.Hooks[0].Va), Is.False);
        Assert.That(SpiderPatch.Hooks.Any(h => h.Va == ShadowPatch.Hooks[0].Va), Is.False);
        Assert.That(ShopExtrasPatch.Hooks.Any(h => h.Va == ShadowPatch.Hooks[0].Va), Is.False);
    }

    [Test]
    public void TheDataIsWhatTheConstantsSay()
    {
        var data = Bytes(ShadowPatch.DataVa);
        Assert.That(Encoding.ASCII.GetString(data, 0, 4), Is.EqualTo(ShadowPatch.Mark));
        Assert.That(BitConverter.ToUInt32(data, ShadowPatch.VersionAt), Is.EqualTo((uint)ShadowPatch.Version));
        Assert.That(Encoding.ASCII.GetString(data, ShadowPatch.KeyAt, 8), Is.EqualTo(ShadowPatch.Key + "\0\0"));
        Assert.That(Enumerable.Range(0, 10).Select(i => BitConverter.ToSingle(data, 0x10 + 4 * i)), Is.EqualTo(new[]
        {
            ShadowPatch.Health, ShadowPatch.ArmourClass, ShadowPatch.Damage, ShadowPatch.ToHit, ShadowPatch.Xp, ShadowPatch.Speed,
            ShadowPatch.Sight, ShadowPatch.Reach, ShadowPatch.TouchReach, ShadowPatch.Opacity
        }));
        for (var i = 0; i < 3; i++)
        {
            Assert.That(BitConverter.ToSingle(data, 0x38 + 4 * i), Is.EqualTo(ShadowPatch.Dark[i]), "dark");
            Assert.That(BitConverter.ToSingle(data, 0x44 + 4 * i), Is.EqualTo(ShadowPatch.Glow[i] - ShadowPatch.Dark[i]).Within(1e-6),
                "the glow, as what it adds to the dark");
        }

        Assert.That(Enumerable.Range(0, 9).Select(i => (int)BitConverter.ToUInt16(data, 0x50 + 2 * i)), Is.EqualTo(new[]
        {
            ShadowPatch.TouchMin, ShadowPatch.TouchSpan, ShadowPatch.BlinkMin, ShadowPatch.BlinkSpan, ShadowPatch.Fade,
            ShadowPatch.GlowFrames, ShadowPatch.PauseHit, ShadowPatch.PauseStuck, ShadowPatch.AfterBlink
        }));
        Assert.That(BitConverter.ToUInt32(data, 0x64), Is.EqualTo(8u), "the touch's kind (the game's blow)");
        Assert.That(data.Skip(0x68).All(b => b == 0), Is.True, "the rest of the stretch is nops");

        Assert.That(BgdaExecutable.ShadowTouchText, Is.EqualTo("every 0.8 to 1.6 seconds"));
        Assert.That(BgdaExecutable.ShadowEveryText, Does.Contain("within 400 of a hero").And.Contain("From 150 to 450 away")
            .And.Contain("every 4 to 6 seconds").And.Contain("1.25 times the health").And.Contain("the same damage")
            .And.Contain("1.9 times the XP"));
    }

    [Test]
    public void TheVtableIsTheGhostsWithThreeMethodsOfItsOwn()
    {
        var ghost = _stockBytes.AsSpan(ShadowPatch.GhostVtable - FileOffset, 0xA0).ToArray();
        var vt = Bytes(ShadowPatch.VtableVa);
        Assert.That(vt.Length, Is.EqualTo(0xA0));
        var changed = Enumerable.Range(0, 0xA0 / 4).Where(i => BitConverter.ToUInt32(vt, 4 * i) != BitConverter.ToUInt32(ghost, 4 * i))
            .ToList();
        Assert.That(changed.Count, Is.EqualTo(3), "its think, draw and SetState");
        foreach (var slot in changed)
        {
            var to = (int)BitConverter.ToUInt32(vt, 4 * slot);
            Assert.That(ShadowPatch.Stretches.Any(s => to >= s.Start && to < s.End && s.Start != ShadowPatch.DataVa &&
                                                       s.Start != ShadowPatch.VtableVa), Is.True, $"slot {slot} is the patch's code");
        }
    }

    [Test]
    public void PuttingItInIsWhatShadowsPyWrites()
    {
        var exe = Stock();
        exe.SetShadows(true);
        var (saved, bytes) = SaveAndReopen(exe, "shadows");
        Assert.That(Md5(bytes), Is.EqualTo(StockShadowsMd5));
        Assert.That(saved.GetShadowsState(out var detail), Is.EqualTo(ShadowsState.On), detail);
        Assert.That(detail, Does.Contain("version 1").And.Contain("shadow=1"));
        Assert.That(saved.HasShadows, Is.True);
        Assert.That(saved.ShadowsCantGoIn(), Is.Null);
        Assert.That(saved.ShadowsMoveShopNames, Is.False);
        Assert.That(OnlyShadowsDiffer(bytes, _stockBytes), Is.True);
        Assert.That(bytes[(ShadowPatch.DataVa - FileOffset)..(ShadowPatch.DataVa - FileOffset + 8)],
            Is.EqualTo(new byte[] { (byte)'S', (byte)'H', (byte)'D', (byte)'W', 1, 0, 0, 0 }));
        foreach (var (va, _, patched, what) in ShadowPatch.Hooks) Assert.That(Word(bytes, va), Is.EqualTo(patched), what);
        foreach (var (start, _, _) in ShadowPatch.Stretches)
            Assert.That(saved.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Other), $"0x{start:X8}");
        Assert.That(saved.Pool4FreeBytes, Is.EqualTo(2432));
        Assert.That(saved.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Off), "the shops are as they were");

        // again changes nothing
        saved.SetShadows(true);
        Assert.That(Md5(SaveAndReopen(saved, "shadows-again").Bytes), Is.EqualTo(StockShadowsMd5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetShadows(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.SetShadows(false);
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetShadowsState(), Is.EqualTo(ShadowsState.Off));

        // taking out a file without it changes nothing
        outAgain.RemoveShadows();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in ShadowPatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, 0x0BADC0DE); // something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetShadowsState(out var detail), Is.EqualTo(ShadowsState.Unrecognized), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(exe.ShadowsCantGoIn(), Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetShadows(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetShadows(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code, or another version: Unrecognized too
        var marked = Stock();
        marked.SetShadows(true);
        var (saved, markedBytes) = SaveAndReopen(marked, "marked");
        var code = ShadowPatch.Stretches.First(s => s.Start != ShadowPatch.DataVa && s.Start != ShadowPatch.VtableVa).Start;
        var changed = (byte[])markedBytes.Clone();
        SetWord(changed, code, Word(changed, code) ^ 1);
        Assert.That(FromBytes(changed, "marked-changed").GetShadowsState(), Is.EqualTo(ShadowsState.Unrecognized));
        var version2 = (byte[])markedBytes.Clone();
        SetWord(version2, ShadowPatch.DataVa + ShadowPatch.VersionAt, 2);
        Assert.That(FromBytes(version2, "version2").GetShadowsState(out var later), Is.EqualTo(ShadowsState.Unrecognized));
        Assert.That(later, Does.Contain("mark"));
        var unhooked = (byte[])markedBytes.Clone();
        SetWord(unhooked, ShadowPatch.Hooks[0].Va, ShadowPatch.Hooks[0].Game);
        Assert.That(FromBytes(unhooked, "unhooked").GetShadowsState(), Is.EqualTo(ShadowsState.Unrecognized), "its code, the game's hook");
        Assert.That(saved.GetShadowsState(), Is.EqualTo(ShadowsState.On));
    }

    [Test]
    public void SomethingElseInItsStretchesKeepsItOut()
    {
        foreach (var (start, _, _) in ShadowPatch.Stretches)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, start + 8, Word(bytes, start + 8) ^ 0x00010000); // another patch's code
            var exe = FromBytes(bytes, "stretch");
            Assert.That(exe.GetShadowsState(), Is.EqualTo(ShadowsState.Off), "its hook is the game's");
            Assert.That(exe.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Other));
            Assert.That(exe.ShadowsCantGoIn(), Does.Contain($"0x{start:X8}").And.Contain("another patch"));
            Assert.That(exe.ShadowsMoveShopNames, Is.False);
            Assert.That(() => exe.SetShadows(true), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        var tripwires = (byte[])_stockBytes.Clone();
        foreach (var (start, _, _) in Pool4.Stretches) BgdaExecutable.Pool4Tripwire(start).CopyTo(tripwires, start - FileOffset);
        Assert.That(Md5(tripwires), Is.EqualTo(TripwiresMd5), "pool4.py's tripwire file");
        var exe = FromBytes(tripwires, "tripwires");
        Assert.That(exe.GetShadowsState(), Is.EqualTo(ShadowsState.Off));
        Assert.That(exe.ShadowsCantGoIn(), Is.Null);
        exe.SetShadows(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(Md5(savedBytes), Is.EqualTo(TripwiresShadowsMd5), "shadows.py on the tripwire file");
        Assert.That(saved.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        foreach (var (start, _, _) in Pool4.Stretches.Where(p => ShadowPatch.Stretches.All(s => s.Start != p.Start)))
            Assert.That(saved.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Tripwire), $"0x{start:X8} keeps its tripwires");
        saved.SetShadows(false);
        var (outAgain, outBytes) = SaveAndReopen(saved, "tripwires-out");
        foreach (var (start, _, _) in ShadowPatch.Stretches)
            Assert.That(outAgain.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Game), "the game's own bytes back in its stretches");
        Assert.That(Differences(outBytes, tripwires).All(InShadows), Is.True, "everything else as the tripwire file");
    }

    // ─────────────────────────────── with More shop items ───────────────────────────────

    [Test]
    public void ShopItemNamesGoRoundIt()
    {
        // the Shadows in, then the shops: the names skip the Shadows' stretches
        var exe = Stock();
        exe.SetShadows(true);
        Assert.That(exe.ShopExtrasProblem(Some()), Is.Null);
        exe.SetShopExtras(Some());
        var (saved, bytes) = SaveAndReopen(exe, "shadows-shops");
        Assert.That(saved.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        Assert.That(saved.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        var used = saved.ShopExtrasStretches();
        Assert.That(used.Intersect(BgdaExecutable.ShadowsStretchStarts), Is.Empty);
        Assert.That(used, Does.Contain(Pool4.Stretches[12].Start), "the names go on past the Shadows' first stretches");
        foreach (var (start, _, b64) in ShadowPatch.Stretches)
            Assert.That(bytes[(start - FileOffset)..(start - FileOffset + Convert.FromBase64String(b64).Length)],
                Is.EqualTo(Convert.FromBase64String(b64)), $"0x{start:X8} untouched");

        // too many for the room round them
        Assert.That(exe.ShopExtrasProblem(Many()), Does.Contain("There isn't room in pool 4"));
        Assert.That(() => exe.SetShopExtras(Many()), Throws.ArgumentException);

        // taking the Shadows out leaves the names where they are
        saved.SetShadows(false);
        var (noShadows, _) = SaveAndReopen(saved, "shops-only");
        Assert.That(noShadows.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        Assert.That(noShadows.ShopExtrasStretches(), Is.EqualTo(used));
        Assert.That(noShadows.GetShopExtras().SameAs(saved.GetShopExtras()), Is.True);
        foreach (var (start, _, _) in ShadowPatch.Stretches)
            Assert.That(noShadows.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Game), $"0x{start:X8}");
    }

    [Test]
    public void ShopItemNamesWhereItGoesAreMovedRoundIt()
    {
        // the shops first: their names fill pool 4 from the bottom, into the Shadows' first stretch
        var exe = Stock();
        exe.SetShopExtras(Some());
        var (shops, shopsBytes) = SaveAndReopen(exe, "shops-first");
        Assert.That(shops.ShopExtrasStretches(), Does.Contain(Pool4.Stretches[9].Start), "the names reach the Shadows' first stretch");
        Assert.That(shops.ShadowsMoveShopNames, Is.True);
        Assert.That(shops.ShadowsCantGoIn(), Is.Null);
        Assert.That(shops.GetShadowsState(), Is.EqualTo(ShadowsState.Off));

        // putting the Shadows in moves them: the same file as the Shadows first, then the shops
        var settings = shops.GetShopExtras();
        shops.SetShadows(true);
        var (moved, movedBytes) = SaveAndReopen(shops, "shops-then-shadows");
        var first = Stock();
        first.SetShadows(true);
        first.SetShopExtras(Some());
        var (_, firstBytes) = SaveAndReopen(first, "shadows-then-shops");
        Assert.That(movedBytes, Is.EqualTo(firstBytes));
        Assert.That(moved.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        Assert.That(moved.GetShopExtras().SameAs(settings), Is.True, "the same extra items");
        Assert.That(moved.ShadowsMoveShopNames, Is.False);
        Assert.That(moved.ShopExtrasStretches().Intersect(BgdaExecutable.ShadowsStretchStarts), Is.Empty);

        // with the hook changed by something else, nothing is moved (the Shadows can't go in)
        var hookedShops = (byte[])shopsBytes.Clone();
        SetWord(hookedShops, ShadowPatch.Hooks[0].Va, 0);
        var odd = FromBytes(hookedShops, "shops-hooked");
        Assert.That(odd.GetShadowsState(), Is.EqualTo(ShadowsState.Unrecognized));
        Assert.That(odd.ShadowsMoveShopNames, Is.False);

        // with too many names for the room round them, the Shadows can't go in, and nothing is written
        var many = Stock();
        many.SetShopExtras(Many());
        var (full, fullBytes) = SaveAndReopen(many, "many");
        Assert.That(full.ShadowsMoveShopNames, Is.True);
        Assert.That(full.ShadowsCantGoIn(), Does.Contain(BgdaExecutable.ShopExtrasName).And.Contain("don't fit round them")
            .And.Contain("Shops page"));
        Assert.That(() => full.SetShadows(true), Throws.InvalidOperationException);
        Assert.That(SaveAndReopen(full, "many-saved").Bytes, Is.EqualTo(fullBytes), "nothing written");
        Assert.That(full.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        Assert.That(shopsBytes, Is.Not.EqualTo(fullBytes));

        // the shops' own stretches (code, guard, header) are never the Shadows': another patch there is just another patch
        var hooked = (byte[])_stockBytes.Clone();
        SetWord(hooked, ShopExtrasPatch.CodeVa + 8, Word(hooked, ShopExtrasPatch.CodeVa + 8) ^ 1);
        Assert.That(FromBytes(hooked, "shop-code").ShadowsCantGoIn(), Is.Null);
    }

    // ─────────────────────────────── with the other patches ───────────────────────────────

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    private static string States(BgdaExecutable exe) =>
        $"3P {exe.GetThreePlayerState()} feats {exe.GetBorrowedSpellsState()} mini {exe.GetMiniBeholdersState()} " +
        $"cats {exe.GetFriendlyCatsState(out _)} wich {exe.GetWisdomCharismaState(out _)} who {exe.GetWhoMayUseState(out _)} " +
        $"itemprop {exe.GetItemPropFixState()} corrosive {exe.GetCorrosiveState()} spiders {exe.GetSpidersState()} " +
        $"champions {exe.GetChampionsState()} models {exe.GetModelTableState()} shops {exe.GetShopExtrasState()}";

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
            exe.SetChampions(true);
        }

        // the others first, then the Shadows
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetShadowsState(out var detail), Is.EqualTo(ShadowsState.Off), "no other patch touches its hook: " + detail);
        foreach (var (start, _, _) in ShadowPatch.Stretches)
            Assert.That(others.Pool4StretchHolds(start), Is.EqualTo(Pool4Holds.Game), $"no other patch writes in 0x{start:X8}");
        var states = States(others);
        others.SetShadows(true);
        var (shadowsLast, shadowsLastBytes) = SaveAndReopen(others, "others-shadows");
        Assert.That(shadowsLast.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        Assert.That(States(shadowsLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlyShadowsDiffer(shadowsLastBytes, othersBytes), Is.True);

        // the Shadows first, then the others: the same file
        var second = Stock();
        second.SetShadows(true);
        AllTheOthers(second);
        var (shadowsFirst, shadowsFirstBytes) = SaveAndReopen(second, "shadows-others");
        Assert.That(shadowsFirst.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        Assert.That(shadowsFirstBytes, Is.EqualTo(shadowsLastBytes));

        // three players and the feats off and on again keep it, and a model added (the model table moves)
        shadowsFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        shadowsFirst.DisableThreePlayers();
        Assert.That(shadowsFirst.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        shadowsFirst.EnableThreePlayers();
        Assert.That(shadowsFirst.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        Assert.That(shadowsFirst.ModelTableMoveProblem(), Is.Null);
        shadowsFirst.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(shadowsFirst.GetModelTableState(), Is.EqualTo(ModelTableState.Moved));
        Assert.That(shadowsFirst.GetShadowsState(), Is.EqualTo(ShadowsState.On));
        Assert.That(shadowsFirst.GetChampionsState(), Is.EqualTo(ChampionsState.On));

        // and the shops' extra items on top
        shadowsFirst.SetShopExtras(Some());
        Assert.That(shadowsFirst.GetShadowsState(), Is.EqualTo(ShadowsState.On));

        // taking it out leaves the others' file
        shadowsLast.SetShadows(false);
        Assert.That(SaveAndReopen(shadowsLast, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    // ─────────────────────────────── a ghost's shadow= ───────────────────────────────

    [TestCase(new string[0], null, false)]
    [TestCase(new[] { "callName=ghost1" }, null, false)]
    [TestCase(new[] { "shadow=0" }, 0, false)]
    [TestCase(new[] { "shadow=-1" }, -1, false)]
    [TestCase(new[] { "shadow=yes" }, 0, false)]
    [TestCase(new[] { "Shadow=1" }, null, false)]
    [TestCase(new[] { "shadow =1" }, null, false)]
    [TestCase(new[] { "shadows=1" }, null, false)]
    [TestCase(new[] { "shadow=1" }, 1, true)]
    [TestCase(new[] { "shadow= 2" }, 2, true)]
    [TestCase(new[] { "shadow=3x" }, 3, true)]
    [TestCase(new[] { "callName=s1", "shadow=1" }, 1, true)]
    [TestCase(new[] { "shadow=0", "shadow=1" }, 0, false)]
    public void ShadowIsReadAsTheGameReadsIt(string[] properties, int? value, bool shadow)
    {
        Assert.That(LevelObjects.ShadowValue(properties), Is.EqualTo(value));
        Assert.That(LevelObjects.IsShadow(properties), Is.EqualTo(shadow));
    }

    [Test]
    public void ThePresetAndWhatTheGameDoesNotRead()
    {
        Assert.That(LevelObjects.ShadowPreset, Is.EqualTo("shadow=1"));
        Assert.That(LevelObjects.IsShadow(new[] { LevelObjects.ShadowPreset }), Is.True);
        Assert.That(LevelObjects.IsGhostClass("GhostMale"), Is.True);
        Assert.That(LevelObjects.IsGhostClass("ghostmale"), Is.False, "the factory compares the name exactly");
        Assert.That(BgdaObjectClasses.Find(LevelObjects.GhostClass)?.Archive, Is.EqualTo("gtman1.lmp"));
        Assert.That(BgdaObjectClasses.Find(LevelObjects.GhostClass)?.Kind, Is.EqualTo(BgdaObjectKind.Monster));
        Assert.That(LevelObjects.IsChampionClass(LevelObjects.GhostClass), Is.False);
        Assert.That(LevelObjects.ShadowUnread(new[] { "shadow=1", "callName=a" }), Is.Empty);
        Assert.That(LevelObjects.ShadowUnread(new[] { "Shadow=1" }).Single(), Does.Contain("shadow= exactly"));
        Assert.That(LevelObjects.ShadowUnread(new[] { " shadow=1" }).Single(), Does.Contain("shadow= exactly"));
        Assert.That(LevelObjects.ShadowUnread(new[] { "shadow=yes" }).Single(), Does.Contain("no number"));
        Assert.That(LevelObjects.ShadowUnread(new[] { "shadow=1", "shadow=2" }).Single(), Does.Contain("Only the first shadow="));
        Assert.That(LevelObjects.MentionsShadow(new[] { "SHADOW = 2" }), Is.True);
        Assert.That(LevelObjects.MentionsShadow(new[] { "shadows=2", "callName=a" }), Is.False);
    }

    [Test]
    public void TheNoteSaysWhatItIs()
    {
        var on = Stock();
        on.SetShadows(true);
        var shadow = on.CheckShadow("GhostMale", new[] { "shadow=1", "callName=shadow1" });
        Assert.That(shadow.IsGhost, Is.True);
        Assert.That(shadow.IsShadow, Is.True);
        Assert.That(shadow.Note, Does.StartWith("A Shadow (shadow=1).").And.Contain("callName and deathScript work"));
        Assert.That(shadow.Problems, Is.Empty);
        Assert.That(on.CheckShadow("GhostMale", new[] { "Shadow=1" }).Problems.Single(), Does.Contain("shadow= exactly"));

        // an ordinary ghost: harmless, and its properties are ignored
        var ghost = on.CheckShadow("GhostMale", Array.Empty<string>());
        Assert.That(ghost.IsShadow, Is.False);
        Assert.That(ghost.Note, Does.StartWith("An ordinary ghost").And.Contain("shadow=1 makes it a Shadow"));
        Assert.That(ghost.Problems, Is.Empty);
        Assert.That(on.CheckShadow("GhostMale", new[] { "callName=g" }).Problems.Single(), Does.Contain("ignores them all"));
        Assert.That(on.CheckShadow("GhostMale", new[] { "shadow=0" }).Note, Does.Contain("shadow=0 isn't above 0"));

        // another class
        var kobold = on.CheckShadow("Kobold", new[] { "shadow=1" });
        Assert.That(kobold.IsGhost, Is.False);
        Assert.That(kobold.Problems.Single(), Does.Contain("Only a GhostMale"));
        Assert.That(on.CheckShadow("Kobold", new[] { "champion=1" }).Problems, Is.Empty);

        // without the patch
        var off = Stock();
        var unpatched = off.CheckShadow("GhostMale", new[] { "shadow=1" });
        Assert.That(unpatched.IsShadow, Is.False);
        Assert.That(unpatched.Problems.First(), Does.Contain("doesn't have " + BgdaExecutable.ShadowsCardName));
        Assert.That(off.CheckShadow("GhostMale", Array.Empty<string>()).Note, Does.Contain("doesn't have yet"));
        Assert.That(off.CheckShadow("GhostMale", Array.Empty<string>()).Problems, Is.Empty);
        Assert.That(BgdaExecutable.DescribeShadow("GhostMale", new[] { "shadow=1" }, null).Note,
            Does.Contain("It needs " + BgdaExecutable.ShadowsCardName));

        // something else at the hook
        var hooked = (byte[])_stockBytes.Clone();
        SetWord(hooked, ShadowPatch.Hooks[0].Va, 0);
        var odd = FromBytes(hooked, "hooked");
        Assert.That(odd.CheckShadow("GhostMale", new[] { "shadow=1" }).Problems.First(), Does.Contain("changed by something else"));
        Assert.That(odd.CheckShadow("GhostMale", Array.Empty<string>()).Problems, Is.Empty);
    }
}
