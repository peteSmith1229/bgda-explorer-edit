using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Who the heroes can talk to (<see cref="BgdaTalking"/>), and the Code view's Talking prop template, which makes a model
/// placed as a UserParamProp talk with a PushTrigger in front of it (the Tavern patron, tried in the game 18 Dec 2026).
/// </summary>
[TestFixture]
public class BgdaTalkingTests
{
    /// <summary>A level like Pete's Tavern: the seated patron, Lortimer, and an object with no callName.</summary>
    private static List<ObjectData> Level() => new()
    {
        new ObjectData("UserParamProp", -16384, new[] { -90.8f, 309.6f, 0f }, new List<string>
        {
            "lump=tman2.lmp", "model=barpatron.vif", "texture=barpatron.tex", "anim=bp_sitting1.anm", "callName=Patron",
        }),
        new ObjectData("Drunk", -16384, new[] { 15.3f, 316.2f, 0f }, new List<string>
        {
            "callName=Lortimer", "dialogName=Lortimer", "dialogScript=drunk_script", "talkCone=0",
        }),
        new ObjectData("Torch", 0, new[] { -150.1f, 354.3f, 23.4f }, new List<string>()),
    };

    [Test]
    public void TheTalkingClasses_AreTheFactorysCharacters()
    {
        Assert.That(BgdaTalking.TalkingClasses.Count, Is.EqualTo(25));
        foreach (var name in BgdaTalking.TalkingClasses.Concat(BgdaTalking.PokedTalkers))
            Assert.That(BgdaObjectClasses.Find(name), Is.Not.Null, name);

        Assert.That(BgdaTalking.CanTalk("Drunk"), Is.True);
        Assert.That(BgdaTalking.CanTalk("Sleyvas"), Is.True);
        Assert.That(BgdaTalking.CanTalk("NPC"), Is.True);
        // Townspeople, props and monsters don't read dialogName.
        foreach (var name in new[] { "UserParamProp", "TownMale1", "TownDwarf", "Guard", "Kobold", "Chest", "PushTrigger" })
        {
            Assert.That(BgdaTalking.CanTalk(name), Is.False, name);
            Assert.That(BgdaTalking.ReadsDialogScript(name), Is.False, name);
        }

        // Xantam's dialogScript runs when a trigger zone pokes him; his dialogName does nothing.
        Assert.That(BgdaTalking.ReadsDialogScript("Beholder"), Is.True);
        Assert.That(BgdaTalking.ReadsDialogName("Beholder"), Is.False);
    }

    [Test]
    public void InFront_FollowsTheGamesFacing()
    {
        static ObjectData At(short facing) => new("UserParamProp", facing, new[] { 10f, 20f, 5f }, new List<string>());

        // The Tavern's seated characters face -16384: Lortimer's PokeReflector is 40 units down y from him.
        var (x, y) = BgdaTalking.InFront(At(-16384), 25);
        Assert.That(x, Is.EqualTo(10f).Within(0.001f));
        Assert.That(y, Is.EqualTo(-5f).Within(0.001f));

        (x, y) = BgdaTalking.InFront(At(0), 25);
        Assert.That(x, Is.EqualTo(35f).Within(0.001f));
        Assert.That(y, Is.EqualTo(20f).Within(0.001f));

        (x, y) = BgdaTalking.InFront(At(16384), 25);
        Assert.That(x, Is.EqualTo(10f).Within(0.001f));
        Assert.That(y, Is.EqualTo(45f).Within(0.001f));

        (x, y) = BgdaTalking.InFront(At(-32768), 25);
        Assert.That(x, Is.EqualTo(-15f).Within(0.001f));
        Assert.That(y, Is.EqualTo(20f).Within(0.001f));
    }

