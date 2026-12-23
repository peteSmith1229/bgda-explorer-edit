// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.ModelTable.cs
//
// More item models (SLES_506.72, PAL). Items are drawn held, on the ground, in the inventory and in the shops with models
// of EQUIPMNT.LMP named by the model table: 108 records {vif name, tex name, loaded vif, loaded tex} at VA 0x002A79C8,
// ended by a record whose vif name is zero. FUN_00183388 loads them all at start-up (equipmnt.lmp stays in memory) and
// walks the table to its zero record, so the count is the table's own. The item table starts 16 bytes after the zero
// record, so the table can't grow where it is.
//
// MOVING IT. 33 lui instructions form the table's address (45 addiu/lw with them; two form +0xC); every other access
// goes through those. The same 45 are in the stock game and every tested build. The feats patch's Phase Axe also keeps
// record 6's address in its seventh data block. The table moves to the end of the room the three-player patch frees
// after the item table (BgdaExecutable.Items.cs), room for 160 records at 0x002A9D00-0x002AA700, and added items keep
// the room before it. The 33 lui and 45 lo instructions are rewritten for the new address, and so is Phase Axe's pointer.
// The old table's records 0-6 stay (the feats patch checks their names); records 7-107 are cleared and hold the names
// of added models (8-aligned strings, 1,616 bytes).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Where an executable's model table is.</summary>
public enum ModelTableState
{
    /// <summary>The game's own place (0x002A79C8), 108 models and no room for more.</summary>
    Stock,

    /// <summary>Moved to the end of the room after the item table by WorldExplorer, with room for more models.</summary>
    Moved,

    /// <summary>The instructions that point at it aren't the game's or WorldExplorer's: it can't be moved or read.</summary>
    Unknown
}

public partial class BgdaExecutable
{
    /// <summary>Where the game keeps the model table.</summary>
    public const int StockModelTableVa = 0x002A79C8;

    /// <summary>The game's own models.</summary>
    public const int StockModelCount = 108;

    /// <summary>Records the moved table has room for (its zero record included).</summary>
    public const int MovedModelCapacity = 160;

    /// <summary>Where WorldExplorer moves the model table: the end of the room after the item table.</summary>
    public const int MovedModelTableVa = AddedItemsEndVa - MovedModelCapacity * ModelRecordSize;

    /// <summary>The names of added models go in the old table's records 7-107 (records 0-6 stay: the feats patch checks them).</summary>
    public const int ModelNamePoolVa = StockModelTableVa + 7 * ModelRecordSize, ModelNamePoolEndVa = StockModelTableVa + StockModelCount * ModelRecordSize;

