// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/ItemEditorModel.ItemProp.cs
//
// The In levels page of the Items tab (ItemEditorView.xaml): items lying in a level. A level's ItemProp
// object lays the item its item= property names (item text, as the shops have it: item=ltMace+1), but
// the game as shipped ignores the property and makes every ItemProp a healing potion. The ItemProp fix
// (BgdaExecutable.ItemProp.cs, one instruction) makes it read the property; it is ticked here and goes in,
// or comes out, when the executable is saved (BuildEdits). A try box shows what item text gives.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

public sealed partial class ItemEditorModel
{
    private bool _itemPropFixOn;
    private string _levelItemText = "ltMace+1";

    /// <summary>Whether the executable has the ItemProp fix, as loaded.</summary>
    public ItemPropFixState ItemPropFixState { get; private set; } = ItemPropFixState.Off;

    /// <summary>The library's sentence about <see cref="ItemPropFixState"/>.</summary>
    public string ItemPropFixDetail { get; private set; } = "";

    private void LoadItemProp()
    {
        ItemPropFixState = _exe.GetItemPropFixState(out var detail);
        ItemPropFixDetail = detail;
        _itemPropFixOn = ItemPropFixState == ItemPropFixState.On;
        foreach (var p in new[] { nameof(ItemPropFixState), nameof(ItemPropFixDetail), nameof(ItemPropProblem), nameof(CanChangeItemPropFix) })
            OnPropertyChanged(p);
        ItemPropEdited();
    }

    /// <summary>The fix can be put in or taken out: the code it changes is the game's.</summary>
    public bool CanChangeItemPropFix => IsSupported && ItemPropFixState != ItemPropFixState.Unknown;

    /// <summary>Why the fix can't be used with this executable (something else changed that code), or null.</summary>
    public string? ItemPropProblem => IsSupported && ItemPropFixState == ItemPropFixState.Unknown ? ItemPropFixDetail : null;

    /// <summary>The tick box: the executable has the fix once saved.</summary>
    public bool ItemPropFixOn
    {
        get => _itemPropFixOn;
        set
        {
            if (!CanChangeItemPropFix || _itemPropFixOn == value) return;
            _itemPropFixOn = value;
            ItemPropEdited();
        }
    }

    /// <summary>True when saving puts the fix in or takes it out.</summary>
    public bool ItemPropFixChanged => CanChangeItemPropFix && _itemPropFixOn != (ItemPropFixState == ItemPropFixState.On);

    /// <summary>What the executable will do with ItemProp objects once saved.</summary>
    public string ItemPropStatus
    {
        get
        {
            if (!IsSupported || ItemPropFixState == ItemPropFixState.Unknown) return "";
            if (!ItemPropFixChanged) return ItemPropFixDetail;
            return _itemPropFixOn
                ? "The ItemProp fix goes in when you save: an ItemProp in a level will be the item its item= property names (a " +
                  "healing potion when it has none)."
                : "The ItemProp fix comes out when you save: every ItemProp in a level will be a healing potion again, whatever " +
                  "its item= property says.";
        }
    }

    /// <summary>Item text to try as an ItemProp's item= value ("item=" in front is allowed).</summary>
    public string LevelItemText
    {
        get => _levelItemText;
        set
        {
            if (SetProperty(ref _levelItemText, value)) OnPropertyChanged(nameof(LevelItemResult));
        }
    }

    /// <summary>What an ItemProp with item=<see cref="LevelItemText"/> lays in the level, or why it doesn't.</summary>
    public string LevelItemResult
    {
        get
        {
            if (!IsSupported) return "";
            var text = LevelItemText.Trim();
            if (text.StartsWith(LevelObjects.ItemPropKey + "=", StringComparison.Ordinal)) text = text[(LevelObjects.ItemPropKey.Length + 1)..];
            var description = DescribeItemText(text, out var parsed);
            if (!parsed.IsValid) return description;
            if (Corrosive.Uses(parsed.Flags) && !CorrosiveWillBeIn)
                return description + " · the game skips +acid and +acidburst without the Corrosive patch (Corrosive page)";
            if (WisdomCharisma.Uses(parsed.Flags) && !WisdomCharismaWillBeIn)
                return description + " · the game skips +wisdom and +charisma without the Wisdom & Charisma patch (Wisdom & Charisma page)";
            return _itemPropFixOn ? description : description + " · without the ItemProp fix the game makes a healing potion instead";
        }
    }

    private void ItemPropEdited()
    {
        foreach (var p in new[] { nameof(ItemPropFixOn), nameof(ItemPropFixChanged), nameof(ItemPropStatus), nameof(LevelItemResult) })
            OnPropertyChanged(p);
    }

    /// <summary>The ItemProp part of <see cref="BuildEdits"/>.</summary>
    private void BuildItemPropEdits(ItemEdits edits)
    {
        if (ItemPropFixChanged) edits.ItemPropFix = _itemPropFixOn;
    }
}
