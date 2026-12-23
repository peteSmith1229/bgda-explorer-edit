// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.WisdomCharisma.cs
//
// of Wisdom and of Charisma (SLES_506.72, PAL): two item modifiers on property bits 61 and 62, which no
// item of the game uses. The game has the two stats (a hero's Wisdom at +0x94 and Charisma at +0xA0 of
// the player record, rolled at +0x64 and +0x70) and uses them, but no item raises them: the stat
// recompute (FUN_00167390) adds an item's bonus only for of Strength, of Intellect, of Dexterity and of
// Constitution. The patch written here is wichpatch.py version 1, byte for byte (BgdaWisdomCharismaPatch.cs):
//   - the stats: an equipped item with bit 61 adds its bonus (FUN_00178A88) to Wisdom, with bit 62 to
//     Charisma, as of Dexterity does to Dexterity. Wisdom gives 3% more experience for every point above
//     the rolled score (FUN_0017B3A0), Charisma 5% better shop prices (FUN_00175AD8), as the stats screen says;
//   - item text: "wisdom" and "charisma" set the bits (the parser FUN_00174B48);
//   - the name: " " and it_wisdom / it_charisma in the name's gender, just before of Rejuvenation's word, in
//     all four language paths of FUN_001719E0 ("Ring of Wisdom +2"). The names in five languages go in
//     GTEXT.LMP (WisdomCharisma.AddNames); without them the game shows NF:it_wisdom;
//   - the value of a ring or amulet: of Intellect's factor (1.3); the power: +N each, as the other stats.
// Tested by running the game's own code with and without it (test_wich.py: the parser, the naming in five
// languages, the value, the power and the stat recompute, on the stock executable, ADRIANNA26 with the
// Corrosive patch and the feats patch, and a mini beholder build; mutants_wich.py: 17 broken versions caught).
//
// WHERE IT GOES. Four of the feats patch's pool stretches that version 26 leaves free (0x001FF158,
// 0x00209038, 0x002097E8 and 0x0020A534), game code nothing runs, and ten hook words. The feats patch
// leaves the stretches alone while this is in (PoolIsGame, RestorePool), so either can be put in or taken
// out with the other in; later feats versions must keep them free. The Corrosive patch's hooks are
// elsewhere: either can be in with the other.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has the Wisdom &amp; Charisma patch.</summary>
public enum WisdomCharismaState
{
    /// <summary>Not in; it can be put in.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it.</summary>
    On,

    /// <summary>Something else is where the patch goes, or the code it relies on isn't the game's: it can't be used.</summary>
    Unknown
}

/// <summary>of Wisdom and of Charisma: their property bits and their names in GTEXT.LMP.</summary>
public static class WisdomCharisma
{
    /// <summary>Bits 61 (of Wisdom) and 62 (of Charisma).</summary>
    public const ulong Bits = 1UL << ItemBits.Wisdom | 1UL << ItemBits.Charisma;

    /// <summary>The value factor of a ring or amulet with either: of Intellect's.</summary>
    public const float ValueFactor = WisdomCharismaPatch.Factor;

    /// <summary>True when <paramref name="flags"/> has of Wisdom or of Charisma.</summary>
    public static bool Uses(ulong flags) => (flags & Bits) != 0;

    /// <summary>
    /// The names in each language of GTEXT.LMP (0 English ... 4 Spanish), worded like the game's of Strength and of Intellect
    /// in each. The game asks for the key in the item name's gender first (_m/_f, then _M/_F) and then the key itself, which
    /// these are: the words don't change with the gender, as theirs don't.
    /// </summary>
    public static IReadOnlyList<(int Language, string Key, string Text)> Names { get; } = new[]
    {
        (0, "it_wisdom", "of Wisdom"), (0, "it_charisma", "of Charisma"),
        (1, "it_wisdom", "de sagesse"), (1, "it_charisma", "de charisme"),
        (2, "it_wisdom", "der Weisheit"), (2, "it_charisma", "des Charismas"),
        (3, "it_wisdom", "di Saggezza"), (3, "it_charisma", "di Carisma"),
        (4, "it_wisdom", "de Sabiduría"), (4, "it_charisma", "de Carisma")
    };

