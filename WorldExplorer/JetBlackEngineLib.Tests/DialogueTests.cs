using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Scripting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Dialogue trees (.dbin), their conditions and actions, the level's text and the preview, against the Tavern in
/// Test_files/TAVERN.GOB and every other GOB there (skipped when the files are not present). Lortimer's tree,
/// drunk.dbin, is eleven lines with no replies: nodes 0-9 are his snores and node 10 is the monkeys.
/// </summary>
[TestFixture]
public class DialogueTests
{
    private string? _testFiles;
    private LmpFile? _tavern;

    [OneTimeSetUp]
    public void FindTestFiles()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "TAVERN.GOB")))
        {
            dir = dir.Parent;
        }

        if (dir == null) return;
        _testFiles = Path.Combine(dir.FullName, "Test_files");
        _tavern = Level(Path.Combine(_testFiles, "TAVERN.GOB"), "tavern.lmp");
    }

    private LmpFile Tavern()
    {
        if (_tavern == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");
        return _tavern!;
    }

    private static LmpFile Level(string gobPath, string lmpName)
    {
        var gob = new GobFile(EngineVersion.DarkAlliance, gobPath);
        var lmp = gob.Directory[lmpName];
        lmp.ReadDirectory();
        return lmp;
    }

    private static byte[] Entry(LmpFile lmp, string name) => lmp.GetEntryBytes(name)!;

    private static DialogueTree Tree(LmpFile lmp, string name) => DialogueTree.Read(Entry(lmp, name));

    // ─────────────────────────────────────────────────────────────────────────
    // Trees
    // ─────────────────────────────────────────────────────────────────────────

    [Test]
    public void Tavern_EveryTreeIsWrittenBackByteForByte()
    {
        var lmp = Tavern();
        var trees = lmp.EffectiveEntryNames().Where(n => n.EndsWith(".dbin")).ToList();
        Assert.That(trees, Has.Count.EqualTo(9));
        foreach (var name in trees)
        {
            var bytes = Entry(lmp, name);
            Assert.That(DialogueTree.Read(bytes).ToArray().SequenceEqual(bytes), Is.True, name);
        }
    }

    [Test]
    public void EveryTestGob_EveryTreeIsWrittenBackByteForByte()
    {
        Tavern();
        var count = 0;
        foreach (var path in Directory.GetFiles(_testFiles!, "*.GOB"))
        {
            // OLD.GOB's early trees are malformed (reply counts and links), as the game never reads them.
            if (Path.GetFileName(path).Equals("OLD.GOB", StringComparison.OrdinalIgnoreCase)) continue;
            GobFile gob;
            try { gob = new GobFile(EngineVersion.DarkAlliance, path); }
            catch (Exception) { continue; }
            foreach (var lmp in gob.Directory.Values)
            {
                try { lmp.ReadDirectory(); }
                catch (Exception) { continue; }
                foreach (var name in lmp.EffectiveEntryNames().Where(n => n.EndsWith(".dbin")))
                {
                    var bytes = Entry(lmp, name);
                    var tree = DialogueTree.Read(bytes);
                    Assert.That(tree.ToArray().SequenceEqual(bytes), Is.True, $"{Path.GetFileName(path)} {name}");
                    Assert.That(tree.Errors(), Is.Empty, $"{Path.GetFileName(path)} {name}");
                    count++;
                }
            }
        }

        Assert.That(count, Is.GreaterThanOrEqualTo(9));
    }

    [Test]
    public void Tavern_LortimersTree()
    {
        var tree = Tree(Tavern(), "drunk.dbin");
        Assert.That(tree.Nodes, Has.Count.EqualTo(11));
        Assert.That(tree.Nodes.All(n => n.Replies.Count == 0), Is.True);
        Assert.That(tree.Nodes.Take(10).All(n => n.TextKey == "drunk_1"), Is.True);
        Assert.That(tree.Nodes[10].TextKey, Is.EqualTo("drunk_2"));
        Assert.That(tree.Nodes[10].Voice, Is.EqualTo("lort02.vag"));
        Assert.That(tree.Nodes[10].Face, Is.EqualTo("lort02.anm"));
        Assert.That(Entry(Tavern(), "drunk.dbin")[0x3F], Is.EqualTo((byte)11), "node 0 holds the number of nodes");
    }

    [Test]
    public void Tavern_TheBartendersTree()
    {
        var tree = Tree(Tavern(), "bartend.dbin");
        Assert.That(tree.Nodes, Has.Count.EqualTo(40));
        Assert.That(tree.Nodes.Sum(n => n.Replies.Count), Is.EqualTo(55));
        Assert.That(tree.Errors(), Is.Empty);
    }

    [Test]
    public void ANewTree_IsOneNodeAndReadsBack()
    {
        var tree = DialogueTree.Create("lort_1");
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "lort_1_o1", Action = "#mine3Clear", Next = 1 });
        tree.AddNode(new DialogueNode { TextKey = "lort_2", Voice = "lort03.vag" });
        var bytes = tree.ToArray();
        Assert.That(bytes.Length, Is.EqualTo(2 * DialogueTree.NodeSize));
        Assert.That(bytes[0x3F], Is.EqualTo((byte)2));
        var back = DialogueTree.Read(bytes);
        Assert.That(back.Nodes[0].Replies[0].Action, Is.EqualTo("#mine3Clear"));
        Assert.That(back.Nodes[0].Replies[0].Next, Is.EqualTo(1));
        Assert.That(back.Nodes[1].Voice, Is.EqualTo("lort03.vag"));
        Assert.That(back.ToArray().SequenceEqual(bytes), Is.True);
    }

    [Test]
    public void Errors_StopTheTreeBeingWritten()
    {
        var tree = DialogueTree.Create("a_key_far_too_long");
        Assert.That(tree.Errors().Count(), Is.EqualTo(1));
        Assert.That(() => tree.ToArray(), Throws.ArgumentException);

        tree = DialogueTree.Create("lort_1");
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "lort_1_o1", Next = 3 });
        Assert.That(tree.Errors().Single(), Does.Contain("node 3"));

        tree = DialogueTree.Create("lort_1");
        for (var i = 0; i < 13; i++) tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "r" + i });
        Assert.That(tree.Errors().Single(), Does.Contain("13 replies"));
    }

    [Test]
    public void Warnings_FindAnAutolinkCircle()
    {
        var tree = DialogueTree.Create("a");
        tree.AddNode(new DialogueNode { TextKey = "b" });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = DialogueTree.AutoLinkKey, Next = 1 });
        tree.Nodes[1].Replies.Add(new DialogueReply { TextKey = DialogueTree.AutoLinkKey, Next = 0 });
        Assert.That(tree.Warnings().Count(w => w.Contains("circle")), Is.EqualTo(2));

        tree.Nodes[1].Replies[0].Condition = "@mine3Clear";
        Assert.That(tree.Warnings().Any(w => w.Contains("circle")), Is.False, "a condition can stop the circle");
    }

    [Test]
    public void RemoveNode_KeepsTheLinksPointingAtTheSameNodes()
    {
        var tree = DialogueTree.Create("a");
        tree.AddNode(new DialogueNode { TextKey = "b" });
        tree.AddNode(new DialogueNode { TextKey = "c" });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "to_b", Next = 1 });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "to_c", Next = 2 });
        tree.RemoveNode(1);
        Assert.That(tree.Nodes.Select(n => n.TextKey).ToArray(), Is.EqualTo(new[] { "a", "c" }));
        Assert.That(tree.Nodes[0].Replies[0].Next, Is.EqualTo(-1), "the link to the removed node ends the talk");
        Assert.That(tree.Nodes[0].Replies[1].Next, Is.EqualTo(1), "the link to c follows it down");
    }

    [Test]
    public void MoveNode_KeepsTheLinksPointingAtTheSameNodes()
    {
        var tree = DialogueTree.Create("a");
        tree.AddNode(new DialogueNode { TextKey = "b" });
        tree.AddNode(new DialogueNode { TextKey = "c" });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "to_c", Next = 2 });
        tree.Nodes[2].Replies.Add(new DialogueReply { TextKey = "to_a", Next = 0 });
        tree.Nodes[2].Replies.Add(new DialogueReply { TextKey = "to_b", Next = 1 });
        tree.MoveNode(2, 0);
        Assert.That(tree.Nodes.Select(n => n.TextKey).ToArray(), Is.EqualTo(new[] { "c", "a", "b" }));
        Assert.That(tree.Nodes[1].Replies[0].Next, Is.EqualTo(0));
        Assert.That(tree.Nodes[0].Replies.Select(r => r.Next).ToArray(), Is.EqualTo(new[] { 1, 2 }));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Conditions and actions
    // ─────────────────────────────────────────────────────────────────────────

    [TestCase("", DialogueActionKind.None, "")]
    [TestCase("#NEB_Quest", DialogueActionKind.SetFlag, "NEB_Quest")]
    [TestCase("!#alythToggle", DialogueActionKind.ClearFlag, "alythToggle")]
    [TestCase("@heardAboutBeholder", DialogueActionKind.FlagIsSet, "heardAboutBeholder")]
    [TestCase("!@ratMission", DialogueActionKind.FlagIsClear, "ratMission")]
    [TestCase("store", DialogueActionKind.Function, "store")]
    [TestCase("+shells1", DialogueActionKind.ChangeLevel, "shells1")]
    [TestCase("=karne1", DialogueActionKind.Cutscene, "karne1")]
    [TestCase("*gate", DialogueActionKind.SwitchOn, "gate")]
    [TestCase("!*gate", DialogueActionKind.SwitchOff, "gate")]
    [TestCase("!store", DialogueActionKind.Other, "!store")]
    [TestCase("+temple1:#mine3Clear", DialogueActionKind.Other, "+temple1:#mine3Clear")]
    public void Parse_ReadsEachFormAndWritesItBack(string text, DialogueActionKind kind, string name)
    {
        var action = DialogueAction.Parse(text);
        Assert.That(action.Kind, Is.EqualTo(kind));
        Assert.That(action.Name, Is.EqualTo(name));
        Assert.That(action.Text, Is.EqualTo(text));
    }

    [Test]
    public void Parse_AMessage()
    {
        var action = DialogueAction.Parse("%gateTitle,gateLocked");
        Assert.That(action.Kind, Is.EqualTo(DialogueActionKind.Message));
        Assert.That(action.Name, Is.EqualTo("gateTitle"));
        Assert.That(action.Message, Is.EqualTo("gateLocked"));
        Assert.That(action.Text, Is.EqualTo("%gateTitle,gateLocked"));
    }

    [Test]
    public void Tavern_EveryConditionAndActionIsUnderstood()
    {
        var lmp = Tavern();
        var conditions = new List<string>();
        var actions = new List<string>();
        foreach (var name in lmp.EffectiveEntryNames().Where(n => n.EndsWith(".dbin")))
        {
            foreach (var reply in Tree(lmp, name).Nodes.SelectMany(n => n.Replies))
            {
                if (reply.Condition.Length > 0) conditions.Add(reply.Condition);
                if (reply.Action.Length > 0) actions.Add(reply.Action);
            }
        }

        Assert.That(conditions.Count, Is.GreaterThan(20));
        Assert.That(actions.Count, Is.GreaterThan(30));
        foreach (var text in conditions.Concat(actions))
        {
            var parsed = DialogueAction.Parse(text);
            Assert.That(parsed.Kind, Is.Not.EqualTo(DialogueActionKind.Other), text);
            Assert.That(parsed.Text, Is.EqualTo(text));
        }

        foreach (var text in conditions)
        {
            Assert.That(DialogueAction.Parse(text).Problem(true), Is.Null, text);
        }
    }

    [Test]
    public void Problem_SaysWhatCanBeACondition()
    {
        Assert.That(new DialogueAction(DialogueActionKind.SetFlag, "mine3Clear").Problem(true), Is.Not.Null);
        Assert.That(new DialogueAction(DialogueActionKind.SetFlag, "mine3Clear").Problem(false), Is.Null);
        Assert.That(new DialogueAction(DialogueActionKind.FlagIsSet, "").Problem(true), Is.Not.Null);
        Assert.That(new DialogueAction(DialogueActionKind.Function, "has space").Problem(false), Is.Not.Null);
        Assert.That(new DialogueAction(DialogueActionKind.Function, new string('a', 32)).Problem(false), Is.Not.Null);
    }

    [Test]
    public void StoryFlags_TheTableAndTheFreeOnes()
    {
        Assert.That(StoryFlags.All.Count, Is.EqualTo(115));
        Assert.That(StoryFlags.Free.ToArray(), Is.EqualTo(new[] { "BART_TheifComment", "mine3Clear" }));
        Assert.That(StoryFlags.ForPicking().First(), Is.EqualTo("BART_TheifComment"));
        Assert.That(StoryFlags.ForPicking().Count(), Is.EqualTo(114), "karneDead once");
        Assert.That(StoryFlags.Note("mine1Clear"), Is.EqualTo("Lortimer's quest"));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Text
    // ─────────────────────────────────────────────────────────────────────────

    [Test]
    public void Tavern_TextInFiveLanguages()
    {
        var text = LevelText.Read(Tavern());
        Assert.That(text.Stems.ToArray(), Is.EqualTo(new[] { "act1", "tavern" }));
        Assert.That(text.DefaultStem, Is.EqualTo("tavern"));
        Assert.That(text.Problems, Is.Empty);
        Assert.That(text.Get("drunk_2", 0), Is.EqualTo("Fsgdf... monkeys... (giggles)"));
        Assert.That(text.Get("drunk_2", 1), Is.EqualTo("Gregfds... singes..."));
        Assert.That(text.TableOf("drunk_2"), Is.EqualTo("tavern"));
        Assert.That(text.Get("no_such_key", 0), Is.Null);
    }

    [Test]
    public void Tavern_SettingATextRewritesOnlyItsFile()
    {
        var lmp = Tavern();
        var text = LevelText.Read(lmp);
        Assert.That(text.ChangedFiles(), Is.Empty);

        text.Set("drunk_2", 0, "Monkeys!");
        var changed = text.ChangedFiles().ToList();
        Assert.That(changed.Select(c => c.Entry).ToArray(), Is.EqualTo(new[] { "tavern.uni" }));
        var before = Data.Text.UniTextFile.Read(Entry(lmp, "tavern.uni"));
        var after = Data.Text.UniTextFile.Read(changed[0].Bytes);
        Assert.That(after.Entries, Has.Count.EqualTo(before.Entries.Count));
        Assert.That(after.Get("drunk_2"), Is.EqualTo("Monkeys!"));
        Assert.That(after.Entries.Where(e => e.Key != "drunk_2").SequenceEqual(before.Entries.Where(e => e.Key != "drunk_2")), Is.True);
    }

    [Test]
    public void Tavern_ANewKeyGoesInTheLevelsOwnTableInEveryLanguage()
    {
        var text = LevelText.Read(Tavern());
        var key = text.NewKey("lort");
        Assert.That(key, Is.EqualTo("lort_1"));
        text.SetAll(key, new[] { "Hello", "Bonjour" });
        Assert.That(text.ChangedFiles().Select(c => c.Entry).OrderBy(n => n, StringComparer.Ordinal).ToArray(),
            Is.EqualTo(new[] { "tavern.uni", "tavern_fr.uni", "tavern_ge.uni", "tavern_it.uni", "tavern_sp.uni" }));
        Assert.That(text.Get(key, 1), Is.EqualTo("Bonjour"));
        Assert.That(text.Get(key, 2), Is.EqualTo("Hello"), "a language not given gets the English");
        Assert.That(text.NewKey("lort"), Is.EqualTo("lort_2"));
    }

    [Test]
    public void CheckText_KnowsTheFont()
    {
        Assert.That(LevelText.CheckText("Où est la clé? “ça va!” *hic*"), Is.Null);
        Assert.That(LevelText.CheckText("Tab\there"), Is.Not.Null);
        Assert.That(LevelText.CheckText("€5"), Does.Contain("€"));
        Assert.That(LevelText.CheckKey("lort_10_o1"), Is.Null);
        Assert.That(LevelText.CheckKey("lort 1"), Is.Not.Null);
        Assert.That(LevelText.CheckKey("a_key_far_too_long"), Is.Not.Null);
    }

    [TestCase("act1.uni", "act1", 0)]
    [TestCase("act1_fr.uni", "act1", 1)]
    [TestCase("tavern_sp.uni", "tavern", 4)]
    [TestCase("gtext_ge.uni", "gtext", 2)]
    public void Split_NamesTheTableAndLanguage(string name, string stem, int language)
    {
        Assert.That(LevelText.Split(name), Is.EqualTo((stem, language)));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Preview and starts
    // ─────────────────────────────────────────────────────────────────────────

    private static DialogueTree Quest()
    {
        // 0: "Got a job?" — Yes (sets mine3Clear) → 1, No → end, Reward (if mine3Clear) → 2
        // 1: autolink → 2 (runs lortAccept)     2: "Thanks." (no replies)
        var tree = DialogueTree.Create("ask");
        tree.AddNode(new DialogueNode { TextKey = "accepted" });
        tree.AddNode(new DialogueNode { TextKey = "thanks" });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "yes", Action = "#mine3Clear", Next = 1 });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "no" });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = "reward", Condition = "@mine3Clear", Next = 2 });
        tree.Nodes[1].Replies.Add(new DialogueReply { TextKey = DialogueTree.AutoLinkKey, Action = "lortAccept", Next = 2 });
        return tree;
    }

    [Test]
    public void Player_FollowsRepliesAutolinksAndFlags()
    {
        var player = new DialoguePlayer(Quest());
        var step = player.Start(0);
        Assert.That(step.Lines.ToArray(), Is.EqualTo(new[] { 0 }));
        Assert.That(step.Replies.ToArray(), Is.EqualTo(new[] { 0, 1 }), "the reward reply waits for its flag");

        step = player.Choose(step, 0);
        Assert.That(step.Lines.ToArray(), Is.EqualTo(new[] { 1, 2 }), "the autolink shows both lines together");
        Assert.That(step.Effects.ToArray(), Is.EqualTo(new[] { "sets mine3Clear", "runs lortAccept()" }));
        Assert.That(step.Ended, Is.True);
        Assert.That(player.Flags["mine3Clear"], Is.True);

        step = player.Start(0);
        Assert.That(step.Replies.ToArray(), Is.EqualTo(new[] { 0, 1, 2 }), "now the reward reply is offered");
        Assert.That(player.Choose(step, 1).Ended, Is.True, "no leads nowhere");
    }

    [Test]
    public void Player_AConditionalAutolinkFollowsTheFirstThatHolds()
    {
        var tree = DialogueTree.Create("start");
        tree.AddNode(new DialogueNode { TextKey = "dwarf" });
        tree.AddNode(new DialogueNode { TextKey = "other" });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = DialogueTree.AutoLinkKey, Condition = "checkIsDwarf", Next = 1 });
        tree.Nodes[0].Replies.Add(new DialogueReply { TextKey = DialogueTree.AutoLinkKey, Condition = "checkIsNotDwarf", Next = 2 });
        var player = new DialoguePlayer(tree);
        Assert.That(player.Start(0).Lines.ToArray(), Is.EqualTo(new[] { 0, 1 }), "a function counts as true");
        player.Functions["checkIsDwarf"] = false;
        Assert.That(player.Start(0).Lines.ToArray(), Is.EqualTo(new[] { 0, 2 }));
    }

    [Test]
    public void Tavern_LortimersTalkStartsHisTreeAtTheMonkeysOrASnore()
    {
        var script = EditableScript.Load(Entry(Tavern(), "script.scr"));
        var starts = DialogueStarts.Find(script, "drunk.dbin");
        Assert.That(starts.Count, Is.GreaterThanOrEqualTo(1));
        Assert.That(starts.All(s => s.Speaker == "Lortimer" && s.Function == "drunk_script"), Is.True);
        Assert.That(starts.Any(s => s.Node == 10), Is.True);
        Assert.That(DialogueStarts.TreesStarted(script).Contains("drunk.dbin"), Is.True);
    }
}
