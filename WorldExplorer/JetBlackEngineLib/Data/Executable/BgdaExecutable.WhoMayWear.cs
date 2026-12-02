// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.WhoMayWear.cs
//
// Who may wear an ARMOR.YAK look (the ARMOR.YAK explorer's Who May Wear It…): the items that wear an entry, and
// their "who may use it" masks (BgdaExecutable.WhoMayUse.cs) set together, with the patch put in or taken out.
//   - Body armour, boots, gloves and helmets wear the ARMOR.YAK entry their record's +0x28 names, and the next
//     entry when they have a +N (the enchanted look). The clothes (entries 0-2) have no enchanted looks.
//   - Child c of an entry is the look of hero class c: 0 the Archer (human), 1 the Sorceress (elf), 2 the Fighter
//     (dwarf), 3 Drizzt. An item kept from a hero is never worn by that hero, so that child's look isn't seen.
//   - The mask is the item's, so it holds for every look the item wears, enchanted or not.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>An item that wears an ARMOR.YAK entry: as its own look, or as its enchanted look (when it has a +N).</summary>
public sealed record ArmourWearer(GameItem Item, bool Enchanted);

/// <summary>What <see cref="BgdaExecutable.SetWhoMayUse(IReadOnlyDictionary{int, Heroes})"/> changed.</summary>
public sealed record WhoMayUseChange(int ItemsChanged, bool PatchPutIn, bool PatchTakenOut)
{
    public bool Changed => ItemsChanged > 0 || PatchPutIn || PatchTakenOut;
}

public partial class BgdaExecutable
{
    /// <summary>The first ARMOR.YAK entry an item wears with an enchanted look after it (the leather body; the clothes have none).</summary>
    public const int FirstEnchantableArmourEntry = 3;

    /// <summary>
    /// The items that wear ARMOR.YAK entry <paramref name="entry"/>, in table order: those whose record names it, and (from the
    /// leather body on) those whose enchanted look it is.
    /// </summary>
    public List<ArmourWearer> ItemsWearing(int entry)
    {
        var list = new List<ArmourWearer>();
        foreach (var item in GetItems().Where(i => i.WornFromArmorYak))
        {
            if (item.Model == entry) list.Add(new ArmourWearer(item, false));
            else if (item.Model + 1 == entry && item.Model >= FirstEnchantableArmourEntry) list.Add(new ArmourWearer(item, true));
        }

        return list;
    }

    /// <summary>
    /// Sets who may use the items in <paramref name="masks"/> (item index → heroes; all four is anyone), all or nothing. The "who may
    /// use it" patch goes in when an item ends up for some heroes only, and comes out when none does. Throws
    /// <see cref="ArgumentException"/> (an item that can't be kept from a hero) or <see cref="InvalidOperationException"/> (the
    /// patch can't go into this file), leaving the file as it was.
    /// </summary>
    public WhoMayUseChange SetWhoMayUse(IReadOnlyDictionary<int, Heroes> masks)
    {
        RequireItems();
        var items = GetItems();
        var edits = new ItemEdits();
        foreach (var (index, wanted) in masks)
        {
            if (index < 0 || index >= items.Count) throw new ArgumentOutOfRangeException(nameof(masks), $"There is no item {index}.");
            var mask = WhoMayUse.Normalize(wanted);
            var item = items[index];
            if (item.UsableBy == mask) continue;
            item.UsableBy = mask;
            edits.Items.Add(item);
        }

        var state = GetWhoMayUseState();
        var anyKept = items.Any(i => i.UsableBy != Heroes.Anyone);
        if (anyKept && state != WhoMayUseState.On) edits.WhoMayUse = true;
        else if (!anyKept && state == WhoMayUseState.On) edits.WhoMayUse = false;
        if (edits.IsEmpty) return new WhoMayUseChange(0, false, false);

        ApplyItemEdits(edits);
        return new WhoMayUseChange(edits.Items.Count, edits.WhoMayUse == true, edits.WhoMayUse == false);
    }
}
