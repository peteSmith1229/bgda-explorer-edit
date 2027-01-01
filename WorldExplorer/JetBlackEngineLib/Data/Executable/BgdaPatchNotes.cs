using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>An optional feature (a patch the original game hasn't got) and its state before and after.</summary>
public sealed record PatchNotesFeature(string Name, string Before, string After, bool OnBefore, bool OnAfter)
{
    public bool Changed => Before != After;
}

/// <summary>A part of the changes (XP per level, Items, ...): one line a change.</summary>
public sealed record PatchNotesSection(string Title, IReadOnlyList<string> Lines);

/// <summary>A file saved with the executable, for the notes' list of files.</summary>
public sealed record PatchNotesFile(string Name, string What, string? Path = null);

/// <summary>What <see cref="BgdaPatchNotes.Compare"/> found between two executables.</summary>
public sealed class PatchNotes
{
    /// <summary>The optional features either file has on (or doesn't recognise).</summary>
    public List<PatchNotesFeature> Features { get; } = new();

    public List<PatchNotesSection> Changes { get; } = new();

    public int ChangeCount => Changes.Sum(s => s.Lines.Count);

    public bool HasChanges => ChangeCount > 0 || Features.Any(f => f.Changed);
}

/// <summary>What the notes say around the comparison: title, date, the files.</summary>
public sealed class PatchNotesInfo
{
    public string Title { get; init; } = "Baldur's Gate: Dark Alliance — Patch Notes";
    public DateTime Date { get; init; } = DateTime.Now;

    /// <summary>Where the executable was saved, and its bytes (for the size and SHA-256).</summary>
    public string? SavedPath { get; init; }
    public byte[]? SavedBytes { get; init; }

    /// <summary>The executable the changes are counted from, and whether it was the original game's.</summary>
    public string? OpenedPath { get; init; }
    public bool OpenedIsOriginal { get; init; }

    /// <summary>Which of the game's versions the executable is.</summary>
    public BgdaVersion Version { get; init; }

    /// <summary>The other files saved with it (GTEXT.LMP, INVENTRY.LMP, ...).</summary>
    public IReadOnlyList<PatchNotesFile> OtherFiles { get; init; } = Array.Empty<PatchNotesFile>();

    /// <summary>Extra notes (what the save reported about the other files and cutscenes).</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    public string Tool { get; init; } = "WorldExplorer";
}

/// <summary>
/// Patch notes for a Baldur's Gate: Dark Alliance executable edited in Executable Tuning: what is different from the
/// executable it was made from (ideally the original game's), read back with the same readers the editor uses, so
/// every table and optional feature is described as the game will have it.
/// </summary>
public static class BgdaPatchNotes
{
    /// <summary>SHA-256 of the PAL SLES_506.72 as it is on the game disc.</summary>
    public const string OriginalSha256 = "25f1fafbfa7a896fc1e8ce7bdca19798cc1f017f7be3a1c0790e31dea5bbf46b";

    /// <summary>SHA-256 of the US SLUS_200.35 as it is on the game disc.</summary>
    public const string OriginalUsSha256 = "919b66ea2244d8b1cfceb81216ee76074a60658f6ad6e8db3422bcb2d9b8941c";

    public static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>True when <paramref name="data"/> is the original game's executable (EU or US), byte for byte.</summary>
    public static bool IsOriginalGame(byte[] data) => Sha256(data) is OriginalSha256 or OriginalUsSha256;

    // ─────────────────────────────────────────────────────────────────────────
    // Comparing
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// What <paramref name="after"/> has that <paramref name="before"/> hasn't: the optional features on in either,
    /// and every changed value. Monster HP is compared when both <see cref="BgdaMonsters"/> are given.
    /// </summary>
    public static PatchNotes Compare(BgdaExecutable before, BgdaExecutable after,
        BgdaMonsters? monstersBefore = null, BgdaMonsters? monstersAfter = null)
    {
        var notes = new PatchNotes();
        AddFeatures(notes, before, after);

        Section(notes, "XP per level", () => XpChanges(before, after));
        Section(notes, "Starting stats", () => StatChanges(before, after));
        Section(notes, "Feats & spells", () => FeatChanges(before, after));
        Section(notes, "Items", () => ItemChanges(before, after));
        Section(notes, "Item models", () => ModelChanges(before, after));
        Section(notes, "Shops", () => ShopChanges(before, after));
        Section(notes, BgdaExecutable.ShopExtrasName, () => ShopExtrasChanges(before, after));
        Section(notes, BgdaExecutable.LevelRowsName, () => LevelRowsChanges(before, after));
        Section(notes, BgdaExecutable.ActListsName, () => ActListsChanges(before, after));
        Section(notes, BgdaExecutable.MoreFlagsName, () => MoreFlagsChanges(before, after));
        Section(notes, "Enchant glow", () =>
            Diff(Read(() => (object)before.GetEnchantGlow()), Read(() => (object)after.GetEnchantGlow()), ""));
        Section(notes, "Glow styles", () => OnEither(before, after, e => e.GetGlowStylesState() == GlowStylesState.On)
            ? Diff(Read(before.GetGlowSettings), Read(after.GetGlowSettings), "")
            : Array.Empty<string>());
        Section(notes, "Corrosive and Corrosive Burst", () =>
            OnEither(before, after, e => e.GetCorrosiveState() is CorrosiveState.On or CorrosiveState.Outdated)
                ? Diff(Read(before.GetCorrosiveSettings), Read(after.GetCorrosiveSettings), "")
                : Array.Empty<string>());
        Section(notes, "Loot & effects", () => LootChanges(before, after));
        Section(notes, "Monster HP", () => MonsterChanges(monstersBefore, monstersAfter));
        Section(notes, "Three players", () => ThreePlayerChanges(before, after));
        Section(notes, "HUD layout (three players)", () => HudChanges(before, after));
        Section(notes, "Difficulty", () => DifficultyChanges(before, after));
        Section(notes, "Enhancements (borrowed spells and feats)", () => SpellChanges(before, after));
        return notes;
    }

    private static void Section(PatchNotes notes, string title, Func<IEnumerable<string>> lines)
    {
        List<string> list;
        try
        {
            list = lines().ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            list = new List<string> { $"Couldn't be compared: {ex.Message}" };
        }

        if (list.Count > 0) notes.Changes.Add(new PatchNotesSection(title, list));
    }

    /// <summary>The value, or null when this executable can't give it (a table its patches don't have).</summary>
    private static T? Read<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException
                                       or IndexOutOfRangeException or InvalidDataException)
        {
            return default;
        }
    }

    private static bool OnEither(BgdaExecutable before, BgdaExecutable after, Func<BgdaExecutable, bool> on) =>
        Read(() => on(before)) || Read(() => on(after));

    // ── optional features ──

    private static void AddFeatures(PatchNotes notes, BgdaExecutable before, BgdaExecutable after)
    {
        void Add(string name, Func<BgdaExecutable, (string Text, bool On)> state)
        {
            (string Text, bool On) Of(BgdaExecutable e)
            {
                try
                {
                    return state(e);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    return ("couldn't be read", false);
                }
            }

            var b = Of(before);
            var a = Of(after);
            if (!b.On && !a.On && b.Text == a.Text) return;   // as in the original game, in both
            notes.Features.Add(new PatchNotesFeature(name, b.Text, a.Text, b.On, a.On));
        }

        Add("Three-player co-op", e =>
        {
            var state = e.GetThreePlayerState(out _, out var build);
            var named = string.IsNullOrEmpty(build) ? "" : $" ({build})";
            return state switch
            {
                ThreePlayerState.On => ("on" + named, true),
                ThreePlayerState.Outdated => ("on, an older version" + named, true),
                ThreePlayerState.Off => ("off", false),
                _ => ("not recognised", false)
            };
        });
        Add("Custom HUD layout (three players)", e => State(e.GetHudLayoutState()));
        Add("Difficulty scaling table", e => State(e.GetDifficultyState()));
        Add("Glow styles", e => State(e.GetGlowStylesState()));
        Add("Corrosive and Corrosive Burst", e => State(e.GetCorrosiveState()));
        Add("Wisdom & Charisma", e => State(e.GetWisdomCharismaState()));
        Add(BgdaExecutable.ShopExtrasName, e => State(e.GetShopExtrasState()));
        Add(BgdaExecutable.LevelRowsName, e => State(e.GetLevelRowsState()));
        Add(BgdaExecutable.ActListsName, e => State(e.GetActListsState()));
        Add(BgdaExecutable.MoreFlagsName, e => State(e.GetMoreFlagsState()));
        Add("Who may use it", e => State(e.GetWhoMayUseState()));
        Add("Items lying in levels (ItemProp fix)", e => State(e.GetItemPropFixState()));
        Add("More item models", e => State(e.GetModelTableState()));
        Add("Borrowed spells and feats", e => State(e.GetBorrowedSpellsState()));
        Add("The new feats' \"Next Level\" lines", e => State(e.GetFeatPreviewState()));
        Add("Smarter Enemies", e => AiState(e, BgdaExecutable.EnemyAiSmarter));
        Add("Enemies Use Feats", e => AiState(e, BgdaExecutable.EnemyAiFeats));
        Add("Aggressive Bosses", e => AiState(e, BgdaExecutable.EnemyAiBosses));
        Add("Mini Beholders", e => State(e.GetMiniBeholdersState()));
        Add(BgdaExecutable.SpidersCardName, e => State(e.GetSpidersState()));
        Add(BgdaExecutable.ChampionsCardName, e => State(e.GetChampionsState()));
        Add(BgdaExecutable.ShadowsCardName, e => State(e.GetShadowsState()));
        Add(BgdaExecutable.WyrmlingsCardName, e => State(e.GetWyrmlingsState()));
        Add("Friendly Cats", e => State(e.GetFriendlyCatsState()));
        Add(BgdaExecutable.SpittingFishName, e => State(e.GetSpittingFishState()));
        Add(BgdaExecutable.PropsAwakeCardName, e => State(e.GetPropsAwakeState()));
        Add(BgdaExecutable.PropModelsCardName, e => State(e.GetPropModelsState()));
        Add(BgdaExecutable.ArmourSoftensCardName, e => e.GetArmourHalf() is { } half
            ? ($"on (armour class {N(half)} halves a blow)", true)
            : State(e.GetArmourSoftensState()));
    }

    /// <summary>Any of the patches' state enums, as words: on (On, Table, Moved), off (Off, Stock), ...</summary>
    private static (string Text, bool On) State(Enum state) => state.ToString() switch
    {
        "On" or "Table" or "Moved" => ("on", true),
        "Outdated" => ("on, an older version", true),
        "FirstVersion" => ("on, its first version", true),
        "Off" or "Stock" or "Unavailable" => ("off", false),
        _ => ("not recognised", false)
    };

    private static (string Text, bool On) AiState(BgdaExecutable e, int parts)
    {
        var has = e.GetEnemyAi() & parts;
        return has == 0 ? ("off", false) : has == parts ? ("on", true) : ("partly on", true);
    }

    // ── tables ──

    private static IEnumerable<string> XpChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = before.GetXpTable();
        var a = after.GetXpTable();
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            if (a[i] != b[i]) yield return $"Level {i + 1}: {N(b[i])} → {N(a[i])} XP";
        }

        var capBefore = before.GetXpCap();
        var capAfter = after.GetXpCap();
        if (capBefore != capAfter) yield return $"XP cap: {N(capBefore)} → {N(capAfter)}";
    }

    private static IEnumerable<string> StatChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = before.GetStatsTable();
        var a = after.GetStatsTable();
        for (var c = 0; c < a.GetLength(0); c++)
        {
            var changes = new List<string>();
            for (var s = 0; s < a.GetLength(1); s++)
            {
                if (a[c, s] != b[c, s]) changes.Add($"{BgdaExecutable.StatNames[s]} {b[c, s]} → {a[c, s]}");
            }

            if (changes.Count > 0) yield return $"{BgdaExecutable.ClassNames[c]}: {string.Join("; ", changes)}";
        }
    }

    private static IEnumerable<string> FeatChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = before.GetFeatSpells().ToDictionary(f => f.Index);
        foreach (var feat in after.GetFeatSpells())
        {
            if (!b.TryGetValue(feat.Index, out var old)) continue;
            var changes = Diff(old, feat, "", false, nameof(FeatSpell.Index), nameof(FeatSpell.DamageIsEditable),
                nameof(FeatSpell.EnergyPerSecond)).ToList();
            if (changes.Count > 0) yield return $"{feat.Name}: {string.Join("; ", changes)}";
        }
    }

    private static IEnumerable<string> ItemChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = before.GetItems();
        var a = after.GetItems();
        for (var i = 0; i < a.Count; i++)
        {
            var item = a[i];
            if (i >= b.Count)
            {
                yield return $"#{i} {item.Name}: added — {DescribeItem(item)}";
                continue;
            }

            var changes = ItemDiff(b[i], item).ToList();
            if (changes.Count > 0) yield return $"#{i} {item.Name}: {string.Join("; ", changes)}";
        }

        for (var i = a.Count; i < b.Count; i++) yield return $"#{i} {b[i].Name}: removed";
    }

    private static IEnumerable<string> ItemDiff(GameItem b, GameItem a)
    {
        if (a.Name != b.Name) yield return $"renamed from {b.Name}";
        if (a.Category != b.Category) yield return $"Category {Words(b.Category)} → {Words(a.Category)}";
        if (a.Slot != b.Slot) yield return $"Slot {Words(b.Slot)} → {Words(a.Slot)}";
        if (a.Stance != b.Stance) yield return $"Stance {Words(b.Stance)} → {Words(a.Stance)}";
        if (a.DamageMin != b.DamageMin || a.DamageMax != b.DamageMax)
            yield return $"Damage {b.DamageMin}-{b.DamageMax} → {a.DamageMin}-{a.DamageMax}";
        if (a.DamageType != b.DamageType) yield return $"Damage type {b.DamageType} → {a.DamageType}";
        if (a.Armour != b.Armour) yield return $"Armour {b.Armour} → {a.Armour}";
        if (a.Price != b.Price) yield return $"Price {N(b.Price)} → {N(a.Price)}";
        if (a.Weight != b.Weight) yield return $"Weight {Number(b.Weight)} → {Number(a.Weight)}";
        if (a.StackSize != b.StackSize) yield return $"Stack size {b.StackSize} → {a.StackSize}";
        if (a.Model != b.Model) yield return $"Model {b.Model} → {a.Model}";
        if (a.PickupModel != b.PickupModel) yield return $"Pickup model {b.PickupModel} → {a.PickupModel}";
        foreach (var change in FlagChanges(b.Flags, a.Flags)) yield return change;
        if (a.Glow != b.Glow) yield return $"Glow {b.Glow} → {a.Glow}";
        if (WhoMayUse.Normalize(a.UsableBy) != WhoMayUse.Normalize(b.UsableBy))
            yield return $"Who may use it: {WhoMayUse.Describe(b.UsableBy)} → {WhoMayUse.Describe(a.UsableBy)}";
    }

    /// <summary>The property bits: the +N, the looks, and each named bit gained or lost.</summary>
    private static IEnumerable<string> FlagChanges(ulong before, ulong after)
    {
        if (ItemBits.Enchantment(before) != ItemBits.Enchantment(after))
            yield return $"+N {ItemBits.Enchantment(before)} → {ItemBits.Enchantment(after)}";
        if (ItemBits.Looks(before) != ItemBits.Looks(after))
            yield return $"Looks {ItemBits.Looks(before)} → {ItemBits.Looks(after)}";
        foreach (var bit in ItemBits.All)
        {
            if (bit.Kind is ItemBitKind.Enchantment or ItemBitKind.Looks) continue;
            var had = ItemBits.Has(before, bit.Bit);
            var has = ItemBits.Has(after, bit.Bit);
            if (had != has) yield return (has ? "gains " : "loses ") + bit.Name;
        }
    }

    private static string DescribeItem(GameItem item)
    {
        var parts = new List<string> { Words(item.Category), Words(item.Slot) };
        if (item.DamageMax > 0) parts.Add($"damage {item.DamageMin}-{item.DamageMax}");
        if (item.Armour != 0) parts.Add($"armour {item.Armour}");
        parts.Add($"price {N(item.Price)}");
        parts.Add($"weight {Number(item.Weight)}");
        var flags = ItemBits.Describe(item.Flags);
        if (flags.Length > 0) parts.Add(flags);
        if (WhoMayUse.Normalize(item.UsableBy) != Heroes.Anyone) parts.Add(WhoMayUse.Describe(item.UsableBy));
        return string.Join(", ", parts);
    }

    private static IEnumerable<string> ModelChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = before.GetItemModels();
        var a = after.GetItemModels();
        for (var i = 0; i < a.Count; i++)
        {
            if (i >= b.Count)
            {
                yield return $"Model {i}: added — {a[i].Vif}, {a[i].Tex}";
                continue;
            }

            var changes = new List<string>();
            if (a[i].Vif != b[i].Vif) changes.Add($"{b[i].Vif} → {a[i].Vif}");
            if (a[i].Tex != b[i].Tex) changes.Add($"{b[i].Tex} → {a[i].Tex}");
            if (changes.Count > 0) yield return $"Model {i}: {string.Join("; ", changes)}";
        }
    }

    private static IEnumerable<string> ShopChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = Read(before.GetShopEntries);
        var a = Read(after.GetShopEntries);
        if (a == null || b == null) yield break;
        var position = new Dictionary<ShopStock, int>();
        for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
        {
            var entry = a[i];
            position[entry.Stock] = position.GetValueOrDefault(entry.Stock) + 1;
            if (entry.Text != b[i].Text)
                yield return $"{entry.Stock} #{position[entry.Stock]} ({Words(entry.List)}): {b[i].Text} → {entry.Text}";
        }
    }

    private static IEnumerable<string> ShopExtrasChanges(BgdaExecutable before, BgdaExecutable after)
    {
        bool On(BgdaExecutable e) => e.GetShopExtrasState() == ShopExtrasState.On;
        if (!OnEither(before, after, On)) yield break;
        var b = Read(() => On(before) ? before.GetShopExtras() : null) ?? new ShopExtrasSettings();
        var a = Read(() => On(after) ? after.GetShopExtras() : null) ?? new ShopExtrasSettings();
        foreach (var stock in Enum.GetValues<ShopStock>())
        {
            var items = b.ItemsOf(stock).ToList();
            foreach (var text in a.ItemsOf(stock))
            {
                if (!items.Remove(text)) yield return $"{stock}: extra item {text}";
            }

            foreach (var text in items) yield return $"{stock}: extra item {text} taken out";
            var rb = b.RandomOf(stock);
            var ra = a.RandomOf(stock);
            if (rb != ra)
                yield return $"{stock}: random items (weapons, armour, other) {rb.Weapons}, {rb.Armour}, {rb.Other} → " +
                             $"{ra.Weapons}, {ra.Armour}, {ra.Other}";
        }

        if (On(after) && a.FreshEachVisit != b.FreshEachVisit)
            yield return a.FreshEachVisit ? "New random items every visit" : "The same random items every visit";
    }

    private static string LevelRowText(LevelRowSetting l) => l.IsOwn
        ? $"{l.Name}: its own row, from {l.Base}, flags 0x{l.Flags:X8}" + (l.Level is { } level ? FormattableString.Invariant($", area level {level}") : "")
        : $"{l.Name}: uses the row of {l.Use}";

    private static IEnumerable<string> LevelRowsChanges(BgdaExecutable before, BgdaExecutable after)
    {
        bool On(BgdaExecutable e) => e.GetLevelRowsState() == LevelRowsState.On;
        if (!OnEither(before, after, On)) yield break;
        var b = (Read(() => On(before) ? before.GetLevelRowSettings() : null) ?? new List<LevelRowSetting>()).Select(LevelRowText).ToList();
        var a = (Read(() => On(after) ? after.GetLevelRowSettings() : null) ?? new List<LevelRowSetting>()).Select(LevelRowText).ToList();
        foreach (var line in a)
        {
            if (!b.Remove(line)) yield return line;
        }

        foreach (var line in b) yield return line + " (taken out)";
    }

    private static IEnumerable<string> ActListsChanges(BgdaExecutable before, BgdaExecutable after)
    {
        bool On(BgdaExecutable e) => e.GetActListsState() == ActListsState.On;
        if (!OnEither(before, after, On)) yield break;
        var b = Read(() => On(before) ? before.GetActListsSettings() : null) ?? ActListsSettings.None;
        var a = Read(() => On(after) ? after.GetActListsSettings() : null) ?? ActListsSettings.None;
        var old = b.Levels.Select(l => $"Act {l.Act}: {l.Name}, block {l.Block}").ToList();
        foreach (var l in a.Levels)
        {
            var line = $"Act {l.Act}: {l.Name}, block {l.Block}";
            if (!old.Remove(line)) yield return line;
        }

        foreach (var line in old) yield return line + " (taken out)";
        foreach (var act in new[] { 1, 2 })
        {
            foreach (var game in BgdaExecutable.ActListsStockLevels(act))
            {
                int Block(ActListsSettings s) => s.Resized.FirstOrDefault(l => l.Name == game.Name)?.Block ?? game.Block;
                if (Block(b) != Block(a)) yield return $"Act {act}: {game.Name}, block {Block(b)} → {Block(a)}";
            }
        }

        if (a.OwnNameAsKey != b.OwnNameAsKey)
            yield return a.OwnNameAsKey
                ? "A level the game has no name for shows its own name on the save/load screen"
                : "A level the game has no name for no longer shows its own name on the save/load screen";
    }

    private static IEnumerable<string> MoreFlagsChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = before.GetMoreFlags();
        var a = after.GetMoreFlags();
        if (b.SequenceEqual(a)) yield break;
        var added = a.Where(f => !b.Contains(f)).ToList();
        var gone = b.Where(f => !a.Contains(f)).ToList();
        static string List(IReadOnlyList<string> names) =>
            names.Count < 2 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
        if (added.Count > 0) yield return $"New story flag{(added.Count == 1 ? "" : "s")}: {List(added)}";
        if (gone.Count > 0)
            yield return $"Taken out: {List(gone)} (a save that has {(gone.Count == 1 ? "it" : "them")} set loses " +
                         $"{(gone.Count == 1 ? "it" : "them")} when it loads with this executable)";
        if (added.Count == 0 && gone.Count == 0) yield return $"The same flags in another order: {List(a)}";
    }

    private static IEnumerable<string> LootChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var mb = before.GetMaterialMultipliers();
        var ma = after.GetMaterialMultipliers();
        for (var i = 0; i < Math.Min(ma.Length, mb.Length); i++)
        {
            if (ma[i] != mb[i])
                yield return $"{ItemFormulas.Materials[i].Name} price multiplier: ×{Number(mb[i])} → ×{Number(ma[i])}";
        }

        var sb = before.GetStanceWeights();
        var sa = after.GetStanceWeights();
        for (var i = 0; i < Math.Min(sa.Length, sb.Length); i++)
        {
            if (sa[i] != sb[i]) yield return $"{Words((ItemStance)i)} stance weight: {Number(sb[i])} → {Number(sa[i])}";
        }

        foreach (var list in Enum.GetValues<LootModifierList>())
        {
            var b = before.GetLootModifiers(list);
            var a = after.GetLootModifiers(list);
            for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                var old = i < b.Length ? Bits(b[i]) : "none";
                var now = i < a.Length ? Bits(a[i]) : "none";
                if (old != now) yield return $"Random loot, {Words(list)} #{i + 1}: {old} → {now}";
            }
        }
    }

    private static IEnumerable<string> MonsterChanges(BgdaMonsters? before, BgdaMonsters? after)
    {
        if (before == null || after == null) yield break;
        var b = before.GetMonsters().GroupBy(m => (m.Name, m.PatchFileOffset)).ToDictionary(g => g.Key, g => g.First());
        foreach (var m in after.GetMonsters())
        {
            if (!b.TryGetValue((m.Name, m.PatchFileOffset), out var old)) continue;
            if (m.DirectHp != old.DirectHp) yield return $"{m.Name}: HP {N(old.DirectHp ?? 0)} → {N(m.DirectHp ?? 0)}";
            else if (m.Multiplier.HasValue && old.Multiplier.HasValue && Math.Abs(m.Multiplier.Value - old.Multiplier.Value) > 1e-6f)
                yield return $"{m.Name}: HP ×{Number(old.Multiplier.Value)} → ×{Number(m.Multiplier.Value)}";
        }
    }

    private static IEnumerable<string> ThreePlayerChanges(BgdaExecutable before, BgdaExecutable after)
    {
        static bool On(BgdaExecutable e) => e.GetThreePlayerState() is ThreePlayerState.On or ThreePlayerState.Outdated;
        if (!Read(() => On(after))) return Array.Empty<string>();
        // turned on now: its settings against the ready-made ones
        var wasOn = Read(() => On(before));
        var b = wasOn ? Read(before.GetThreePlayerSettings) : BgdaExecutable.DefaultThreePlayerSettings();
        var lines = Diff(b, Read(after.GetThreePlayerSettings), "").ToList();
        return wasOn ? lines : lines.Select(l => l + " (from the default)").ToList();
    }

    private static IEnumerable<string> HudChanges(BgdaExecutable before, BgdaExecutable after)
    {
        static bool On(BgdaExecutable e) => e.GetHudLayoutState() is HudLayoutState.On or HudLayoutState.Outdated;
        if (!Read(() => On(after))) yield break;
        var b = Read(() => On(before)) ? Read(before.GetHudLayout) ?? HudLayout.Default : HudLayout.Default;
        var a = Read(after.GetHudLayout);
        if (a == null) yield break;
        for (var player = 0; player < 3; player++)
        {
            foreach (var part in Enum.GetValues<HudPart>())
            {
                var pb = b[player, part];
                var pa = a[player, part];
                if (pa != pb)
                    yield return $"Player {player + 1} {Words(part)}: offset {pb.OffsetX}, {pb.OffsetY} at {pb.SizePercent}% → " +
                                 $"offset {pa.OffsetX}, {pa.OffsetY} at {pa.SizePercent}%";
            }

            if (a.IsSkillBarMirrored(player) != b.IsSkillBarMirrored(player))
                yield return $"Player {player + 1} skill bar " + (a.IsSkillBarMirrored(player) ? "mirrored" : "not mirrored");
        }
    }

    private static IEnumerable<string> DifficultyChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = Read(before.GetDifficultyScaling);
        var a = Read(after.GetDifficultyScaling);
        if (a == null || b == null) yield break;
        foreach (var (name, old, now) in new[]
                 {
                     ("Monster HP", b.MonsterHp, a.MonsterHp), ("Monster damage", b.MonsterDamage, a.MonsterDamage),
                     ("Monster level bonus", b.LevelBonus, a.LevelBonus), ("Boss HP", b.BossHp, a.BossHp)
                 })
        {
            for (var i = 0; i < Math.Min(old.Length, now.Length); i++)
            {
                if (old[i] != now[i])
                    yield return $"{name} on {BgdaExecutable.DifficultyNames[i]}: {Number(old[i])} → {Number(now[i])}";
            }
        }
    }

    private static IEnumerable<string> SpellChanges(BgdaExecutable before, BgdaExecutable after)
    {
        var b = Read(before.GetBorrowedSpells) ?? new Dictionary<BorrowedSpell, BorrowedSpellSettings>();
        var a = Read(after.GetBorrowedSpells) ?? new Dictionary<BorrowedSpell, BorrowedSpellSettings>();
        foreach (var spell in a.Keys.Union(b.Keys).OrderBy(s => s))
        {
            var info = BorrowedSpells.Info(spell);
            var name = $"{info.Title} for {info.Hero}";
            if (!b.TryGetValue(spell, out var old)) yield return $"{name}: added — {Summary(a[spell])}";
            else if (!a.TryGetValue(spell, out var now)) yield return $"{name}: taken out";
            else
            {
                var changes = Diff(old, now, "", false).ToList();
                if (changes.Count > 0) yield return $"{name}: {string.Join("; ", changes)}";
            }
        }
    }

    private static string Summary(object settings) =>
        string.Join(", ", Flatten(settings, "", 0).Select(p => $"{p.Path} {p.Value}"));

    // ─────────────────────────────────────────────────────────────────────────
    // Generic comparison of settings objects
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// "Name: old → new" for each value that differs, walking public properties, lists and dictionaries; without the
    /// colon (<paramref name="colon"/> false) for changes listed together after their owner's name.
    /// </summary>
    private static IEnumerable<string> Diff(object? before, object? after, string path, bool colon = true, params string[] skip)
    {
        if (before == null || after == null) yield break;
        var b = Flatten(before, path, 0, skip).ToList();
        var a = Flatten(after, path, 0, skip).ToList();
        var old = new Dictionary<string, string>();
        foreach (var (p, v) in b) old.TryAdd(p, v);
        var seen = new HashSet<string>();
        string Label(string p) => (p.Length == 0 ? "Value" : p) + (colon ? ":" : "");
        foreach (var (p, v) in a)
        {
            seen.Add(p);
            if (!old.TryGetValue(p, out var was)) yield return $"{Label(p)} {v} (new)";
            else if (was != v) yield return $"{Label(p)} {was} → {v}";
        }

        foreach (var (p, v) in b)
        {
            if (seen.Add(p)) yield return $"{Label(p)} {v} (taken out)";
        }
    }

    private static IEnumerable<(string Path, string Value)> Flatten(object? value, string path, int depth,
        params string[] skip)
    {
        if (value == null)
        {
            yield return (path, "none");
            yield break;
        }

        if (IsLeaf(value) || depth > 5)
        {
            yield return (path, Format(value));
            yield break;
        }

        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry e in dictionary)
            {
                foreach (var p in Flatten(e.Value, Join(path, Format(e.Key)), depth + 1)) yield return p;
            }

            yield break;
        }

        if (value is IEnumerable list)
        {
            var i = 0;
            foreach (var item in list)
            {
                i++;
                foreach (var p in Flatten(item, $"{(path.Length == 0 ? "#" : path + " ")}{i}", depth + 1)) yield return p;
            }

            yield break;
        }

        foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || skip.Contains(property.Name) || !property.CanRead) continue;
            object? v;
            try
            {
                v = property.GetValue(value);
            }
            catch (TargetInvocationException)
            {
                continue;
            }

            foreach (var p in Flatten(v, Join(path, Label(property.Name)), depth + 1)) yield return p;
        }
    }

    private static string Join(string path, string name) => path.Length == 0 ? name : $"{path} {name}";

    private static bool IsLeaf(object value) =>
        value is string or bool or Enum or Rgb or ItemGlow || value.GetType().IsPrimitive || value is decimal;

    private static string Format(object value) => value switch
    {
        bool b => b ? "yes" : "no",
        float f => Number(f),
        double d => d.ToString("0.###", CultureInfo.InvariantCulture),
        ulong bits => Bits(bits),
        Rgb rgb => $"RGB {rgb.R}, {rgb.G}, {rgb.B}",
        Enum e => Words(e),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Item property bits as their names (Flaming, +2 ...), or in hex when none is named.</summary>
    private static string Bits(ulong bits)
    {
        if (bits == 0) return "none";
        var names = ItemBits.Describe(bits);
        return names.Length > 0 ? names : $"0x{bits:X}";
    }

    /// <summary>The names Executable Tuning gives settings whose property names say less.</summary>
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["Markers"] = "Automap marker",
        ["XpValue"] = "Monster XP value",
        ["GoldPerDrop"] = "Gold per drop",
        ["ItemChance"] = "Item drop chance",
        ["GoldChance"] = "Gold drop chance",
        ["OrbDivisor"] = "Orb of Undeath damage divisor",
        ["SmallMapX"] = "Small map X",
        ["SmallMapY"] = "Small map Y",
        ["EnergyCost"] = "Energy cost",
        ["Coefficient"] = "Damage coefficient",
        ["Die"] = "Damage die",
        ["CriticalDie"] = "Critical damage die",
        ["PoisonSeconds"] = "Poison (seconds)",
        ["ResistedPoisonSeconds"] = "Poison when resisted (seconds)"
    };

    private static string Label(string property) => Labels.TryGetValue(property, out var label) ? label : Words(property);

    /// <summary>"DamageMin" → "Damage min", "MonsterHp" → "Monster HP"; an enum value the same way.</summary>
    private static string Words(object name)
    {
        var text = name.ToString() ?? "";
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(text[i - 1])) sb.Append(' ');
            sb.Append(c);
        }

        var words = sb.ToString().Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = words[i] switch
            {
                "Hp" => "HP",
                "Xp" => "XP",
                "Ai" => "AI",
                _ => i > 0 && words[i].Length > 1 && !words[i].Skip(1).Any(char.IsUpper) ? words[i].ToLowerInvariant() : words[i]
            };
        }

        return string.Join(" ", words);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Writing
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The notes as Markdown: title, date, files, a summary, the features on, every change, and notes.</summary>
    public static string ToMarkdown(PatchNotes notes, PatchNotesInfo info)
    {
        var md = new StringBuilder();
        md.AppendLine($"# {info.Title}").AppendLine();
        md.AppendLine($"**Date:** {info.Date.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture)}  ");
        if (info.SavedPath != null)
        {
            var size = info.SavedBytes != null ? $", {N(info.SavedBytes.Length)} bytes, SHA-256 {Sha256(info.SavedBytes)}" : "";
            md.AppendLine($"**Executable:** {Path.GetFileName(info.SavedPath)}{size}  ");
        }

        md.AppendLine("**Compared with:** " + (info.OpenedIsOriginal
            ? $"the original game's executable ({(info.Version == BgdaVersion.Us ? "US SLUS_200.35" : "PAL SLES_506.72")}, unmodified)  "
            : $"{(info.OpenedPath != null ? Path.GetFileName(info.OpenedPath) : "the executable")} as it was opened, which " +
              "isn't the original game's: changes made to it before are not listed below, but the features it has are  "));
        md.AppendLine($"**Made with:** {info.Tool} (Executable Tuning)").AppendLine();

        md.AppendLine("## Summary").AppendLine();
        var enabled = notes.Features.Where(f => f.OnAfter).ToList();
        var turnedOff = notes.Features.Where(f => f.OnBefore && !f.OnAfter).ToList();
        if (!notes.HasChanges && enabled.Count == 0)
        {
            md.AppendLine("- No changes: the executable is the same as the one it was made from.");
        }
        else
        {
            md.AppendLine(enabled.Count == 0
                ? "- No optional features on."
                : $"- {Count(enabled.Count, "optional feature")} on: {string.Join(", ", enabled.Select(f => f.Name + (f.OnBefore ? "" : " (new)")))}.");
            if (turnedOff.Count > 0) md.AppendLine($"- Turned off: {string.Join(", ", turnedOff.Select(f => f.Name))}.");
            md.AppendLine(notes.ChangeCount == 0
                ? "- No values changed."
                : $"- {Count(notes.ChangeCount, "change")}: {string.Join(", ", notes.Changes.Select(s => $"{s.Title} ({s.Lines.Count})"))}.");
        }

        md.AppendLine();

        if (notes.Features.Count > 0)
        {
            md.AppendLine("## Optional features").AppendLine();
            md.AppendLine("The original game has none of these; each is a patch WorldExplorer puts in.").AppendLine();
            md.AppendLine("| Feature | Before | Now |");
            md.AppendLine("|---|---|---|");
            foreach (var f in notes.Features)
            {
                var now = f.Changed ? $"**{f.After}**" : f.After;
                md.AppendLine($"| {Cell(f.Name)} | {Cell(f.Before)} | {Cell(now)} |");
            }

            md.AppendLine();
        }

        if (notes.Changes.Count > 0)
        {
            md.AppendLine("## Changes").AppendLine();
            foreach (var section in notes.Changes)
            {
                md.AppendLine($"### {section.Title}").AppendLine();
                foreach (var line in section.Lines) md.AppendLine($"- {line}");
                md.AppendLine();
            }
        }

        md.AppendLine("## Files").AppendLine();
        if (info.SavedPath != null) md.AppendLine($"- **{Path.GetFileName(info.SavedPath)}**: the game's executable — {info.SavedPath}");
        foreach (var file in info.OtherFiles)
        {
            md.AppendLine($"- **{file.Name}**: {file.What}" + (file.Path != null ? $" — {file.Path}" : ""));
        }

        md.AppendLine();
        md.AppendLine("## Installing").AppendLine();
        md.AppendLine("- Replace the executable in your game image with this one" +
                      (info.OtherFiles.Count > 0 ? ", and the other files listed above with the ones saved with it" : "") +
                      ". Keep the originals as a backup.");
        md.AppendLine("- Starting stats and XP apply to new characters and future level-ups; items, shops and loot to every " +
                      "game, saved ones too.");
        if (info.Version == BgdaVersion.Us) md.AppendLine($"- {BgdaExecutable.UsStateRoomNote}");
        foreach (var note in info.Notes) md.AppendLine($"- {note.Replace("\n\n", " ").Replace('\n', ' ')}");
        return md.ToString();
    }

    private static string Count(int n, string what) => n == 1 ? $"1 {what}" : $"{N(n)} {what}s";

    /// <summary>A whole number with thousands separators, the same on every PC.</summary>
    private static string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Cell(string text) => text.Replace("|", "\\|");
}