    /// <summary>True when <paramref name="text"/> has every one of <see cref="Names"/> as written here.</summary>
    public static bool HasNames(GameText text) => Names.All(n => text.Get(n.Key, n.Language) == n.Text);

    /// <summary>True when <paramref name="text"/> has any of their keys.</summary>
    public static bool HasAnyName(GameText text) => Names.Any(n => text.Get(n.Key, n.Language) != null);

    /// <summary>Puts <see cref="Names"/> in <paramref name="text"/> (a key it has already is changed in place, a new one goes at the end).</summary>
    public static void AddNames(GameText text)
    {
        foreach (var (language, key, name) in Names) text.SetLanguageText(language, key, name);
    }

    /// <summary>Takes the keys of <see cref="Names"/> out of <paramref name="text"/>.</summary>
    public static void RemoveNames(GameText text)
    {
        foreach (var (language, key, _) in Names) text.RemoveLanguageText(language, key);
    }

    /// <summary>The English name of <paramref name="key"/> (it_wisdom or it_charisma), or null for any other key.</summary>
    public static string? English(string key) => Names.FirstOrDefault(n => n.Language == 0 && n.Key == key).Text;
}

public partial class BgdaExecutable
{
    /// <summary>The version of the Wisdom &amp; Charisma patch WorldExplorer writes.</summary>
    public const int WisdomCharismaVersion = WisdomCharismaPatch.Version;

    /// <summary>The bytes of the feats pool kept for it (its four stretches).</summary>
    public static int WisdomCharismaBytes => WisdomCharismaPatch.Stretches.Sum(s => s.End - s.Start);

    private static readonly Lazy<(int Va, byte[] Bytes)[]> WichCode =
        new(() => WisdomCharismaPatch.Code.Select(c => (c.Va, Convert.FromBase64String(c.Base64))).ToArray());

    private static readonly Lazy<byte[]> WichData = new(() => Convert.FromBase64String(WisdomCharismaPatch.DataBase64));

    private static readonly byte[] WichMark = Encoding.ASCII.GetBytes(WisdomCharismaPatch.Mark);

