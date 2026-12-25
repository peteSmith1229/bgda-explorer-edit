// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.LevelRows.cs
//
// Level settings for new levels ("level rows"): a settings row of its own for a level name the game doesn't know. Played in the
// game on 14 December 2026 (new-area-2, the dwarf house: attacking and feats are disabled in it, and a Recall potion used
// there takes the heroes back to the Mine Camp).
//
// Why: when a level loads, the game looks its name up in a table of 46 rows (45 named, then a default row) at 0x002AB2D8 and
// takes the first row whose name is contained in the level's name, else the default row, which is "hostile, Act 3". The row's
// flags word says what the level is: 0x20 a friendly area (no attacking, no feats), one of three act bits (0x00080000 Act 1,
// 0x00100000 Act 2, 0x00200000 Act 3: which act's Recall destination and scaling it counts as), 0x01000000 no Recall. Its area
// level (+0x04, a float: 1 in the Cellar, 6 to 8 in the Thieves' Guild) is what the monsters' health, damage and experience are
// worked out from, together with the act.
//
// What the patch does (levelrows.py, version "rows2"; the constants in BgdaLevelRowsPatch.cs; a file with rows1 in it is read the same):
//   - one word of the loader (0x001828D8) becomes a "j" to a 19-word hook at 0x001D49E0, which compares the level's name,
//     letter for letter, with a list of 12-byte entries (name pointer, byte offset from the table, row number N). A name in
//     the list gets the row at the table + N x 56: a stock row ("uses stock row X": N 0-45) or a row of its own, a copy of a
//     stock row with the whole flags word replaced and, if wanted, the area level (the docks, 24 December 2026), kept in the
//     third pool below the table (N negative). Any other name goes through the game's own lookup as before;
//   - the placement is a fixed rule, pinned by the plan's hand-derived addresses: the code at 0x001D49E0; own rows (one per
//     distinct content, shared by levels that ask for the same) in the row stretches from the highest address down; the list
//     in the first of stretches 64, 60, 57, 38, 17 that holds it; the names, first fit, in the free space round the rows, then
//     the rest of the list's stretch, then the stretches 64, 60, 57, 38, 17, 16, 3, 1. With Detailed Background Characters in
//     (BgdaExecutable.Props.cs, which has stretch 17) that one is left out, and a list too long for the others (five or six
//     levels) goes in the last row stretch no row uses.
//
// Where it lives: up to 15 stretches of the third pool (BgdaPool3.cs; Pool3Holds says what a stretch holds), 960 bytes, none
// any spider's, Champion's or wyrmling's. A stretch it uses is the patch's whole: other patches treat it as taken. Taking it
// out gives every stretch it used the game's bytes back (Pool3Original) and the loader's word its own. A test build's
// tripwires in a stretch count as free; a stretch it doesn't use keeps them.
//
// What it refuses: a file whose loader or table isn't the game's, a hook word that is neither the game's nor this patch's, a
// patch that doesn't read back as WorldExplorer writes it (levelrows.py's rules, and WorldExplorer's own check that the file is
// what it would write for the levels it holds), a name that isn't 1-8 of a-z 0-9 _, the same name twice, an unknown stock row,
// an area level that isn't from 1 to 30, more than six different own rows, a list or names that don't fit, and a stretch it needs
// that holds something else.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has level settings for new levels.</summary>
public enum LevelRowsState
{
    /// <summary>Not in: a level the game doesn't know gets the table's default row (hostile, Act 3).</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it.</summary>
    On,

    /// <summary>Something else is where the patch goes (the loader, the table or a stretch isn't the game's or this patch's):
    /// WorldExplorer leaves it alone.</summary>
    Unrecognized
}

/// <summary>One row of the game's table of level settings.</summary>
/// <param name="Index">The row's number: 0-44 for the named rows, 45 for the default row.</param>
/// <param name="Name">The name the game matches (a part of the level's name), or "default" for row 45.</param>
/// <param name="Flags">The row's flags word (+0x34).</param>
/// <param name="Level">The row's area level (+0x04).</param>
public sealed record StockLevelRow(int Index, string Name, uint Flags, float Level);

/// <summary>
/// The settings of one new level, as the user gives them: either it uses a stock row as it is (<see cref="Use"/>), or it has a
/// row of its own, a copy of a stock row (<see cref="Base"/>) with the whole flags word replaced (<see cref="Flags"/>) and, when
/// <see cref="Level"/> isn't null, with that area level instead of the stock row's. Stock
/// rows are named as in <see cref="BgdaExecutable.LevelRowsStockTable"/>; "default" is the default row.
/// </summary>
public sealed record LevelRowSetting(string Name, string? Use, string? Base, uint Flags, float? Level = null)
{
    /// <summary>A level that uses the stock row <paramref name="row"/> as it is (costs no room).</summary>
    public static LevelRowSetting UsingRow(string name, string row) => new(name, row, null, 0);

    /// <summary>A level with a row of its own: a copy of the stock row <paramref name="baseRow"/> with its flags word replaced, and its
    /// area level too when one is given.</summary>
    public static LevelRowSetting OwnRow(string name, string baseRow, uint flags, float? level = null) => new(name, null, baseRow, flags, level);

    /// <summary>True when the level has a row of its own.</summary>
    public bool IsOwn => Use == null;
}

/// <summary>One extra level read from a file (<see cref="BgdaExecutable.GetLevelRows"/>).</summary>
/// <param name="Name">The level's name (as in its GOB file, lower case, without .GOB).</param>
/// <param name="NameAt">Where the name is in the file's memory image.</param>
/// <param name="Offset">The list entry's byte offset from the table (N x 56).</param>
/// <param name="Index">The row's number N: 0-45 a stock row, below 0 a row of the patch's own.</param>
/// <param name="RowAt">The row's address (the table + the offset).</param>
/// <param name="IsOwn">True for a row of the patch's own.</param>
/// <param name="Flags">The row's flags word.</param>
/// <param name="Use">The stock row it uses as it is (null for an own row).</param>
/// <param name="Base">For an own row, the first stock row (the default row tried first) whose bytes match it apart from its
/// name pointer and its flags, or, when there is none, apart from its area level too: the file doesn't record which row it was copied
/// from (null for a stock row).</param>
/// <param name="Level">The row's area level.</param>
/// <param name="OwnLevel">True for an own row whose area level isn't its base's.</param>
public sealed record LevelRowEntry(string Name, int NameAt, int Offset, int Index, int RowAt, bool IsOwn, uint Flags, string? Use,
    string? Base, float Level, bool OwnLevel)
{
    /// <summary>The entry as settings.</summary>
    public LevelRowSetting Setting => IsOwn ? LevelRowSetting.OwnRow(Name, Base!, Flags, OwnLevel ? Level : null) : LevelRowSetting.UsingRow(Name, Use!);
}

