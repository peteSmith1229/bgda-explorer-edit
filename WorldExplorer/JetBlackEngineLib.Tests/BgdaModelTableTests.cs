using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The model table moved into the room after the item table, so models can be added (BgdaExecutable.ModelTable.cs), and
/// EQUIPMNT.LMP saved with the files it shares kept shared. Against the stock executable and EQUIPMNT.LMP in Test_files
/// (skipped when they are not there).
/// </summary>
[TestFixture]
public class BgdaModelTableTests
{
    private string _stockPath = "", _testFiles = "", _workDir = "";
    private byte[] _stockBytes = Array.Empty<byte>();
    private const int VaToFile = 0xFF000;

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        _testFiles = Path.Combine(dir!.FullName, "Test_files");
        _stockPath = Path.Combine(_testFiles, "SLES_506.72");
        _stockBytes = File.ReadAllBytes(_stockPath);
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaModelTableTests-" + Guid.NewGuid().ToString("N"));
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

    private (BgdaExecutable Exe, byte[] Bytes) ThreePlayers(string name)
    {
        var exe = BgdaExecutable.Open(_stockPath);
        exe.EnableThreePlayers();
        return SaveAndReopen(exe, name);
    }

    private static int Word(byte[] bytes, int va) => BitConverter.ToInt32(bytes, va - VaToFile);

    /// <summary>The address a lui and its addiu/lw form.</summary>
    private static int Formed(byte[] bytes, int luiVa, int loVa) => (Word(bytes, luiVa) << 16) + (short)(Word(bytes, loVa) & 0xFFFF);

    // the loader FUN_00183388's three, the first and last site's, and one of the two that form +0xC
    private static readonly (int Lui, int Lo, int Offset)[] SomeSites =
    {
        (0x0018339C, 0x001833C0, 0), (0x0018339C, 0x001833D0, 0), (0x0018339C, 0x00183424, 0),
        (0x00115DCC, 0x00115E24, 0), (0x001DF1F4, 0x001DF1FC, 0), (0x0015BE38, 0x0015BE40, 0xC)
    };

    [Test]
    public void StockExecutable_KeepsTheGamesTable()
    {
        var exe = BgdaExecutable.Open(_stockPath);
        Assert.That((exe.GetModelTableState(), exe.ModelTableVa, exe.ModelCount, exe.ModelCapacity),
                    Is.EqualTo((ModelTableState.Stock, 0x002A79C8, 108, 108)));
        Assert.That((exe.AddedItemsEnd, exe.AddedItemsRoom), Is.EqualTo((0x002AA700, 5944)));
        Assert.That(exe.ModelTableMoveProblem(), Does.Contain("Turn on three players"));
        Assert.Throws<InvalidOperationException>(() => exe.AddItemModel("pk_test.vif", "pk_test.tex"));
        Assert.That(SomeSites.All(s => Formed(_stockBytes, s.Lui, s.Lo) == 0x002A79C8 + s.Offset), Is.True);
        Assert.That(exe.GetItemModels().Count, Is.EqualTo(108));
    }