    /// <summary>
    /// The instructions that form the model table's address, as the stock game has them: each lui, and the addiu or lw
    /// that adds its low half (and the offset from the table's start it forms: 0, or 0xC at two).
    /// </summary>
    private static readonly (int LuiVa, uint Lui, (int Va, uint Word, int Offset)[] Uses)[] ModelTableSites =
    {
        (0x00115DCC, 0x3C05002A, new[] { (0x00115E24, 0x24A779C8u, 0x0), (0x00115E5C, 0x24A579C8u, 0x0) }),
        (0x001172FC, 0x3C05002A, new[] { (0x00117348, 0x24A779C8u, 0x0), (0x00117380, 0x24A579C8u, 0x0) }),
        (0x00117620, 0x3C05002A, new[] { (0x00117670, 0x24A779C8u, 0x0), (0x001176A8, 0x24A579C8u, 0x0) }),
        (0x00117AD0, 0x3C05002A, new[] { (0x00117B2C, 0x24A779C8u, 0x0), (0x00117B64, 0x24A579C8u, 0x0) }),
        (0x0011E080, 0x3C09002A, new[] { (0x0011E088, 0x252479C8u, 0x0), (0x0011E0CC, 0x252879C8u, 0x0) }),
        (0x0011E268, 0x3C08002A, new[] { (0x0011E290, 0x250579C8u, 0x0), (0x0011E2C8, 0x250679C8u, 0x0) }),
        (0x0011E9B4, 0x3C09002A, new[] { (0x0011E9BC, 0x252379C8u, 0x0) }),
        (0x0011E9D8, 0x3C04002A, new[] { (0x0011E9F8, 0x248279C8u, 0x0) }),
        (0x0011ED58, 0x3C05002A, new[] { (0x0011EDAC, 0x24A779C8u, 0x0), (0x0011EDE4, 0x24A579C8u, 0x0) }),
        (0x0011F36C, 0x3C05002A, new[] { (0x0011F3A8, 0x24A779C8u, 0x0), (0x0011F3E0, 0x24A579C8u, 0x0) }),
        (0x0011F5D0, 0x3C05002A, new[] { (0x0011F60C, 0x24A779C8u, 0x0), (0x0011F644, 0x24A579C8u, 0x0) }),
        (0x0015BC6C, 0x3C02002A, new[] { (0x0015BC78, 0x245779C8u, 0x0) }),
        (0x0015BE38, 0x3C02002A, new[] { (0x0015BE40, 0x244279D4u, 0xC) }),
        (0x0015C080, 0x3C02002A, new[] { (0x0015C088, 0x244279D4u, 0xC) }),
        (0x0015C090, 0x3C02002A, new[] { (0x0015C098, 0x244279C8u, 0x0) }),
        (0x0015F100, 0x3C0C002A, new[] { (0x0015F108, 0x258C79C8u, 0x0) }),
        (0x0015F1D8, 0x3C0C002A, new[] { (0x0015F20C, 0x258C79C8u, 0x0) }),
        (0x0015F2E8, 0x3C0C002A, new[] { (0x0015F2F0, 0x258C79C8u, 0x0) }),
        (0x00175340, 0x3C06002A, new[] { (0x00175350, 0x24C579C8u, 0x0), (0x0017538C, 0x24C479C8u, 0x0) }),
        (0x001753C0, 0x3C04002A, new[] { (0x001753C8, 0x248479C8u, 0x0) }),
        (0x0018339C, 0x3C14002A, new[] { (0x001833C0, 0x8E8379C8u, 0x0), (0x001833D0, 0x269079C8u, 0x0), (0x00183424, 0x269079C8u, 0x0) }),
        (0x0018FD48, 0x3C02002A, new[] { (0x0018FD50, 0x244279C8u, 0x0) }),
        (0x0019234C, 0x3C05002A, new[] { (0x00192354, 0x24A579C8u, 0x0) }),
        (0x00193190, 0x3C06002A, new[] { (0x001931A0, 0x24C679C8u, 0x0) }),
        (0x00193390, 0x3C07002A, new[] { (0x001933A0, 0x24E779C8u, 0x0) }),
        (0x00193838, 0x3C06002A, new[] { (0x00193848, 0x24C679C8u, 0x0) }),
        (0x001A3B04, 0x3C04002A, new[] { (0x001A3B0C, 0x248479C8u, 0x0) }),
        (0x001B291C, 0x3C07002A, new[] { (0x001B2924, 0x24E779C8u, 0x0) }),
        (0x001B29FC, 0x3C04002A, new[] { (0x001B2A04, 0x248479C8u, 0x0) }),
        (0x001B6B70, 0x3C04002A, new[] { (0x001B6B78, 0x248479C8u, 0x0) }),
        (0x001C73B0, 0x3C07002A, new[] { (0x001C73B8, 0x24E779C8u, 0x0) }),
        (0x001DA8C8, 0x3C02002A, new[] { (0x001DA8D0, 0x244279C8u, 0x0) }),
        (0x001DF1F4, 0x3C02002A, new[] { (0x001DF1FC, 0x244279C8u, 0x0) }),
    };

    /// <summary>Phase Axe (feats patch, seventh data block) keeps the address of record 6, the game's axe4.</summary>
    private const int PhaseAxeModelRecord = 6;

    /// <summary>The words the sites hold for a table at <paramref name="tableVa"/>.</summary>
    private static IEnumerable<(int Va, uint Word)> ModelTableSiteWords(int tableVa)
    {
        foreach (var (luiVa, lui, uses) in ModelTableSites)
        {
            var hi = (uint)((tableVa + 0x8000) >> 16);
            yield return (luiVa, (lui & 0xFFFF0000) | hi);
            foreach (var (va, word, offset) in uses)
            {
                var lo = (uint)(tableVa + offset - (int)(hi << 16)) & 0xFFFF;
                yield return (va, (word & 0xFFFF0000) | lo);
            }
        }
    }

