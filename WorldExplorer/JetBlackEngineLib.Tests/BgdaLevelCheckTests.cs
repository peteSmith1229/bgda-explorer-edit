using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The level check (<see cref="BgdaLevelCheck"/>) on the stock Tavern in Test_files (skipped without it): what the
/// shipped level has, and what a broken object, dialogue or archive reference makes it say.
/// </summary>
[TestFixture]
public class BgdaLevelCheckTests
{
    private string _dir = "";

    [OneTimeSetUp]
    public void FindTestFiles() => _dir = BgdaWorldCollisionTests.TestFiles();

    /// <summary>The Tavern's check input (the GOB's own archives; every stock level name).</summary>
    private BgdaLevelCheckInput Tavern(Action<List<ObjectData>>? change = null, bool reach = false)
    {
        var path = Path.Combine(_dir, "TAVERN.GOB");
        if (!File.Exists(path)) Assert.Ignore("Test_files/TAVERN.GOB was not found.");
        var gob = new GobFile(EngineVersion.DarkAlliance, path);
        var lmp = gob.Directory.Values.First(l =>
        {
            l.ReadDirectory();
            return l.Directory.ContainsKey("objects.ob");
        });
        var ob = lmp.Directory["objects.ob"];
        var objects = ObDecoder.Decode(lmp.FileData, ob.StartOffset, ob.Length);
        change?.Invoke(objects);

        BgdaCollisionReach? where = null;
        if (reach)
        {
            var world = BgdaWorldCollisionTests.World(_dir, "TAVERN.GOB");
            var map = BgdaCollisionMap.Build(world, openDoors: true)!;
            where = BgdaCollisionReach.Compute(map,
                objects.Where(o => o.Name == "Player1").Select(o => ((double)o.Floats[0], (double)o.Floats[1])),
                objects.Where(o => o.Name == "PushTrigger").Select(o => ((double)o.Floats[0], (double)o.Floats[1])));
        }

        return new BgdaLevelCheckInput
        {
            LevelName = "tavern",
            Objects = objects,
            EntryNames = lmp.EffectiveEntryNames(),
            Entry = lmp.GetEntryBytes,
            GobArchives = gob.Directory.Keys.ToList(),
            Levels = BgdaObjectClasses.LevelTable.Select(l => l.Name).Concat(new[] { "tavern", "town", "cellar1" }).ToList(),
            Reach = where,
        };
    }

    [Test]
    public void StockTavern_HasNoProblems_AndTheMisspeltSpeaker()
    {
        var issues = BgdaLevelCheck.Run(Tavern(reach: true));

        Assert.That(issues.Where(i => i.Kind == BgdaLevelIssueKind.Problem), Is.Empty);
        // caravanguard_script starts Keaira's conversation as "Kaeira".
        Assert.That(issues.Any(i => i.Topic == "Objects" && i.Text.Contains("\"Kaeira\"")), Is.True);
        // Two story flags the shipped dialogue sets that the game has no room for.
        Assert.That(issues.Count(i => i.Topic == "Flags" && i.Text.Contains("garikGivesReward")), Is.EqualTo(1));
        Assert.That(issues.Any(i => i.Topic == "Collision"), Is.False);
    }

    [Test]
    public void AnObjectFarOutsideTheLevel_IsAWarning_WithNoPlaceToShow()
    {
        // As the disable_sewer_bugbea trigger of a SEWER1.GOB has it: 1.03E+22 for X.
        var damaged = BitConverter.Int32BitsToSingle(0x640BC7F7);
        var issues = BgdaLevelCheck.Run(new BgdaLevelCheckInput
        {
            Objects = new[]
            {
                new ObjectData("Player1", 0, new float[] { 0, 0, 0 }, new List<string>()),
                new ObjectData("Trigger", 0, new[] { damaged, 0, 0 }, new List<string> { "w=-337", "h=-110" }),
                new ObjectData("Trigger", 0, new[] { -719.2f, 3117.3f, 480 }, new List<string> { "w=1585", "h=1030" }),
                new ObjectData("Chest", 0, new[] { 0, float.NaN, 0 }, new List<string>()),
            }
        });

        var far = issues.Where(i => i.Text.Contains("far outside the level")).ToList();
        Assert.That(far.Select(i => i.Text.Split(' ')[0]), Is.EquivalentTo(new[] { "Trigger", "Chest" }));
        Assert.That(far.All(i => i.Kind == BgdaLevelIssueKind.Warning && !i.HasPlace), Is.True);
        Assert.That(far[0].Text.Length, Is.LessThan(200), "no 23-digit numbers");
    }