    [Test]
    public void TheTrigger_StandsInFrontOfTheProp()
    {
        var patron = Level()[0];
        var trigger = BgdaTalking.TriggerFor(patron, "TalkToPatron", "patron_talk");

        Assert.That(trigger.Name, Is.EqualTo("PushTrigger"));
        Assert.That(trigger.I6, Is.EqualTo(patron.I6));
        // Where the trigger that worked in the game stood: (-90.8, 285).
        Assert.That(trigger.Floats[0], Is.EqualTo(-90.8f).Within(0.01f));
        Assert.That(trigger.Floats[1], Is.EqualTo(284.6f).Within(0.01f));
        Assert.That(trigger.Floats[2], Is.EqualTo(0f));
        Assert.That(trigger.Properties, Is.EqualTo(new[] { "message=TalkToPatron", "action=patron_talk" }));

        var level = Level();
        Assert.That(BgdaTalking.ExistingTrigger(level, "patron_talk"), Is.Null);
        level.Add(trigger);
        Assert.That(BgdaTalking.ExistingTrigger(level, "patron_talk"), Is.SameAs(trigger));
        Assert.That(BgdaTalking.ExistingTrigger(level, "patron"), Is.Null);
    }

    [Test]
    public void Find_SaysWhatACallNameNames()
    {
        var level = Level();

        var prop = BgdaTalking.Find(level, "Patron", forProp: true);
        Assert.That(prop.Kind, Is.EqualTo(BgdaTalkTargetKind.Prop));
        Assert.That(prop.Object, Is.SameAs(level[0]));
        Assert.That(prop.Advice, Is.Empty);

        // Pete's first try: the Talking character template on the patron.
        var propAsCharacter = BgdaTalking.Find(level, "Patron", forProp: false);
        Assert.That(propAsCharacter.Kind, Is.EqualTo(BgdaTalkTargetKind.Prop));
        Assert.That(propAsCharacter.Advice, Does.Contain("can't talk to by itself").And.Contain("Talking prop"));

        var character = BgdaTalking.Find(level, "Lortimer", forProp: false);
        Assert.That(character.Kind, Is.EqualTo(BgdaTalkTargetKind.Character));
        Assert.That(character.Advice, Is.Empty);
        Assert.That(BgdaTalking.Find(level, "Lortimer", forProp: true).Advice, Does.Contain("Talking character"));

        // ... and the class name typed where the callName goes.
        var className = BgdaTalking.Find(level, "UserParamProp", forProp: false);
        Assert.That(className.Kind, Is.EqualTo(BgdaTalkTargetKind.ClassName));
        Assert.That(className.Advice, Does.Contain("UserParamProp is a class"));
        Assert.That(BgdaTalking.Find(level, "Kobold", forProp: true).Kind, Is.EqualTo(BgdaTalkTargetKind.ClassName));

        var capitals = BgdaTalking.Find(level, "patron", forProp: true);
        Assert.That(capitals.Kind, Is.EqualTo(BgdaTalkTargetKind.OtherCapitals));
        Assert.That(capitals.Object, Is.SameAs(level[0]));
        Assert.That(capitals.Advice, Does.Contain("callName=Patron").And.Contain("exactly"));

        Assert.That(BgdaTalking.Find(level, "Nobody", forProp: true).Kind, Is.EqualTo(BgdaTalkTargetKind.Missing));
        Assert.That(BgdaTalking.Find(null, "Patron", forProp: true).Kind, Is.EqualTo(BgdaTalkTargetKind.Unknown));
    }

    [Test]
    public void TheTalkingPropTemplate_WritesBothFunctions()
    {
        var template = ScriptTemplates.TalkingProp;
        Assert.That(ScriptTemplates.All, Does.Contain(template));
        var values = template.Defaults();
        Assert.That(template.Check(values), Is.Null);

        var code = template.Generate(values);
        Assert.That(code, Does.Contain("int patron_talk() {"));
        Assert.That(code, Does.Contain("callScript(\"patron_script\", 1);"));
        Assert.That(code, Does.Contain("int patron_script() {"));
        Assert.That(code, Does.Contain("setTalkTarget(\"Patron\", 1200, 75, 52, 0, 0);"));
        Assert.That(code, Does.Contain("startDialog(\"Patron\", \"patron.dbin\", 0);"));

        var result = ScriptCompiler.Compile(ScriptImage.CreateEmpty(), code);
        Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
        Assert.That(result.AddedFunctions, Is.EquivalentTo(new[] { "patron_talk", "patron_script" }));

        values["talk"] = "patron_script";
        Assert.That(template.Check(values), Does.Contain("Talk function"));
    }

