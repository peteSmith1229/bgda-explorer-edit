// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/Us/BgdaExecutable.UsVersion.cs
//
// What works on the US engine file (SLUS_200.35), and what is what in its changes. How a US file is opened and saved is in
// BgdaUsVersion.cs, how changes are carried over in BgdaUsConverter.cs.
//
// Works on it: XP per level, starting stats, items, shops, loot, materials, glow colours, monster HP, difficulty scaling, story flags,
// friendly cats, new areas (level settings and saved state), the ItemProp fix, the Sword, Phase and Broodmother spiders, Shadows, and
// background characters that keep moving (one number, the same in both; not played on it yet). Everything else is refused in two places:
//   - the feature's own state (GetSpidersState and so on) says it isn't there to be used, with NotOnUs's reason, so the windows show
//     it switched off;
//   - UsConverter lets nothing change outside UsPlaces, so a change that got past the windows can't be saved.
// To add a feature: put its places in FindUsPlaces, its tables, text and numbers in UsShapeOf, its frame counts (and whatever else the US game
// counts differently) in UsConverter's Settled, take NotOnUs out of its state, and test it in the game.
//
// Level settings are the one feature laid out again for the US file (LevelRowsSite): a row must be a whole number of rows from the
// game's table, and the table and the free stretches moved by different amounts, so the EU places don't do.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

public partial class BgdaExecutable
{
    /// <summary>The US file this is (then <see cref="_data"/> is its EU twin), or null for an EU file.</summary>
    private readonly UsFile? _us;

    /// <summary>Which of the game's versions this engine file is.</summary>
    public BgdaVersion Version => _us == null ? BgdaVersion.Eu : BgdaVersion.Us;

    /// <summary>The engine file's name on this version's disc.</summary>
    public string DiscFileName => _us == null ? "SLES_506.72" : UsVersion.FileName;

    /// <summary>The version in words: "EU (PAL), SLES_506.72" or "US (NTSC), SLUS_200.35".</summary>
    public string VersionName => _us == null ? "EU (PAL), SLES_506.72" : "US (NTSC), " + UsVersion.FileName;

    /// <summary>True when this is the US file just as it is on the disc (saving it adds the EU version's room for saved state: <see cref="UsStateRoomNote"/>).</summary>
    public bool IsUsDiscFile { get; private init; }

    /// <summary>The frames this version shows in a second.</summary>
    public int FramesPerSecond => _us == null ? 50 : 60;

    /// <summary>Why something can't be used on this file when it is a US one (<paramref name="what"/>: "Shadows aren't converted"), or null.</summary>
    private string? NotOnUs(string what) => _us == null ? null : $"{what} for the US version ({UsVersion.FileName}) yet.";

    /// <summary>Why the feats and spells can't be changed on this file, or null when they can.</summary>
    public string? FeatsProblem() => NotOnUs("Feats and spells aren't converted");

    /// <summary>What every US file saved here has besides its changes (<see cref="UsVersion"/>'s StateRoom).</summary>
    public const string UsStateRoomNote =
        "US version: each level can remember as much as in the EU version (26 levels of Acts 1, 3 and 4 have less room in the US game's own " +
        "executable). Saves keep their size, and older saves still work.";

    /// <summary>A copy of this executable as it is now, edits included, to try something on.</summary>
    public BgdaExecutable Copy() => new((byte[])_data.Clone(), FilePath, _us);

    /// <summary>The file's bytes for an EU file, or a US one's twin turned back into a US file.</summary>
    private byte[] FileBytes() => _us == null ? (byte[])_data.Clone() : UsVersion.Save(_us, _data, UsShapeOf());

    /// <summary>The US file for a twin that something else has changed (<see cref="BgdaMonsters"/>).</summary>
    internal static byte[] UsFileBytes(UsFile us, byte[] twin, string path) => new BgdaExecutable(twin, path, us).FileBytes();

    /// <summary>
    /// Whether a lui of <paramref name="high"/> reaches this text in the US file too, where it is some 4 KB lower (an EU file: always). The shops' lui
    /// instructions hold the same high halves in both.
    /// </summary>
    private bool UsReaches(int va, uint high) =>
        _us == null || (UsVersion.ToUs(va) is { } there && there - (int)(high << 16) is >= short.MinValue and <= short.MaxValue);

    // ═══════════════════════════════ where changes may be ═══════════════════════════════

    /// <summary>
    /// Every place of the EU file that the features above write, and nothing else; and which of them are instructions of which the number is all
    /// that is edited (the monsters' health and the material multipliers). Worked out once, from the stock file.
    /// </summary>
    private static readonly Lazy<(List<(int Start, int End)> Allowed, HashSet<int> Numbers)> UsPlaces = new(FindUsPlaces);