    [Test]
    public void SoundsHeardOnce_AndClipsTheLevelDoesntHave_AreWarnings()
    {
        var list = VoiceList.Empty();
        foreach (var clip in new[] { "a.vag", "b.vag" }) list.Add(clip, VoiceList.Sector);
        List<BgdaLevelIssue> Check(byte[]? voices, params AmbientGroup[] groups) => BgdaLevelCheck.Run(new BgdaLevelCheckInput
        {
            Objects = new[] { new ObjectData("Player1", 0, new float[] { 0, 0, 0 }, new List<string>()) },
            EntryNames = voices == null ? new[] { "ambient.bin" } : new[] { "ambient.bin", "dialog.bin" },
            Entry = name => name == "ambient.bin" ? AmbientSounds.Write("inn", groups) : name == "dialog.bin" ? voices : null,
        }).Where(i => i.Topic == "Sounds").ToList();

        var song = new AmbientGroup("song", 1, 30, 0, 5, new[] { "a.vag", "b.vag" });
        Assert.That(Check(list.ToArray(), song), Is.Empty);
        Assert.That(Check(list.ToArray(), song with { Clips = new[] { "b.vag" } }).Single().Text, Does.Contain("heard once"));
        Assert.That(Check(list.ToArray(), song with { Clips = new[] { "a.vag", "c.vag" } }).Single().Text, Does.Contain("c.vag, which isn't in the level's voice list"));
        Assert.That(Check(null, song), Is.Empty, "no list: the clips can't be looked up");
    }

    [Test]
    public void BrokenReferences_AreProblems_ListedFirst()
    {
        var issues = BgdaLevelCheck.Run(Tavern(objects =>
        {
            objects.Add(new ObjectData("Drunk", 0, new float[] { 0, 100, 0 },
                new List<string> { "callName=Pat", "dialogScript=pat_script" }));
            objects.Add(new ObjectData("PushTrigger", 0, new float[] { 0, 120, 0 },
                new List<string> { "action==nosuchcut", "message=ToTown" }));
            objects.Add(new ObjectData("PushTrigger", 0, new float[] { 0, 140, 0 }, new List<string> { "action=+nowhere" }));
            objects.Add(new ObjectData("Lizardmen", 0, new float[] { 0, 160, 0 }, new List<string>()));
            objects.Add(new ObjectData("UserParamProp", 0, new float[] { 0, 180, 0 }, new List<string> { "lump=missing.lmp" }));
        }));

        var problems = issues.TakeWhile(i => i.Kind == BgdaLevelIssueKind.Problem).ToList();
        Assert.That(problems.Any(i => i.Text.Contains("pat_script")), Is.True);
        Assert.That(problems.Any(i => i.Text.Contains("nosuchcut.cut")), Is.True);
        Assert.That(problems.Any(i => i.Text.Contains("\"nowhere\"")), Is.True);
        Assert.That(problems.Any(i => i.Text.Contains("missing.lmp")), Is.True);
        Assert.That(issues.Any(i => i.Kind == BgdaLevelIssueKind.Warning && i.Text.Contains("\"Lizardmen\"")), Is.True);
        Assert.That(problems.All(i => i.HasPlace), Is.True, "each of these is an object, so it has a place");
    }

    [Test]
    public void TalkPropertiesOnAProp_AreIgnoredByTheGame()
    {
        // Pete's first patron: a UserParamProp given a character's properties.
        var issues = BgdaLevelCheck.Run(Tavern(objects =>
        {
            objects.Add(new ObjectData("UserParamProp", -16384, new float[] { -90.8f, 309.6f, 0 }, new List<string>
                { "lump=tman2.lmp", "model=barpatron.vif", "callName=Patron", "dialogName=Patron", "dialogScript=drunk_script" }));
            objects.Add(new ObjectData("Drunk", 0, new float[] { 0, 100, 0 },
                new List<string> { "callName=Pat", "dialogName=Pat", "dialogScript=drunk_script" }));
            objects.Add(new ObjectData("Beholder", 0, new float[] { 0, 140, 0 },
                new List<string> { "callName=Xantam", "dialogName=Xantam", "dialogScript=drunk_script" }));
        }));

        var prop = issues.Where(i => i.Text.Contains("can't talk to")).ToList();
        Assert.That(prop, Has.Count.EqualTo(1));
        Assert.That(prop[0].Kind, Is.EqualTo(BgdaLevelIssueKind.Warning));
        Assert.That(prop[0].Text, Does.StartWith("UserParamProp (Patron) at -91, 310 has dialogName= and dialogScript=")
            .And.Contain("Talking prop"));
        Assert.That(prop[0].HasPlace, Is.True);

        // The stock Tavern has none.
        Assert.That(BgdaLevelCheck.Run(Tavern()).Any(i => i.Text.Contains("can't talk to")), Is.False);
    }

