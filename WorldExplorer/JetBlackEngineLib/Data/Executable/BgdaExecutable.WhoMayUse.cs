// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.WhoMayUse.cs
//
// Who may use it (SLES_506.72, PAL): an item only some heroes can equip, such as a robe for the Sorceress
// alone. The game has no such setting: the only item it keeps from a hero is the Sorceress's big weapon
// (halberds, two-handed swords and axes) and anything but Drizzt's own blades for Drizzt, written into the
// equip function. The patch written here is onlypatch.py version 1, byte for byte (BgdaWhoMayUsePatch.cs):
//   - the item record's byte +0x1B, padding the game never reads (zero in every record), is a mask of the
//     heroes who may use the item: bit 0 the Archer (class 0), bit 1 the Sorceress (1), bit 2 the Fighter (2),
//     bit 3 Drizzt (3). 0 is anyone, so every item of the game stays as it is;
//   - equipping (FUN_0016C908, hooked at 0x0016C958): a hero the mask leaves out is refused as the game refuses
//     the Sorceress a big weapon, with the "can't do" sound, and a box titled "Cannot Equip" saying "The Archer
//     cannot use this item." (NotFor0 ... NotFor3 in GTEXT.LMP, by the refused hero's class). The game's own
//     rules still apply after it;
//   - the inventory and shop lists (FUN_00175AD8, hooked at 0x001764B4): such an item has the red row the game
//     gives the Sorceress's big weapons.
// Tested by running the game's own code with and without it (test_only.py: the equip function for every hero in
// each player, with seven items and seven masks, against the unpatched game; the list's row colours; on the stock
// executable and the cat-test2 builds, plain and ADRIANNA26).
//
// WHERE IT GOES. The feats patch's pool stretch 0x0020D70C-0x0020D7E8 (game code nothing runs), which version 26,
// the mini beholders and Wisdom & Charisma leave free, and two hook words. The feats patch leaves the stretch alone
// while this is in (PoolIsGame, RestorePool), so either can be put in or taken out with the other in; later feats
// versions must keep it free.
//
// A save keeps what a hero wears: one made before a mask was set loads with the item still worn. Only putting it
// on again is refused. The new hero's starting kit (FUN_00163060) equips clothesbody, clothesboots and
// clothesgloves (the Archer, the Sorceress and the Fighter) and drizztchain (Drizzt) through the same function:
// a mask that leaves out a hero who starts in one of them refuses it at a new game (WhoMayUse.StartingGear).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has the "who may use it" patch.</summary>
public enum WhoMayUseState
{
    /// <summary>Not in; it can be put in.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it.</summary>
    On,

    /// <summary>Something else is where the patch goes, or the code it relies on isn't the game's: it can't be used.</summary>
    Unknown
}

/// <summary>The heroes who may use an item (the item record's byte +0x1B): a bit for each class. None is anyone.</summary>
[Flags]
public enum Heroes : byte
{
    /// <summary>Anyone: the game's own rules only (every item of the game).</summary>
    Anyone = 0,

    /// <summary>The Human Archer (class 0).</summary>
    Archer = 1,

    /// <summary>The Elven Sorceress (class 1).</summary>
    Sorceress = 2,

    /// <summary>The Dwarven Fighter (class 2).</summary>
    Fighter = 4,

    /// <summary>Drizzt (class 3).</summary>
    Drizzt = 8,

    /// <summary>The four of them: the same as <see cref="Anyone"/>.</summary>
    All = Archer | Sorceress | Fighter | Drizzt
}

/// <summary>Who may use an item: the heroes, the refusal's texts in GTEXT.LMP and the starting kit.</summary>
public static class WhoMayUse
{
    /// <summary>The four heroes in class order, with how the texts name each.</summary>
    public static IReadOnlyList<(Heroes Hero, int Class, string Name)> HeroList { get; } = new[]
    {
        (Heroes.Archer, 0, "the Archer"), (Heroes.Sorceress, 1, "the Sorceress"), (Heroes.Fighter, 2, "the Fighter"),
        (Heroes.Drizzt, 3, "Drizzt")
    };

    /// <summary>True when the hero of <paramref name="heroClass"/> (0-3) may use an item with <paramref name="mask"/>.</summary>
    public static bool Allows(Heroes mask, int heroClass) => mask == Heroes.Anyone || ((int)mask >> heroClass & 1) != 0;

