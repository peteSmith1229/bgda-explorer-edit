// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_champions.py from champions.py (version 1)
// (BGDA_patches/champions-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaChampionPatch.cs
//
// ChampionPatch: Champion monsters (champions.py version 1, Champion test 1's, played in the game 4 December 2026:
//   "Champions works great!"). Any of the 31 ordinary kinds Improved Enemy AI knows (the 32 but the Wisp) the level's object
//   factory makes may be a Champion: by chance (Easy 3%, Normal 5%, Hard 8%, Extreme 12%), or by its champion= property
//   (below 0 never; 2-9 that power; 1 or 10 and up a power at random; 0 or none the chance). A Champion is drawn
//   1.3x as big, has 3x the health, 1.25x the armour class and 3x the XP, deals 1.5x the damage, drops a
//   second, richer loot when it dies, and has one of eight powers, in its colour: Fiery, Frost, Shocking and Venomous
//   (its blows of that element, and immune to it), Swift (2x as fast), Vampiric (half a landed blow back as
//   health), Regenerating (8/256 of its full health every 64 frames when not hit for 150 frames) and Stoneskin (half
//   damage from blunt, bladed and ranged weapons). Its code and data are in 22 of the third pool's stretches (Pool3),
//   none any spider version's, 2,108 bytes; each stretch is written whole (code or data, then nops). Nine hooks, none
//   any other patch's.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class ChampionPatch
{
    /// <summary>The version WorldExplorer writes (1: Champion test 1's).</summary>
    public const int Version = 1;

    /// <summary>The data block: "CHMP", the version at +4, the chances at +8, the factors, the power list and "champion".</summary>
    public const int DataVa = 0x0020A018, VersionAt = 4, ChanceAt = 0x08, PowerListAt = 0x34,
        PowerCountAt = 0x33, KeyAt = 0x3C;

    public const string Mark = "CHMP";

    /// <summary>The property the patch reads (as the game reads one: the first "champion=", atoi; 0 without one).</summary>
    public const string Key = "champion";

    /// <summary>A Champion's record in its object: at +0x2F0, its address ^ RecordMagic; its power at +0x2F4.</summary>
    public const int RecordAt = 0x2F0, PowerAt = 0x2F4;

    public const uint RecordMagic = 0x43484D50;

    /// <summary>The chance a monster is a Champion, in 65,536, by difficulty (Easy, Normal, Hard, Extreme).</summary>
    public static readonly int[] Chance = { 1966, 3277, 5243, 7864 };

    /// <summary>A Champion's health (1-32000), armour class, XP and size factors; Swift's haste; the pulse of its colour (x1 to
    /// x(1 + 31 x Pulse) every 64 frames).</summary>
    public const float HealthFactor = 3.0f, ArmourFactor = 1.25f, XpFactor = 3.0f, SizeFactor = 1.3f, SwiftHaste = 2.0f,
        Pulse = 0.009677419f;

    public const int HealthMax = 32000;

    /// <summary>In 256ths: its damage, the share of a landed blow a Vampiric one gets back, the share of its full health a
    /// Regenerating one gets back every 64 frames, and its loot's item budget; and the frames a Regenerating one waits after a hit.</summary>
    public const int Damage = 384, Vampiric = 128, Regenerate = 8, LootBudget = 512, RegenerateWait = 150;

    /// <summary>Its loot: the game's monster drop (FUN_0011EF28) with f12-f17 these (height, scatter, gold x, gold chance, the
    /// row, the item).</summary>
    public static readonly float[] Loot = { 36.0f, 2.0f, 2.0f, 1.0f, 9.0f, 1.0f };

    /// <summary>The powers, 1-8 (champion=2-9), and those a random Champion has (all eight).</summary>
    public static readonly string[] PowerNames = { "Fiery", "Frost", "Shocking", "Venomous", "Swift", "Vampiric", "Regenerating", "Stoneskin" };

    public static readonly int[] RandomPowers = { 1, 2, 3, 4, 5, 6, 7, 8 };

    /// <summary>Per power: the damage type it adds to its blows, on how many of 65,536 of them, and its +0x3C bits (an
    /// element's immunity; Stoneskin's resistances).</summary>
    public static readonly (uint Type, uint Chance, uint Resist)[] Powers =
    {
        (0x00020, 0x08000, 0x08000),
        (0x00400, 0x10000, 0x00100),
        (0x00080, 0x04000, 0x01000),
        (0x40000, 0x08000, 0x80000),
        (0x00000, 0x00000, 0x00000),
        (0x00000, 0x00000, 0x00000),
        (0x00000, 0x00000, 0x00000),
        (0x00000, 0x00000, 0x00015)
    };

    /// <summary>Per power: the lights' red, green and blue multiplied.</summary>
    public static readonly (float R, float G, float B)[] Tints =
    {
        (1.35f, 0.55f, 0.25f),
        (0.55f, 0.85f, 1.45f),
        (1.35f, 1.3f, 0.45f),
        (0.55f, 1.3f, 0.3f),
        (1.45f, 1.45f, 1.45f),
        (1.1f, 0.2f, 0.3f),
        (0.4f, 1.25f, 1.05f),
        (0.6f, 0.55f, 0.5f)
    };

    /// <summary>The 31 kinds that can be Champions, by the class names the factory knows them by, and their vtables.</summary>
    public static readonly string[] Kinds =
    {
        "BlackSteelGolem", "BrassGolem", "BronzeGolem", "BugBear", "Bulette", "DisplacerBeast", "DrowFemale", "DrowMale",
        "DrowRider", "FireElemental", "FrostGiant", "Gargoyle", "GelCube", "GiantRat", "Gnoll", "Kobold",
        "KoboldShaman", "Lizardman", "Minotaur", "Ogre", "OnyxGolem", "Skeleton", "Slime", "SmallSpider",
        "Spider", "SteelGolem", "Thief", "Umberhulk", "Wolf", "Yeti", "Zombie"
    };

    public static readonly uint[] KindVtables =
    {
        0x00318380, 0x00318610, 0x00318878, 0x003190D8, 0x00317D80, 0x0031BD08, 0x0031B770, 0x0031AE40,
        0x0031BA50, 0x003122C0, 0x00312580, 0x00319360, 0x00314908, 0x00312B78, 0x0031BF60, 0x003132E0,
        0x00313240, 0x00317690, 0x00314128, 0x00313E80, 0x00318AE8, 0x00313790, 0x00313B30, 0x00314BF8,
        0x00314CA8, 0x00318D68, 0x00319D68, 0x00317988, 0x0031C808, 0x00314520, 0x003197F8
    };

    /// <summary>Its hooks: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x001280C8, 0x02C0102D, 0x0805AA73, "move v0, s6: the object factory's way out"),
        (0x0011F838, 0x27BDFE60, 0x08056C0E, "addiu sp, sp, -0x1A0: the damage dispatcher's first word"),
        (0x0011F83C, 0xFFB70140, 0x00000000, "sd s7, 0x140(sp): its second"),
        (0x00120A08, 0x0280282D, 0x0C081B25, "move a1, s4: a landed blow's damage to the target"),
        (0x00129A60, 0x27BDFFE0, 0x0804D2D7, "addiu sp, sp, -0x20: the animation step's first word"),
        (0x00129A64, 0x0080302D, 0x00000000, "move a2, a0: its second"),
        (0x0010DBE0, 0x27BDFF20, 0x08041269, "addiu sp, sp, -0xE0: the model draw's first word"),
        (0x0010DBE4, 0x8F82A0C8, 0x00000000, "lw v0, -0x5F38(gp): its second"),
        (0x0011F5B0, 0x0C05D0E8, 0x0C0820FC, "jal 0x001743A0: the monster drop's item")
    };

    /// <summary>Its stretches of the third pool (2, 14, 15, 18, 23, 24, 26, 27, 30, 37, 41, 48, 49, 52, 55, 58, 62, 66, 67, 71, 75, 82), each as the patch writes it whole (base64).</summary>
    public static readonly (int Start, int End, string Base64)[] Stretches =
    {
        (0x001049A4, 0x001049D0, "8AKIjEhDCTxQTSk1JkgkAQMACRUAAAAA0RMICAAAAAAg/70n+jYECMiggo8="),
        (0x00132280, 0x001322D0, "nKSMjxkADTwNZq01GGCNAW48DTxf8601IWCNAZykjK8CZAwAIQALPEugaZEGACARAAAAABsAiQEQYAAAIWCLARIUCAhMoIWRoR8ICAAAAAA="),
        (0x00134B5C, 0x00134BE8, "8AKIjEhDCTxQTSk1JkgkARsACRX0AoqQWgGLhBYAYBn7/0glDwAAFSEACTw4oCDFAmMARlABiIz4AomMEAAJEQAAAAAOAAARAAiIREIIAEYACAhEAQAINVABiKwIAAAQ+AKIrPn/SCUFAAAVAAAAAIENBQgAAAAALCkICAAAAADg/70nmqYECC0wgAA="),
        (0x00138FF8, 0x00139018, "AIAAAAABAAAAEAAAAAAIAAAAAAAAAAAAAAAAABUAAAA="),
        (0x00143604, 0x00143690, "yKSIj3EBiZAmSCgBPwApMREAIBUhAAw8RAKJjCNICQFGoI2VKkgtAQsAIBX2Ao2URKCOlRhwrgEDcg4AAQDPKQEAGCQLcA8DIVhuASp4qwELWK8BWgGLpPfSBAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x0015B038, 0x0015B080, "LWCgACIAGDxYXxgnCcgAAwAAAAAIAIARIQADPECgYpQYMMIAAzIGABg44gADOgcArWYHCPQCgpFg/r0nEH4ECEABt/8AAAAA"),
        (0x0016A9CC, 0x0016AA28, "EwDAEhgACTw4AMiOsHMpJTEACzwjQAsBAAAqlQwAQBECACkl/P9IFQAAAADg/70nEAC//y0gwAItMAAAIQAFPNKyBAxUoKUkiB8ICAAoAgAtEMACNKAECAAAAAA="),
        (0x0016AB70, 0x0016ABF4, "wP+9JzAAv/8gALD/LYCAABAACI4AAKivFAAIjgQAqK8YAAiOCACoryEACTxgoCzFZKAtxWigLsVsoC/FcKAwxXSgMcUBAAokSqAqoTQABYbKewQMLSCgAyEACTxKoCChMAC/3yAAsN8IAOADQAC9JwAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x001873B0, 0x001873F0, "gIMQhniI2JCAfQi9cLdArlC6wCKAJWCTCEl4K2C/4DJAMpB2KEGAPuiKkDcwO/hLqExojWidiHkIyCBF+JcAAA=="),
        (0x001D9AB4, 0x001D9B10, "//9CJMAQAgAhAA08IWiiAQCBro0NAMARBIGvjZykgo8ZAAM8DWZjNBgQQwBuPAM8X/NjNCEQQwCcpIKvAhQCACsQTwAKcAIAJVhuAWD+vScQfgQIQAG3/wAAAAA="),
        (0x001FBED4, 0x001FBF28, "IQALPGQBwMYwoGHFAgABRmQBwOZoAcDGNKBhxQIAAUZoAcDm9ALIkv//CCWAQAgAFAAJPCFIKAH4jyqNPADIjiVACgE8AMiuEAC/34eqBQggAL0n"),
        (0x00204F44, 0x00204FC8, "sP+9J0AAv/8wALD/AACl/wgApv8QAKf/LYCAAO8yCAwAAAAABiAEDAAAAAAtIAACAACl3wgApt8QAKffcRIEDAAAAAAYAKDnIACi/+QfBAwAAAAAIACi3xgAoMdAAL/fMACw3wgA4ANQAL0nAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x00205048, 0x002050C8, "SEMIPFBNCDUmQBYB8ALIrvQCxaL1AsCi+ALAriEACzxaAciGAACIRCAAgEYooGHFAgABRiQAAEYAAAhEAX0JKQB9CiQKQEkBAQAJKQEACiQLQEkBWgHIpvYCyKZ2AciGAACIRCAAgEYsoGHFAgABRiQAAEYAAAhEte8HCHYByKY="),
        (0x00206C94, 0x00206D18, "LSiAAhcAgBotYMAAIgAYPFhfGCcJyAADAAAAABEAgBH0Ao2R+v+tJQ4AoBUhAA48QqDOlRhwjgIDcg4AAQDPKQEAGCQLcA8DWgGNhQUAoBkhaK4B9gKOlSp4zQELaM8BWgGNpQgA4AMAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x00207E20, 0x00207EA0, "GACgBP7/qCQIAAktGgAgFQEABSUCAAglFQAAFSEACzwgsYmPAwApMUBICQAhSCsBIKAplZykjI8ZAA08DWatNRhgjQFuPA08X/OtNSFgjQGcpIyvAmQMACtQiQEEAEAVAAAAABAAv9+HqgUIIAC9J6DIBAgAAAAAEhQICAAAAAA="),
        (0x00208100, 0x00208140, "IAAAAACAAAAABAAAAAABAIAAAAAAQAAAAAAEAACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=="),
        (0x002083F0, 0x00208410, "IQAIPEqgCZEDACARSKAJlRgoqQADKgUA6NAFCAAAAAA="),
        (0x0020A018, 0x0020A078, "Q0hNUAEAAACuB80MexS4HgAAQEAAAKA/AABAQGZmpj8AAABACo4ePIABgAAIAJYAAAIACAECAwQFBgcIY2hhbXBpb24AAAAAAAAQQgAAAEAAAABAAACAPwAAEEEAAIA/"),
        (0x0020A4B0, 0x0020A4F0, "9QKIkAEACTELACAVAQAINfUCiKDQ/70nIAC//xAApP/cqgUMAACs5yAAv98QAKTfAACsxzAAvSf30gQIAAAAAA=="),
        (0x0020CBBC, 0x0020CC40, "yKSIjz8ACDEgAAkpPwAKOQpASQEAAIhEIACARiEACzw8oGHFAgABRoA/CTwACIlEAAABRvQCiJD//wglwEgIAIBACAAhQAkBIQAJPCFIKAEkEizFKBItxSwSLsUCYwBGQmsARggA4AOCcwBGAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x00211224, 0x00211288, "zcysP83MDD8AAIA+zcwMP5qZWT+ambk/zcysP2Zmpj9mZuY+zcwMP2Zmpj+amZk+mpm5P5qZuT+ambk/zcyMP83MTD6amZk+zczMPgAAoD9mZoY/mpkZP83MDD8AAAA/AAAAAA=="),
        (0x00225F58, 0x00225FD8, "EAANPCtwjQEZAMAVAAINPCtwjQEWAMARCAANPAwAjo0kcM0BDADAEQAAAAA8AIyNDwCAEQAAAAAMAIyNEAANPCtwjQEKAMAVAAINPCtwjQEHAMARAAAAAPACjo1IQw08UE2tNSZorAECAK4RAAAAAC1gAAAIACADAAAAAAAAAAA=")
    };
}