    [Test]
    public void FlagsTheExecutableAdds_AreFlags_AndKarneDeadIsANote()
    {
        void Change(List<ObjectData> objects)
        {
            objects.Add(new ObjectData("PushTrigger", 0, new float[] { 0, 120, 0 }, new List<string> { "action=#quest01", "key=@quest01" }));
            objects.Add(new ObjectData("Drunk", 0, new float[] { 0, 140, 0 }, new List<string> { "callName=Pat", "exclamation=quest02" }));
            objects.Add(new ObjectData("PushTrigger", 0, new float[] { 0, 160, 0 }, new List<string> { "key=@Quest03" }));
            objects.Add(new ObjectData("PushTrigger", 0, new float[] { 0, 180, 0 }, new List<string> { "key=@karneDead" }));
        }

        string[] Flags(BgdaLevelCheckInput input) =>
            BgdaLevelCheck.Run(input).Where(i => i.Topic == "Flags" && !i.Text.Contains("garikGivesReward")).Select(i => i.Text).ToArray();

        // no executable to say: all three new names are warned about, and the warning says why it can't know
        var none = Flags(Tavern(Change));
        Assert.That(none.Count(t => t.Contains("quest01")), Is.EqualTo(2), "action= and key=");
        Assert.That(none.Any(t => t.Contains("exclamation=quest02") && t.Contains("No executable was at hand")), Is.True);

        // an executable that adds quest01-quest03: only the one in other capitals, with what it means
        var input = Tavern(Change);
        var added = Tavern(Change);
        var with = Flags(new BgdaLevelCheckInput
        {
            LevelName = input.LevelName, Objects = input.Objects, EntryNames = input.EntryNames, Entry = input.Entry,
            GobArchives = input.GobArchives, Levels = input.Levels, AddedFlags = new[] { "quest01", "quest02", "quest03" }
        });
        Assert.That(with.Any(t => t.Contains("quest01") || t.Contains("quest02")), Is.False);
        Assert.That(with.Single(t => t.Contains("Quest03")), Does.Contain("or the 3 the executable adds").And.EndWith("did you mean quest03?"));
        var note = with.Single(t => t.Contains("karneDead"));
        Assert.That(note, Does.Contain("never survives a save and load"));
        Assert.That(BgdaLevelCheck.Run(added).Single(i => i.Text.Contains("karneDead")).Kind, Is.EqualTo(BgdaLevelIssueKind.Note));
    }

    /// <summary>startDialog's first argument is only the name the box shows: one without letters is meant, a misspelt one isn't.</summary>
    [Test]
    public void TheNameADialogueShows_MayBeNobodys()
    {
        var tavern = Tavern();
        var dbin = tavern.EntryNames.First(n => n.EndsWith(".dbin", StringComparison.OrdinalIgnoreCase));
        var build = ScriptBuild.Build(Array.Empty<byte>(),
            $"void hidden() {{ startDialog(\"???\", \"{dbin}\", 0); }}\n" +
            $"void typo() {{ startDialog(\"Kaeira\", \"{dbin}\", 0); }}\n" +
            "void camera() { setTalkTarget(\"???\", 1900, 58, 60, 0, 0); }", null);
        Assert.That(build.Succeeded, Is.True);
        var said = BgdaLevelCheck.Run(new BgdaLevelCheckInput
        {
            LevelName = tavern.LevelName, Objects = tavern.Objects, EntryNames = tavern.EntryNames, GobArchives = tavern.GobArchives, Levels = tavern.Levels,
            Entry = n => n.Equals("script.scr", StringComparison.OrdinalIgnoreCase) ? build.Script! : tavern.Entry(n)
        }).Where(i => i.Topic == "Objects").Select(i => i.Text).ToList();

        Assert.That(said.Any(t => t.StartsWith("hidden's")), Is.False, "nobody is looked for");
        Assert.That(said.Single(t => t.StartsWith("typo's")), Does.Contain("shows the name \"Kaeira\"").And.Contain("misspelt"));
        Assert.That(said.Single(t => t.StartsWith("camera's")), Does.Contain("looks for \"???\""), "the camera does need somebody");
    }

    [Test]
    public void MoreThan64CallNames_IsAProblem()
    {
        var issues = BgdaLevelCheck.Run(Tavern(objects =>
        {
            for (var i = 0; i < 64; i++)
                objects.Add(new ObjectData("Kobold", 0, new float[] { 0, 0, 0 }, new List<string> { "callName=mob" }));
        }));

        Assert.That(issues.Any(i => i.Kind == BgdaLevelIssueKind.Problem && i.Text.Contains("more than the 64")), Is.True);
    }