    /// <summary>The mask as WorldExplorer writes it: all four or none ticked is anyone (0).</summary>
    public static Heroes Normalize(Heroes mask) => (mask & Heroes.All) == Heroes.All ? Heroes.Anyone : mask & Heroes.All;

    /// <summary>"anyone", "only the Sorceress", "only the Archer and the Fighter" ...</summary>
    public static string Describe(Heroes mask)
    {
        mask = Normalize(mask);
        if (mask == Heroes.Anyone) return "anyone";
        var names = HeroList.Where(h => (mask & h.Hero) != 0).Select(h => h.Name).ToList();
        return "only " + (names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1]);
    }

    /// <summary>The heroes <paramref name="mask"/> leaves out, as the texts name them ("the Archer and the Fighter").</summary>
    public static string LeftOut(Heroes mask)
    {
        var names = HeroList.Where(h => !Allows(mask, h.Class)).Select(h => h.Name).ToList();
        return names.Count switch
        {
            0 => "nobody",
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1]
        };
    }

    /// <summary>
    /// The refusal's text in each language of GTEXT.LMP (0 English ... 4 Spanish), one key for each hero by class
    /// (NotFor0 the Archer ... NotFor3 Drizzt), worded like the game's own ElfNoBigBody ("The Sorceress cannot use this
    /// weapon type.") with the heroes' names from its menus. The box's title is the game's ElfNoBigTitle ("Cannot Equip").
    /// </summary>
    public static IReadOnlyList<(int Language, string Key, string Text)> Texts { get; } = new[]
    {
        (0, "NotFor0", "The Archer cannot use this item."),
        (0, "NotFor1", "The Sorceress cannot use this item."),
        (0, "NotFor2", "The Fighter cannot use this item."),
        (0, "NotFor3", "Drizzt cannot use this item."),
        (1, "NotFor0", "L'archer ne peut utiliser cet objet."),
        (1, "NotFor1", "L'ensorceleuse ne peut utiliser cet objet."),
        (1, "NotFor2", "Le guerrier ne peut utiliser cet objet."),
        (1, "NotFor3", "Drizzt ne peut utiliser cet objet."),
        (2, "NotFor0", "Der Bogenschütze kann diesen Gegenstand nicht verwenden."),
        (2, "NotFor1", "Die Hexenmeisterin kann diesen Gegenstand nicht verwenden."),
        (2, "NotFor2", "Der Kämpfer kann diesen Gegenstand nicht verwenden."),
        (2, "NotFor3", "Drizzt kann diesen Gegenstand nicht verwenden."),
        (3, "NotFor0", "L'Arciere non può usare questo oggetto."),
        (3, "NotFor1", "La Stregona non può usare questo oggetto."),
        (3, "NotFor2", "Il Guerriero non può usare questo oggetto."),
        (3, "NotFor3", "Drizzt non può usare questo oggetto."),
        (4, "NotFor0", "El arquero no puede utilizar este objeto."),
        (4, "NotFor1", "La hechicera no puede utilizar este objeto."),
        (4, "NotFor2", "El guerrero no puede utilizar este objeto."),
        (4, "NotFor3", "Drizzt no puede utilizar este objeto.")
    };

    /// <summary>The keys of the texts, by class: what the patch's code asks GTEXT.LMP for.</summary>
    public static IReadOnlyList<string> Keys => WhoMayUsePatch.Keys;

    /// <summary>True when <paramref name="text"/> has every one of <see cref="Texts"/> as written here.</summary>
    public static bool HasTexts(GameText text) => Texts.All(t => text.Get(t.Key, t.Language) == t.Text);

    /// <summary>True when <paramref name="text"/> has any of their keys.</summary>
    public static bool HasAnyText(GameText text) => Texts.Any(t => text.Get(t.Key, t.Language) != null);

    /// <summary>Puts <see cref="Texts"/> in <paramref name="text"/> (a key it has already is changed in place, a new one goes at the end).</summary>
    public static void AddTexts(GameText text)
    {
        foreach (var (language, key, words) in Texts) text.SetLanguageText(language, key, words);
    }

    /// <summary>Takes the keys of <see cref="Texts"/> out of <paramref name="text"/>.</summary>
    public static void RemoveTexts(GameText text)
    {
        foreach (var (language, key, _) in Texts) text.RemoveLanguageText(language, key);
    }

    /// <summary>
    /// The items a new hero starts the game wearing (FUN_00163060, through the equip function the patch hooks), and who wears
    /// each: clothes for the Archer, the Sorceress and the Fighter, Drizzt's chain mail for him.
    /// </summary>
    public static IReadOnlyList<(string Item, Heroes Wearers)> StartingGear { get; } = new[]
    {
        ("clothesbody", Heroes.Archer | Heroes.Sorceress | Heroes.Fighter),
        ("clothesboots", Heroes.Archer | Heroes.Sorceress | Heroes.Fighter),
        ("clothesgloves", Heroes.Archer | Heroes.Sorceress | Heroes.Fighter),
        ("drizztchain", Heroes.Drizzt)
    };

    /// <summary>
    /// What goes wrong at a new game when the item called <paramref name="itemName"/> is for <paramref name="mask"/> only: a
    /// hero who starts wearing it is refused it (the box shows and he starts without it); null when nothing does.
    /// </summary>
    public static string? StartingGearProblem(string itemName, Heroes mask)
    {
        var gear = StartingGear.FirstOrDefault(g => g.Item == itemName);
        if (gear.Item == null || mask == Heroes.Anyone) return null;
        var refused = HeroList.Where(h => (gear.Wearers & h.Hero) != 0 && !Allows(mask, h.Class)).Select(h => h.Name).ToList();
        if (refused.Count == 0) return null;
        var who = refused.Count == 1 ? refused[0] : string.Join(", ", refused.Take(refused.Count - 1)) + " and " + refused[^1];
        var one = refused.Count == 1;
        return $"{char.ToUpperInvariant(who[0])}{who[1..]} {(one ? "starts" : "start")} a new game wearing {itemName}, which the game " +
               $"puts on through the same check: the “Cannot Equip” box shows and {(one ? "the hero starts" : "they start")} without it.";
    }

    /// <summary>True when an item of <paramref name="slot"/> can be kept from a hero: everything that is worn or held (not the usable items, which the equip function passes by).</summary>
    public static bool SlotTakesMask(ItemSlot slot) => slot != ItemSlot.Usable;

    /// <summary>
    /// Puts <see cref="Texts"/> in <paramref name="text"/> when the executable has the patch (<paramref name="patchIn"/>) and it lacks
    /// any of them, or takes them out when it hasn't and some are there. True when <paramref name="text"/> changed.
    /// </summary>
    public static bool UpdateTexts(GameText text, bool patchIn)
    {
        if (patchIn)
        {
            if (HasTexts(text)) return false;
            AddTexts(text);
            return true;
        }

        if (!HasAnyText(text)) return false;
        RemoveTexts(text);
        return true;
    }
}

