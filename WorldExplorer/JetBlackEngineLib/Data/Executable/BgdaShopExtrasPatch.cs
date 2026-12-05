// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_shops.py from shoppatch.py
// (BGDA_patches/more-shop-items-1/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaShopExtrasPatch.cs
//
// ShopExtrasPatch: more shop items, version 1. Extra items (item text) and random extra items for each shop's
// weapons, armour and other lists, up to the 64 a list holds, the same every visit or new each visit; and a buy guard (a
// full inventory tab says it can't be carried, instead of taking the gold and giving nothing). SX_FILL is called at
// 0x00171668 (the shop setup FUN_0016FF50, where every stock meets before the weapons are sorted) and SX_GUARD at
// 0x001766A8 (the buy's weight check). Code and header in pool 4 (BgdaPool4.cs): SX_FILL at 0x0010C000,
// SX_GUARD at 0x00103110, the header at 0x0030D250; the item texts after them and, when they need more room, in
// further pool 4 stretches. shoppatch.py's docstring has the details.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class ShopExtrasPatch
{
    public const int Version = 1;
    public const string Mark = "SHPX";

    public const int CodeVa = 0x0010C000, CodeEnd = 0x0010C318, FillEnd = 0x0010C300;
    public const int GuardVa = 0x00103110, GuardEnd = 0x001031A0, GuardCodeEnd = 0x00103188;
    public const int HeaderVa = 0x0030D250, HeaderEnd = 0x0030D370, HeaderSize = 0x80;

    /// <summary>The header's fields: +0x08 new random items every visit (1) or the same (0); +0x09 the game's own
    /// (panel 0 had items added); +0x10 the random items, a byte for each stock (ShopStock's order) and list; +0x20 the
    /// address of each stock's and list's extra item texts (0: none); +0x50 which of pool 4's stretches the patch uses.</summary>
    public const int FreshAt = 0x8, AddedAt = 0x9, CountsAt = 0x10, RunsAt = 0x20, MaskAt = 0x50;

    /// <summary>The most a list holds, and the room a run's continuation takes (0xFF, up to three bytes to the word, the address).</summary>
    public const int ListCapacity = 64, GoOn = 8;

    /// <summary>Each shop's own items (weapons, armour, other), in ShopStock's order: Extreme, Bartley, Branoch, Sleyvas.</summary>
    public static readonly (int Weapons, int Armour, int Other)[] OwnItems =
    {
        (18, 17, 11), (17, 17, 5), (19, 22, 9), (20, 20, 9)
    };

    /// <summary>The hooks: where, the game's word, the patch's word, what it is.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x00171668, 0x8E840400, 0x0C043000, "lw a0, 0x400(s4): the shop setup's weapons count, before the sort"),
        (0x001766A8, 0xC4800124, 0x0C040C44, "lwc1 f0, 0x124(a0): the buy's weight check")
    };

    /// <summary>The game's words the code relies on.</summary>
    public static readonly (int Va, uint Word)[] Checks =
    {
        (0x0016C03C, 0x3C02002A),
        (0x0016C044, 0x24428980),
        (0x00171654, 0x24030001),
        (0x0017166C, 0x0064102A),
        (0x00171670, 0x50400024),
        (0x001766AC, 0xC4810128),
        (0x001766B0, 0x46150000),
        (0x001766B4, 0x46010036),
        (0x001766BC, 0x45000024),
        (0x00176728, 0x0C05B868),
        (0x00176738, 0x0C05B00C)
    };

    /// <summary>SX_FILL (768 bytes at CodeVa) and SX_GUARD (120 bytes at GuardVa).</summary>
    public const string FillCode = "oP+9JwAAsP8IALH/EACy/xgAs/8gALX/KAC2/zAAt/9AAL//MQATPI4AwBdQ0nMmCQBgogAAFyQhQHcCHAAJkSEgaQIrAAU8qJkIDJgfpSQGAEAQAQD3JgQA6Cr2/wAVAAAAAAQAABAAABckBAAIJAEA6FIDABckILGIjwMACSQDAAkRAAAVJJAA4BItqOACAQAWJAAAGCQCAAgkBADoFgMACCQDABYkBQAAEAEAGCQDAOgWAAAAAAYAFiQCABgkWAC4rwAAEiQIBAgkGEBIAiGAiAIDAAgkGECoAiFAEgEhyGgCgEAIACFAEwEgABGNGgAgEgAAAAAAACiSFwAAEQAECY7/AAokBQAKFQQAKCb8/wokJEAKAfX/ABAAABGNQAAqKQ0AQBEAKQkAAQApJQAECa4hKAUC0tIFDC0gIAIBAAgkCQBoogAAKJL+/wAVAQAxJub/ABAAAAAAAwAIJBhAqAIhQBIBIchoAhAAMZM2ACASAAAXJAIACSRAHwokAQBJUoA+CiRYAKmPGFBJAVAAqq8IAGmSBwAgFZykio9IAKqvDABqjiFQSAGcpIqvBAAAEAAAAADIpImPJlBJAZykiq8ABAmOQAAqKRsAQBEBAAgkBQAoEggACyQAWRcA//8sJhsAbAESWAAA0AcMJBhYbAH0AWslGFh2AVAArI8hKGwBACEJACEgBALo0AUMLTBAAgUAQBAABAmOAQApJQAECa4BAAgkCQBoogEA9yYqQPEC4/8AFQAAAAAIAGiSAgAAFUgAqY+cpImvAQBSJgMASCqc/wAVAAAAABsAABAAAAAACQBokhgAABFYDAgkGEDIAyNAiAItSIACAwANJAAECo0ABCqtAFEKACFQCgEtWAABLWAgAQgAahEAAAAAAABu3QgAb90AAI79CACP/RAAayX4/wAQEACMJQgECCX//60l7v+gFQgEKSUAALDfCACx3xAAst8YALPfIAC13ygAtt8wALffQAC/32AAvScABISOAQADJAgA4AMqEGQA";

    public const string GuardCode = "JAGAxAAAaI4ZAAmBAwAqLRcAQBGAUgkAwFgJACFQSwEhUIoAOAVLjUAAaykQAGAVCABu3kAADzwkeM8BCgDgETgBWCUABBknAAACjwMASBQIAAPfBgBuEAAAAAAQABgn+f8ZFwAAAAAAfwg8AACIRAgA4AMAAAAA";

    /// <summary>The header with nothing set (the mark, the version, the seed, the level names and their offsets).</summary>
    public const string HeaderTemplate = "U0hQWAEAAAAAAAAATQsfXgAAAAAAAAAAAAAAAFhgcHgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAHRhdmVybgAAbWluZWNhbXAAAAAAAAAAAHN3YW1wMQAAdGVtcGxlMQA=";
}
