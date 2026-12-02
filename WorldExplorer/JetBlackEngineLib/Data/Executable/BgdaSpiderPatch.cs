// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_spiders.py from spiders.py (version 2) and spiders_v1.py (version 1)
// (BGDA_patches/spiders-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaSpiderPatch.cs
//
// SpiderPatch: Sword Spiders and Phase Spiders (spiders.py version 2, test 2's, played in the game 2 December
//   2026). A SmallSpider or Spider with sword=1 is hasted (2x: its speeds, its animations, half the pause after a
//   bite), with 1.5x health and XP, dark red; with phase=1 it blinks behind the hero it chases (the drow warrior's blink:
//   150-450 away, every 4-6 seconds at most), violet; both together are allowed. Its code is in 13 of the third pool's
//   stretches (Pool3), its data block ("SPDR", the version, the factors, "sword", "phase", the countdown) and tint table in
//   two more; each stretch is written whole (code, then nops). Version 1 (test 1's: Sword Spiders only, a red added to the
//   light) is recognized and brought up to date.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class SpiderPatch
{
    /// <summary>The version WorldExplorer writes (2: test 2's, Sword and Phase Spiders).</summary>
    public const int Version = 2;

    /// <summary>The data block: "SPDR", the version at +4 (version 1's in the same place).</summary>
    public const int DataVa = 0x00222FA8, VersionAt = 4;

    public const string Mark = "SPDR";

    /// <summary>The properties the patch reads (as the game reads one: the first "name=", atoi; above 0 is on).</summary>
    public const string SwordKey = "sword", PhaseKey = "phase";

    /// <summary>A Sword Spider: its haste (speeds and animations), and its health (1-32000) and XP factors.</summary>
    public const float Haste = 2.0f, HealthFactor = 1.5f, XpFactor = 1.5f;

    public const int HealthMax = 32000;

    /// <summary>A Phase Spider's blink: the distances it blinks from, how far above or below, and its countdown (frames).</summary>
    public const float BlinkNear = 1.5e+02f, BlinkFar = 4.5e+02f, BlinkLevel = 64.0f;

    public const int CountdownMin = 200, CountdownSpan = 101;

    /// <summary>The tints (the lights' red, green and blue multiplied): Sword, Phase, both.</summary>
    public static readonly (float R, float G, float B)[] Tints = { (0.85f, 0.25f, 0.25f), (0.7f, 0.5f, 1.0f), (0.595f, 0.125f, 0.25f) };

    /// <summary>Its hooks: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x00123080, 0x0C06B1B8, 0x0C05E307, "jal 0x001AC6E0: the factory's SmallSpider"),
        (0x001230D8, 0x0C06AE74, 0x0C05E30A, "jal 0x001AB9D0: the factory's Spider"),
        (0x001ABCFC, 0x0C04A698, 0x0C04EAB3, "jal 0x00129A60: the spider AI's animation step"),
        (0x001AC3C4, 0x0060F809, 0x0C04ED7E, "jalr v1: SetState's walk speed (vt+0xAC)"),
        (0x001AC49C, 0x0060F809, 0x0C04ED7E, "jalr v1: SetState 3's run speed (vt+0xA4)"),
        (0x001AC138, 0xE6200188, 0x0C04B91C, "swc1 f0, 0x188(s1): the pause after a bite"),
        (0x00314C24, 0x001AC670, 0x00129EA8, "the SmallSpider vtable's draw"),
        (0x00314CD4, 0x001ABC08, 0x00129EB4, "the Spider vtable's draw")
    };

    /// <summary>Its stretches of the third pool (5, 6, 8, 9, 19, 20, 21, 22, 28, 35, 40, 68, 78, 83, 85), each as the patch writes it whole (base64).</summary>
    public static readonly (int Start, int End, string Base64)[] Stretches =
    {
        (0x00129EA8, 0x00129F40, "GwAZPAMAABBwxjknGwAZPAi8OSeUAoiUAwAIMQMAABWAUAgACAAgAwAAAADQ/70nIAC//xAAsf8AALD/LYCAAC2IIAPAWAgAIVBLARQACTwhSCoB2AEsxdwBLcUGIAQM4AEuxQn4IAItIAACGACg5y2IQADkHwQMAAAAAC0QIAIYAKDHIAC/3xAAsd8AALDfCADgAzAAvSc="),
        (0x0012ADA0, 0x0012AE38, "lgKIlAMAABH//wglCADgA5YCiKTIpImPcQGKgCZQKgEfAEoxGQBAFXIBipAXAEAVPAKKjBUAQBVaAYqEEwBAGUgCipAyAEotEABAEXQBi4T9/2slDQBgFaQBiowLAEARAAAAAAwASo0IAEARAAAAAAwAS40kAGsxIABrOQMAYBUAAAAA0LQICAAAAAAIAOADAAAAAAAAAAA="),
        (0x0012E470, 0x0012E490, "lAIolgEACDEDAAARIgAJPLQvIcUCAAFGCADgA4gBIOY="),
        (0x0012E654, 0x0012E6C8, "FAAsxhQAAMYBYwBGEAAtxhAAAMZBawBGksMEDAAAAAA0AAKmOrUEDC0gAAItIAACensHDCEoAAAyAAQ8GEqEJDAABTwS6gQMKDSlJCEgQAAtKAACgD8BPABggUTQyQcMAAAAAPDqBAgAAAAAAAAAAAAAAAA="),
        (0x0013AACC, 0x0013AB20, "lAKIlAIACTEMACARAQAJMeD/vScAAL//CACk/2irBAwQAKznAAC/3wgApN8QAKzHIAC9J5QCiJQBAAkxAwAgESIACjywL0DFAmMARpimBAgAAAAA"),
        (0x0013AB64, 0x0013ABE8, "kP+9JzAAv/84ALD/QACx/0gAsv9QALP/WAC051wAtedgALbnLYCAAC2IQAEtkAAACACgrzQAM4YAgHMmHAAUxhwAIMYApQBGoEEBPAAAgUQApQBGwTEICAAAAAAwAL/fOACw30AAsd9IALLfUACz31gAtMdcALXHYAC2xwgA4ANwAL0n"),
        (0x0013B5F8, 0x0013B62C, "8P+9JwAAv/8J+GAAAAAAAJQCKJYBAAgxBAAAEQAAv98iAAk8sC8hxQIAAUYIAOADEAC9Jw=="),
        (0x001401E4, 0x00140208, "mplZPwAAgD4AAIA+MzMzPwAAAD8AAIA/7FEYPwAAAD4AAIA+"),
        (0x00178C1C, 0x00178CB8, "GwAZPAMAABDgxjknGwAZPNC5OSfg/70nEAC//wAAsP8J+CADLYCAAC0gAAIiAAU8wC+lJNKyBAwtMAAAABACACpAAgCUAgiuLSAAAiIABTzIL6Uk0rIEDC0wAAAAEAIAKkgCAEBICQCUAgiWJUAJAZQCCKYBAAgxAwAAEQAAAAAT0QcMAAAAAC0QAAIQAL/fAACw3wgA4AMgAL0n"),
        (0x001CF984, 0x001CFA00, "AqgURhAAIcYAAAFGEACg5wKwFEYUACHGAAABRhQAoOcYACqOGACqrxwADMbUpISPAB4FDBAApScYACHGQEEBPAAQgUSACAJGNBAARgkAAUUAAAAAAEIBPAAQgUSBCAJGNAACRgMAAUUAAAAAFZgICBgAoOfiMQgIAAAAAA=="),
        (0x001F444C, 0x001F44A0, "IgAJPLgvIcVaAQiGAACIRCAAgEYCAAFGJAAARgAACEQBAAopAQALJAtAagEAfQopAH0LJApAagFaAQimvC8hxWQBAMYCAAFGZAEA5ggA4AMAAAAA"),
        (0x0020C704, 0x0020C7A0, "AQBIJkJACAABAEkyAgAgFQAAAAAjQAgAQEMIACFAaAIgAKivzMMEDCEgAAFGBQBGpsMEDCAApI+GBQBGAqgURgAAoOcCsBRGBACg5xwADMbUpISPEAAlJi0woAMBAAckCCMFDCFAAACAPwE8AAiBRDQAAUYDAAFFAAAAAGE+BwgAAAAAAQBSJgUASC7c/wAVAAAAAPDqBAgAAAAA"),
        (0x00222FA8, 0x00222FD8, "U1BEUgIAAAAAAABAAAAAPwAAwD8AAMA/c3dvcmQAAABwaGFzZQAAAMgAZQAAAAAA"),
        (0x00226054, 0x002260C0, "nKSJjxkADDwNZow1GEgsAW48DDxf84w1IUgsAZykia8CTAkAIgALPNIvbJUbACwBEEgAANAvbJUhSCwBlgIJpi0gAAJ6ewcMISgAABAAqI8QAAiuFACojxQACK4YAKiPGAAIrpW5BAgAAAAA"),
        (0x0022D340, 0x0022D3C8, "GABAxRgAgcQBAAFGBQAARoBCATwACIFENAgARhgAAUUAAAAAEABCxRAAgcSBEAFGFABDxRQAgcTBGAFGghACRsIYA0aAEANGFkMBPAAIgURCCAFGNBABRgkAAUUAAAAA4UMBPAAIgURCCAFGNAgCRgMAAUUAAAAA2eoECAAAAAAIAOADAAAAAA==")
    };

    /// <summary>Version 1 (test 1's: Sword Spiders only), which WorldExplorer recognizes and brings up to date: its hooks.</summary>
    public static readonly (int Va, uint Game, uint Patched)[] V1Hooks =
    {
        (0x00123080, 0x0C06B1B8, 0x0C089815),
        (0x001230D8, 0x0C06AE74, 0x0C089818),
        (0x001ABCFC, 0x0C04A698, 0x0C0896D6),
        (0x001AC3C4, 0x0060F809, 0x0C04ED7E),
        (0x001AC49C, 0x0060F809, 0x0C04ED7E),
        (0x001AC138, 0xE6200188, 0x0C0896DE),
        (0x00314C24, 0x001AC670, 0x0013AB64),
        (0x00314CD4, 0x001ABC08, 0x0013AB70)
    };

    /// <summary>Version 1's stretches (19, 20, 21, 78, 80, 83), as it writes them whole.</summary>
    public static readonly (int Start, int End, string Base64)[] V1Stretches =
    {
        (0x0013AACC, 0x0013AB20, "IgAJPLgvIcVaAQiGAACIRCAAgEYCAAFGJAAARgAACEQBAAopAQALJAtAagEAfQopAH0LJApAagFaAQimvC8hxWQBAMYCAAFGZAEA5ggA4AMAAAAA"),
        (0x0013AB64, 0x0013ABE8, "GwAZPAMAABBwxjknGwAZPAi8OSeUAoiUAQAIMQMAABUAAAAACAAgAwAAAADQ/70nIAC//xAAsf8AALD/LYCAAC2IIAMiAAQ8RCAEDMAvhCQJ+CACLSAAAhgAoOctiEAA5B8EDAAAAAAtECACGACgxyAAv98QALHfAACw3wgA4AMwAL0n"),
        (0x0013B5F8, 0x0013B62C, "8P+9JwAAv/8J+GAAAAAAAJQCKJYBAAgxBAAAEQAAv98iAAk8sC8hxQIAAUYIAOADEAC9Jw=="),
        (0x00222FA8, 0x00222FD8, "U1BEUgEAAAAAAABAAAAAPwAAwD8AAMA/ZADE/8T/MgBzd29yZAAAAAAAAAAAAAAA"),
        (0x00225B58, 0x00225B98, "lAKIlAEACDEDAAARIgAJPLAvIMUCYwBGmKYECAAAAACUAiiWAQAIMQMAABEiAAk8tC8hxQIAAUYIAOADiAEg5g=="),
        (0x00226054, 0x002260C0, "GwAZPAMAABDgxjknGwAZPNC5OSfg/70nEAC//wAAsP8J+CADLYCAAC0gAAIiAAU8yC+lJNKyBAwtMAAAABACACpAAgADAAARlAIIrrPqBAwAAAAALRAAAhAAv98AALDfCADgAyAAvScAAAAA")
    };
}
