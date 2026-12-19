using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Scripting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// More story flags (BgdaExecutable.MoreFlags.cs) on the stock PAL executable in Test_files (skipped when it is not present): the
/// patch as moreflags.py "flags1" writes it, its names, a file it doesn't know, every other patch WorldExplorer writes (the feats
/// patch leaves its stretches alone), the patch notes; and the story flags with the names an executable adds (no files needed).
/// What the patch does in the game is test_moreflags.py's (it runs the game's own set, get, save, load and clear with it) and
/// Pete's (Crypt 1, 19 December 2026).
/// </summary>
[TestFixture]
public class BgdaMoreFlagsTests
{
    private const int FileOffset = 0xFF000;

    /// <summary>The stock executable with quest01-quest20, as moreflags.py install writes it (more-flags-1's SLES_506.72_flags1).</summary>
    private const string StockWithDefaultsMd5 = "931195eab99b8441c3fe0ca9b854a77f";

    private string _stockPath = "";
    private byte[] _stockBytes = Array.Empty<byte>();
    private string _workDir = "";

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72")))
        {
            dir = dir.Parent;
        }

        if (dir == null) return; // the executable tests ignore themselves; the story flag tests don't need it
        _stockPath = Path.Combine(dir.FullName, "Test_files", "SLES_506.72");
        _stockBytes = File.ReadAllBytes(_stockPath);
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaMoreFlagsTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (_workDir.Length > 0 && Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private BgdaExecutable Stock()
    {
        if (_stockPath.Length == 0) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        return BgdaExecutable.Open(_stockPath);
    }

    private (BgdaExecutable Exe, byte[] Bytes) SaveAndReopen(BgdaExecutable exe, string name)
    {
        var path = Path.Combine(_workDir, name);
        exe.Save(path);
        return (BgdaExecutable.Open(path), File.ReadAllBytes(path));
    }

    private BgdaExecutable FromBytes(byte[] bytes, string name)
    {
        var path = Path.Combine(_workDir, name);
        File.WriteAllBytes(path, bytes);
        return BgdaExecutable.Open(path);
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private static List<int> Differences(byte[] a, byte[] b) =>
        Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).ToList();

    /// <summary>A file offset in one of the patch's hook words or stretches.</summary>
    private static bool InPatch(int offset)
    {
        var va = offset + FileOffset;
        return MoreFlagsPatch.Hooks.Any(h => h.Va <= va && va < h.Va + 4) ||
               MoreFlagsPatch.Stretches.Any(s => s.Start <= va && va < s.Start + s.Size);
    }

    private static readonly IReadOnlyList<string> Defaults = BgdaExecutable.MoreFlagsDefaultNames;

    // ═══════════════════════════════ the patch ═══════════════════════════════

    [Test]
    public void Stock_IsOff_AndItsTableIsTheStoryFlags()
    {
        var exe = Stock();
        Assert.That(exe.GetMoreFlagsState(out var detail), Is.EqualTo(MoreFlagsState.Off), detail);
        Assert.That(exe.GetMoreFlags(), Is.Empty);
        Assert.That(exe.MoreFlagsCantGoIn(), Is.Null);
        Assert.That(exe.GetStoryFlagNames(), Is.EqualTo(StoryFlags.All), "the file's table names the flags StoryFlags lists");
        Assert.That(Defaults, Is.EqualTo(Enumerable.Range(1, 20).Select(i => $"quest{i:00}")));
    }

    [Test]
    public void SaveRoom_AsMoreFlagsMdWorkedItOut()
    {
        Assert.That(BgdaExecutable.MoreFlagsSaveRoom(2, 0), Is.EqualTo(1652));
        Assert.That(BgdaExecutable.MoreFlagsSaveRoom(2, 20), Is.EqualTo(932), "moreflags.py save_room(2, 20)");
        Assert.That(BgdaExecutable.MoreFlagsSaveMost, Is.EqualTo(45));
        Assert.That(BgdaExecutable.MoreFlagsSaveRoom(2, 45), Is.EqualTo(32));
        Assert.That(BgdaExecutable.MoreFlagsSaveRoom(2, 46), Is.LessThan(0));
        Assert.That(BgdaExecutable.MoreFlagsSaveRoom(1, 45), Is.GreaterThan(BgdaExecutable.MoreFlagsSaveRoom(2, 45)));
        Assert.That(BgdaExecutable.MoreFlagsBytes, Is.EqualTo(1408));
        Assert.That(BgdaExecutable.MoreFlagsStretchCount, Is.EqualTo(8));
    }

    [Test]
    public void Defaults_AreMoreflagsPyBytes_AndReadBack()
    {
        var exe = Stock();
        exe.SetMoreFlags(Defaults);
        var (back, bytes) = SaveAndReopen(exe, "defaults");
        Assert.That(Md5(bytes), Is.EqualTo(StockWithDefaultsMd5));
        Assert.That(back.GetMoreFlagsState(out var detail), Is.EqualTo(MoreFlagsState.On), detail);
        Assert.That(detail, Does.Contain("20 new story flags"));
        Assert.That(back.GetMoreFlags(), Is.EqualTo(Defaults));
        Assert.That(Differences(bytes, _stockBytes).All(InPatch), Is.True, "only its hooks and stretches change");
        Assert.That(back.GetStoryFlagNames(), Is.EqualTo(StoryFlags.All), "the game's table is as it was");
        foreach (var (va, _, patched) in MoreFlagsPatch.Hooks)
            Assert.That(BitConverter.ToUInt32(bytes, va - FileOffset), Is.EqualTo(patched), $"hook 0x{va:X8}");
        // the 20 names in the first name stretch, each 8 bytes; the table points at them
        for (var i = 0; i < 20; i++)
        {
            var p = BitConverter.ToUInt32(bytes, MoreFlagsPatch.NewTable - FileOffset + 8 * i);
            Assert.That(p, Is.EqualTo((uint)(0x001E1328 + 8 * i)));
            Assert.That(BitConverter.ToUInt32(bytes, MoreFlagsPatch.NewTable - FileOffset + 8 * i + 4), Is.Zero);
        }

        Assert.That(BitConverter.ToUInt64(bytes, MoreFlagsPatch.NewTable - FileOffset + 160), Is.Zero, "the end mark");
    }

    [Test]
    public void Remove_GivesTheStockFileBack_AndNoNamesTakesItOut()
    {
        var exe = Stock();
        exe.SetMoreFlags(Defaults);
        exe.RemoveMoreFlags();
        Assert.That(exe.ToArray(), Is.EqualTo(_stockBytes));
        Assert.That(exe.GetMoreFlagsState(), Is.EqualTo(MoreFlagsState.Off));
        exe.RemoveMoreFlags(); // off: nothing
        Assert.That(exe.ToArray(), Is.EqualTo(_stockBytes));
        exe.SetMoreFlags(new[] { "a" });
        exe.SetMoreFlags(Array.Empty<string>());
        Assert.That(exe.ToArray(), Is.EqualTo(_stockBytes));
    }

    [Test]
    public void OtherNames_AreTakeOutThenPutIn()
    {
        var names = new[] { "crypt1FieldDown", "dwarfQuestTaken", "Quest_Stage", new string('z', 31) };
        var exe = Stock();
        exe.SetMoreFlags(Defaults);
        exe.SetMoreFlags(names);
        var direct = Stock();
        direct.SetMoreFlags(names);
        Assert.That(exe.ToArray(), Is.EqualTo(direct.ToArray()));
        Assert.That(exe.GetMoreFlags(), Is.EqualTo(names));
        exe.SetMoreFlags(names); // the same again: the same file
        Assert.That(exe.ToArray(), Is.EqualTo(direct.ToArray()));
    }

    [Test]
    public void LongNames_GoIntoMoreStretches()
    {
        var names = "abcdefghijklmnopqrst".Select(c => new string(c, 31)).ToList();
        var exe = Stock();
        exe.SetMoreFlags(names);
        Assert.That(exe.GetMoreFlags(), Is.EqualTo(names));
        var bytes = exe.ToArray();
        // 32 bytes each: five in each of the first four name stretches, none in the fifth
        var pointers = Enumerable.Range(0, 20).Select(i => BitConverter.ToUInt32(bytes, MoreFlagsPatch.NewTable - FileOffset + 8 * i)).ToList();
        Assert.That(pointers.Take(5).All(p => p >= 0x001E1328 && p < 0x001E1328 + 168), Is.True);
        Assert.That(pointers.Skip(15).All(p => p >= 0x002070A4 && p < 0x002070A4 + 180), Is.True);
        Assert.That(bytes.AsSpan(0x00211C24 - FileOffset, 172).ToArray(), Is.EqualTo(_stockBytes.AsSpan(0x00211C24 - FileOffset, 172).ToArray()));
        exe.RemoveMoreFlags();
        Assert.That(exe.ToArray(), Is.EqualTo(_stockBytes));
    }

    [TestCase("21 names", "")]
    [TestCase("karneDead", "the game's own flag")]
    [TestCase("KARNEDEAD", "in other capitals")]
    [TestCase("1abc", "isn't a name")]
    [TestCase("a b", "isn't a name")]
    [TestCase("a-b", "isn't a name")]
    [TestCase("", "isn't a name")]
    [TestCase("abc\n", "isn't a name")]
    [TestCase("café", "isn't a name")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "32 characters")]
    [TestCase("abc,abc", "twice")]
    [TestCase("abc,ABC", "in other capitals")]
    public void BadNames_AreRefused_AndTheFileIsUntouched(string names, string says)
    {
        var list = names == "21 names" ? Defaults.Append("quest21").ToList() : names.Split(',').ToList();
        foreach (var start in new[] { false, true })
        {
            var exe = Stock();
            if (start) exe.SetMoreFlags(Defaults);
            var before = exe.ToArray();
            var ex = Assert.Throws<ArgumentException>(() => exe.SetMoreFlags(list))!;
            Assert.That(ex.Message, Does.Contain(says));
            Assert.That(exe.MoreFlagsNamesProblem(list), Is.Not.Null);
            Assert.That(exe.ToArray(), Is.EqualTo(before));
        }
    }

