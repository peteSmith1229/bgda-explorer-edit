using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Who may use it (BgdaExecutable.WhoMayUse.cs) on the stock PAL executable in Test_files (skipped when it is not present): the patch
/// as onlypatch.py writes it, with every other patch WorldExplorer writes, the mask in the item records and the item edits that use
/// it, the refusal's texts in GTEXT.LMP and the starting kit. What the patch does in the game is test_only.py's (it runs the game's
/// own equip and list code with and without it).
/// </summary>
[TestFixture]
public class BgdaWhoMayUseTests
{
    private const int FileOffset = 0xFF000;

    /// <summary>The stock executable with the patch, as onlypatch.py version 1 writes it from the stock file.</summary>
    private const string StockWithPatchMd5 = "17b470de2ed0e0e3087006a084e2cdea";

    /// <summary>The same with leatherarmor for the Sorceress only (onlypatch.py set ... leatherarmor 2).</summary>
    private const string LeatherForTheSorceressMd5 = "9e188cd0b39789ceb2d46e50a8673504";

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

        if (dir == null)
        {
            Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        }

        _stockPath = Path.Combine(dir!.FullName, "Test_files", "SLES_506.72");
        _stockBytes = File.ReadAllBytes(_stockPath);
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaWhoMayUseTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private BgdaExecutable Stock() => BgdaExecutable.Open(_stockPath);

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

    private static uint Word(byte[] bytes, int va) => BitConverter.ToUInt32(bytes, va - FileOffset);

    private static void SetWord(byte[] bytes, int va, uint word) => BitConverter.GetBytes(word).CopyTo(bytes, va - FileOffset);

    /// <summary>True when every byte of the file outside the patch's hooks and stretch is as in <paramref name="other"/>.</summary>
    private static bool OnlyItDiffers(byte[] a, byte[] other) => Differences(a, other).All(i =>
        WhoMayUsePatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        i >= WhoMayUsePatch.Start - FileOffset && i < WhoMayUsePatch.End - FileOffset);

    private static int RecordByte(int index) =>
        BgdaExecutable.ItemTableVa - FileOffset + index * BgdaExecutable.ItemRecordSize + BgdaExecutable.ItemHeroesOffset;

    private static ItemEdits Edits(GameItem item, bool? patch = true)
    {
        var edits = new ItemEdits { WhoMayUse = patch };
        edits.Items.Add(item);
        return edits;
    }