    /// <summary>Where the model table is, and whether it is the game's or WorldExplorer's moved one.</summary>
    public ModelTableState GetModelTableState()
    {
        if (_data.Length < FileOffset(AddedItemsEndVa)) return ModelTableState.Unknown;
        bool Are(int tableVa) => ModelTableSiteWords(tableVa).All(s => ReadU32(FileOffset(s.Va)) == s.Word);
        if (Are(StockModelTableVa)) return ModelTableState.Stock;
        return Are(MovedModelTableVa) ? ModelTableState.Moved : ModelTableState.Unknown;
    }

    /// <summary>The model table's address (the stock one unless WorldExplorer moved it).</summary>
    public int ModelTableVa => GetModelTableState() == ModelTableState.Moved ? MovedModelTableVa : StockModelTableVa;

    /// <summary>The records the table can hold before its zero record.</summary>
    public int ModelCapacity => GetModelTableState() == ModelTableState.Moved ? MovedModelCapacity - 1 : StockModelCount;

    /// <summary>The models: the records before the first whose vif name is zero, as the game's loader counts them.</summary>
    public int ModelCount
    {
        get
        {
            var table = FileOffset(ModelTableVa);
            var n = 0;
            while (n < ModelCapacity && ReadU32(table + n * ModelRecordSize) != 0) n++;
            return n;
        }
    }

    /// <summary>The models added after the game's 108.</summary>
    public int AddedModelCount => Math.Max(0, ModelCount - StockModelCount);

    /// <summary>The end of the room added items can use: the moved model table's start, or the three-player menu text.</summary>
    public int AddedItemsEnd => GetModelTableState() == ModelTableState.Moved ? MovedModelTableVa : AddedItemsEndVa;

    /// <summary>The bytes after the game's item records that added items can use (5,944, or 3,384 with the model table moved).</summary>
    public int AddedItemsRoom => AddedItemsEnd - AddedItemsVa;

    /// <summary>Why the model table can't be moved (so models can't be added), or null.</summary>
    public string? ModelTableMoveProblem()
    {
        if (NotOnUs("Adding models needs the three-player patch, which isn't converted") is { } us) return us;
        var state = GetModelTableState();
        if (state == ModelTableState.Moved) return "The model table has already been moved.";
        if (state == ModelTableState.Unknown) return "The instructions that point at the model table aren't the game's.";
        if (ItemsProblem() is { } items) return items;
        if (ItemRoomProblem() is { } room)
        {
            return RoomReason(out var stock) != null && stock
                ? "Adding models needs three players: the model table moves into the room after the item table, which the game uses for " +
                  "the HUD's data until the three-player patch moves it. Turn on three players (Three Players tab) and save first."
                : "The model table moves into the room after the item table: " + room;
        }
        if (ModelCount != StockModelCount) return $"The model table has {ModelCount} models, not the game's {StockModelCount}.";
        if (AddedItemsUsedEnd() > MovedModelTableVa)
            return $"The added items reach 0x{AddedItemsUsedEnd():X8}; the model table needs the room's last {MovedModelCapacity * ModelRecordSize:N0} bytes " +
                   $"(from 0x{MovedModelTableVa:X8}). Remove some added items or shorten their names.";

        // anything else pointing into the table would be left behind
        var known = new HashSet<int>(ModelTableSites.SelectMany(s => s.Uses.Select(u => u.Va)));
        foreach (var (target, code) in CodeReferenceMap())
        {
            if (target is < StockModelTableVa or >= StockModelTableVa + (StockModelCount + 1) * ModelRecordSize) continue;
            var other = code.FirstOrDefault(va => !known.Contains(va));
            if (other != 0) return $"The code at 0x{other:X8} points at the model table in a way WorldExplorer doesn't know.";
        }

        var axe = PhaseAxePointerOffset();
        for (var at = 0x1000; at + 4 <= _data.Length; at += 4)
        {
            if (at == axe) continue;
            var w = (int)ReadU32(at);
            if (w is >= StockModelTableVa and < StockModelTableVa + (StockModelCount + 1) * ModelRecordSize)
                return $"The word at 0x{at + VaToFile:X8} points at the model table.";
        }

        return null;
    }