    [Test]
    public void AFileItDoesntKnow_IsLeftAlone()
    {
        var withFlags = Stock();
        withFlags.SetMoreFlags(Defaults);
        var good = withFlags.ToArray();
        var cases = new List<(string Name, byte[] Bytes)>();
        void Case(string name, byte[] source, Action<byte[]> change)
        {
            var b = (byte[])source.Clone();
            change(b);
            cases.Add((name, b));
        }

        Case("a hook changed", _stockBytes, b => BitConverter.GetBytes(0x12345678u).CopyTo(b, MoreFlagsPatch.SetVa - FileOffset));
        Case("a byte inside the functions", _stockBytes, b => b[0x00189A00 - FileOffset] ^= 1);
        Case("the flag table changed", _stockBytes, b => BitConverter.GetBytes(0x003106A8u).CopyTo(b, MoreFlagsPatch.Table - FileOffset + 80));
        Case("half hooked", good, b => BitConverter.GetBytes(MoreFlagsPatch.Hooks[0].Game).CopyTo(b, MoreFlagsPatch.SetVa - FileOffset));
        Case("a name that isn't one", good, b => b[0x001E1328 - FileOffset] = (byte)'-');
        Case("names wiped", good, b => b.AsSpan(0x001E1328 - FileOffset, 168).Clear());
        Case("code changed", good, b => b[MoreFlagsPatch.CodeA - FileOffset + 8] ^= 1);
        Case("a value in the file's new table", good, b => b[MoreFlagsPatch.NewTable - FileOffset + 4] = 1);
        Case("an unused stretch taken", good, b => b[0x00211C24 - FileOffset] ^= 0xFF);
        Case("no end mark", good, b =>
        {
            for (var i = 0; i < 22; i++) BitConverter.GetBytes(0x001E1328u).CopyTo(b, MoreFlagsPatch.NewTable - FileOffset + 8 * i);
        });
        foreach (var (name, bytes) in cases)
        {
            var exe = FromBytes(bytes, "bad");
            Assert.That(exe.GetMoreFlagsState(out var detail), Is.EqualTo(MoreFlagsState.Unrecognized), name);
            Assert.That(detail, Does.StartWith("Not recognized: "), name);
            Assert.That(exe.GetMoreFlags(), Is.Empty, name);
            Assert.That(exe.MoreFlagsCantGoIn(), Is.Not.Null, name);
            Assert.Throws<InvalidOperationException>(() => exe.SetMoreFlags(Defaults), name);
            Assert.Throws<InvalidOperationException>(() => exe.RemoveMoreFlags(), name);
            Assert.That(exe.ToArray(), Is.EqualTo(bytes), name + ": untouched");
        }
    }

