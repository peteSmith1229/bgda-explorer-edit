// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_newareas.py from levelrows.py (version "rows2")
// (the level-rows patch: oracle/levelrows in the new-areas work folder).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaLevelRowsPatch.cs
//
// LevelRowsPatch: a settings row of its own for a new level (levelrows.py version "rows2": as rows1, played in the game on
//   14 December 2026, and a row of its own can have an area level too, played on 24 December 2026, the docks). The loader
//   FUN_001826A0 looks a level's name up in a table of 46 rows of 56 bytes at 0x002AB2D8 (the first row whose name is
//   contained in the level's name, else the last, default row). The patch changes one word, at 0x001828D8, to a "j" to a
//   19-word hook at 0x001D49E0. The hook compares the level's name, exactly, with a list of 12-byte entries (name pointer,
//   byte offset from the table, row number N): a name in the list gets the row at the table + N x 56 (a stock row, or one of
//   the patch's own rows below the table); any other name goes through the stock loop as before. All of it lives in 15
//   stretches of the third pool (Pool3), placed by a fixed rule (BgdaExecutable.LevelRows.cs).
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class LevelRowsPatch
{
    /// <summary>The version of levelrows.py this was made from.</summary>
    public const string Version = "rows2";

    /// <summary>The loader's word the hook replaces, the game's word there, the hook's code (19 words) and the loader's two
    /// jump targets (the code's "j" to the stock lookup's join and to its loop).</summary>
    public const int HookAt = 0x001828D8, Code = 0x001D49E0, CodeWords = 19, Join = 0x00182904, Loop = 0x001828E8;
    public const uint StockHook = 0x10000003;

    /// <summary>The game's table: its address, a row's size, the rows (45 named and the default), the default row's number, the
    /// places in a row of its area level (a float: what the monsters' health, damage and worth are worked out from) and its flags
    /// word, and a list entry's size.</summary>
    public const int Table = 0x002AB2D8, RowSize = 56, RowCount = 46, DefaultRow = 45, LevelAt = 0x04, FlagsAt = 0x34, EntrySize = 12;

    /// <summary>The table's 2,576 bytes in the stock executable (SHA-256; the same in the two larger builds).</summary>
    public const string TableSha256 = "0f59ba4bf015616027c6055331a8336809e12942f98496613f5ec57dbba72965";

    /// <summary>A level name is 1 to this many characters of a-z 0-9 _.</summary>
    public const int NameMax = 8;

    /// <summary>The loader's words the patch relies on (the hook word, at <see cref="HookAt"/>, is the patch's own and left out).</summary>
    public static readonly (int Va, uint Word)[] LoaderWords =
    {
        (0x001828D0, 0x3C02002B),
        (0x001828D4, 0x2453B2D8),
        (0x001828DC, 0x0260882D),
        (0x001828E8, 0x8E250000),
        (0x00182904, 0x12C00003)
    };

    /// <summary>The hook's 19 words for a list at address 0: the first two (lui t0 / addiu t0) carry the list's address (its high
    /// half, rounded, and its low half, signed) in their low 16 bits, so the code is this with those two filled in.</summary>
    public static readonly uint[] HookTemplate =
    {
        0x3C080000, 0x25080000, 0x8D0A0000, 0x1140000D,
        0x2508000C, 0x0280582D, 0x914C0000, 0x916D0000,
        0x254A0001, 0x158DFFF8, 0x256B0001, 0x1580FFFA,
        0x00000000, 0x8D12FFF8, 0x8D15FFFC, 0x08060A41,
        0x0240802D, 0x08060A3A, 0x00000000
    };

    /// <summary>The 15 stretches of the third pool the patch may use (levelrows.py POOL15): the pool's stretch number (its index in
    /// <see cref="Pool3.Stretches"/>), start, size, the row slots it holds (rows of 56 bytes at whole multiples from the table) and the
    /// bytes before the first slot.</summary>
    public static readonly (int Index, int Start, int Bytes, int Slots, int Pad)[] Pool =
    {
        (1, 0x00103204, 52, 0, 0),
        (3, 0x00108200, 48, 0, 0),
        (12, 0x00130FFC, 60, 1, 4),
        (16, 0x001388F4, 44, 0, 0),
        (17, 0x00138A90, 80, 0, 0),
        (31, 0x001AEE00, 80, 1, 8),
        (33, 0x001BFD70, 80, 1, 16),
        (34, 0x001C25B0, 80, 1, 16),
        (36, 0x001D49E0, 80, 0, 0),
        (38, 0x001E2234, 52, 0, 0),
        (53, 0x00206FD8, 80, 1, 8),
        (56, 0x00207EE0, 80, 1, 24),
        (57, 0x00207F60, 48, 0, 0),
        (60, 0x00208380, 48, 0, 0),
        (64, 0x002084E0, 48, 0, 0)
    };

    /// <summary>The placement rule: the code's stretch; the row stretches, highest address first; the stretches the list may use, in
    /// order (the first that holds it); the stretches that may hold names, in order (after the free space round the rows).</summary>
    public const int CodeIndex = 36;
    public static readonly int[] RowOrder = { 56, 53, 34, 33, 31, 12 };
    public static readonly int[] ListOrder = { 64, 60, 57, 38, 17 };
    public static readonly int[] NameOrder = { 64, 60, 57, 38, 17, 16, 3, 1 };

    /// <summary>The game's table as the plan lists it: each row's name, flags and area level; the last is the default row (no name).</summary>
    public static readonly (string Name, uint Flags, float Level)[] StockRows =
    {
        ("tutor", 0x00080000, 1),
        ("cuttown", 0x00080428, 1),
        ("town", 0x00080428, 1),
        ("tavern", 0x00880060, 1),
        ("cellar", 0x00080008, 1),
        ("sewer1", 0x00080000, 2),
        ("sewer2", 0x00080000, 3),
        ("crypt1", 0x00080000, 4),
        ("crypt2", 0x00080010, 5),
        ("thieves1", 0x00080000, 6),
        ("thieves2", 0x00080000, 7),
        ("thieves3", 0x00080000, 8),
        ("bthrone", 0x00080000, 1),
        ("windwalk", 0x00535404, 1),
        ("minecamp", 0x00100424, 1),
        ("burneye1", 0x00101405, 2),
        ("burneye2", 0x00101405, 3),
        ("burneye3", 0x00101405, 4),
        ("burneye4", 0x00101405, 5),
        ("smlcave", 0x00141000, 5),
        ("sigtower", 0x00101405, 6),
        ("snowpeak", 0x00100001, 1),
        ("mine1", 0x00101100, 7),
        ("mine2", 0x00101100, 8),
        ("mine3", 0x00103000, 9),
        ("burnfrst", 0x00100404, 10),
        ("icecave1", 0x00141000, 11),
        ("icecave2", 0x00141000, 12),
        ("icecave3", 0x00141000, 13),
        ("chapel", 0x00200100, 1),
        ("swamp1", 0x02201000, 2),
        ("swamp2", 0x00201204, 3),
        ("chelimb", 0x0C200004, 4),
        ("chekeep1", 0x08200204, 5),
        ("chekeep2", 0x00200000, 6),
        ("bog", 0x00200204, 7),
        ("temple", 0x00200000, 8),
        ("gauntlet", 0x00200000, 6),
        ("towerb", 0x01200000, 9),
        ("tower1", 0x01200000, 10),
        ("tower2", 0x01200000, 11),
        ("tower3", 0x01200000, 12),
        ("tower4", 0x01200000, 13),
        ("towerh", 0x01200000, 14),
        ("towert", 0x01200000, 15),
        ("default", 0x00200000, 1)
    };

    /// <summary>The levels on the disc (53 names of its GOB files, without .GOB, the game's own list), which a new level's name should not be.</summary>
    public static readonly string[] DiscLevels =
    {
        "bog1", "bthrone", "burneye1", "burneye2", "burneye3", "burneye4", "burnfrst", "cellar1",
        "chapel", "chekeep1", "chekeep2", "chelimb1", "crypt1", "crypt2", "csewer1", "cuttown",
        "gauntlet", "icecave1", "icecave2", "icecave3", "mine1", "mine2", "mine3", "minecamp",
        "old", "save", "sewer1", "sewer2", "shells1", "sigtower", "smlcave1", "smlcave2",
        "smlcave3", "smlcave4", "snowpeak", "swamp1", "swamp2", "tavern", "temple1", "test",
        "thieves1", "thieves2", "thieves3", "tower1", "tower2", "tower3", "tower4", "towerb",
        "towerh", "towert", "town", "tutor", "windwalk"
    };
}