    [Test]
    public void TheTalkingCharacterTemplate_IsUnchanged()
    {
        // The talk script is shared with Talking prop now; the character's code is what it was.
        var code = ScriptTemplates.TalkingNpc.Generate(ScriptTemplates.TalkingNpc.Defaults());
        Assert.That(code, Is.EqualTo(
            "// Talking character: give Lortimer dialogScript=lortimer_script (and callName=Lortimer,\n" +
            "// dialogName=Lortimer) in the Level view. While the talk lasts the game calls this every frame;\n" +
            "// getScriptState() is what it returned the frame before (-1 at first), and -1 ends the talk.\n" +
            "int lortimer_script() {\n" +
            "    switch (getScriptState()) {\n" +
            "        case -1:                                // face the character\n" +
            "            loadMonsterSlot(0, \"Lortimer\", 1);\n" +
            "            setTalkTarget(\"Lortimer\", 1200, 75, 52, 0, 0);\n" +
            "            return 0;\n" +
            "        case 0:                                 // turn the camera to them\n" +
            "            if (checkNewState()) acquireCamera();\n" +
            "            if (moveTalkTarget(45, 0, 0)) return 1;\n" +
            "            return 0;\n" +
            "        case 1:                                 // talk\n" +
            "            if (checkNewState()) {\n" +
            "                startDialog(\"Lortimer\", \"lortimer.dbin\", 0);\n" +
            "            }\n" +
            "            if (dialogRunning()) return 1;\n" +
            "            return 2;\n" +
            "        case 2:                                 // turn back and finish\n" +
            "            if (moveTalkTarget(-45, 0, 0)) {\n" +
            "                releaseCamera();\n" +
            "                return -1;\n" +
            "            }\n" +
            "            return 2;\n" +
            "    }\n" +
            "    return -1;\n" +
            "}\n\n"));
    }

    [Test]
    public void TheTalkingPropTemplate_AddsItsTrigger_Once()
    {
        var template = ScriptTemplates.TalkingProp;
        var values = template.Defaults();
        var level = Level();

        var edit = template.LevelEdit(values, new ScriptTemplateContext { Objects = level });
        Assert.That(edit.Notes, Is.Empty);
        Assert.That(edit.ObjectsToAdd, Has.Count.EqualTo(1));
        var trigger = edit.ObjectsToAdd[0];
        Assert.That(trigger.Name, Is.EqualTo("PushTrigger"));
        Assert.That(trigger.Properties, Is.EqualTo(new[] { "message=TalkTo", "action=patron_talk" }));
        Assert.That(trigger.Floats[1], Is.EqualTo(284.6f).Within(0.01f));

        // Added again: the level has its trigger already.
        level.Add(trigger);
        edit = template.LevelEdit(values, new ScriptTemplateContext { Objects = level });
        Assert.That(edit.ObjectsToAdd, Is.Empty);
        Assert.That(edit.Notes.Single(), Does.Contain("already"));
    }

    [Test]
    public void TheTalkingPropTemplate_SaysWhyItAddsNothing()
    {
        var template = ScriptTemplates.TalkingProp;
        var values = template.Defaults();

        values["npc"] = "UserParamProp";
        var edit = template.LevelEdit(values, new ScriptTemplateContext { Objects = Level() });
        Assert.That(edit.ObjectsToAdd, Is.Empty);
        Assert.That(edit.Notes.Single(), Does.Contain("is a class").And.Contain("message=TalkTo action=patron_talk"));

        values["npc"] = "Lortimer";
        edit = template.LevelEdit(values, new ScriptTemplateContext { Objects = Level() });
        Assert.That(edit.ObjectsToAdd, Is.Empty);
        Assert.That(edit.Notes.Single(), Does.Contain("Talking character"));

        values["npc"] = "Patron";
        edit = template.LevelEdit(values, new ScriptTemplateContext());
        Assert.That(edit.ObjectsToAdd, Is.Empty);
        Assert.That(edit.Notes.Single(),
            Is.EqualTo("In the Level view, add a PushTrigger in front of Patron with message=TalkTo action=patron_talk."));

        // The Talking character template points a prop at the Talking prop template.
        var npc = ScriptTemplates.TalkingNpc;
        var npcValues = npc.Defaults();
        npcValues["npc"] = "Patron";
        Assert.That(npc.LevelEdit(npcValues, new ScriptTemplateContext { Objects = Level() }).Notes.Single(),
            Does.Contain("Talking prop"));
        npcValues["npc"] = "Lortimer";
        Assert.That(npc.LevelEdit(npcValues, new ScriptTemplateContext { Objects = Level() }), Is.SameAs(ScriptTemplateLevelEdit.None));
        Assert.That(ScriptTemplates.Reward.LevelEdit(ScriptTemplates.Reward.Defaults()), Is.SameAs(ScriptTemplateLevelEdit.None));
    }

