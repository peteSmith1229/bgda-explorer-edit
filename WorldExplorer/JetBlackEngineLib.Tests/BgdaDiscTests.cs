using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Save;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.Text;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Level files of the EU and US discs (BgdaDisc): telling whose a level is, and what depends on it (the script source's name, the function the
/// US game lacks, memory, the disc's archives, a save's name). The tests on real levels want the EU disc's GOBs in Test_files and the US
/// disc's files in Test_files/US, and are skipped without them.
/// </summary>
[TestFixture]
public class BgdaDiscTests
{
    private string _root = "";

    [SetUp]
    public void MakeFolder()
    {
        _root = Path.Combine(Path.GetTempPath(), "we-disc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "BG", "DATA"));
    }

    [TearDown]
    public void RemoveFolder() => Directory.Delete(_root, true);

    private string Data => Path.Combine(_root, "BG", "DATA");

    private static string TestFile(params string[] names)
    {
        var relative = Path.Combine(names.Prepend("Test_files").ToArray());
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, relative))) dir = dir.Parent;
        if (dir == null) Assert.Ignore($"{relative} was not found above the test directory.");
        return Path.Combine(dir!.FullName, relative);
    }

    private static GobFile Gob(params string[] names) => new(EngineVersion.DarkAlliance, TestFile(names));

    /// <summary>An archive on its own with these entries.</summary>
    private static LmpFile Archive(string name, params (string Name, byte[] Data)[] entries)
    {
        var lmp = new LmpFile(EngineVersion.DarkAlliance, name, new byte[128], 0, 128);
        foreach (var (entry, data) in entries) lmp.AddEntry(entry, data);
        var bytes = LmpWriter.Pack(lmp);
        return new LmpFile(EngineVersion.DarkAlliance, name, bytes, 0, bytes.Length);
    }

    // ═══════════════════════════════ whose level is it ════════════════════════════

    [Test]
    public void TheFolderSaysWhichGame()
    {
        Assert.That(BgdaDisc.VersionOfFolder(Data), Is.Null, "no executable");
        Assert.That(BgdaDisc.VersionOfFolder(null), Is.Null);
        Assert.That(BgdaDisc.VersionOfFolder(Path.Combine(_root, "nowhere", "at", "all")), Is.Null);

        File.WriteAllText(Path.Combine(_root, "SLUS_200.35"), "");
        Assert.That(BgdaDisc.VersionOfFolder(Data), Is.EqualTo(BgdaVersion.Us), "two folders up, as on the disc");
        Assert.That(BgdaDisc.VersionOfFolder(_root), Is.EqualTo(BgdaVersion.Us));

        File.WriteAllText(Path.Combine(_root, "SLES_506.72"), "");
        Assert.That(BgdaDisc.VersionOfFolder(Data), Is.Null, "both in one folder don't say");

        File.WriteAllText(Path.Combine(Data, "sles_506.72"), "");
        Assert.That(BgdaDisc.VersionOfFolder(Data), Is.EqualTo(BgdaVersion.Eu), "the nearest folder decides, in small letters too");
    }

    [Test]
    public void TheFilesSayItWhenTheFolderDoesnt()
    {
        byte[] some = { 1, 2, 3 };
        var none = Archive("cellar1.lmp", ("objects.ob", some), ("script.scr", some));
        var euShop = Archive("shop.lmp", ("ntsc_back.tex", some), ("pal_back.tex", some));
        var usShop = Archive("shop.lmp", ("back.tex", some));
        var euSource = Archive("cellar1.lmp", ("ntsc_script.bgs", some));
        var usSource = Archive("cellar1.lmp", ("pal_script.bgs", some));
        Assert.That(BgdaDisc.VersionOfContents(new[] { none }), Is.Null);
        Assert.That(BgdaDisc.VersionOfContents(new[] { none, euShop }), Is.EqualTo(BgdaVersion.Eu));
        Assert.That(BgdaDisc.VersionOfContents(new[] { none, usShop }), Is.EqualTo(BgdaVersion.Us));
        Assert.That(BgdaDisc.VersionOfContents(new[] { euSource }), Is.EqualTo(BgdaVersion.Eu));
        Assert.That(BgdaDisc.VersionOfContents(new[] { usSource }), Is.EqualTo(BgdaVersion.Us));
        Assert.That(BgdaDisc.VersionOfContents(new[] { euSource, usShop }), Is.EqualTo(BgdaVersion.Us),
            "the shop's pictures come from the disc; a source can have been brought over");

        Assert.That(BgdaDisc.VersionOf(new[] { none }, Data), Is.EqualTo(BgdaVersion.Eu), "when nothing says");
        Assert.That(BgdaDisc.VersionOf(new[] { usShop }, Data), Is.EqualTo(BgdaVersion.Us));
        File.WriteAllText(Path.Combine(_root, "SLES_506.72"), "");
        Assert.That(BgdaDisc.VersionOf(new[] { usShop }, Data), Is.EqualTo(BgdaVersion.Eu), "the folder comes first");
    }

    [TestCase("SLES_506.72", BgdaVersion.Eu)]
    [TestCase("SLUS_200.35", BgdaVersion.Us)]
    public void AnExecutableIsKnownByWhatIsInIt(string name, BgdaVersion version)
    {
        var bytes = File.ReadAllBytes(TestFile(name));
        bytes[0x2000] ^= 1;   // changed, and called something else
        var renamed = Path.Combine(_root, "my game.elf");
        File.WriteAllBytes(renamed, bytes);
        Assert.That(BgdaDisc.VersionOfExecutable(renamed), Is.EqualTo(version));
        File.WriteAllBytes(renamed, new byte[100]);
        Assert.That(BgdaDisc.VersionOfExecutable(renamed), Is.Null);
        Assert.That(BgdaDisc.VersionOfExecutable(Path.Combine(_root, "none")), Is.Null);
    }

    // ═══════════════════════════════ scripts ════════════════════════════

    [Test]
    public void EachGameDropsTheSourceNamedForIt()
    {
        foreach (var version in new[] { BgdaVersion.Eu, BgdaVersion.Us })
        {
            var name = ScriptSource.EntryNameFor("script.scr", version);
            Assert.That(GameArchive.LoadedName(name, pal: version == BgdaVersion.Eu), Is.Null, $"{version} drops {name}");
            Assert.That(GameArchive.LoadedName(name, pal: version != BgdaVersion.Eu), Is.Not.Null, "and the other game keeps it");
            Assert.That(ScriptSource.IsSourceEntry(name), Is.True);
            Assert.That(ScriptSource.VersionOf(name), Is.EqualTo(version));
            Assert.That(ScriptSource.ScriptEntryFor(name), Is.EqualTo("script.scr"));
        }

        Assert.That(ScriptSource.EntryNameFor("script.scr", BgdaVersion.Us), Is.EqualTo("pal_script.bgs"));
        Assert.That(ScriptSource.VersionOf("pal_back.tex"), Is.Null);
        Assert.That(ScriptSource.VersionOf("script.bgs"), Is.Null);
    }

    [Test]
    public void TheUsGameHasNoScaledTime()
    {
        const string source = "int f() { return getScaledTime(300); }";
        Assert.That(ScriptCompiler.Compile(ScriptImage.CreateEmpty(), source).Succeeded, Is.True);
        var us = ScriptCompiler.Compile(ScriptImage.CreateEmpty(), source, new ScriptCompileOptions { Version = BgdaVersion.Us });
        Assert.That(us.Succeeded, Is.False);
        Assert.That(us.Diagnostics.Single(d => !d.IsWarning).Message, Does.Contain("getScaledTime"));
        Assert.That(ScriptFunctions.All.Where(n => !ScriptFunctions.IsIn(n.Name, BgdaVersion.Us)).Select(n => n.Name),
            Is.EqualTo(new[] { "getScaledTime" }));
        Assert.That(ScriptFunctions.All.All(n => ScriptFunctions.IsIn(n.Name, BgdaVersion.Eu)), Is.True);
        Assert.That(ScriptFunctions.IsIn("noSuchFunction", BgdaVersion.Eu), Is.False);
    }

    [Test]
    public void TheFunctionTablesAreTheGames()
    {
        // The table of names and code each executable has, read at the game's own addresses.
        foreach (var (file, table, version) in new[] { ("SLES_506.72", 0x233888, BgdaVersion.Eu), ("SLUS_200.35", 0x232788, BgdaVersion.Us) })
        {
            var exe = File.ReadAllBytes(TestFile(file));
            var names = new List<string>();
            for (var at = table - 0xFF000; BitConverter.ToInt32(exe, at) != 0; at += 8)
            {
                var name = BitConverter.ToInt32(exe, at) - 0xFF000;
                names.Add(Encoding.ASCII.GetString(exe, name, Array.IndexOf(exe, (byte)0, name) - name));
            }

            Assert.That(ScriptFunctions.All.Where(n => ScriptFunctions.IsIn(n.Name, version)).Select(n => n.Name).ToArray(),
                Is.EqualTo(names.ToArray()), file);
        }
    }

    [Test]
    public void TimesAreCountedInTheGamesFrames()
    {
        var values = ScriptTemplates.KillCounter.Defaults();
        Assert.That(ScriptTemplates.KillCounter.Generate(values), Does.Contain("getTimer() > 9000)"));
        var us = ScriptTemplates.KillCounter.Generate(values, new ScriptTemplateContext { Version = BgdaVersion.Us });
        Assert.That(us, Does.Contain("getTimer() > 10800)"));
        Assert.That(ScriptCompiler.Compile(ScriptImage.CreateEmpty(), us, new ScriptCompileOptions { Version = BgdaVersion.Us }).Succeeded, Is.True);
    }

    [TestCase("BURNFRST")]
    [TestCase("MINECAMP")]
    [TestCase("SIGTOWER")]
    [TestCase("TOWERT")]
    public void AScriptBroughtOverFromTheEuDiscIsFound(string level)
    {
        LmpFile Level(params string[] file) => Gob(file).Directory[level.ToLowerInvariant() + ".lmp"];
        var eu = Level(level + ".GOB");
        Assert.That(BgdaDisc.ScriptProblem(eu, BgdaVersion.Us), Does.Contain("getScaledTime"));
        Assert.That(BgdaDisc.ScriptProblem(eu, BgdaVersion.Eu), Is.Null);
        Assert.That(BgdaDisc.ScriptProblem(Level("US", level + ".GOB"), BgdaVersion.Us), Is.Null);
    }

    [Test]
    public void TheLevelCheckKnowsTheGame()
    {
        byte[] script = ScriptBuild.Build(Array.Empty<byte>(), "int start() { return getScaledTime(60); }", null).Script!;
        BgdaLevelIssue[] Script(BgdaVersion version, string source, byte[] scr) => BgdaLevelCheck.Run(new BgdaLevelCheckInput
        {
            Version = version, EntryNames = new[] { "script.scr", source }, Entry = n => n == "script.scr" ? scr : null
        }).Where(i => i.Topic == "Script").ToArray();

        Assert.That(Script(BgdaVersion.Eu, "ntsc_script.bgs", script), Is.Empty);
        Assert.That(Script(BgdaVersion.Us, "pal_script.bgs", script).Single().Kind, Is.EqualTo(BgdaLevelIssueKind.Problem));
        var renamed = Script(BgdaVersion.Us, "ntsc_script.bgs", Array.Empty<byte>()).Single();
        Assert.That(renamed.Kind, Is.EqualTo(BgdaLevelIssueKind.Note));
        Assert.That(renamed.Text, Does.Contain("ntsc_script.bgs"));
    }

    // ═══════════════════════════════ archives and memory ════════════════════════════

    [Test]
    public void EachDiscHasItsOwnArchives()
    {
        IReadOnlyDictionary<string, int> eu = BgdaDisc.Archives(BgdaVersion.Eu), us = BgdaDisc.Archives(BgdaVersion.Us);
        Assert.That(ReferenceEquals(eu, BgdaObjectClasses.DiscArchives), Is.True);
        Assert.That(us["SHOP.LMP"], Is.EqualTo(207136));
        Assert.That(us["drizzt.lmp"], Is.EqualTo(971735));
        Assert.That(us["gnoll.lmp"], Is.EqualTo(eu["gnoll.lmp"]));
        Assert.That(eu.Keys.Except(us.Keys, StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(18));
        Assert.That(us.ContainsKey("elf_fr.lmp") || us.ContainsKey("drizz.lmp") || us.ContainsKey("plegal.lmp"), Is.False);
        foreach (var c in BgdaObjectClasses.All.Where(c => c.Archive != null && eu.ContainsKey(c.Archive)))
            Assert.That(us.ContainsKey(c.Archive!), Is.True, $"{c.Name}: {c.Archive}");
    }

    [Test]
    public void TheUsArchivesAreTheDiscs()
    {
        var folder = Path.GetDirectoryName(TestFile("US", "TAVERN.GOB"))!;
        var files = new DirectoryInfo(folder).EnumerateFiles("*.lmp", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).ToList();
        if (files.Count == 0) Assert.Ignore("No .LMP files in Test_files/US.");
        foreach (var file in files)
        {
            var target = file.ResolveLinkTarget(true) is FileInfo real ? real : file;
            Assert.That(BgdaDisc.Archives(BgdaVersion.Us)[file.Name], Is.EqualTo((int)target.Length), file.Name);
        }
    }

    [Test]
    public void TheUsTavernFitsWhatTheGameShowed()
    {
        // Read from the US game in PCSX2 (24 December 2026) after its Tavern had loaded, one Arcane Archer playing: 3,018,308 bytes free, 28 units
        // of world buffer; tavern.lmp took 1,570,504 bytes, shop.lmp 187,808, bartley.lmp 1,732,672. That Tavern was us-test-1's, which has
        // 384 bytes more objects than the disc's and one more archive in memory, cat.lmp (105,168 bytes, 256 of rounding).
        const long moreObjects = 384, cat = 105168 + 256 + BgdaLevelBudget.PerBlockBytes;
        var gob = Gob("US", "TAVERN.GOB");
        var b = BgdaLevelBudget.Analyze(gob, null);
        Assert.That(b.Version, Is.EqualTo(BgdaVersion.Us), "by its shop's pictures");
        Assert.That(b.Players, Is.EqualTo(2));
        Assert.That(b.Large.Players, Is.EqualTo(2));
        Assert.That(b.WorldBufferUnits, Is.EqualTo(28));

        long Ram(string archive) => b.Archives.Single(a => a.Name == archive).RamBytes;
        Assert.That(Ram("bartley.lmp"), Is.EqualTo(1732672).Within(256));
        Assert.That(Ram("shop.lmp"), Is.EqualTo(187808).Within(256));

        // The game drops the text in other languages, which the budget counts to be on the safe side.
        var dropped = gob.Directory["tavern.lmp"];
        dropped.EnsureDirectory();
        var text = dropped.Directory.Where(e => new[] { "_fr.uni", "_ge.uni", "_it.uni", "_sp.uni" }.Any(e.Key.EndsWith))
            .Sum(e => (e.Value.Length + 127L) / 128 * 128);
        Assert.That(Ram("tavern.lmp") - text, Is.EqualTo(1570504 - moreObjects).Within(1024));

        // One human instead of the most two players load: an elf besides. The estimate is 4.5 KB short of the game's figure.
        var free = b.FreeAfterLoadBytes + text + 828112 + BgdaLevelBudget.PerBlockBytes;
        Assert.That(free, Is.EqualTo(3018308 + moreObjects + cat).Within(5000));

        Assert.That(BgdaLevelBudget.Analyze(gob, null, version: BgdaVersion.Eu).FreeAfterLoadBytes,
            Is.EqualTo(b.FreeAfterLoadBytes - (BgdaGameMemory.Us.HeapBytes - BgdaGameMemory.Us.FixedBytes) +
                       (BgdaGameMemory.Eu.HeapBytes - BgdaGameMemory.Eu.FixedBytes)), "the same level on the EU game's memory");
    }

    [Test]
    public void TheEuBudgetIsAsItWas()
    {
        Assert.That(BgdaGameMemory.Eu.HeapBytes, Is.EqualTo(BgdaLevelBudget.HeapBytes));
        Assert.That(BgdaGameMemory.Eu.FixedBytes, Is.EqualTo(BgdaLevelBudget.FixedBytes));
        var b = BgdaLevelBudget.Analyze(Gob("TAVERN.GOB"));
        Assert.That((b.Version, b.Players), Is.EqualTo((BgdaVersion.Eu, 3)));
        Assert.That(b.FreeAfterLoadBytes, Is.EqualTo(BgdaLevelBudget.HeapBytes - BgdaLevelBudget.FixedBytes - b.LevelBytes - 24));
    }

    // ═══════════════════════════════ text and saves ════════════════════════════

    [Test]
    public void AKeyWithAnUmlautIsKept()
    {
        // "it_strengthder Stärke", one byte for the ä, as on the US disc.
        var bytes = Encoding.Latin1.GetBytes("it_strengthder Stärke\0d\0e\0r\0\0\0it_x\0\0y\0\0\0\0\0\0\0");
        var read = UniTextFile.Read(bytes);
        Assert.That(read.Entries[0], Is.EqualTo(("it_strengthder Stärke", "der")));
        Assert.That(read.ToArray(), Is.EqualTo(bytes));
        read.Set("it_x", "changed");
        Assert.That(UniTextFile.Read(read.ToArray()).Entries, Is.EqualTo(new[] { ("it_strengthder Stärke", "der"), ("it_x", "changed") }));
        read.Set("it_ü", "new");
        Assert.Throws<ArgumentException>(() => read.ToArray(), "a new key is plain letters, as before");
    }

    [Test]
    public void TheUsDiscsTextComesBackAsItIs()
    {
        var path = TestFile("US", "GTEXT.LMP");
        var bytes = File.ReadAllBytes(path);
        var lmp = new LmpFile(EngineVersion.DarkAlliance, "gtext.lmp", bytes, 0, bytes.Length);
        lmp.EnsureDirectory();
        var archives = Gob("US", "TAVERN.GOB").Directory.Values.Append(lmp).ToList();
        var checkedFiles = 0;
        foreach (var archive in archives)
        {
            archive.EnsureDirectory();
            foreach (var name in archive.EffectiveEntryNames().Where(n => n.EndsWith(".uni", StringComparison.Ordinal)))
            {
                var original = archive.GetEntryBytes(name)!;
                var written = UniTextFile.Read(original).ToArray();
                Assert.That(written.Length, Is.LessThanOrEqualTo(original.Length + 4), name);
                Assert.That(written.AsSpan(0, written.Length - 4).SequenceEqual(original.AsSpan(0, written.Length - 4)), Is.True, name);
                checkedFiles++;
            }
        }

        Assert.That(checkedFiles, Is.GreaterThan(5));
        var german = UniTextFile.Read(lmp.GetEntryBytes("gtext_ge.uni")!);
        Assert.That(german.Entries.Any(e => e.Key == "it_strengthder Stärke"), Is.True);
    }

    [TestCase("BESLES-50672_slot0")]
    [TestCase("BASLUS-20035_slot0")]
    public void SavesOfBothGamesAreRead(string name)
    {
        var data = new byte[0x4000];
        const int region = 0x200;
        Encoding.ASCII.GetBytes(name).CopyTo(data, region);
        Encoding.ASCII.GetBytes("cellar1").CopyTo(data, region + 0x1C0);
        data[region + 0x1D4] = 2;
        Encoding.ASCII.GetBytes("Adrianna").CopyTo(data, region + 0x1FE);
        var path = Path.Combine(_root, "save.psu");
        File.WriteAllBytes(path, data);
        var slot = BgdaSave.Open(path).GetSlots().Single();
        Assert.That(slot.SlotNumber, Is.EqualTo(0));
        Assert.That(slot.LevelName, Is.EqualTo("cellar1"));
    }
}