/// <summary>The room the patch's 15 stretches of the third pool have left (<see cref="BgdaExecutable.GetLevelRowsRoom"/>).</summary>
/// <param name="FreeBytes">Bytes free in the stretches that hold the game's bytes or a test build's tripwires, or that the patch
/// uses (the free space between its things).</param>
/// <param name="TotalBytes">All 15 stretches' bytes (960).</param>
/// <param name="FreeRowSlots">Rows of its own that still fit (a row must sit at a whole multiple of 56 bytes from the table).</param>
public sealed record LevelRowsRoom(int FreeBytes, int TotalBytes, int FreeRowSlots)
{
    /// <summary>The rows of its own the patch has room for in all (one fewer in the US version than in the EU one's six).</summary>
    public int RowSlots { get; init; } = BgdaExecutable.LevelRowsMostOwnRows;
}

/// <summary>Why a level name may not do what the user thinks.</summary>
public enum LevelRowsWarningKind
{
    /// <summary>The name is a stock row's: the list is checked first, so the stock level it names (and every level that row served) gets
    /// these settings instead.</summary>
    StockRowName,

    /// <summary>The name is a level on the disc: it gets these settings instead of its stock row's.</summary>
    DiscLevel,

    /// <summary>The name contains a stock row's name, so the game's own lookup would have sent it to that row, not the default row.</summary>
    StockLookup
}

/// <summary>A warning about a level name (not a refusal).</summary>
public sealed record LevelRowsWarning(LevelRowsWarningKind Kind, string Text);

public partial class BgdaExecutable
{
    /// <summary>The patch's name in the patch notes and the New Areas tab.</summary>
    public const string LevelRowsName = "New level settings";

    /// <summary>The version of levelrows.py the patch is (its constants are in BgdaLevelRowsPatch.cs).</summary>
    public const string LevelRowsVersion = LevelRowsPatch.Version;

    /// <summary>A level name is 1 to this many characters of a-z 0-9 _.</summary>
    public const int LevelRowsNameMax = LevelRowsPatch.NameMax;

    /// <summary>The flags word's bits the game's rows use: a friendly area (no attacking, no feats), the three acts, and no Recall.</summary>
    public const uint LevelFlagPeaceful = 0x20, LevelFlagAct1 = 0x00080000, LevelFlagAct2 = 0x00100000, LevelFlagAct3 = 0x00200000,
        LevelFlagNoRecall = 0x01000000;

    /// <summary>The least and the most an own row's area level can be (the game's own go from 1 to 15).</summary>
    public const int LevelRowsLeastLevel = 1, LevelRowsMostLevel = 30;

    /// <summary>The 15 stretches of the third pool the patch may use, and their bytes.</summary>
    public static int LevelRowsPoolStretches => LevelRowsPatch.Pool.Length;

    public static int LevelRowsPoolBytes => LevelRowsPatch.Pool.Sum(p => p.Bytes);

    /// <summary>The rows of its own the patch has room for (one per distinct settings; levels that ask for the same share one).</summary>
    public static int LevelRowsMostOwnRows => LevelRowsPatch.Pool.Sum(p => p.Slots);

    /// <summary>As <see cref="LevelRowsMostOwnRows"/>, for this file's version of the game: six in the EU one, five in the US one.</summary>
    public int LevelRowSlots => (_us == null ? LevelRowsSite.Eu : LevelRowsSite.Us).Slots;

    /// <summary>The most levels the list holds (the largest list stretch: 80 bytes, 12 a level and 4 for the end).</summary>
    public static int LevelRowsMostLevels => (LevelRowsPatch.Pool.Where(p => LevelRowsPatch.ListOrder.Contains(p.Index)).Max(p => p.Bytes) - 4) /
                                             LevelRowsPatch.EntrySize;

    /// <summary>The game's table of level settings: 45 named rows and the default row (number 45), as the game has them.</summary>
    public static IReadOnlyList<StockLevelRow> LevelRowsStockTable { get; } =
        LevelRowsPatch.StockRows.Select((r, i) => new StockLevelRow(i, r.Name, r.Flags, r.Level)).ToList();

    /// <summary>The levels on the disc (their GOB files' names without .GOB).</summary>
    public static IReadOnlyList<string> LevelRowsDiscLevels => LevelRowsPatch.DiscLevels;

    private sealed class LevelRowsRefused : Exception
    {
        /// <summary>True when the levels asked for are the trouble; false when the file is.</summary>
        public bool AboutSettings { get; }

        public LevelRowsRefused(string message, bool aboutSettings = false) : base(message) => AboutSettings = aboutSettings;
    }

    private sealed class LevelRowsFound
    {
        public bool Installed, Foreign;
        public int ListAt;
        public List<(string Name, int NameAt, int Offset, int N, long RowAt, bool Own, uint Flags)> Levels = new();
        public List<(int At, int Bytes, string Kind)> Allocs = new();
        public int[] Used = Array.Empty<int>();
    }

    private sealed class LevelRowsLayout
    {
        public List<(int Addr, byte[] Content, List<string> Names, int Stretch)> Rows = new();
        public int ListIndex, ListAt;
        public List<(string Name, int At)> Names = new();
        public List<(string Name, int Offset, int N)> Entries = new();
        public List<(int At, byte[] Bytes)> Writes = new();
        public Dictionary<int, List<(int Start, int End)>> Taken = new();
        public int[] Used = Array.Empty<int>();
    }

    // ═══════════════════════════════ the game's table, a level's row ═══════════════════════════════

    /// <summary>
    /// The stock row the game's own lookup gives a level of this name: the first row (in table order) whose name is contained
    /// in the level's name, else the default row.
    /// </summary>
    public static StockLevelRow LevelRowsStockRowFor(string levelName)
    {
        for (var i = 0; i < LevelRowsPatch.DefaultRow; i++)
        {
            if (levelName.Contains(LevelRowsPatch.StockRows[i].Name, StringComparison.Ordinal)) return LevelRowsStockTable[i];
        }

        return LevelRowsStockTable[LevelRowsPatch.DefaultRow];
    }