    [Test]
    public void ThreePlayerExecutable_MovesItsTable()
    {
        var (exe, three) = ThreePlayers("three.elf");
        var models = exe.GetItemModels();
        Assert.That(exe.ModelTableMoveProblem(), Is.Null);
        exe.MoveModelTable();
        var (back, moved) = SaveAndReopen(exe, "moved.elf");

        Assert.That((back.GetModelTableState(), back.ModelTableVa, back.ModelCount, back.ModelCapacity),
                    Is.EqualTo((ModelTableState.Moved, 0x002A9D00, 108, 159)));
        Assert.That(back.GetItemModels().Select(m => (m.Vif, m.Tex)), Is.EqualTo(models.Select(m => (m.Vif, m.Tex))));
        Assert.That(SomeSites.All(s => Formed(moved, s.Lui, s.Lo) == 0x002A9D00 + s.Offset), Is.True, "the instructions form the new address");
        Assert.That((back.ItemsProblem(), back.ItemRoomProblem(), back.AddedItemsEnd, back.AddedItemsRoom), Is.EqualTo(((string?)null, (string?)null, 0x002A9D00, 3384)));
        Assert.That(back.GetThreePlayerState(), Is.EqualTo(ThreePlayerState.On));

        // the records are the game's, the loader's zero record follows, and the rest of the room is zero
        for (var m = 0; m < 108; m++)
        {
            Assert.That((Word(moved, 0x002A9D00 + m * 16), Word(moved, 0x002A9D04 + m * 16)),
                        Is.EqualTo((Word(three, 0x002A79C8 + m * 16), Word(three, 0x002A79CC + m * 16))));
        }

        Assert.That(moved.Skip(0x002A9D00 + 108 * 16 - VaToFile).Take(52 * 16).All(b => b == 0), Is.True);
        Assert.That(moved.Skip(0x002A79C8 - VaToFile).Take(7 * 16), Is.EqualTo(three.Skip(0x002A79C8 - VaToFile).Take(7 * 16)),
                    "records 0-6 stay where they were (the feats patch checks them)");
        Assert.That(moved.Skip(0x002A7A38 - VaToFile).Take(101 * 16).All(b => b == 0), Is.True, "records 7-107 are the names' room");
        Assert.That(back.ModelNameRoomLeft(), Is.EqualTo(1616));

        // 45 instructions in 33 places, the table's two stretches, nothing else
        var changed = Enumerable.Range(0, three.Length).Where(i => three[i] != moved[i]).Select(i => i + VaToFile).ToList();
        Assert.That(changed.All(va => va is >= 0x002A79C8 and < 0x002A8098 or >= 0x002A9D00 and < 0x002AA700 or < 0x00200000), Is.True);
        Assert.That(changed.Where(va => va < 0x00200000).Select(va => va & ~3).Distinct().Count(), Is.EqualTo(33 + 45));

        Assert.That(back.ModelTableMoveProblem(), Does.Contain("already"));
        var e = Assert.Throws<InvalidOperationException>(() => back.DisableThreePlayers());
        Assert.That(e!.Message, Does.Contain("model table"));
    }

    [Test]
    public void AddedModels_TakeTheNamesRoom_AndItemsCanUseThem()
    {
        var (exe, _) = ThreePlayers("three-add.elf");
        Assert.That(exe.AddItemModel("pk_test_robe.vif", "pk_test_robe.tex"), Is.EqualTo(108), "the first one moves the table");
        Assert.That(exe.AddItemModel("pk_test_boots.vif", "pickup_leather_boots.tex"), Is.EqualTo(109), "a name another model has is shared");
        var (back, bytes) = SaveAndReopen(exe, "added-models.elf");
        var models = back.GetItemModels();
        Assert.That(models.Count, Is.EqualTo(110));
        Assert.That((models[108].Vif, models[108].Tex, models[109].Vif, models[109].Tex),
                    Is.EqualTo(("pk_test_robe.vif", "pk_test_robe.tex", "pk_test_boots.vif", "pickup_leather_boots.tex")));
        Assert.That(Word(bytes, 0x002A9D00 + 108 * 16), Is.EqualTo(0x002A7A38), "the first new name starts the names' room");
        Assert.That(Word(bytes, 0x002A9D04 + 109 * 16), Is.EqualTo(models.Take(108).Select((m, i) => (m, i)).Where(x => x.m.Tex == "pickup_leather_boots.tex")
                                                                         .Select(x => Word(bytes, 0x002A9D04 + x.i * 16)).First()));
        Assert.That(Encoding.ASCII.GetString(bytes, 0x002A7A38 - VaToFile, 72),
                    Is.EqualTo("pk_test_robe.vif\0\0\0\0\0\0\0\0pk_test_robe.tex\0\0\0\0\0\0\0\0pk_test_boots.vif\0\0\0\0\0\0\0"));
        Assert.That(back.ModelNameRoomLeft(), Is.EqualTo(1616 - 72));
        Assert.That(models[108].VifCapacity, Is.EqualTo(23), "a name can be retyped in its place, up to the next");

        // an item shows it; the item checks allow the new models only where there are some
        var items = back.GetItems();
        var robe = items.Single(i => i.Name == "leatherarmor").Clone();
        robe.Name = "testrobe";
        robe.PickupModel = 108;
        Assert.That(BgdaExecutable.CheckItem(robe, new GameItem { Index = 81, Name = "testrobe", IsAdded = true, NameCapacity = 31 }, items),
                    Does.Contain("models 0 to 107"), "the game's own count by default");
        var edits = new ItemEdits { AddedItems = new List<GameItem> { robe } };
        back.ApplyItemEdits(edits);
        var (withItem, _) = SaveAndReopen(back, "added-item.elf");
        Assert.That(withItem.GetItems()[81].PickupModel, Is.EqualTo(108));
        Assert.That(withItem.ItemsProblem(), Is.Null);
        Assert.That(withItem.AddedItemsRoom, Is.EqualTo(3384));

        // the last model goes only when no item shows it
        withItem.RemoveLastAddedModel();
        var e = Assert.Throws<InvalidOperationException>(() => withItem.RemoveLastAddedModel());
        Assert.That(e!.Message, Does.Contain("testrobe"));
        Assert.That((withItem.ModelCount, withItem.ModelNameRoomLeft()), Is.EqualTo((109, 1616 - 48)), "its own name went; the shared one stayed");
    }