public partial class BgdaExecutable
{
    /// <summary>The version of the "who may use it" patch WorldExplorer writes.</summary>
    public const int WhoMayUseVersion = WhoMayUsePatch.Version;

    /// <summary>The bytes of the feats pool kept for it (one stretch).</summary>
    public const int WhoMayUseBytes = WhoMayUsePatch.End - WhoMayUsePatch.Start;

    /// <summary>The item record's byte that holds the mask.</summary>
    public const int ItemHeroesOffset = WhoMayUsePatch.RecordOffset;

    private static readonly Lazy<byte[]> WhoImage = new(() => Convert.FromBase64String(WhoMayUsePatch.ImageBase64));

    private static readonly byte[] WhoMark = Encoding.ASCII.GetBytes(WhoMayUsePatch.Mark);

    private bool WhoFits =>
        FileOffset(WhoMayUsePatch.End) <= _data.Length &&
        WhoMayUsePatch.Hooks.All(h => FileOffset(h.Va) + 4 <= _data.Length) &&
        WhoMayUsePatch.Checks.All(c => FileOffset(c.Va) + 4 <= _data.Length) &&
        WhoMayUsePatch.Strings.All(s => FileOffset(s.Va) + s.Text.Length + 1 <= _data.Length);

    /// <summary>
    /// Whether the "who may use it" patch is in: Off, On or Unknown; <paramref name="detail"/> says what was found, in a sentence.
    /// </summary>
    public WhoMayUseState GetWhoMayUseState(out string detail)
    {
        if (NotOnUs("\"Who may use it\" isn't converted") is { } us)
        {
            detail = us;
            return WhoMayUseState.Unknown;
        }

        if (!WhoFits)
        {
            detail = "The file is too short to be this game's executable.";
            return WhoMayUseState.Unknown;
        }

        var marked = BytesAre(WhoMayUsePatch.MarkVa, WhoMark);
        var hooks = WhoMayUsePatch.Hooks.Select(h => ReadU32(FileOffset(h.Va))).ToArray();
        if (!marked && WhoMayUsePatch.Hooks.Select((h, i) => hooks[i] == h.Game).All(x => x))
        {
            if (WhoMayUseProblem() is { } problem)
            {
                detail = problem;
                return WhoMayUseState.Unknown;
            }

            detail = "Not in: any hero can equip any item the game's own rules allow. It goes in when the executable is saved " +
                     "with an item that only some heroes may use.";
            return WhoMayUseState.Off;
        }

        if (marked)
        {
            var version = ReadU32(FileOffset(WhoMayUsePatch.MarkVa) + WhoMayUsePatch.VersionAt);
            if (version == WhoMayUsePatch.Version && WhoMayUsePatch.Hooks.Select((h, i) => hooks[i] == h.Patched).All(x => x) &&
                BytesAre(WhoMayUsePatch.Start, WhoImage.Value) && WhoChecksProblem() == null)
            {
                detail = $"In (version {version}): an item can be kept to some of the heroes; the others are refused it with a box, and " +
                         "it shows red in their inventory and the shops. It works with or without three players and the other cards.";
                return WhoMayUseState.On;
            }

            detail = version == WhoMayUsePatch.Version
                ? "The executable has the \"who may use it\" patch's mark, but its code or hooks aren't what WorldExplorer writes: it leaves them alone."
                : $"The \"who may use it\" patch in the executable is version {version}, which WorldExplorer doesn't know.";
            return WhoMayUseState.Unknown;
        }

        var odd = WhoMayUsePatch.Hooks.Where((h, i) => hooks[i] != h.Game).First();
        detail = $"The game's code at 0x{odd.Va:X8} ({odd.What}), where the \"who may use it\" patch hooks in, has been changed by " +
                 "something else, so WorldExplorer leaves it alone.";
        return WhoMayUseState.Unknown;
    }

