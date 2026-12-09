using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// A text table in five languages (the Text view's model): a small table built here, and the game's own GTEXT.LMP
/// from Test_files (those tests are skipped when that file is not present).
/// </summary>
[TestFixture]
public class TextTableTests
{
    private static byte[] Uni(params (string Key, string Text)[] entries) => new UniTextFile(entries.ToList()).ToArray();

    private static TextTable Small() => TextTable.FromFiles("gtext", new[]
    {
        ("gtext.uni", Uni(("RatQuestTitle", "Rat Exterminator"), ("RatsLeftMany", "%d rats remain"))),
        ("gtext_fr.uni", Uni(("RatQuestTitle", "Dératiseur"))),
        ("gtext_ge.uni", Uni(("RatQuestTitle", "Rattenfänger"), ("RatsLeftMany", "Noch %d Ratten"))),
        ("gtext_it.uni", Uni(("RatsLeftMany", "%d topi"), ("RatQuestTitle", "Derattizzatore"), ("RatsLeftMany", "twice"))),
        ("gtext_sp.uni", Uni(("RatQuestTitle", "Exterminador"), ("RatsLeftMany", "Quedan %d ratas")))
    });

    [Test]
    public void RowsHaveEveryLanguage()
    {
        var table = Small();
        Assert.That(table.Rows.Select(r => r.Key), Is.EqualTo(new[] { "RatQuestTitle", "RatsLeftMany" }));
        Assert.That(table.Get("RatQuestTitle", 1), Is.EqualTo("Dératiseur"));
        var left = table.Find("RatsLeftMany")!;
        Assert.That(left.Texts[1], Is.Null);
        Assert.That(left.IsComplete, Is.False);
        Assert.That(left.HasDuplicate, Is.True);
        Assert.That(left.Texts[3], Is.EqualTo("%d topi"));
        Assert.That(table.IsGameText, Is.True);
    }

    [Test]
    public void OnlyChangedLanguagesAreWritten()
    {
        var table = Small();
        table.Set("RatQuestTitle", 2, "Rattenjäger");
        Assert.That(table.ChangedFiles().Select(f => f.Entry), Is.EqualTo(new[] { "gtext_ge.uni" }));
        var german = UniTextFile.Read(table.ChangedFiles().Single().Bytes);
        Assert.That(german.Get("RatQuestTitle"), Is.EqualTo("Rattenjäger"));
        Assert.That(german.Get("RatsLeftMany"), Is.EqualTo("Noch %d Ratten"));
    }

    [Test]
    public void NewKeysGoInEveryLanguage()
    {
        var table = Small();
        table.Add("ShellsReward", new[] { "You get 2,500 gold coins.\nYou gain 3,000 experience.", null, "Ihr erhaltet 2.500 Goldmünzen." });
        Assert.That(table.Get("ShellsReward", 0), Does.Contain("\n"));
        Assert.That(table.Get("ShellsReward", 1), Is.EqualTo(table.Get("ShellsReward", 0)));
        Assert.That(table.Get("ShellsReward", 2), Is.EqualTo("Ihr erhaltet 2.500 Goldmünzen."));
        Assert.That(table.ChangedFiles().Count(), Is.EqualTo(5));
    }

    [Test]
    public void MissingLanguagesCanBeFilled()
    {
        var table = Small();
        Assert.That(table.FillMissing("RatsLeftMany"), Is.EqualTo(1));
        Assert.That(table.Get("RatsLeftMany", 1), Is.EqualTo("%d rats remain"));
        Assert.That(table.Find("RatsLeftMany")!.IsComplete, Is.True);
    }

    [Test]
    public void RemovingTakesTheKeyOutOfEveryLanguage()
    {
        var table = Small();
        Assert.That(table.Remove("RatsLeftMany"), Is.True);
        Assert.That(table.Find("RatsLeftMany"), Is.Null);
        var italian = UniTextFile.Read(table.ChangedFiles().Single(f => f.Entry == "gtext_it.uni").Bytes);
        Assert.That(italian.Entries.Select(e => e.Key), Is.EqualTo(new[] { "RatQuestTitle" }));
    }

    [TestCase("", "Enter a key")]
    [TestCase("has space", "letters, digits and _")]
    [TestCase("AVeryLongKeyThatGoesOnAndOnForever", "up to 31")]
    public void BadKeysAreRefused(string key, string message)
    {
        Assert.That(TextTable.CheckKey(key), Does.Contain(message));
        Assert.Throws<ArgumentException>(() => Small().Add(key, new[] { "text" }));
    }

    [Test]
    public void TextsTheFontCantDrawAreRefused()
    {
        Assert.That(TextTable.CheckText("Ça va"), Does.Contain("\"Ç\""));
        Assert.That(TextTable.CheckText("Line one\nLine two"), Is.Null);
        Assert.Throws<ArgumentException>(() => Small().Set("RatQuestTitle", 0, "€5"));
    }

    [Test]
    public void QuestTextsMatchTheTemplatesKeys()
    {
        var keys = TextTable.QuestTexts("Shells").Select(t => t.Key).ToList();
        Assert.That(keys, Is.EqualTo(new[] { "ShellsQuestTitle", "ShellsQuestBody", "ShellsLeftMany", "ShellsDoneTitle", "ShellsDoneInfo", "ShellsReward" }));
        var table = Small();
        foreach (var (key, text, _) in TextTable.QuestTexts("Shells")) table.Add(key, new[] { text });
        Assert.That(table.Rows.Count, Is.EqualTo(8));
    }

    // ═══════════════════════════════ GTEXT.LMP, the game's own ═══════════════════════════════

    private static byte[]? StockGameText()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "GTEXT.LMP"))) dir = dir.Parent;
        return dir == null ? null : File.ReadAllBytes(Path.Combine(dir.FullName, "Test_files", "GTEXT.LMP"));
    }

    [Test]
    public void TheGamesTextReadsAndUnchangedFilesStayTheSame()
    {
        var stock = StockGameText();
        if (stock == null) Assert.Ignore("Test_files/GTEXT.LMP was not found above the test directory.");
        var lmp = new LmpFile(EngineVersion.DarkAlliance, "GTEXT.LMP", stock!, 0, stock!.Length);
        lmp.ReadDirectory();
        Assert.That(TextTable.TablesOf(lmp), Is.EqualTo(new[] { "gtext" }));
        var table = TextTable.Read(lmp, "gtext");
        Assert.That(table.Rows.Count, Is.GreaterThan(800));
        Assert.That(table.Get("RatQuestTitle", 0), Is.EqualTo("Rat Exterminator"));
        Assert.That(table.Get("GarikReward", 0), Does.Contain("\n"));
        Assert.That(table.ChangedFiles(), Is.Empty);

        // Every file is written back byte for byte by the text format itself.
        foreach (var (entry, bytes) in table.Files())
        {
            Assert.That(UniTextFile.Read(bytes).ToArray(), Is.EqualTo(bytes), entry);
        }

        table.Set("RatQuestTitle", 1, "Dératiseur");
        Assert.That(table.ChangedFiles().Select(f => f.Entry), Is.EqualTo(new[] { "gtext_fr.uni" }));
    }
}