    [Test]
    public void ItemEdits_AddModelsBeforeItems()
    {
        var (exe, _) = ThreePlayers("three-edits.elf");
        var items = exe.GetItems();
        var robe = items.Single(i => i.Name == "leatherarmor").Clone();
        robe.Name = "testrobe";
        robe.PickupModel = 108;
        var edits = new ItemEdits { AddedItems = new List<GameItem> { robe } };
        edits.AddedModels.Add(("pk_test_robe.vif", "pk_test_robe.tex"));
        exe.ApplyItemEdits(edits);
        var (back, _) = SaveAndReopen(exe, "edits.elf");
        Assert.That((back.GetModelTableState(), back.ModelCount, back.GetItems()[81].PickupModel), Is.EqualTo((ModelTableState.Moved, 109, 108)));

        // a bad name leaves everything as it was
        var stock3 = ThreePlayers("three-bad.elf");
        var bad = new ItemEdits();
        bad.AddedModels.Add(("no extension", "pk.tex"));
        Assert.Throws<ArgumentException>(() => stock3.Exe.ApplyItemEdits(bad));
        Assert.That(stock3.Exe.GetModelTableState(), Is.EqualTo(ModelTableState.Stock));
    }

    [Test]
    public void TheNamesRoom_AndTheTable_Fill()
    {
        var (exe, _) = ThreePlayers("three-full.elf");
        var added = 0;
        var e = Assert.Throws<InvalidOperationException>(() =>
        {
            for (; added < 100; added++) exe.AddItemModel($"pk_{added:D3}_model_with_a_long_name.vif", $"pk_{added:D3}_model_with_a_long_name.tex");
        });
        Assert.That(e!.Message, Does.Contain("no room left for the model name"));
        Assert.That(added, Is.EqualTo(1616 / 80), "two 40-byte names each");
        Assert.That(exe.ModelCount, Is.EqualTo(108 + 1616 / 80));
        Assert.That(exe.ModelNameRoomLeft(), Is.EqualTo(1616 % 80), "the name that fitted went again when the other didn't");

        var (short_, _) = ThreePlayers("three-full2.elf");
        e = Assert.Throws<InvalidOperationException>(() =>
        {
            for (var k = 0; k < 100; k++) short_.AddItemModel($"m{k:D2}.vif", $"m{k:D2}.tex");
        });
        Assert.That(e!.Message, Does.Contain("full (159 models)"));
        Assert.That(short_.ModelCount, Is.EqualTo(159));
    }

    [Test]
    public void PhaseAxe_FollowsTheTable()
    {
        var (exe, _) = ThreePlayers("three-axe.elf");
        exe.SetBorrowedSpells(new[] { BorrowedSpell.PhaseAxe }.ToDictionary(s => s, s => BorrowedSpells.Info(s).Default));
        var (axe, before) = SaveAndReopen(exe, "axe.elf");
        var pointer = FeatPatch.Data7Va + FeatPatch.AxeModelAt;
        Assert.That(Word(before, pointer), Is.EqualTo(0x002A7A28), "the game's axe4, record 6");
        axe.MoveModelTable();
        var (moved, bytes) = SaveAndReopen(axe, "axe-moved.elf");
        Assert.That(Word(bytes, pointer), Is.EqualTo(0x002A9D00 + 6 * 16));
        Assert.That(moved.GetBorrowedSpellsState(out var detail), Is.EqualTo(BorrowedSpellsState.On), detail);

        // the feats written again keep pointing at the moved table
        moved.SetBorrowedSpells(new[] { BorrowedSpell.PhaseAxe, BorrowedSpell.Shatter }.ToDictionary(s => s, s => BorrowedSpells.Info(s).Default));
        var (_, again) = SaveAndReopen(moved, "axe-again.elf");
        Assert.That(Word(again, pointer), Is.EqualTo(0x002A9D60));
    }