    private bool WichFits =>
        WisdomCharismaPatch.Stretches.All(s => FileOffset(s.End) <= _data.Length) &&
        WisdomCharismaPatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length) &&
        WisdomCharismaPatch.Checks.All(c => FileOffset(c.Va) + 4 <= _data.Length);

    /// <summary>
    /// Whether the Wisdom &amp; Charisma patch is in: Off, On or Unknown; <paramref name="detail"/> says what was found, in a
    /// sentence.
    /// </summary>
    public WisdomCharismaState GetWisdomCharismaState(out string detail)
    {
        if (NotOnUs("Wisdom & Charisma isn't converted") is { } us)
        {
            detail = us;
            return WisdomCharismaState.Unknown;
        }

        if (!WichFits)
        {
            detail = "The file is too short to be this game's executable.";
            return WisdomCharismaState.Unknown;
        }

        var marked = BytesAre(WisdomCharismaPatch.DataVa, WichMark);
        var hooks = WisdomCharismaPatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && WisdomCharismaPatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            if (WisdomCharismaProblem() is { } problem)
            {
                detail = problem;
                return WisdomCharismaState.Unknown;
            }

            detail = "No Wisdom & Charisma patch: it goes in when the executable is saved with of Wisdom or of Charisma in use.";
            return WisdomCharismaState.Off;
        }

        if (marked)
        {
            var version = ReadU32(FileOffset(WisdomCharismaPatch.DataVa) + WisdomCharismaPatch.VersionAt);
            if (version == WisdomCharismaPatch.Version &&
                WisdomCharismaPatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                WichCode.Value.All(c => BytesAre(c.Va, c.Bytes)) && BytesAre(WisdomCharismaPatch.DataVa, WichData.Value) &&
                WichChecksProblem() == null)
            {
                detail = $"The Wisdom & Charisma patch (version {version}) is in: of Wisdom and of Charisma raise the stats, and item text " +
                         "can use +wisdom and +charisma. It works with or without three players, Corrosive and the other cards.";
                return WisdomCharismaState.On;
            }

            detail = version == WisdomCharismaPatch.Version
                ? "The executable has the Wisdom & Charisma patch's mark, but its code or hooks aren't what WorldExplorer writes: it leaves them alone."
                : $"The Wisdom & Charisma patch in the executable is version {version}, which WorldExplorer doesn't know.";
            return WisdomCharismaState.Unknown;
        }

        var odd = WisdomCharismaPatch.Hooks.Where((h, i) => hooks[i] != h.Game).First();
        detail = $"The game's code at 0x{odd.Va:X8} ({odd.What}), where the Wisdom & Charisma patch hooks in, has been changed by " +
                 "something else, so WorldExplorer leaves it alone.";
        return WisdomCharismaState.Unknown;
    }

    public WisdomCharismaState GetWisdomCharismaState() => GetWisdomCharismaState(out _);

    /// <summary>True when the Wisdom &amp; Charisma patch is in, as WorldExplorer writes it.</summary>
    public bool HasWisdomCharisma => GetWisdomCharismaState() == WisdomCharismaState.On;

    /// <summary>Why of Wisdom and of Charisma can't be used with this executable, or null (the patch is in, or can be put in).</summary>
    public string? WisdomCharismaCantGoIn()
    {
        if (ItemsProblem() is { } items) return items;
        return GetWisdomCharismaState(out var detail) == WisdomCharismaState.Unknown ? detail : null;
    }

    /// <summary>The first instruction or string the code relies on (besides the hooks) that isn't the game's, or null.</summary>
    private string? WichChecksProblem()
    {
        foreach (var (va, word) in WisdomCharismaPatch.Checks)
        {
            var w = ReadU32(FileOffset(va));
            if (w != word && !(va == 0x00174098 && w == WisdomCharismaPatch.CorrosivePowerJump))
                return $"The game's code at 0x{va:X8}, which the Wisdom & Charisma patch relies on, has been changed by another patch.";
        }

        foreach (var (va, text) in WisdomCharismaPatch.Strings)
        {
            if (!BytesAre(va, Encoding.ASCII.GetBytes(text + "\0")))
                return $"\"{text}\" isn't at 0x{va:X8}, where the Wisdom & Charisma patch expects the game's.";
        }

        return null;
    }

    /// <summary>Why the patch can't go into this file (which hasn't got it, its hooks the game's), or null when it can.</summary>
    private string? WisdomCharismaProblem()
    {
        if (WichChecksProblem() is { } changed) return changed;
        // the game's own segment loads the stretches (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        var last = WisdomCharismaPatch.Stretches.Max(s => s.End);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(last))
            return "The executable's first program header isn't the game's.";
        foreach (var (start, end) in WisdomCharismaPatch.Stretches)
        {
            if (!PoolStretchFree(start, end))
                return $"The unused game code at 0x{start:X8}-0x{end - 1:X8}, where the Wisdom & Charisma patch goes, holds something " +
                       "else: another patch uses it.";
        }

        return null;
    }

    /// <summary>
    /// Something of the Wisdom &amp; Charisma patch is in (a hook isn't the game's word, or its mark is there): the feats patch then
    /// leaves its stretches alone, so their code never goes from under a hook.
    /// </summary>
    private bool WichKeepsStretches() =>
        WichFits && (WisdomCharismaPatch.Hooks.Any(h => ReadU32(FileOffset(h.Va)) != h.Game) || BytesAre(WisdomCharismaPatch.DataVa, WichMark));

    /// <summary>The stretch of the feats pool starting at <paramref name="start"/> is one of the Wisdom &amp; Charisma patch's.</summary>
    private static bool IsWichStretch(int start) => WisdomCharismaPatch.Stretches.Any(s => s.Start == start);

    /// <summary>
    /// Puts the Wisdom &amp; Charisma patch in or takes it out (the game's words back at its hooks and the game's own code back in its
    /// stretches). Throws <see cref="InvalidOperationException"/> when the file is <see cref="WisdomCharismaState.Unknown"/>.
    /// </summary>
    public void SetWisdomCharisma(bool on)
    {
        RequireItems();
        var state = GetWisdomCharismaState(out var detail);
        if (state == WisdomCharismaState.Unknown)
            throw new InvalidOperationException("The Wisdom & Charisma patch can't be " + (on ? "put in: " : "taken out: ") + detail);
        if (!on)
        {
            if (state == WisdomCharismaState.On) RemoveWich();
            return;
        }

        if (state == WisdomCharismaState.On) return;
        foreach (var (va, bytes) in WichCode.Value) bytes.CopyTo(_data, FileOffset(va));
        WichData.Value.CopyTo(_data, FileOffset(WisdomCharismaPatch.DataVa));
        foreach (var (va, _, patched, _) in WisdomCharismaPatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>Takes the Wisdom &amp; Charisma patch out (Off does nothing).</summary>
    public void RemoveWisdomCharisma() => SetWisdomCharisma(false);

    private void RemoveWich()
    {
        foreach (var (va, game, _, _) in WisdomCharismaPatch.Hooks) WriteU32(FileOffset(va), game);
        foreach (var (start, end) in WisdomCharismaPatch.Stretches) PoolOriginal(start, end).CopyTo(_data.AsSpan(FileOffset(start)));
    }

    // ═══════════════════════════════ what uses it ═══════════════════════════════

    /// <summary>
    /// What in this executable has of Wisdom or of Charisma: item records, shop entries (the game's and extra items) and
    /// random-loot lists, in a few words each (empty when nothing does). Levels, scripts and starting kits name items too, but they aren't in the executable.
    /// </summary>
    public List<string> WisdomCharismaUses()
    {
        var list = new List<string>();
        if (ItemsProblem() != null) return list;
        var items = GetItems();
        foreach (var item in items.Where(i => WisdomCharisma.Uses(i.Flags))) list.Add($"item {item.Index} ({item.Name})");
        if (ShopsProblem() == null)
        {
            foreach (var e in GetShopEntries())
            {
                if (WisdomCharisma.Uses(ItemText.Parse(e.Text, items).Flags)) list.Add($"{ShopStockName(e.Stock)} ({e.Text})");
            }
        }

        foreach (var (where, text) in ShopExtraTexts())
        {
            if (WisdomCharisma.Uses(ItemText.Parse(text, items).Flags)) list.Add($"extra item {text} ({where})");
        }

        foreach (var (lootList, _, _) in LootLists)
        {
            if (GetLootModifiers(lootList).Any(WisdomCharisma.Uses)) list.Add($"the {lootList} loot list");
        }

        return list;
    }

    /// <summary>Throws <see cref="ArgumentException"/> when something has of Wisdom or of Charisma but the patch isn't in.</summary>
    private void CheckWisdomCharismaUse()
    {
        if (GetWisdomCharismaState() == WisdomCharismaState.On) return;
        if (WisdomCharismaUses() is { Count: > 0 } uses)
        {
            throw new ArgumentException($"{char.ToUpperInvariant(uses[0][0])}{uses[0][1..]} has of Wisdom or of Charisma, which need the " +
                                        "Wisdom & Charisma patch: put it in (Wisdom & Charisma page) or take the modifier off.");
        }
    }
}
