// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_newareas.py from actlists.py (version "acts1")
// (the act-list patch: oracle/actlists in the new-areas work folder).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaActListsPatch.cs
//
// ActListsPatch: a new level in an act's list (actlists.py version "acts1"), so the game keeps its state (dead monsters, broken
//   pots, opened chests, the explored automap) between visits and in the save, and, optionally, a level not in the game's name
//   list gets its own name as the text key on the save/load screen. The game keeps four act lists (counts at 0x002B0168,
//   pointers at 0x002B0178): runs of 8-byte entries (a pointer to the level's name, state bytes). At boot every entry's second
//   word becomes its block, (word + 0x450 + 1000) & ~0x7F, and the largest act's sum of blocks (202,112 in the stock game) sizes the
//   save file. For each act that gains a level the patch writes a new copy of the list (the stock entries, then the added ones)
//   and the names into one stretch of the fourth pool (Pool4), and changes the act's count word and pointer word. No code is added.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class ActListsPatch
{
    /// <summary>The version of actlists.py this was made from.</summary>
    public const string Version = "acts1";

    /// <summary>The four count words and the four pointer words (acts 1-4, 4 bytes apart), the cap on an act's sum of blocks, the
    /// most levels an act keeps, what the boot pass adds to an entry's second word, and the least block.</summary>
    public const int Counts = 0x002B0168, Pointers = 0x002B0178, Cap = 202112, MaxLevels = 20, Add = 2104, MinBlock = 2176;

    /// <summary>The fourth pool's stretches a list may go in, in the order they are tried (their index in <see cref="Pool4.Stretches"/>).</summary>
    public static readonly int[] Candidates = { 19, 8, 15 };

    /// <summary>The two words of FUN_001FEE00 the name fallback changes, the game's words there and the patch's.</summary>
    public const int NameWord1 = 0x001FEE50, NameWord2 = 0x001FEE54;
    public const uint StockNameWord1 = 0x3C020032, StockNameWord2 = 0x2442E288;
    public const uint OwnNameWord1 = 0x0240102D, OwnNameWord2 = 0x00000000;

    /// <summary>The stock lists: how many levels each act has, where each list is, and the level names (in order).</summary>
    public static readonly int[] StockCounts = { 11, 19, 9, 7 };
    public static readonly int[] StockPointers = { 0x002AFFF8, 0x002B0050, 0x002B00E8, 0x002B0130 };
    public static readonly string[][] StockNames =
    {
        new[] { "town", "tavern", "cellar1", "sewer1", "sewer2", "crypt1", "crypt2", "thieves1", "thieves2", "thieves3", "bthrone" },
        new[] { "windwalk", "minecamp", "burneye1", "burneye2", "burneye3", "burneye4", "sigtower", "smlcave1", "smlcave2", "smlcave3", "smlcave4", "mine1", "mine2", "mine3", "snowpeak", "burnfrst", "icecave1", "icecave2", "icecave3" },
        new[] { "chapel", "swamp1", "swamp2", "chelimb1", "chekeep1", "chekeep2", "bog1", "temple1", "gauntlet" },
        new[] { "towerb", "tower1", "tower2", "tower3", "tower4", "towerh", "towert" }
    };

    /// <summary>The words the patch relies on in the loader and the boot pass (address, the game's word).</summary>
    public static readonly (int Va, uint Word)[] Words =
    {
        (0x00325210, 0x00000450),
        (0x001F4B04, 0x2406FF80),
        (0x001F4B08, 0x8F82B2A0),
        (0x001F4B18, 0x244203E8),
        (0x001F4F74, 0x2A220014)
    };

    /// <summary>What must be the stock bytes (name, from, to exclusive, SHA-256 of the stock executable's bytes; the same in all
    /// three of the owner's builds): five functions and the four stock lists.</summary>
    public static readonly (string Name, int From, int To, string Sha256)[] Hashed =
    {
        ("FUN_001F4F00", 0x001F4F00, 0x001F5038, "ab62245dee19117d380b7bd9231eb7d01325bab6e4b81cab690f6dfa345afde4"),
        ("FUN_001F5318", 0x001F5318, 0x001F5400, "70fffcf95a0851ab24c45e161d8b75aeb7beaae24c8018edfdbb7d5c46644d07"),
        ("FUN_001FBF28", 0x001FBF28, 0x001FBF40, "1b624d6dafe4328106b4466b94686faec24cffadc149a2ed75af326c8e8bcd88"),
        ("FUN_001FF0B0", 0x001FF0B0, 0x001FF158, "a4645b77f669fa14ce4c26c0ef66ce882ec39ce0025740297c67d9e6e12fb2ab"),
        ("FUN_001FF4E0", 0x001FF4E0, 0x001FF594, "e95e61ad8c255b10e489b3aa14d26ec358c0360911a17cbf1f9dd9fe74eaa108"),
        ("the four stock lists (0x002AFFF8-0x002B0168)", 0x002AFFF8, 0x002B0168, "fa723917cd35fa36f75499a23b16171fd8aa53b6ed519d8f3e71487c3740383a")
    };

    /// <summary>With the name fallback on: the area-name key list and FUN_001FEE00 (its two name words as stock) must be stock too.</summary>
    public static readonly (string Name, int From, int To, string Sha256)[] NameFallbackHashed =
    {
        ("the area-name key list (0x002B0188-0x002B0234)", 0x002B0188, 0x002B0234, "cc24a7af1b9f58e0f0d5ad3d93efad03de0cc9e61478e741eb1ee7270f6f5169"),
        ("FUN_001FEE00 with its two name words as stock", 0x001FEE00, 0x001FEE70, "81d2924a7b922b21afd5ab684e42d11fced5da054db4a9c8c94649fad21564e9")
    };
}
