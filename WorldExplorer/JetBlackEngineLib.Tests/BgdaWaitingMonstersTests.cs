using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Waiting monsters and the cutscenes that wake them (<see cref="BgdaWaitingMonsters"/>), on the stock SEWER1 in Test_files (skipped without it):
/// its bugbear.cut wakes the room's fourteen kobolds and the Chieftain, and nothing wakes a bugbear added with wait=1 beside them.
/// </summary>
[TestFixture]
public class BgdaWaitingMonstersTests
{
    private string _dir = "";

    [OneTimeSetUp]
    public void FindTestFiles() => _dir = BgdaWorldCollisionTests.TestFiles();

    private static readonly float[] PetesFirst = { -4.9f, 2897.2f, 360 };
    private static readonly float[] PetesSecond = { 111.8f, 2870f, 360 };

    private static ObjectData Bugbear(float[] at, string wait = "wait=1") =>
        new("BugBear", 0, (float[])at.Clone(), new List<string> { wait, "type=1", "champion=-1" });

    private static ObjectData HiddenThief() => new("Thief", 0, new[] { 0f, 300, 360 }, new List<string> { "hide=1" });

    /// <summary>The kobold at the first cast member's place, -84.9, 2543.9.</summary>
    private static ObjectData FirstKobold(IEnumerable<ObjectData> objects) =>
        objects.First(o => o.Name == "Kobold" && Math.Abs(o.Floats[0] + 84.9f) < 0.5f && Math.Abs(o.Floats[1] - 2543.9f) < 0.5f);

    /// <summary>A level's check input (its own archive), with its objects changed and its cutscenes replaced as asked.</summary>
    private BgdaLevelCheckInput Level(string gob, Action<List<ObjectData>>? change = null, Dictionary<string, byte[]>? cutscenes = null,
        bool noCutscenes = false, bool noScript = false)
    {
        var path = Path.Combine(_dir, gob);
        if (!File.Exists(path)) Assert.Ignore($"Test_files/{gob} was not found.");
        var lmp = LevelArchive(path)!;
        var ob = lmp.Directory["objects.ob"];
        var objects = ObDecoder.Decode(lmp.FileData, ob.StartOffset, ob.Length);
        change?.Invoke(objects);
        return new BgdaLevelCheckInput
        {
            LevelName = Path.GetFileNameWithoutExtension(lmp.Name),
            Objects = objects,
            EntryNames = lmp.EffectiveEntryNames().Where(n => !noCutscenes || !n.EndsWith(".cut", StringComparison.OrdinalIgnoreCase)).ToList(),
            Entry = n => noScript && n == "script.scr" ? null : cutscenes != null && cutscenes.TryGetValue(n, out var cut) ? cut : lmp.GetEntryBytes(n),
        };
    }

    private static LmpFile? LevelArchive(string path) =>
        new GobFile(EngineVersion.DarkAlliance, path).Directory.Values.FirstOrDefault(l =>
        {
            l.ReadDirectory();
            return l.Directory.ContainsKey("objects.ob");
        });

    private static List<BgdaLevelIssue> Waiting(BgdaLevelCheckInput input) => BgdaWaitingMonsters.Check(input).ToList();

    [Test]
    public void StockSewer1_BugbearCutsceneTakesTheKoboldsAndTheChieftain()
    {
        var input = Level("SEWER1.GOB");
        var cut = EditableCutscene.Load(input.Entry("bugbear.cut")!);
        var takes = BgdaWaitingMonsters.Takes(cut, input.Objects, input.LevelName);

        Assert.That(takes, Has.Count.EqualTo(15));
        Assert.That(takes.Take(14).All(o => o is { Name: "Kobold" } && o.GetProperty("wait") == "1"), Is.True);
        Assert.That(takes[14]!.Name, Is.EqualTo("BugBear"));
        Assert.That(takes[14]!.GetProperty("type"), Is.EqualTo("2"), "the Chieftain");
        Assert.That(Waiting(input), Is.Empty);
    }

