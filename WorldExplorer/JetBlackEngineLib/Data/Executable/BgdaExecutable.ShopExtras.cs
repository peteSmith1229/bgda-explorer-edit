// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.ShopExtras.cs
//
// More shop items (shoppatch.py version 1; the code and layout in BgdaShopExtrasPatch.cs). A shop's three lists
// (weapons, armour, other) hold 64 items each, but the game fills them with one hard-coded call per item when the shop
// opens (FUN_0016FF50): Bartley 17 / 17 / 5, Branoch 19 / 22 / 9, Sleyvas 20 / 20 / 9, every shop on Extreme 18 / 17 / 11.
// Checked in the game on 5 December 2026: the shop screen scrolls and sells a list of 64.
//
// The patch adds, for each stock and list, after the game's own items:
//   - extra items, as item text ("longsword+3"), each made by the game's parser;
//   - a number of random items from the game's random loot, priced like the game's Extreme stock for that shop (stretched
//     over the number asked), the same every visit or new each visit;
// never past 64. Every player's panel shows the same stock. It also guards the buy: an item whose inventory tab is full
// (64, and it doesn't stack onto an entry there) can't be carried, where the game took the gold and gave nothing.
//
// Where: pool 4 (BgdaPool4.cs): its code at 0x0010C000 and 0x00103110, its header at 0x0030D250, the item texts after them
// and, when they need more, in further pool 4 stretches (the header's mask says which). Taking it out puts the game's
// bytes back in every stretch it used. The three-player switch leaves it alone and it works with either.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>How many random items a shop adds to each of its lists.</summary>
public readonly record struct ShopRandomCounts(int Weapons, int Armour, int Other)
{
    public int this[ItemCategory list] => list switch
    {
        ItemCategory.Weapon => Weapons,
        ItemCategory.Armour => Armour,
        _ => Other
    };

    public bool IsZero => Weapons == 0 && Armour == 0 && Other == 0;
}

/// <summary>What the more-shop-items patch adds to the shops.</summary>
public sealed class ShopExtrasSettings
{
    /// <summary>Each shop's extra items (item text, any kind: each goes in its item's list, in this order).</summary>
    public Dictionary<ShopStock, List<string>> Items { get; } = new();

    /// <summary>How many random items each shop adds to each list (none when left out).</summary>
    public Dictionary<ShopStock, ShopRandomCounts> Random { get; } = new();

    /// <summary>New random items every time a shop opens (true) or the same ones every visit (false, the default).</summary>
    public bool FreshEachVisit { get; set; }

    public bool IsEmpty => Items.Values.All(l => l.Count == 0) && Random.Values.All(r => r.IsZero);

    public ShopRandomCounts RandomOf(ShopStock stock) => Random.TryGetValue(stock, out var r) ? r : default;

    public IReadOnlyList<string> ItemsOf(ShopStock stock) => Items.TryGetValue(stock, out var l) ? l : Array.Empty<string>();

    public ShopExtrasSettings Clone()
    {
        var c = new ShopExtrasSettings { FreshEachVisit = FreshEachVisit };
        foreach (var (k, v) in Items) c.Items[k] = new List<string>(v);
        foreach (var (k, v) in Random) c.Random[k] = v;
        return c;
    }

    /// <summary>The same extra items (in each list's order), random counts and visits setting.</summary>
    public bool SameAs(ShopExtrasSettings other) =>
        FreshEachVisit == other.FreshEachVisit &&
        Enum.GetValues<ShopStock>().All(s => RandomOf(s) == other.RandomOf(s) && ItemsOf(s).SequenceEqual(other.ItemsOf(s)));
}

public enum ShopExtrasState
{
    /// <summary>The game's own shops.</summary>
    Off,

    /// <summary>The patch is in (version 1).</summary>
    On,

    /// <summary>Its hooks or its stretches hold something WorldExplorer doesn't know.</summary>
    Unrecognized
}