    private static (List<(int Start, int End)> Allowed, HashSet<int> Numbers) FindUsPlaces()
    {
        var stock = new BgdaExecutable(UsVersion.StockEu, "");
        var list = new List<(int Start, int End)>();
        var numbers = new HashSet<int>(MaterialLuiVas);
        void Words(int va, int words = 1) => list.Add((va, va + 4 * words));
        void Bytes(int start, int size) => list.Add((start & ~3, (start + size + 3) & ~3));

        Words(XpTableOffset + VaToFile, XpTableCount);
        Words(StatsTableOffset + VaToFile, StatsClassCount * StatsPerClass);

        // items: the weights, loot lists, glow colours, models and items are one run of tables; then the names that can be written over
        Bytes(StanceWeightsVa, AddedItemsVa - StanceWeightsVa);
        void Name(int va)
        {
            if (va is not 0 && stock.CountReferences(va) == 1) Bytes(va, stock.SlotCapacity(va));
        }

        for (var i = FirstSpareItem; i <= LastSpareItem; i++) Name(stock.ReadInt(FileOffset(ItemTableVa) + i * ItemRecordSize + ItName));
        for (var m = 0; m < StockModelCount; m++)
        {
            Name(stock.ReadInt(FileOffset(StockModelTableVa) + m * ModelRecordSize));
            Name(stock.ReadInt(FileOffset(StockModelTableVa) + m * ModelRecordSize + 4));
        }

        foreach (var va in MaterialLuiVas) Words(va);
        foreach (var slot in ShopSlots)
        {
            Words(slot.AddiuVa);
            if (slot.OwnLui) Words(slot.LuiVa);
        }

        Bytes(ShopPoolStart, ShopPoolEnd - ShopPoolStart);

        Words(DifficultyPatch.StatOffset + VaToFile, StatWords);
        Words(DifficultyPatch.BossOffset + VaToFile, BossWords);
        foreach (var monster in BgdaMonsters.FromBytes(UsVersion.StockEu, "").GetMonsters().Where(m => m.IsEditable && UsVersion.FileToUs(m.PatchFileOffset) != null))
        {
            Words(monster.PatchFileOffset + VaToFile);
            numbers.Add(monster.PatchFileOffset + VaToFile);
        }

        foreach (var (va, _, _) in MoreFlagsPatch.Hooks) Words(va);
        foreach (var (start, size, _) in MoreFlagsPatch.Stretches) Bytes(start, size);

        Words(FriendlyCatsVa, CatGameEnd.Length);
        foreach (var (va, _, game, _) in CatSittingParts) Words(va, game.Length);

        Words(LevelRowsPatch.HookAt);
        foreach (var p in LevelRowsPatch.Pool) Bytes(p.Start, p.Bytes);
        Words(ActListsPatch.Counts, 4);
        Words(ActListsPatch.Pointers, 4);
        Words(ActListsPatch.NameWord1);
        Words(ActListsPatch.NameWord2);
        foreach (var i in ActListsPatch.Candidates) Bytes(Pool4.Stretches[i].Start, Pool4.Stretches[i].End - Pool4.Stretches[i].Start);
        Bytes(ActListsPatch.Region, ActListsPatch.Act4List - ActListsPatch.Region);
        Bytes(ActListsPatch.Store, ActListsPatch.StoreEnd - ActListsPatch.Store);

        Words(ItemPropFixVa);
        Words(PropsAwakePatch.Va);
        foreach (var hook in SpiderPatch.Hooks) Words(hook.Va);
        foreach (var (start, end, _) in SpiderPatch.Stretches) Bytes(start, end - start);
        foreach (var hook in ShadowPatch.Hooks) Words(hook.Va);
        foreach (var (start, end, _) in ShadowPatch.Stretches) Bytes(start, end - start);
        return (list, numbers);
    }

    /// <summary>What is what in the changes this twin has.</summary>
    private UsShape UsShapeOf()
    {
        var shape = new UsShape();
        shape.Allowed.AddRange(UsPlaces.Value.Allowed);
        shape.InstructionNumbers.UnionWith(UsPlaces.Value.Numbers);
        foreach (var slot in ShopSlots) shape.Pairs.Add((slot.LuiVa, slot.AddiuVa, slot.OwnLui));

        // the difficulty tables' floats, after their code
        if (GetDifficultyState() == DifficultyCodeState.Table)
        {
            shape.Numbers.Add((DifficultyPatch.StatOffset + VaToFile + 4 * DifficultyPatch.StatCode.Length, DifficultyPatch.StatOffset + VaToFile + 4 * StatWords));
            shape.Numbers.Add((DifficultyPatch.BossOffset + VaToFile + 4 * DifficultyPatch.BossCode.Length, DifficultyPatch.BossOffset + VaToFile + 4 * BossWords));
        }

        UsStoryFlags(shape);
        UsActLists(shape);
        UsLevelRows(shape);
        UsSpiders(shape);
        UsShadows(shape);
        return shape;
    }