    [Test]
    public void PetesBugbears_AreWarned_UntilTheCastHasThem()
    {
        void AddBoth(List<ObjectData> objects)
        {
            objects.Add(Bugbear(PetesFirst));
            objects.Add(Bugbear(PetesSecond));
        }

        var input = Level("SEWER1.GOB", AddBoth);
        var issues = Waiting(input);
        Assert.That(issues, Has.Count.EqualTo(2));
        Assert.That(issues.All(i => i.Kind == BgdaLevelIssueKind.Warning && i.Topic == "Cutscenes" && i.HasPlace), Is.True);
        Assert.That(issues[0].Text, Does.StartWith("BugBear at -5, 2897 has wait=1, but no cutscene's cast takes it"));
        Assert.That(issues[0].Text, Does.Contain("The nearest cast member is bugbear.cut's BugBear at 61, 2786, 129 units away."));
        Assert.That(issues[0].Text, Does.Contain("set the copy's X, Y and Z to -5, 2897, 360)"));

        // It is part of Check the level.
        Assert.That(BgdaLevelCheck.Run(input).Count(i => i.Text.Contains("no cutscene's cast takes it")), Is.EqualTo(2));

        // The fix: a copy of the Chieftain's row at each of them.
        var cut = EditableCutscene.Load(input.Entry("bugbear.cut")!);
        foreach (var at in new[] { PetesFirst, PetesSecond })
        {
            var chieftain = cut.Cast[14]; // a copy makes the cast anew
            cut.CopyActor(chieftain, "BugBear", at[0] - chieftain.X, at[1] - chieftain.Y, at[2] - chieftain.Z, withKeyframes: false);
        }

        Assert.That(Waiting(Level("SEWER1.GOB", AddBoth, new Dictionary<string, byte[]> { ["bugbear.cut"] = cut.ToArray() })), Is.Empty);
    }

    [Test]
    public void AKoboldMovedFromItsCastPlace_OrBeatenToItByANearerOne()
    {
        var moved = Waiting(Level("SEWER1.GOB", objects => FirstKobold(objects).Floats[0] -= 13));
        Assert.That(moved, Has.Count.EqualTo(1));
        Assert.That(moved[0].Text, Does.StartWith("Kobold at -98, 2544 has wait=1"));

        var beaten = Waiting(Level("SEWER1.GOB", objects =>
        {
            FirstKobold(objects).Floats[0] -= 8;
            objects.Add(new ObjectData("Kobold", 0, new[] { -86f, 2544f, 360 }, new List<string> { "type=0" }));
        }));
        Assert.That(beaten, Has.Count.EqualTo(1));
        Assert.That(beaten[0].Text,
            Does.Contain("bugbear.cut's Kobold at -85, 2544 is 8 units from it, but takes Kobold at -86, 2544, which is nearer."));
    }

    [Test]
    public void WaitTwo_WakesAtTheEndOfAnyCutsceneOrConversation_AndPokedBossesAreLeftAlone()
    {
        Assert.That(Waiting(Level("SEWER1.GOB", objects =>
        {
            objects.Add(Bugbear(PetesFirst, "wait=2"));
            objects.Add(Bugbear(PetesSecond, "wait=0"));
            objects.Add(new ObjectData("Karne", 0, new[] { 0f, 0, 360 }, new List<string> { "callName=Karne", "wait=1" }));
            objects.Add(new ObjectData("Beholder", 0, new[] { 0f, 100, 360 }, new List<string> { "callName=Xantam", "wait=2" }));
        })), Is.Empty);

        // Without its cutscenes, the end of one of the level's conversations still wakes it, but not the room's fourteen kobolds and Chieftain.
        var talksOnly = Waiting(Level("SEWER1.GOB", objects => objects.Add(Bugbear(PetesFirst, "wait=2")), noCutscenes: true));
        Assert.That(talksOnly, Has.Count.EqualTo(15));
        Assert.That(talksOnly.All(i => i.Text.Contains(" has wait=1, but the level has no cutscene to wake it")), Is.True);

        var neither = Waiting(Level("SEWER1.GOB", objects => objects.Add(Bugbear(PetesFirst, "wait=2")), noCutscenes: true, noScript: true));
        Assert.That(neither, Has.Count.EqualTo(16));
        Assert.That(neither.Any(i => i.Text.StartsWith("BugBear at -5, 2897 has wait=2, but the level has no cutscene or conversation")), Is.True);
    }

