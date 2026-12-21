// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_flags.py from moreflags.py ("flags2")
// and moreflags1.py ("flags1") (BGDA_patches/more-flags-2/tools; this generator in
// BGDA_patches/more-flags-2-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaMoreFlagsPatch.cs
//
// MoreFlagsPatch: flags2, up to 45 story flags after the game's 115. The first two words of the game's four flag
//   functions (set and get by name, copy entry n for the save, clear all for a new game) jump to new code that goes on
//   from the game's table along links: its end mark's second word is made the first new table's address. Code A (FIND,
//   SET, GET) and code B (IDX, CLR) are the same for any names; the new tables and the names are made by
//   BgdaExecutable.MoreFlags.cs. Eight stretches of the feats patch's second pool, which version 26, the mini
//   beholders, Wisdom & Charisma and "who may use it" leave free.
// MoreFlags1Patch: flags1, up to 20 (one new table), which is read, taken out and brought up to flags2, not written.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class MoreFlagsPatch
{
    /// <summary>The version WorldExplorer writes, as moreflags.py names it.</summary>
    public const string Version = "flags2";

    /// <summary>How many new flags it holds, and the longest name (the save copies a name into 32 bytes).</summary>
    public const int MaxFlags = 45, NameMax = 31;

    /// <summary>The game's flag table: {name pointer, value} pairs, then {0, 0} at <see cref="TableEnd"/>.</summary>
    public const int Table = 0x002ACBB0, TableEnd = 0x002ACF48, TableCount = 115;

    /// <summary>The game's four flag functions: set by name, get by name, copy entry n (the save), clear all (a new game).</summary>
    public const int SetVa = 0x00189900, GetVa = 0x00189998, IndexVa = 0x00189A30, ClearVa = 0x00189A90;

    /// <summary>The four functions, whole (<see cref="FunctionsBase64"/> is the game's bytes of them).</summary>
    public const int FunctionsStart = 0x00189900, FunctionsEnd = 0x00189AD0;

    /// <summary>The game's strcmp and strcpy, which the new code calls (their first 32 bytes are checked).</summary>
    public const int StrcmpVa = 0x002266A0, StrcpyVa = 0x002267E4, CheckedBytes = 32;

    /// <summary>Code A (FIND, SET, GET) and code B (IDX, CLR): a whole stretch each, as written (the rest zero).</summary>
    public const int CodeA = 0x0020ECC4, CodeASize = 220, CodeB = 0x0020B4FC, CodeBSize = 160;

    /// <summary>The new code's entries: where the hooks jump.</summary>
    public const int NewSet = 0x0020ED28, NewGet = 0x0020ED54, NewIndex = 0x0020B4FC, NewClear = 0x0020B564;

    /// <summary>The game table's end mark's second word: 0 in the game, the first new table's address with the patch (a hook).</summary>
    public const int Link = 0x002ACF4C;

    /// <summary>
    /// Where the new tables and the names go, in this order (start, bytes): a table at the start of each until every flag has an
    /// entry ({name pointer, 0} each, then {0, the next table or 0}), the names byte by byte after the tables, first fit.
    /// </summary>
    public static readonly (int Start, int Size)[] DataStretches =
    {
        (0x00207CD0, 176), (0x002070A4, 180), (0x00211C24, 172), (0x001E1328, 168),
        (0x001EE678, 168), (0x001F3D24, 164)
    };

    /// <summary>
    /// Every stretch it may use (start, bytes, the feats pool's tripwire number): code A, code B, then
    /// <see cref="DataStretches"/>. Each holds the game's bytes or that tripwire (<see cref="TripwireBase"/> + number x <see cref="TripwireStep"/>
    /// and 0 in turn, ending with the 0) until the patch writes it.
    /// </summary>
    public static readonly (int Start, int Size, int Tripwire)[] Stretches =
    {
        (0x0020ECC4, 220, 90), (0x0020B4FC, 160, 88), (0x00207CD0, 176, 84), (0x002070A4, 180, 83),
        (0x00211C24, 172, 94), (0x001E1328, 168, 79), (0x001EE678, 168, 80), (0x001F3D24, 164, 81)
    };

    /// <summary>A tripwire word: 'j 0x0A000000 + number x 0x1000'.</summary>
    public const uint TripwireBase = 0x0A800000, TripwireStep = 0x400;

    /// <summary>The hooks: the address, the game's word, the patch's (a jump to the new code and a nop; the link).</summary>
    public static readonly (int Va, uint Game, uint Patched)[] Hooks =
    {
        (0x00189900, 0x27BDFF80, 0x08083B4A), (0x00189904, 0xFFB60060, 0x00000000), (0x00189998, 0x27BDFF90, 0x08083B55),
        (0x0018999C, 0xFFB50050, 0x00000000), (0x00189A30, 0x27BDFFD0, 0x08082D3F), (0x00189A34, 0xFFB10010, 0x00000000),
        (0x00189A90, 0x3C07002B, 0x08082D59), (0x00189A94, 0x8CE2CBB0, 0x00000000), (0x002ACF4C, 0x00000000, 0x00207CD0)
    };

    /// <summary>Code A as written (220 bytes): base64. SHA-256 8e13b31fa0678ff67a762c7346c8c3ea91d1167a34ac675c59f6820994c66d80.</summary>
    public const string CodeABase64 =
        "0P+9JyAAv/8AALD/EACx/yGIgAArABA8sMsQJgAABI4IAIAQISggAqiZCAwAAAAABwBAECEQAAIIABAm9/8AEAAAAAAEABCO9P8A" +
        "FiEQAAAgAL/fAACw3xAAsd8IAOADMAC9J+D/vScQAL//AACw/zE7CAwhgKAAAgBAEBAAv98EAFCsAACw3wgA4AMgAL0n8P+9JwAA" +
        "v/8xOwgMAAAAAAIAQBAAAL/fBABCjAgA4AMQAL0nAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==";

    /// <summary>Code B as written (160 bytes): base64. SHA-256 87a505a29f2e76280397cf97dbebad8358603053814b6b050a1550f6b931d9cc.</summary>
    public const string CodeBBase64 =
        "4P+9JxAAv/8AALD/KwAQPLDLECYAAAKOBgBAEAAAAAAJAIAQ//+EJAgAECb5/wAQAAAAAAQAEI72/wAWIRAAAAUAABAAAKCgISCg" +
        "APmZCAwAAAWOBAACjhAAv98AALDfCADgAyAAvScrAAM8sMtjJAAAYowFAEAQAAAAAAQAYKwIAGMk+v8AEAAAAAAEAGOM9/9gFAAA" +
        "AAAIAOADAAAAAA==";

    /// <summary>The game's four flag functions (464 bytes): base64.</summary>
    public const string FunctionsBase64 =
        "gP+9J2AAtv9QALX/LbCgACAAsv8tqIAAcAC//y2QAABAALT/MACz/xAAsf8AALD/KwAUPAAAAACwy5MmwIgSACGAMwIAAASOCgCA" +
        "EHAAv9+omQgMLSigAvf/QBQBAFImAAACjgIAQBAhEHECBABWrHAAv99gALbfUAC130AAtN8wALPfIACy3xAAsd8AALDfCADgA4AA" +
        "vSeQ/70nUAC1/yAAsv8tqIAAYAC//y2QAABAALT/MACz/xAAsf8AALD/KwAUPAAAAACwy5MmwIgSACGAMwIAAASOCwCAEC0QAACo" +
        "mQgMLSigAvf/QBQBAFImAAACjgMAQBQhGHECAgAAEC0QAAAEAGKMYAC/31AAtd9AALTfMACz3yAAst8QALHfAACw3wgA4ANwAL0n" +
        "AAAAAND/vScQALH/AACw/ysAETzAgAQAIAC//7DLIiYtIKAAIRACAgAARYwFAKBQAACAoPmZCAwAAAAAAgAAELDLIyawyyMmIAC/" +
        "3yEYcAAQALHfBABijAAAsN8IAOADMAC9JysABzywy+KMDABAEC0wAAAtKAAAsMvjJAEAxiQhIGUAwBAGAC0oQAAEAICsIRijAAAA" +
        "Yoz4/0AUsMvjJAgA4AM=";

    /// <summary>The game's flag table with its end mark (928 bytes): base64.</summary>
    public const string TableBase64 =
        "qAYxAAAAAAC4BjEAAAAAANAGMQAAAAAA4AYxAAAAAADwBjEAAAAAAAgHMQAAAAAAIAcxAAAAAAAwBzEAAAAAAEgHMQAAAAAAYAcx" +
        "AAAAAABwBzEAAAAAAIgHMQAAAAAAmAcxAAAAAACoBzEAAAAAAMAHMQAAAAAA2AcxAAAAAADoBzEAAAAAAPgHMQAAAAAACAgxAAAA" +
        "AAAYCDEAAAAAACgIMQAAAAAAOAgxAAAAAABICDEAAAAAAFgIMQAAAAAAcAgxAAAAAACACDEAAAAAAJgIMQAAAAAAsAgxAAAAAADI" +
        "CDEAAAAAANgIMQAAAAAA6AgxAAAAAAAACTEAAAAAABAJMQAAAAAAKAkxAAAAAABACTEAAAAAAFgJMQAAAAAAcAkxAAAAAACICTEA" +
        "AAAAAJgJMQAAAAAAqAkxAAAAAAC4CTEAAAAAAMgJMQAAAAAA2AkxAAAAAADoCTEAAAAAAAAKMQAAAAAAEAoxAAAAAAAoCjEAAAAA" +
        "ADgKMQAAAAAASAoxAAAAAABYCjEAAAAAAHAKMQAAAAAAkAoxAAAAAACoCjEAAAAAALgKMQAAAAAAyAoxAAAAAADgCjEAAAAAAPgK" +
        "MQAAAAAAEAsxAAAAAAAgCzEAAAAAADALMQAAAAAASAsxAAAAAABYCzEAAAAAAGgLMQAAAAAAeAsxAAAAAACICzEAAAAAAJgLMQAA" +
        "AAAAqAsxAAAAAADACzEAAAAAANALMQAAAAAA4AsxAAAAAADwCzEAAAAAAAgMMQAAAAAAGAwxAAAAAAAoDDEAAAAAADgMMQAAAAAA" +
        "IAsxAAAAAABIDDEAAAAAAFgMMQAAAAAAaAwxAAAAAACADDEAAAAAAJgMMQAAAAAAqAwxAAAAAAC4DDEAAAAAAMgMMQAAAAAA2Awx" +
        "AAAAAADoDDEAAAAAAPgMMQAAAAAACA0xAAAAAAAYDTEAAAAAADANMQAAAAAASA0xAAAAAABgDTEAAAAAAHANMQAAAAAAiA0xAAAA" +
        "AACYDTEAAAAAAKgNMQAAAAAAuA0xAAAAAADYDTEAAAAAAPANMQAAAAAAAA4xAAAAAAAYDjEAAAAAADAOMQAAAAAAQA4xAAAAAABY" +
        "DjEAAAAAAHAOMQAAAAAAiA4xAAAAAACgDjEAAAAAALAOMQAAAAAAwA4xAAAAAADQDjEAAAAAAOAOMQAAAAAA8A4xAAAAAAAIDzEA" +
        "AAAAABgPMQAAAAAAKA8xAAAAAAAAAAAAAAAAAA==";

    /// <summary>The game's strcmp and strcpy, their first 32 bytes each: base64.</summary>
    public const string StrcmpBase64 =
        "JUCFAAcAAjFJAEBUAACCgA8ACTEBAQc8AQHnNDg8BwA=";
    public const string StrcpyBase64 =
        "LTiAACVApwAHAAIxOABAFC0Y4AAPAAIxAQEJPAEBKTU=";

    /// <summary>The save's fixed part, the bytes before the flags with two heroes, and each flag's bytes in it.</summary>
    public const int SaveFixed = 0x88D0, SaveBeforeFlagsTwoHeroes = 0x720C, SaveFlagBytes = 0x24;
}

