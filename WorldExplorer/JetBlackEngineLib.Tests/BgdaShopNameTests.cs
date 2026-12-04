using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Shop entries that sell an added item by its bare name point at the name in the item table's room instead of taking
/// a copy in the shops' small text pool (BgdaExecutable.Shops.cs). Against the stock executable in Test_files (skipped
/// when it is not there).
/// </summary>
[TestFixture]
public class BgdaShopNameTests
{
    private string _stockPath = "", _workDir = "";
    private const int VaToFile = 0xFF000;

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        _stockPath = Path.Combine(dir!.FullName, "Test_files", "SLES_506.72");
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaShopNameTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private (BgdaExecutable Exe, byte[] Bytes) SaveAndReopen(BgdaExecutable exe, string name)
    {
        var path = Path.Combine(_workDir, name);
        exe.Save(path);
        return (BgdaExecutable.Open(path), File.ReadAllBytes(path));
    }

    private BgdaExecutable ThreePlayers(string name)
    {
        var exe = BgdaExecutable.Open(_stockPath);
        exe.EnableThreePlayers();
        return SaveAndReopen(exe, name).Exe;
    }

    private static GameItem Copy(BgdaExecutable exe, string from, string name)
    {
        var item = exe.GetItems().Single(i => i.Name == from).Clone();
        item.Name = name;
        return item;
    }

    private static int Entry(BgdaExecutable exe, ShopStock stock, string text) =>
        exe.GetShopEntries().First(e => e.Stock == stock && e.Text == text).Number;

    private static int Count(byte[] bytes, string text)
    {
        var pattern = Encoding.ASCII.GetBytes("\0" + text + "\0");
        var n = 0;
        for (var i = 0; i + pattern.Length <= bytes.Length; i++)
        {
            if (bytes.AsSpan(i, pattern.Length).SequenceEqual(pattern)) n++;
        }

        return n;
    }

    [Test]
    public void AnAddedItemsBareName_IsPointedAt_NotCopied()
    {
        var exe = ThreePlayers("three.elf");
        exe.AddItem(Copy(exe, "leatherarmor", "testrobe"));
        var robe = Entry(exe, ShopStock.Bartley, "leatherarmor");
        var boots = Entry(exe, ShopStock.Bartley, "leatherboots");
        exe.SetShopTexts(new Dictionary<int, string> { [robe] = "testrobe", [boots] = "testrobe+1" });
        var (back, bytes) = SaveAndReopen(exe, "sold.elf");
        var entries = back.GetShopEntries();
        Assert.That((entries[robe].Text, entries[boots].Text), Is.EqualTo(("testrobe", "testrobe+1")));
        Assert.That((back.ShopsProblem(), back.ItemsProblem(), back.ItemRoomProblem()), Is.EqualTo(((string?)null, (string?)null, (string?)null)));
        Assert.That(Count(bytes, "testrobe"), Is.EqualTo(1), "the name is in the item table only");
        Assert.That(Count(bytes, "testrobe+1"), Is.EqualTo(1), "text with a modifier still takes a string in the shops' pool");

        // the added items rewritten (another one before it): the entry still sells it
        var added = back.GetAddedItems();
        added.Insert(0, Copy(back, "leatherboots", "testboots"));
        back.SetAddedItems(added);
        var (again, _) = SaveAndReopen(back, "moved.elf");
        Assert.That(again.GetItems()[82].Name, Is.EqualTo("testrobe"));
        Assert.That(again.GetShopEntries()[robe].Text, Is.EqualTo("testrobe"));
        Assert.That((again.ShopsProblem(), again.ItemRoomProblem()), Is.EqualTo(((string?)null, (string?)null)));

        // an item a shop sells by name can't go on its own; with the shop changed in the same edit it can
        var e = Assert.Throws<ArgumentException>(() => again.SetAddedItems(again.GetAddedItems().Where(i => i.Name != "testrobe").ToList()));
        Assert.That(e!.Message, Does.Contain("sells \"testrobe\""));
        Assert.That(again.GetShopEntries()[robe].Text, Is.EqualTo("testrobe"), "nothing changed");
        var edits = new ItemEdits { AddedItems = again.GetAddedItems().Where(i => i.Name != "testrobe").ToList() };
        edits.ShopTexts[robe] = "testboots";
        edits.ShopTexts[boots] = "leatherboots";
        again.ApplyItemEdits(edits);
        var (last, lastBytes) = SaveAndReopen(again, "gone.elf");
        Assert.That(last.GetShopEntries()[robe].Text, Is.EqualTo("testboots"));
        Assert.That(last.GetShopEntries()[boots].Text, Is.EqualTo("leatherboots"));
        Assert.That(Count(lastBytes, "testrobe") + Count(lastBytes, "testrobe+1"), Is.EqualTo(0));
        Assert.That(last.GetAddedItems().Select(i => i.Name), Is.EqualTo(new[] { "testboots" }));
    }

    [Test]
    public void StockNames_AndTheArrowsEntries_AreAsBefore()
    {
        var exe = ThreePlayers("three2.elf");
        var before = File.ReadAllBytes(Path.Combine(_workDir, "three2.elf"));
        var robe = Entry(exe, ShopStock.Bartley, "leatherarmor");
        exe.SetShopTexts(new Dictionary<int, string> { [robe] = "chainmail" });
        var (back, bytes) = SaveAndReopen(exe, "stock-name.elf");
        Assert.That(back.GetShopEntries()[robe].Text, Is.EqualTo("chainmail"));
        Assert.That(Count(bytes, "chainmail"), Is.EqualTo(Count(before, "chainmail")), "pointed at text the game has");
        exe.AddItem(Copy(exe, "arrows", "testarrows"));
        var arrows = exe.GetShopEntries().First(e => !e.AnyText).Number;
        // the arrows entries share their lui: only text near them
        Assert.Throws<ArgumentException>(() => exe.SetShopTexts(new Dictionary<int, string> { [arrows] = "testarrows" }));
    }
}
