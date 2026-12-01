// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/ItemEditorModel.WhoMayUse.cs
//
// Who may use it, on the Items page of the Items tab (ItemEditorView.xaml): four ticks on an item, one for each
// hero (BgdaExecutable.WhoMayUse.cs). All four ticked is anyone, as every item of the game is; an item with some
// unticked is refused to those heroes with a "Cannot Equip" box and shows red in their inventory and the shops.
// The patch that makes the game do that goes in when the executable is saved with such an item, and comes out
// when none is left. Its texts ("The Archer cannot use this item." in five languages) go in GTEXT.LMP, saved
// after the executable, and come out with it.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public sealed partial class ItemEditorModel
{
    /// <summary>Whether the executable has the "who may use it" patch, as loaded.</summary>
    public WhoMayUseState WhoMayUseState { get; private set; } = WhoMayUseState.Off;

    /// <summary>The library's sentence about <see cref="WhoMayUseState"/>.</summary>
    public string WhoMayUseDetail { get; private set; } = "";

    /// <summary>Why items can't be kept to some heroes with this executable (something else is where the patch goes), or null.</summary>
    public string? WhoMayUseProblem => IsSupported && WhoMayUseState == WhoMayUseState.Unknown ? WhoMayUseDetail : null;

    /// <summary>The patch is in, or can be put in.</summary>
    public bool WhoMayUseUsable => IsSupported && WhoMayUseState != WhoMayUseState.Unknown;

    /// <summary>The patch was in and has just been taken out (saved): its texts come out of GTEXT.LMP when it is saved next.</summary>
    private bool _whoTakenOut;

    private void LoadWhoMayUse()
    {
        var wasOn = WhoMayUseState == WhoMayUseState.On;
        WhoMayUseState = _exe.GetWhoMayUseState(out var detail);
        WhoMayUseDetail = detail;
        if (WhoMayUseState == WhoMayUseState.On) _whoTakenOut = false;
        else if (wasOn) _whoTakenOut = true;
        OnPropertyChanged(nameof(WhoMayUseState));
        OnPropertyChanged(nameof(WhoMayUseDetail));
        OnPropertyChanged(nameof(WhoMayUseProblem));
        OnPropertyChanged(nameof(WhoMayUseUsable));
        WhoMayUseEdited();
    }

    // ═══════════════════════════════ what uses it ═══════════════════════════════

    /// <summary>The items kept to some heroes as edited here ("Leather Armour (only the Sorceress)").</summary>
    public List<string> WhoMayUseUsers =>
        !IsSupported
            ? new List<string>()
            : Items.Where(r => r.HeroesNow != Heroes.Anyone).Select(r => $"{r.DisplayName} ({WhoMayUse.Describe(r.HeroesNow)})").ToList();

    public bool WhoMayUseInUse => IsSupported && Items.Any(r => r.HeroesNow != Heroes.Anyone);

    /// <summary>The executable will have the patch once saved: an item is kept to some heroes.</summary>
    public bool WhoMayUseWillBeIn => WhoMayUseUsable && WhoMayUseInUse;

    /// <summary>True when saving changes the patch: puts it in or takes it out.</summary>
    public bool WhoMayUseChanged =>
        IsSupported && (WhoMayUseWillBeIn ? WhoMayUseState != WhoMayUseState.On : WhoMayUseState == WhoMayUseState.On);

    /// <summary>What the item panel says about the patch, after the item's own line (empty when nothing needs saying).</summary>
    public string WhoMayUseStatus
    {
        get
        {
            if (!IsSupported) return "";
            if (WhoMayUseState == WhoMayUseState.Unknown)
                return "Items can't be kept to some heroes with this executable: " + WhoMayUseDetail;
            if (!WhoMayUseWillBeIn)
                return WhoMayUseState == WhoMayUseState.On
                    ? "No item is kept to some heroes any more: the “who may use it” patch is taken out when you save" +
                      (Names != null && WhoMayUse.HasAnyText(Names) ? ", with its texts in GTEXT.LMP." : ".")
                    : "";
            var patch = WhoMayUseState == WhoMayUseState.On
                ? $"The “who may use it” patch (version {BgdaExecutable.WhoMayUseVersion}) is in."
                : $"The “who may use it” patch (version {BgdaExecutable.WhoMayUseVersion}) goes in when you save.";
            var texts = Names == null
                ? " Open GTEXT.LMP so its texts go in with it: without them the box says NF:NotFor0 (the Archer) and so on."
                : WhoMayUse.HasTexts(Names)
                    ? ""
                    : " Its texts (“The Archer cannot use this item.” and the others, in all five languages) go in GTEXT.LMP when you save.";
            return patch + texts;
        }
    }

    // ═══════════════════════════════ GTEXT.LMP: the texts ═══════════════════════════════

    /// <summary>GTEXT.LMP has to change: the texts go in (the patch will be in and it lacks them) or come out (it is taken out).</summary>
    public bool WhoMayUseTextsPending =>
        Names != null && (WhoMayUseWillBeIn
            ? !WhoMayUse.HasTexts(Names)
            : (WhoMayUseState == WhoMayUseState.On || _whoTakenOut) && WhoMayUse.HasAnyText(Names));

    /// <summary>Puts the texts in <see cref="Names"/>, or takes them out (see <see cref="WhoMayUseTextsPending"/>).</summary>
    private void ApplyWhoMayUseTexts()
    {
        if (Names == null || !WhoMayUseTextsPending) return;
        if (WhoMayUseWillBeIn) WhoMayUse.AddTexts(Names);
        else WhoMayUse.RemoveTexts(Names);
    }

    /// <summary>
    /// After saving, what the game will lack: the texts when the executable has the patch but GTEXT.LMP wasn't loaded or saved
    /// with them; null when nothing.
    /// </summary>
    public string? WhoMayUseFilesNote()
    {
        if (WhoMayUseState != WhoMayUseState.On || Names != null && WhoMayUse.HasTexts(Names)) return null;
        return "The executable keeps items to some heroes but GTEXT.LMP " + (Names == null ? "wasn't loaded" : "wasn't saved") +
               " with the refusal's texts: the “Cannot Equip” box says NF:NotFor0 to NF:NotFor3 until it has them (Items tab, open " +
               "GTEXT.LMP and save again).";
    }

    // ═══════════════════════════════ refreshing and saving ═══════════════════════════════

    /// <summary>Something the patch depends on changed (an item's ticks or slot, or GTEXT.LMP).</summary>
    internal void WhoMayUseEdited()
    {
        foreach (var p in new[] { nameof(WhoMayUseInUse), nameof(WhoMayUseWillBeIn), nameof(WhoMayUseChanged), nameof(WhoMayUseStatus), nameof(WhoMayUseUsers) })
            OnPropertyChanged(p);
        foreach (var row in Items) row.RefreshHeroes();
    }

    /// <summary>The "who may use it" part of <see cref="BuildEdits"/>: throws <see cref="ArgumentException"/> when it can't be saved.</summary>
    private void BuildWhoMayUseEdits(ItemEdits edits)
    {
        if (WhoMayUseWillBeIn)
        {
            if (WhoMayUseState != WhoMayUseState.On) edits.WhoMayUse = true;
            return;
        }

        if (WhoMayUseUsers is { Count: > 0 } users)
            throw new ArgumentException($"{users[0]} is kept to some heroes, but that can't be done with this executable: {WhoMayUseDetail}");
        if (WhoMayUseState == WhoMayUseState.On) edits.WhoMayUse = false;
    }
}
