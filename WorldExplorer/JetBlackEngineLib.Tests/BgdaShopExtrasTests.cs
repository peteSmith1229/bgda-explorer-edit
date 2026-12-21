using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// More shop items (BgdaExecutable.ShopExtras.cs, BgdaShopExtrasPatch.cs) on the stock PAL executable in Test_files (skipped
/// when it is not present): the files are byte for byte shoppatch.py's (make_worldexplorer_shops.py prints the md5s), the
/// settings read back, it comes out leaving the game's bytes, it refuses what the game couldn't do, and it works with three
/// players and every other patch.
/// </summary>
[TestFixture]
public class BgdaShopExtrasTests
{
    /// <summary>shoppatch.py's files from the stock executable (make_worldexplorer_shops.py): S1 (extra items in every stock,
    /// random items in every stock, new each visit), RandomOnly (Bartley's random items, the same every visit) and Many (110
    /// extra items, over 12 of pool 4's stretches).</summary>
    private const string S1Md5 = "9f9145e2141df6ed17c2b21089329714";
    private const string RandomOnlyMd5 = "29b6b2d4ea9734127568e0ca1fcc4310";
    private const string ManyMd5 = "103319c493bf123ae5bcd7a89a42b062";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaShopExtrasTests-" + Guid.NewGuid().ToString("N"));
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

    private byte[] Saved(BgdaExecutable exe, string name)
    {
        var path = Path.Combine(_workDir, name);
        exe.Save(path);
        return File.ReadAllBytes(path);
    }