    /// <summary>THIEVES2 has no cutscene, but Karne talks: Pete's rat beside him wakes with wait=2, and not with wait=1.</summary>
    [Test]
    public void KarnesRat_WakesAsHisTalkEnds()
    {
        static ObjectData Rat(string wait) => new("GiantRat", 0, new[] { 2120.5f, -489.6f, 0 },
            new List<string> { "type=1", "champion=5", "callName=KarneRat", wait });

        Assert.That(Waiting(Level("THIEVES2.GOB", objects => objects.Add(Rat("wait=2")))), Is.Empty);

        var one = Waiting(Level("THIEVES2.GOB", objects => objects.Add(Rat("wait=1"))));
        Assert.That(one, Has.Count.EqualTo(1));
        Assert.That(one[0].Text, Does.Contain("has wait=1, but the level has no cutscene to wake it, so it never fights."));
        Assert.That(one[0].Text, Does.Contain("Make it wait=2, which wakes at the end of the first conversation"));
    }

    [Test]
    public void FlagEightWakesAllButWaitOne_AndHideIsANote()
    {
        void Add(List<ObjectData> objects)
        {
            objects.Add(Bugbear(PetesFirst, "wait=3"));
            objects.Add(HiddenThief());
        }

        // ethonfree.cut has flag 8: it holds every creature for the scene, and wakes all but those with 1 after it.
        Assert.That(Waiting(Level("SEWER1.GOB", Add)), Is.Empty);

        var without = Waiting(Level("SEWER1.GOB", Add, new Dictionary<string, byte[]> { ["ethonfree.cut"] = Array.Empty<byte>() }));
        Assert.That(without, Has.Count.EqualTo(2));
        Assert.That(without[0].Kind, Is.EqualTo(BgdaLevelIssueKind.Warning));
        Assert.That(without[0].Text, Does.StartWith("BugBear at -5, 2897 has wait=3, but"));
        Assert.That(without[1].Kind, Is.EqualTo(BgdaLevelIssueKind.Note));
        Assert.That(without[1].Text, Does.StartWith("Thief at 0, 300 has hide=1, but"));
    }

    /// <summary>The game's own levels: no warning, and as a note only CSEWER1's Thief, which nothing wakes.</summary>
    [Test]
    public void TheGamesOwnLevels_WakeEveryWaitingMonster()
    {
        var levels = 0;
        foreach (var path in Directory.GetFiles(_dir, "*.GOB"))
        {
            if (LevelArchive(path) == null) continue;
            var gob = Path.GetFileName(path);
            var found = Waiting(Level(gob)).Select(i => $"{i.Kind}: {i.Text}").ToList();
            if (gob.Equals("CSEWER1.GOB", StringComparison.OrdinalIgnoreCase))
            {
                Assert.That(found, Has.Count.EqualTo(1));
                Assert.That(found[0], Does.StartWith("Note: Thief at 1352, 2483 has hide=1"));
            }
            else
            {
                Assert.That(found, Is.Empty, gob);
            }

            levels++;
        }

        if (levels == 0) Assert.Ignore("Test_files has no levels.");
    }

    [Test]
    public void WaitIsKeptInAByte_AndHideIsThree()
    {
        static int Wait(params string[] properties) =>
            BgdaWaitingMonsters.Wait(new ObjectData("Kobold", 0, new[] { 0f, 0, 0 }, properties.ToList()));

        Assert.That(Wait(), Is.EqualTo(0));
        Assert.That(Wait("wait=1"), Is.EqualTo(1));
        Assert.That(Wait("wait= 2x"), Is.EqualTo(2));
        Assert.That(Wait("wait=256"), Is.EqualTo(0));
        Assert.That(Wait("wait=255"), Is.EqualTo(-1));
        Assert.That(Wait("wait=1", "hide=1"), Is.EqualTo(3));
        Assert.That(Wait("wait=1", "hide=0"), Is.EqualTo(1));
    }
}