    [Test]
    public void ItsRoomTaken_OrStrcmpChanged_RefusesItWhenOff()
    {
        foreach (var (name, va) in new[] { ("a stretch", 0x00211C24 + 12), ("strcmp", MoreFlagsPatch.StrcmpVa + 4), ("strcpy", MoreFlagsPatch.StrcpyVa + 4) })
        {
            var b = (byte[])_stockBytes.Clone();
            if (_stockPath.Length == 0) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
            b[va - FileOffset] ^= 0xFF;
            var exe = FromBytes(b, "room");
            Assert.That(exe.GetMoreFlagsState(), Is.EqualTo(MoreFlagsState.Off), name);
            Assert.That(exe.MoreFlagsCantGoIn(), Is.Not.Null, name);
            Assert.Throws<InvalidOperationException>(() => exe.SetMoreFlags(new[] { "a" }), name);
            Assert.That(exe.ToArray(), Is.EqualTo(b), name + ": untouched");
        }
    }

    [Test]
    public void Tripwires_AreFreeRoom_AndTakingItOutLeavesTheGamesBytes()
    {
        var b = (byte[])Stock().ToArray().Clone();
        foreach (var (start, size, number) in MoreFlagsPatch.Stretches)
        {
            var word = MoreFlagsPatch.TripwireBase + (uint)number * MoreFlagsPatch.TripwireStep;
            for (var i = 0; i < size / 4; i++)
                BitConverter.GetBytes((size / 4 - 1 - i) % 2 == 1 ? word : 0u).CopyTo(b, start - FileOffset + 4 * i);
        }

        var exe = FromBytes(b, "trip");
        Assert.That(exe.MoreFlagsCantGoIn(), Is.Null);
        exe.SetMoreFlags(Defaults);
        Assert.That(exe.GetMoreFlagsState(), Is.EqualTo(MoreFlagsState.On));
        exe.RemoveMoreFlags();
        var after = exe.ToArray();
        foreach (var (start, size, _) in MoreFlagsPatch.Stretches)
        {
            var used = start is MoreFlagsPatch.CodeA or MoreFlagsPatch.CodeB or MoreFlagsPatch.NewTable or 0x001E1328;
            var expected = used ? _stockBytes : b;
            Assert.That(after.AsSpan(start - FileOffset, size).ToArray(), Is.EqualTo(expected.AsSpan(start - FileOffset, size).ToArray()),
                $"0x{start:X8}: " + (used ? "the game's bytes, as every patch leaves a stretch it used" : "left as it was"));
        }

        // a tripwire with another stretch's number isn't free room
        var wrong = (byte[])b.Clone();
        BitConverter.GetBytes(MoreFlagsPatch.TripwireBase + 95u * MoreFlagsPatch.TripwireStep).CopyTo(wrong, 0x00211C24 - FileOffset + 4);
        Assert.That(FromBytes(wrong, "trip2").MoreFlagsCantGoIn(), Is.Not.Null);
    }

