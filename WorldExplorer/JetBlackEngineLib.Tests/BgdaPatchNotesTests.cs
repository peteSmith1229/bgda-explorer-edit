using JetBlackEngineLib.Data.Executable;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The patch notes Executable Tuning writes (BgdaPatchNotes): the original executable is recognised, compared with
/// itself it has no changes, and edits made with the editor's own setters (XP, a stat, an item, three players, a
/// monster's HP) are each listed. Built from the stock executable in Test_files (skipped when it is not present).
/// </summary>
public class BgdaPatchNotesTests
{
    private byte[] _stock = Array.Empty<byte>();
    private string _workDir = "";

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72")))
        {
            dir = dir.Parent;
        }

        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        _stock = File.ReadAllBytes(Path.Combine(dir!.FullName, "Test_files", "SLES_506.72"));
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaPatchNotesTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private BgdaExecutable Stock() => BgdaExecutable.FromBytes((byte[])_stock.Clone(), "SLES_506.72");

    [Test]
    public void TheOriginal_IsRecognised_AndHasNoChanges()
    {
        Assert.That(BgdaPatchNotes.IsOriginalGame(_stock), Is.True);
        var notes = BgdaPatchNotes.Compare(Stock(), Stock(),
            BgdaMonsters.FromBytes(_stock, "SLES_506.72"), BgdaMonsters.FromBytes(_stock, "SLES_506.72"));

        Assert.That(notes.Features, Is.Empty, "the original game has none of the optional features");
        Assert.That(notes.Changes, Is.Empty);
        Assert.That(notes.HasChanges, Is.False);
        var md = BgdaPatchNotes.ToMarkdown(notes, new PatchNotesInfo { OpenedIsOriginal = true, Date = new DateTime(2026, 12, 6, 17, 40, 0) });
        Assert.That(md, Does.Contain("# Baldur's Gate: Dark Alliance — Patch Notes"));
        Assert.That(md, Does.Contain("**Date:** 6 December 2026, 17:40"));
        Assert.That(md, Does.Contain("the original game's executable"));
        Assert.That(md, Does.Contain("No changes"));
    }

    [Test]
    public void Edits_AreEachListed()
    {
        var before = Stock();
        var after = Stock();

        var xp = after.GetXpTable();
        var level2 = xp[1];
        xp[1] -= 100;
        after.SetXpTable(xp);

        var strength = after.GetStat(BgdaClass.DwarvenFighter, 0);
        after.SetStat(BgdaClass.DwarvenFighter, 0, strength + 1);

        var item = after.GetItems()[3].Clone();
        var (price, damageMax) = (item.Price, item.DamageMax);
        item.Price += 10;
        item.DamageMax += 2;
        item.Flags |= 1UL << ItemBits.Fire;
        var edits = new ItemEdits();
        edits.Items.Add(item);
        after.ApplyItemEdits(edits);

        after.EnableThreePlayers();

        var notes = BgdaPatchNotes.Compare(before, after);
        var lines = notes.Changes.SelectMany(s => s.Lines).ToList();
        Assert.That(lines, Has.None.StartsWith("Couldn't be compared"));

        Assert.That(Lines(notes, "XP per level"), Does.Contain($"Level 2: {N(level2)} → {N(level2 - 100)} XP"));
        Assert.That(Lines(notes, "Starting stats"), Does.Contain($"Dwarven Fighter: STR {strength} → {strength + 1}"));
        var itemLine = Lines(notes, "Items").Single();
        Assert.That(itemLine, Does.StartWith($"#3 {item.Name}: "));
        Assert.That(itemLine, Does.Contain($"→ {item.DamageMin}-{damageMax + 2}"));
        Assert.That(itemLine, Does.Contain($"Price {N(price)} → {N(price + 10)}"));
        Assert.That(itemLine, Does.Contain("gains Flaming"));

        var threePlayers = notes.Features.Single(f => f.Name == "Three-player co-op");
        Assert.That((threePlayers.OnBefore, threePlayers.OnAfter), Is.EqualTo((false, true)));
        Assert.That(threePlayers.After, Does.StartWith("on"));

        var md = BgdaPatchNotes.ToMarkdown(notes, new PatchNotesInfo
        {
            SavedPath = Path.Combine(_workDir, "SLES_506.72"), SavedBytes = after.ToArray(), OpenedIsOriginal = true,
            OtherFiles = new[] { new PatchNotesFile("GTEXT.LMP", "item and spell names") }
        });
        Assert.That(md, Does.Contain("Three-player co-op (new)"));
        Assert.That(md, Does.Contain("### XP per level"));
        Assert.That(md, Does.Contain("- " + itemLine));
        Assert.That(md, Does.Contain("**GTEXT.LMP**: item and spell names"));
        Assert.That(md, Does.Contain("SHA-256 " + BgdaPatchNotes.Sha256(after.ToArray())));
        Assert.That(BgdaPatchNotes.IsOriginalGame(after.ToArray()), Is.False);
    }

    [Test]
    public void MonsterHp_IsListed()
    {
        var path = Path.Combine(_workDir, "monsters.72");
        File.WriteAllBytes(path, _stock);
        var monsters = BgdaMonsters.Open(path);
        var target = monsters.GetMonsters().First(m => m.Kind == MonsterHpKind.Immediate && m.Multiplier is > 0.5f and < 100f);
        monsters.SetMultiplier(target, target.Multiplier!.Value * 2, out var applied);
        monsters.Save(path);

        var notes = BgdaPatchNotes.Compare(Stock(), Stock(), BgdaMonsters.FromBytes(_stock, "SLES_506.72"), BgdaMonsters.Open(path));
        Assert.That(Lines(notes, "Monster HP"), Has.Some.StartsWith($"{target.Name}: HP ×"));
        Assert.That(Lines(notes, "Monster HP").First(l => l.StartsWith(target.Name + ":")), Does.EndWith(
            "×" + applied.ToString("0.###", CultureInfo.InvariantCulture)));
    }

    private static string N(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string[] Lines(PatchNotes notes, string section) =>
        notes.Changes.FirstOrDefault(s => s.Title == section)?.Lines.ToArray() ?? Array.Empty<string>();
}
