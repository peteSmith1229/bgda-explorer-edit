// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_mini.py from minibeholder.py (version 2) and
// minibeholder_v1.py (version 1) (BGDA_patches/mini-beholders-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaMiniBeholderPatch.cs
//
// MiniBeholderPatch: a Beholder object with scale= (10-300, a percentage of Xantam's size, not 100) is a mini beholder,
//   an ordinary monster made from Xantam. The patch's code is in six of the feats patch's second-pool stretches that
//   version 26 leaves free (and later versions must leave free); its data block ("MINB", the version, a copy of
//   Xantam's vtable and "scale") is the whole of one of them.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class MiniBeholderPatch
{
    /// <summary>The version WorldExplorer writes (2: test 2's, a beholder's attacks spare the monsters).</summary>
    public const int Version = 2;

    /// <summary>The data block: "MINB", the version at +4, a copy of Xantam's vtable at +0x10, "scale" at +0xB0.</summary>
    public const int DataVa = 0x00221950, DataSize = 0xC0, VersionAt = 4,
        VTableAt = 0x10, ScaleKeyAt = 0xB0;

    public const string Mark = "MINB";

    /// <summary>Xantam's vtable (0xA0 bytes), copied into the data block as the mini's mark.</summary>
    public const int XantamVTableVa = 0x0031C4C8, VTableSize = 0xA0;

    /// <summary>The property the patch reads (as the game reads one: the first "scale=", atoi), and its limits.</summary>
    public const string ScaleKey = "scale";

    public const int ScaleMin = 10, ScaleMax = 300, XantamScale = 100;

    /// <summary>Xantam's draw scale, radius and health before the boss factor, and the health and bite limits.</summary>
    public const float XantamDrawScale = 1.5f, XantamRadius = 50f;

    public const int XantamHealth = 900, HealthMax = 32000, BiteMin = 2;

    /// <summary>Its six stretches (whole stretches of FeatPatch.Pool): 92, 93, 95, 96, 97 (the data block) and 98.</summary>
    public static readonly (int Start, int End)[] Stretches =
    {
        (0x002110D8, 0x002111C0),
        (0x002119F0, 0x00211AC0),
        (0x00218884, 0x00218970),
        (0x00218A54, 0x00218B48),
        (0x00221950, 0x00221A10),
        (0x00225E78, 0x00225F30)
    };

    /// <summary>Its hooks: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x001224FC, 0x0C07943A, 0x0C086295, "jal 0x001E50E8: the factory's Beholder"),
        (0x001E5544, 0x0C062666, 0x0C08979E, "jal 0x00189998: 'xantamBattleInit' (the boss bar)"),
        (0x001E7CD8, 0x0C07C00C, 0x0C0897A7, "jal 0x001F0030: SetState 9's music stop, then the quest calls"),
        (0x001E7EA0, 0x8602015A, 0x0C0897B2, "lh v0, 0x15A(s0): the stalks' health test"),
        (0x00190880, 0x08047E0E, 0x08084436, "j 0x0011F838: the Magic Missile's hit"),
        (0x001B0F18, 0x8CA2000C, 0x0C084449, "lw v0, 0xC(a1): the FireTrail's creature test before its burn"),
        (0x001E8264, 0x8D02000C, 0x0C08467C, "lw v0, 0xC(t0): the DodgeBall's creature test before its hit")
    };

    /// <summary>Its code, as runs of bytes (base64) in its stretches.</summary>
    public static readonly (int Va, string Base64)[] Code =
    {
        (0x002110D8, "EACgEAAAAAA4AKKMIgADPGAZYyQEAEMQMgADPMjEYyQIAEMUAAAAAAwAgowwAEIwEAADJAMAQxQAAAAACADgAy0QAAAOfgQIAAAAABMA4BAAAAAADADjjDgAYowiAAg8YBkIJQQASBAyAAg8yMQIJQoASBQAAAAADACijDAAQjAQAAgkBQBIFAAAAAAbAB88jA//NwgA4AMtEAAADACijAgA4AMQAEIw"),
        (0x002119F0, "PACDjBMAYBAAAAAADABjjBAAYBAAAAAAOABjjCIABjxgGcYkBABmEDIABjzIxMYkCABmFAAAAAAMAAKNMABCMBAABiQDAEYUAAAAAAgA4AMtEAAADAACjQgA4AMQAEIw"),
        (0x00218884, "ZAECxoIQAUZkAQLmWgEIhgAQiESgEIBGghABRqQQAEYAEAhEAQAJKQEACiQLQEkBAH0JKQB9CiQKQEkBWgEIpmABCIYAEIhEoBCARoIQAEakEABGABAIRAIACSkCAAokC0BJAWABCKY8AAiO/v8JPP//KTUkQAkBPAAIrggA4AMAAAAA"),
        (0x00218A54, "4P+9JxAAv/8AALD/OpQHDC2AgAAtIAACIgAFPAAapSTSsgQMLTAAAAAQAgAbAEAYZAAIJBkASBAKAEgoAwAAES0BSCgKAAIkAQAIJAIAABUAAAAALAECJAAAgkQgAIBGyEIBPAAIgUQDAAFGQgAARmgBAsaCEABGaAEC5hwAAsaCEABGHAAC5iFiCAwAAAAAIgAIPGAZCCU4AAiuLRAAAhAAv98AALDfCADgAyAAvSc="),
        (0x00225E78, "OABIjiIACTxgGSklAwAJFQAAAAAIAOADLRAAAGYmBggAAAAAOAAIjiIACTxgGSklBQAJFQAAAAAeAB88CH3/NwgA4AMAAAAADMAHCAAAAABaAQKGOAAIjiIACTxgGSklCwAJFQAAAAAAAIJEIACARmgBAcZCCAFGEEABPAAQgUQCAAJGAwABRiQAAEYAAAJECADgAyoQogI=")
    };

    /// <summary>Version 1 (test 1's: no friendly-fire hooks), which WorldExplorer recognizes and brings up to date.</summary>
    public static readonly (int Va, uint Game, uint Patched)[] V1Hooks =
    {
        (0x001224FC, 0x0C07943A, 0x0C086295),
        (0x001E5544, 0x0C062666, 0x0C08979E),
        (0x001E7CD8, 0x0C07C00C, 0x0C0897A7),
        (0x001E7EA0, 0x8602015A, 0x0C0897B2)
    };

    public static readonly (int Va, string Base64)[] V1Code =
    {
        (0x00218884, "ZAECxoIQAUZkAQLmWgEIhgAQiESgEIBGghABRqQQAEYAEAhEAQAJKQEACiQLQEkBAH0JKQB9CiQKQEkBWgEIpmABCIYAEIhEoBCARoIQAEakEABGABAIRAIACSkCAAokC0BJAWABCKY8AAiO/v8JPP//KTUkQAkBPAAIrggA4AMAAAAA"),
        (0x00218A54, "4P+9JxAAv/8AALD/OpQHDC2AgAAtIAACIgAFPAAapSTSsgQMLTAAAAAQAgAbAEAYZAAIJBkASBAKAEgoAwAAES0BSCgKAAIkAQAIJAIAABUAAAAALAECJAAAgkQgAIBGyEIBPAAIgUQDAAFGQgAARmgBAsaCEABGaAEC5hwAAsaCEABGHAAC5iFiCAwAAAAAIgAIPGAZCCU4AAiuLRAAAhAAv98AALDfCADgAyAAvSc="),
        (0x00225E78, "OABIjiIACTxgGSklAwAJFQAAAAAIAOADLRAAAGYmBggAAAAAOAAIjiIACTxgGSklBQAJFQAAAAAeAB88CH3/NwgA4AMAAAAADMAHCAAAAABaAQKGOAAIjiIACTxgGSklCwAJFQAAAAAAAIJEIACARmgBAcZCCAFGEEABPAAQgUQCAAJGAwABRiQAAEYAAAJECADgAyoQogI=")
    };

    /// <summary>A test build's tripwire in a free stretch: 'j 0x0A0nn000' (an unmapped page; nn the stretch), then a nop.</summary>
    public const uint TripwireBase = 0x0A800000, TripwireStep = 0x400;

    public const int TripwireCount = 99;
}