    [Test]
    public void ItsStretches_AreWholeFreeStretchesOfTheFeatsPool()
    {
        foreach (var (start, size, _) in MoreFlagsPatch.Stretches)
        {
            Assert.That(FeatPatch.Pool.Any(p => p.Start == start && p.End == start + size), Is.True, $"0x{start:X8} is a whole pool stretch");
            Assert.That(MiniBeholderPatch.Stretches.Any(s => s.Start == start), Is.False);
            Assert.That(WisdomCharismaPatch.Stretches.Any(s => s.Start == start), Is.False);
            Assert.That(start, Is.Not.EqualTo(WhoMayUsePatch.Start));
        }

        Assert.That(MoreFlagsPatch.Stretches.Select(s => s.Start).Distinct().Count(), Is.EqualTo(8));
        Assert.That(MoreFlagsPatch.NameStretches.All(n => MoreFlagsPatch.Stretches.Any(s => s.Start == n.Start && s.Size == n.Size)), Is.True);
    }

    // ═══════════════════════════════ with the other patches ═══════════════════════════════

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    private static void AllTheOthers(BgdaExecutable exe)
    {
        exe.EnableThreePlayers();
        exe.SetHudLayout(HudLayout.Default);
        exe.SetCorrosive(CorrosiveSettings.Default);
        exe.SetGlowSettings(exe.GetGlowSettings());
        exe.SetItemPropFix(true);
        exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        exe.SetMiniBeholders(true);
        exe.SetFriendlyCats(true);
        exe.SetWisdomCharisma(true);
        exe.SetWhoMayUse(true);
        exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        exe.SetSpiders(true);
        exe.SetChampions(true);
        exe.SetWyrmlings(true);
        exe.SetShadows(true);
    }

