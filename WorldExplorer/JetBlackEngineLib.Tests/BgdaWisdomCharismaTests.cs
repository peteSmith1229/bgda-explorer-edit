using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// of Wisdom and of Charisma (BgdaExecutable.WisdomCharisma.cs) on the stock PAL executable in Test_files (skipped when it is not
/// present): the patch as wichpatch.py writes it, with every other patch WorldExplorer writes, the item text words, the value and
/// power, the item edits that use it, and the English names the game shows (ItemNames, checked against the game's own naming run
/// on every named record with random bits: gen_names.py's vectors, a few of them here).
/// </summary>
[TestFixture]
public class BgdaWisdomCharismaTests
{
    private const int FileOffset = 0xFF000;

    /// <summary>The stock executable with the patch, as wichpatch.py version 1 writes it from the stock file.</summary>
    private const string StockWithPatchMd5 = "6b53079e5689502d95562fc445dc18a6";

    private const ulong Wis = 1UL << ItemBits.Wisdom, Cha = 1UL << ItemBits.Charisma;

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
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaWisdomCharismaTests-" + Guid.NewGuid().ToString("N"));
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

    /// <summary>True when every byte of the file outside the patch's hooks and stretches is as in <paramref name="other"/>.</summary>
    private static bool OnlyWichDiffers(byte[] a, byte[] other) => Differences(a, other).All(i =>
        WisdomCharismaPatch.Hooks.Any(h => i >= h.Va - FileOffset && i < h.Va - FileOffset + 4) ||
        WisdomCharismaPatch.Stretches.Any(s => i >= s.Start - FileOffset && i < s.End - FileOffset));

    // ─────────────────────────────── the patch ───────────────────────────────