    [Test]
    public void Equipment_KeepsItsSharedFilesShared()
    {
        var path = Path.Combine(_testFiles, "EQUIPMNT.LMP");
        if (!File.Exists(path)) Assert.Ignore("Test_files/EQUIPMNT.LMP was not found.");
        var bytes = File.ReadAllBytes(path);
        static List<(string Name, int Offset, int Length)> Directory(byte[] d) =>
            Enumerable.Range(0, BitConverter.ToInt32(d, 0)).Select(i => (Encoding.ASCII.GetString(d, 4 + i * 64, 56).Split('\0')[0],
                                                                         BitConverter.ToInt32(d, 4 + i * 64 + 56), BitConverter.ToInt32(d, 4 + i * 64 + 60))).ToList();
        static int Shared(List<(string Name, int Offset, int Length)> dir) => dir.Where((e, i) => dir.Take(i).Any(o => o.Offset == e.Offset)).Count();
        var stockDir = Directory(bytes);
        Assert.That(Shared(stockDir), Is.EqualTo(16), "pickup_padded_body.vif is pickup_leather_body.vif's file, and 15 more");

        var lmp = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", bytes, 0, bytes.Length);
        lmp.ReadDirectory();
        var added = Enumerable.Range(0, 300).Select(i => (byte)i).ToArray();
        lmp.AddEntry("pk_test.vif", added);
        var packed = LmpWriter.Pack(lmp);
        var dir = Directory(packed);
        Assert.That(Shared(dir), Is.EqualTo(16));
        Assert.That(packed.Length, Is.InRange(bytes.Length + 300, bytes.Length + 128 + 384), "only the new file and its directory line are added");
        var back = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", packed, 0, packed.Length);
        back.ReadDirectory();
        Assert.That(stockDir.All(e => back.GetEntryBytes(e.Name)!.AsSpan().SequenceEqual(lmp.GetEntryBytes(e.Name))), Is.True);
        Assert.That(back.GetEntryBytes("pk_test.vif"), Is.EqualTo(added));
        Assert.That(dir.Select(e => e.Name), Is.EqualTo(LmpFile.InGameOrder(dir.Select(e => e.Name))), "in the game's order");

        // an edited file of a shared pair gets its own copy; the other keeps the original bytes
        var edit = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", bytes, 0, bytes.Length);
        edit.ReadDirectory();
        var studded = edit.GetEntryBytes("pickup_studded_body.vif")!.ToArray();
        studded[0x100] ^= 0xFF;
        edit.ReplaceEntry("pickup_studded_body.vif", studded);
        var edited = LmpWriter.Pack(edit);
        Assert.That(Shared(Directory(edited)), Is.EqualTo(15));
        var e2 = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", edited, 0, edited.Length);
        e2.ReadDirectory();
        Assert.That(e2.GetEntryBytes("pickup_studded_body.vif"), Is.EqualTo(studded));
        Assert.That(e2.GetEntryBytes("pickup_leather_body.vif")!.ToArray(), Is.EqualTo(edit.GetEntryBytes("pickup_leather_body.vif")!.ToArray()));

        // both names of a shared file given the same new bytes stay one file; a copy of a file that wasn't shared doesn't
        var both = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", bytes, 0, bytes.Length);
        both.ReadDirectory();
        var scimitar = both.GetEntryBytes("scimitar_sword2.vif")!.ToArray();
        scimitar[0x100] ^= 0xFF;
        both.ReplaceEntry("scimitar_sword2.vif", scimitar);
        both.ReplaceEntry("scimitar_sword3.vif", scimitar);
        both.ReplaceEntry("scimitar_sword1.vif", scimitar);
        var twice = LmpWriter.Pack(both);
        var twiceDir = Directory(twice);
        Assert.That(Shared(twiceDir), Is.EqualTo(16));
        Assert.That(twiceDir.First(e => e.Name == "scimitar_sword3.vif").Offset,
            Is.EqualTo(twiceDir.First(e => e.Name == "scimitar_sword2.vif").Offset));
        Assert.That(twiceDir.First(e => e.Name == "scimitar_sword1.vif").Offset,
            Is.Not.EqualTo(twiceDir.First(e => e.Name == "scimitar_sword2.vif").Offset), "scimitar_sword1.vif was its own file");
        var b2 = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", twice, 0, twice.Length);
        b2.ReadDirectory();
        Assert.That(new[] { "scimitar_sword1.vif", "scimitar_sword2.vif", "scimitar_sword3.vif" }
            .All(n => b2.GetEntryBytes(n)!.AsSpan().SequenceEqual(scimitar)), Is.True);
        Assert.That(stockDir.Where(e => !e.Name.StartsWith("scimitar_sword"))
            .All(e => b2.GetEntryBytes(e.Name)!.AsSpan().SequenceEqual(both.GetEntryBytes(e.Name))), Is.True);
    }
}