    public WhoMayUseState GetWhoMayUseState() => GetWhoMayUseState(out _);

    /// <summary>True when the "who may use it" patch is in, as WorldExplorer writes it.</summary>
    public bool HasWhoMayUse => GetWhoMayUseState() == WhoMayUseState.On;

    /// <summary>Why items can't be kept to some heroes with this executable, or null (the patch is in, or can be put in).</summary>
    public string? WhoMayUseCantGoIn()
    {
        if (ItemsProblem() is { } items) return items;
        return GetWhoMayUseState(out var detail) == WhoMayUseState.Unknown ? detail : null;
    }

    /// <summary>The first instruction or string the code relies on (besides the hooks) that isn't the game's, or null.</summary>
    private string? WhoChecksProblem()
    {
        foreach (var (va, word) in WhoMayUsePatch.Checks)
        {
            if (ReadU32(FileOffset(va)) != word)
                return $"The game's code at 0x{va:X8}, which the \"who may use it\" patch relies on, has been changed by another patch.";
        }

        foreach (var (va, text) in WhoMayUsePatch.Strings)
        {
            if (!BytesAre(va, Encoding.ASCII.GetBytes(text + "\0")))
                return $"\"{text}\" isn't at 0x{va:X8}, where the \"who may use it\" patch expects the game's.";
        }

        return null;
    }