    private static string States(BgdaExecutable exe) =>
        $"3P {exe.GetThreePlayerState()} feats {exe.GetBorrowedSpellsState()} ai {exe.GetEnemyAi()} mini {exe.GetMiniBeholdersState()} " +
        $"cats {exe.GetFriendlyCatsState(out _)} wich {exe.GetWisdomCharismaState(out _)} who {exe.GetWhoMayUseState(out _)} " +
        $"itemprop {exe.GetItemPropFixState()} corrosive {exe.GetCorrosiveState()} spiders {exe.GetSpidersState()} " +
        $"champions {exe.GetChampionsState()} shadows {exe.GetShadowsState()} wyrmlings {exe.GetWyrmlingsState()} " +
        $"rows {exe.GetLevelRowsState()} acts {exe.GetActListsState()}";

    [Test]
    public void EveryOtherPatchLeavesItAndItLeavesThem()
    {
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetMoreFlagsState(out var detail), Is.EqualTo(MoreFlagsState.Off), "no other patch touches its words: " + detail);
        Assert.That(others.MoreFlagsCantGoIn(), Is.Null, "no other patch writes in its stretches");
        var states = States(others);

        others.SetMoreFlags(Defaults);
        var (last, lastBytes) = SaveAndReopen(others, "others-flags");
        Assert.That(last.GetMoreFlags(), Is.EqualTo(Defaults));
        Assert.That(States(last), Is.EqualTo(states), "the others are as they were");
        Assert.That(Differences(lastBytes, othersBytes).All(InPatch), Is.True, "only its words and stretches differ");

        // the flags first, then the others: the same file
        var second = Stock();
        second.SetMoreFlags(Defaults);
        AllTheOthers(second);
        Assert.That(second.ToArray(), Is.EqualTo(lastBytes), "either order, one file");

