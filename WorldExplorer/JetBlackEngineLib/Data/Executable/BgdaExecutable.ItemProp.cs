// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.ItemProp.cs
//
// The ItemProp fix: an item lying in a level is the item its item= property names.
//
// The level's object factory FUN_00121648 builds an ItemProp (0xC0 bytes) with FUN_0011E620(object,
// position, facing, a3 = the object's property list). The constructor reads the first property that
// starts with "item=" from +0x2C and parses its value as item text (FUN_00174B48), or "healingpotion"
// when there is none. But at 0x0011E674 it runs `lw a3, 0x2C(s1)` before calling the base constructor
// FUN_0010B158, which stores a3 at +0x2C: that throws the list away for the object's own +0x2C, still
// zero from the allocator, so every ItemProp is a healing potion. The fix is a nop there: the base
// constructor then keeps the list the factory passed (and registers any callName= as for other
// objects). No level of the game has an ItemProp, so nothing else changes. Confirmed in the game
// (PCSX2, MineCamp, 29 Nov 2026: item=mace+1 became a shortbow, the parser's unknown-name item).
//
// The words round it are checked against the game's: the constructor up to its call of the base
// constructor (nothing there touches a3) and the factory's call, which passes the list in a3.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has the ItemProp fix.</summary>
public enum ItemPropFixState
{
    /// <summary>The game's code: every ItemProp is a healing potion.</summary>
    Off,

    /// <summary>The fix is in: an ItemProp is the item its item= property names.</summary>
    On,

    /// <summary>The code there isn't the game's: WorldExplorer leaves it alone.</summary>
    Unknown
}

/// <summary>What the game makes of an ItemProp's properties with an executable (<see cref="BgdaExecutable.CheckItemProp"/>).</summary>
/// <param name="Text">The item text the game parses: the item= value, or "healingpotion" when there is none (or without the fix).</param>
/// <param name="Typed">The item= value of the properties, or null when they have none.</param>
/// <param name="Parsed">The item the text gives (its item index is -1 for an unknown name: the game makes a shortbow).</param>
/// <param name="Problems">What would make the item other than the properties say, worst first; empty when nothing does.</param>
public sealed record ItemPropCheck(string Text, string? Typed, ParsedItem Parsed, IReadOnlyList<string> Problems)
{
    public bool IsValid => Problems.Count == 0;
}

public partial class BgdaExecutable
{
    /// <summary>The instruction the fix replaces: `lw a3, 0x2C(s1)` in the ItemProp constructor FUN_0011E620.</summary>
    public const int ItemPropFixVa = 0x0011E674;

    private const uint ItemPropGameWord = 0x8E27002C; // lw a3, 0x2C(s1)
    private const uint ItemPropFixWord = 0x00000000;  // nop: a3 stays the list the factory passed

    /// <summary>The constructor from its start to the base constructor's call (with its delay slot), as in the game.</summary>
    private static readonly (int Va, uint[] Words) ItemPropConstructor = (0x0011E620, new uint[]
    {
        0x27BDFF10, 0x00063400, 0xFFB10060, 0x0080882D, 0xFFB00050, 0xFFBF00E0, 0x00068403, 0xFFBE00D0, 0x0000302D,
        0xFFB700C0, 0xFFB600B0, 0xFFB500A0, 0xFFB40090, 0xFFB30080, 0xFFB20070, 0x68A20007, 0x6CA20000, 0x8CA30008,
        0xB3A20007, 0xB7A20000, 0xAFA30008, ItemPropGameWord, 0x0220202D, 0x6BA80007, 0x6FA80000, 0x8FA90008,
        0xB3A80017, 0xB7A80010, 0xAFA90018, 0x6BA80017, 0x6FA80010, 0x8FA90018, 0xB3A80037, 0xB7A80030, 0xAFA90038,
        0x0C042C56, 0x27A50030 // jal 0x0010B158; addiu a1, sp, 0x30
    });

    /// <summary>The factory's ItemProp case from the allocation to the constructor's call: `move a3, s5` passes the property list.</summary>
    private static readonly (int Va, uint[] Words) ItemPropFactoryCall = (0x00126690, new uint[]
    {
        0x0C04BB04, 0x240400C0, 0x0040B02D, 0x12C0068A, 0x03C0302D, 0x02C0202D, 0x02A0382D, 0x6AE80007, 0x6EE80000,
        0x8EE90008, 0xB3A80027, 0xB7A80020, 0xAFA90028, 0x0C047988, 0x27A50020 // jal 0x0011E620; addiu a1, sp, 0x20
    });