    /// <summary>The Tavern with a cat.lmp that has only what sitting models of cats play, and then a wandering Cat, whose class plays the rest.</summary>
    [Test]
    public void AClassWhoseArchiveInTheGobIsIncomplete()
    {
        var path = Path.Combine(_dir, "CAT.LMP");
        if (!File.Exists(path)) Assert.Ignore("Test_files/CAT.LMP was not found.");
        var bytes = File.ReadAllBytes(path);
        var disc = new LmpFile(EngineVersion.DarkAlliance, "CAT.LMP", bytes, 0, bytes.Length);
        disc.ReadDirectory();
        var gob = new GobFile(EngineVersion.DarkAlliance, Path.Combine(_dir, "TAVERN.GOB"));
        foreach (var lmp in gob.Directory.Values) lmp.ReadDirectory();

        List<BgdaLevelIssue> Check(Action<List<ObjectData>>? change, bool whole)
        {
            var tavern = Tavern(change);
            var cat = disc.EffectiveEntryNames().Where(n => whole || !n.EndsWith(".anm") || n.Contains("idle")).ToList();
            return BgdaLevelCheck.Run(new BgdaLevelCheckInput
            {
                LevelName = tavern.LevelName, Objects = tavern.Objects, EntryNames = tavern.EntryNames, Entry = tavern.Entry, GobArchives = tavern.GobArchives.Append("cat.lmp").ToList(),
                GobArchiveEntries = n => n == "cat.lmp" ? cat
                    : gob.Directory.FirstOrDefault(a => a.Key.Equals(n, StringComparison.OrdinalIgnoreCase)).Value?.EffectiveEntryNames(),
                DiscArchiveEntries = n => n.Equals("cat.lmp", StringComparison.OrdinalIgnoreCase) ? disc.EffectiveEntryNames() : null
            }).Where(i => i.Topic == "Archives").ToList();
        }

        void AddCat(List<ObjectData> objects) => objects.Add(LevelObjects.Create("Cat", -26, -112, 0, 0, Array.Empty<string>()));
        Assert.That(Check(null, false), Is.Empty); // the game's own Tavern
        var found = Check(AddCat, false).Single();
        Assert.That(found.Kind, Is.EqualTo(BgdaLevelIssueKind.Warning));
        Assert.That(found.Text, Does.Contain("6 animations").And.Contain("CAT.LMP").And.Contain("whole archive"));
        Assert.That(Check(AddCat, true), Is.Empty);

        // a model placed from an archive has to have what it names
        var prop = Check(objects => objects.Add(LevelObjects.Create("UserParamProp", 0, 0, 0, 0,
            new[] { "lump=cat.lmp", "model=cata.vif", "texture=cata.tex", "anim=cat_walk.anm" })), false).Single();
        Assert.That(prop.Kind, Is.EqualTo(BgdaLevelIssueKind.Problem));
        Assert.That(prop.Text, Does.Contain("uses cat_walk.anm, which isn't in cat.lmp"));
    }

    /// <summary>No level of the game's own has a class with an incomplete archive, or a model placed from an archive that isn't all there.</summary>
    [Test]
    public void TheGamesOwnLevelsHaveWholeArchives()
    {
        IReadOnlyList<string> Names(LmpFile lmp)
        {
            lmp.ReadDirectory();
            return lmp.EffectiveEntryNames().ToList();
        }

        var disc = Directory.GetFiles(_dir, "*.LMP").ToDictionary(f => Path.GetFileName(f), f =>
        {
            var bytes = File.ReadAllBytes(f);
            return Names(new LmpFile(EngineVersion.DarkAlliance, Path.GetFileName(f), bytes, 0, bytes.Length));
        }, StringComparer.OrdinalIgnoreCase);
        var levels = 0;
        foreach (var path in Directory.GetFiles(_dir, "*.GOB"))
        {
            var gob = new GobFile(EngineVersion.DarkAlliance, path);
            var archives = gob.Directory.ToDictionary(a => a.Key, a => Names(a.Value), StringComparer.OrdinalIgnoreCase);
            if (gob.Directory.Values.FirstOrDefault(l => l.Directory.ContainsKey("objects.ob")) is not { } level) continue;
            var ob = level.Directory["objects.ob"];
            var found = BgdaLevelCheck.Run(new BgdaLevelCheckInput
            {
                Objects = ObDecoder.Decode(level.FileData, ob.StartOffset, ob.Length), GobArchives = archives.Keys.ToList(),
                GobArchiveEntries = n => archives.GetValueOrDefault(n), DiscArchiveEntries = n => disc.GetValueOrDefault(n)
            }).Where(i => i.Topic == "Archives").Select(i => i.Text).ToList();
            Assert.That(found, Is.Empty, Path.GetFileName(path));
            levels++;
        }

        Assert.That(levels, Is.GreaterThan(0));
    }
}
