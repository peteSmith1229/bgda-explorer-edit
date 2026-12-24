using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Scripting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The script language: what it compiles to, the errors it reports, building into a level's script and taking the
/// build out again, and the quest templates. Behaviour in the game's own interpreter was checked by emulation
/// (4,334 expressions and statements, the 28 shipped scripts' functions with a build added, every template).
/// </summary>
[TestFixture]
public class ScriptCompilerTests
{
    private static int[] Words(byte[] code) =>
        Enumerable.Range(0, code.Length / 4).Select(i => BitConverter.ToInt32(code, 4 * i)).ToArray();

    private static ScriptImage Compile(string source)
    {
        var result = ScriptCompiler.Compile(ScriptImage.CreateEmpty(), source, new ScriptCompileOptions { LineNumbers = false });
        Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
        return result.Image!;
    }

    private static List<ScriptDiagnostic> Errors(string source) =>
        ScriptCompiler.Check(source).Where(d => !d.IsWarning).ToList();

    [Test]
    public void AFunctionIsTheGameCompilersShape()
    {
        var image = Compile("int f() { return 5; }");
        // enter; lda 5; ret
        Assert.That(Words(image.Code), Is.EqualTo(new[] { 0x2E, 0x0B, 5, 0x30 }));
        Assert.That(image.Functions.Single(), Is.EqualTo(new ScriptSymbol("f", 0)));
    }

    [Test]
    public void EngineCallsPushTheirArgumentsLastFirst()
    {
        var image = Compile("void f() { setv(\"mine3Clear\", 7); }");
        var words = Words(image.Code);
        // enter; push 7; push "mine3Clear"; push 8; ext setv; pop 12; lda0; ret
        Assert.That(words, Is.EqualTo(new[] { 0x2E, 0x27, 7, 0x27, 0, 0x27, 8, 0x7B, 0, 0x2C, 12, 0x59, 0x30 }));
        Assert.That(image.Externals, Is.EqualTo(new[] { "setv" }));
        Assert.That(image.TextAt(0), Is.EqualTo("mine3Clear"));
    }

    [Test]
    public void LocalsLiveInTheFrameAndEveryReturnFreesThem()
    {
        var image = Compile("int f(int a) { int x = a; int y; return x + y; }");
        var words = Words(image.Code);
        // enter; pop -8 (two locals); ... ; pop 8; ret
        Assert.That(words[..3], Is.EqualTo(new[] { 0x2E, 0x2C, -8 }));
        Assert.That(words[^3..], Is.EqualTo(new[] { 0x2C, 8, 0x30 }));
        // the parameter is read at frame +12, the locals stored at -4 and cleared at -8
        Assert.That(words[3..9], Is.EqualTo(new[] { 0x03, 12, 0x11, -4, 0x5C, -8 }));
    }

    [Test]
    public void TextIsStoredOnceWordReversed()
    {
        var image = Compile("void f() { print(\"abcde\"); print(\"abcde\"); }");
        Assert.That(image.Data.Length, Is.EqualTo(8));
        Assert.That(image.Data, Is.EqualTo(new byte[] { (byte)'d', (byte)'c', (byte)'b', (byte)'a', 0, 0, 0, (byte)'e' }));
    }

    [Test]
    public void GlobalsStartWithTheirValues()
    {
        var image = Compile("int a = 0x1234; int b; const int C = 3; int f() { return a + b + C; }");
        Assert.That(BitConverter.ToInt32(image.Data, 0), Is.EqualTo(0x1234));
        Assert.That(BitConverter.ToInt32(image.Data, 4), Is.EqualTo(0));
        Assert.That(image.Data.Length, Is.EqualTo(8));
    }

    [Test]
    public void SwitchUsesTheGamesJumpTable()
    {
        var image = Compile("int f(int x) { switch (x) { case 2: return 20; case -1: return 10; } return 0; }");
        var words = Words(image.Code);
        var table = Array.IndexOf(words, 0x82);
        Assert.That(table, Is.GreaterThan(0));
        // count, default, then the cases sorted by value
        Assert.That(words[table + 1], Is.EqualTo(2));
        Assert.That(words[table + 3], Is.EqualTo(-1));
        Assert.That(words[table + 5], Is.EqualTo(2));
        Assert.That(words[Array.IndexOf(words, 0x81) + 1], Is.EqualTo(4 * table));
    }

