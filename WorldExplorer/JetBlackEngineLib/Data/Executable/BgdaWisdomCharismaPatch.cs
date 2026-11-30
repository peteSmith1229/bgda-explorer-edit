// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_wich.py from wichpatch.py (version 1).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaWisdomCharismaPatch.cs
//
// WisdomCharismaPatch: of Wisdom and of Charisma, two item modifiers on property bits 61 and 62 (BgdaExecutable.WisdomCharisma.cs).
//   Its code is in four of the feats patch's pool stretches that version 26 leaves free (and later versions must leave free);
//   its data block ("WICH", the version, the item text words, the text keys and the value factors) is the start of one of them.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class WisdomCharismaPatch
{
    /// <summary>The version WorldExplorer writes.</summary>
    public const int Version = 1;

    public const string Mark = "WICH";

    /// <summary>The data block: the mark, the version at +4, "wisdom" at +8, "charisma" at +0x18, "it_wisdom" at +0x28,
    /// "it_charisma" at +0x38 and the two value factors (f32) at +0x48.</summary>
    public const int DataVa = 0x002097E8, DataSize = 0x50, VersionAt = 4, FactorsAt = 0x48;

    /// <summary>The value factor of a ring or amulet with either (of Intellect's).</summary>
    public const float Factor = 1.3f;

    public const string DataBase64 = "V0lDSAEAAAB3aXNkb20AAAAAAAAAAAAAY2hhcmlzbWEAAAAAAAAAAGl0X3dpc2RvbQAAAAAAAABpdF9jaGFyaXNtYQAAAAAAZmamP2Zmpj8=";

    /// <summary>Its four stretches (whole stretches of FeatPatch.Pool): the names, the parser and the value, the data, the stats and the power.</summary>
    public static readonly (int Start, int End)[] Stretches =
    {
        (0x001FF158, 0x001FF248),
        (0x00209038, 0x00209118),
        (0x002097E8, 0x002098B0),
        (0x0020A534, 0x0020A608)
    };

    /// <summary>Its hooks: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x0016746C, 0xDE020008, 0x0C08294D, "ld v0, 8(s0): the stats' item bits"),
        (0x00172398, 0x34028000, 0x0C07FC56, "ori v0, zero, 0x8000: language path 1's bit 37 test"),
        (0x00172BA0, 0x34028000, 0x0C07FC56, "ori v0, zero, 0x8000: language path 2's bit 37 test"),
        (0x00173350, 0x34028000, 0x0C07FC56, "ori v0, zero, 0x8000: language path 3's bit 37 test"),
        (0x00173B10, 0x34028000, 0x0C07FC56, "ori v0, zero, 0x8000: language path 4's bit 37 test"),
        (0x00173FD0, 0xC78D89C0, 0x0C08242A, "lwc1 f13, -0x7640(gp): a ring's or amulet's value"),
        (0x001740BC, 0xDC850008, 0x0808295C, "ld a1, 8(a0): the power's item bits"),
        (0x001741DC, 0x00C2302A, 0x08082968, "slt a2, a2, v0: the power's floor"),
        (0x001741E0, 0x0006100A, 0x00000000, "movz v0, zero, a2: the power's floor"),
        (0x00174F5C, 0x0C0899A8, 0x0C08240E, "jal 0x002266A0: the parser's 'healthregeneration'")
    };

    /// <summary>Its code, as runs of bytes (base64) in its stretches.</summary>
    public static readonly (int Va, string Base64)[] Code =
    {
        (0x001FF158, "8P+9JwAAv/8IACbefkcGAAEACDEDAAARIQAFPGz8BwwQmKUkCAAm3n5HBgACAAgxAwAAESEABTxs/AcMIJilJAgAJt4AgAI0uBUCAAAAv98IAOADEAC9J/D/vScAAL//CACl/14ABDxow4QkMgAFPHjYBAzQTKUkLSCAAgbGBQwIAKXfXgAEPGjDhCSQ2AQMLShAAAAAv98IAOADEAC9Jw=="),
        (0x00209038, "8P+9JwAAv/+omQgMAAAAABQAQBAtICACIQAFPKiZCAzwl6UkBABAFC0gIAIBAAMkCAAAEHwfAwAhAAU8qJkIDACYpSQHAEAUAAAAAAEAAyS8HwMACAAC3iUQQwAIAAL+AQACJAAAv98IAOADEAC9J8CJjcd+RwMAAQAJMQMAIBECAAgxIQAKPDCYVMUDAAARAAAAACEACjw0mFTFCADgAwAAAAA="),
        (0x0020A534, "CAAC3n5HAgABAAkxBAAgEQIACDGUACqOIVBDAZQAKq4EAAARAAAAAKAAKo4hUEMBoAAqrggA4AMkEEUACACF3A8AuDB+zwUAAQAjMwIAOTMtEAAACxADAyEYWAALEHkACACirzDQBQgAAAAACACjjyEQQwAqMMIAedAFCAoQBgA=")
    };

    /// <summary>The game's instructions the code relies on besides the hooks (the power's first may be Corrosive's jump instead).</summary>
    public static readonly (int Va, uint Word)[] Checks =
    {
        (0x00167464, 0x0040182D),
        (0x00167470, 0x00451024),
        (0x00167474, 0x50400005),
        (0x0017239C, 0x000215B8),
        (0x001723A0, 0x00C21024),
        (0x00172BA4, 0x000215B8),
        (0x00172BA8, 0x00C21024),
        (0x00173354, 0x000215B8),
        (0x00173358, 0x00C21024),
        (0x00173B14, 0x000215B8),
        (0x00173B18, 0x00C21024),
        (0x00173F34, 0xDE230008),
        (0x00173FCC, 0xC79489BC),
        (0x00173FD4, 0x0002103C),
        (0x00173FD8, 0x0002103F),
        (0x00174098, 0x27BDFFF0),
        (0x001740C0, 0x30A2000F),
        (0x001741E4, 0x03E00008),
        (0x001741E8, 0x27BD0010),
        (0x00174F60, 0x24A5BD70),
        (0x00174F64, 0x14400005),
        (0x00174F90, 0xDE020008)
    };

    /// <summary>The Corrosive patch's jump at the power's start (0x00174098), which the code's frame allows too.</summary>
    public const uint CorrosivePowerJump = 0x0803FDB0;

    /// <summary>The game's strings the code uses: " " (between words) and "healthregeneration" (the parser's compare).</summary>
    public static readonly (int Va, string Text)[] Strings =
    {
        (0x0030BD70, "healthregeneration"),
        (0x00324CD0, " ")
    };
}