    /// <summary>The stock row called <paramref name="name"/> ("default" for the default row), or null.</summary>
    public static StockLevelRow? LevelRowsStockRowNamed(string name) =>
        name == "default" ? LevelRowsStockTable[LevelRowsPatch.DefaultRow]
        : LevelRowsStockTable.Take(LevelRowsPatch.DefaultRow).FirstOrDefault(r => r.Name == name);

    /// <summary>The acts a flags word's act bits name (none, one, or several).</summary>
    public static IReadOnlyList<int> LevelRowsActsOf(uint flags) =>
        new[] { (1, LevelFlagAct1), (2, LevelFlagAct2), (3, LevelFlagAct3) }.Where(a => (flags & a.Item2) != 0).Select(a => a.Item1).ToList();

    /// <summary>Why <paramref name="name"/> can't be a level's name here (1-8 characters of a-z 0-9 _), or null.</summary>
    public static string? LevelRowsNameProblem(string? name)
    {
        if (name == null) return "A level has no name.";
        if (name.Length is >= 1 and <= LevelRowsPatch.NameMax && name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return null;
        return $"The level name \"{name}\" must be 1 to {LevelRowsPatch.NameMax} characters from a-z, 0-9 and _ (the level's file name " +
               "without .GOB, in lower case).";
    }

    /// <summary>
    /// What to warn about for a level of this name (levelrows.py's three warnings): it is a stock row's name or a level on the
    /// disc (the settings given would replace the stock level's), or the game's own lookup would have sent it to a row other
    /// than the default row. Empty for a name like "dwarfhse".
    /// </summary>
    public static IReadOnlyList<LevelRowsWarning> LevelRowsNameWarnings(string name)
    {
        var would = LevelRowsStockRowFor(name);
        var list = new List<LevelRowsWarning>();
        if (LevelRowsPatch.StockRows.Take(LevelRowsPatch.DefaultRow).Any(r => r.Name == name))
            list.Add(new LevelRowsWarning(LevelRowsWarningKind.StockRowName,
                $"\"{name}\" is the name of the stock row \"{name}\": the list is checked first, so the stock level \"{name}\" (and every " +
                "level that row served) will use the settings given here instead of the stock row."));
        else if (LevelRowsPatch.DiscLevels.Contains(name))
            list.Add(new LevelRowsWarning(LevelRowsWarningKind.DiscLevel,
                $"\"{name}\" is a level on the disc: it would use the settings given here instead of the stock {would.Name} row."));
        else if (would.Index != LevelRowsPatch.DefaultRow)
            list.Add(new LevelRowsWarning(LevelRowsWarningKind.StockLookup,
                $"The game's own lookup would have sent \"{name}\" to the {would.Name} row, not the default row (it contains " +
                $"\"{would.Name}\"): this changes that behaviour."));
        return list;
    }

    // ═══════════════════════════════ the settings ═══════════════════════════════

    /// <summary>
    /// Why these levels' settings can't be written whatever the file is (a name that isn't 1-8 of a-z 0-9 _, the same name
    /// twice, a stock row that doesn't exist, both or neither of a stock row and a base), or null. The file's part (room, other
    /// patches) is <see cref="LevelRowsProblem"/>.
    /// </summary>
    public static string? LevelRowsSettingsProblem(IReadOnlyList<LevelRowSetting> levels)
    {
        var seen = new HashSet<string>();
        for (var k = 0; k < levels.Count; k++)
        {
            var lv = levels[k];
            if (lv == null || lv.Name == null) return $"Level {k + 1} has no name.";
            if (LevelRowsNameProblem(lv.Name) is { } nameProblem) return nameProblem;
            if (!seen.Add(lv.Name)) return $"The level name \"{lv.Name}\" appears twice.";
            if ((lv.Use == null) == (lv.Base == null))
                return $"{lv.Name}: a level needs either a stock row to use (\"use\") or a stock row to copy and its own flags (\"base\"), " +
                       "not both and not neither.";
            var row = lv.Use ?? lv.Base!;
            if (LevelRowsStockRowNamed(row) == null)
                return $"{lv.Name}: there is no stock row \"{row}\" (the rows are named as in the game's table; \"default\" is the default row).";
            if (lv.Level is not { } level) continue;
            if (lv.Use != null) return $"{lv.Name}: a level that uses a stock row as it is can't have an area level of its own.";
            if (!(level >= LevelRowsLeastLevel && level <= LevelRowsMostLevel))
                return $"{lv.Name}: the area level must be from {LevelRowsLeastLevel} to {LevelRowsMostLevel}.";
        }

        return null;
    }

    private static int LevelRowsIndexOf(string row) => LevelRowsStockRowNamed(row)!.Index;

    // ═══════════════════════════════ reading the file ═══════════════════════════════

    /// <summary>The 32-bit word at a virtual address (the executable loads at file offset + 0x000FF000).</summary>
    private uint VaWord(int va) => ReadU32(FileOffset(va));

    private bool LevelRowsFit =>
        _data.Length > FileOffset(LevelRowsPatch.Table + LevelRowsPatch.RowCount * LevelRowsPatch.RowSize) &&
        LevelRowsPatch.Pool.All(p => FileOffset(p.Start + p.Bytes) <= _data.Length);

    /// <summary>The number (in the patch's own list) of the stretch holding [va, va + n), or -1.</summary>
    private static int LevelRowsStretchOf(long va, int n = 1)
    {
        foreach (var p in LevelRowsPatch.Pool)
        {
            if (p.Start <= va && va + n <= p.Start + p.Bytes) return p.Index;
        }

        return -1;
    }

    private static (int Index, int Start, int Bytes, int Slots, int Pad) LevelRowsPoolOf(int index) =>
        LevelRowsPatch.Pool.Single(p => p.Index == index);

    /// <summary>
    /// Where the patch goes in one version of the game. The EU places are the plan's own (<see cref="LevelRowsPatch"/>). The US file has the same
    /// stretches at other addresses, but the table moved by another distance, so a row, which must be a whole number of rows from the
    /// table, sits elsewhere in its stretch, and in the stretch at 0x00130FFC not at all: five rows of its own, not six.
    /// </summary>
    private sealed class LevelRowsSite
    {
        public int HookAt, Code, Table, Join, Loop;
        public (int Index, int Start, int Bytes, int Slots, int Pad)[] Pool = Array.Empty<(int, int, int, int, int)>();
        public int[] RowOrder = Array.Empty<int>(), ListOrder = Array.Empty<int>(), NameOrder = Array.Empty<int>();

        public static readonly LevelRowsSite Eu = new()
        {
            HookAt = LevelRowsPatch.HookAt, Code = LevelRowsPatch.Code, Table = LevelRowsPatch.Table, Join = LevelRowsPatch.Join, Loop = LevelRowsPatch.Loop,
            Pool = LevelRowsPatch.Pool, RowOrder = LevelRowsPatch.RowOrder, ListOrder = LevelRowsPatch.ListOrder, NameOrder = LevelRowsPatch.NameOrder
        };

        private static LevelRowsSite? _us;

        public static LevelRowsSite Us => _us ??= MakeUs();

        private static LevelRowsSite MakeUs()
        {
            static int At(int va) => UsVersion.ToUs(va)!.Value;
            var table = At(LevelRowsPatch.Table);
            var rows = LevelRowsPatch.RowOrder.Where(i => Pad(i) + LevelRowsPatch.RowSize <= LevelRowsPoolOf(i).Bytes).ToArray();
            int Pad(int i) => (table - At(LevelRowsPoolOf(i).Start)) % LevelRowsPatch.RowSize;
            return new LevelRowsSite
            {
                HookAt = At(LevelRowsPatch.HookAt), Code = At(LevelRowsPatch.Code), Table = table, Join = At(LevelRowsPatch.Join), Loop = At(LevelRowsPatch.Loop),
                Pool = LevelRowsPatch.Pool.Select(p => (p.Index, At(p.Start), p.Bytes, rows.Contains(p.Index) ? 1 : 0, rows.Contains(p.Index) ? Pad(p.Index) : 0)).ToArray(),
                RowOrder = rows,
                ListOrder = LevelRowsPatch.ListOrder,
                NameOrder = LevelRowsPatch.NameOrder.Concat(LevelRowsPatch.RowOrder.Except(rows)).ToArray()
            };
        }

        public (int Index, int Start, int Bytes, int Slots, int Pad) PoolOf(int index) => Pool.Single(p => p.Index == index);

        public int Slots => Pool.Sum(p => p.Slots);
    }

    private static int Rnd4(int n) => (n + 3) & ~3;

    /// <summary>The 56 bytes of table row <paramref name="i"/> as the file has them.</summary>
    private byte[] LevelRowsStockBytes(int i) => _data.AsSpan(FileOffset(LevelRowsPatch.Table) + i * LevelRowsPatch.RowSize, LevelRowsPatch.RowSize).ToArray();

    /// <summary>levelrows.py's check_loader: refuses unless the loader and the table are the game's (the hook word may be the patch's).</summary>
    private void LevelRowsCheckLoader()
    {
        if (!LevelRowsFit) throw new LevelRowsRefused("The file is too short to be this game's executable.");
        foreach (var (va, word) in LevelRowsPatch.LoaderWords)
        {
            if (VaWord(va) != word)
                throw new LevelRowsRefused($"The game's level loader at 0x{va:X8} holds {VaWord(va):X8}, not the game's own {word:X8}: " +
                                           "another patch has changed it, or this isn't the game's executable.");
        }

        var table = _data.AsSpan(FileOffset(LevelRowsPatch.Table), LevelRowsPatch.RowCount * LevelRowsPatch.RowSize);
        if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(table)).Equals(LevelRowsPatch.TableSha256, StringComparison.OrdinalIgnoreCase))
            throw new LevelRowsRefused($"The game's table of level settings (2,576 bytes at 0x{LevelRowsPatch.Table:X8}) isn't the game's own.");
        for (var i = 0; i < LevelRowsPatch.StockRows.Length; i++)
        {
            var (name, flags, _) = LevelRowsPatch.StockRows[i];
            var at = LevelRowsPatch.Table + i * LevelRowsPatch.RowSize;
            var p = VaWord(at);
            if (i == LevelRowsPatch.DefaultRow)
            {
                if (p != 0) throw new LevelRowsRefused("The table's default row has a name pointer: it isn't the game's own.");
            }
            else
            {
                var want = Encoding.ASCII.GetBytes(name + "\0");
                if (p < VaToFile || (long)p - VaToFile + want.Length > _data.Length ||
                    !_data.AsSpan(FileOffset((int)p), want.Length).SequenceEqual(want))
                    throw new LevelRowsRefused($"The table's row {i} doesn't name \"{name}\": it isn't the game's own.");
            }

            if (VaWord(at + LevelRowsPatch.FlagsAt) != flags)
                throw new LevelRowsRefused($"The table's row {i} ({name}) has flags {VaWord(at + LevelRowsPatch.FlagsAt):X8}, not the game's {flags:X8}: " +
                                           "it isn't the game's own.");
        }
    }

    /// <summary>levelrows.py's decode: what the hook, the list, the rows and the names say. Nothing found for the game's word.</summary>
    private LevelRowsFound LevelRowsDecode()
    {
        var f = new LevelRowsFound();
        var w = VaWord(LevelRowsPatch.HookAt);
        if (w == LevelRowsPatch.StockHook) return f;
        if ((w >> 26) != 2 || ((((uint)LevelRowsPatch.HookAt + 4) & 0xF0000000u) | ((w & 0x3FFFFFFu) << 2)) != (uint)LevelRowsPatch.Code)
        {
            f.Foreign = true;
            return f;
        }

        var words = Enumerable.Range(0, LevelRowsPatch.CodeWords).Select(i => VaWord(LevelRowsPatch.Code + 4 * i)).ToArray();
        if ((words[0] >> 16) != 0x3C08 || (words[1] >> 16) != 0x2508)
            throw new LevelRowsRefused($"The level settings' code at 0x{LevelRowsPatch.Code:X8} doesn't start as WorldExplorer writes it.");
        var hi = (int)(words[0] & 0xFFFF);
        var lo = (int)(words[1] & 0xFFFF);
        var listAt = unchecked((int)(((uint)hi << 16) + (uint)(lo >= 0x8000 ? lo - 0x10000 : lo)));
        if (!words.SequenceEqual(LevelRowsHookWords(LevelRowsSite.Eu, listAt)))
            throw new LevelRowsRefused($"The level settings' code at 0x{LevelRowsPatch.Code:X8} isn't what WorldExplorer writes.");
        var li = LevelRowsStretchOf(listAt, 4);
        if (li < 0) throw new LevelRowsRefused($"The level settings' list is at 0x{listAt:X8}, outside the stretches the patch uses.");
        var lp = LevelRowsPoolOf(li);
        var lend = lp.Start + lp.Bytes;
        f.Allocs.Add((LevelRowsPatch.Code, LevelRowsPatch.CodeWords * 4, "code"));
        var at = listAt;
        var namesSeen = new HashSet<int>();
        var rowsSeen = new HashSet<long>();
        while (true)
        {
            if (at + 4 > lend) throw new LevelRowsRefused("The level settings' list has no end inside its stretch.");
            var p = VaWord(at);
            if (p == 0) break;
            if (at + LevelRowsPatch.EntrySize + 4 > lend) throw new LevelRowsRefused("The level settings' list has no room for its end.");
            var off = unchecked((int)VaWord(at + 4));
            var n = unchecked((int)VaWord(at + 8));
            if ((long)off != (long)n * LevelRowsPatch.RowSize)
                throw new LevelRowsRefused($"The level settings' list entry at 0x{at:X8} has an offset ({off}) that isn't its row number x 56.");
            var ni = LevelRowsStretchOf(p, 2);
            if (ni < 0) throw new LevelRowsRefused($"The level settings' list entry at 0x{at:X8} names a level at 0x{p:X8}, outside the stretches the patch uses.");
            var np = LevelRowsPoolOf(ni);
            var nend = np.Start + np.Bytes;
            var raw = _data.AsSpan(FileOffset((int)p), nend - (int)p);
            var z = raw.IndexOf((byte)0);
            if (z < 0) throw new LevelRowsRefused($"The level name at 0x{p:X8} has no end inside its stretch.");
            var name = Encoding.Latin1.GetString(raw[..z]);
            var rowAt = (long)LevelRowsPatch.Table + off;
            rowAt &= 0xFFFFFFFFL;
            var own = !(n >= 0 && n < LevelRowsPatch.RowCount);
            if (own && LevelRowsStretchOf(rowAt, LevelRowsPatch.RowSize) < 0)
                throw new LevelRowsRefused($"{name}: its row at 0x{rowAt:X8} is outside the stretches the patch uses.");
            var flags = VaWord((int)rowAt + LevelRowsPatch.FlagsAt);
            f.Levels.Add((name, (int)p, off, n, rowAt, own, flags));
            if (namesSeen.Add((int)p)) f.Allocs.Add(((int)p, Rnd4(name.Length + 1), "name"));
            if (own && rowsSeen.Add(rowAt)) f.Allocs.Add(((int)rowAt, LevelRowsPatch.RowSize, "row"));
            at += LevelRowsPatch.EntrySize;
        }

        f.Allocs.Insert(1, (listAt, at + 4 - listAt, "list"));
        f.Installed = true;
        f.ListAt = listAt;
        var used = f.Allocs.Select(a => LevelRowsStretchOf(a.At, a.Bytes)).Distinct().OrderBy(i => i).ToArray();
        if (used.Contains(-1)) throw new LevelRowsRefused("Part of the level settings lies outside the stretches the patch uses.");
        f.Used = used;
        return f;
    }

    /// <summary>The hook's 19 words for a list at <paramref name="listAt"/> (levelrows.py's hook_words).</summary>
    private static uint[] LevelRowsHookWords(LevelRowsSite site, int listAt)
    {
        var words = LevelRowsPatch.HookTemplate.Select(w => w == JumpTo(LevelRowsPatch.Join) ? JumpTo(site.Join) : w == JumpTo(LevelRowsPatch.Loop) ? JumpTo(site.Loop) : w).ToArray();
        var hi = ((listAt + 0x8000) >> 16) & 0xFFFF;
        var lo = ((listAt & 0xFFFF) ^ 0x8000) - 0x8000;
        words[0] |= (uint)hi;
        words[1] |= (uint)(lo & 0xFFFF);
        return words;
    }

    private static uint JumpTo(int va) => 0x08000000u | (uint)((va >> 2) & 0x03FFFFFF);

    /// <summary>
    /// The first stock row (the default row tried first) whose bytes match the row at <paramref name="rowAt"/> apart from the name pointer
    /// and the flags; when none does, the first that matches apart from the area level too (then <c>OwnLevel</c> is true).
    /// </summary>
    private (string? Base, bool OwnLevel) LevelRowsBaseOf(int rowAt)
    {
        foreach (var ownLevel in new[] { false, true })
        {
            byte[] Blank(byte[] b)
            {
                var c = (byte[])b.Clone();
                Array.Clear(c, 0, 4);
                Array.Clear(c, LevelRowsPatch.FlagsAt, 4);
                if (ownLevel) Array.Clear(c, LevelRowsPatch.LevelAt, 4);
                return c;
            }

            var mine = Blank(_data.AsSpan(FileOffset(rowAt), LevelRowsPatch.RowSize).ToArray());
            foreach (var i in new[] { LevelRowsPatch.DefaultRow }.Concat(Enumerable.Range(0, LevelRowsPatch.DefaultRow)))
            {
                if (Blank(LevelRowsStockBytes(i)).AsSpan().SequenceEqual(mine)) return (LevelRowsPatch.StockRows[i].Name, ownLevel);
            }
        }

        return (null, false);
    }

    private IReadOnlyList<LevelRowEntry> LevelRowsEntriesOf(LevelRowsFound f) =>
        f.Levels.Select(l =>
        {
            var (from, ownLevel) = l.Own ? LevelRowsBaseOf((int)l.RowAt) : (null, false);
            var level = BitConverter.UInt32BitsToSingle(VaWord((int)l.RowAt + LevelRowsPatch.LevelAt));
            return new LevelRowEntry(l.Name, l.NameAt, l.Offset, l.N, (int)l.RowAt, l.Own, l.Flags,
                l.Own ? null : LevelRowsPatch.StockRows[l.N].Name, from, level, ownLevel);
        }).ToList();

    /// <summary>
    /// Reads the patch back (checking the loader and the table, decoding as levelrows.py does) and, when it is in, checks
    /// that the file is what WorldExplorer would write for the levels it holds: the code, the list, the rows and the names where the
    /// placement rule puts them, and the rest of every stretch it uses the game's bytes or a test build's tripwires.
    /// Throws <see cref="LevelRowsRefused"/> with a sentence when it isn't.
    /// </summary>
    private LevelRowsFound LevelRowsRead()
    {
        LevelRowsCheckLoader();
        var f = LevelRowsDecode();
        if (f.Foreign)
            throw new LevelRowsRefused($"The game's code at 0x{LevelRowsPatch.HookAt:X8} (the level loader's lookup) holds " +
                                       $"{VaWord(LevelRowsPatch.HookAt):X8}, which is neither the game's own word nor the level settings' hook: " +
                                       "something else has changed it.");
        if (!f.Installed) return f;
        var entries = LevelRowsEntriesOf(f);
        if (entries.FirstOrDefault(e => e.IsOwn && e.Base == null) is { } odd)
            throw new LevelRowsRefused($"{odd.Name}: its own row at 0x{odd.RowAt:X8} isn't a copy of any of the game's rows with other flags or another area level, so " +
                                       "WorldExplorer can't tell what it is.");
        var settings = entries.Select(e => e.Setting).ToList();
        if (LevelRowsSettingsProblem(settings) is { } bad)
            throw new LevelRowsRefused("The level settings in the file aren't as WorldExplorer writes them: " + bad);
        LevelRowsLayout layout;
        try
        {
            layout = LevelRowsPlan(LevelRowsSite.Eu, settings);
        }
        catch (LevelRowsRefused e)
        {
            throw new LevelRowsRefused("The level settings in the file aren't as WorldExplorer writes them: " + e.Message);
        }

        foreach (var (at, bytes) in layout.Writes)
        {
            if (!BytesAre(at, bytes))
                throw new LevelRowsRefused($"The level settings' bytes at 0x{at:X8} aren't what WorldExplorer writes for the levels the file holds " +
                                           "(something else has changed them, or they were made some other way).");
        }

        foreach (var i in layout.Used)
        {
            var p = LevelRowsPoolOf(i);
            var game = Pool3Original(p.Start);
            var trip = Pool3Tripwire(p.Start);
            var isGame = true;
            var isTrip = true;
            for (var b = 0; b < p.Bytes; b++)
            {
                if (layout.Taken[i].Any(t => p.Start + b >= t.Start && p.Start + b < t.End)) continue;
                var have = _data[FileOffset(p.Start + b)];
                isGame &= have == game[b];
                isTrip &= have == trip[b];
            }

            if (!isGame && !isTrip)
                throw new LevelRowsRefused($"The part of the stretch at 0x{p.Start:X8} that the level settings don't use holds something other than " +
                                           "the game's bytes: another patch has written in it.");
        }

        return f;
    }

    /// <summary>Whether the patch is in: Off, On or Unrecognized; <paramref name="detail"/> says what was found, in a sentence.</summary>
    public LevelRowsState GetLevelRowsState(out string detail)
    {
        try
        {
            var f = LevelRowsRead();
            if (!f.Installed)
            {
                detail = "Not in this executable: a level name that contains none of the game's row names gets the table's default row (hostile, Act 3).";
                return LevelRowsState.Off;
            }

            detail = $"In ({LevelRowsVersion}, in game code nothing runs): {f.Levels.Count} extra level{(f.Levels.Count == 1 ? "" : "s")} " +
                     $"({string.Join(", ", f.Levels.Select(l => l.Name))}) with settings of {(f.Levels.Count == 1 ? "its" : "their")} own.";
            return LevelRowsState.On;
        }
        catch (LevelRowsRefused e)
        {
            detail = e.Message;
            return LevelRowsState.Unrecognized;
        }
    }

    public LevelRowsState GetLevelRowsState() => GetLevelRowsState(out _);

    /// <summary>True when the level settings are in, as WorldExplorer writes them.</summary>
    public bool HasLevelRows => GetLevelRowsState() == LevelRowsState.On;

    /// <summary>
    /// The extra levels in the file, in list order (none when Off), each as a stock row it uses or a row of its own with its
    /// flags and area level. Throws <see cref="InvalidOperationException"/> when the file is <see cref="LevelRowsState.Unrecognized"/>.
    /// </summary>
    public IReadOnlyList<LevelRowEntry> GetLevelRows()
    {
        try
        {
            return LevelRowsEntriesOf(LevelRowsRead());
        }
        catch (LevelRowsRefused e)
        {
            throw new InvalidOperationException("The level settings can't be read: " + e.Message);
        }
    }

    /// <summary>The extra levels as settings, as <see cref="GetLevelRows"/> reads them (none when Off).</summary>
    public IReadOnlyList<LevelRowSetting> GetLevelRowSettings() => GetLevelRows().Select(e => e.Setting).ToList();

    /// <summary>The pool 3 stretches the patch uses in this file, as their starts (none when it isn't in or isn't recognized).</summary>
    public IReadOnlyList<int> LevelRowsStretches()
    {
        try
        {
            return LevelRowsRead().Used.Select(i => LevelRowsPoolOf(i).Start).ToList();
        }
        catch (LevelRowsRefused)
        {
            return Array.Empty<int>();
        }
    }

    /// <summary>The bytes of pool 3 the patch takes in this file (the stretches it uses, whole: other patches treat them as taken).</summary>
    public int LevelRowsBytes => LevelRowsStretches().Sum(s => LevelRowsPatch.Pool.Single(p => p.Start == s).Bytes);

    /// <summary>What the patch's 15 stretches have room for, as the file is (null when it isn't recognized).</summary>
    public LevelRowsRoom? GetLevelRowsRoom()
    {
        LevelRowsFound f;
        try
        {
            f = LevelRowsRead();
        }
        catch (LevelRowsRefused)
        {
            return null;
        }

        var taken = LevelRowsPatch.Pool.ToDictionary(p => p.Index, _ => new List<(int Start, int End)>());
        foreach (var (at, bytes, _) in f.Allocs) taken[LevelRowsStretchOf(at, bytes)].Add((at, at + bytes));
        var holds = LevelRowsPatch.Pool.ToDictionary(p => p.Index, p => Pool3StretchHolds(p.Start));
        if (_us == null) return LevelRowsRoomOf(LevelRowsSite.Eu, holds, taken);

        // a US file: what its own layout takes (nothing else is ever in its stretches)
        var us = LevelRowsSite.Us;
        var there = f.Installed ? LevelRowsPlan(us, LevelRowsEntriesOf(f).Select(e => e.Setting).ToList()).Taken : us.Pool.ToDictionary(p => p.Index, _ => new List<(int Start, int End)>());
        return LevelRowsRoomOf(us, us.Pool.ToDictionary(p => p.Index, _ => Pool3Holds.Game), there);
    }

    /// <summary>levelrows.py's room_left: bytes free and row slots free over the stretches the game's bytes, tripwires or the patch hold.</summary>
    private static LevelRowsRoom LevelRowsRoomOf(LevelRowsSite site, Dictionary<int, Pool3Holds> holds, Dictionary<int, List<(int Start, int End)>> taken)
    {
        int bytes = 0, slots = 0;
        foreach (var p in site.Pool)
        {
            var t = taken.TryGetValue(p.Index, out var tk) ? tk : new List<(int Start, int End)>();
            if (holds[p.Index] == Pool3Holds.Other && t.Count == 0) continue;
            var at = p.Start;
            var gaps = new List<(int S, int E)>();
            foreach (var (s, e) in t.OrderBy(x => x.Start))
            {
                if (s > at) gaps.Add((at, s));
                at = Math.Max(at, e);
            }

            if (at < p.Start + p.Bytes) gaps.Add((at, p.Start + p.Bytes));
            foreach (var (s, e) in gaps)
            {
                bytes += e - s;
                if (p.Slots == 0) continue;
                var first = s + (site.Table - s) % LevelRowsPatch.RowSize;
                if (e - first >= LevelRowsPatch.RowSize) slots += (e - first) / LevelRowsPatch.RowSize;
            }
        }

        return new LevelRowsRoom(bytes, LevelRowsPoolBytes, slots) { RowSlots = site.Slots };
    }

    // ═══════════════════════════════ the placement rule ═══════════════════════════════

    /// <summary>
    /// levelrows.py's plan_layout (section 3 of its plan): where the code, the list, the own rows and the names go, and the bytes
    /// written. The own rows are copies of the table rows in this file (the table isn't touched by the patch).
    /// </summary>
    private LevelRowsLayout LevelRowsPlan(LevelRowsSite site, IReadOnlyList<LevelRowSetting> levels)
    {
        if (levels.Count == 0) throw new LevelRowsRefused("There are no levels.", aboutSettings: true);
        var blocked = ReferenceEquals(site, LevelRowsSite.Eu) ? LevelRowsBlocked() : new HashSet<int>();
        var L = new LevelRowsLayout();
        var rows = new List<(byte[] Content, List<string> Names)>();
        foreach (var lv in levels)
        {
            if (lv.Use != null) continue;
            var c = LevelRowsStockBytes(LevelRowsIndexOf(lv.Base!));
            Array.Clear(c, 0, 4);
            BitConverter.GetBytes(lv.Flags).CopyTo(c, LevelRowsPatch.FlagsAt);
            if (lv.Level is { } level) BitConverter.GetBytes(level).CopyTo(c, LevelRowsPatch.LevelAt);
            var same = rows.FindIndex(r => r.Content.AsSpan().SequenceEqual(c));
            if (same >= 0) rows[same].Names.Add(lv.Name);
            else rows.Add((c, new List<string> { lv.Name }));
        }

        var slots = new List<(int Index, int Addr)>();
        foreach (var i in site.RowOrder)
        {
            var p = site.PoolOf(i);
            for (var k = 0; k < p.Slots; k++) slots.Add((i, p.Start + p.Pad + k * LevelRowsPatch.RowSize));
        }

        if (rows.Count > slots.Count)
            throw new LevelRowsRefused($"The levels need {rows.Count} different rows of their own, but there is room for only {slots.Count}.", aboutSettings: true);
        for (var k = 0; k < rows.Count; k++) L.Rows.Add((slots[k].Addr, rows[k].Content, rows[k].Names, slots[k].Index));
        var taken = site.Pool.ToDictionary(p => p.Index, _ => new List<(int Start, int End)>());
        taken[LevelRowsPatch.CodeIndex].Add((site.Code, site.Code + LevelRowsPatch.CodeWords * 4));
        foreach (var (addr, _, _, i) in L.Rows) taken[i].Add((addr, addr + LevelRowsPatch.RowSize));

        // the list: the first of the list stretches that holds it
        var need = LevelRowsPatch.EntrySize * levels.Count + 4;
        L.ListIndex = site.ListOrder.FirstOrDefault(i => !blocked.Contains(i) && site.PoolOf(i).Bytes >= need, -1);
        if (L.ListIndex < 0 && blocked.Count > 0)
        {
            L.ListIndex = site.RowOrder.Reverse().FirstOrDefault(i => taken[i].Count == 0 && site.PoolOf(i).Bytes >= need, -1);
            if (L.ListIndex < 0)
                throw new LevelRowsRefused($"The list of {levels.Count} levels, {rows.Count} of them with settings of their own, has no room while " +
                                           $"{PropModelsCardName} (Enhancements tab) are in: give two of the levels the same settings, or take that out.", aboutSettings: true);
        }

        if (L.ListIndex < 0)
            throw new LevelRowsRefused($"The list of {levels.Count} levels needs {need} bytes; the largest stretch that can hold it has " +
                                       $"{site.ListOrder.Max(i => site.PoolOf(i).Bytes)}.", aboutSettings: true);
        L.ListAt = site.PoolOf(L.ListIndex).Start;
        taken[L.ListIndex].Add((L.ListAt, L.ListAt + need));

        // the names, first fit, in the free space: round the rows, then the rest of the list's stretch, then the name stretches
        var segs = new List<int[]>();
        foreach (var i in site.RowOrder)
        {
            foreach (var (addr, _, _, ri) in L.Rows)
            {
                if (ri != i) continue;
                var p = site.PoolOf(i);
                segs.Add(new[] { i, p.Start, addr });
                segs.Add(new[] { i, addr + LevelRowsPatch.RowSize, p.Start + p.Bytes });
            }
        }

        var lp = site.PoolOf(L.ListIndex);
        segs.Add(new[] { L.ListIndex, L.ListAt + need, lp.Start + lp.Bytes });
        foreach (var i in site.NameOrder)
        {
            if (i == L.ListIndex || blocked.Contains(i)) continue;
            var p = site.PoolOf(i);
            segs.Add(new[] { i, p.Start, p.Start + p.Bytes });
        }

        foreach (var lv in levels)
        {
            if (L.Names.Any(n => n.Name == lv.Name)) continue;
            var sz = Rnd4(lv.Name.Length + 1);
            var seg = segs.FirstOrDefault(s => s[2] - s[1] >= sz);
            if (seg == null)
                throw new LevelRowsRefused($"The name \"{lv.Name}\" ({sz} bytes) doesn't fit in the space left.", aboutSettings: true);
            L.Names.Add((lv.Name, seg[1]));
            taken[seg[0]].Add((seg[1], seg[1] + sz));
            seg[1] += sz;
        }

        // the list's entries
        foreach (var lv in levels)
        {
            if (lv.Use != null)
            {
                var n = LevelRowsIndexOf(lv.Use);
                L.Entries.Add((lv.Name, n * LevelRowsPatch.RowSize, n));
            }
            else
            {
                var (addr, _, _, _) = L.Rows.Single(r => r.Names.Contains(lv.Name));
                var n = (addr - site.Table) / LevelRowsPatch.RowSize;
                L.Entries.Add((lv.Name, n * LevelRowsPatch.RowSize, n));
            }
        }

        // the bytes
        L.Writes.Add((site.Code, LevelRowsHookWords(site, L.ListAt).SelectMany(w => BitConverter.GetBytes(w)).ToArray()));
        var list = new List<byte>();
        foreach (var (name, off, n) in L.Entries)
        {
            list.AddRange(BitConverter.GetBytes((uint)L.Names.First(x => x.Name == name).At));
            list.AddRange(BitConverter.GetBytes(unchecked((uint)off)));
            list.AddRange(BitConverter.GetBytes(unchecked((uint)n)));
        }

        list.AddRange(new byte[4]);
        L.Writes.Add((L.ListAt, list.ToArray()));
        foreach (var (addr, content, names, _) in L.Rows)
        {
            var c = (byte[])content.Clone();
            BitConverter.GetBytes((uint)L.Names.First(x => x.Name == names[0]).At).CopyTo(c, 0);
            L.Writes.Add((addr, c));
        }

        foreach (var (name, at) in L.Names)
        {
            var b = new byte[Rnd4(name.Length + 1)];
            Encoding.ASCII.GetBytes(name).CopyTo(b, 0);
            L.Writes.Add((at, b));
        }

        L.Taken = taken;
        L.Used = taken.Where(t => t.Value.Count > 0).Select(t => t.Key).OrderBy(i => i).ToArray();
        return L;
    }

    /// <summary>The stretches that aren't the level settings' to use in this file: the one Detailed Background Characters has when it is in.</summary>
    private HashSet<int> LevelRowsBlocked() => GetPropModelsState() == PropsPatchState.On
        ? PropModelsPatch.Stretches.Select(s => LevelRowsStretchOf(s.Start)).Where(i => i >= 0).ToHashSet()
        : new HashSet<int>();

    /// <summary>The bytes the patch is for these levels in one version of the game: the hook, the code, the list, the rows and the names.</summary>
    private List<(int At, byte[] Bytes)> LevelRowsWritesFor(LevelRowsSite site, IReadOnlyList<LevelRowSetting> levels)
    {
        var writes = LevelRowsPlan(site, levels).Writes;
        writes.Add((site.HookAt, BitConverter.GetBytes(JumpTo(site.Code))));
        return writes;
    }

    // ═══════════════════════════════ writing ═══════════════════════════════

    /// <summary>
    /// What the file would be with these levels' settings in (or with the patch out, for none): levelrows.py's install_bytes. The
    /// patch that is in is taken out first. Throws <see cref="LevelRowsRefused"/> and changes nothing when the settings or the file
    /// can't do it.
    /// </summary>
    private byte[] LevelRowsApply(IReadOnlyList<LevelRowSetting> levels)
    {
        if (LevelRowsSettingsProblem(levels) is { } bad) throw new LevelRowsRefused(bad, aboutSettings: true);
        var f = LevelRowsRead();
        var work = new BgdaExecutable((byte[])_data.Clone(), FilePath);
        if (f.Installed)
        {
            foreach (var i in f.Used) Pool3Original(LevelRowsPoolOf(i).Start).CopyTo(work._data, FileOffset(LevelRowsPoolOf(i).Start));
            work.WriteU32(FileOffset(LevelRowsPatch.HookAt), LevelRowsPatch.StockHook);
        }

        if (levels.Count == 0) return work._data;
        if (_us != null) LevelRowsPlan(LevelRowsSite.Us, levels); // refuses what the US file's own layout has no room for
        var layout = work.LevelRowsPlan(LevelRowsSite.Eu, levels);
        foreach (var i in layout.Used)
        {
            var p = LevelRowsPoolOf(i);
            if (work.Pool3StretchHolds(p.Start) == Pool3Holds.Other)
                throw new LevelRowsRefused($"The unused game code at 0x{p.Start:X8}-0x{p.Start + p.Bytes - 1:X8}, where the level settings would go, " +
                                           "holds something else: another patch uses it.");
        }

        foreach (var (at, bytes) in layout.Writes) bytes.CopyTo(work._data, FileOffset(at));
        work.WriteU32(FileOffset(LevelRowsPatch.HookAt), JumpTo(LevelRowsPatch.Code));
        return work._data;
    }

    /// <summary>
    /// Why these levels can't be written to this file (the settings, the room, another patch in the way, a file that isn't
    /// recognized), or null. An empty list takes the patch out: only a file that isn't recognized can't.
    /// </summary>
    public string? LevelRowsProblem(IReadOnlyList<LevelRowSetting> levels)
    {
        try
        {
            LevelRowsApply(levels);
            return null;
        }
        catch (LevelRowsRefused e)
        {
            return e.Message;
        }
    }

    /// <summary>
    /// Why the level settings can't be put in at all (the file is <see cref="LevelRowsState.Off"/> but something else is where the code,
    /// the list or a name would go; or the file isn't recognized), or null when they can or are in: the same check as for one
    /// level that uses a stock row.
    /// </summary>
    public string? LevelRowsCantGoIn()
    {
        var state = GetLevelRowsState(out var detail);
        return state switch
        {
            LevelRowsState.Unrecognized => detail,
            LevelRowsState.Off => LevelRowsProblem(new[] { LevelRowSetting.UsingRow("a", "default") }),
            _ => null
        };
    }

    /// <summary>
    /// Puts level settings in for these levels, or changes them (the patch that is in is taken out first, as levelrows.py does);
    /// an empty list takes the patch out and gives every stretch it used the game's bytes back. Throws
    /// <see cref="ArgumentException"/> for levels that can't be written (a bad or repeated name, an unknown stock row, an area level out of range, no room) and
    /// <see cref="InvalidOperationException"/> when the file isn't recognized or something else is where the patch goes; in both
    /// cases nothing is written.
    /// </summary>
    public void SetLevelRows(IReadOnlyList<LevelRowSetting> levels)
    {
        byte[] result;
        try
        {
            result = LevelRowsApply(levels);
        }
        catch (LevelRowsRefused e) when (e.AboutSettings)
        {
            throw new ArgumentException(e.Message);
        }
        catch (LevelRowsRefused e)
        {
            throw new InvalidOperationException("The level settings can't be written: " + e.Message);
        }

        result.CopyTo(_data, 0);
    }

    /// <summary>Takes the level settings out (Off does nothing).</summary>
    public void RemoveLevelRows() => SetLevelRows(Array.Empty<LevelRowSetting>());
}
