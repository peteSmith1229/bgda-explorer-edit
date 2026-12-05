// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/ItemEditorModel.WisdomCharisma.cs
//
// The Wisdom & Charisma page of the Items tab (ItemEditorView.xaml): of Wisdom and of Charisma, the
// item modifiers on property bits 61 and 62 that raise a hero's Wisdom and Charisma while worn
// (BgdaExecutable.WisdomCharisma.cs). The patch that makes the game use them goes in when the executable
// is saved with either of them in use (an item, a shop entry or a random-loot list), or when it is turned
// on here (for item text in levels and scripts, which aren't in the executable). Their names go in
// GTEXT.LMP, saved after the executable. Taking the patch out here takes the names out again.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;

namespace WorldExplorer;

public sealed partial class ItemEditorModel
{
    private bool _wichOn;
    private bool _wichTakeOut;

    /// <summary>Whether the executable has the Wisdom &amp; Charisma patch, as loaded.</summary>
    public WisdomCharismaState WisdomCharismaState { get; private set; } = WisdomCharismaState.Off;

    /// <summary>The library's sentence about <see cref="WisdomCharismaState"/>.</summary>
    public string WisdomCharismaDetail { get; private set; } = "";

    /// <summary>Why of Wisdom and of Charisma can't be used with this executable (something else is where the patch goes), or null.</summary>
    public string? WisdomCharismaProblem => IsSupported && WisdomCharismaState == WisdomCharismaState.Unknown ? WisdomCharismaDetail : null;

    /// <summary>The patch is in, or can be put in.</summary>
    public bool WisdomCharismaUsable => IsSupported && WisdomCharismaState != WisdomCharismaState.Unknown;

    private void LoadWisdomCharisma()
    {
        WisdomCharismaState = _exe.GetWisdomCharismaState(out var detail);
        WisdomCharismaDetail = detail;
        _wichOn = WisdomCharismaState == WisdomCharismaState.On;
        if (_wichOn) _wichTakeOut = false;
        OnPropertyChanged(nameof(WisdomCharismaState));
        OnPropertyChanged(nameof(WisdomCharismaDetail));
        OnPropertyChanged(nameof(WisdomCharismaProblem));
        OnPropertyChanged(nameof(WisdomCharismaUsable));
        WisdomCharismaEdited();
    }

    // ═══════════════════════════════ on and off ═══════════════════════════════

    /// <summary>True when the patch is wanted whatever uses it: it is in the executable, or it was turned on here.</summary>
    public bool WisdomCharismaOn => _wichOn;

    /// <summary>The executable will have the patch once saved: it is wanted, or something uses of Wisdom or of Charisma.</summary>
    public bool WisdomCharismaWillBeIn => WisdomCharismaUsable && (_wichOn || WisdomCharismaInUse);

    public bool CanTurnOnWisdomCharisma => WisdomCharismaUsable && !_wichOn;

    /// <summary>The patch can be taken out: it is wanted and nothing uses it (otherwise it stays in).</summary>
    public bool CanTurnOffWisdomCharisma => _wichOn && !WisdomCharismaInUse;

    /// <summary>Puts the patch in when the executable is saved, even when nothing in it uses the modifiers yet; false when it can't be used here.</summary>
    public bool TurnOnWisdomCharisma()
    {
        if (!CanTurnOnWisdomCharisma) return false;
        _wichOn = true;
        _wichTakeOut = false;
        WisdomCharismaEdited();
        return true;
    }

    /// <summary>Takes the patch out when the executable is saved, with the names in GTEXT.LMP; false while something uses the modifiers.</summary>
    public bool TurnOffWisdomCharisma()
    {
        if (!CanTurnOffWisdomCharisma) return false;
        _wichOn = false;
        _wichTakeOut = WisdomCharismaState == WisdomCharismaState.On;
        WisdomCharismaEdited();
        return true;
    }

    // ═══════════════════════════════ what uses it ═══════════════════════════════