/// <summary>flags1, the first version: what is its own (the rest is <see cref="MoreFlagsPatch"/>'s).</summary>
internal static class MoreFlags1Patch
{
    /// <summary>The version, as moreflags1.py names it, and how many new flags it holds.</summary>
    public const string Version = "flags1";
    public const int MaxFlags = 20;

    /// <summary>The new table: {name pointer, 0} for each new flag, then {0, 0}; the rest of the stretch zero.</summary>
    public const int NewTable = 0x00207CD0, NewTableSize = 176;

    /// <summary>Where the names go, first fit, each 4-aligned with its terminating zero, in this order (start, bytes).</summary>
    public static readonly (int Start, int Size)[] NameStretches =
    {
        (0x001E1328, 168), (0x001EE678, 168), (0x001F3D24, 164), (0x002070A4, 180), (0x00211C24, 172)
    };

    /// <summary>The hooks: the address, the game's word, the patch's (a jump to the new code, then a nop).</summary>
    public static readonly (int Va, uint Game, uint Patched)[] Hooks =
    {
        (0x00189900, 0x27BDFF80, 0x08083B4C), (0x00189904, 0xFFB60060, 0x00000000), (0x00189998, 0x27BDFF90, 0x08083B57),
        (0x0018999C, 0xFFB50050, 0x00000000), (0x00189A30, 0x27BDFFD0, 0x08082D3F), (0x00189A34, 0xFFB10010, 0x00000000),
        (0x00189A90, 0x3C07002B, 0x08082D57), (0x00189A94, 0x8CE2CBB0, 0x00000000)
    };

