// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_wyrmlings.py from wyrmling.py (version 2)
// (BGDA_patches/wyrmlings-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaWyrmlingPatch.cs
//
// WyrmlingPatch: White dragon wyrmlings (wyrmling.py version 2, wyrmlings test 2's, played in the game 12 December
//   2026: "This works much better now"). A Dragon with scale=N (N percent of Ciraxis's size; 10-300, not 100) is a
//   wyrmling: Ciraxis shrunk to a normal monster, with his model, moves and ice-armour plates, without his boss bar, boss
//   music, ciraxisDead flag, camera pull-back or ice from the ceiling. Its size, health (x k^2), XP (x k^2), claw and wing
//   gust (10 x k), breath boulders (2-3 x that, drawn x k, sparing other monsters), stomp and shakes are its size's; with
//   Aggressive Bosses it fights as the game does without them. Every Dragon gets its numbers in its object (Ciraxis his own),
//   which twenty of his code's loads now read. Its code (1,140 bytes) and data are in 22 of the third pool's
//   stretches (Pool3), none any spider's or Champion's, 1,268 bytes, each written whole (code or data, then nops).
//   38 hooks: 18 calls into the code and 20 loads, none any other patch's.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class WyrmlingPatch
{
    /// <summary>The version WorldExplorer writes (2: wyrmlings test 2's; 1, test 1's, let Aggressive Bosses' frost ring and
    /// faster flights run for a wyrmling too).</summary>
    public const int Version = 2;

    /// <summary>The data block: "WYRM", the version at +4, "scale" at +8.</summary>
    public const int DataVa = 0x00208420, VersionAt = 4, KeyAt = 0x08;

    public const string Mark = "WYRM";

    /// <summary>The class and the property the patch reads (as the game reads one: the first "scale=", atoi; 0 without one).</summary>
    public const string ClassName = "Dragon", Key = "scale";

    /// <summary>scale= 0 or less, or 100, is Ciraxis; others are clamped to Min-Max.</summary>
    public const int ScaleMin = 10, ScaleMax = 300, CiraxisScale = 100;

    /// <summary>A wyrmling's mark in its object (a u16 at +0x2A8; 0 for Ciraxis).</summary>
    public const int ObjectMark = 0x5759, ObjectMarkAt = 0x2A8;

    /// <summary>Ciraxis's numbers a wyrmling's are k (N / 100) or k^2 times: his health on Normal with one player (1500 x the
    /// difficulty's factor), his claw's and wing gust's damage, his breath boulders' least and most, his drawn size in ICECAVE3.</summary>
    public const int CiraxisHealth = 1500, CiraxisDamage = 10, BoulderMin = 20, BoulderMax = 30;

    public const float CiraxisDraw = 0.8f;

    /// <summary>The game's code the patch hooks: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x001227BC, 0x0C073F1E, 0x0C056C43, "jal 0x001CFC78: the factory's Dragon"),
        (0x001D051C, 0xA22002E7, 0x08081323, "sb zero, 0x2E7(s1): the AI's first store"),
        (0x001D0600, 0x0C04A698, 0x0808B4F5, "jal 0x00129A60: the AI's call before FUN_001D2230 (Aggressive Bosses' frost ring hook)"),
        (0x001D06E0, 0x0C074BF8, 0x0C0832B3, "jal 0x001D2FE0: the ceiling's ice (landing)"),
        (0x001D0708, 0x0C05386A, 0x0C083405, "jal 0x0014E1A8: the landing's shake"),
        (0x001D0818, 0xAF85A49C, 0x080833ED, "sw a1, -0x5B64(gp): the random number's store before a flight's length"),
        (0x001D0840, 0x0C074BF8, 0x0C0832B3, "jal 0x001D2FE0: the ceiling's ice (flying)"),
        (0x001D08F8, 0xC7949990, 0xC63402F8, "lwc1 f20, -0x6670(gp): the gust's reach^2 (take-off)"),
        (0x001D0918, 0x2405000A, 0x862502AA, "addiu a1, zero, 10: the gust's damage (the target)"),
        (0x001D09EC, 0x2405000A, 0x862502AA, "addiu a1, zero, 10: the gust's damage (the other player)"),
        (0x001D0A6C, 0x0C074BF8, 0x0C0832B3, "jal 0x001D2FE0: the ceiling's ice (take-off)"),
        (0x001D0BE4, 0xAF86A49C, 0x080820CE, "sw a2, -0x5B64(gp): the random number's store before the next take-off's time"),
        (0x001D0CE8, 0xC7849994, 0xC62402F8, "lwc1 f4, -0x666C(gp): the gust's reach^2 (roar)"),
        (0x001D0D08, 0x2405000A, 0x862502AA, "addiu a1, zero, 10: the gust's damage (roar)"),
        (0x001D0E14, 0xC78C9998, 0xC62C02FC, "lwc1 f12, -0x6668(gp): the breath's bone scale"),
        (0x001D0E20, 0x4481A000, 0xC63402E8, "mtc1 at, f20: the breath's -155"),
        (0x001D125C, 0x3C050032, 0x0C084535, "lui a1, 0x32: after the boulder's constructor"),
        (0x001D13AC, 0x0C05386A, 0x0C083405, "jal 0x0014E1A8: the jump's shake"),
        (0x001D1400, 0xC783999C, 0xC62302EC, "lwc1 f3, -0x6664(gp): the stomp's reach^2 from body 0"),
        (0x001D1434, 0x44811800, 0xC62302F0, "mtc1 at, f3: the stomp's 3600 (body 1)"),
        (0x001D1484, 0x44811800, 0xC62302F4, "mtc1 at, f3: the stomp's 6400 (bodies 2, 3)"),
        (0x001D1594, 0xC78499A0, 0xC62402EC, "lwc1 f4, -0x6660(gp): the stomp's reach^2 from body 0 (other player)"),
        (0x001D15F8, 0x44812000, 0xC62402F0, "mtc1 at, f4: the stomp's 3600 (other player)"),
        (0x001D1624, 0x4481A000, 0xC63402F4, "mtc1 at, f20: the stomp's 6400 (other player)"),
        (0x001D17A8, 0x0C05386A, 0x0C083405, "jal 0x0014E1A8: the death's shake"),
        (0x001D17C0, 0x44800000, 0x08083246, "mtc1 zero, f0: a dead dragon's wait for the camera"),
        (0x001D1860, 0xA782A50A, 0x0C0821A9, "sh v0, -0x5AF6(gp): the boss bar's health"),
        (0x001D1868, 0x8622015A, 0x0C089F65, "lh v0, 0x15A(s1): the plates' health"),
        (0x001D1898, 0xC78C99A4, 0xC62C02FC, "lwc1 f12, -0x665C(gp): the plates' bone scale"),
        (0x001D21E0, 0x0C07C00C, 0x0C04BB38, "jal 0x001F0030: SetState 9's music stop"),
        (0x001D22A4, 0xC78C99D8, 0xC60C02FC, "lwc1 f12, -0x6628(gp): the mist's bone scale"),
        (0x001D22B0, 0x4481A000, 0xC61402E8, "mtc1 at, f20: the mist's -155"),
        (0x001D2ED0, 0x2406000A, 0x860602AA, "addiu a2, zero, 10: the claw's least damage"),
        (0x001D2ED4, 0x2407000A, 0x860702AA, "addiu a3, zero, 10: the claw's most damage"),
        (0x001D2F94, 0x2406000A, 0x860602AA, "addiu a2, zero, 10: the claw's least damage (other player)"),
        (0x001D2F98, 0x2407000A, 0x860702AA, "addiu a3, zero, 10: the claw's most damage (other player)"),
        (0x001D3F24, 0x0C047E0E, 0x0C040AF1, "jal 0x0011F838: the boulder's hit"),
        (0x001D44DC, 0x0C04F986, 0x0C06EC47, "jal 0x0013E618: the boulder's draw")
    };

    /// <summary>Its stretches of the third pool (0, 10, 11, 25, 32, 39, 43, 44, 45, 47, 50, 54, 59, 63, 65, 69, 70, 72, 73, 76, 84, 86), each as the patch writes it whole (base64).</summary>
    public static readonly (int Start, int End, string Base64)[] Stretches =
    {
        (0x00102BC4, 0x00102C10, "TAG5lFlXGCQLADgXAAAAAAwAmYwwADkzEAAYJAMAOBcAAAAACADgAy0QAABOAbmEQDAZACE42QAOfgQIAAAAAAAAAAAAAAAAAAAAAA=="),
        (0x0012ECE0, 0x0012ED08, "qAI5lllXGCQDADgXAAAAAH5IBwgAAAAADMAHCAAAAAAAAAAAAAAAAA=="),
        (0x00130CD8, 0x00130D00, "NMMBPAAggUQCIQJGbAEE5hwABMYCIQJGHAAE5hkfCAgAAAAAAAAAAA=="),
        (0x0015B10C, 0x0015B198, "4P+9JxAAv/8AALD/Hj8HDC2AgAAtIAACIQAFPCiEpSTSsgQMLTAAAGQACCQtSAAACgBAGAAAAAAIAEgQCgBKKAoACyQLEGoBLQFKKCwBCyQKEGoBAgAAEFlXCSRkAAIkqAIJpgAQgkSgEIBGyEIBPAAIgUSDEAFGcRIICMIQAkYAAAAAAAAAAAAAAAA="),
        (0x001BB11C, 0x001BB158, "SAEZjgoAIBMAAAAAAACZRC3IAAEJABgkAAAhx0IIAEYAACHn//8YJ/v/AB8EADknhvkECAAAAAAAAAAA"),
        (0x001F3A54, 0x001F3A90, "mJmExwIhAkb8AgTmqAIIlgMAABUAAAAAMBIICAAAAABMPwE8zcwhNAAggUQCIQJGaAEE5jbDBAgAAAAA"),
        (0x001FFBD4, 0x001FFC10, "yEUBPAAggUQCIQNG9AIE5pCZhMcCIQNG+AIE5iBBATwAIIFEAiECRgAhBUYkIQBGACAIRJXOBwiqAgim"),
        (0x00204894, 0x002048E0, "YAEIhgAgiEQgIYBGAiECRgAhBUYkIQBGACAIRAIACSkCAAokC0BJAWABCKYtEAACEAC/3wAAsN8IAOADIAC9JwAAAAAAAAAAAAAAAA=="),
        (0x002049C4, 0x00204A00, "AD8BPAAogUQbwwE8ACCBRAIhAkboAgTmnJmExwIhA0bsAgTmYUUBPAAggUQCIQNG8AIE5vX+BwgAAAAA"),
        (0x00204C8C, 0x00204CB0, "5wIgoqgCOZZZVxgkAwA4EwAAAABJQQcIAAAAAGJBBwgAAAAA"),
        (0x002055FC, 0x00205648, "WgEIhgAgiEQgIYBGAiEDRgAhBUYkIQBGACAIRAF9CSkAfQokCkBJAVoBCKZkAQTGAiEDRmQBBOYlEggIAAAAAAAAAAAAAAAAAAAAAA=="),
        (0x00207C64, 0x00207CA0, "rAIIJrwCCSYAAAqNDABKjZQCRMUCIQJGlAJE5RwARMUCIQJGHABE5QQACCX2/wkVAAAAAH8VCAgAAAAA"),
        (0x00208338, 0x00208370, "nKSGr6gCOZZZVxgkAwA4EwAAAAD7QgcIAAAAADgAI46UAGaMEBAAAPQBQiQhEAIB4UQHCKQCIq4="),
        (0x00208420, 0x00208440, "V1lSTQIAAABzY2FsZQAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x002086A4, 0x002086D0, "qAI5lllXGCQCADgTAAAAAAqlgqcIAOADAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x0020C918, 0x0020C940, "qAI5lllXGCQFADgTAAAAAAAAgEQ2CABG8kUHCAAAAAD1RQcIAAAAAA=="),
        (0x0020CACC, 0x0020CAF8, "qAKZlFlXGCQDADgXAAAAAAgA4AMAAAAA+EsHCAAAAAAAAAAAAAAAAAAAAAA="),
        (0x0020CFB4, 0x0020CFE8, "nKSFr6gCOZZZVxgkAwA4EwAAAAAIQgcIAAAAAEACIo4QGAAAlgBjJCEQQwD3RQcIoAIirg=="),
        (0x0020D014, 0x0020D040, "qAI5lllXGCQGADgXAAAAAGgBIMagPwE8AAiBRAIAAUYCYwBGajgFCAAAAAA="),
        (0x002114D4, 0x00211520, "DwBAEKgCOZZZVxgkDAA4FwAAAABoASDGoD8BPAAIgUQCAAFGSAFA5BwAQcRCCABGHABB5EwBWaSqAjiGTgFYpAgA4AMyAAU8AAAAAA=="),
        (0x00227D94, 0x00227DC0, "WgEihgAAgkQgAIBGkJmBxwIAAUb4AiHGAwABRiQAAEYAAAJECADgAyoQggI="),
        (0x0022D3D4, 0x0022D408, "mKYEDAAAAAAtqEAAqAI5lllXGCQDADgTAAAAAINBBwgAAAAAjEgHDC0gIAKFQQcIAAAAAA==")
    };
}