    // ── with the stock Tavern (skipped without Test_files/TAVERN.GOB) ──

    private static LmpFile Tavern()
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), "TAVERN.GOB");
        if (!File.Exists(path)) Assert.Ignore("Test_files/TAVERN.GOB was not found.");
        var gob = new GobFile(EngineVersion.DarkAlliance, path);
        return gob.Directory.Values.First(l =>
        {
            l.ReadDirectory();
            return l.Directory.ContainsKey("objects.ob");
        });
    }

    [Test]
    public void TheTriggerIsAddedToTheArchivesObjects()
    {
        var lmp = Tavern();
        var before = BgdaLevelObjects.Read(lmp)!;
        var flags = BitConverter.ToInt16(lmp.GetEntryBytes(BgdaLevelObjects.EntryName)!, 2);
        var lortimer = before.Single(o => o.GetProperty("callName") == "Lortimer");

        Assert.That(BgdaLevelObjects.Append(lmp, new[] { BgdaTalking.TriggerFor(lortimer, "TalkTo", "lort_talk") }), Is.True);

        Assert.That(lmp.PendingEdits.ContainsKey(BgdaLevelObjects.EntryName), Is.True);
        var after = BgdaLevelObjects.Read(lmp)!;
        Assert.That(after, Has.Count.EqualTo(before.Count + 1));
        Assert.That(BitConverter.ToInt16(lmp.GetEntryBytes(BgdaLevelObjects.EntryName)!, 2), Is.EqualTo(flags));
        for (var i = 0; i < before.Count; i++)
        {
            Assert.That(after[i].Name, Is.EqualTo(before[i].Name), $"object {i}");
            Assert.That(after[i].Properties, Is.EqualTo(before[i].Properties), $"object {i}");
            Assert.That(after[i].Floats, Is.EqualTo(before[i].Floats), $"object {i}");
            Assert.That(after[i].I6, Is.EqualTo(before[i].I6), $"object {i}");
        }

        var added = after[^1];
        Assert.That(added.Name, Is.EqualTo("PushTrigger"));
        Assert.That(added.Properties, Is.EqualTo(new[] { "message=TalkTo", "action=lort_talk" }));
        // 25 units in front of Lortimer, who faces -16384 (down y), as his own PokeReflector is.
        Assert.That(added.Floats[0], Is.EqualTo(lortimer.Floats[0]).Within(0.01f));
        Assert.That(added.Floats[1], Is.EqualTo(lortimer.Floats[1] - 25).Within(0.01f));
        var reflector = before.Single(o => o.Name == "PokeReflector" && o.GetProperty("target") == "Lortimer");
        Assert.That(reflector.Floats[1], Is.LessThan(lortimer.Floats[1]), "the stock Tavern's front of Lortimer is down y");
    }

    [Test]
    public void TheTalkingPropTemplate_CompilesIntoTheTavernsScript()
    {
        var lmp = Tavern();
        var script = lmp.GetEntryBytes("script.scr")!;
        var result = ScriptBuild.Build(script, ScriptTemplates.TalkingProp.Generate(ScriptTemplates.TalkingProp.Defaults()), null);
        Assert.That(result.Succeeded, Is.True, result.Problem + string.Join("\n", result.Diagnostics));
        Assert.That(result.Compilation!.AddedImports, Does.Contain("callScript"));
    }
}