    [Test]
    public void StockHasTheGamesWords()
    {
        var exe = Stock();
        Assert.That(exe.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.Off), detail);
        Assert.That(exe.WisdomCharismaCantGoIn(), Is.Null);
        Assert.That(exe.HasWisdomCharisma, Is.False);
        foreach (var (va, game, _, what) in WisdomCharismaPatch.Hooks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(game), $"0x{va:X8} ({what})");
        foreach (var (va, word) in WisdomCharismaPatch.Checks)
            Assert.That(Word(_stockBytes, va), Is.EqualTo(word), $"0x{va:X8}");
    }

    [Test]
    public void ItsFourStretchesAreFreeStretchesOfTheFeatsPool()
    {
        Assert.That(WisdomCharismaPatch.Stretches.Length, Is.EqualTo(4));
        Assert.That(BgdaExecutable.WisdomCharismaBytes, Is.EqualTo(0xF0 + 0xE0 + 0xC8 + 0xD4));
        foreach (var stretch in WisdomCharismaPatch.Stretches)
        {
            Assert.That(FeatPatch.Pool, Does.Contain(stretch), $"0x{stretch.Start:X8}");
            Assert.That(MiniBeholderPatch.Stretches, Does.Not.Contain(stretch), "not one of the mini beholders'");
        }

        var data = Convert.FromBase64String(WisdomCharismaPatch.DataBase64);
        Assert.That(data.Length, Is.EqualTo(WisdomCharismaPatch.DataSize));
        Assert.That(WisdomCharismaPatch.Stretches.Any(s => s.Start == WisdomCharismaPatch.DataVa && WisdomCharismaPatch.DataVa + data.Length <= s.End),
            Is.True, "the data block starts a stretch");
        Assert.That(System.Text.Encoding.ASCII.GetString(data, 0, 4), Is.EqualTo("WICH"));
        Assert.That(BitConverter.ToSingle(data, WisdomCharismaPatch.FactorsAt), Is.EqualTo(1.3f));
        Assert.That(BitConverter.ToSingle(data, WisdomCharismaPatch.FactorsAt + 4), Is.EqualTo(1.3f));
        foreach (var (va, b64) in WisdomCharismaPatch.Code)
        {
            var end = va + Convert.FromBase64String(b64).Length;
            Assert.That(WisdomCharismaPatch.Stretches.Any(s => va >= s.Start && end <= s.End), Is.True, $"0x{va:X8}");
            Assert.That(va < WisdomCharismaPatch.DataVa + data.Length && end > WisdomCharismaPatch.DataVa, Is.False, "code and data apart");
        }
    }

    [Test]
    public void PuttingItInIsWhatWichpatchPyWrites()
    {
        var exe = Stock();
        exe.SetWisdomCharisma(true);
        var (saved, bytes) = SaveAndReopen(exe, "wich");
        Assert.That(Md5(bytes), Is.EqualTo(StockWithPatchMd5));
        Assert.That(saved.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.On), detail);
        Assert.That(saved.HasWisdomCharisma, Is.True);
        Assert.That(OnlyWichDiffers(bytes, _stockBytes), Is.True);
        foreach (var (va, _, patched, what) in WisdomCharismaPatch.Hooks)
            Assert.That(Word(bytes, va), Is.EqualTo(patched), what);

        // again changes nothing
        saved.SetWisdomCharisma(true);
        Assert.That(Md5(SaveAndReopen(saved, "wich-again").Bytes), Is.EqualTo(StockWithPatchMd5));
    }

    [Test]
    public void TakingItOutGivesTheGamesBytesBack()
    {
        var exe = Stock();
        exe.SetWisdomCharisma(true);
        var (saved, _) = SaveAndReopen(exe, "in");
        saved.RemoveWisdomCharisma();
        var (outAgain, bytes) = SaveAndReopen(saved, "out");
        Assert.That(bytes, Is.EqualTo(_stockBytes));
        Assert.That(outAgain.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.Off));

        // taking out a file without it changes nothing
        outAgain.RemoveWisdomCharisma();
        Assert.That(SaveAndReopen(outAgain, "out-again").Bytes, Is.EqualTo(_stockBytes));
    }

    [Test]
    public void AChangedHookIsLeftAlone()
    {
        foreach (var (va, _, _, what) in WisdomCharismaPatch.Hooks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, va == 0x001741E0 ? 0x0006100Bu : 0u); // something else changed the game's code there
            var exe = FromBytes(bytes, "hook");
            Assert.That(exe.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.Unknown), what);
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(() => exe.SetWisdomCharisma(true), Throws.InvalidOperationException);
            Assert.That(() => exe.SetWisdomCharisma(false), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "hook-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }

        // the mark with other code: Unknown too
        var marked = Stock();
        marked.SetWisdomCharisma(true);
        var (saved, markedBytes) = SaveAndReopen(marked, "marked");
        var code = WisdomCharismaPatch.Code[0].Va;
        SetWord(markedBytes, code, Word(markedBytes, code) ^ 1);
        Assert.That(FromBytes(markedBytes, "marked-changed").GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.Unknown));
        Assert.That(saved.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
    }

    [Test]
    public void ChangedCodeItReliesOnKeepsItOut()
    {
        foreach (var (va, _) in WisdomCharismaPatch.Checks)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, va, Word(bytes, va) ^ 0x10000);
            var exe = FromBytes(bytes, "check");
            Assert.That(exe.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.Unknown), $"0x{va:X8}");
            Assert.That(detail, Does.Contain($"0x{va:X8}"));
            Assert.That(exe.WisdomCharismaCantGoIn(), Is.EqualTo(detail));
        }

        // the Corrosive patch's jump at the power's start is fine (its wrapper keeps the game's frame)
        var corrosive = (byte[])_stockBytes.Clone();
        SetWord(corrosive, 0x00174098, WisdomCharismaPatch.CorrosivePowerJump);
        Assert.That(FromBytes(corrosive, "corrosive-jump").GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.Off));
    }

    [Test]
    public void SomethingElseInItsStretchesKeepsItOut()
    {
        foreach (var (start, _) in WisdomCharismaPatch.Stretches)
        {
            var bytes = (byte[])_stockBytes.Clone();
            SetWord(bytes, start + 8, 0x27BDFFF0); // another patch's code (addiu sp, sp, -16)
            var exe = FromBytes(bytes, "stretch");
            Assert.That(exe.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.Unknown));
            Assert.That(detail, Does.Contain($"0x{start:X8}"));
            Assert.That(() => exe.SetWisdomCharisma(true), Throws.InvalidOperationException);
            Assert.That(SaveAndReopen(exe, "stretch-saved").Bytes, Is.EqualTo(bytes), "nothing written");
        }
    }

    [Test]
    public void ATestBuildsTripwiresAreFree()
    {
        // featpatch.py's test builds (Pete's ADRIANNA26 one among them) fill free stretches with 'j 0x0A0nn000; nop'
        var bytes = (byte[])_stockBytes.Clone();
        var n = 0u;
        foreach (var (start, end) in WisdomCharismaPatch.Stretches)
        {
            for (var va = start; va < end; va += 8)
            {
                SetWord(bytes, va, MiniBeholderPatch.TripwireBase + MiniBeholderPatch.TripwireStep * (82 + n));
                if (va + 4 < end) SetWord(bytes, va + 4, 0);
            }

            n++;
        }

        var exe = FromBytes(bytes, "tripwires");
        Assert.That(exe.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.Off), detail);
        exe.SetWisdomCharisma(true);
        var (saved, savedBytes) = SaveAndReopen(exe, "tripwires-in");
        Assert.That(saved.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        Assert.That(OnlyWichDiffers(savedBytes, _stockBytes), Is.True);
        saved.SetWisdomCharisma(false);
        Assert.That(SaveAndReopen(saved, "tripwires-out").Bytes, Is.EqualTo(_stockBytes), "the game's own code back in its stretches");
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
        foreach (var (start, end) in WisdomCharismaPatch.Stretches)
            Assert.That(featsBytes[(start - FileOffset)..(end - FileOffset)], Is.EqualTo(_stockBytes[(start - FileOffset)..(end - FileOffset)]),
                $"the feats leave 0x{start:X8} free");
        feats.SetWisdomCharisma(true);
        var (both, bothBytes) = SaveAndReopen(feats, "feats-wich");
        Assert.That(both.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        Assert.That(both.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.On));
        Assert.That(OnlyWichDiffers(bothBytes, featsBytes), Is.True);

        // the patch, then the feats: the same file
        var wichFirst = Stock();
        wichFirst.SetWisdomCharisma(true);
        var (wich, _) = SaveAndReopen(wichFirst, "wich");
        Assert.That(wich.GetBorrowedSpellsState(out var detail), Is.EqualTo(BorrowedSpellsState.Off), detail);
        wich.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
        var (both2, both2Bytes) = SaveAndReopen(wich, "wich-feats");
        Assert.That(both2Bytes, Is.EqualTo(bothBytes));

        // the feats out: the patch stays
        both2.RemoveBorrowedSpells();
        var (wichAgain, wichAgainBytes) = SaveAndReopen(both2, "wich-again");
        Assert.That(Md5(wichAgainBytes), Is.EqualTo(StockWithPatchMd5));
        Assert.That(wichAgain.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));

        // the patch out: the feats stay
        both.SetWisdomCharisma(false);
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
            exe.SetBorrowedSpells(AllSpells(), FeatPatch.EnemyAiParts);
            exe.SetDifficultyScaling(BgdaExecutable.StockDifficulty());
        }

        // the others first, then the patch
        var first = Stock();
        AllTheOthers(first);
        var (others, othersBytes) = SaveAndReopen(first, "others");
        Assert.That(others.GetWisdomCharismaState(out var detail), Is.EqualTo(WisdomCharismaState.Off), detail);
        var states = States(others);
        others.SetWisdomCharisma(true);
        var (wichLast, wichLastBytes) = SaveAndReopen(others, "others-wich");
        Assert.That(wichLast.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        Assert.That(States(wichLast), Is.EqualTo(states), "the other patches are as they were");
        Assert.That(OnlyWichDiffers(wichLastBytes, othersBytes), Is.True);

        // the patch first, then the others: the same file
        var second = Stock();
        second.SetWisdomCharisma(true);
        AllTheOthers(second);
        var (wichFirst, wichFirstBytes) = SaveAndReopen(second, "wich-others");
        Assert.That(wichFirst.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        Assert.That(wichFirstBytes, Is.EqualTo(wichLastBytes));

        // the mini beholders and Corrosive out and in again keep it
        wichFirst.SetMiniBeholders(false);
        wichFirst.RemoveCorrosive();
        Assert.That(wichFirst.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        wichFirst.SetMiniBeholders(true);
        wichFirst.SetCorrosive(CorrosiveSettings.Default);
        Assert.That(SaveAndReopen(wichFirst, "wich-others-again").Bytes, Is.EqualTo(wichLastBytes));

        // three players off and on again keep it
        wichFirst.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>());
        wichFirst.DisableThreePlayers();
        Assert.That(wichFirst.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        wichFirst.EnableThreePlayers();
        Assert.That(wichFirst.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));

        // taking it out leaves the others' file
        wichLast.SetWisdomCharisma(false);
        Assert.That(SaveAndReopen(wichLast, "others-again").Bytes, Is.EqualTo(othersBytes));
    }

    private static string States(BgdaExecutable exe) => string.Join(", ",
        exe.GetThreePlayerState(), exe.GetHudLayoutState(), exe.GetCorrosiveState(), exe.GetGlowStylesState(),
        exe.GetItemPropFixState(), exe.GetMiniBeholdersState(), exe.GetBorrowedSpellsState(), exe.GetDifficultyState());

    // ─────────────────────────────── the modifiers ───────────────────────────────

    [Test]
    public void TheItemTextWordsSetTheBits()
    {
        var items = Stock().GetItems();
        Assert.That(ItemBits.Keywords["wisdom"], Is.EqualTo(61));
        Assert.That(ItemBits.Keywords["charisma"], Is.EqualTo(62));
        var ring = ItemText.Parse("ring+2+wisdom", items);
        Assert.That(ring.IsValid, Is.True, string.Join(" ", ring.Problems));
        Assert.That(ring.Flags & WisdomCharisma.Bits, Is.EqualTo(Wis));
        Assert.That(ItemBits.Enchantment(ring.Flags), Is.EqualTo(2));
        var amulet = ItemText.Parse("amulet+charisma+wisdom+1", items);
        Assert.That(amulet.Flags & WisdomCharisma.Bits, Is.EqualTo(Wis | Cha));
        Assert.That(ItemText.Parse("ring+Wisdom", items).IsValid, Is.False, "the game's words are lower case");
    }

    [Test]
    public void TheyAreListedWithTheOtherStats()
    {
        var names = ItemBits.Modifiers.Select(b => b.Name).ToList();
        var at = names.IndexOf("of Intellect");
        Assert.That(names.Skip(at).Take(4), Is.EqualTo(new[] { "of Intellect", "of Wisdom", "of Charisma", "of Regeneration" }));
        Assert.That(ItemBits.All.Select(b => b.Bit), Is.Ordered, "ItemBits.All stays in bit order");
        Assert.That(ItemBits.Get(61).Kind, Is.EqualTo(ItemBitKind.Modifier));
        Assert.That(ItemBits.Get(62).TextKey, Is.EqualTo("it_charisma"));
        Assert.That(ItemBits.Get(63).Kind, Is.EqualTo(ItemBitKind.Unknown));
    }

    [Test]
    public void PowerAndValueAreThoseOfTheOtherStats()
    {
        var items = Stock().GetItems();
        var ring = items.First(i => i.Name == "ring");
        var amulet = items.First(i => i.Name == "amulet");
        var sword = items.First(i => i.Name == "longsword");
        var potion = items.First(i => i.Name == "healingpotion");
        const ulong regen = 1UL << ItemBits.Regeneration, rejuv = 1UL << ItemBits.Rejuvenation;
        var statBits = Enumerable.Range(32, 6).Aggregate(0UL, (m, b) => m | 1UL << b);
        foreach (var n in new ulong[] { 0, 1, 2, 5, 15 })
        {
            foreach (var extra in new[] { 1UL << ItemBits.Dexterity, 1UL << ItemBits.Fire, 0UL })
            {
                var f = n | extra;
                // the power: +N each, as of Regeneration and of Rejuvenation (the test_wich.py emulation's check)
                Assert.That(ItemFormulas.Power(f | Wis), Is.EqualTo(ItemFormulas.Power(f | regen)));
                Assert.That(ItemFormulas.Power(f | Cha), Is.EqualTo(ItemFormulas.Power(f | rejuv)));
                Assert.That(ItemFormulas.Power(f | Wis | Cha), Is.EqualTo(ItemFormulas.Power(f | regen | rejuv)));
                // a ring or amulet: of Intellect's factor, whatever stat it has besides
                foreach (var jewel in new[] { ring, amulet })
                {
                    Assert.That(ItemFormulas.Value(jewel, 1, f | Wis), Is.EqualTo(ItemFormulas.Value(jewel, 1, (f & ~statBits) | 1UL << ItemBits.Intelligence)));
                    Assert.That(ItemFormulas.Value(jewel, 1, f | Cha), Is.EqualTo(ItemFormulas.Value(jewel, 1, (f & ~statBits) | 1UL << ItemBits.Intelligence)));
                }

                // a weapon's value ignores them, a potion's follows its power
                Assert.That(ItemFormulas.Value(sword, 1, f | Wis | Cha), Is.EqualTo(ItemFormulas.Value(sword, 1, f)));
                Assert.That(ItemFormulas.Value(potion, 1, f | Wis), Is.EqualTo(ItemFormulas.Value(potion, 1, f | regen)));
            }
        }
    }

    [Test]
    public void AnItemWithAModifierNeedsThePatch()
    {
        var exe = Stock();
        var ring = exe.GetItems().First(i => i.Name == "ring");
        ring.Flags |= Wis;
        var edits = new ItemEdits();
        edits.Items.Add(ring);
        var e = Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(edits));
        Assert.That(e!.Message, Does.Contain("ring"));
        Assert.That(e.Message, Does.Contain("Wisdom & Charisma patch"));
        Assert.That(SaveAndReopen(exe, "refused").Bytes, Is.EqualTo(_stockBytes), "nothing changed");

        edits.WisdomCharisma = true;
        exe.ApplyItemEdits(edits);
        Assert.That(exe.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));
        Assert.That(exe.WisdomCharismaUses()[0], Is.EqualTo($"item {ring.Index} (ring)"));

        Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(new ItemEdits { WisdomCharisma = false })); // the ring still has it
        Assert.That(exe.GetWisdomCharismaState(), Is.EqualTo(WisdomCharismaState.On));

        ring.Flags &= ~WisdomCharisma.Bits;
        var off = new ItemEdits { WisdomCharisma = false };
        off.Items.Add(ring);
        exe.ApplyItemEdits(off);
        Assert.That(SaveAndReopen(exe, "both-out").Bytes, Is.EqualTo(_stockBytes), "the modifier off and the patch out in one go");
    }

    [Test]
    public void ShopsAndLootListsCanUseThem()
    {
        var exe = Stock();
        var entry = exe.GetShopEntries().First(s => s.List == ItemCategory.Other && s.AnyText);
        var shop = new ItemEdits();
        shop.ShopTexts[entry.Number] = "ring+2+charisma";
        Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(shop));

        var loot = exe.GetLootModifiers(LootModifierList.RingsAndAmulets);
        loot[0] = Wis;
        var lootEdits = new ItemEdits();
        lootEdits.Loot[LootModifierList.RingsAndAmulets] = loot;
        Assert.Throws<ArgumentException>(() => exe.ApplyItemEdits(lootEdits));

        lootEdits.ShopTexts[entry.Number] = "ring+2+charisma";
        lootEdits.WisdomCharisma = true;
        exe.ApplyItemEdits(lootEdits);
        var (reopened, _) = SaveAndReopen(exe, "shop-loot");
        Assert.That(reopened.HasWisdomCharisma, Is.True);
        Assert.That(reopened.GetLootModifiers(LootModifierList.RingsAndAmulets)[0], Is.EqualTo(Wis));
        Assert.That(reopened.WisdomCharismaUses(), Has.Count.EqualTo(2));
        Assert.That(reopened.WisdomCharismaUses()[1], Does.Contain("RingsAndAmulets"));
    }

    [Test]
    public void TheItemPropCheckSaysWhenTheWordsAreSkipped()
    {
        var exe = Stock();
        exe.SetItemPropFix(true);
        var check = exe.CheckItemProp(new[] { "item=ring+1+wisdom" });
        Assert.That(check.Problems.Any(p => p.Contains("Wisdom & Charisma patch")), Is.True);
        exe.SetWisdomCharisma(true);
        Assert.That(exe.CheckItemProp(new[] { "item=ring+1+wisdom" }).Problems, Is.Empty);
    }

    [Test]
    public void TheNamesGoInAndComeOutOfGtext()
    {
        var gtext = Path.Combine(Path.GetDirectoryName(_stockPath)!, "GTEXT.LMP");
        if (!File.Exists(gtext)) Assert.Ignore("Test_files/GTEXT.LMP is not present.");
        var original = File.ReadAllBytes(gtext);
        var text = GameText.Read(original);
        Assert.That(WisdomCharisma.HasAnyName(text), Is.False, "the game has none");
        WisdomCharisma.AddNames(text);
        var saved = GameText.Read(text.ToArray());
        Assert.That(WisdomCharisma.HasNames(saved), Is.True);
        Assert.That(saved.Get("it_wisdom", 0), Is.EqualTo("of Wisdom"));
        Assert.That(saved.Get("it_charisma", 2), Is.EqualTo("des Charismas"));
        Assert.That(saved.Get("it_wisdom", 4), Is.EqualTo("de Sabiduría"));
        WisdomCharisma.RemoveNames(saved);
        Assert.That(saved.ToArray(), Is.EqualTo(original), "as it was");
    }

    // ─────────────────────────────── the English name ───────────────────────────────

    /// <summary>GTEXT.LMP's English texts the names below use.</summary>
    private static readonly Dictionary<string, string> English = new()
    {
        ["it_keen"] = "Keen", ["it_elven"] = "Elven", ["it_jeweled"] = "Jeweled", ["it_flaming"] = "Flaming", ["it_flameburst"] = "Flaming Burst",
        ["it_frost"] = "Frost", ["it_frostburst"] = "Icy Burst", ["it_shock"] = "Shock", ["it_shockburst"] = "Shocking Burst",
        ["it_wounding"] = "Wounding", ["it_serrated"] = "Serrated", ["it_spiked"] = "Spiked", ["it_fine"] = "Fine", ["it_rusty"] = "Rusty",
        ["it_worn"] = "Worn", ["it_masterwork"] = "Masterwork", ["it_adamantine"] = "Adamantine", ["it_oak"] = "Oak", ["it_mithral"] = "Mithral",
        ["it_darkwood"] = "Darkwood", ["it_speed"] = "of Speed", ["it_superhaste"] = "of Super Haste", ["it_disruption"] = "of Disruption",
        ["it_defense"] = "of Defence", ["it_protection"] = "of Protection", ["it_dexterity"] = "of Dexterity",
        ["it_constitution"] = "of Constitution", ["it_strength"] = "of Strength", ["it_intellect"] = "of Intellect",
        ["it_health"] = "of Regeneration", ["it_mana"] = "of Rejuvenation", ["ring_name"] = "Ring", ["amulet_name"] = "Amulet",
        ["warhammer_name"] = "Warhammer", ["morningstar_name"] = "Morning Star", ["handaxe_name"] = "Handaxe",
        ["icing_name"] = "Icingdeath (+3 Frost Scimitar)", ["hplateboots_name"] = "Half Plate Boots"
    };

    /// <summary>
    /// Names the game's own code gives (gen_names.py: FUN_001719E0 in English on ADRIANNA26 with the Corrosive and the Wisdom &amp;
    /// Charisma patches, GTEXT.LMP without their names): the record (its name and attack type) and the item's bits.
    /// </summary>
    [TestCase("ring", 0, 0x6010148210008048UL, "Elven Frost Fine Worn Darkwood Ring of Constitution NF:it_wisdom NF:it_charisma +8")]
    [TestCase("amulet", 0, 0x200810000C00800DUL, "Elven Worn Amulet NF:it_wisdom +13")]
    [TestCase("warhammer", 1, 0x0602480009090002UL, "Warhammer")]
    [TestCase("morningstar", 1, 0x0100090000010000UL, "Spiked Morning Star")]
    [TestCase("handaxe", 8, 0x4100090010898400UL, "Keen Elven Serrated Handaxe of Super Haste NF:it_charisma")]
    [TestCase("icing", 8, 0x0000080021040041UL, "Icingdeath (+3 Frost Scimitar)")]
    [TestCase("hplateboots", 0, 0x78011FFF80A0FFF0UL,
        "Keen Elven Jeweled Flaming Flaming Burst Frost Icy Burst Shock Shocking Burst Wounding Serrated Fine Rusty Masterwork Adamantine " +
        "Mithral Half Plate Boots of Speed of Super Haste of Disruption of Defence of Protection of Dexterity of Constitution of Strength " +
        "of Intellect of Regeneration NF:it_wisdom NF:it_charisma of Rejuvenation NF:it_corrosive NF:it_corrosiveburs")]
    public void TheEnglishNameIsTheGames(string name, int damageType, ulong flags, string expected)
    {
        var item = new GameItem { Name = name, DamageType = damageType };
        Assert.That(ItemNames.English(item, flags, k => English.TryGetValue(k, out var t) ? t : null), Is.EqualTo(expected));
    }

    [Test]
    public void WithTheNamesInARingIsOfWisdom()
    {
        var ring = new GameItem { Name = "ring" };
        string? Text(string key) => English.TryGetValue(key, out var t) ? t : WisdomCharisma.English(key);
        Assert.That(ItemNames.English(ring, Wis | 2, Text), Is.EqualTo("Ring of Wisdom +2"));
        Assert.That(ItemNames.English(ring, (1UL << ItemBits.Dexterity) | Cha | 1UL << ItemBits.Rejuvenation | 1, Text),
            Is.EqualTo("Ring of Dexterity of Charisma of Rejuvenation +1"));
        Assert.That(ItemNames.English(ring, Wis | Cha | 5 | 1UL << ItemBits.UniqueName, Text), Is.EqualTo("Ring"), "own name: the name alone");
    }
}
