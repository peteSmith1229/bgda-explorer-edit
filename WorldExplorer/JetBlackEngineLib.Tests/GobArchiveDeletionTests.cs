using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Deleting archives from a GOB and the check of what the level needs, against Test_files/TAVERN.GOB
/// and TEST.GOB (skipped when they are not present). TMAN2.LMP from Test_files is used when there.
/// </summary>
[TestFixture]
public class GobArchiveDeletionTests
{
    private const int Sector = 2048;

    private string _dir = "";

    [OneTimeSetUp]
    public void FindTestFiles()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "TAVERN.GOB")))
        {
            dir = dir.Parent;
        }

        if (dir == null || !File.Exists(Path.Combine(dir.FullName, "Test_files", "TEST.GOB")))
        {
            Assert.Ignore("Test_files/TAVERN.GOB and TEST.GOB were not found above the test directory.");
        }

        _dir = Path.Combine(dir!.FullName, "Test_files");
    }

    private GobFile Gob(string name) => new(EngineVersion.DarkAlliance, Path.Combine(_dir, name));

    private static byte[] Save(GobFile gob) => GobWriter.TryPatchInPlace(gob) ?? GobWriter.Pack(gob);

    /// <summary>
    /// Reads <paramref name="packed"/> as the game's loader (FUN_0013A500) does: the directory sector, then each
    /// archive in turn from the stream, its length rounded up to a sector. Returns the archives' names and bytes.
    /// </summary>
    private static List<(string Name, byte[] Data)> GameRead(byte[] packed)
    {
        var result = new List<(string, byte[])>();
        long position = Sector;
        for (var i = 0; packed[i * 0x28] != 0; i++)
        {
            var name = Encoding.ASCII.GetString(packed, i * 0x28, Array.IndexOf(packed, (byte)0, i * 0x28) - i * 0x28);
            var length = BitConverter.ToInt32(packed, i * 0x28 + 0x24);
            Assert.That(BitConverter.ToInt32(packed, i * 0x28 + 0x20), Is.EqualTo(position),
                $"{name} lies where the game, reading on from the archive before, finds it");
            Assert.That(position + length, Is.LessThanOrEqualTo(packed.Length));
            result.Add((name, packed.AsSpan((int)position, length).ToArray()));
            position += (length + Sector - 1) / Sector * Sector;
        }

        Assert.That((int)(position - packed.Length), Is.InRange(0, Sector - 1), "the last archive ends in the file's last sector");
        return result;
    }

    // ─── GobFile ───

    [Test]
    public void DeletedArchive_IsLeftOut_AndTheGameReadsTheRestUnchanged()
    {
        var original = File.ReadAllBytes(Path.Combine(_dir, "TEST.GOB"));
        var stock = Gob("TEST.GOB");
        var gob = Gob("TEST.GOB");
        Assert.That(gob.Directory.Keys, Is.EqualTo(new[] { "crystal.lmp", "env.lmp", "waterenv.lmp", "test.lmp" }));

        gob.DeleteArchive("CRYSTAL.LMP");
        Assert.That(gob.Directory.Keys, Is.EqualTo(new[] { "env.lmp", "waterenv.lmp", "test.lmp" }));
        Assert.That(gob.DeletedArchives, Is.EqualTo(new[] { "crystal.lmp" }));
        Assert.That(gob.FindDeletedArchive("crystal.lmp")!.GetRawData(), Is.EqualTo(stock.Directory["crystal.lmp"].GetRawData()));
        Assert.That(gob.IsDirty, Is.True);
        Assert.That(GobWriter.TryPatchInPlace(gob), Is.Null, "every archive after it moves");

        var read = GameRead(Save(gob));
        Assert.That(read.Select(r => r.Name), Is.EqualTo(new[] { "env.lmp", "waterenv.lmp", "test.lmp" }));
        foreach (var (name, data) in read)
        {
            Assert.That(data, Is.EqualTo(stock.Directory[name].GetRawData()), name);
        }

        gob.RestoreArchive("crystal.lmp");
        Assert.That(gob.Directory.Keys, Is.EqualTo(stock.Directory.Keys), "back where it was");
        Assert.That(gob.DeletedArchives, Is.Empty);
        Assert.That(gob.IsDirty, Is.False);
        Assert.That(GobWriter.TryPatchInPlace(gob), Is.EqualTo(original), "as opened, byte for byte");
    }

    [Test]
    public void OriginalGob_IsLaidOutAsTheGameReadsIt()
    {
        var packed = File.ReadAllBytes(Path.Combine(_dir, "TAVERN.GOB"));
        Assert.That(GameRead(packed), Has.Count.EqualTo(14));
    }

    [Test]
    public void RestoredArchives_GoBackWhereTheyWere_WhateverTheOrder()
    {
        var stock = Gob("TAVERN.GOB").Directory.Keys.ToList();
        Assert.That(stock.Take(4), Is.EqualTo(new[] { "bartley.lmp", "shop.lmp", "uncle.lmp", "drunk.lmp" }));

        foreach (var order in new[] { new[] { "shop.lmp", "uncle.lmp" }, new[] { "uncle.lmp", "shop.lmp" } })
        {
            var gob = Gob("TAVERN.GOB");
            gob.DeleteArchive("shop.lmp");
            gob.DeleteArchive("uncle.lmp");
            Assert.That(gob.Directory.Keys.Take(2), Is.EqualTo(new[] { "bartley.lmp", "drunk.lmp" }));
            foreach (var name in order) gob.RestoreArchive(name);
            Assert.That(gob.Directory.Keys, Is.EqualTo(stock), string.Join(", ", order));
            Assert.That(gob.IsDirty, Is.False);
        }
    }

    [Test]
    public void DeleteThenAdd_ReplacesAnArchive()
    {
        var gob = Gob("TEST.GOB");
        var crystal = gob.Directory["crystal.lmp"].GetRawData();
        var shop = File.ReadAllBytes(Path.Combine(_dir, "SHOP.LMP"));

        gob.DeleteArchive("crystal.lmp");
        Assert.That(gob.CheckNewArchiveName("crystal.lmp"), Is.Null, "the name is free once it's deleted");
        gob.AddArchive("crystal.lmp", shop);
        Assert.That(gob.CheckRestoreArchive("crystal.lmp"), Does.Contain("another"));
        Assert.Throws<ArgumentException>(() => gob.RestoreArchive("crystal.lmp"));

        var read = GameRead(Save(gob));
        Assert.That(read.Single(r => r.Name == "crystal.lmp").Data, Is.EqualTo(shop));

        gob.RemoveAddedArchive("crystal.lmp");
        gob.RestoreArchive("crystal.lmp");
        Assert.That(gob.Directory["crystal.lmp"].GetRawData(), Is.EqualTo(crystal));
        Assert.That(gob.IsDirty, Is.False);
    }

    [Test]
    public void DeletingAnAddedArchive_TakesItBackOut()
    {
        var gob = Gob("TEST.GOB");
        gob.AddArchive("shop.lmp", File.ReadAllBytes(Path.Combine(_dir, "SHOP.LMP")));
        gob.DeleteArchive("shop.lmp");
        Assert.That(gob.AddedArchives, Is.Empty);
        Assert.That(gob.DeletedArchives, Is.Empty, "never saved, so nothing to restore");
        Assert.That(gob.IsDirty, Is.False);
    }

    [Test]
    public void ArchivesThatCantBeDeleted_AreRefused()
    {
        var gob = Gob("TEST.GOB");
        Assert.That(gob.CheckDeleteArchive("nothere.lmp"), Does.Contain("has no"));
        Assert.Throws<ArgumentException>(() => gob.DeleteArchive("nothere.lmp"));
        Assert.That(gob.CheckRestoreArchive("crystal.lmp"), Does.Contain("wasn't deleted"));

        gob.DeleteArchive("crystal.lmp");
        gob.DeleteArchive("env.lmp");
        gob.DeleteArchive("waterenv.lmp");
        Assert.That(gob.CheckDeleteArchive("test.lmp"), Does.Contain("at least one"));
        Assert.That(gob.DeletedArchives, Is.EqualTo(new[] { "crystal.lmp", "env.lmp", "waterenv.lmp" }));
    }

    // ─── what the level needs ───

    [Test]
    public void TheLevel_AndWaterenv_AreNeverDeleted()
    {
        var gob = Gob("TAVERN.GOB");
        var level = BgdaArchiveDeletion.Check(gob, "tavern.lmp");
        Assert.That(level.Verdict, Is.EqualTo(BgdaDeletionVerdict.Blocked));
        Assert.That(level.Summary, Does.Contain("the level itself"));

        var water = BgdaArchiveDeletion.Check(gob, "waterenv.lmp");
        Assert.That(water.Verdict, Is.EqualTo(BgdaDeletionVerdict.Blocked));
        Assert.That(water.CanDelete, Is.False);

        var env = BgdaArchiveDeletion.Check(gob, "env.lmp");
        Assert.That(env.Verdict, Is.EqualTo(BgdaDeletionVerdict.Caution));
        Assert.That(env.LoadsFrom, Is.Null);
    }

    [Test]
    public void AnArchiveTheLevelNeeds_ComesFromTheDisc()
    {
        var gob = Gob("TAVERN.GOB");
        var uncle = BgdaArchiveDeletion.Check(gob, "uncle.lmp");
        Assert.That(uncle.Verdict, Is.EqualTo(BgdaDeletionVerdict.Safe));
        Assert.That(uncle.LoadsFrom, Is.EqualTo(BgdaArchiveSource.Disc));
        Assert.That(uncle.UsedBy, Is.EqualTo(new[] { "Uncle" }));
        Assert.That(uncle.Summary, Does.Contain("UNCLE.LMP from the game disc"));

        // the shopkeeper's constructor loads shop.lmp by name (FUN_001EE720)
        var shop = BgdaArchiveDeletion.Check(gob, "shop.lmp");
        Assert.That(shop.LoadsFrom, Is.EqualTo(BgdaArchiveSource.Disc));
        Assert.That(shop.UsedBy, Does.Contain("ShopKeep"));
        Assert.That(shop.CanDelete, Is.True);
        Assert.That(gob.IsDirty, Is.False, "checking changes nothing");
    }

    [Test]
    public void AnArchiveOnlyTheGobHas_IsKeptWhileSomethingUsesIt()
    {
        var gob = Gob("TEST.GOB");
        var crystal = gob.Directory["crystal.lmp"].GetRawData();
        gob.AddArchive("mypatron.lmp", crystal);
        gob.AddArchive("spare.lmp", crystal);
        AddObject(gob, LevelObjects.ModelPropProperties("mypatron.lmp", "crystal.vif", "crystal.tex", "idle.anm", true));

        var used = BgdaArchiveDeletion.Check(gob, "mypatron.lmp");
        Assert.That(used.Verdict, Is.EqualTo(BgdaDeletionVerdict.Blocked), used.Summary);
        Assert.That(used.Summary, Does.Contain("UserParamProp (lump=mypatron.lmp)").And.Contain("crash"));
        Assert.That(used.LoadsFrom, Is.EqualTo(BgdaArchiveSource.Missing));

        var spare = BgdaArchiveDeletion.Check(gob, "spare.lmp");
        Assert.That(spare.Verdict, Is.EqualTo(BgdaDeletionVerdict.Safe), spare.Summary);
        Assert.That(spare.LoadsFrom, Is.Null);
        Assert.That(spare.FreeAfterBytes, Is.GreaterThan(spare.FreeBeforeBytes));
        Assert.That(spare.Notes.Last(), Does.StartWith("Memory: frees about"));
    }

    [Test]
    public void AnotherFileNamingIt_IsReported()
    {
        var gob = Gob("TEST.GOB");
        gob.AddArchive("spare.lmp", gob.Directory["crystal.lmp"].GetRawData());
        var test = gob.Directory["test.lmp"];
        test.EnsureDirectory();
        test.AddEntry("notes.txt", Encoding.ASCII.GetBytes("play SPARE.LMP here; gtman1.lmp isn't it"));

        var d = BgdaArchiveDeletion.Check(gob, "spare.lmp");
        Assert.That(d.Verdict, Is.EqualTo(BgdaDeletionVerdict.Caution));
        Assert.That(d.NamedIn, Is.EqualTo(new[] { "test.lmp › notes.txt" }));
        Assert.That(d.Notes[0], Does.Contain("crash"), "spare.lmp isn't on the disc");
    }

    [TestCase("lump=tman2.lmp", true)]
    [TestCase("LUMP=TMAN2.LMP", true)]
    [TestCase("tman2.lmp", true)]
    [TestCase("gtman2.lmp", false)]
    [TestCase("my_tman2.lmp", false)]
    [TestCase("tman2.lm", false)]
    [TestCase("", false)]
    public void Mentions_MatchesWholeNames(string text, bool expected)
    {
        Assert.That(BgdaArchiveDeletion.Mentions(Encoding.ASCII.GetBytes(text), Encoding.ASCII.GetBytes("tman2.lmp")),
            Is.EqualTo(expected));
    }

    [Test]
    public void ABiggerDiscCopy_IsCountedFromTheFileNextToTheGob()
    {
        var tman2 = Path.Combine(_dir, "TMAN2.LMP");
        if (!File.Exists(tman2)) Assert.Ignore("Test_files/TMAN2.LMP is not there.");
        var stock = File.ReadAllBytes(tman2);

        var folder = Path.Combine(Path.GetTempPath(), "bgda-delete-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // a TMAN2.LMP 2.5 MB bigger than the one in the GOB, as a high-resolution patron would be
            File.WriteAllBytes(Path.Combine(folder, "TMAN2.LMP"), stock.Concat(new byte[2_500_000]).ToArray());

            var tavern = Gob("TAVERN.GOB");
            tavern.AddArchive("tman2.lmp", stock);
            AddObject(tavern, LevelObjects.ModelPropProperties("tman2.lmp", "barpatron.vif", "barpatron.tex", "bp_sitting1.anm", true));

            var d = BgdaArchiveDeletion.Check(tavern, "tman2.lmp", folder);
            Assert.That(d.LoadsFrom, Is.EqualTo(BgdaArchiveSource.DiscFileFound));
            Assert.That(d.FreeAfterBytes, Is.LessThan(0), "the Tavern hasn't 2.5 MB to spare");
            Assert.That(d.Verdict, Is.EqualTo(BgdaDeletionVerdict.Caution));
            Assert.That(d.Notes[0], Does.StartWith("Memory:").And.Contain("short"));
            Assert.That(d.Notes.Any(n => n.Contains("next to the GOB")), Is.True);

            // the same in TEST.GOB, which has room: allowed, the memory change noted
            var test = Gob("TEST.GOB");
            test.AddArchive("tman2.lmp", stock);
            AddObject(test, LevelObjects.ModelPropProperties("tman2.lmp", "barpatron.vif", "barpatron.tex", "bp_sitting1.anm", true));
            var roomy = BgdaArchiveDeletion.Check(test, "tman2.lmp", folder);
            Assert.That(roomy.Verdict, Is.EqualTo(BgdaDeletionVerdict.Safe), string.Join("\n", roomy.Notes));
            Assert.That(roomy.Notes.Last(), Does.Contain("uses about 2.38 MB more"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    public void TheCopyNextToTheGob_MustHaveWhatTheObjectsAskFor()
    {
        var tman2 = Path.Combine(_dir, "TMAN2.LMP");
        if (!File.Exists(tman2)) Assert.Ignore("Test_files/TMAN2.LMP is not there.");
        var stock = File.ReadAllBytes(tman2);

        // the disc's copy without one file
        byte[] Without(string file)
        {
            var lmp = new LmpFile(EngineVersion.DarkAlliance, "TMAN2.LMP", stock, 0, stock.Length);
            lmp.ReadDirectory();
            lmp.DeleteEntry(file);
            return LmpWriter.Pack(lmp);
        }

        var folder = Path.Combine(Path.GetTempPath(), "bgda-delete-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var gob = Gob("TEST.GOB");
            gob.AddArchive("tman2.lmp", stock);
            AddObject(gob, LevelObjects.ModelPropProperties("tman2.lmp", "barpatron.vif", "bp_costume4.tex", "bp_sitting3.anm", true));

            File.WriteAllBytes(Path.Combine(folder, "TMAN2.LMP"), Without("bp_costume4.tex"));
            var lacking = BgdaArchiveDeletion.Check(gob, "tman2.lmp", folder);
            Assert.That(lacking.Verdict, Is.EqualTo(BgdaDeletionVerdict.Blocked));
            Assert.That(lacking.Summary, Does.Contain("has no bp_costume4.tex").And.Contain("texture=bp_costume4.tex"));

            File.WriteAllBytes(Path.Combine(folder, "TMAN2.LMP"), Without("bp_sitting1.anm"));
            var unnamed = BgdaArchiveDeletion.Check(gob, "tman2.lmp", folder);
            Assert.That(unnamed.Verdict, Is.EqualTo(BgdaDeletionVerdict.Caution), unnamed.Summary);
            Assert.That(unnamed.Notes.Any(n => n.Contains("lacks 1 file") && n.Contains("bp_sitting1.anm")), Is.True);

            File.WriteAllBytes(Path.Combine(folder, "TMAN2.LMP"), stock);
            Assert.That(BgdaArchiveDeletion.Check(gob, "tman2.lmp", folder).Verdict, Is.EqualTo(BgdaDeletionVerdict.Safe));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    public void BudgetWithout_LeavesTheArchiveOut()
    {
        var gob = Gob("TAVERN.GOB");
        var with = BgdaLevelBudget.Analyze(gob);
        var without = BgdaLevelBudget.Analyze(gob, without: "uncle.lmp");
        Assert.That(with.Archives.Single(a => a.Name == "uncle.lmp").Source, Is.EqualTo(BgdaArchiveSource.Gob));
        Assert.That(without.Archives.Single(a => a.Name == "uncle.lmp").Source, Is.EqualTo(BgdaArchiveSource.Disc));
        Assert.That(gob.Directory.ContainsKey("uncle.lmp"), Is.True);
    }

    /// <summary>Adds an object to the level's objects.ob as a pending edit.</summary>
    private static void AddObject(GobFile gob, List<string> properties)
    {
        var level = gob.Directory[Path.GetFileNameWithoutExtension(gob.Name).ToLowerInvariant() + ".lmp"];
        level.EnsureDirectory();
        var name = level.FindDirectoryName("objects.ob")!;
        var ob = level.GetEntryBytes(name)!;
        var objects = ObDecoder.Decode(ob, 0, ob.Length);
        objects.Add(LevelObjects.Create(LevelObjects.ModelPropClass, 0, 0, 0, 0, properties));
        level.ReplaceEntry(name, ObEncoder.Encode(objects, BitConverter.ToInt16(ob, 2)));
    }
}