    /// <summary>The file offset of Phase Axe's model pointer when the feats patch's seventh block is there, else -1.</summary>
    private int PhaseAxePointerOffset()
    {
        var at = FileOffset(FeatPatch.Data7Va);
        if (at + FeatPatch.Data7Size > _data.Length || !_data.AsSpan(at, 4).SequenceEqual(Encoding.ASCII.GetBytes(FeatPatch.Data7Mark))) return -1;
        var pointer = at + FeatPatch.AxeModelAt;
        var w = (int)ReadU32(pointer);
        return w == StockModelTableVa + PhaseAxeModelRecord * ModelRecordSize || w == MovedModelTableVa + PhaseAxeModelRecord * ModelRecordSize
            ? pointer
            : -1;
    }

    /// <summary>Record 6's address in the current table: what Phase Axe's model pointer must hold.</summary>
    internal int PhaseAxeModelVa => ModelTableVa + PhaseAxeModelRecord * ModelRecordSize;

    /// <summary>
    /// Moves the model table to the end of the room after the item table (<see cref="MovedModelTableVa"/>), with room for
    /// <see cref="MovedModelCapacity"/> - 1 models. Every instruction that points at it and Phase Axe's model pointer are
    /// rewritten; the old table's records 7-107 are cleared to hold added models' names. Throws
    /// <see cref="InvalidOperationException"/> with <see cref="ModelTableMoveProblem"/>'s reason when it can't be moved.
    /// </summary>
    public void MoveModelTable()
    {
        if (ModelTableMoveProblem() is { } problem) throw new InvalidOperationException(problem);
        var from = FileOffset(StockModelTableVa);
        var to = FileOffset(MovedModelTableVa);
        Array.Clear(_data, to, MovedModelCapacity * ModelRecordSize);
        for (var m = 0; m < StockModelCount; m++)
        {
            WriteInt(to + m * ModelRecordSize, (int)ReadU32(from + m * ModelRecordSize));
            WriteInt(to + m * ModelRecordSize + 4, (int)ReadU32(from + m * ModelRecordSize + 4));
        }

        var axe = PhaseAxePointerOffset();
        foreach (var (va, word) in ModelTableSiteWords(MovedModelTableVa)) WriteInt(FileOffset(va), (int)word);
        if (axe >= 0) WriteInt(axe, MovedModelTableVa + PhaseAxeModelRecord * ModelRecordSize);
        Array.Clear(_data, FileOffset(ModelNamePoolVa), ModelNamePoolEndVa - ModelNamePoolVa);
        ForgetReferences();
    }

    /// <summary>
    /// Adds a model after the last one (moving the table first when it hasn't been) and returns its index. A name another
    /// model has is shared with it; a new one is written in the name room (the old table's place). Throws
    /// <see cref="ArgumentException"/> for a bad name and <see cref="InvalidOperationException"/> when there is no room.
    /// </summary>
    public int AddItemModel(string vif, string tex)
    {
        RequireItems();
        CheckFileName(vif, ".vif");
        CheckFileName(tex, ".tex");
        if (GetModelTableState() == ModelTableState.Stock) MoveModelTable();
        if (GetModelTableState() != ModelTableState.Moved) throw new InvalidOperationException("The model table can't be used.");
        var index = ModelCount;
        if (index >= ModelCapacity) throw new InvalidOperationException($"The model table is full ({ModelCapacity} models).");
        var sharedVif = ModelNameVa(vif);
        var vifVa = sharedVif ?? AllocateModelName(vif);
        int texVa;
        try
        {
            texVa = ModelNameVa(tex) ?? AllocateModelName(tex);
        }
        catch (InvalidOperationException) when (sharedVif == null)
        {
            Array.Clear(_data, FileOffset(vifVa), vif.Length);   // no room for the second name: the first goes too
            throw;
        }
        var r = FileOffset(MovedModelTableVa) + index * ModelRecordSize;
        WriteInt(r, vifVa);
        WriteInt(r + 4, texVa);
        ForgetReferences();
        return index;
    }