    /// <summary>Whether this executable has the ItemProp fix; <paramref name="detail"/> says what that means in a sentence.</summary>
    public ItemPropFixState GetItemPropFixState(out string detail)
    {
        if (NotOnUs("The ItemProp fix isn't converted") is { } us)
        {
            detail = us;
            return ItemPropFixState.Unknown;
        }

        foreach (var (va, words) in new[] { ItemPropConstructor, ItemPropFactoryCall })
        {
            if (FileOffset(va) + words.Length * 4 > _data.Length)
            {
                detail = "The file is too short to be this build, so the ItemProp fix can't go in.";
                return ItemPropFixState.Unknown;
            }
        }

        for (var i = 0; i < ItemPropConstructor.Words.Length; i++)
        {
            var va = ItemPropConstructor.Va + 4 * i;
            if (va == ItemPropFixVa) continue;
            if (ReadU32(FileOffset(va)) != ItemPropConstructor.Words[i])
            {
                detail = $"The ItemProp constructor isn't the game's (0x{va:X8} has been changed by another patch?), so WorldExplorer " +
                         "leaves the ItemProp fix alone.";
                return ItemPropFixState.Unknown;
            }
        }

        for (var i = 0; i < ItemPropFactoryCall.Words.Length; i++)
        {
            var va = ItemPropFactoryCall.Va + 4 * i;
            if (ReadU32(FileOffset(va)) != ItemPropFactoryCall.Words[i])
            {
                detail = $"The object factory's ItemProp case isn't the game's (0x{va:X8} has been changed by another patch?), so " +
                         "WorldExplorer leaves the ItemProp fix alone.";
                return ItemPropFixState.Unknown;
            }
        }

        switch (ReadU32(FileOffset(ItemPropFixVa)))
        {
            case ItemPropGameWord:
                detail = "The game's own ItemProp: every ItemProp in a level is a healing potion, whatever its item= property says.";
                return ItemPropFixState.Off;
            case ItemPropFixWord:
                detail = "The ItemProp fix is in: an ItemProp in a level is the item its item= property names (a healing potion " +
                         "when it has none).";
                return ItemPropFixState.On;
            default:
                detail = $"The ItemProp constructor has been changed at 0x{ItemPropFixVa:X8} by something else, so WorldExplorer " +
                         "leaves the ItemProp fix alone.";
                return ItemPropFixState.Unknown;
        }
    }

    public ItemPropFixState GetItemPropFixState() => GetItemPropFixState(out _);

    /// <summary>True when the ItemProp fix is in.</summary>
    public bool HasItemPropFix => GetItemPropFixState() == ItemPropFixState.On;

    /// <summary>
    /// Puts the ItemProp fix in (one instruction becomes a nop) or takes it out (the game's instruction goes back). Throws
    /// <see cref="InvalidOperationException"/> when the code there isn't the game's (<see cref="ItemPropFixState.Unknown"/>).
    /// </summary>
    public void SetItemPropFix(bool on)
    {
        if (GetItemPropFixState(out var detail) == ItemPropFixState.Unknown) throw new InvalidOperationException(detail);
        WriteU32(FileOffset(ItemPropFixVa), on ? ItemPropFixWord : ItemPropGameWord);
    }

    /// <summary>
    /// What the game makes of an ItemProp with these <paramref name="properties"/> with this executable: the item text it parses
    /// and what would make the item other than the properties say (no ItemProp fix, an item= the game doesn't read, an unknown
    /// item name or word, Corrosive's words without the Corrosive patch, of Wisdom's and of Charisma's without theirs).
    /// </summary>
    public ItemPropCheck CheckItemProp(IEnumerable<string> properties)
    {
        RequireItems();
        var list = properties.ToList();
        var typed = LevelObjects.ItemPropText(list);
        var problems = new List<string>();
        var state = GetItemPropFixState(out var detail);
        if (typed != null && state != ItemPropFixState.On)
        {
            problems.Add(state == ItemPropFixState.Off
                ? "This executable doesn't have the ItemProp fix, so the game ignores item= and makes a healing potion. " +
                  "Turn it on in Executable Tuning (Items, In levels)."
                : detail + " The game makes a healing potion.");
        }

        problems.AddRange(LevelObjects.ItemPropUnread(list));
        var parsed = ItemText.Parse(typed ?? LevelObjects.ItemPropDefault, GetItems());
        problems.AddRange(parsed.Problems.Select(p => typed == null ? p : $"item={typed}: {p}"));
        if (parsed.ItemIndex >= 0 && Corrosive.Uses(parsed.Flags) &&
            GetCorrosiveState() is not (CorrosiveState.On or CorrosiveState.Outdated))
        {
            problems.Add("+acid and +acidburst need the Corrosive patch in the executable (Executable Tuning: Items, Corrosive, " +
                         "Use the Corrosive patch); without it the game skips them.");
        }

        if (parsed.ItemIndex >= 0 && WisdomCharisma.Uses(parsed.Flags) && GetWisdomCharismaState() != WisdomCharismaState.On)
        {
            problems.Add("+wisdom and +charisma need the Wisdom & Charisma patch in the executable (Executable Tuning: Items, Wisdom & " +
                         "Charisma, Use the patch); without it the game skips them.");
        }

        var text = typed != null && state == ItemPropFixState.On ? typed : LevelObjects.ItemPropDefault;
        return new ItemPropCheck(text, typed, parsed, problems);
    }

    private void WriteU32(int off, uint value) => BitConverter.GetBytes(value).CopyTo(_data, off);
}
