using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The ItemProp fix (BgdaExecutable.ItemProp.cs) on the stock PAL executable in Test_files (skipped when it is not
/// present), with every other patch WorldExplorer writes, and the item= property as the game reads it
/// (LevelObjects.ItemPropText). The fix was confirmed in the game: with the word at 0x0011E674 a nop, MineCamp's
/// ItemProp with item=mace+1 became a shortbow (PCSX2, 29 Nov 2026).
/// </summary>
[TestFixture]
public class BgdaItemPropTests
{
    private const int FixFileOffset = 0x1F674;

    /// <summary>The stock executable with the fix: the one word a nop (as Python writes it from the stock file).</summary>
    private const string FixedMd5 = "a3bc513ce7f91f4673954635d2857e9f";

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaItemPropTests-" + Guid.NewGuid().ToString("N"));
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

    // ─────────────────────────────── the fix ───────────────────────────────

    [Test]
    public void StockHasTheGamesInstruction()
    {
        Assert.That(_stockBytes.Skip(FixFileOffset).Take(4).ToArray(), Is.EqualTo(new byte[] { 0x2C, 0x00, 0x27, 0x8E }),
            "lw a3, 0x2C(s1) at 0x0011E674");
        var exe = Stock();
        Assert.That(exe.GetItemPropFixState(out var detail), Is.EqualTo(ItemPropFixState.Off));
        Assert.That(detail, Does.Contain("healing potion"));
        Assert.That(exe.HasItemPropFix, Is.False);
    }

    [Test]
    public void TheFixIsOneNop()
    {
        var exe = Stock();
        exe.SetItemPropFix(true);
        var (reopened, bytes) = SaveAndReopen(exe, "fixed");
        Assert.That(Differences(_stockBytes, bytes), Is.EqualTo(new[] { FixFileOffset, FixFileOffset + 2, FixFileOffset + 3 }),
            "2C 00 27 8E -> 00 00 00 00 (the second byte is 0 already)");
        Assert.That(bytes.Skip(FixFileOffset).Take(4).ToArray(), Is.EqualTo(new byte[4]));
        Assert.That(bytes, Has.Length.EqualTo(_stockBytes.Length));
        Assert.That(Md5(bytes), Is.EqualTo(FixedMd5));
        Assert.That(reopened.GetItemPropFixState(out var detail), Is.EqualTo(ItemPropFixState.On));
        Assert.That(detail, Does.Contain("item= property"));

        reopened.SetItemPropFix(true); // already in: nothing changes
        var (_, again) = SaveAndReopen(reopened, "fixed-again");
        Assert.That(again, Is.EqualTo(bytes));

        reopened.SetItemPropFix(false);
        var (off, restored) = SaveAndReopen(reopened, "unfixed");
        Assert.That(restored, Is.EqualTo(_stockBytes), "taking it out gives the game's file back");
        Assert.That(off.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.Off));
    }

    [TestCase(0x0011E640, "move a2, zero")]
    [TestCase(0x0011E62C, "move s1, a0")]
    [TestCase(0x0011E6AC, "jal 0x0010B158")]
    [TestCase(0x001266A8, "move a3, s5 in the factory")]
    [TestCase(0x001266C4, "jal 0x0011E620 in the factory")]
    [TestCase(0x0011E674, "the instruction itself, neither the game's nor the fix")]
    public void ChangedCodeIsLeftAlone(int va, string what)
    {
        var bytes = (byte[])_stockBytes.Clone();
        bytes[va - 0xFF000] ^= 0x01;
        var exe = FromBytes(bytes, "changed");
        Assert.That(exe.GetItemPropFixState(out var detail), Is.EqualTo(ItemPropFixState.Unknown), what);
        Assert.That(detail, Does.Contain("leaves"));
        Assert.Throws<InvalidOperationException>(() => exe.SetItemPropFix(true));
        Assert.Throws<InvalidOperationException>(() => exe.SetItemPropFix(false));
        var (_, saved) = SaveAndReopen(exe, "changed-saved");
        Assert.That(saved, Is.EqualTo(bytes), "nothing written");
    }

    [Test]
    public void ItemEditsPutTheFixInAndTakeItOut()
    {
        var exe = Stock();
        var on = new ItemEdits { ItemPropFix = true };
        Assert.That(on.IsEmpty, Is.False);
        exe.ApplyItemEdits(on);
        Assert.That(exe.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.On));
        exe.ApplyItemEdits(new ItemEdits { ItemPropFix = false });
        Assert.That(exe.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.Off));
        Assert.That(new ItemEdits().IsEmpty, Is.True);
    }

    [Test]
    public void ARefusedEditWritesNoFix()
    {
        var exe = Stock();
        var number = exe.GetShopEntries().First(e => e.List == ItemCategory.Weapon).Number;
        var edits = new ItemEdits { ItemPropFix = true };
        edits.ShopTexts[number] = "nosuchitem+1";
        Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(edits));
        Assert.That(exe.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.Off), "all or nothing");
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
            exe.SetBorrowedSpells(BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings), FeatPatch.EnemyAiParts);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        }

        // the others first, then the fix
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.Off), "no other patch touches the ItemProp code");
        var states = States(others);
        others.SetItemPropFix(true);
        var (fixedLast, fixedLastBytes) = SaveAndReopen(others, "others-fixed");
        Assert.That(fixedLast.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.On));
        Assert.That(States(fixedLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(Differences(othersBytes, fixedLastBytes), Is.EqualTo(new[] { FixFileOffset, FixFileOffset + 2, FixFileOffset + 3 }));

        // the fix first, then the others: the same file
        var second = Stock();
        second.SetItemPropFix(true);
        AllTheOthers(second);
        var (fixedFirst, fixedFirstBytes) = SaveAndReopen(second, "fixed-others");
        Assert.That(fixedFirst.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.On));
        Assert.That(fixedFirstBytes, Is.EqualTo(fixedLastBytes));

        // three players off and on again keep it
        fixedFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        fixedFirst.DisableThreePlayers();
        Assert.That(fixedFirst.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.On));
        fixedFirst.EnableThreePlayers();
        Assert.That(fixedFirst.GetItemPropFixState(), Is.EqualTo(ItemPropFixState.On));
    }

    private static string States(BgdaExecutable exe) => string.Join(", ",
        exe.GetThreePlayerState(), exe.GetHudLayoutState(), exe.GetCorrosiveState(), exe.GetGlowStylesState(),
        exe.GetBorrowedSpellsState(), exe.GetDifficultyState());

    // ─────────────────────────────── item= ───────────────────────────────

    [TestCase(new[] { "item=ltMace+1" }, "ltMace+1")]
    [TestCase(new[] { "noCollide=1", "item=gemred", "item=gemblue" }, "gemred")]
    [TestCase(new[] { "item=" }, "")]
    [TestCase(new[] { "Item=ltMace" }, null)]
    [TestCase(new[] { "item =ltMace" }, null)]
    [TestCase(new[] { " item=ltMace" }, null)]
    [TestCase(new[] { "itemx=ltMace" }, null)]
    [TestCase(new[] { "item" }, null)]
    [TestCase(new string[0], null)]
    public void ItemPropTextIsTheFirstItemProperty(string[] properties, string? expected)
    {
        Assert.That(LevelObjects.ItemPropText(properties), Is.EqualTo(expected));
    }

    [Test]
    public void PropertiesTheGameDoesNotReadAreNamed()
    {
        var unread = LevelObjects.ItemPropUnread(new[]
            { "item=ltMace+1", "item=dagger", "Item=staff", "item =club", " item=spear", "items=2", "callName=x" });
        Assert.That(unread, Has.Count.EqualTo(4));
        Assert.That(unread[0], Does.Contain("Only the first item= counts"));
        Assert.That(unread[0], Does.Contain("item=dagger"));
        Assert.That(unread[1], Does.Contain("Item=staff"));
        Assert.That(unread[2], Does.Contain("item =club"));
        Assert.That(unread[3], Does.Contain(" item=spear"));
        Assert.That(LevelObjects.ItemPropUnread(new[] { "item=ltMace+1", "lump=wine.lmp" }), Is.Empty);
    }

    [Test]
    public void AnItemPropKeepsItsPropertiesInObjectsOb()
    {
        var item = LevelObjects.Create(LevelObjects.ItemPropClass, -342.6f, -610.8f, -336.6f, 0, new[] { "item=ltMace+1" });
        var other = LevelObjects.Create("Chest", 1, 2, 3, 90, new[] { "t=*torrgeir", "item=gemred" });
        var bytes = ObEncoder.Encode(new[] { other, item }, 0);
        var decoded = ObDecoder.Decode(bytes, 0, bytes.Length);
        var back = decoded.Single(o => o.Name == LevelObjects.ItemPropClass);
        Assert.That(back.Properties, Is.EqualTo(new[] { "item=ltMace+1" }));
        Assert.That(LevelObjects.ItemPropText(back.Properties), Is.EqualTo("ltMace+1"));
    }

    // ─────────────────────────────── what the game makes ───────────────────────────────

    [Test]
    public void WithoutTheFixItIsAHealingPotion()
    {
        var exe = Stock();
        var check = exe.CheckItemProp(new[] { "item=ltMace+1" });
        Assert.That(check.Text, Is.EqualTo(LevelObjects.ItemPropDefault));
        Assert.That(check.Typed, Is.EqualTo("ltMace+1"));
        Assert.That(check.IsValid, Is.False);
        Assert.That(check.Problems[0], Does.Contain("doesn't have the ItemProp fix"));
        Assert.That(check.Problems[0], Does.Contain("healing potion"));
        Assert.That(exe.GetItems()[check.Parsed.ItemIndex].Name, Is.EqualTo("ltMace"), "what it would be with the fix");

        var none = exe.CheckItemProp(Array.Empty<string>());
        Assert.That(none.IsValid, Is.True, "no item= is a healing potion either way");
        Assert.That(exe.GetItems()[none.Parsed.ItemIndex].Name, Is.EqualTo("healingpotion"));
    }

    [Test]
    public void WithTheFixItIsTheItemTheTextNames()
    {
        var exe = Stock();
        exe.SetItemPropFix(true);
        var items = exe.GetItems();

        var mace = exe.CheckItemProp(new[] { "item=ltMace+1" });
        Assert.That(mace.IsValid, Is.True, string.Join(" ", mace.Problems));
        Assert.That(mace.Text, Is.EqualTo("ltMace+1"));
        Assert.That(items[mace.Parsed.ItemIndex].Name, Is.EqualTo("ltMace"));
        Assert.That(ItemBits.Enchantment(mace.Parsed.Flags), Is.EqualTo(1));

        var potion = exe.CheckItemProp(new[] { "noCollide=1" });
        Assert.That(potion.IsValid, Is.True);
        Assert.That(potion.Text, Is.EqualTo("healingpotion"));

        // what Pete tried first: no item is called "mace", so the game makes a shortbow
        var shortbow = exe.CheckItemProp(new[] { "item=mace+1" });
        Assert.That(shortbow.IsValid, Is.False);
        Assert.That(shortbow.Parsed.ItemIndex, Is.EqualTo(-1));
        Assert.That(shortbow.Problems.Single(), Does.Contain("no item called \"mace\""));
        Assert.That(shortbow.Problems.Single(), Does.Contain("shortbow"));

        var mithral = exe.CheckItemProp(new[] { "item=halberd+mithral+defense+4" });
        Assert.That(mithral.Problems.Single(), Does.Contain("mithril"));

        var unread = exe.CheckItemProp(new[] { "Item=ltMace+1" });
        Assert.That(unread.Text, Is.EqualTo("healingpotion"));
        Assert.That(unread.Problems.Single(), Does.Contain("item= exactly"));
    }

    [Test]
    public void AcidNeedsTheCorrosivePatch()
    {
        var exe = Stock();
        exe.SetItemPropFix(true);
        var without = exe.CheckItemProp(new[] { "item=longsword+2+acid" });
        Assert.That(without.Problems.Single(), Does.Contain("Corrosive patch"));
        exe.SetCorrosive(CorrosiveSettings.Default);
        var with = exe.CheckItemProp(new[] { "item=longsword+2+acid" });
        Assert.That(with.IsValid, Is.True, string.Join(" ", with.Problems));
        Assert.That(Corrosive.Uses(with.Parsed.Flags), Is.True);
    }

    [Test]
    public void AddedItemsCanLieInLevels()
    {
        var exe = Stock();
        exe.EnableThreePlayers();
        exe.SetItemPropFix(true);
        var orcbane = exe.GetItems().First(i => i.Name == "dagger").Clone();
        orcbane.Name = "orcbane";
        exe.AddItem(orcbane);
        var check = exe.CheckItemProp(new[] { "item=orcbane+2" });
        Assert.That(check.IsValid, Is.True, string.Join(" ", check.Problems));
        Assert.That(exe.GetItems()[check.Parsed.ItemIndex].Name, Is.EqualTo("orcbane"));
    }
}
