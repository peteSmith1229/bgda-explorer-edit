// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_newareas.py from actlists.py (version "acts2")
// (the act-list patch: oracle/actlists in the new-areas work folder).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaActListsPatch.cs
//
// ActListsPatch: a new level in an act's list (actlists.py version "acts2"), so the game keeps its state (dead monsters, broken
//   pots, opened chests, the explored automap) between visits and in the save, and, optionally, a level not in the game's name
//   list gets its own name as the text key on the save/load screen. The game keeps four act lists (counts at 0x002B0168,
//   pointers at 0x002B0178): runs of 8-byte entries (a pointer to the level's name, state bytes). At boot every entry's second
//   word becomes its block, (word + 0x450 + 1000) & ~0x7F, and the largest act's sum of blocks (202,112 in the stock game) sizes the
//   save file. For Act 3 or 4 with a level added the patch writes a new copy of the list (the stock entries, then the added ones)
//   and the names into one stretch of the fourth pool (Pool4), and changes the act's count word and pointer word.
//   Acts 1 and 2 are full, so a level added there takes its room from others. When either changes, both lists are written one after
//   the other from 0x002AFFF8, with the new names after them, up to Act 4's list at 0x002B0130 (Act 3's goes to its stretch), and
//   FUN_001F4F00, which stores the level being left, is written again in its own place (0x001F4F00): an added level is not stored in
//   a game saved before, whose stored blocks have other sizes, because there it would run past the end of the saved area.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class ActListsPatch
{
    /// <summary>The version of actlists.py this was made from.</summary>
    public const string Version = "acts2";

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

    /// <summary>Where the four stock lists are, up to the count words, and Act 4's, which stays: Acts 1's and 2's own lists and new names go before it.</summary>
    public const int Region = 0x002AFFF8, RegionEnd = 0x002B0168, Act4List = 0x002B0130;

    /// <summary>The four stock lists' bytes (Region to RegionEnd).</summary>
    public static readonly uint[] RegionStock =
    {
        0x003259D0, 0x00002378, 0x003259D8, 0x0000123E, 0x003259E0, 0x00007B70, 0x003259E8, 0x000067C0,
        0x003259F0, 0x00004EAC, 0x003259F8, 0x00005E24, 0x00325A00, 0x000043F8, 0x0031D550, 0x000036E2,
        0x0031D560, 0x00003AFC, 0x0031D570, 0x000029FE, 0x00325A08, 0x0000189C, 0x0031D580, 0x00001D7E,
        0x0031D590, 0x00001A2C, 0x0031D5A0, 0x000041A0, 0x0031D5B0, 0x00002A30, 0x0031D5C0, 0x00002166,
        0x0031D5D0, 0x00003584, 0x0031D5E0, 0x00001068, 0x0031D5F0, 0x00000582, 0x0031D600, 0x000006A4,
        0x0031D610, 0x00000A28, 0x0031D620, 0x000004BA, 0x00325A10, 0x00004C7C, 0x00325A18, 0x00004AE2,
        0x00325A20, 0x00003318, 0x0031D630, 0x000001E0, 0x0031D640, 0x0000639C, 0x0031D650, 0x000009B0,
        0x0031D660, 0x000017AC, 0x0031D670, 0x00000758, 0x00325A28, 0x00002E7C, 0x00325A30, 0x00002A1C,
        0x00325A38, 0x00008CA0, 0x0031D680, 0x0000706C, 0x0031D690, 0x00003CDC, 0x0031D6A0, 0x0000526C,
        0x00325A40, 0x00005046, 0x00325A48, 0x00003FDA, 0x0031D6B0, 0x00003E80, 0x00325A50, 0x00005C62,
        0x00325A58, 0x00006A86, 0x00325A60, 0x00006590, 0x00325A68, 0x0000623E, 0x00325A70, 0x00003E1C,
        0x00325A78, 0x00002E18, 0x00325A80, 0x000015E0
    };

    /// <summary>FUN_001F4F00, which stores the level being left: where it is, the game's words and the patch's (the same room, zeros after its end).</summary>
    public const int Store = 0x001F4F00, StoreEnd = 0x001F5038;
    public static readonly uint[] StoreStock =
    {
        0x27BDFF80, 0x8F83C278, 0xFFB20020, 0x24020004, 0xFFBF0070, 0x0080902D, 0xFFB60060, 0xFFB50050,
        0xFFB40040, 0xFFB30030, 0xFFB10010, 0x10620037, 0xFFB00000, 0x0C07FC2C, 0x0240202D, 0x2403FFFF,
        0x10430033, 0x0000102D, 0x40034800, 0x3C020061, 0x0000A82D, 0x24539C80, 0x0000882D, 0x2674000C,
        0x10000004, 0x3C160061, 0x26310001, 0x8C620000, 0x02A2A821, 0x2A220014, 0x1040000B, 0x00118100,
        0x02702021, 0x80820000, 0x1040000C, 0x00000000, 0x0C0899A8, 0x0240282D, 0x1440FFF3, 0x02901821,
        0x10000002, 0x02701021, 0x02701021, 0x80430000, 0x14600012, 0x02901021, 0x02702021, 0x0C0899F9,
        0x0240282D, 0x0C07FC2C, 0x0240202D, 0x8F84BB58, 0x3C05002B, 0x24A50178, 0x000210C0, 0x00042080,
        0x02903021, 0x00852021, 0x8C830000, 0x00431021, 0x8C440004, 0xACC40000, 0x02901021, 0x26C49DD0,
        0x8C450000, 0x0C07FC92, 0x02A42021, 0x0000102D, 0xDFBF0070, 0xDFB60060, 0xDFB50050, 0xDFB40040,
        0xDFB30030, 0xDFB20020, 0xDFB10010, 0xDFB00000, 0x03E00008, 0x27BD0080
    };

    public static readonly uint[] StoreWords =
    {
        0x27BDFFC0, 0xFFBF0030, 0xFFB00000, 0xFFB10008, 0xFFB20010, 0xFFB30018, 0xFFB40020, 0x8F83C278,
        0x24020004, 0x10620028, 0x0080902D, 0x0C07D3FB, 0x0000A02D, 0x10400024, 0x0040982D, 0x3C100061,
        0x26109C80, 0x0000882D, 0x92020000, 0x1040000F, 0x0200202D, 0x0C0899A8, 0x0240282D, 0x10400015,
        0x00000000, 0x0C07D3FB, 0x0200202D, 0x10400004, 0x8E04000C, 0x8C420004, 0x00441026, 0x0282A025,
        0x02248821, 0x1000FFF0, 0x26100010, 0x12800004, 0x8E620000, 0x3C030031, 0x0043102B, 0x1440000A,
        0x0200202D, 0x0C0899F9, 0x0240282D, 0x8E620004, 0xAE02000C, 0x8E05000C, 0x3C040061, 0x24849DD0,
        0x0C07FC92, 0x00912021, 0x0000102D, 0xDFBF0030, 0xDFB00000, 0xDFB10008, 0xDFB20010, 0xDFB30018,
        0xDFB40020, 0x03E00008, 0x27BD0040, 0x27BDFFF0, 0xFFBF0000, 0x0C07FC2C, 0x00000000, 0x2403FFFF,
        0x10430008, 0x8F84BB58, 0x3C03002B, 0x00042080, 0x00641821, 0x8C630178, 0x000210C0, 0x10000002,
        0x00431021, 0x0000102D, 0xDFBF0000, 0x03E00008, 0x27BD0010, 0x00000000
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