    [TestCase("+", 7, -2, 5)]
    [TestCase("/", -7, 2, -4)]
    [TestCase("%", -7, 2, 1)]
    [TestCase("/", 7, -2, -4)]
    [TestCase("%", 7, -2, -1)]
    [TestCase(">>", -8, 1, -4)]
    [TestCase("<<", 1, 33, 2)]
    [TestCase("/", int.MinValue, 7, 306783377)]
    [TestCase("/", int.MinValue, -1, int.MinValue)]
    public void ConstantsAreWorkedOutAsTheGameDoes(string op, int left, int right, int expected)
    {
        Assert.That(ScriptCompiler.Calculate(op, left, right), Is.EqualTo(expected));
    }

    [TestCase("int f() { return x; }", "no variable or constant called x")]
    [TestCase("int f() { setv(1, 2); return 0; }", "put it in quotes")]
    [TestCase("int f() { givePlayerExp(\"a\"); return 0; }", "is a number, not text")]
    [TestCase("int f() { getv(); return 0; }", "takes 1 argument")]
    [TestCase("int f() { return 1 / 0; }", "divides by zero")]
    [TestCase("void f() { return 1; }", "returns no value")]
    [TestCase("int setv() { return 0; }", "engine function")]
    [TestCase("int averyveryverylongname() { return 0; }", "too long")]
    [TestCase("int f() { loadSlotMulti(50, \"x\"); return 0; }", "50 monster slots")]
    [TestCase("int f() { Getv(\"a\"); return 0; }", "did you mean getv")]
    [TestCase("int f() { return 1 }", "Expected ';'")]
    [TestCase("replace int nothere() { return 0; }", "no function called nothere to replace")]
    [TestCase("int f() { return original(); }", "belongs inside a 'replace' function")]
    public void MistakesAreExplained(string source, string message)
    {
        var errors = Errors(source);
        Assert.That(errors.Any(e => e.Message.Contains(message, StringComparison.OrdinalIgnoreCase)), Is.True,
            string.Join(" | ", errors));
    }

    [Test]
    public void ErrorsSayWhereTheyAre()
    {
        var error = Errors("int f() {\n    return y;\n}").Single();
        Assert.That(error.Line, Is.EqualTo(2));
        Assert.That(error.Column, Is.EqualTo(12));
    }

