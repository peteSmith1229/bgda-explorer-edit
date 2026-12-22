// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/ItemEditorModel.ShopExtras.cs
//
// The Shops page's MORE ITEMS card (ItemEditorView.xaml): the more-shop-items patch (BgdaExecutable.ShopExtras.cs). A shop's
// weapons, armour and other lists hold 64 items each; the game fills far fewer. For the shop chosen at the top of the page:
// extra items (item text, each in its item's list, after the shop's own) and a number of random items for each list, priced
// like the game's Extreme stock for that shop; and, for every shop, whether the random items are new each visit or the
// same. The patch goes in when the executable is saved with any of them, changes with them, and comes out when there are
// none.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JetBlackEngineLib.Data.Executable;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

public sealed partial class ItemEditorModel
{
    private static readonly ItemCategory[] ShopLists = { ItemCategory.Weapon, ItemCategory.Armour, ItemCategory.Other };

    private ShopExtrasSettings _extrasLoaded = new();
    private readonly List<ShopExtraRow> _allExtras = new();
    private readonly Dictionary<ShopStock, ShopRandomRow[]> _random = new();
    private bool _extrasFresh;
    private ShopExtraRow? _selectedShopExtra;

    /// <summary>Whether the executable has the patch, as loaded.</summary>
    public ShopExtrasState ShopExtrasState { get; private set; } = ShopExtrasState.Off;

    /// <summary>The library's sentence about <see cref="ShopExtrasState"/>.</summary>
    public string ShopExtrasDetail { get; private set; } = "";

    /// <summary>Why shops can't have more items with this executable (something else is where the patch goes), or null.</summary>
    public string? ShopExtrasProblem => ShopsSupported && ShopExtrasState == ShopExtrasState.Unrecognized ? ShopExtrasDetail : null;

    /// <summary>The patch is in, or can be put in.</summary>
    public bool ShopExtrasUsable => ShopsSupported && ShopExtrasState != ShopExtrasState.Unrecognized;

    private void LoadShopExtras()
    {
        _allExtras.Clear();
        _random.Clear();
        if (ShopsSupported)
        {
            ShopExtrasState = _exe.GetShopExtrasState(out var detail);
            ShopExtrasDetail = detail;
            _extrasLoaded = _exe.GetShopExtras();
        }
        else
        {
            _extrasLoaded = new ShopExtrasSettings();
        }

        _extrasFresh = _extrasLoaded.FreshEachVisit;   // off unless the executable has the patch with it on
        foreach (var stock in Enum.GetValues<ShopStock>())
        {
            foreach (var text in _extrasLoaded.ItemsOf(stock)) _allExtras.Add(new ShopExtraRow(this, stock, text));
            var counts = _extrasLoaded.RandomOf(stock);
            _random[stock] = ShopLists.Select(l => new ShopRandomRow(this, stock, l, counts[l])).ToArray();
        }

        _selectedShopExtra = null;
        foreach (var p in new[] { nameof(ShopExtrasState), nameof(ShopExtrasDetail), nameof(ShopExtrasProblem), nameof(ShopExtrasUsable),
                     nameof(ShopExtrasFresh), nameof(SelectedShopExtra) })
        {
            OnPropertyChanged(p);
        }

        ShopStockShown();
    }

    // ═══════════════════════════════ the chosen shop ═══════════════════════════════

    /// <summary>The extra items of the shop chosen at the top of the page, in the order they were added.</summary>
    public List<ShopExtraRow> ShopExtraRows => _allExtras.Where(r => r.Stock == SelectedShopStock).ToList();

    public IReadOnlyList<ShopExtraRow> AllShopExtraRows => _allExtras;

    /// <summary>The random items of the chosen shop: weapons, armour, other.</summary>
    public IReadOnlyList<ShopRandomRow> ShopRandomRows =>
        _random.TryGetValue(SelectedShopStock, out var rows) ? rows : Array.Empty<ShopRandomRow>();

    public ShopExtraRow? SelectedShopExtra
    {
        get => _selectedShopExtra;
        set
        {
            if (SetProperty(ref _selectedShopExtra, value)) OnPropertyChanged(nameof(CanRemoveShopExtra));
        }
    }

    /// <summary>Called when another shop is chosen at the top of the page.</summary>
    private void ShopStockShown()
    {
        SelectedShopExtra = null;
        OnPropertyChanged(nameof(ShopExtraRows));
        OnPropertyChanged(nameof(ShopRandomRows));
        ShopExtrasEdited();
    }