    /// <summary>
    /// What has of Wisdom or of Charisma as edited here: items, shop entries and extra items whose text adds it (one selling
    /// an item that has it counts as that item) and random-loot lists.
    /// </summary>
    public List<string> WisdomCharismaUsers
    {
        get
        {
            var list = new List<string>();
            if (!IsSupported) return list;
            var items = CurrentItems();
            for (var i = 0; i < items.Count && i < Items.Count; i++)
            {
                if (WisdomCharisma.Uses(items[i].Flags) && !list.Contains(Items[i].DisplayName)) list.Add(Items[i].DisplayName);
            }

            foreach (var shop in _allShops)
            {
                var text = shop.Text.Trim();
                var parsed = ItemText.Parse(text, items);
                if (parsed.ItemIndex >= 0 && WisdomCharisma.Uses(parsed.Flags & ~items[parsed.ItemIndex].Flags))
                    list.Add($"{ShopName(shop.Stock)} #{shop.Position} ({text})");
            }

            foreach (var extra in _allExtras)
            {
                var text = extra.Text.Trim();
                var parsed = ItemText.Parse(text, items);
                if (parsed.ItemIndex >= 0 && WisdomCharisma.Uses(parsed.Flags & ~items[parsed.ItemIndex].Flags))
                    list.Add($"{ShopName(extra.Stock)} extra item {extra.Position} ({text})");
            }

            foreach (var choice in LootLists)
            {
                if (_loot.TryGetValue(choice.Value, out var rows) && rows.Any(r => WisdomCharisma.Uses(r.Value))) list.Add($"the {choice.Text} loot list");
            }

            return list;
        }
    }

    public bool WisdomCharismaInUse => WisdomCharismaUsers.Count > 0;

    public string WisdomCharismaUsersText
    {
        get
        {
            var users = WisdomCharismaUsers;
            if (users.Count == 0)
                return "Nothing in the executable has of Wisdom or of Charisma yet. Tick one on an item (Items page), sell one in a shop " +
                       "(item text such as ring+2+wisdom) or put one in a random-loot list (Loot & effects).";
            var shown = users.Count <= 12 ? users : users.Take(12).Append($"and {users.Count - 12} more").ToList();
            return "Used by: " + string.Join(", ", shown) + ".";
        }
    }

    /// <summary>What the page says about the patch.</summary>
    public string WisdomCharismaStatus
    {
        get
        {
            if (!IsSupported) return "";
            if (WisdomCharismaState == WisdomCharismaState.Unknown)
                return "of Wisdom and of Charisma can't be used with this executable" +
                       (WisdomCharismaInUse ? ": the items, shops and loot lists that have them can't be saved until they're taken off." : ".");
            if (!WisdomCharismaWillBeIn)
            {
                return WisdomCharismaState == WisdomCharismaState.Off
                    ? "No Wisdom & Charisma patch. It goes in when you save an executable that uses of Wisdom or of Charisma. Use it without " +
                      "that for item text in levels and scripts (chests, rewards), which WorldExplorer can't see."
                    : "The Wisdom & Charisma patch will be taken out when you save, with the names in GTEXT.LMP.";
            }

            var reason = _wichOn ? "" : " because of Wisdom or of Charisma is in use";
            return WisdomCharismaState == WisdomCharismaState.On
                ? $"The Wisdom & Charisma patch (version {BgdaExecutable.WisdomCharismaVersion}) is in."
                : $"The Wisdom & Charisma patch (version {BgdaExecutable.WisdomCharismaVersion}) will be put in when you save{reason}.";
        }
    }

    // ═══════════════════════════════ GTEXT.LMP: the names ═══════════════════════════════

    /// <summary>
    /// GTEXT.LMP has to change for the modifiers: the names go in (the patch will be in and it lacks them) or come out (the patch is
    /// taken out here and it has them).
    /// </summary>
    public bool WisdomCharismaNamesPending =>
        Names != null && (WisdomCharismaWillBeIn ? !WisdomCharisma.HasNames(Names) : _wichTakeOut && WisdomCharisma.HasAnyName(Names));

    /// <summary>Puts the names in <see cref="Names"/>, or takes them out (see <see cref="WisdomCharismaNamesPending"/>).</summary>
    private void ApplyWisdomCharismaNames()
    {
        if (Names == null || !WisdomCharismaNamesPending) return;
        if (WisdomCharismaWillBeIn) WisdomCharisma.AddNames(Names);
        else WisdomCharisma.RemoveNames(Names);
    }