    /// <summary>Why the patch can't go into this file (which hasn't got it, its hooks the game's), or null when it can.</summary>
    private string? WhoMayUseProblem()
    {
        if (WhoChecksProblem() is { } changed) return changed;
        // the game's own segment loads the stretch (the first program header: type 1, file 0x1000, address 0x00100000)
        var ph = (int)ReadU32(0x1C);
        if (ph <= 0 || ph + 32 > _data.Length || ReadU32(ph) != 1 || ReadU32(ph + 4) != 0x1000 || ReadU32(ph + 8) != 0x00100000 ||
            ReadU32(ph + 4) + ReadU32(ph + 16) < (uint)FileOffset(WhoMayUsePatch.End))
            return "The executable's first program header isn't the game's.";
        if (!PoolStretchFree(WhoMayUsePatch.Start, WhoMayUsePatch.End))
            return $"The unused game code at 0x{WhoMayUsePatch.Start:X8}-0x{WhoMayUsePatch.End - 1:X8}, where the \"who may use it\" " +
                   "patch goes, holds something else: another patch uses it.";
        return null;
    }

    /// <summary>
    /// Something of the "who may use it" patch is in (a hook isn't the game's word, or its mark is there): the feats patch then
    /// leaves its stretch alone, so its code never goes from under a hook.
    /// </summary>
    private bool WhoKeepsStretch() =>
        WhoFits && (WhoMayUsePatch.Hooks.Any(h => ReadU32(FileOffset(h.Va)) != h.Game) || BytesAre(WhoMayUsePatch.MarkVa, WhoMark));

    /// <summary>The stretch of the feats pool starting at <paramref name="start"/> is the "who may use it" patch's.</summary>
    private static bool IsWhoStretch(int start) => start == WhoMayUsePatch.Start;

    /// <summary>
    /// Puts the "who may use it" patch in or takes it out (the game's words back at its hooks and the game's own code back in
    /// its stretch). Throws <see cref="InvalidOperationException"/> when the file is <see cref="WhoMayUseState.Unknown"/>, or
    /// when it is taken out while an item still has a mask (the game would ignore it).
    /// </summary>
    public void SetWhoMayUse(bool on)
    {
        RequireItems();
        var state = GetWhoMayUseState(out var detail);
        if (state == WhoMayUseState.Unknown)
            throw new InvalidOperationException("The \"who may use it\" patch can't be " + (on ? "put in: " : "taken out: ") + detail);
        if (!on)
        {
            if (state != WhoMayUseState.On) return;
            if (WhoMayUseUses() is { Count: > 0 } uses)
                throw new InvalidOperationException($"The \"who may use it\" patch can't be taken out while {uses[0]} is for some heroes only.");
            foreach (var (va, game, _, _) in WhoMayUsePatch.Hooks) WriteU32(FileOffset(va), game);
            PoolOriginal(WhoMayUsePatch.Start, WhoMayUsePatch.End).CopyTo(_data.AsSpan(FileOffset(WhoMayUsePatch.Start)));
            return;
        }

        if (state == WhoMayUseState.On) return;
        WhoImage.Value.CopyTo(_data, FileOffset(WhoMayUsePatch.Start));
        foreach (var (va, _, patched, _) in WhoMayUsePatch.Hooks) WriteU32(FileOffset(va), patched);
    }

    /// <summary>Takes the "who may use it" patch out (Off does nothing).</summary>
    public void RemoveWhoMayUse() => SetWhoMayUse(false);

    // ═══════════════════════════════ what uses it ═══════════════════════════════

    /// <summary>The items that only some heroes may use, in a few words each ("item 9 (leatherarmor), only the Sorceress").</summary>
    public List<string> WhoMayUseUses()
    {
        var list = new List<string>();
        if (ItemsProblem() != null) return list;
        foreach (var item in GetItems().Where(i => i.UsableBy != Heroes.Anyone))
            list.Add($"item {item.Index} ({item.Name}), {WhoMayUse.Describe(item.UsableBy)}");
        return list;
    }

    /// <summary>Throws <see cref="ArgumentException"/> when an item is for some heroes only but the patch isn't in.</summary>
    private void CheckWhoMayUseUse()
    {
        if (GetWhoMayUseState() == WhoMayUseState.On) return;
        if (WhoMayUseUses() is { Count: > 0 } uses)
        {
            throw new ArgumentException($"{char.ToUpperInvariant(uses[0][0])}{uses[0][1..]}: keeping an item to some heroes needs the " +
                                        "\"who may use it\" patch, which can't be put in: " + (WhoMayUseCantGoIn() ?? "it isn't in."));
        }
    }
}