public partial class BgdaExecutable
{
    /// <summary>The most items a shop's list holds.</summary>
    public const int ShopListCapacity = ShopExtrasPatch.ListCapacity;

    /// <summary>The card's (the Shops page's) name, which notes point to.</summary>
    public const string ShopExtrasName = "More shop items";

    private static readonly byte[] ShopExtrasMark = Encoding.ASCII.GetBytes(ShopExtrasPatch.Mark);

    private static readonly ShopStock[] ShopStockOrder = { ShopStock.Extreme, ShopStock.Bartley, ShopStock.Branoch, ShopStock.Sleyvas };

    /// <summary>A shop's own items in each list (what the game's code adds; editing an item's text doesn't change it).</summary>
    public static ShopRandomCounts ShopOwnItems(ShopStock stock)
    {
        var (w, a, o) = ShopExtrasPatch.OwnItems[Array.IndexOf(ShopStockOrder, stock)];
        return new ShopRandomCounts(w, a, o);
    }

    // ═══════════════════════════════ state and settings ═══════════════════════════════

    public ShopExtrasState GetShopExtrasState() => GetShopExtrasState(out _);

    /// <summary>Off, On (version 1) or Unrecognized; <paramref name="detail"/> says what was found.</summary>
    public ShopExtrasState GetShopExtrasState(out string detail)
    {
        if (NotOnUs("More shop items aren't converted") is { } us)
        {
            detail = us;
            return ShopExtrasState.Unrecognized;
        }

        if (!ShopExtrasFit)
        {
            detail = "The file is too short for the shops' code.";
            return ShopExtrasState.Unrecognized;
        }

        var game = ShopExtrasPatch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Game);
        var patched = ShopExtrasPatch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Patched);
        var marked = BytesAre(ShopExtrasPatch.HeaderVa, ShopExtrasMark);
        if (game && !marked)
        {
            if (ShopExtrasPatch.Checks.Any(c => ReadU32(FileOffset(c.Va)) != c.Word))
            {
                detail = "The shop code isn't the game's, so the shops can't be given more items.";
                return ShopExtrasState.Unrecognized;
            }

            detail = "The shops sell the game's own items.";
            return ShopExtrasState.Off;
        }

        if (patched && marked && ReadU32(FileOffset(ShopExtrasPatch.HeaderVa) + 4) == ShopExtrasPatch.Version &&
            BytesAre(ShopExtrasPatch.CodeVa, Convert.FromBase64String(ShopExtrasPatch.FillCode)) &&
            BytesAre(ShopExtrasPatch.GuardVa, Convert.FromBase64String(ShopExtrasPatch.GuardCode)))
        {
            detail = $"In (version {ShopExtrasPatch.Version}).";
            return ShopExtrasState.On;
        }

        detail = patched || marked
            ? "The shops' patch is there, but not as WorldExplorer writes it."
            : "Another patch uses the shop code the patch needs.";
        return ShopExtrasState.Unrecognized;
    }

    private bool ShopExtrasFit => FileOffset(ShopExtrasPatch.HeaderEnd) <= _data.Length && Pool4InFile;

    /// <summary>The extra items, random counts and visits setting in the file (nothing when the patch isn't in).</summary>
    public ShopExtrasSettings GetShopExtras()
    {
        var s = new ShopExtrasSettings();
        if (GetShopExtrasState() != ShopExtrasState.On) return s;
        var h = FileOffset(ShopExtrasPatch.HeaderVa);
        s.FreshEachVisit = _data[h + ShopExtrasPatch.FreshAt] != 0;
        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            var stock = ShopStockOrder[si];
            var c = ShopExtrasPatch.CountsAt + 3 * si;
            var counts = new ShopRandomCounts(_data[h + c], _data[h + c + 1], _data[h + c + 2]);
            if (!counts.IsZero) s.Random[stock] = counts;
            var texts = Enumerable.Range(0, 3).SelectMany(list => ShopExtraRun(si, list)).ToList();
            if (texts.Count > 0) s.Items[stock] = texts;
        }

        return s;
    }

    /// <summary>The extra item texts of a stock (ShopStockOrder's index) and list, as the patch in the file has them. A run is
    /// texts one after another, each ending in 0, and ends with an empty one; 0xFF goes on at the (4-aligned) address after it.</summary>
    private List<string> ShopExtraRun(int stock, int list)
    {
        var texts = new List<string>();
        var a = ReadU32(FileOffset(ShopExtrasPatch.HeaderVa) + ShopExtrasPatch.RunsAt + 4 * (3 * stock + list));
        if (a == 0) return texts;
        var o = FileOffset((int)a);
        while (_data[o] != 0)
        {
            if (_data[o] == 0xFF)
            {
                var at = o + 4 & ~3;    // file offsets and addresses are 4-aligned alike (the segment starts at 0x1000)
                o = FileOffset((int)ReadU32(at));
                continue;
            }

            var e = Array.IndexOf(_data, (byte)0, o);
            texts.Add(Encoding.ASCII.GetString(_data, o, e - o));
            o = e + 1;
        }

        return texts;
    }

    /// <summary>Each extra item a shop sells (with the patch in), with its stock's short name, for the Corrosive and Wisdom &amp;
    /// Charisma uses lists.</summary>
    private IEnumerable<(string Where, string Text)> ShopExtraTexts()
    {
        if (GetShopExtrasState() != ShopExtrasState.On) yield break;
        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            for (var list = 0; list < 3; list++)
            {
                foreach (var t in ShopExtraRun(si, list)) yield return (ShopStockShortName(ShopStockOrder[si]), t);
            }
        }
    }

    /// <summary>The pool 4 stretches the patch uses in this file (none when it isn't in).</summary>
    public IReadOnlyList<int> ShopExtrasStretches()
    {
        if (GetShopExtrasState() != ShopExtrasState.On) return Array.Empty<int>();
        var mask = BitConverter.ToUInt64(_data, FileOffset(ShopExtrasPatch.HeaderVa + ShopExtrasPatch.MaskAt));
        return Pool4.Stretches.Select((s, i) => (s.Start, i)).Where(x => (mask >> x.i & 1) != 0).Select(x => x.Start).ToList();
    }

    /// <summary>The bytes of pool 4 the patch takes in this file (the stretches it uses, whole).</summary>
    public int ShopExtrasBytes => ShopExtrasStretches().Sum(s => Pool4End(s) - s);

    // ═══════════════════════════════ checking ═══════════════════════════════

    /// <summary>Each stock's extra items filed into its lists, in order: [stock][list]. Unknown items are left out.</summary>
    private static List<string>[][] FileShopExtras(ShopExtrasSettings s, IReadOnlyList<GameItem> items)
    {
        var lists = ShopStockOrder.Select(_ => new[] { new List<string>(), new List<string>(), new List<string>() }).ToArray();
        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            foreach (var text in s.ItemsOf(ShopStockOrder[si]))
            {
                var parsed = ItemText.Parse(text, items);
                if (parsed.ItemIndex >= 0) lists[si][(int)items[parsed.ItemIndex].Category].Add(text);
            }
        }

        return lists;
    }

    /// <summary>
    /// Why these settings can't be written (an item text the game wouldn't read as it is, a list over 64, no room in pool 4,
    /// the shop code or pool 4 used by something else), or null. <paramref name="items"/> is the item table to read the texts
    /// against (the file's when null).
    /// </summary>
    public string? ShopExtrasProblem(ShopExtrasSettings s, IReadOnlyList<GameItem>? items = null)
    {
        if (ItemsProblem() is { } itemsProblem) return itemsProblem;
        items ??= GetItems();
        foreach (var stock in ShopStockOrder)
        {
            foreach (var text in s.ItemsOf(stock))
            {
                var parsed = ItemText.Parse(text, items);
                if (!parsed.IsValid) return $"{ShopStockShortName(stock)}, extra item \"{text}\": {parsed.Problems[0]}";
            }

            var counts = s.RandomOf(stock);
            if (counts.Weapons < 0 || counts.Armour < 0 || counts.Other < 0)
                return $"{ShopStockShortName(stock)}: a number of random items below 0.";
        }

        var filed = FileShopExtras(s, items);
        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            var own = ShopOwnItems(ShopStockOrder[si]);
            foreach (var list in new[] { ItemCategory.Weapon, ItemCategory.Armour, ItemCategory.Other })
            {
                var total = own[list] + filed[si][(int)list].Count + s.RandomOf(ShopStockOrder[si])[list];
                if (total > ShopListCapacity)
                    return $"{ShopStockShortName(ShopStockOrder[si])}: {total} {ShopListName(list)}, more than the {ShopListCapacity} a list holds " +
                           $"({own[list]} of the shop's own, {filed[si][(int)list].Count} extra, {s.RandomOf(ShopStockOrder[si])[list]} random).";
            }
        }

        if (s.IsEmpty) return null;
        var state = GetShopExtrasState(out var detail);
        if (state == ShopExtrasState.Unrecognized) return detail;
        var work = this;
        if (state == ShopExtrasState.On)
        {
            work = new BgdaExecutable((byte[])_data.Clone(), FilePath);
            work.TakeShopExtrasOut();
        }

        foreach (var va in new[] { ShopExtrasPatch.CodeVa, ShopExtrasPatch.GuardVa, ShopExtrasPatch.HeaderVa })
        {
            if (work.Pool4StretchHolds(va) == Pool4Holds.Other)
                return $"Pool 4's stretch at 0x{va:X8}, which the shops' patch needs, is used by something else.";
        }

        return work.PlaceShopExtraTexts(filed, out _, out _, out _);
    }

    /// <summary>The bytes the extra items' texts take (with their ends and the runs' ends) and the room pool 4 has for them.</summary>
    public (int Used, int Room) ShopExtrasRoom(ShopExtrasSettings s, IReadOnlyList<GameItem>? items = null)
    {
        items ??= GetItems();
        var filed = FileShopExtras(s, items);
        var used = filed.Sum(st => st.Sum(l => l.Count == 0 ? 0 : l.Sum(t => t.Length + 1) + 1));
        var work = this;
        if (GetShopExtrasState() == ShopExtrasState.On)
        {
            work = new BgdaExecutable((byte[])_data.Clone(), FilePath);
            work.TakeShopExtrasOut();
        }

        var room = work.ShopTextAreas().Sum(a => a.End - a.Start);
        return (used, room);
    }

    /// <summary>A stock's name in a note: "Bartley", "Every shop on Extreme".</summary>
    public static string ShopStockShortName(ShopStock stock) => stock == ShopStock.Extreme ? "Every shop on Extreme" : stock.ToString();

    private static string ShopListName(ItemCategory list) => list switch
    {
        ItemCategory.Weapon => "weapons",
        ItemCategory.Armour => "armour pieces",
        _ => "other items"
    };

    // ═══════════════════════════════ writing ═══════════════════════════════

    /// <summary>
    /// Puts the patch in with these settings, or changes them; empty settings take it out. Throws
    /// <see cref="ArgumentException"/> for settings <see cref="ShopExtrasProblem"/> refuses and
    /// <see cref="InvalidOperationException"/> when the patch is there in a form WorldExplorer doesn't know.
    /// </summary>
    public void SetShopExtras(ShopExtrasSettings s)
    {
        var state = GetShopExtrasState(out var detail);
        if (state == ShopExtrasState.Unrecognized) throw new InvalidOperationException(detail);
        if (s.IsEmpty)
        {
            if (state == ShopExtrasState.On) TakeShopExtrasOut();
            return;
        }

        if (ShopExtrasProblem(s) is { } problem) throw new ArgumentException(problem);
        if (state == ShopExtrasState.On) TakeShopExtrasOut();
        var filed = FileShopExtras(s, GetItems());
        var error = PlaceShopExtraTexts(filed, out var where, out var writes, out var used);
        if (error != null) throw new ArgumentException(error);

        foreach (var start in used) Array.Clear(_data, FileOffset(start), Pool4End(start) - start);
        Convert.FromBase64String(ShopExtrasPatch.FillCode).CopyTo(_data, FileOffset(ShopExtrasPatch.CodeVa));
        Convert.FromBase64String(ShopExtrasPatch.GuardCode).CopyTo(_data, FileOffset(ShopExtrasPatch.GuardVa));
        var h = FileOffset(ShopExtrasPatch.HeaderVa);
        Convert.FromBase64String(ShopExtrasPatch.HeaderTemplate).CopyTo(_data, h);
        _data[h + ShopExtrasPatch.FreshAt] = (byte)(s.FreshEachVisit ? 1 : 0);
        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            var counts = s.RandomOf(ShopStockOrder[si]);
            _data[h + ShopExtrasPatch.CountsAt + 3 * si] = (byte)counts.Weapons;
            _data[h + ShopExtrasPatch.CountsAt + 3 * si + 1] = (byte)counts.Armour;
            _data[h + ShopExtrasPatch.CountsAt + 3 * si + 2] = (byte)counts.Other;
        }

        foreach (var ((si, list), va) in where)
            BitConverter.GetBytes((uint)va).CopyTo(_data, h + ShopExtrasPatch.RunsAt + 4 * (3 * si + list));
        ulong mask = 0;
        for (var i = 0; i < Pool4.Stretches.Length; i++)
            if (used.Contains(Pool4.Stretches[i].Start)) mask |= 1UL << i;
        BitConverter.GetBytes(mask).CopyTo(_data, h + ShopExtrasPatch.MaskAt);
        foreach (var (va, bytes) in writes) bytes.CopyTo(_data, FileOffset(va));
        foreach (var hook in ShopExtrasPatch.Hooks) WriteU32(FileOffset(hook.Va), hook.Patched);
    }

    /// <summary>Takes the patch out: the game's hook words, and the game's bytes in every pool 4 stretch it used.</summary>
    public void RemoveShopExtras()
    {
        var state = GetShopExtrasState(out var detail);
        if (state == ShopExtrasState.Unrecognized) throw new InvalidOperationException(detail);
        if (state == ShopExtrasState.On) TakeShopExtrasOut();
    }

    private void TakeShopExtrasOut()
    {
        var stretches = ShopExtrasStretches();
        foreach (var hook in ShopExtrasPatch.Hooks) WriteU32(FileOffset(hook.Va), hook.Game);
        foreach (var start in stretches) Pool4Original(start).CopyTo(_data, FileOffset(start));
    }

    /// <summary>Where item texts may go, in order (shoppatch.py's areas_of): the rest of the patch's three stretches, then pool
    /// 4's other stretches, by address, that hold the game's bytes or tripwires.</summary>
    private List<(int Start, int End, int Stretch)> ShopTextAreas()
    {
        var areas = new List<(int, int, int)>
        {
            (ShopExtrasPatch.FillEnd, ShopExtrasPatch.CodeEnd, ShopExtrasPatch.CodeVa),
            (ShopExtrasPatch.GuardCodeEnd, ShopExtrasPatch.GuardEnd, ShopExtrasPatch.GuardVa),
            (ShopExtrasPatch.HeaderVa + ShopExtrasPatch.HeaderSize, ShopExtrasPatch.HeaderEnd, ShopExtrasPatch.HeaderVa)
        };
        foreach (var (start, end, _) in Pool4.Stretches)
        {
            if (start is ShopExtrasPatch.CodeVa or ShopExtrasPatch.GuardVa or ShopExtrasPatch.HeaderVa) continue;
            if (Pool4StretchHolds(start) != Pool4Holds.Other) areas.Add((start, end, start));
        }

        return areas;
    }

    /// <summary>
    /// The runs of item texts placed through the areas as shoppatch.py's place_runs does: a run's start for each stock and
    /// list, the bytes to write, the stretches used (the patch's three always). Null, or why there is no room.
    /// </summary>
    private string? PlaceShopExtraTexts(List<string>[][] filed, out Dictionary<(int Stock, int List), int> where,
        out List<(int Va, byte[] Bytes)> writes, out HashSet<int> used)
    {
        var areas = ShopTextAreas();
        where = new Dictionary<(int, int), int>();
        writes = new List<(int, byte[])>();
        used = new HashSet<int> { ShopExtrasPatch.CodeVa, ShopExtrasPatch.GuardVa, ShopExtrasPatch.HeaderVa };
        var k = 0;
        var pos = areas[0].Start;

        int NextArea(int from, int need)
        {
            for (var j = from + 1; j < areas.Count; j++)
                if (areas[j].End - areas[j].Start >= need) return j;
            return -1;
        }

        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            for (var list = 0; list < 3; list++)
            {
                var texts = filed[si][list].Select(t => Encoding.ASCII.GetBytes(t + "\0")).ToList();
                if (texts.Count == 0) continue;
                var first = texts[0].Length + ShopExtrasPatch.GoOn;
                if (areas[k].End - pos < first)
                {
                    k = NextArea(k, first);
                    if (k < 0) return NoShopRoom();
                    pos = areas[k].Start;
                }

                where[(si, list)] = pos;
                used.Add(areas[k].Stretch);
                foreach (var t in texts)
                {
                    if (areas[k].End - pos < t.Length + ShopExtrasPatch.GoOn)
                    {
                        var j = NextArea(k, t.Length + ShopExtrasPatch.GoOn);
                        if (j < 0) return NoShopRoom();
                        var at = (pos + 4) & ~3;
                        var goOn = new byte[at - pos + 4];
                        goOn[0] = 0xFF;
                        BitConverter.GetBytes((uint)areas[j].Start).CopyTo(goOn, at - pos);
                        writes.Add((pos, goOn));
                        k = j;
                        pos = areas[j].Start;
                        used.Add(areas[k].Stretch);
                    }

                    writes.Add((pos, t));
                    pos += t.Length;
                }

                writes.Add((pos, new byte[] { 0 }));
                pos++;
            }
        }

        return null;
    }

    private static string NoShopRoom() =>
        "There isn't room in pool 4 for that many extra items' texts: take some out, or use shorter item text.";

    /// <summary>
    /// Throws <see cref="ArgumentException"/> when an extra item a shop sells no longer exists or is now of another kind
    /// than the list it was put in (an item renamed, removed or changed): the game would sell a shortbow, or put the item in
    /// the wrong list.
    /// </summary>
    private void CheckShopExtrasSellItems()
    {
        if (GetShopExtrasState() != ShopExtrasState.On) return;
        var items = GetItems();
        for (var si = 0; si < ShopStockOrder.Length; si++)
        {
            for (var list = 0; list < 3; list++)
            {
                foreach (var text in ShopExtraRun(si, list))
                {
                    var parsed = ItemText.Parse(text, items);
                    var where = $"{ShopStockShortName(ShopStockOrder[si])} sells \"{text}\" as an extra item";
                    if (parsed.ItemIndex < 0)
                        throw new ArgumentException($"{where}, but no item is called \"{text.Split('+')[0]}\" any more.");
                    if ((int)items[parsed.ItemIndex].Category != list)
                        throw new ArgumentException($"{where} in the {ShopListName((ItemCategory)list)}, but it isn't one any more.");
                }
            }
        }
    }
}