    /// <summary>New random items every time a shop opens (true) or the same ones every visit (false); for every shop.</summary>
    public bool ShopExtrasFresh
    {
        get => _extrasFresh;
        set
        {
            if (SetProperty(ref _extrasFresh, value)) ShopExtrasEdited();
        }
    }

    public bool CanAddShopExtra => ShopExtrasUsable;

    public bool CanRemoveShopExtra => SelectedShopExtra != null;

    /// <summary>Adds an extra item to the chosen shop (a longsword, to be typed over) and selects it.</summary>
    public ShopExtraRow? AddShopExtra()
    {
        if (!CanAddShopExtra) return null;
        var row = new ShopExtraRow(this, SelectedShopStock, "longsword");
        _allExtras.Add(row);
        OnPropertyChanged(nameof(ShopExtraRows));
        SelectedShopExtra = row;
        ShopExtrasEdited();
        return row;
    }

    /// <summary>Takes the selected extra item out of its shop.</summary>
    public void RemoveShopExtra()
    {
        if (SelectedShopExtra is not { } row) return;
        _allExtras.Remove(row);
        SelectedShopExtra = null;
        OnPropertyChanged(nameof(ShopExtraRows));
        ShopExtrasEdited();
    }

    // ═══════════════════════════════ counting ═══════════════════════════════

    /// <summary>The list an item text's item goes in as items are edited here, or null when it names no item.</summary>
    internal ItemCategory? ListOf(string text)
    {
        var items = CurrentItems();
        var parsed = ItemText.Parse(text.Trim(), items);
        return parsed.ItemIndex >= 0 ? items[parsed.ItemIndex].Category : null;
    }

    /// <summary>The shop's extra items that go in <paramref name="list"/>.</summary>
    internal int ExtrasIn(ShopStock stock, ItemCategory list) => _allExtras.Count(r => r.Stock == stock && ListOf(r.Text) == list);

    internal int RandomIn(ShopStock stock, ItemCategory list) =>
        _random.TryGetValue(stock, out var rows) ? rows.First(r => r.List == list).Count ?? 0 : 0;

    /// <summary>What a list will hold: the shop's own items, its extra items and its random items.</summary>
    internal int ListTotal(ShopStock stock, ItemCategory list) =>
        BgdaExecutable.ShopOwnItems(stock)[list] + ExtrasIn(stock, list) + RandomIn(stock, list);

    /// <summary>The most random items a list can have with the shop's own items and its extra items.</summary>
    internal int RandomLimit(ShopStock stock, ItemCategory list) =>
        Math.Max(0, BgdaExecutable.ShopListCapacity - BgdaExecutable.ShopOwnItems(stock)[list] - ExtrasIn(stock, list));

    internal static string ListWords(ItemCategory list, int n) => list switch
    {
        ItemCategory.Weapon => n == 1 ? "weapon" : "weapons",
        ItemCategory.Armour => n == 1 ? "armour piece" : "armour pieces",
        _ => n == 1 ? "other item" : "other items"
    };

    // ═══════════════════════════════ what the card says ═══════════════════════════════

    /// <summary>The chosen shop's three lists: the shop's own, the extra and the random items, of the 64 a list holds.</summary>
    public string ShopListsText
    {
        get
        {
            if (!ShopsSupported) return "";
            var stock = SelectedShopStock;
            var own = BgdaExecutable.ShopOwnItems(stock);
            var parts = ShopLists.Select(l =>
            {
                var extra = ExtrasIn(stock, l);
                var random = RandomIn(stock, l);
                var more = extra + random == 0 ? "" : $" + {extra + random}";
                return $"{ListWords(l, 2)} {own[l]}{more}";
            });
            var lead = stock == ShopStock.Extreme
                ? "On Extreme every shop sells "
                : $"{ShopName(stock)} sells ";
            return lead + string.Join(", ", parts) + $" (a list holds {BgdaExecutable.ShopListCapacity})." +
                   (stock == ShopStock.Extreme ? " The shop's own items there are random items already, but for arrows and three potions." : "");
        }
    }

    /// <summary>The settings as edited here (texts trimmed; rows with a problem as they are).</summary>
    private ShopExtrasSettings CurrentShopExtras()
    {
        var s = new ShopExtrasSettings { FreshEachVisit = _extrasFresh };
        foreach (var stock in Enum.GetValues<ShopStock>())
        {
            var texts = _allExtras.Where(r => r.Stock == stock).Select(r => r.Text.Trim()).ToList();
            if (texts.Count > 0) s.Items[stock] = texts;
            var counts = new ShopRandomCounts(RandomIn(stock, ItemCategory.Weapon), RandomIn(stock, ItemCategory.Armour),
                RandomIn(stock, ItemCategory.Other));
            if (!counts.IsZero) s.Random[stock] = counts;
        }

        return s;
    }