    /// <summary>Code A as written (220 bytes): base64. SHA-256 cf269d26a29bfb572a12437525fe2741a7f64536fe302b93ffab16346512bb3e.</summary>
    public const string CodeABase64 =
        "0P+9JyAAv/8AALD/EACx/yGIgAArABA8sMsQJgAABI4HAIAUKwACPEjPQiQKAAIWIRAAACAAEDz4/wAQ0HwQJqiZCAwhKCACAwBA" +
        "ECEQAALy/wAQCAAQJiAAv98AALDfEACx3wgA4AMwAL0n4P+9JxAAv/8AALD/MTsIDCGAoAACAEAQEAC/3wQAUKwAALDfCADgAyAA" +
        "vSfw/70nAAC//zE7CAwAAAAAAgBAEAAAv98EAEKMCADgAxAAvScAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==";

    /// <summary>Code B as written (160 bytes): base64. SHA-256 b04e53f55ab4b148341a754f84163eb172646bf03cecfeb7989e6541bf0aab4c.</summary>
    public const string CodeBBase64 =
        "4P+9JxAAv/8AALD/wBgEAHMAgiwrABA8AwBAFLDLECYgABA8OHkQJiGAAwIhIKAAAAAFjgMAoBQAAAAAAwAAEAAAgKD5mQgMAAAA" +
        "AAQAAo4QAL/fAACw3wgA4AMgAL0nKwADPLDLYyQCAAgkAABijAQAQBAAAAAABABgrPv/ABAIAGMk//8IJSAAAzz3/wAV0HxjJAgA" +
        "4AMAAAAAAAAAAA==";
}