        // out leaves the others' file
        last.RemoveMoreFlags();
        Assert.That(last.ToArray(), Is.EqualTo(othersBytes));
    }

    [Test]
    public void TheFeatsPatch_LeavesItsStretches_InAndOut()
    {
        // the feats taken out completely (which puts the game's code back in the whole pool, but the kept stretches)
        var exe = Stock();
        exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        exe.SetMoreFlags(Defaults);
        var withBoth = exe.ToArray();
        exe.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>(), 0);
        Assert.That(exe.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.Off));
        Assert.That(exe.GetMoreFlagsState(out var detail), Is.EqualTo(MoreFlagsState.On), detail);
        Assert.That(exe.GetMoreFlags(), Is.EqualTo(Defaults));
        var flagsOnly = Stock();
        flagsOnly.SetMoreFlags(Defaults);
        Assert.That(exe.ToArray(), Is.EqualTo(flagsOnly.ToArray()), "the feats out: the flags alone");

        // and put in again with the flags in (the pool counts as the game's but for the kept stretches)
        exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        Assert.That(exe.ToArray(), Is.EqualTo(withBoth));

        // three players off and on again and a model added keep it
        exe.EnableThreePlayers();
        exe.DisableThreePlayers();
        exe.EnableThreePlayers();
        exe.AddItemModel("pk_test.vif", "pk_test.tex");
        Assert.That(exe.GetMoreFlags(), Is.EqualTo(Defaults));

        // with the flags out, the feats take the whole pool back as before
        var plain = Stock();
        plain.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        plain.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>(), 0);
        Assert.That(plain.ToArray(), Is.EqualTo(_stockBytes));
    }

    [Test]
    public void PatchNotes_SayWhatChanged()
    {
        var before = Stock();
        var after = Stock();
        after.SetMoreFlags(new[] { "quest01", "dwarfQuestTaken" });
        var notes = BgdaPatchNotes.Compare(before, after);
        var feature = notes.Features.Single(f => f.Name == BgdaExecutable.MoreFlagsName);
        Assert.That((feature.Before, feature.After), Is.EqualTo(("off", "on")));
        var section = notes.Changes.Single(c => c.Title == BgdaExecutable.MoreFlagsName);
        Assert.That(section.Lines, Is.EqualTo(new[] { "New story flags: quest01 and dwarfQuestTaken" }));

        var renamed = Stock();
        renamed.SetMoreFlags(new[] { "quest01", "elfQuestTaken" });
        var lines = BgdaPatchNotes.Compare(after, renamed).Changes.Single(c => c.Title == BgdaExecutable.MoreFlagsName).Lines;
        Assert.That(lines[0], Is.EqualTo("New story flag: elfQuestTaken"));
        Assert.That(lines[1], Does.StartWith("Taken out: dwarfQuestTaken (a save that has it set loses it"));
        Assert.That(BgdaPatchNotes.Compare(after, after).Changes.Any(c => c.Title == BgdaExecutable.MoreFlagsName), Is.False);
    }

    // ═══════════════════════════════ the story flags with added ones (no files) ═══════════════════════════════

    [Test]
    public void StoryFlags_KnowTheAddedOnes()
    {
        var added = new[] { "quest01", "dwarfQuestTaken" };
        Assert.That(StoryFlags.IsFlag("quest01"), Is.False);
        Assert.That(StoryFlags.IsFlag("quest01", added), Is.True);
        Assert.That(StoryFlags.IsFlag("Quest01", added), Is.False, "the game compares names exactly");
        Assert.That(StoryFlags.IsFlag("mine3Clear", added), Is.True);
        Assert.That(StoryFlags.IsFlag("mine3Clear", null), Is.True);
        Assert.That(StoryFlags.IsAdded("quest01", added), Is.True);
        Assert.That(StoryFlags.IsAdded("mine3Clear", new[] { "mine3Clear" }), Is.False);
        Assert.That(StoryFlags.ForPicking(added).Take(4), Is.EqualTo(new[] { "quest01", "dwarfQuestTaken", "BART_TheifComment", "mine3Clear" }));
        Assert.That(StoryFlags.ForPicking(added).Count(), Is.EqualTo(116));
        Assert.That(StoryFlags.ForPicking(null), Is.EqualTo(StoryFlags.ForPicking()));
        Assert.That(StoryFlags.Note("quest01", added), Is.EqualTo("added"));
        Assert.That(StoryFlags.Note("mine1Clear", added), Is.EqualTo("Lortimer's quest"));
        Assert.That(StoryFlags.Note("karneDead"), Is.EqualTo("lost on loading a save"));
        Assert.That(StoryFlags.SameButCapitals("Quest01", added), Is.EqualTo("quest01"));
        Assert.That(StoryFlags.SameButCapitals("MINE3CLEAR"), Is.EqualTo("mine3Clear"));
        Assert.That(StoryFlags.SameButCapitals("quest01", added), Is.Null);
    }

    [Test]
    public void StoryFlags_SayWhyANameIsNoFlag()
    {
        Assert.That(StoryFlags.WhyNoFlag("quest99", new[] { "quest01", "quest02" }),
            Is.EqualTo("isn't one of the game's 115 story flags or the 2 the executable adds, so the game has nowhere to keep it."));
        Assert.That(StoryFlags.WhyNoFlag("quest99", Array.Empty<string>()),
            Is.EqualTo("isn't one of the game's 115 story flags, so the game has nowhere to keep it."));
        Assert.That(StoryFlags.WhyNoFlag("quest99", null), Does.Contain("No executable was at hand"));
        Assert.That(StoryFlags.WhyNoFlag("Quest01", new[] { "quest01" }), Does.EndWith("did you mean quest01?"));
    }

    [Test]
    public void TheCompiler_AndTheTemplates_TakeTheAddedFlags()
    {
        const string source = "int f() { return getv(\"quest01\"); }";
        Assert.That(ScriptCompiler.Check(source).Any(d => d.IsWarning && d.Message.Contains("quest01")), Is.True);
        var with = ScriptCompiler.Compile(ScriptImage.CreateEmpty(), source, new ScriptCompileOptions { AddedFlags = new[] { "quest01" } });
        Assert.That(with.Diagnostics.Any(d => d.Message.Contains("quest01")), Is.False);
        var caps = ScriptCompiler.Compile(ScriptImage.CreateEmpty(), "int f() { return getv(\"Quest01\"); }",
            new ScriptCompileOptions { AddedFlags = new[] { "quest01" } });
        Assert.That(caps.Diagnostics.Any(d => d.IsWarning && d.Message.Contains("did you mean quest01?")), Is.True);

        var template = ScriptTemplates.All.First(t => t.Fields.Any(f => f.Kind == ScriptTemplateFieldKind.Flag && !f.Optional));
        var values = template.Defaults();
        values[template.Fields.First(f => f.Kind == ScriptTemplateFieldKind.Flag && !f.Optional).Key] = "quest01";
        Assert.That(template.Check(values), Does.Contain("story flags"));
        Assert.That(template.Check(values, new[] { "quest01" }), Is.Null);
    }
}