    /// <summary>
    /// Takes out the last added model (refused when an item uses it); its names go too unless another model shares them.
    /// </summary>
    public void RemoveLastAddedModel()
    {
        RequireItems();
        var count = ModelCount;
        if (GetModelTableState() != ModelTableState.Moved || count <= StockModelCount)
            throw new InvalidOperationException("There is no added model to take out.");
        var last = count - 1;
        if (GetItems().FirstOrDefault(i => i.PickupModel == last || (!i.WornFromArmorYak && last >= i.Model && last < i.Model + ItemBits.Looks(i.Flags))) is { } user)
            throw new InvalidOperationException($"Model {last} is used by {user.Name}.");
        var r = FileOffset(MovedModelTableVa) + last * ModelRecordSize;
        var names = new[] { (int)ReadU32(r), (int)ReadU32(r + 4) };
        Array.Clear(_data, r, ModelRecordSize);
        foreach (var va in names.Distinct())
        {
            if (va is < ModelNamePoolVa or >= ModelNamePoolEndVa) continue;
            if (Enumerable.Range(0, last).Any(m => ReadU32(FileOffset(MovedModelTableVa) + m * ModelRecordSize) == va ||
                                                   ReadU32(FileOffset(MovedModelTableVa) + m * ModelRecordSize + 4) == va)) continue;
            var at = FileOffset(va);
            while (_data[at] != 0) _data[at++] = 0;
        }

        ForgetReferences();
    }

    /// <summary>Why <paramref name="vif"/> and <paramref name="tex"/> can't be a new model's files, or null.</summary>
    public static string? CheckModelFileNames(string vif, string tex)
    {
        if (vif.Length == 0 || tex.Length == 0) return "Type the .vif and .tex file names (files in EQUIPMNT.LMP).";
        try
        {
            CheckFileName(vif, ".vif");
            CheckFileName(tex, ".tex");
            return null;
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }

    /// <summary>A name some model already has (its address), or null.</summary>
    private int? ModelNameVa(string name)
    {
        var table = FileOffset(ModelTableVa);
        for (var k = 0; k < ModelCount * 2; k++)
        {
            var va = (int)ReadU32(table + (k / 2) * ModelRecordSize + (k % 2) * 4);
            if (StringAt((uint)va) == name) return va;
        }

        return null;
    }

    /// <summary>The name room's bytes no name uses.</summary>
    public int ModelNameRoomLeft()
    {
        if (GetModelTableState() != ModelTableState.Moved) return 0;
        var free = 0;
        for (var va = ModelNamePoolVa; va < ModelNamePoolEndVa; va += 8)
        {
            if (_data.AsSpan(FileOffset(va), 8).ToArray().All(b => b == 0) && (va == ModelNamePoolVa || _data[FileOffset(va) - 1] == 0)) free += 8;
        }

        return free;
    }

    /// <summary>Writes a new name in the first free 8-aligned stretch of the name room (after a NUL, so never inside a name).</summary>
    private int AllocateModelName(string name)
    {
        var size = (name.Length + 1 + 7) & ~7;
        for (var va = ModelNamePoolVa; va + size <= ModelNamePoolEndVa; va += 8)
        {
            var at = FileOffset(va);
            if (va > ModelNamePoolVa && _data[at - 1] != 0) continue;
            if (!_data.AsSpan(at, size).ToArray().All(b => b == 0)) continue;
            Encoding.ASCII.GetBytes(name).CopyTo(_data, at);
            return va;
        }

        throw new InvalidOperationException($"There is no room left for the model name \"{name}\" ({ModelNameRoomLeft():N0} bytes free in pieces).");
    }

    /// <summary>Every code address the reference scan saw forming each address (lui + addiu or load).</summary>
    private IEnumerable<(int Target, List<int> Code)> CodeReferenceMap()
    {
        CheckReferenceCaches();
        _codeReferences ??= ScanCodeReferences();
        return _codeReferences.Select(kv => (kv.Key, kv.Value));
    }
}