    /// <summary>The patch comes out when saved: it is in, and nothing is left for it to add.</summary>
    private bool ShopExtrasComeOut => ShopExtrasState == ShopExtrasState.On && CurrentShopExtras().IsEmpty;

    /// <summary>What the card says about the patch.</summary>
    public string ShopExtrasStatus
    {
        get
        {
            if (!ShopsSupported) return "";
            if (ShopExtrasState == ShopExtrasState.Unrecognized) return "";
            var now = CurrentShopExtras();
            var extras = _allExtras.Count;
            var random = Enum.GetValues<ShopStock>().Sum(s => ShopLists.Sum(l => RandomIn(s, l)));
            var what = extras + random == 0
                ? "no extra or random items"
                : $"{extras} extra item{(extras == 1 ? "" : "s")} and {random} random item{(random == 1 ? "" : "s")} over all the shops";
            if (ShopExtrasState == ShopExtrasState.On)
            {
                if (now.IsEmpty) return "The patch is in; with no extra or random items left it comes out when you save (the game's own shops).";
                return now.SameAs(_extrasLoaded)
                    ? $"The patch is in: {what}."
                    : $"The patch is in; when you save: {what}.";
            }

            return now.IsEmpty
                ? "The game's own shops. Add extra items or random items: the patch that adds them goes in when you save."
                : $"The patch goes in when you save: {what}.";
        }
    }

    /// <summary>The room the extra items' texts take in pool 4, or why there isn't any.</summary>
    public string ShopExtrasRoomText
    {
        get
        {
            if (!ShopExtrasUsable || _allExtras.Count == 0) return "";
            var (used, room) = _exe.ShopExtrasRoom(CurrentShopExtras(), CurrentItems());
            return used <= room
                ? $"The extra items' texts take {used:N0} of the {room:N0} bytes there is room for."
                : $"The extra items' texts take {used:N0} bytes, more than the {room:N0} there is room for: take some out, or use shorter text.";
        }
    }

    /// <summary>A row, the fresh tick or the chosen shop changed: everything the card shows follows, with what uses Corrosive.</summary>
    internal void ShopExtrasEdited()
    {
        foreach (var r in _allExtras) r.Refresh();
        foreach (var rows in _random.Values)
        {
            foreach (var r in rows) r.Refresh();
        }

        foreach (var p in new[] { nameof(ShopListsText), nameof(ShopExtrasStatus), nameof(ShopExtrasRoomText), nameof(CanAddShopExtra) })
            OnPropertyChanged(p);
        if (!Quiet) CorrosiveEdited();
    }

    /// <summary>An item changed (renamed, made another kind): the rows' lists and problems follow.</summary>
    private void RefreshShopExtras()
    {
        foreach (var r in _allExtras) r.Refresh();
        foreach (var rows in _random.Values)
        {
            foreach (var r in rows) r.Refresh();
        }

        OnPropertyChanged(nameof(ShopListsText));
        OnPropertyChanged(nameof(ShopExtrasRoomText));
    }

    // ═══════════════════════════════ saving ═══════════════════════════════

    /// <summary>The more-shop-items part of <see cref="BuildEdits"/>: throws <see cref="ArgumentException"/> when it can't be saved.</summary>
    private void BuildShopExtrasEdits(ItemEdits edits)
    {
        if (!ShopsSupported) return;
        foreach (var row in _allExtras)
        {
            if (row.Problem is { } problem) throw new ArgumentException($"{ShopName(row.Stock)}, extra item {row.Position}: {problem}");
        }

        foreach (var row in _random.Values.SelectMany(r => r))
        {
            if (row.Problem is { } problem) throw new ArgumentException($"{ShopName(row.Stock)}, random {ListWords(row.List, 2)}: {problem}");
        }

        var settings = CurrentShopExtras();
        if (ShopExtrasState == ShopExtrasState.Unrecognized)
        {
            if (!settings.IsEmpty) throw new InvalidOperationException(ShopExtrasDetail);
            return;
        }

        if (ShopExtrasState == ShopExtrasState.Off ? settings.IsEmpty : settings.SameAs(_extrasLoaded)) return;
        if (!settings.IsEmpty && _exe.ShopExtrasProblem(settings, CurrentItems()) is { } p) throw new ArgumentException(p);
        edits.ShopExtras = settings;
    }