    [Test]
    public void UnknownFlagsAndMissingFilesAreFound()
    {
        Assert.That(ScriptCompiler.Check("int f() { return getv(\"noSuchFlag\"); }")
            .Any(d => d.IsWarning && d.Message.Contains("story flags")), Is.True);
        var result = ScriptCompiler.Compile(ScriptImage.CreateEmpty(),
            "void f() { startDialog(\"A\", \"none.dbin\", 0); addQuest(\"T\", \"B\"); }",
            new ScriptCompileOptions { FileExists = _ => false, TextExists = key => key == "T" });
        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Diagnostics.Any(d => !d.IsWarning && d.Message.Contains("none.dbin")), Is.True);
        Assert.That(result.Diagnostics.Any(d => d.IsWarning && d.Message.Contains("NF:B")), Is.True);
    }

    [Test]
    public void ABuildOfAnEmptyScriptComesOutAsAnEmptyFile()
    {
        var build = ScriptBuild.Build(Array.Empty<byte>(), "int start() { return -1; }", null);
        Assert.That(build.Succeeded, Is.True);
        var source = ScriptSource.Read(build.SourceEntry)!;
        Assert.That(source.Text, Is.EqualTo("int start() { return -1; }"));
        Assert.That(source.BaseEmpty, Is.True);
        Assert.That(ScriptImage.Read(build.Script!).AddressOf("start"), Is.EqualTo(0));
        Assert.That(ScriptBuild.Remove(build.Script!, source, out var problem), Is.Empty);
        Assert.That(problem, Is.Null);
    }

    /// <summary>A build of <paramref name="source"/> on an empty script, read by the disassembler and by the Script view's reader.</summary>
    private static (string Disassembly, EditableScript Script) ReadBack(string source)
    {
        var build = ScriptBuild.Build(Array.Empty<byte>(), source, null);
        Assert.That(build.Succeeded, Is.True, string.Join(" | ", build.Diagnostics));
        return (ScrDecoder.Decode(build.Script!, 0, build.Script!.Length).Disassemble(), EditableScript.Load(build.Script!));
    }

    [Test]
    public void TextAfterAVariableThatStartsAtMinusOneIsFound()
    {
        // us-levels-1's Tavern (24 December 2026): nothing ends the -1, so the text after it was taken for part of it, and the script didn't open.
        var (disassembly, script) = ReadBack("int seconds = -1; int go() { callScript(\"timer_task\", 1); givePlayerGold(4); return 0; } " +
                                             "int timer_task() { sound(\"globsnd.lmp\", \"levelup.vag\"); return seconds; }");
        Assert.That(disassembly, Does.Contain("callScript timer_task, 1"));
        var call = script.Calls.Single(c => c.Name == "callScript");
        Assert.That(call.Note, Is.Null);
        Assert.That(call.Arguments[0].Text, Is.EqualTo("timer_task"));

        // It can be changed, in its own room or in new room, and the variable before it stays -1.
        Assert.That(script.InPlaceLength(call.Arguments[0]), Is.EqualTo(11));
        foreach (var text in new[] { "other_task", "a", "a_task_with_a_longer_name", "timer_task" })
        {
            script.SetText(script.Calls.Single(c => c.Name == "callScript").Arguments[0], text);
            var saved = script.ToArray();
            var again = EditableScript.Load(saved);
            Assert.That(again.Calls.Single(c => c.Name == "callScript").Arguments[0].Text, Is.EqualTo(text));
            Assert.That(again.Calls.Single(c => c.Name == "sound").Arguments.Select(a => a.Text), Is.EqualTo(new[] { "globsnd.lmp", "levelup.vag" }));
            var image = ScriptImage.Read(saved);
            Assert.That(BitConverter.ToInt32(image.Data.ToArray(), 0), Is.EqualTo(-1), text);
            Assert.That(ScrDecoder.Decode(saved, 0, saved.Length).Disassemble(), Does.Contain($"callScript {text}, 1"));
        }
    }

    [TestCase("int f() { addQuest(\"a{0}\", \"{b\"); return 0; }", "addQuest {b, a{0}")]
    [TestCase("int f(int x) { setv(\"quest\", x); return 0; }", "setv quest = ")]
    [TestCase("int a = 0x01020304; int b = -2; int f() { return getv(\"flag\"); }", "getv flag")]
    [TestCase("int f(int x) { return getv(x); }", "getv ")]
    public void TheDisassemblerReadsAnyBuild(string source, string line) =>
        Assert.That(ReadBack(source).Disassembly, Does.Contain(line));

    [Test]
    public void EveryTemplateCanBeReadBack()
    {
        foreach (var template in ScriptTemplates.All)
        {
            var source = "int before = -1;\n" + template.Generate(template.Defaults());
            var (disassembly, script) = ReadBack(source);
            Assert.That(disassembly, Is.Not.Empty, template.Title);
            Assert.That(script.Calls.Where(c => c.Note?.Contains("point at text") == true), Is.Empty, template.Title);
        }
    }

    [Test]
    public void SourceEntriesAreNamedForTheGameToDrop()
    {
        Assert.That(ScriptSource.EntryNameFor("script.scr"), Is.EqualTo("ntsc_script.bgs"));
        Assert.That(ScriptSource.IsSourceEntry("ntsc_script.bgs"), Is.True);
        Assert.That(ScriptSource.IsSourceEntry("ntsc_back.tex"), Is.False);
    }

    [Test]
    public void EveryTemplateCompilesWithItsDefaults()
    {
        foreach (var template in ScriptTemplates.All)
        {
            var values = template.Defaults();
            Assert.That(template.Check(values), Is.Null, template.Title);
            var result = ScriptCompiler.Compile(ScriptImage.CreateEmpty(), template.Generate(values));
            Assert.That(result.Succeeded, Is.True, template.Title + ": " + string.Join("\n", result.Diagnostics));
        }

        Assert.That(ScriptTemplates.Reward.Check(new Dictionary<string, string> { ["function"] = "9x", ["flag"] = "mine2Clear" }),
            Does.Contain("Function"));
    }

    [Test]
    public void EveryNativeIsCatalogued()
    {
        Assert.That(ScriptFunctions.All.Count, Is.EqualTo(83));
        Assert.That(ScriptFunctions.All.Select(n => n.Name).Distinct().Count(), Is.EqualTo(83));
        Assert.That(ScriptFunctions.Find("startDialog")!.Signature, Is.EqualTo("startDialog(speaker, dialog_file, entry)"));
        Assert.That(ScriptFunctions.ParametersOf("setParticle"), Is.Null);
    }

    // ── with the Tavern's script (skipped without Test_files/TAVERN.GOB) ──

    private static byte[]? TavernScript()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "TAVERN.GOB"))) dir = dir.Parent;
        if (dir == null) return null;
        var lmp = new GobFile(EngineVersion.DarkAlliance, Path.Combine(dir.FullName, "Test_files", "TAVERN.GOB")).Directory["tavern.lmp"];
        lmp.ReadDirectory();
        var entry = lmp.Directory["script.scr"];
        return lmp.FileData.AsSpan(entry.StartOffset, entry.Length).ToArray();
    }

    [Test]
    public void TheTavernsScriptReadsAndWritesBackTheSame()
    {
        var stock = TavernScript();
        if (stock == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");
        Assert.That(ScriptImage.Read(stock!).ToArray(), Is.EqualTo(stock));
    }

    [Test]
    public void ABuildReplacesTheLastOneAndComesOutAgain()
    {
        var stock = TavernScript();
        if (stock == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");

        var first = ScriptBuild.Build(stock!, "int lortimerNews() { return getv(\"gotGariksMessage\"); }\n" +
                                              "replace int start() { return original(); }", null);
        Assert.That(first.Succeeded, Is.True, first.Problem + string.Join("\n", first.Diagnostics));
        var firstSource = ScriptSource.Read(first.SourceEntry)!;
        Assert.That(firstSource.ReplacedFunctions.Keys, Is.EqualTo(new[] { "start" }));

        var second = ScriptBuild.Build(first.Script!, "int other() { return 2; }", firstSource);
        Assert.That(second.Succeeded, Is.True);
        var image = ScriptImage.Read(second.Script!);
        Assert.That(image.AddressOf("lortimerNews"), Is.EqualTo(-1));
        Assert.That(image.AddressOf("start"), Is.EqualTo(ScriptImage.Read(stock!).AddressOf("start")));

        var removed = ScriptBuild.Remove(second.Script!, ScriptSource.Read(second.SourceEntry)!, out var problem);
        Assert.That(problem, Is.Null);
        Assert.That(removed, Is.EqualTo(stock));
    }

    [Test]
    public void AChangeAfterTheBuildIsNotLost()
    {
        var stock = TavernScript();
        if (stock == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");

        var build = ScriptBuild.Build(stock!, "int a() { return 1; }", null);
        var changed = ScriptImage.Read(build.Script!);
        changed.Data = changed.Data.Concat(ScriptImage.EncodeText("text added later")).ToArray();
        var source = ScriptSource.Read(build.SourceEntry)!;

        var refused = ScriptBuild.Build(changed.ToArray(), "int a() { return 2; }", source);
        Assert.That(refused.Succeeded, Is.False);
        Assert.That(refused.NeedsKeepingOldBuild, Is.True);

        var kept = ScriptBuild.Build(changed.ToArray(), "int a() { return 2; }", source, keepOldBuild: true);
        Assert.That(kept.Succeeded, Is.True);
        Assert.That(kept.UnusedBytes, Is.GreaterThan(0));
        Assert.That(ScriptImage.Read(kept.Script!).TextAt(changed.Data.Length - 20), Is.EqualTo("text added later"));
    }

    [Test]
    public void TheScriptViewLeavesCompiledCallsToTheCodeView()
    {
        var stock = TavernScript();
        if (stock == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");

        var build = ScriptBuild.Build(stock!, "void a() { givePlayerExp(10); }", null);
        var script = EditableScript.Load(build.Script!);
        var source = ScriptSource.Read(build.SourceEntry)!;
        script.Protect(source.BaseCode, source.BaseCode + source.BuildCode, "Written by the Code view.");
        var compiled = script.Calls.Single(c => c.Function == "a");
        Assert.That(compiled.Arguments.Single().IsEditable, Is.False);
        Assert.That(compiled.Note, Is.EqualTo("Written by the Code view."));
        Assert.That(script.Calls.Where(c => c.Function != "a").Any(c => c.IsKnown), Is.True);
    }
}
