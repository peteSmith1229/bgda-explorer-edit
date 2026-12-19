using JetBlackEngineLib.Data.DataContainers;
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
    public void MoreThan64CallNames_IsAProblem()
    {
        var issues = BgdaLevelCheck.Run(Tavern(objects =>
        {
            for (var i = 0; i < 64; i++)
                objects.Add(new ObjectData("Kobold", 0, new float[] { 0, 0, 0 }, new List<string> { "callName=mob" }));
        }));

        Assert.That(issues.Any(i => i.Kind == BgdaLevelIssueKind.Problem && i.Text.Contains("more than the 64")), Is.True);
    }
}
