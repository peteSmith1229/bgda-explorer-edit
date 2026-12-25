using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Prompts that are too long for their line (<see cref="HudFont"/>, <see cref="BgdaPrompts"/>) and deathScripts that run too often or never
/// (<see cref="BgdaDeathScripts"/>): against the font in the stock executables, the messages of the game's own levels, and what Pete saw in the docks
/// quest's first version on 24 December 2026; and what the level check, the object editor and Connect Levels say of them.
/// </summary>
[TestFixture]
public class BgdaPromptsTests
{
    private static string? TestFile(string name)
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), name);
        return File.Exists(path) ? path : null;
    }

    // ─────────────────────────────── the font ───────────────────────────────

    [TestCase("SLES_506.72", "34874fe1aaed80fe52ad3911a7f304aa", 0x00245A54, 0x0023B454)]
    [TestCase("SLUS_200.35", "73da8b3558048b919041053f2ac3c565", 0x00244A34, 0x0023A434)]
    public void TheFontIsTheOneInTheGame(string name, string md5, int glyphs, int pairs)
    {
        if (TestFile(name) is not { } path) { Assert.Ignore($"Test_files/{name} was not found."); return; }
        var file = File.ReadAllBytes(path);
        if (Convert.ToHexString(MD5.HashData(file)).ToLowerInvariant() != md5) { Assert.Ignore($"Test_files/{name} isn't the stock executable."); return; }
        short At(int va) => BitConverter.ToInt16(file, va - 0xFF000);
        var font = Enumerable.Range(0, 141).Select(i => (Character: (char)At(glyphs + 16 * i), Width: At(glyphs + 16 * i + 12), Pairs: At(glyphs + 16 * i + 14))).ToList();
        foreach (var (c, width, _) in font) Assert.That(HudFont.Width(c.ToString()), Is.EqualTo(width), $"U+{(int)c:X4}");
        Assert.That(HudFont.Width("\u4E2D"), Is.EqualTo(HudFont.Width(" ")), "one the font hasn't got");

        // every two characters: the pairs' own distances, and none for the others
        for (var second = 0; second < font.Count; second++)
        {
            var by = new Dictionary<int, short>();
            for (var p = font[second].Pairs; p >= 0 && At(pairs + 6 * p + 2) == second; p++) by.TryAdd((ushort)At(pairs + 6 * p), At(pairs + 6 * p + 4));
            for (var first = 0; first < font.Count; first++)
            {
                var expected = font[first].Width + font[second].Width + (by.TryGetValue(first, out var b) ? b : 0);
                if (HudFont.Width($"{font[first].Character}{font[second].Character}") != expected)
                    Assert.Fail($"\"{font[first].Character}{font[second].Character}\" is {HudFont.Width($"{font[first].Character}{font[second].Character}")} wide, in the game {expected}");
            }
        }
    }

    [Test]
    public void ALongPromptIsCutAsTheGameCutsIt()
    {
        // fontwidth.py's figures (docks-quest-2)
        Assert.That(HudFont.Width("The city watch has locked the South Gate."), Is.EqualTo(386));
        Assert.That(HudFont.Shown("The city watch has locked the South Gate."), Is.EqualTo("The city watch has locked the South Gate."));
        Assert.That(HudFont.Width("The South Gate is locked. The city watch has closed the docks."), Is.EqualTo(579));
        Assert.That(HudFont.Shown("The South Gate is locked. The city watch has closed the docks."), Is.EqualTo("The South Gate is locked. The city watch has closed the d..."));
        Assert.That(HudFont.Width("AWAY Tomatoes, two towers: Você œ€"), Is.EqualTo(346));
        var gauntlet = "Alle Feinde müssen vernichtet werden, bevor man das Gewölbe verlassen kann.";
        Assert.That((HudFont.Width(gauntlet), HudFont.Shown(gauntlet)), Is.EqualTo((701, "Alle Feinde müssen vernichtet werden, bevor man das Gewö...")));

        // a message= has the button before it, and with several heroes whose it is; a lockMessage= hasn't
        var spanish = new string?[] { null, null, null, null, "Entrar en el Camino occidental del Espinazo de la Víbora" };
        Assert.That(BgdaPrompts.TooLong(i => spanish[i], false, BgdaVersion.Eu), Is.Empty);
        var one = BgdaPrompts.TooLong(i => spanish[i], true, BgdaVersion.Eu, _ => "J%d").Single();
        Assert.That((one.LanguageName, one.Width, one.Shown), Is.EqualTo(("Spanish", 563, "Entrar en el Camino occidental del Espinazo de la Ví...")));
        Assert.That(BgdaPrompts.TooLong(i => spanish[i], true, BgdaVersion.Us), Is.Empty, "the US version doesn't cut it, and it fits the screen");
        var both = BgdaPrompts.TooLong(i => i is 0 or 2 ? gauntlet : null, false, BgdaVersion.Us);
        Assert.That(BgdaPrompts.Describe(both, false, BgdaVersion.Us), Is.EqualTo("too long for its line in English (701 of 640 pixels) and German (701 of 640 pixels): its ends are off the screen."));
    }

    // ─────────────────────────────── the game's own levels ───────────────────────────────

    private static (List<ObjectData> Objects, LevelText Text)? Level(string name)
    {
        if (TestFile(name + ".GOB") is not { } path || TestFile("GTEXT.LMP") is not { } gtext) return null;
        var gob = new GobFile(EngineVersion.DarkAlliance, path);
        var lmp = gob.Directory.Values.First(l =>
        {
            l.ReadDirectory();
            return l.Directory.ContainsKey("objects.ob");
        });
        var ob = lmp.Directory["objects.ob"];
        return (ObDecoder.Decode(lmp.FileData, ob.StartOffset, ob.Length), LevelText.Read(lmp, GameText.Read(File.ReadAllBytes(gtext)).Get));
    }

    private static List<BgdaLevelIssue> Check(IReadOnlyList<ObjectData> objects, Func<string, int, string?>? text, BgdaVersion version = BgdaVersion.Eu) =>
        BgdaLevelCheck.Run(new BgdaLevelCheckInput { Objects = objects, Text = text, Version = version, EntryNames = new[] { "x.scr" } })
            .Where(i => i.Topic == "Text" || i.Text.Contains("every frame") || i.Text.Contains("never runs")).ToList();

    [Test]
    public void TheGamesOwnEnglishPromptsAllFit()
    {
        var measured = 0;
        var long_ = new List<string>();
        foreach (var gob in Directory.GetFiles(BgdaWorldCollisionTests.TestFiles(), "*.GOB").OrderBy(f => f))
        {
            var name = Path.GetFileNameWithoutExtension(gob);
            if (name is "TEST" or "SHELLS1" or "OLD" || Level(name) is not { } level) continue;
            measured += level.Objects.Count(o => o.GetProperty("message") != null || o.GetProperty("lockMessage") != null);
            var issues = Check(level.Objects, level.Text.Get);
            Assert.That(issues.All(i => i.Kind == BgdaLevelIssueKind.Note), Is.True, name + ": " + string.Join("\n", issues.Select(i => i.Text)));
            long_.AddRange(issues.Select(i => $"{name} {i.Text}"));
        }

        if (measured < 200) Assert.Ignore("Few of the game's levels are in Test_files.");
        // the five that are too long are translations, which the game does cut
        Assert.That(long_.Count, Is.EqualTo(6), string.Join("\n", long_));
        Assert.That(long_.Single(l => l.StartsWith("GAUNTLET")), Does.EndWith("'s lockMessage= is the text \"gauntletLocked\", which is too long for its line in German (701 of 550 pixels): " +
                                                                              "the game shows “Alle Feinde müssen vernichtet werden, bevor man das Gewö...”."));
        Assert.That(long_.Single(l => l.Contains("CantEnterForest")), Does.Contain("in French (618 of 550 pixels), German (605 of 550 pixels), Italian (662 of 550 pixels) and Spanish (591 of 550 pixels)"));
        Assert.That(long_.Where(l => l.Contains("EnterSwamp1")).All(l => l.Contains("in Spanish (563 of 550 pixels), with the hero's number and the button before it: ")), Is.True);
    }

    // ─────────────────────────────── the level check ───────────────────────────────

    private static ObjectData Object(string name, params string[] properties) => new(name, 0, new[] { 10f, 20f, 0f }, properties.ToList());

    [Test]
    public void TheLevelCheckWarnsOfAPromptThatIsTooLong()
    {
        // docks-quest-1's gate, as it was cut off in the game
        var texts = new Dictionary<string, string>
        {
            ["SouthGateLocked"] = "The South Gate is locked. The city watch has closed the docks.", ["TownToDocks"] = "Go to the Shipping Docks", ["PlayerIndex"] = "P%d"
        };
        string? Text(string key, int language) => language == 0 ? texts.GetValueOrDefault(key) : null;
        var gate = Object("PushTrigger", "key=@quest02", "message=TownToDocks", "lockMessage=SouthGateLocked");
        var issue = Check(new[] { gate, gate }, Text).Single();
        Assert.That((issue.Kind, issue.X, issue.Y), Is.EqualTo((BgdaLevelIssueKind.Warning, (double?)10, (double?)20)), "once, for both");
        Assert.That(issue.Text, Is.EqualTo("PushTrigger at 10, 20's lockMessage= is the text \"SouthGateLocked\", which is too long for its line in English (579 of 550 pixels): " +
                                           "the game shows “The South Gate is locked. The city watch has closed the d...”."));
        Assert.That(Check(new[] { gate }, Text, BgdaVersion.Us), Is.Empty, "the US version shows all of it");
        texts["SouthGateLocked"] = "The city watch has locked the South Gate.";
        Assert.That(Check(new[] { gate }, Text), Is.Empty);
        Assert.That(Check(new[] { gate }, null), Is.Empty, "without the text nothing is measured");
    }

    [Test]
    public void TheLevelCheckKnowsWhenADeathScriptRuns()
    {
        var thief = Object("Thief", "deathScript=dockDeath");
        var issue = Check(new[] { thief, thief, thief }, null).Single();
        Assert.That(issue.Kind, Is.EqualTo(BgdaLevelIssueKind.Warning));
        Assert.That(issue.Text, Does.StartWith("3 thieves have deathScript=dockDeath. A thief runs his deathScript on every frame of his fall, over a hundred times,").And.Contain("\"dockDeath\" can't count them"));
        // docks-quest-2's: each his own
        var own = Enumerable.Range(0, 5).Select(i => Object("Thief", $"deathScript=dead{i:00}")).ToList();
        issue = Check(own, null).Single();
        Assert.That((issue.Kind, issue.Text), Is.EqualTo((BgdaLevelIssueKind.Note, "5 thieves have a deathScript of their own (dead00, dead01, dead02...). A thief runs his deathScript on every frame of his fall, over a hundred " +
                                                                                  "times, so each must do its work the first time only.")));
        Assert.That(Check(new[] { own[0] }, null).Single().Text, Does.StartWith("One thief has deathScript=dead00."));
        // a flag set over and over is still set
        Assert.That(Check(new[] { Object("Thief", "deathScript=#mine1Clear"), Object("Thief", "deathScript=#mine1Clear:!#theWickIsLit") }, null), Is.Empty);
        // the others run theirs once, or never
        Assert.That(Check(new[] { Object("BugBear", "deathScript=x"), Object("BugBear", "deathScript=x") }, null), Is.Empty);
        Assert.That(Check(new[] { Object("Lizardman", "deathScript=#mine1Clear") }, null).Single().Text, Is.EqualTo("Lizardman at 10, 20 has deathScript=#mine1Clear, but the game never runs the " +
                                                                                                                   "deathScript of a Lizardman. Count it with the Kill counter template instead."));
    }

    // ─────────────────────────────── the object editor and Connect Levels ───────────────────────────────

    [Test]
    public void TheObjectEditorShowsThePromptAndItsWidth()
    {
        var file = new UniTextFile(new List<(string, string)> { ("Gate", "South Gate"), ("Locked", "The South Gate is locked. The city watch has closed the docks.") });
        var text = LevelText.FromFiles(new[] { ("town.uni", file.ToArray()) }, "town");
        ItemPropNote? Note(string className, params string[] properties) => LevelObjectNotes.AddTo(null, className, properties, BgdaVersion.Eu, () => text);
        Assert.That(Note("PushTrigger", "message=Gate"), Is.EqualTo(new ItemPropNote("message= shows “South Gate”, 96 of 550 pixels wide without the button.", null)));
        var locked = Note("PushTrigger", "message=Gate", "lockMessage=Locked")!;
        Assert.That(locked.Note, Does.EndWith("lockMessage= shows “The South Gate is locked. The city watch has closed the docks.”, 579 of 550 pixels wide."));
        Assert.That(locked.Problem, Is.EqualTo("lockMessage= is too long for its line in English (579 of 550 pixels): the game shows “The South Gate is locked. The city watch has closed the d...”."));
        Assert.That(Note("PushTrigger", "message=NoSuchTextAnywhere")!.Problem, Is.EqualTo("message= names the text “NoSuchTextAnywhere”, which isn't in this level's text or in GTEXT, so the game shows NF:NoSuchTextAnywhe."));
        Assert.That(Note("PushTrigger", "icon=north"), Is.Null);
        Assert.That(Note("Player1", "message=Gate"), Is.Null, "an arrival point's isn't shown");
        Assert.That(LevelObjectNotes.AddTo(null, "PushTrigger", new[] { "message=Gate" }, BgdaVersion.Eu, null), Is.Null, "no text at hand");

        // a deathScript
        Assert.That(Note("Thief", "deathScript=dead00")!.Problem, Does.StartWith("What it runs must do its work the first time only"));
        Assert.That(Note("Thief", "deathScript=#mine1Clear"), Is.EqualTo(new ItemPropNote("A Thief's deathScript runs on every frame of his fall, over a hundred times (every other monster's runs once). " +
                                                                                         "Setting or clearing a flag that way does no harm.", null)));
        Assert.That(Note("BugBear", "deathScript=x"), Is.EqualTo(new ItemPropNote("deathScript runs once, as it begins to die. If the level's state is kept, it runs again whenever the heroes come back to " +
                                                                                 "the level with the body in it.", null)));
        Assert.That(Note("Bulette", "deathScript=x")!.Problem, Does.StartWith("It does nothing here."));
        Assert.That(Note("Barrel", "deathScript=x"), Is.Null);

        // after the note an object has already
        var own = LevelObjectNotes.AddTo(new ItemPropNote("A Champion.", "Its power is wrong."), "Thief", new[] { "champion=9", "deathScript=dead00" }, BgdaVersion.Eu, null)!;
        Assert.That((own.Note.StartsWith("A Champion. A Thief's deathScript"), own.Problem!.StartsWith("Its power is wrong. What it runs")), Is.EqualTo((true, true)));
    }

    [Test]
    public void ConnectLevelsMeasuresThePrompt()
    {
        var door = new AreaBuilderDoor();
        var said = new List<string?>();
        door.PropertyChanged += (_, e) => said.Add(e.PropertyName);
        door.English = "Go upstairs";
        Assert.That((door.PromptProblem, said.Contains(nameof(AreaBuilderDoor.PromptProblem))), Is.EqualTo(((string?)null, true)));
        door.English = "Go up the narrow wooden stairs behind the bar to the rooms on the upper floor";
        Assert.That(door.PromptProblem, Does.StartWith("This prompt is too long for its line in English (").And.Contain("with the hero's number and the button before it: the game shows “Go up the narrow"));
        door.English = "Go upstairs";
        door.German = "Alle Feinde müssen vernichtet werden, bevor man das Gewölbe verlassen kann.";
        Assert.That(door.PromptProblem, Does.StartWith("This prompt is too long for its line in German ("));
    }
}