    private BgdaExecutable SaveAndReopen(BgdaExecutable exe, string name)
    {
        var path = Path.Combine(_workDir, name);
        exe.Save(path);
        return BgdaExecutable.Open(path);
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private static uint Word(byte[] bytes, int va) => BitConverter.ToUInt32(bytes, va - FileOffset);

    private static ShopExtrasSettings S1()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = true };
        s.Items[ShopStock.Bartley] = new() { "longsword+3", "greatsword+fine", "chainmail+1", "ring+strength+1", "healingpotion" };
        s.Items[ShopStock.Branoch] = new() { "battleaxe+mithril+2", "platemail", "amulet+dexterity+3" };
        s.Items[ShopStock.Sleyvas] = new() { "bastardsword+adamantine+3+fire", "hplatemail+2", "ring+protection+4" };
        s.Items[ShopStock.Extreme] = new() { "scimitar+keen", "chainboots+2", "exhealingpotion" };
        s.Random[ShopStock.Extreme] = new(3, 2, 2);
        s.Random[ShopStock.Bartley] = new(5, 4, 3);
        s.Random[ShopStock.Branoch] = new(4, 4, 2);
        s.Random[ShopStock.Sleyvas] = new(6, 3, 2);
        return s;
    }

    private static ShopExtrasSettings RandomOnly()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = false };
        s.Random[ShopStock.Bartley] = new(10, 10, 5);
        return s;
    }

    private static ShopExtrasSettings Many()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = true };
        s.Items[ShopStock.Bartley] = Enumerable.Range(0, 40).Select(i => $"longsword+{1 + i % 5}")
            .Concat(Enumerable.Range(0, 40).Select(i => $"chainmail+{1 + i % 3}")).ToList();
        s.Items[ShopStock.Sleyvas] = Enumerable.Range(0, 30).Select(i => $"amulet+intelligence+{1 + i % 4}").ToList();
        return s;
    }

    /// <summary>The settings as the file reads them back: each stock's extra items in list order (weapons, armour, other).</summary>
    private static List<string> InListOrder(BgdaExecutable exe, IEnumerable<string> texts)
    {
        var items = exe.GetItems();
        return texts.Select(t => (t, items[ItemText.Parse(t, items).ItemIndex].Category))
            .OrderBy(x => (int)x.Category).Select(x => x.t).ToList();
    }

    private static void AssertReadsBack(BgdaExecutable exe, ShopExtrasSettings want)
    {
        var got = exe.GetShopExtras();
        Assert.That(got.FreshEachVisit, Is.EqualTo(want.FreshEachVisit));
        foreach (var stock in Enum.GetValues<ShopStock>())
        {
            Assert.That(got.RandomOf(stock), Is.EqualTo(want.RandomOf(stock)), $"{stock}'s random items");
            Assert.That(got.ItemsOf(stock), Is.EqualTo(InListOrder(exe, want.ItemsOf(stock))), $"{stock}'s extra items");
        }
    }

    // ═══════════════════════════════ the stock file ═══════════════════════════════

    [Test]
    public void TheStockFileHasTheGamesShops()
    {
        var exe = Stock();
        Assert.That(exe.GetShopExtrasState(out var detail), Is.EqualTo(ShopExtrasState.Off), detail);
        Assert.That(exe.GetShopExtras().IsEmpty, Is.True);
        Assert.That(exe.ShopExtrasStretches(), Is.Empty);
        foreach (var hook in ShopExtrasPatch.Hooks)
            Assert.That(Word(_stockBytes, hook.Va), Is.EqualTo(hook.Game), hook.What);
        foreach (var (va, word) in ShopExtrasPatch.Checks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(word), $"0x{va:X8}");
    }

    [Test]
    public void TheShopsOwnItemsAreTheShopEntries()
    {
        // the patch's own-item counts (what the game's code adds) are the library's shop entries, list by list, and on
        // Extreme the game's random items too: 17 weapons, 17 armour pieces and 8 other items (FUN_001743A0's calls)
        var entries = Stock().GetShopEntries();
        foreach (var stock in Enum.GetValues<ShopStock>())
        {
            var own = BgdaExecutable.ShopOwnItems(stock);
            var random = stock == ShopStock.Extreme ? new ShopRandomCounts(17, 17, 8) : default;
            foreach (var list in new[] { ItemCategory.Weapon, ItemCategory.Armour, ItemCategory.Other })
            {
                Assert.That(entries.Count(e => e.Stock == stock && e.List == list) + random[list], Is.EqualTo(own[list]),
                    $"{stock} {list}");
            }
        }
    }

    [Test]
    public void TheCodeIsInPool4()
    {
        var stretches = BgdaExecutable.Pool4Starts;
        Assert.That(stretches, Does.Contain(ShopExtrasPatch.CodeVa));
        Assert.That(stretches, Does.Contain(ShopExtrasPatch.GuardVa));
        Assert.That(stretches, Does.Contain(ShopExtrasPatch.HeaderVa));
        Assert.That(BgdaExecutable.Pool4End(ShopExtrasPatch.CodeVa), Is.EqualTo(ShopExtrasPatch.CodeEnd));
        Assert.That(BgdaExecutable.Pool4End(ShopExtrasPatch.GuardVa), Is.EqualTo(ShopExtrasPatch.GuardEnd));
        Assert.That(BgdaExecutable.Pool4End(ShopExtrasPatch.HeaderVa), Is.EqualTo(ShopExtrasPatch.HeaderEnd));
        Assert.That(ShopExtrasPatch.CodeVa + Convert.FromBase64String(ShopExtrasPatch.FillCode).Length, Is.EqualTo(ShopExtrasPatch.FillEnd));
        Assert.That(ShopExtrasPatch.GuardVa + Convert.FromBase64String(ShopExtrasPatch.GuardCode).Length,
            Is.EqualTo(ShopExtrasPatch.GuardCodeEnd));
        Assert.That(ShopExtrasPatch.FillEnd, Is.LessThanOrEqualTo(ShopExtrasPatch.CodeEnd));
        Assert.That(ShopExtrasPatch.GuardCodeEnd, Is.LessThanOrEqualTo(ShopExtrasPatch.GuardEnd));
        Assert.That(Convert.FromBase64String(ShopExtrasPatch.HeaderTemplate).Length, Is.EqualTo(ShopExtrasPatch.HeaderSize));
    }

    // ═══════════════════════════════ shoppatch.py's files ═══════════════════════════════

    [TestCase("S1", S1Md5, 5)]
    [TestCase("RandomOnly", RandomOnlyMd5, 3)]
    [TestCase("Many", ManyMd5, 12)]
    public void FilesAreShoppatchPys(string name, string md5, int stretches)
    {
        var settings = name switch { "S1" => S1(), "RandomOnly" => RandomOnly(), _ => Many() };
        var exe = Stock();
        Assert.That(exe.ShopExtrasProblem(settings), Is.Null);
        exe.SetShopExtras(settings);
        var bytes = Saved(exe, name);
        Assert.That(Md5(bytes), Is.EqualTo(md5), "shoppatch.py's file");

        var reopened = BgdaExecutable.Open(Path.Combine(_workDir, name));
        Assert.That(reopened.GetShopExtrasState(out var detail), Is.EqualTo(ShopExtrasState.On), detail);
        Assert.That(reopened.ShopExtrasStretches(), Has.Count.EqualTo(stretches));
        AssertReadsBack(reopened, settings);
        Assert.That(reopened.GetShopExtras().SameAs(settings.Clone()), Is.True, "each stock's texts are in list order already");

        // writing what it reads gives the same file
        reopened.SetShopExtras(reopened.GetShopExtras());
        Assert.That(Md5(Saved(reopened, name + "-again")), Is.EqualTo(md5));
    }

    [Test]
    public void AStocksExtraItemsComeBackListByList()
    {
        var exe = Stock();
        var s = new ShopExtrasSettings();
        s.Items[ShopStock.Branoch] = new() { "healingpotion", "chainmail+1", "longsword+2", "ring+strength+2", "dagger" };
        exe.SetShopExtras(s);
        var got = exe.GetShopExtras();
        Assert.That(got.ItemsOf(ShopStock.Branoch),
            Is.EqualTo(new[] { "longsword+2", "dagger", "chainmail+1", "healingpotion", "ring+strength+2" }));
        Assert.That(got.SameAs(s), Is.False, "SameAs compares the order");
        Assert.That(got.FreshEachVisit, Is.False, "the same random items every visit unless asked for");
        Assert.That(got.Random, Is.Empty);
    }

    [Test]
    public void ItComesOutLeavingTheGamesBytes()
    {
        var exe = Stock();
        exe.SetShopExtras(Many());
        exe.RemoveShopExtras();
        Assert.That(Saved(exe, "removed"), Is.EqualTo(_stockBytes));
        Assert.That(exe.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Off));

        var again = Stock();
        again.SetShopExtras(S1());
        again.SetShopExtras(new ShopExtrasSettings());
        Assert.That(Saved(again, "emptied"), Is.EqualTo(_stockBytes), "empty settings take it out");

        var nothing = Stock();
        nothing.SetShopExtras(new ShopExtrasSettings());
        nothing.RemoveShopExtras();
        Assert.That(Saved(nothing, "nothing"), Is.EqualTo(_stockBytes), "taking out what isn't in changes nothing");
    }

    [Test]
    public void ChangingTheSettingsIsWritingThemAfresh()
    {
        var exe = Stock();
        exe.SetShopExtras(Many());
        exe.SetShopExtras(S1());
        Assert.That(Md5(Saved(exe, "many-s1")), Is.EqualTo(S1Md5));
        exe.SetShopExtras(RandomOnly());
        Assert.That(Md5(Saved(exe, "s1-random")), Is.EqualTo(RandomOnlyMd5));
    }

    [Test]
    public void TheBuyGuardAndTheFillAreCalled()
    {
        var exe = Stock();
        exe.SetShopExtras(RandomOnly());
        var bytes = Saved(exe, "hooks");
        foreach (var hook in ShopExtrasPatch.Hooks)
        {
            Assert.That(Word(bytes, hook.Va), Is.EqualTo(hook.Patched), hook.What);
            Assert.That(hook.Patched >> 26, Is.EqualTo(3u), "a jal");
            var target = (int)(hook.Patched & 0x03FFFFFF) << 2;
            Assert.That(target == ShopExtrasPatch.CodeVa || target == ShopExtrasPatch.GuardVa, Is.True, $"{hook.What}: 0x{target:X8}");
        }
    }

    // ═══════════════════════════════ what it refuses ═══════════════════════════════

    [Test]
    public void ItRefusesAListOver64()
    {
        var exe = Stock();
        var s = new ShopExtrasSettings();
        s.Items[ShopStock.Bartley] = Enumerable.Repeat("longsword", 40).ToList();
        s.Random[ShopStock.Bartley] = new(7, 0, 0);
        Assert.That(exe.ShopExtrasProblem(s), Is.Null, "17 + 40 + 7 = 64");
        s.Random[ShopStock.Bartley] = new(8, 0, 0);
        Assert.That(exe.ShopExtrasProblem(s), Does.Contain("65 weapons").And.Contain("64"));
        Assert.Throws<ArgumentException>(() => exe.SetShopExtras(s));
        Assert.That(Saved(exe, "refused"), Is.EqualTo(_stockBytes), "nothing changed");

        var random = new ShopExtrasSettings();
        random.Random[ShopStock.Branoch] = new(0, 43, 0);
        Assert.That(exe.ShopExtrasProblem(random), Does.Contain("Branoch").And.Contain("65 armour pieces"));
        random.Random[ShopStock.Branoch] = new(0, 42, -1);
        Assert.That(exe.ShopExtrasProblem(random), Does.Contain("below 0"));
    }

    [Test]
    public void ItRefusesItemTextTheGameWouldChange()
    {
        var exe = Stock();
        foreach (var text in new[] { "longswrod", "longsword+keeen", "", "long sword", "longsword+16" })
        {
            var s = new ShopExtrasSettings();
            s.Items[ShopStock.Sleyvas] = new() { "longsword", text };
            Assert.That(exe.ShopExtrasProblem(s), Does.StartWith($"Sleyvas, extra item \"{text}\""), text);
        }
    }

    [Test]
    public void ItRefusesTooManyTextsForPool4()
    {
        var exe = Stock();
        var s = new ShopExtrasSettings();
        var text = "bastardsword+adamantine+fire+keen+speed+wound+disruption+15";
        foreach (var stock in Enum.GetValues<ShopStock>())
            s.Items[stock] = Enumerable.Repeat(text, 40).ToList();
        Assert.That(exe.ShopExtrasProblem(s), Does.StartWith("There isn't room in pool 4"));
        var (used, room) = exe.ShopExtrasRoom(s);
        Assert.That(used, Is.GreaterThan(room));
    }

    [Test]
    public void ItLeavesAloneWhatItDoesntKnow()
    {
        // a hook another patch uses
        var bytes = (byte[])_stockBytes.Clone();
        BitConverter.GetBytes(0x0C000000u).CopyTo(bytes, ShopExtrasPatch.Hooks[0].Va - FileOffset);
        var hooked = FromBytes(bytes, "hooked");
        Assert.That(hooked.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Unrecognized));
        Assert.That(hooked.ShopExtrasProblem(S1()), Is.Not.Null);
        Assert.Throws<InvalidOperationException>(() => hooked.SetShopExtras(S1()));
        Assert.Throws<InvalidOperationException>(() => hooked.RemoveShopExtras());

        // the shop code changed
        bytes = (byte[])_stockBytes.Clone();
        BitConverter.GetBytes(0u).CopyTo(bytes, ShopExtrasPatch.Checks[0].Va - FileOffset);
        Assert.That(FromBytes(bytes, "changed").GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Unrecognized));

        // a stretch it needs holds something else
        bytes = (byte[])_stockBytes.Clone();
        bytes[ShopExtrasPatch.HeaderVa + 0x40 - FileOffset] ^= 0xFF;
        var used = FromBytes(bytes, "used");
        Assert.That(used.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Off));
        Assert.That(used.ShopExtrasProblem(RandomOnly()), Does.Contain("0x0030D250"));

        // a patched file whose code has changed
        var exe = Stock();
        exe.SetShopExtras(S1());
        bytes = Saved(exe, "s1-for-change");
        bytes[ShopExtrasPatch.CodeVa + 0x20 - FileOffset] ^= 1;
        Assert.That(FromBytes(bytes, "s1-changed").GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Unrecognized));
    }

    // ═══════════════════════════════ with the rest of WorldExplorer ═══════════════════════════════

    [Test]
    public void ItWorksOnTheTripwireFile()
    {
        var bytes = (byte[])_stockBytes.Clone();
        foreach (var start in BgdaExecutable.Pool4Starts) BgdaExecutable.Pool4Tripwire(start).CopyTo(bytes, start - FileOffset);
        var exe = FromBytes(bytes, "tripwires");
        Assert.That(exe.ShopExtrasProblem(Many()), Is.Null);
        exe.SetShopExtras(Many());
        var reopened = SaveAndReopen(exe, "tripwires-many");
        Assert.That(reopened.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
        AssertReadsBack(reopened, Many());
        reopened.RemoveShopExtras();
        foreach (var start in BgdaExecutable.Pool4Starts)
        {
            var holds = reopened.Pool4StretchHolds(start);
            Assert.That(holds, Is.Not.EqualTo(Pool4Holds.Other), $"0x{start:X8}");
        }
    }

    [Test]
    public void ItWorksWithThreePlayers()
    {
        var first = Stock();
        first.SetShopExtras(S1());
        first.EnableThreePlayers();
        var threeBytes = Saved(first, "s1-3p");
        Assert.That(BgdaExecutable.Open(Path.Combine(_workDir, "s1-3p")).GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));

        var then = Stock();
        then.EnableThreePlayers();
        Assert.That(then.GetShopExtrasState(out var detail), Is.EqualTo(ShopExtrasState.Off), detail);
        then.SetShopExtras(S1());
        Assert.That(Saved(then, "3p-s1"), Is.EqualTo(threeBytes), "in either order");
        AssertReadsBack(then, S1());

        then.DisableThreePlayers();
        Assert.That(Md5(Saved(then, "3p-s1-off")), Is.EqualTo(S1Md5), "three players off again");
        Assert.That(then.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.On));
    }

    [Test]
    public void ItWorksWithEveryOtherPatch()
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
        exe.SetWisdomCharisma(true);
        exe.SetWhoMayUse(true);
        exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        exe.SetSpiders(true);
        exe.SetChampions(true);
        exe.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(exe.ShopExtrasProblem(Many()), Is.Null);
        exe.SetShopExtras(Many());
        var saved = SaveAndReopen(exe, "everything");
        Assert.That(saved.GetShopExtrasState(out var detail), Is.EqualTo(ShopExtrasState.On), detail);
        AssertReadsBack(saved, Many());
        Assert.That(saved.GetChampionsState(), Is.EqualTo(ChampionsState.On));
        Assert.That(saved.GetSpidersState(), Is.EqualTo(SpidersState.On));
        Assert.That(saved.GetCorrosiveState(), Is.EqualTo(CorrosiveState.On));
        Assert.That(saved.GetThreePlayerState(out _), Is.EqualTo(ThreePlayerState.On));
    }

    [Test]
    public void ItemEditsWriteTheExtras()
    {
        var exe = Stock();
        var edits = new ItemEdits { ShopExtras = S1() };
        Assert.That(edits.IsEmpty, Is.False);
        exe.ApplyItemEdits(edits);
        Assert.That(Md5(Saved(exe, "edits-s1")), Is.EqualTo(S1Md5));
        exe.ApplyItemEdits(new ItemEdits { ShopExtras = new ShopExtrasSettings() });
        Assert.That(Saved(exe, "edits-off"), Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AnExtraItemMustStillExist()
    {
        var exe = Stock();
        var items = exe.GetItems();
        var sold = exe.GetShopEntries().Select(e => e.Text.Split('+')[0]).ToHashSet();
        var spare = items.First(i => i.IsSpare && i.NameCapacity >= 4 && !sold.Contains(i.Name));
        var s = new ShopExtrasSettings();
        s.Items[ShopStock.Bartley] = new() { spare.Name };
        exe.SetShopExtras(s);

        // renaming it: refused, and nothing changes
        var before = Saved(exe, "spare");
        var renamed = exe.GetItems()[spare.Index];
        renamed.Name = "zzzz";
        var edits = new ItemEdits();
        edits.Items.Add(renamed);
        var e = Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(edits));
        Assert.That(e!.Message, Does.Contain("Bartley").And.Contain(spare.Name));
        Assert.That(Saved(exe, "spare-refused"), Is.EqualTo(before));

        // renaming it and selling the new name: written together
        var both = new ItemEdits();
        renamed = exe.GetItems()[spare.Index];
        renamed.Name = "zzzz";
        both.Items.Add(renamed);
        var t = new ShopExtrasSettings();
        t.Items[ShopStock.Bartley] = new() { "zzzz" };
        both.ShopExtras = t;
        exe.ApplyItemEdits(both);
        Assert.That(exe.GetShopExtras().ItemsOf(ShopStock.Bartley), Is.EqualTo(new[] { "zzzz" }));
    }

    [Test]
    public void CorrosiveExtrasNeedThePatch()
    {
        var exe = Stock();
        var s = new ShopExtrasSettings();
        s.Items[ShopStock.Branoch] = new() { "longsword+acid" };
        var e = Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(new ItemEdits { ShopExtras = s }));
        Assert.That(e!.Message, Does.StartWith("Extra item longsword+acid (Branoch) has Corrosive"));
        Assert.That(exe.GetShopExtrasState(), Is.EqualTo(ShopExtrasState.Off), "nothing changed");

        exe.ApplyItemEdits(new ItemEdits { ShopExtras = s, Corrosive = CorrosiveSettings.Default });
        Assert.That(exe.CorrosiveUses(), Does.Contain("extra item longsword+acid (Branoch)"));
        Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(new ItemEdits { RemoveCorrosive = true }));
    }
}
