// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_only.py from onlypatch.py (version 1)
// (BGDA_patches/sorceress-only-1/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaWhoMayUsePatch.cs
//
// WhoMayUsePatch: the item record's byte +0x1B (padding the game never reads) is a mask of the heroes who may use the
//   item (bit 0 the Archer, 1 the Sorceress, 2 the Fighter, 3 Drizzt; 0 anyone). The code, the four text keys and
//   the mark are the whole of the feats patch's pool stretch 0x0020D70C-0x0020D7E8, which version 26 leaves
//   free (and later versions must leave free).
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class WhoMayUsePatch
{
    /// <summary>The version WorldExplorer writes.</summary>
    public const int Version = 1;

    /// <summary>The item record's byte that holds the mask.</summary>
    public const int RecordOffset = 0x1B;

    /// <summary>Its stretch (a whole stretch of FeatPatch.Pool): the code, then the keys, then the mark.</summary>
    public const int Start = 0x0020D70C, End = 0x0020D7E8;

    /// <summary>Its code's two entries: the list's and the equip function's.</summary>
    public const int ListVa = 0x0020D70C, EquipVa = 0x0020D738;

    /// <summary>The text keys of the refusal (one per hero, by class), 8 bytes each from <see cref="KeysVa"/>.</summary>
    public const int KeysVa = 0x0020D7C0, KeySize = 8;

    public static readonly string[] Keys = { "NotFor0", "NotFor1", "NotFor2", "NotFor3" };

    /// <summary>The mark: "ONLY", then the version as a u32.</summary>
    public const int MarkVa = 0x0020D7E0, VersionAt = 4;

    public const string Mark = "ONLY";

    /// <summary>The stretch as the patch writes it (220 bytes): base64.</summary>
    public const string ImageBase64 =
        "AABojhsACJEGAAARBkAIAgEACDEDAAAVAAAAAD7ZBQgAAAAACADgAwEAAiRQAAOOGwCokAQAABEGQGgAAQAIMQMAABEAAAAACADg" +
        "AwAAAAAyAAQ8MQAFPNhKhCQS6gQMSKOlJIA/ATwAYIFELSBAANDJBwwtKAAAMQAEPFLsBAxQpIQkUAADjiEABDzAGAMAwNeEJCEg" +
        "gwCVsgUILYBAAAAAAAAAAAAAAAAAAAAAAAAAAAAATm90Rm9yMABOb3RGb3IxAE5vdEZvcjIATm90Rm9yMwBPTkxZAQAAAA==";

    /// <summary>Its hooks: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x0016C958, 0x8E030050, 0x0C0835CE, "lw v1, 0x50(s0): the equip function's class load (FUN_0016C908)"),
        (0x001764B4, 0x24020001, 0x0C0835C3, "addiu v0, zero, 1: the inventory and shop lists' Sorceress test (FUN_00175AD8)")
    };

    /// <summary>
    /// The game's words the patch relies on (the same in every build): the hooks' delay slots, the game's own Sorceress refusal
    /// (whose sound, effect and title the patch repeats), the box it jumps to and the list's red row.
    /// </summary>
    public static readonly (int Va, uint Word)[] Checks =
    {
        (0x0016C95C, 0x24040001), (0x0016C994, 0x3C040032), (0x0016C998, 0x3C050031),
        (0x0016C99C, 0x24844AD8), (0x0016C9A0, 0x0C04EA12), (0x0016C9A4, 0x24A5A348),
        (0x0016C9A8, 0x3C013F80), (0x0016C9AC, 0x44816000), (0x0016C9B0, 0x0040202D),
        (0x0016C9B4, 0x0C07C9D0), (0x0016C9B8, 0x0000282D), (0x0016C9BC, 0x3C040031),
        (0x0016C9C0, 0x0C04EC52), (0x0016C9C4, 0x2484A450), (0x0016C9C8, 0x3C040031),
        (0x0016C9CC, 0x0040802D), (0x0016C9D0, 0x10000020), (0x0016C9D4, 0x2484A460),
        (0x0016CA54, 0x0C04EC52), (0x0016CA58, 0x00000000), (0x0016CA5C, 0x0260202D),
        (0x0016CA60, 0x0200282D), (0x0016CA64, 0x0C05FDB2), (0x0016CA68, 0x0040302D),
        (0x0016CA6C, 0x1000012D), (0x0016CA70, 0xDFBF00A0), (0x001764B8, 0x8CB00050),
        (0x001764F8, 0x8EC40000), (0x001764FC, 0x3C092000), (0x00176500, 0x8FA50454),
        (0x00176504, 0x24080004), (0x00176508, 0x24860136), (0x0017650C, 0x8FA70458),
        (0x00176510, 0x2484000A), (0x00176514, 0x0C0505A8), (0x00176518, 0x35290080),
        (0x0017651C, 0x10000009)
    };

    /// <summary>The game's strings it uses: the sound bank, the "can't do" effect and the box's title key.</summary>
    public static readonly (int Va, string Text)[] Strings =
    {
        (0x00324AD8, "fx.lmp"),
        (0x0030A348, "game_butn_cantdo.anm"),
        (0x0030A450, "ElfNoBigTitle")
    };
}