    /// <summary>True when saving changes the patch: puts it in, changes it or takes it out.</summary>
    public bool ShopExtrasChanged =>
        ShopExtrasUsable && (ShopExtrasState == ShopExtrasState.Off
            ? !CurrentShopExtras().IsEmpty
            : !CurrentShopExtras().SameAs(_extrasLoaded) || ShopExtrasComeOut);
}

// ═══════════════════════════════ an extra item ═══════════════════════════════

/// <summary>An item a shop sells after its own, as item text (the more-shop-items patch).</summary>
public sealed class ShopExtraRow : ObservableObject
{
    private readonly ItemEditorModel _owner;
    private string _text;

    internal ShopExtraRow(ItemEditorModel owner, ShopStock stock, string text)
    {
        _owner = owner;
        Stock = stock;
        _text = text;
    }

    public ShopStock Stock { get; }

    /// <summary>1, 2, 3 ... among its shop's extra items.</summary>
    public int Position => _owner.AllShopExtraRows.Where(r => r.Stock == Stock).ToList().IndexOf(this) + 1;

    public string Text
    {
        get => _text;
        set
        {
            if (SetProperty(ref _text, value)) _owner.ShopExtrasEdited();
        }
    }

    /// <summary>The list it goes in (its item's kind), or a dash when it names no item.</summary>
    public string ListText => _owner.ListOf(_text) switch
    {
        ItemCategory.Weapon => "Weapons",
        ItemCategory.Armour => "Armour",
        ItemCategory.Other => "Other",
        _ => "—"
    };

    /// <summary>What the game makes of the text, in English.</summary>
    public string Result => _owner.DescribeItemText(_text.Trim(), out _);

    public string? Problem
    {
        get
        {
            var text = _text.Trim();
            var description = _owner.DescribeItemText(text, out var parsed);
            if (!parsed.IsValid) return description;
            if (Corrosive.Uses(parsed.Flags) && _owner.CorrosiveProblem is { } corrosive)
                return "Corrosive and Corrosive Burst can't be used with this executable: " + corrosive;
            if (WisdomCharisma.Uses(parsed.Flags) && _owner.WisdomCharismaProblem is { } wich)
                return "of Wisdom and of Charisma can't be used with this executable: " + wich;
            var list = _owner.ListOf(text)!.Value;
            var total = _owner.ListTotal(Stock, list);
            if (total > BgdaExecutable.ShopListCapacity)
                return $"The shop's {ItemEditorModel.ListWords(list, 2)} would be {total}, more than the {BgdaExecutable.ShopListCapacity} a list holds.";
            return null;
        }
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(ListText));
        OnPropertyChanged(nameof(Result));
        OnPropertyChanged(nameof(Problem));
    }
}

// ═══════════════════════════════ random items ═══════════════════════════════

/// <summary>How many random items a shop adds to one of its lists (the more-shop-items patch).</summary>
public sealed class ShopRandomRow : ObservableObject
{
    private readonly ItemEditorModel _owner;
    private string _text;

    internal ShopRandomRow(ItemEditorModel owner, ShopStock stock, ItemCategory list, int count)
    {
        _owner = owner;
        Stock = stock;
        List = list;
        _text = count.ToString(CultureInfo.InvariantCulture);
    }

    public ShopStock Stock { get; }

    public ItemCategory List { get; }

    public string ListText => List switch
    {
        ItemCategory.Weapon => "Weapons",
        ItemCategory.Armour => "Armour",
        _ => "Other"
    };

    public string Text
    {
        get => _text;
        set
        {
            if (SetProperty(ref _text, value)) _owner.ShopExtrasEdited();
        }
    }

    /// <summary>The number typed (an empty box is 0), or null when it isn't a whole number from 0.</summary>
    public int? Count
    {
        get
        {
            var t = _text.Trim();
            if (t.Length == 0) return 0;
            return int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
        }
    }

    /// <summary>"up to 47": what the list has room for besides the shop's own items and its extra items.</summary>
    public string LimitText => $"up to {_owner.RandomLimit(Stock, List)}";

    public string? Problem
    {
        get
        {
            if (Count is not { } n) return "Type a whole number, 0 or more.";
            var limit = _owner.RandomLimit(Stock, List);
            return n > limit
                ? $"{n} is more than the {limit} the list has room for ({BgdaExecutable.ShopListCapacity} less the shop's own items and its extra items)."
                : null;
        }
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(LimitText));
        OnPropertyChanged(nameof(Problem));
    }
}