    /// <summary>The story flags' new tables, along their links; the rest of their stretches are names.</summary>
    private void UsStoryFlags(UsShape shape)
    {
        var state = GetMoreFlagsState(out var detail);
        if (state == MoreFlagsState.Off) return;
        if (state != MoreFlagsState.On) throw new UsConversionException("the story flags aren't as WorldExplorer writes them (" + detail.TrimEnd('.') + ")");
        shape.Tables.Add((MoreFlagsPatch.Link, MoreFlagsPatch.Link + 4));
        for (var table = (int)VaWord(MoreFlagsPatch.Link); table != 0;)
        {
            var end = table;
            while (VaWord(end) != 0) end += 8;
            shape.Tables.Add((table, end + 8));
            table = (int)VaWord(end + 4);
        }

        foreach (var (start, size) in MoreFlagsPatch.DataStretches)
        {
            // (what is in both is a table: the text is what is left)
            var from = shape.Tables.Where(t => t.Start == start).Select(t => t.End).DefaultIfEmpty(start).First();
            if (from < start + size) shape.Text.Add((from, start + size));
        }
    }

    /// <summary>
    /// The act lists' own copies of an act's list; the rest of their stretches are names. Acts 1's and 2's, when they are written anew, are
    /// where the game has them, with their names after them. (The function that stores a level, which changes with them, is code like any other.)
    /// </summary>
    private void UsActLists(UsShape shape)
    {
        var state = GetActListsState(out var detail);
        if (state == ActListsState.Off) return;
        if (state != ActListsState.On) throw new UsConversionException("the levels' saved state isn't as WorldExplorer writes it (" + detail.TrimEnd('.') + ")");
        var packed = ActListsPacked();
        if (packed)
        {
            var end = (int)VaWord(ActListsPatch.Pointers + 4) + 8 * (int)VaWord(ActListsPatch.Counts + 4);
            shape.Tables.Add((ActListsPatch.Region, end));
            if (end < ActListsPatch.Act4List) shape.Text.Add((end, ActListsPatch.Act4List));
        }

        for (var act = packed ? 2 : 0; act < 4; act++)
        {
            var list = (int)VaWord(ActListsPatch.Pointers + 4 * act);
            if (list == ActListsPatch.StockPointers[act]) continue;
            var end = list + 8 * (int)VaWord(ActListsPatch.Counts + 4 * act);
            shape.Tables.Add((list, end));
            shape.Text.Add((end, Pool4.Stretches[ActListsStretchOf(list)].End));
        }
    }

    /// <summary>The level settings, laid out for the US file.</summary>
    private void UsLevelRows(UsShape shape)
    {
        var state = GetLevelRowsState(out var detail);
        if (state == LevelRowsState.Off) return;
        if (state != LevelRowsState.On) throw new UsConversionException("the level settings aren't as WorldExplorer writes them (" + detail.TrimEnd('.') + ")");
        shape.Done.Add((LevelRowsPatch.HookAt, LevelRowsPatch.HookAt + 4));
        foreach (var p in LevelRowsPatch.Pool) shape.Done.Add((p.Start, p.Start + p.Bytes));
        shape.Writes.AddRange(LevelRowsWritesFor(LevelRowsSite.Us, GetLevelRowSettings()));
    }

    /// <summary>
    /// The stretches of the spiders patch that hold data: their numbers and the names of their properties, the tints, and the Broodmother's.
    /// The rest of its stretches are code.
    /// </summary>
    private static readonly int[] SpiderDataStretches = { SpiderPatch.DataVa, 0x00222F28, 0x00204C10 };

    /// <summary>
    /// The Shadows' draw is in two pieces, and the second (at 0x0019683C) reads the patch's numbers off the lui of the first: where that lui is, and
    /// the loads.
    /// </summary>
    private const int ShadowDrawLui = 0x00208814;

    private static readonly int[] ShadowDrawLoads = { 0x001969A0, 0x001969A8, 0x001969B0, 0x001969B8, 0x001969C0, 0x001969C8 };

    private void UsSpiders(UsShape shape)
    {
        var state = GetSpidersState(out var detail);
        if (state == SpidersState.Off) return;
        if (state != SpidersState.On) throw new UsConversionException("the new spiders aren't as WorldExplorer writes them (" + detail.TrimEnd('.') + ")");
        foreach (var data in SpiderDataStretches)
        {
            var (start, end, _) = SpiderPatch.Stretches.Single(s => s.Start == data);
            shape.Numbers.Add((start, end));
        }
    }

    /// <summary>The Shadows' numbers, their vtable, and the one address made in two pieces of their code.</summary>
    private void UsShadows(UsShape shape)
    {
        var state = GetShadowsState(out var detail);
        if (state == ShadowsState.Off) return;
        if (state != ShadowsState.On) throw new UsConversionException("the Shadows aren't as WorldExplorer writes them (" + detail.TrimEnd('.') + ")");
        var (start, end, _) = ShadowPatch.Stretches.Single(s => s.Start == ShadowPatch.DataVa);
        shape.Numbers.Add((start, end));
        (start, end, _) = ShadowPatch.Stretches.Single(s => s.Start == ShadowPatch.VtableVa);
        shape.Tables.Add((start, end));
        foreach (var low in ShadowDrawLoads) shape.Pairs.Add((ShadowDrawLui, low, false));
    }
}