    private static GameItem Named(BgdaExecutable exe, string name) => exe.GetItems().Single(i => i.Name == name);

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Off), detail);
        Assert.That(exe.WhoMayUseCantGoIn(), Is.Null);
        Assert.That(exe.HasWhoMayUse, Is.False);
        foreach (var (va, game, _, what) in WhoMayUsePatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
        foreach (var (va, word) in WhoMayUsePatch.Checks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(word), $"0x{va:X8}");
        Assert.That(exe.GetItems().All(i => i.UsableBy == Heroes.Anyone), Is.True, "the padding byte is zero in every record");
        Assert.That(exe.WhoMayUseUses(), Is.Empty);
    }

    [Test]
    public void ItsStretchIsAFreeStretchOfTheFeatsPool()
    {
        var stretch = (WhoMayUsePatch.Start, WhoMayUsePatch.End);
        Assert.That(FeatPatch.Pool, Does.Contain(stretch));
        Assert.That(MiniBeholderPatch.Stretches, Does.Not.Contain(stretch), "not one of the mini beholders'");
        Assert.That(WisdomCharismaPatch.Stretches, Does.Not.Contain(stretch), "not one of Wisdom & Charisma's");
        Assert.That(BgdaExecutable.WhoMayUseBytes, Is.EqualTo(0xDC));

        var image = Convert.FromBase64String(WhoMayUsePatch.ImageBase64);
        Assert.That(image.Length, Is.EqualTo(WhoMayUsePatch.End - WhoMayUsePatch.Start));
        Assert.That(System.Text.Encoding.ASCII.GetString(image, WhoMayUsePatch.MarkVa - WhoMayUsePatch.Start, 4), Is.EqualTo("ONLY"));
        Assert.That(BitConverter.ToInt32(image, WhoMayUsePatch.MarkVa - WhoMayUsePatch.Start + 4), Is.EqualTo(WhoMayUsePatch.Version));
        Assert.That(WhoMayUsePatch.KeysVa % 8, Is.EqualTo(0), "the keys 8-aligned, as the game's strcmp reads them");
        for (var c = 0; c < 4; c++)
        {
            var at = WhoMayUsePatch.KeysVa - WhoMayUsePatch.Start + c * WhoMayUsePatch.KeySize;
            Assert.That(System.Text.Encoding.ASCII.GetString(image, at, WhoMayUsePatch.KeySize).TrimEnd('\0'), Is.EqualTo($"NotFor{c}"));
        }

        // each hook a jal to its entry in the stretch
        Assert.That(WhoMayUsePatch.Hooks.Select(h => h.Patched), Is.EqualTo(new[]
        {
            0x0C000000u | (uint)WhoMayUsePatch.EquipVa >> 2, 0x0C000000u | (uint)WhoMayUsePatch.ListVa >> 2
        }));
    }

    [Test]
    public void PuttingItInIsWhatOnlypatchPyWrites()
    {
        var exe = Stock();
        exe.SetWhoMayUse(true);
        var (saved, bytes) = SaveAndReopen(exe, "only");
        Assert.That(Md5(bytes), Is.EqualTo(StockWithPatchMd5));
        Assert.That(saved.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.On), detail);
        Assert.That(saved.HasWhoMayUse, Is.True);
        Assert.That(OnlyItDiffers(bytes, _stockBytes), Is.True);

        // again changes nothing
        saved.SetWhoMayUse(true);
        Assert.That(Md5(SaveAndReopen(saved, "only-again").Bytes), Is.EqualTo(StockWithPatchMd5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetWhoMayUse(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.RemoveWhoMayUse();
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.Off));
        outAgain.RemoveWhoMayUse();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in WhoMayUsePatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, 0u); // something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Unknown), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetWhoMayUse(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetWhoMayUse(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code: Unknown too
        var marked = Stock();
        marked.SetWhoMayUse(true);
        var (_, markedBytes) = SaveAndReopen(marked, "marked");
        SetWord(markedBytes, WhoMayUsePatch.EquipVa, Word(markedBytes, WhoMayUsePatch.EquipVa) ^ 1);
        Assert.That(FromBytes(markedBytes, "marked-changed").GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.Unknown));
    }

    [Test]
    public void ChangedCodeItReliesOnKeepsItOut()
    {
        foreach (var (va, _) in WhoMayUsePatch.Checks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, Word(bytes, va) ^ 0x10000);
            var exe = FromBytes(bytes, "check");
            Assert.That(exe.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Unknown), $"0x{va:X8}");
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(exe.WhoMayUseCantGoIn(), Is.EqualTo(detail));
        }

        foreach (var (va, text) in WhoMayUsePatch.Strings)
        {
            var bytes = (byte[])_stockBytes.Clone();
            bytes[va - FileOffset] ^= 0x20;
            var exe = FromBytes(bytes, "string");
            Assert.That(exe.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Unknown), text);
            Assert.That(detail, Does.Contain(text));
        }
    }

    [Test]
    public void SomethingElseInItsStretchKeepsItOut()
    {
        var bytes = (byte[])_stockBytes.Clone();
        SetWord(bytes, WhoMayUsePatch.Start + 8, 0x27BDFFF0); // another patch's code (addiu sp, sp, -16)
        var exe = FromBytes(bytes, "stretch");
        Assert.That(exe.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Unknown));
        Assert.That(detail, Does.Contain($"0x{WhoMayUsePatch.Start:X8}"));
        Assert.That(() => exe.SetWhoMayUse(true), Throws.InvalidOperationException);
        Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        // featpatch.py's test builds (Pete's ADRIANNA26 ones among them) fill free stretches with 'j 0x0A0nn000; nop'
        var bytes = (byte[])_stockBytes.Clone();
        var n = (uint)Array.IndexOf(FeatPatch.Pool, (WhoMayUsePatch.Start, WhoMayUsePatch.End));
        for (var va = WhoMayUsePatch.Start; va < WhoMayUsePatch.End; va += 8)
        {
            SetWord(bytes, va, MiniBeholderPatch.TripwireBase + MiniBeholderPatch.TripwireStep * n);
            if (va + 4 < WhoMayUsePatch.End) SetWord(bytes, va + 4, 0);
        }

        var exe = FromBytes(bytes, "tripwires");
        Assert.That(exe.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Off), detail);
        exe.SetWhoMayUse(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(saved.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));
        Assert.That(Md5(savedBytes), Is.EqualTo(StockWithPatchMd5));
        saved.SetWhoMayUse(false);
        Assert.That(SaveAndReopen(saved, "tripwires-out").Bytes, Is.EqualTo(_stockBytes), "the game's own code back in its stretch");
    }

    // ─────────────────────────────── with the other patches ───────────────────────────────

    private static IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> AllSpells() =>
        BorrowedSpells.All.ToDictionary(s => s, BorrowedSpells.TestSettings);

    [Test]
    public void TheFeatsLeaveItAndItLeavesThem()
    {
        // the feats, then the patch
        var featsFirst = Stock();
        featsFirst.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        var (feats, featsBytes) = SaveAndReopen(featsFirst, "feats");
        var (a, b) = (WhoMayUsePatch.Start - FileOffset, WhoMayUsePatch.End - FileOffset);
        Assert.That(featsBytes[a..b], Is.EqualTo(_stockBytes[a..b]), "the feats leave the stretch free");
        feats.SetWhoMayUse(true);
        var (both, bothBytes) = SaveAndReopen(feats, "feats-only");
        Assert.That(both.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));
        Assert.That(both.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.On));
        Assert.That(OnlyItDiffers(bothBytes, featsBytes), Is.True);

        // the patch, then the feats: the same file
        var onlyFirst = Stock();
        onlyFirst.SetWhoMayUse(true);
        var (only, _) = SaveAndReopen(onlyFirst, "only");
        Assert.That(only.GetBorrowedSpellsState(out var detail), Is.EqualTo(BorrowedSpellsState.Off), detail);
        only.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        var (both2, both2Bytes) = SaveAndReopen(only, "only-feats");
        Assert.That(both2Bytes, Is.EqualTo(bothBytes));

        // the feats out: the patch stays
        both2.RemoveBorrowedSpells();
        var (onlyAgain, onlyAgainBytes) = SaveAndReopen(both2, "only-again");
        Assert.That(Md5(onlyAgainBytes), Is.EqualTo(StockWithPatchMd5));
        Assert.That(onlyAgain.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));

        // the patch out: the feats stay
        both.SetWhoMayUse(false);
        Assert.That(SaveAndReopen(both, "feats-again").Bytes, Is.EqualTo(featsBytes));
    }

    [Test]
    public void EveryOtherPatchLeavesItAndItLeavesThem()
    {
        void AllTheOthers(BgdaExecutable exe)
        {
            exe.EnableThreePlayers();
            exe.SetHudLayout(HudLayout.Default);
            exe.SetCorrosive(CorrosiveSettings.Default);
            exe.SetGlowSettings(exe.GetGlowSettings());
            exe.SetItemPropFix(true);
            exe.SetMiniBeholders(true);
            exe.SetWisdomCharisma(true);
            exe.SetFriendlyCats(true);
            exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        }

        // the others first, then the patch
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetWhoMayUseState(out var detail), Is.EqualTo(WhoMayUseState.Off), detail);
        var states = States(others);
        others.SetWhoMayUse(true);
        var (last, lastBytes) = SaveAndReopen(others, "others-only");
        Assert.That(last.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));
        Assert.That(States(last), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlyItDiffers(lastBytes, othersBytes), Is.True);

        // the patch first, then the others: the same file
        var second = Stock();
        second.SetWhoMayUse(true);
        AllTheOthers(second);
        var (firstIn, firstInBytes) = SaveAndReopen(second, "only-others");
        Assert.That(firstIn.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));
        Assert.That(firstInBytes, Is.EqualTo(lastBytes));

        // the mini beholders and Wisdom & Charisma out and in again keep it
        firstIn.SetMiniBeholders(false);
        firstIn.SetWisdomCharisma(false);
        Assert.That(firstIn.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));
        firstIn.SetMiniBeholders(true);
        firstIn.SetWisdomCharisma(true);
        Assert.That(SaveAndReopen(firstIn, "only-others-again").Bytes, Is.EqualTo(lastBytes));

        // three players off and on again keep it
        firstIn.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        firstIn.DisableThreePlayers();
        Assert.That(firstIn.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));
        firstIn.EnableThreePlayers();
        Assert.That(firstIn.GetWhoMayUseState(), Is.EqualTo(WhoMayUseState.On));

        // taking it out leaves the others' file
        last.SetWhoMayUse(false);
        Assert.That(SaveAndReopen(last, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    private static string States(BgdaExecutable exe) => string.Join(", ",
        exe.GetThreePlayerState(), exe.GetHudLayoutState(), exe.GetCorrosiveState(), exe.GetGlowStylesState(), exe.GetItemPropFixState(),
        exe.GetMiniBeholdersState(), exe.GetWisdomCharismaState(), exe.GetFriendlyCatsState(), exe.GetBorrowedSpellsState(),
        exe.GetDifficultyState());

    // ─────────────────────────────── the items ───────────────────────────────

    [Test]
    public void TheMaskIsTheRecordsPaddingByte()
    {
        var exe = Stock();
        var leather = Named(exe, "leatherarmor");
        leather.UsableBy = Heroes.Sorceress;
        exe.ApplyItemEdits(Edits(leather));
        var (saved, bytes) = SaveAndReopen(exe, "leather");
        Assert.That(Md5(bytes), Is.EqualTo(LeatherForTheSorceressMd5), "onlypatch.py's bytes");
        Assert.That(bytes[RecordByte(leather.Index)], Is.EqualTo(2));
        Assert.That(Differences(bytes, _stockBytes).Where(i => i < WhoMayUsePatch.Start - FileOffset || i >= WhoMayUsePatch.End - FileOffset)
            .Except(WhoMayUsePatch.Hooks.SelectMany(h => Enumerable.Range(h.Va - FileOffset, 4))), Is.EqualTo(new[] { RecordByte(leather.Index) }));
        Assert.That(Named(saved, "leatherarmor").UsableBy, Is.EqualTo(Heroes.Sorceress));
        Assert.That(saved.WhoMayUseUses(), Is.EqualTo(new[] { $"item {leather.Index} (leatherarmor), only the Sorceress" }));

        // the clone and the copy as an added item keep it
        Assert.That(Named(saved, "leatherarmor").Clone().UsableBy, Is.EqualTo(Heroes.Sorceress));
        Assert.That(Named(saved, "leatherarmor").AsAdded(81).UsableBy, Is.EqualTo(Heroes.Sorceress));

        // back to anyone, and the patch out: the stock file
        var back = Named(saved, "leatherarmor");
        back.UsableBy = Heroes.Anyone;
        saved.ApplyItemEdits(Edits(back, false));
        Assert.That(SaveAndReopen(saved, "leather-back").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AnItemForSomeHeroesNeedsThePatch()
    {
        var exe = Stock();
        var leather = Named(exe, "leatherarmor");
        leather.UsableBy = Heroes.Sorceress | Heroes.Archer;
        var e = Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(Edits(leather, null)));
        Assert.That(e!.Message, Does.Contain("leatherarmor"));
        Assert.That(SaveAndReopen(exe, "refused").Bytes, Is.EqualTo(_stockBytes), "nothing written");

        // taking the patch out while an item is for some heroes: refused, nothing changes
        exe.ApplyItemEdits(Edits(leather));
        var (saved, bytes) = SaveAndReopen(exe, "two");
        Assert.That(() => saved.ApplyItemEdits(new ItemEdits { WhoMayUse = false }), Throws.InvalidOperationException);
        Assert.That(() => saved.SetWhoMayUse(false), Throws.InvalidOperationException);
        Assert.That(SaveAndReopen(saved, "two-kept").Bytes, Is.EqualTo(bytes));
    }

    [Test]
    public void OnlyTheFourHeroesAndOnlyWhatIsEquipped()
    {
        var exe = Stock();
        var items = exe.GetItems();
        var leather = Named(exe, "leatherarmor");
        leather.UsableBy = (Heroes)0x10;
        Assert.That(BgdaExecutable.CheckItem(leather, items[leather.Index], items), Does.Contain("Drizzt"));
        var potion = items.First(i => i.Slot == ItemSlot.Usable);
        var kept = potion.Clone();
        kept.UsableBy = Heroes.Fighter;
        Assert.That(BgdaExecutable.CheckItem(kept, potion, items), Does.Contain("usable item"));
        Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(Edits(kept)));

        // everything worn or held may: weapons, ammunition, armour, shields, rings and amulets
        foreach (var item in items.Where(i => i.Slot != ItemSlot.Usable && !i.IsSpare).GroupBy(i => i.Slot).Select(g => g.First()))
        {
            var only = item.Clone();
            only.UsableBy = Heroes.Archer;
            Assert.That(BgdaExecutable.CheckItem(only, item, items), Is.Null, $"{item.Name} ({item.Slot})");
        }
    }

    [Test]
    public void AddedItemsCarryItToo()
    {
        var exe = Stock();
        exe.EnableThreePlayers();
        exe.SetWhoMayUse(true);
        var robe = Named(exe, "leatherarmor").Clone();
        robe.Name = "sorcrobe";
        robe.UsableBy = Heroes.Sorceress;
        exe.AddItem(robe);
        var (saved, bytes) = SaveAndReopen(exe, "added");
        var added = Named(saved, "sorcrobe");
        Assert.That(added.Index, Is.EqualTo(BgdaExecutable.StockItemCount));
        Assert.That(added.UsableBy, Is.EqualTo(Heroes.Sorceress));
        Assert.That(bytes[RecordByte(added.Index)], Is.EqualTo(2), "in the record, where the game reads it");
    }

    [Test]
    public void WhoTheMaskLetsIn()
    {
        Assert.That(WhoMayUse.Allows(Heroes.Anyone, 2), Is.True);
        Assert.That(WhoMayUse.Allows(Heroes.Sorceress, 1), Is.True);
        Assert.That(Enumerable.Range(0, 4).Where(c => WhoMayUse.Allows(Heroes.Sorceress, c)), Is.EqualTo(new[] { 1 }));
        Assert.That(Enumerable.Range(0, 4).Where(c => WhoMayUse.Allows(Heroes.Archer | Heroes.Drizzt, c)), Is.EqualTo(new[] { 0, 3 }));
        Assert.That(WhoMayUse.Normalize(Heroes.All), Is.EqualTo(Heroes.Anyone));
        Assert.That(WhoMayUse.Describe(Heroes.Anyone), Is.EqualTo("anyone"));
        Assert.That(WhoMayUse.Describe(Heroes.Sorceress), Is.EqualTo("only the Sorceress"));
        Assert.That(WhoMayUse.Describe(Heroes.Archer | Heroes.Fighter | Heroes.Drizzt), Is.EqualTo("only the Archer, the Fighter and Drizzt"));
        Assert.That(WhoMayUse.LeftOut(Heroes.Sorceress), Is.EqualTo("the Archer, the Fighter and Drizzt"));
    }

    [Test]
    public void TheStartingKitIsWarnedAbout()
    {
        var names = Stock().GetItems().Select(i => i.Name).ToList();
        foreach (var (item, _) in WhoMayUse.StartingGear) Assert.That(names, Does.Contain(item));

        Assert.That(WhoMayUse.StartingGearProblem("clothesbody", Heroes.Sorceress), Does.StartWith("The Archer and the Fighter start a new game wearing clothesbody"));
        Assert.That(WhoMayUse.StartingGearProblem("drizztchain", Heroes.Fighter), Does.StartWith("Drizzt starts a new game wearing drizztchain"));
        Assert.That(WhoMayUse.StartingGearProblem("drizztchain", Heroes.Drizzt), Is.Null);
        Assert.That(WhoMayUse.StartingGearProblem("clothesboots", Heroes.Archer | Heroes.Sorceress | Heroes.Fighter), Is.Null);
        Assert.That(WhoMayUse.StartingGearProblem("clothesgloves", Heroes.Anyone), Is.Null);
        Assert.That(WhoMayUse.StartingGearProblem("leatherarmor", Heroes.Sorceress), Is.Null);
    }

    // ─────────────────────────────── who may wear an ARMOR.YAK look ───────────────────────────────

    [Test]
    public void EveryShippedArmourEntryIsWornByItsItems()
    {
        var exe = Stock();
        string Wearers(int entry) => string.Join(", ", exe.ItemsWearing(entry).Select(w => w.Item.Name + (w.Enchanted ? "+" : "")));
        Assert.That(Wearers(0), Is.EqualTo("clothesbody"));
        Assert.That(Wearers(1), Is.EqualTo("clothesboots"), "the clothes have no enchanted looks: not clothesbody's");
        Assert.That(Wearers(2), Is.EqualTo("clothesgloves"));
        Assert.That(Wearers(3), Is.EqualTo("leatherarmor"));
        Assert.That(Wearers(4), Is.EqualTo("leatherarmor+"), "the enchanted look");
        Assert.That(Wearers(9), Is.EqualTo("leatherhelmet"));
        Assert.That(Wearers(11), Is.EqualTo("chainmail, drizztchain"), "Drizzt's chain mail wears the chain body too");
        Assert.That(Wearers(12), Is.EqualTo("chainmail+, drizztchain+"));
        Assert.That(Wearers(27), Is.EqualTo("paddedarmor"));
        Assert.That(Wearers(58), Is.EqualTo("hplatehelmet+"));
        Assert.That(Wearers(59), Is.Empty, "an added entry no item points at yet");

        for (var e = 0; e < BgdaExecutable.ArmorYakEntryCount; e++)
        {
            var wearers = exe.ItemsWearing(e);
            Assert.That(wearers, Is.Not.Empty, $"entry {e}");
            Assert.That(wearers.All(w => w.Item.WornFromArmorYak && w.Enchanted == (e >= 4 && (e - 3) % 2 == 1)), Is.True, $"entry {e}");
        }
    }

    [Test]
    public void SettingWhoMayWearPutsThePatchInAndTakesItOut()
    {
        var exe = Stock();
        var leather = Named(exe, "leatherarmor").Index;
        var change = exe.SetWhoMayUse(new Dictionary<int, Heroes> { [leather] = Heroes.Sorceress });
        Assert.That(change, Is.EqualTo(new WhoMayUseChange(1, true, false)));
        var (kept, bytes) = SaveAndReopen(exe, "wear-sorceress");
        Assert.That(Md5(bytes), Is.EqualTo(LeatherForTheSorceressMd5), "as onlypatch.py set ... leatherarmor 2 writes it");
        Assert.That(kept.ItemsWearing(4).Single().Item.UsableBy, Is.EqualTo(Heroes.Sorceress), "the enchanted look's item is the same item");

        Assert.That(kept.SetWhoMayUse(new Dictionary<int, Heroes> { [leather] = Heroes.Sorceress }).Changed, Is.False, "as it is");
        var boots = Named(kept, "leatherboots").Index;
        Assert.That(kept.SetWhoMayUse(new Dictionary<int, Heroes> { [boots] = Heroes.Sorceress | Heroes.Archer }),
            Is.EqualTo(new WhoMayUseChange(1, false, false)), "the patch is in already");
        Assert.That(kept.SetWhoMayUse(new Dictionary<int, Heroes> { [boots] = Heroes.All }),
            Is.EqualTo(new WhoMayUseChange(1, false, false)), "all four is anyone; the robe still needs the patch");
        Assert.That(kept.SetWhoMayUse(new Dictionary<int, Heroes> { [leather] = Heroes.Anyone }),
            Is.EqualTo(new WhoMayUseChange(1, false, true)), "the last one for anyone again: the patch comes out");
        var (_, back) = SaveAndReopen(kept, "wear-anyone");
        Assert.That(back, Is.EqualTo(_stockBytes), "the game's bytes back");
    }

    [Test]
    public void SettingWhoMayWearIsAllOrNothing()
    {
        var exe = Stock();
        var leather = Named(exe, "leatherarmor").Index;
        var scroll = exe.GetItems().First(i => i.Slot == ItemSlot.Usable).Index;
        var path = Path.Combine(_workDir, "wear-refused");
        exe.Save(path);
        Assert.Throws<ArgumentException>(() =>
            exe.SetWhoMayUse(new Dictionary<int, Heroes> { [leather] = Heroes.Sorceress, [scroll] = Heroes.Fighter }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            exe.SetWhoMayUse(new Dictionary<int, Heroes> { [exe.GetItems().Count] = Heroes.Fighter }));
        exe.Save(path);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(_stockBytes), "nothing written: not the robe, not the patch");

        // a file where the patch can't go: the mask isn't written either
        var changed = (byte[])_stockBytes.Clone();
        var hook = WhoMayUsePatch.Hooks[0];
        SetWord(changed, hook.Va, hook.Game ^ 1);
        var other = FromBytes(changed, "wear-hooked");
        Assert.Throws<InvalidOperationException>(() => other.SetWhoMayUse(new Dictionary<int, Heroes> { [leather] = Heroes.Sorceress }));
        Assert.That(other.GetItems()[leather].UsableBy, Is.EqualTo(Heroes.Anyone));
    }

    // ─────────────────────────────── GTEXT.LMP ───────────────────────────────

    [Test]
    public void TheTextsGoInAndComeOutOfGtext()
    {
        Assert.That(WhoMayUse.Texts.Select(t => t.Key).Distinct(), Is.EqualTo(WhoMayUse.Keys));
        Assert.That(WhoMayUse.Texts.Count, Is.EqualTo(20), "four heroes in five languages");
        Assert.That(WhoMayUse.Texts.All(t => t.Key.Length < WhoMayUsePatch.KeySize), Is.True);

        var gtext = Path.Combine(Path.GetDirectoryName(_stockPath)!, "GTEXT.LMP");
        if (!File.Exists(gtext)) Assert.Ignore("Test_files/GTEXT.LMP is not present.");
        var original = File.ReadAllBytes(gtext);
        var text = GameText.Read(original);
        Assert.That(WhoMayUse.HasAnyText(text), Is.False, "the game has none");
        Assert.That(text.Get("ElfNoBigTitle", 0), Is.EqualTo("Cannot Equip"), "the box's title, the game's");
        WhoMayUse.AddTexts(text);
        var saved = GameText.Read(text.ToArray());
        Assert.That(WhoMayUse.HasTexts(saved), Is.True);
        Assert.That(saved.Get("NotFor1", 0), Is.EqualTo("The Sorceress cannot use this item."));
        Assert.That(saved.Get("NotFor2", 2), Is.EqualTo("Der Kämpfer kann diesen Gegenstand nicht verwenden."));
        Assert.That(saved.Get("NotFor0", 3), Is.EqualTo("L'Arciere non può usare questo oggetto."));
        WhoMayUse.RemoveTexts(saved);
        Assert.That(saved.ToArray(), Is.EqualTo(original), "as it was");

        // as the ARMOR.YAK explorer keeps them: in with the patch, out without it
        Assert.That(WhoMayUse.UpdateTexts(saved, patchIn: false), Is.False, "none to take out");
        Assert.That(WhoMayUse.UpdateTexts(saved, patchIn: true), Is.True);
        Assert.That(WhoMayUse.HasTexts(saved), Is.True);
        Assert.That(WhoMayUse.UpdateTexts(saved, patchIn: true), Is.False, "all there");
        Assert.That(WhoMayUse.UpdateTexts(saved, patchIn: false), Is.True);
        Assert.That(saved.ToArray(), Is.EqualTo(original), "as it was");
    }
}
