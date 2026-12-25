using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The US engine file (Us/BgdaUsVersion.cs) on the stock SLUS_200.35 in Test_files (skipped when it is not present). What a saved file has is
/// read here at the US game's own addresses, not through WorldExplorer. The changes of the test build that passed in the game on
/// 23 December 2026 (us-test-1: 45 story flags, friendly cats, 25 STR) must give that same file.
/// </summary>
[TestFixture]
public class BgdaUsVersionTests
{
    private const int VaToFile = 0xFF000, UsLength = 3418328;

    /// <summary>us-test-1's SLUS_200.35, as it was played.</summary>
    private const string PlayedMd5 = "6cb69692d14281423781a78e77bed641";

    // the US game's places
    private const int Xp = 0x00232C98, Stats = 0x00308480, ItemTable = 0x002A7078, ModelTable = 0x002A69A8, LevelTable = 0x002AA250,
        ActCounts = 0x002AF0E0, ActPointers = 0x002AF0F0, FlagTableLink = 0x002ABEC4, TavernState = 0x002AEF7C;

    private byte[] _us = Array.Empty<byte>();
    private byte[]? _eu;

    [OneTimeSetUp]
    public void FindStockExecutables()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLUS_200.35"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLUS_200.35 was not found above the test directory.");
        _us = File.ReadAllBytes(Path.Combine(dir!.FullName, "Test_files", "SLUS_200.35"));
        if (Md5(_us) != "73da8b3558048b919041053f2ac3c565") Assert.Ignore("Test_files/SLUS_200.35 isn't the stock US executable.");
        var eu = Path.Combine(dir.FullName, "Test_files", "SLES_506.72");
        if (File.Exists(eu) && File.ReadAllBytes(eu) is { } bytes && Md5(bytes) == "34874fe1aaed80fe52ad3911a7f304aa") _eu = bytes;
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private BgdaExecutable Stock() => BgdaExecutable.FromBytes((byte[])_us.Clone(), "SLUS_200.35");

    private static BgdaExecutable Reopen(BgdaExecutable exe) => BgdaExecutable.FromBytes(exe.ToArray(), exe.FilePath);

    private static uint Word(byte[] file, int va) => BitConverter.ToUInt32(file, va - VaToFile);
    private static int Int(byte[] file, int va) => BitConverter.ToInt32(file, va - VaToFile);

    private static string Text(byte[] file, long va)
    {
        var at = (int)va - VaToFile;
        return Encoding.ASCII.GetString(file, at, Array.IndexOf(file, (byte)0, at) - at);
    }

    /// <summary>The address two instructions make: a lui, and an addiu or a load or store off it.</summary>
    private static int Address(byte[] file, int lui, int low) => (int)(Word(file, lui) << 16) + (short)Word(file, low);

    private List<int> Changed(byte[] file) =>
        Enumerable.Range(0, UsLength / 4).Select(i => 4 * i).Where(at => BitConverter.ToUInt32(file, at) != BitConverter.ToUInt32(_us, at))
            .Select(at => at + VaToFile).ToList();

    // ═══════════════════════════════ opening and saving ═══════════════════════════════

    [Test]
    public void StockUsFileOpensAsTheStockEuGame()
    {
        var us = Stock();
        Assert.That((us.Version, us.DiscFileName, us.FramesPerSecond, us.IsUsDiscFile), Is.EqualTo((BgdaVersion.Us, "SLUS_200.35", 60, true)));
        Assert.That(us.GetItems()[12].Name, Is.EqualTo("longsword"));
        Assert.That(us.GetXpTable()[1], Is.EqualTo(1000));
        Assert.That(us.GetFeatSpells()[0].FramesPerSecond, Is.EqualTo(60));
        if (_eu == null) Assert.Ignore("Test_files/SLES_506.72 isn't the stock EU executable: its bytes weren't compared.");
        Assert.That(UsVersion.StockEu.AsSpan().SequenceEqual(_eu), Is.True, "the EU file made from the US one");
        var eu = BgdaExecutable.FromBytes((byte[])_eu!.Clone(), "SLES_506.72");
        Assert.That((eu.Version, eu.FramesPerSecond, eu.IsUsDiscFile), Is.EqualTo((BgdaVersion.Eu, 50, false)));
        Assert.That(eu.ToArray().AsSpan().SequenceEqual(_eu), Is.True, "an EU file is saved as it is");
    }

    [Test]
    public void SavingUnchangedGivesOnlyTheRoomForSavedState()
    {
        var file = Stock().ToArray();
        var changed = Changed(file);
        Assert.That(changed.Count, Is.EqualTo(26));
        Assert.That(changed.All(va => va >= 0x002AEF70 && va < 0x002AF0E0), Is.True);
        Assert.That((Word(_us, TavernState), Word(file, TavernState)), Is.EqualTo((2670u, 4670u)));

        // each act's blocks as the game makes them, and the most any act may have (it is also what sizes a save)
        var sums = Enumerable.Range(0, 4).Select(act => Enumerable.Range(0, Int(file, ActCounts + 4 * act))
            .Sum(i => (Int(file, Int(file, ActPointers + 4 * act) + 8 * i + 4) + 0x450 + 1000) & ~0x7F)).ToArray();
        Assert.That(sums, Is.EqualTo(new[] { 202112, 202112, 195456, 149632 }));

        var again = BgdaExecutable.FromBytes(file, "again");
        Assert.That(again.IsUsDiscFile, Is.False);
        Assert.That(again.ToArray().AsSpan().SequenceEqual(file), Is.True, "saving what was saved");
        Assert.That(file.AsSpan(0, 0x1000).SequenceEqual(_us.AsSpan(0, 0x1000)), Is.True, "the header");
        Assert.That(file.Length % 16, Is.EqualTo(0));
    }

    [Test]
    public void TheBuildPlayedInTheGameComesOutTheSame()
    {
        var exe = Stock();
        exe.SetMoreFlags(BgdaExecutable.MoreFlagsDefaultNames);
        exe.SetFriendlyCats(true);
        for (var c = 0; c < BgdaExecutable.StatsClassCount; c++) exe.SetStat((BgdaClass)c, 0, 25);
        var file = exe.ToArray()[..UsLength];
        foreach (var va in Changed(Stock().ToArray()).Where(va => va != TavernState))
            _us.AsSpan(va - VaToFile, 4).CopyTo(file.AsSpan(va - VaToFile)); // it had the Tavern's room only
        Assert.That(Md5(file), Is.EqualTo(PlayedMd5));
    }

    [Test]
    public void FilesThatCantBeOpenedSayWhy()
    {
        string Why(byte[] file) => Assert.Throws<NotSupportedException>(() => BgdaExecutable.FromBytes(file, "x"))!.Message;

        var byHand = (byte[])_us.Clone();
        byHand[Stats - VaToFile] = 25;
        Assert.That(Why(byHand), Does.Contain("WorldExplorer didn't save it"));
        Assert.That(Assert.Throws<NotSupportedException>(() => BgdaMonsters.FromBytes(byHand, "x"))!.Message, Does.Contain("WorldExplorer didn't save it"));

        var exe = Stock();
        exe.SetStat(BgdaClass.DrowRanger, 3, 21);
        var saved = exe.ToArray();
        var later = (byte[])saved.Clone();
        later[Stats - VaToFile] ^= 1;
        Assert.That(Why(later), Does.Contain("something else has changed it since"));

        var cut = saved[..(UsLength + 60)];
        Assert.That(Why(cut), Does.Contain("WorldExplorer didn't save it"));
        for (var at = UsLength + 44; at < saved.Length - 16; at += 7) // a damaged record never opens as something else
        {
            var damaged = (byte[])saved.Clone();
            damaged[at] ^= 0x55;
            try
            {
                var opened = BgdaExecutable.FromBytes(damaged, "x");
                Assert.That(opened.GetStat(BgdaClass.DrowRanger, 3), Is.EqualTo(21), $"damaged at {at}");
            }
            catch (NotSupportedException)
            {
                // refused
            }
        }
    }

    // ═══════════════════════════════ the tables, read at the US game's addresses ═══════════════════════════════

    [Test]
    public void XpStatsAndItemsGoToTheirUsPlaces()
    {
        var exe = Stock();
        var xp = Enumerable.Range(0, 40).Select(i => i * 65_000).ToArray(); // from level 17 on they look like addresses
        exe.SetXpTable(xp);
        exe.SetStat(BgdaClass.ElvenSorceress, 1, 29);
        var items = exe.GetItems();
        var sword = items[12].Clone();
        (sword.Weight, sword.Price, sword.DamageMin, sword.DamageMax) = (7.5f, 2_600_000, 11, 44);
        var scroll = items[55].Clone();
        scroll.Name = "t18";
        var edits = new ItemEdits { MaterialMultipliers = new[] { 0f, 1.5f, 2.25f, 3f, 5f }, StanceWeights = new[] { 1f, 2f, 3f, 4f, 5f, 6f } };
        edits.Items.AddRange(new[] { sword, scroll });
        edits.Loot[LootModifierList.RingsAndAmulets] = exe.GetLootModifiers(LootModifierList.RingsAndAmulets).Select(_ => 7ul).ToArray();
        exe.ApplyItemEdits(edits);
        var models = exe.GetItemModels();
        exe.SetItemModel(3, models[9].Vif, models[9].Tex);
        var file = exe.ToArray();

        Assert.That(Enumerable.Range(0, 40).Select(i => Int(file, Xp + 4 * i)), Is.EqualTo(xp));
        Assert.That(Int(file, Xp + 160), Is.EqualTo(99_999_999));
        Assert.That(Int(file, Stats + 4 * 7), Is.EqualTo(29));
        var at = ItemTable + 12 * 0x30 - VaToFile;
        Assert.That(Text(file, Word(file, ItemTable + 12 * 0x30)), Is.EqualTo("longsword"));
        Assert.That(file.AsSpan(at + 4, 0x2C).IndexOf(BitConverter.GetBytes(2_600_000)), Is.GreaterThan(-1), "the price");
        Assert.That(file.AsSpan(at + 4, 0x2C).IndexOf(BitConverter.GetBytes(7.5f)), Is.GreaterThan(-1), "the weight");
        Assert.That(Text(file, Word(file, ItemTable + 55 * 0x30)), Is.EqualTo("t18"));
        Assert.That((Text(file, Word(file, ModelTable + 3 * 16)), Text(file, Word(file, ModelTable + 3 * 16 + 4))), Is.EqualTo((models[9].Vif, models[9].Tex)));

        var back = BgdaExecutable.FromBytes(file, "back");
        Assert.That(back.GetXpTable(), Is.EqualTo(xp));
        Assert.That((back.GetItems()[12].Price, back.GetItems()[55].Name), Is.EqualTo((2_600_000, "t18")));
        Assert.That(back.GetMaterialMultipliers(), Is.EqualTo(new[] { 0f, 1.5f, 2.25f, 3f, 5f }));
        Assert.That(back.GetLootModifiers(LootModifierList.RingsAndAmulets).All(v => v == 7), Is.True);
    }

    [Test]
    public void ShopsSellWhatWasPutInThem()
    {
        // five entries by hand: Bartley's arrows (text near the game's own only), his longsword+1+fire, his healing potion, Branoch's dagger, and
        // Extreme's healing potions, whose two halves are 59 instructions apart
        var exe = Stock();
        var entries = exe.GetShopEntries();
        int Find(ShopStock stock, string text) => entries.First(e => e.Stock == stock && e.Text == text).Number;
        var near = exe.NearbyShopTexts(exe.GetItems());
        Assert.That(near, Does.Contain("club"));
        exe.SetShopTexts(new Dictionary<int, string>
        {
            [Find(ShopStock.Bartley, "arrows")] = "club",
            [Find(ShopStock.Bartley, "longsword+1+fire")] = "greatsword+masterwork+3+ice",
            [Find(ShopStock.Bartley, "healingpotion")] = "recallpotion",
            [Find(ShopStock.Branoch, "dagger+mithril+iceburst")] = "scimitar",
            [Find(ShopStock.Extreme, "exhealingpotion")] = "rejuvpotion"
        });
        var file = exe.ToArray();
        // (EU 0x001704C8 / 0x001704D0, 0x00170674 / 0x00170678, 0x00170914 / 0x00170920, 0x001709DC / 0x001709E4 and 0x00170308 / 0x001703F4)
        Assert.That(Text(file, Address(file, UsVersion.ToUs(0x001704C8)!.Value, UsVersion.ToUs(0x001704D0)!.Value)), Is.EqualTo("club"));
        Assert.That(Text(file, Address(file, UsVersion.ToUs(0x00170674)!.Value, UsVersion.ToUs(0x00170678)!.Value)), Is.EqualTo("greatsword+masterwork+3+ice"));
        Assert.That(Text(file, Address(file, UsVersion.ToUs(0x00170914)!.Value, UsVersion.ToUs(0x00170920)!.Value)), Is.EqualTo("recallpotion"));
        Assert.That(Text(file, Address(file, UsVersion.ToUs(0x001709DC)!.Value, UsVersion.ToUs(0x001709E4)!.Value)), Is.EqualTo("scimitar"));
        Assert.That(Text(file, Address(file, UsVersion.ToUs(0x00170308)!.Value, UsVersion.ToUs(0x001703F4)!.Value)), Is.EqualTo("rejuvpotion"));
        Assert.That(BgdaExecutable.FromBytes(file, "x").GetShopEntries().Select(e => e.Text), Is.EqualTo(exe.GetShopEntries().Select(e => e.Text)));
    }

    /// <summary>Every item text the arrows entries can take must be in the US code's reach too: a save refuses one that isn't.</summary>
    [Test]
    public void EveryTextTheWindowsOfferCanBeSaved()
    {
        var exe = Stock();
        var items = exe.GetItems();
        var arrows = exe.GetShopEntries().Where(e => !e.AnyText).ToList();
        Assert.That(arrows.Count, Is.EqualTo(4));
        var texts = exe.NearbyShopTexts(items).Where(t => items[ItemText.Parse(t, items).ItemIndex].Category == ItemCategory.Weapon).ToList();
        Assert.That(texts.Count, Is.GreaterThan(5));
        foreach (var chunk in texts.Chunk(4))
        {
            var one = exe.Copy();
            one.SetShopTexts(chunk.Select((t, i) => (arrows[i].Number, t)).ToDictionary(x => x.Number, x => x.t));
            Assert.That(Reopen(one).GetShopEntries()[arrows[0].Number].Text, Is.EqualTo(chunk[0]));
        }
    }

    [Test]
    public void MonstersKeepTheUsGamesOwnInstructions()
    {
        var monsters = BgdaMonsters.FromBytes((byte[])_us.Clone(), "x");
        var list = monsters.GetMonsters();
        var bugbears = list.Where(m => m.Name == "BugBear").ToList();
        Assert.That(bugbears.Where(m => !m.IsEditable).Select(m => m.Multiplier), Is.EqualTo(new float?[] { 2f, 2.2f, null }), "weaker than the EU game's 2.5 and 3");

        var slime = list.First(m => m.Name == "Slime" && m.Kind == MonsterHpKind.Immediate);
        var eldrith = list.First(m => m.Name == "Eldrith" && m.Kind == MonsterHpKind.DirectHp);
        Assert.That(eldrith.DirectHp, Is.EqualTo(1500));
        monsters.SetMultiplier(slime, 20f, out _);
        monsters.SetDirectHp(eldrith, 4000);
        var path = Path.Combine(Path.GetTempPath(), "BgdaUsVersionTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            monsters.Save(path);
            var file = File.ReadAllBytes(path);
            Assert.That(Word(file, 0x001D47A4), Is.EqualTo(0x24020FA0u), "li v0, 4000: the EU game uses v1");
            Assert.That(BitConverter.ToUInt32(file, monsters.PatchOffsetInFile(slime)), Is.EqualTo(0x3C0141A0u));
            Assert.That(Changed(file).Count, Is.EqualTo(26 + 2));

            // over a file with other changes, as Executable Tuning saves them
            var exe = BgdaExecutable.Open(path);
            exe.SetStat(BgdaClass.DwarvenFighter, 0, 28);
            exe.Save(path);
            var both = BgdaMonsters.Open(path);
            Assert.That(both.GetMonsters().First(m => m.Name == "Eldrith" && m.Kind == MonsterHpKind.DirectHp).DirectHp, Is.EqualTo(4000));
            Assert.That(Int(File.ReadAllBytes(path), Stats + 4 * 12), Is.EqualTo(28));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void DifficultyTablesAreFoundWhereTheUsCodeIs()
    {
        var exe = Stock();
        var stock = exe.GetDifficultyScaling();
        Assert.That(stock.SameAs(BgdaExecutable.StockDifficulty()), Is.True);
        var mine = stock.Clone();
        mine.MonsterHp[2] = 2.75f;
        mine.BossHp[0] = 0.25f;
        mine.MonsterDamage[0] = BitConverter.Int32BitsToSingle(0x3C300020); // 0.0107: as an instruction, half of an address
        exe.SetDifficultyScaling(mine);
        var file = exe.ToArray();
        float Float(int va) => BitConverter.ToSingle(file, va - VaToFile);
        // the monster code starts at 0x0010D768: lui at 7 words on, then the loads of its three tables; the boss code at 0x0012C860
        Assert.That(Float(Address(file, 0x0010D768 + 4 * 7, 0x0010D768 + 4 * 9) + 8), Is.EqualTo(2.75f));
        Assert.That(Float(Address(file, 0x0010D768 + 4 * 7, 0x0010D768 + 4 * 10) + 8), Is.EqualTo(2f), "Hard's damage");
        Assert.That(Float(Address(file, 0x0010D768 + 4 * 7, 0x0010D768 + 4 * 12) + 12), Is.EqualTo(30f), "Extreme's level");
        Assert.That(Float(Address(file, 0x0012C860 + 4 * 6, 0x0012C860 + 4 * 8)), Is.EqualTo(0.25f));
        var back = Reopen(exe);
        Assert.That(back.GetDifficultyScaling().SameAs(mine), Is.True);
        back.SetDifficultyScaling(stock);
        Assert.That(back.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "the stock values put the game's code back");
    }

    // ═══════════════════════════════ story flags and new areas ═══════════════════════════════

    [Test]
    public void StoryFlagsMakeATableTheUsGameCanRead()
    {
        var names = Enumerable.Range(1, 40).Select(i => i % 2 == 0 ? $"t{i}" : $"aLongerName_{i}").ToList(); // "t18" and its end look like an address
        var exe = Stock();
        exe.SetMoreFlags(names);
        var file = exe.ToArray();
        var read = new List<string>();
        for (var at = Int(file, FlagTableLink); at != 0;)
        {
            while (Word(file, at) != 0)
            {
                read.Add(Text(file, Word(file, at)));
                at += 8;
            }

            at = Int(file, at + 4);
        }

        Assert.That(read, Is.EqualTo(names));
        var back = Reopen(exe);
        Assert.That(back.GetMoreFlags(), Is.EqualTo(names));
        back.SetMoreFlags(Array.Empty<string>());
        Assert.That(back.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "taken out");
    }

    [Test]
    public void LevelSettingsAreWholeRowsFromTheUsTable()
    {
        var exe = Stock();
        Assert.That((exe.LevelRowSlots, exe.GetLevelRowsRoom()!.FreeRowSlots, exe.GetLevelRowsRoom()!.RowSlots), Is.EqualTo((5, 5, 5)));
        var levels = new List<LevelRowSetting>
        {
            LevelRowSetting.OwnRow("t18", "default", 0x00200000), LevelRowSetting.OwnRow("house", "tavern", 0x00100020), LevelRowSetting.UsingRow("yard", "town"),
            LevelRowSetting.OwnRow("deep_1", "mine1", 0x00100001), LevelRowSetting.OwnRow("deep_2", "mine2", 0x00100002), LevelRowSetting.OwnRow("deep_3", "mine3", 0x00100003)
        };
        exe.SetLevelRows(levels);
        var file = exe.ToArray();
        var hook = (int)((Word(file, 0x001824C8) & 0x03FFFFFF) << 2);
        Assert.That((Word(file, 0x001824C8) >> 26, hook), Is.EqualTo((2u, 0x001D4680)), "the loader's jump to the code");
        int Jump(int at) => (int)((Word(file, at) & 0x03FFFFFF) << 2);
        Assert.That((Jump(hook + 4 * 15), Jump(hook + 4 * 17)), Is.EqualTo((0x001824F4, 0x001824D8)), "the code's jumps back to the loader");
        var list = Address(file, hook, hook + 4);
        foreach (var level in levels)
        {
            Assert.That(Text(file, Word(file, list)), Is.EqualTo(level.Name));
            var (offset, row) = (Int(file, list + 4), Int(file, list + 8));
            Assert.That(offset, Is.EqualTo(row * 56), level.Name);
            Assert.That(row < 0, Is.EqualTo(level.IsOwn), level.Name);
            if (level.IsOwn)
            {
                Assert.That(Word(file, LevelTable + offset + 0x34), Is.EqualTo(level.Flags), level.Name);
                var like = BgdaExecutable.LevelRowsStockTable.First(r => r.Name == level.Base).Index;
                Assert.That(file.AsSpan(LevelTable + offset + 4 - VaToFile, 0x30).SequenceEqual(_us.AsSpan(LevelTable + like * 56 + 4 - VaToFile, 0x30)), Is.True, level.Name);
            }

            list += 12;
        }

        Assert.That(Word(file, list), Is.EqualTo(0u), "the list's end");
        Assert.That(Reopen(exe).GetLevelRowSettings(), Is.EqualTo(levels));

        // six rows of its own fit the EU file, not this one: refused before anything is written
        levels[2] = LevelRowSetting.OwnRow("yard", "town", 0x00080001);
        Assert.That(exe.LevelRowsProblem(levels), Does.Contain("room for only 5"));
        Assert.Throws<ArgumentException>(() => exe.SetLevelRows(levels));
        Assert.That(exe.ToArray().AsSpan().SequenceEqual(file), Is.True);
        exe.RemoveLevelRows();
        Assert.That(exe.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "taken out");
    }

    [Test]
    public void ActListsTakeNewLevels()
    {
        var exe = Stock();
        exe.SetActLists(new ActListsSettings(true, new[] { new ActListLevel(3, "shells1", 6656), new ActListLevel(4, "t18", 2176) }));
        var file = exe.ToArray();
        (string Name, int Bytes)[] Act(int act) => Enumerable.Range(0, Int(file, ActCounts + 4 * act - 4))
            .Select(i => (Text(file, Word(file, Int(file, ActPointers + 4 * act - 4) + 8 * i)), Int(file, Int(file, ActPointers + 4 * act - 4) + 8 * i + 4))).ToArray();
        Assert.That(Act(3).Length, Is.EqualTo(10));
        Assert.That((Act(3)[0], Act(3)[9]), Is.EqualTo((("chapel", 11900), ("shells1", 6656 - 2104))), "the stock levels with the EU version's room, then the new one");
        Assert.That(Act(4)[7], Is.EqualTo(("t18", 2176 - 2104)));
        Assert.That(Act(1).Length, Is.EqualTo(11));
        Assert.That((Word(file, 0x001FDBB0), Word(file, 0x001FDBB4)), Is.EqualTo((0x0240102Du, 0u)), "a level's own name on the save screen");
        var back = Reopen(exe);
        Assert.That(back.GetActListsSettings().Levels.Select(l => l.Name), Is.EqualTo(new[] { "shells1", "t18" }));
        back.RemoveActLists();
        Assert.That(back.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "taken out");
    }

    /// <summary>
    /// Room taken from the game's own levels for one in Act 1: the lists are read as the US game reads them, and the storing function's addresses are
    /// the US game's. (Run with the US game's own start-up and storing code in an emulator too, on 24 December 2026; not played yet.)
    /// </summary>
    [Test]
    public void ActListsTakeRoomFromTheGamesLevels()
    {
        var exe = Stock();
        var settings = new ActListsSettings(false, new[] { new ActListLevel(1, "docks1", 18432), new ActListLevel(3, "shells1", 6656) })
        {
            Resized = new[] { new ActListLevel(1, "town", 9856), new ActListLevel(1, "crypt1", 19328), new ActListLevel(1, "crypt2", 13312), new ActListLevel(1, "thieves3", 8576) }
        };
        exe.SetActLists(settings);
        exe.SetLevelRows(new[] { LevelRowSetting.OwnRow("docks1", "default", 0x00080000, 6) });
        var file = exe.ToArray();
        (string Name, int Block)[] Act(int act) => Enumerable.Range(0, Int(file, ActCounts + 4 * act - 4))
            .Select(i => (Text(file, Word(file, Int(file, ActPointers + 4 * act - 4) + 8 * i)), Int(file, Int(file, ActPointers + 4 * act - 4) + 8 * i + 4) + 2104 & ~0x7F)).ToArray();
        for (var act = 1; act <= 4; act++)
        {
            var want = BgdaExecutable.ActListsStockLevels(act).Select(l => settings.Resized.FirstOrDefault(r => r.Name == l.Name) ?? l).Concat(settings.Levels.Where(l => l.Act == act));
            Assert.That(Act(act), Is.EqualTo(want.Select(l => (l.Name, l.Block))), $"act {act}");
        }

        // where the US game stores a level: its own directory (0x00608480), names compared and copied, the lists' pointers, and the store itself
        int Jump(int at) => (int)((Word(file, at) & 0x03FFFFFF) << 2);
        Assert.That((Address(file, 0x001F4AFC, 0x001F4B00), Address(file, 0x001F4B78, 0x001F4B7C)), Is.EqualTo((0x00608480, 0x006085D0)));
        Assert.That(new[] { 0x001F4AEC, 0x001F4B14, 0x001F4B24, 0x001F4B64, 0x001F4B80, 0x001F4BB4 }.Select(Jump),
            Is.EqualTo(new[] { 0x001F4BAC, 0x002255E0, 0x001F4BAC, 0x00225724, 0x001FDFA8, 0x001FDE10 }));
        Assert.That(Address(file, 0x001F4BC8, 0x001F4BD4), Is.EqualTo(ActPointers));
        Assert.That(Enumerable.Range(1, 4).SelectMany(Act).Select(l => l.Name).Except(new[] { "docks1", "shells1" }).Count(), Is.EqualTo(46));
        for (var act = 1; act <= 4; act++)
        {
            for (var i = 0; i < Act(act).Length; i++)
                Assert.That(Word(file, Int(file, ActPointers + 4 * act - 4) + 8 * i) < 0x00310000, Is.EqualTo(Act(act)[i].Name is "docks1" or "shells1"), "an added level's name is below 0x00310000");
        }

        var back = Reopen(exe);
        Assert.That(back.GetActListsSettings().Levels, Is.EqualTo(settings.Levels));
        Assert.That(back.GetActListsSettings().Resized, Is.EqualTo(settings.Resized));
        Assert.That(back.GetLevelRows().Single().Level, Is.EqualTo(6f));
        Assert.That(BitConverter.ToSingle(file, LevelTable + Int(file, Address(file, 0x001D4680, 0x001D4684) + 4) + 4 - VaToFile), Is.EqualTo(6f), "the row's area level");
        back.RemoveActLists();
        back.RemoveLevelRows();
        Assert.That(back.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "taken out");
    }

    // ═══════════════════════════════ the ItemProp fix, the spiders and Shadows ═══════════════════════════════

    /// <summary>
    /// The US files with these patches in, byte for byte (the game's own bytes, before the record). The code was assembled a second time for the
    /// US game from the patches' sources, without the converter, and gave the same bytes; those passed the patches' emulated tests on the US game's code.
    /// </summary>
    [TestCase("i", "969da813f4dce31564e62a2625c44d26c4bc18676ce80926925a04a8450dc462")]
    [TestCase("s", "30aecf3a8cc450f92415f0a6b83ba9b9bb2013d2bad78f8e43bcd552fe6c5b07")]
    [TestCase("h", "0625ab441896f327cb8d5a86f0a29c3c79619e9e8059fe88fe0dba3c9e061f63")]
    [TestCase("ish", "b9a96ee650f212b40281d71036158ec31f8d802ce4f8cc1ec585742f1770998e")]
    public void NewMonstersAndTheItemPropFixComeOutAsTested(string which, string sha256)
    {
        var exe = Stock();
        if (which.Contains('i')) exe.SetItemPropFix(true);
        if (which.Contains('s')) exe.SetSpiders(true);
        if (which.Contains('h')) exe.SetShadows(true);
        var game = exe.ToArray().AsSpan(0, _us.Length).ToArray();
        Assert.That(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(game)).ToLowerInvariant(), Is.EqualTo(sha256));

        var back = Reopen(exe);
        Assert.That(back.GetItemPropFixState(), Is.EqualTo(which.Contains('i') ? ItemPropFixState.On : ItemPropFixState.Off));
        Assert.That(back.GetSpidersState(), Is.EqualTo(which.Contains('s') ? SpidersState.On : SpidersState.Off));
        Assert.That(back.GetShadowsState(), Is.EqualTo(which.Contains('h') ? ShadowsState.On : ShadowsState.Off));
        Assert.That(BgdaPatchNotes.Compare(Stock(), back, BgdaMonsters.FromBytes(_us, "x"), BgdaMonsters.FromBytes(exe.ToArray(), "x")).Features, Has.Count.EqualTo(which.Length), "the patch notes name each");

        back.SetItemPropFix(false);
        back.SetSpiders(false);
        back.SetShadows(false);
        Assert.That(back.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "taken out");
    }

    /// <summary>The US game runs 60 frames a second to the EU's 50, and counts how slowed a creature is up to 60, not 50.</summary>
    [Test]
    public void NewMonstersKeepTheirTimesInSeconds()
    {
        var exe = Stock();
        exe.SetSpiders(true);
        exe.SetShadows(true);
        var us = exe.ToArray();
        uint At(int euVa) => BitConverter.ToUInt32(us, UsVersion.ToUs(euVa)!.Value - UsVersion.VaToFile);
        Assert.That(At(0x00222FD0), Is.EqualTo(0x007900F0), "a Phase Spider's blinks: 240 + 0 to 120 frames");
        Assert.That(At(0x00311790), Is.EqualTo(0x00310030), "a Shadow's touches: 48 + 0 to 48");
        Assert.That(At(0x00311794), Is.EqualTo(0x007900F0), "its blinks: 240 + 0 to 120");
        Assert.That(At(0x00311798), Is.EqualTo(0x001D003C), "its fade 60, its glow 29");
        Assert.That(At(0x0031179C), Is.EqualTo(0x003C000F), "its pauses: 15 hit, 60 stuck");
        Assert.That(At(0x003117A0), Is.EqualTo(0x00000024), "36 between a blink and a touch");
        foreach (var held in new[] { 0x0010E194, 0x0012ADE4, 0x0019840C }) Assert.That(At(held), Is.EqualTo(0x2D4A003C), "sltiu t2, t2, 60");
    }

    // ═══════════════════════════════ what isn't converted ═══════════════════════════════

    [Test]
    public void WhatIsntConvertedIsSwitchedOff()
    {
        var exe = Stock();
        var details = new List<string>();
        void Off(Enum state, string detail)
        {
            Assert.That(state.ToString(), Is.EqualTo("Unrecognized").Or.EqualTo("Unknown"));
            details.Add(detail);
        }

        string d;
        Off(exe.GetThreePlayerState(out d), d);
        Off(exe.GetHudLayoutState(out d), d);
        Off(exe.GetBorrowedSpellsState(out d), d);
        Off(exe.GetMiniBeholdersState(out d), d);
        Off(exe.GetChampionsState(out d), d);
        Off(exe.GetWyrmlingsState(out d), d);
        Off(exe.GetCorrosiveState(out d), d);
        Off(exe.GetWisdomCharismaState(out d), d);
        Off(exe.GetWhoMayUseState(out d), d);
        Off(exe.GetGlowStylesState(out d), d);
        Off(exe.GetShopExtrasState(out d), d);
        Off(exe.GetPropModelsState(out d), d);
        details.AddRange(new[] { exe.FeatsProblem()!, exe.ItemRoomProblem()!, exe.ModelTableMoveProblem()! });
        Assert.That(details.All(t => t.EndsWith("for the US version (SLUS_200.35) yet.")), Is.True, string.Join("\n", details));
        Assert.That(exe.GetFeatPreviewState(), Is.EqualTo(FeatPreviewState.Unrecognized));

        Assert.Throws<InvalidOperationException>(() => exe.EnableThreePlayers());
        Assert.Throws<InvalidOperationException>(() => exe.SetMiniBeholders(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetChampions(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetWyrmlings(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetWhoMayUse(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetWisdomCharisma(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetPropModels(true));
        Assert.That(exe.ToArray().AsSpan().SequenceEqual(Stock().ToArray()), Is.True, "nothing was changed");
    }

    [Test]
    public void AChangeThatIsntConvertedCantBeSaved()
    {
        var exe = Stock();
        exe.SetFeatEnergy(0, 3f); // the window's page is read-only
        var path = Path.Combine(Path.GetTempPath(), "BgdaUsVersionTests-" + Guid.NewGuid().ToString("N"));
        Assert.That(Assert.Throws<UsConversionException>(() => exe.Save(path))!.Message, Does.Contain("isn't converted for it yet"));
        Assert.That(File.Exists(path), Is.False);
    }

    // ═══════════════════════════════ both versions ═══════════════════════════════

    /// <summary>The same edits made to an EU and a US file read back the same: flags, areas, items and shops together, some twice.</summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void TheSameEditsReadBackTheSame(int seed)
    {
        if (_eu == null) Assert.Ignore("Test_files/SLES_506.72 isn't the stock EU executable.");
        string Edit(byte[] stock)
        {
            var r = new Random(seed);
            var exe = BgdaExecutable.FromBytes((byte[])stock.Clone(), "x");
            for (var pass = 0; pass < 2; pass++)
            {
                exe.SetXpTable(Enumerable.Range(0, 40).Select(i => i * (1 + r.Next(1, 200_000) / 40 * 40)).Select((v, i) => v + i).OrderBy(v => v).ToArray());
                var edits = new ItemEdits();
                foreach (var item in exe.GetItems().Where(_ => r.Next(2) == 0))
                {
                    var i = item.Clone();
                    (i.Weight, i.Price, i.DamageMin) = ((float)r.NextDouble() * 30, r.Next(3_000_000), 0);
                    edits.Items.Add(i);
                }

                exe.ApplyItemEdits(edits);
                var weapons = exe.GetItems().Where(i => i.Category == ItemCategory.Weapon && i.Slot != ItemSlot.Ammunition).ToList();
                exe.SetShopTexts(exe.GetShopEntries().Where(e => e.List == ItemCategory.Weapon && e.AnyText && r.Next(4) == 0)
                    .ToDictionary(e => e.Number, _ => weapons[r.Next(weapons.Count)].Name + (r.Next(2) == 0 ? "+1" : "")));
                exe.SetMoreFlags(Enumerable.Range(1, r.Next(1, 46)).Select(i => $"q{i}{new string('x', r.Next(5))}").ToList());
                exe.SetLevelRows(Enumerable.Range(1, r.Next(1, 6)).Select(i => LevelRowSetting.OwnRow($"lv{i}", "swamp1", (uint)r.Next(1 << 26), r.Next(2) == 0 ? null : r.Next(1, 31))).ToList());
                var room = 128 * r.Next(30, 60);
                exe.SetActLists(new ActListsSettings(r.Next(2) == 0, r.Next(3) == 0 ? new[] { new ActListLevel(4, "lv1", 2176 + 128 * r.Next(9)) }
                    : new[] { new ActListLevel(1, "lv2", room), new ActListLevel(4, "lv1", 2176 + 128 * r.Next(9)) }) { Resized = new[] { new ActListLevel(1, "crypt1", 26112 - room) } });
                exe.SetFriendlyCats(r.Next(2) == 0);
                exe.SetItemPropFix(r.Next(2) == 0);
                exe.SetSpiders(r.Next(2) == 0);
                exe.SetShadows(r.Next(2) == 0);
                exe = Reopen(exe);
            }

            return string.Join("\n", exe.GetXpTable()) + string.Join("\n", exe.GetItems().Select(i => $"{i.Name} {i.Weight} {i.Price} {i.DamageMin} {i.Model}")) +
                   string.Join("\n", exe.GetShopEntries().Select(e => e.Text)) + string.Join(" ", exe.GetMoreFlags()) + string.Join("\n", exe.GetLevelRowSettings()) +
                   string.Join("\n", exe.GetActListsSettings().Levels) + string.Join("\n", exe.GetActListsSettings().Resized) + exe.GetActListsSettings().OwnNameAsKey + exe.GetFriendlyCatsState() +
                   exe.GetItemPropFixState() + exe.GetSpidersState() + exe.GetShadowsState();
        }

        Assert.That(Edit(_us), Is.EqualTo(Edit(_eu!)));
    }

    [Test]
    public void PatchNotesNameTheUsVersion()
    {
        var before = Stock();
        var after = Stock();
        after.SetStat(BgdaClass.HumanArcaneArcher, 0, 25);
        var bytes = after.ToArray();
        var notes = BgdaPatchNotes.Compare(before, BgdaExecutable.FromBytes(bytes, "x"), BgdaMonsters.FromBytes(_us, "x"), BgdaMonsters.FromBytes(bytes, "x"));
        Assert.That(notes.ChangeCount, Is.EqualTo(1), "one change, and no monster's");
        Assert.That(notes.Features, Is.Empty);
        Assert.That(BgdaPatchNotes.IsOriginalGame(_us), Is.True);
        var text = BgdaPatchNotes.ToMarkdown(notes, new PatchNotesInfo { OpenedIsOriginal = true, Version = after.Version });
        Assert.That(text, Does.Contain("US SLUS_200.35, unmodified").And.Contain(BgdaExecutable.UsStateRoomNote));
    }
}