    public string WisdomCharismaNamesStatus
    {
        get
        {
            if (Names == null)
                return WisdomCharismaWillBeIn
                    ? "GTEXT.LMP isn't loaded (Items page, Open GTEXT.LMP…): the names can't be added, and without them a ring of Wisdom's " +
                      "name shows NF:it_wisdom."
                    : "GTEXT.LMP isn't loaded (Items page).";
            if (WisdomCharismaWillBeIn)
                return WisdomCharisma.HasNames(Names)
                    ? "GTEXT.LMP has the names: of Wisdom and of Charisma in English, and in French, German, Italian and Spanish."
                    : "The names (of Wisdom and of Charisma, in all five languages) are added to GTEXT.LMP when you save.";
            return _wichTakeOut && WisdomCharisma.HasAnyName(Names)
                ? "The names are taken out of GTEXT.LMP when you save."
                : "The names go in GTEXT.LMP with the patch.";
        }
    }

    /// <summary>
    /// After saving, what the game will lack for the modifiers: the names when the executable has the patch but GTEXT.LMP wasn't
    /// loaded or saved; null when nothing.
    /// </summary>
    public string? WisdomCharismaFilesNote()
    {
        if (WisdomCharismaState != WisdomCharismaState.On || Names != null && WisdomCharisma.HasNames(Names)) return null;
        return "The executable has the Wisdom & Charisma patch but GTEXT.LMP " + (Names == null ? "wasn't loaded" : "wasn't saved") +
               " with its names: items of Wisdom and of Charisma show NF:it_wisdom and NF:it_charisma until it has them (Items tab, " +
               "Wisdom & Charisma page).";
    }

    /// <summary>
    /// An English text as GTEXT.LMP will have it once saved: its own, or the name of Corrosive's or of the Wisdom &amp; Charisma
    /// patch's modifiers when that patch will be in and GTEXT.LMP hasn't got it yet (it goes in when you save).
    /// </summary>
    internal string? EnglishText(string key) =>
        Names?.Get(key) ??
        (WisdomCharismaWillBeIn ? WisdomCharisma.English(key) : null) ??
        (CorrosiveWillBeIn ? Corrosive.Names.FirstOrDefault(n => n.Language == 0 && n.Key == key).Text : null);

    // ═══════════════════════════════ refreshing and saving ═══════════════════════════════

    /// <summary>Something the modifiers depend on changed (an item, a shop entry, a loot list or GTEXT.LMP).</summary>
    internal void WisdomCharismaEdited()
    {
        foreach (var p in new[]
                 {
                     nameof(WisdomCharismaOn), nameof(WisdomCharismaWillBeIn), nameof(CanTurnOnWisdomCharisma), nameof(CanTurnOffWisdomCharisma),
                     nameof(WisdomCharismaStatus), nameof(WisdomCharismaUsersText), nameof(WisdomCharismaNamesStatus), nameof(WisdomCharismaChanged),
                     nameof(LevelItemResult)
                 })
        {
            OnPropertyChanged(p);
        }

        foreach (var row in Items) row.RefreshShownByGame();
    }

    /// <summary>True when saving changes the patch: puts it in or takes it out.</summary>
    public bool WisdomCharismaChanged =>
        IsSupported && (WisdomCharismaWillBeIn ? WisdomCharismaState != WisdomCharismaState.On : WisdomCharismaState == WisdomCharismaState.On);

    /// <summary>The Wisdom &amp; Charisma part of <see cref="BuildEdits"/>: throws <see cref="ArgumentException"/> when it can't be saved.</summary>
    private void BuildWisdomCharismaEdits(ItemEdits edits)
    {
        if (WisdomCharismaWillBeIn)
        {
            if (WisdomCharismaState != WisdomCharismaState.On) edits.WisdomCharisma = true;
            return;
        }

        if (WisdomCharismaUsers is { Count: > 0 } users)
            throw new ArgumentException($"{users[0]} has of Wisdom or of Charisma, but they can't be used with this executable: {WisdomCharismaDetail}");
        if (WisdomCharismaState == WisdomCharismaState.On) edits.WisdomCharisma = false;
    }
}
