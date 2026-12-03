// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_spiders.py from spiders.py (version 3), spiders_v2.py (version 2) and spiders_v1.py (version 1)
// (BGDA_patches/broodmother-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaSpiderPatch.cs
//
// SpiderPatch: Sword Spiders, Phase Spiders and Broodmothers (spiders.py version 3, Broodmother test 1's, played in
//   the game 3 December 2026: "the Broodmothers work flawlessly"). A SmallSpider or Spider with sword=1 is hasted
//   (2x: its speeds, its animations, half the pause after a bite), with 1.5x health and XP, dark red; with
//   phase=1 it blinks behind the hero it chases (the drow warrior's blink: 150-450 away, every 4-6 seconds at most),
//   violet; both together are allowed. A Spider (the giant) with brood=1 is a Broodmother: 2 small spiders at
//   each quarter of her health lost and 4 when she dies, in a ring round her (the game's sweep and floor
//   decide where; ALLOC and the game's SmallSpider constructor build them, as the game builds Wisps); 2x
//   health and XP (with a Sword Spider's too), drawn at 2.5 (a giant 2), sickly green; she doesn't blink.
//   Its code is in 23 of the third pool's stretches (Pool3), its data block ("SPDR", the version, the factors, "sword",
//   "phase", the countdown), the tint table and her data in three more; each stretch is written whole (code, then nops).
//   Versions 2 (test 2's: Sword and Phase Spiders) and 1 (test 1's: Sword Spiders only, a red added to the light) are
//   recognized and brought up to date.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class SpiderPatch
{
    /// <summary>The version WorldExplorer writes (3: Broodmother test 1's, Sword and Phase Spiders and Broodmothers).</summary>
    public const int Version = 3;

    /// <summary>The data block: "SPDR", the version at +4 (the earlier versions' in the same place).</summary>
    public const int DataVa = 0x00222FA8, VersionAt = 4;

    public const string Mark = "SPDR";

    /// <summary>The properties the patch reads (as the game reads one: the first "name=", atoi; above 0 is on).</summary>
    public const string SwordKey = "sword", PhaseKey = "phase", BroodKey = "brood";

    /// <summary>A Sword Spider: its haste (speeds and animations), and its health (1-32000) and XP factors.</summary>
    public const float Haste = 2.0f, HealthFactor = 1.5f, XpFactor = 1.5f;

    public const int HealthMax = 32000;

    /// <summary>A Phase Spider's blink: the distances it blinks from, how far above or below, and its countdown (frames).</summary>
    public const float BlinkNear = 1.5e+02f, BlinkFar = 4.5e+02f, BlinkLevel = 64.0f;

    public const int CountdownMin = 200, CountdownSpan = 101;

    /// <summary>
    /// A Broodmother: her health and XP factors (after a Sword Spider's), the scale she is drawn at (the giant's draw: 2),
    /// how many small spiders a wave brings (one at each of Quarters parts of her starting health lost) and how many when she
    /// dies, the places tried round her, and where: her radius + ChildRadius + Gap from her middle, the floor at most
    /// BroodDown below her feet (the game's sweep already stops at a rise of 12).
    /// </summary>
    public const float BroodHealthFactor = 2.0f, BroodXpFactor = 2.0f, BroodScale = 2.5f, GiantScale = 2.0f;

    public const int WaveSize = 2, LastBrood = 4, Quarters = 4, BroodPlaces = 8;

    public const float ChildRadius = 15.0f, Gap = 12.0f, BroodDown = 32.0f;

    /// <summary>The tints (the lights' red, green and blue multiplied), by the bits 1-7: Sword, Phase, both, Broodmother,
    /// Sword Broodmother (6 and 7, never used: a Broodmother doesn't blink).</summary>
    public static readonly (float R, float G, float B)[] Tints = { (0.85f, 0.25f, 0.25f), (0.7f, 0.5f, 1.0f), (0.595f, 0.125f, 0.25f), (0.6f, 0.95f, 0.4f), (0.51f, 0.2375f, 0.1f), (0.6f, 0.95f, 0.4f), (0.51f, 0.2375f, 0.1f) };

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
        (0x00314CD4, 0x001ABC08, 0x00129EB4, "the Spider vtable's draw"),
        (0x001ABC1C, 0x0C04FED8, 0x0C0820F0, "jal 0x0013FB60: the Spider draw's scale (2.0)"),
        (0x001AC5D0, 0x0060F809, 0x0C061BE4, "jalr v1: SetState 9's on-death call (vt+0x9C)")
    };

    /// <summary>Its stretches of the third pool (4, 5, 6, 7, 8, 9, 13, 19, 20, 21, 28, 29, 35, 40, 42, 46, 51, 61, 68, 74, 77, 78, 79, 81, 83, 85), each as the patch writes it whole (base64).</summary>
    public static readonly (int Start, int End, string Base64)[] Stretches =
    {
        (0x0010E188, 0x0010E200, "WgGIhBYAABlIAoqQMgBKLRMAQBGWAomUEQAgESNQKAEPAEAZgFAKABsASQESUAAAlAKLlMJgCwADAIwxK2iKAQcAoBEBAIwlwGAMAOf/azElWGwBlAKLpGX9BwgCAAUkCADgAwAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x00129EA8, 0x00129F40, "GwAZPAMAABBwxjknGwAZPAi8OSeUAoiUBwAIMQMAABWAUAgACAAgAwAAAADQ/70nIAC//xAAsf8AALD/LYCAAC2IIAPAWAgAIVBLASIACTwhSCoBHC8sxSAvLcUGIAQMJC8uxQn4IAItIAACGACg5y2IQADkHwQMAAAAAC0QIAIYAKDHIAC/3xAAsd8AALDfCADgAzAAvSc="),
        (0x0012ADA0, 0x0012AE38, "lgKIlAMAABH//wglCADgA5YCiKTIpImPcQGKgCZQKgEfAEoxGQBAFXIBipAXAEAVPAKKjBUAQBVaAYqEEwBAGUgCipAyAEotEABAEXQBi4T9/2slDQBgFaQBiowLAEARAAAAAAwASo0IAEARAAAAAAwAS40kAGsxIABrOQMAYBUAAAAA0LQICAAAAAAIAOADAAAAAAAAAAA="),
        (0x0012C9B8, 0x0012CA48, "AqgURhAAAcYAAAFGEACg5wKwFEYUAAHGAAABRhQAoOcYAAqOGACqr3BBATwAYIFE1KSEjwAeBQwQAKUnGAABxkBBATwAEIFEgAgCRjQQAEYJAAFFAAAAAABCATwAEIFEgQgCRjQAAkYDAAFFAAAAAD6XCAgYAKDnUJcICAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x0012E470, 0x0012E490, "lAIolgEACDEDAAARIgAJPLQvIcUCAAFGCADgA4gBIOY="),
        (0x0012E654, 0x0012E6C8, "FAAsxhQAAMYBYwBGEAAtxhAAAMZBawBGksMEDAAAAAA0AAKmOrUEDC0gAAItIAACensHDCEoAAAyAAQ8GEqEJDAABTwS6gQMKDSlJCEgQAAtKAACgD8BPABggUTQyQcMAAAAAPDqBAgAAAAAAAAAAAAAAAA="),
        (0x00131368, 0x00131400, "8P+9JwAAv/84AAiOMQAJPKhMKSUMAAkVAAAAAC0gAAIgAAU8EEylJNKyBAwtMAAAABACAAQAQBiUAgiWAQAIMQQACDWUAgimlAIIlgEACDEDAAARAAAAABPRBwwAAAAAlAIIlgQACDEDAAARAAAAAJAYCAwAAAAAAAC/3wgA4AMQAL0nAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x0013AACC, 0x0013AB20, "lAKIlAYACTEMACARAQAJMeD/vScAAL//CACk/xSMCAwQAKznAAC/3wgApN8QAKzHIAC9J5QCiJQBAAkxAwAgESIACjywL0DFAmMARpimBAgAAAAA"),
        (0x0013AB64, 0x0013ABE8, "kP+9JzAAv/84ALD/QACx/0gAsv9QALP/WAC051wAtedgALbnLYCAAC2IQAEtkAAACACgrzQAM4YAgHMmHAAUxhwAIMYApQBGoEEBPAAAgUQApQBGwTEICAAAAAAwAL/fOACw30AAsd9IALLfUACz31gAtMdcALXHYAC2xwgA4ANwAL0n"),
        (0x0013B5F8, 0x0013B62C, "8P+9JwAAv/8J+GAAAAAAAJQCKJYBAAgxBAAAEQAAv98iAAk8sC8hxQIAAUYIAOADEAC9Jw=="),
        (0x00178C1C, 0x00178CB8, "GwAZPAMAABDgxjknGwAZPNC5OSfg/70nEAC//wAAsP8J+CADLYCAAC0gAAIiAAU8wC+lJNKyBAwtMAAAABACACpAAgCUAgiuLSAAAiIABTzIL6Uk0rIEDC0wAAAAEAIAKkgCAEBICQCUAgiWJUAJAZQCCKbaxAQMAAAAAC0QAAIQAL/fAACw3wgA4AMgAL0nAAAAAAAAAAAAAAAA"),
        (0x00186F90, 0x00187010, "8P+9JwAAv/8J+GAAAAAAAJQCKJYEAAkxBwAgESAACTEFACAVIAAINZQCKKYtICACZf0HDAQABSQAAL/fCADgAxAAvScwAL/fOACw30AAsd9IALLfUACz31gAtN9gALTHZAC1x2gAtscIAOADcAC9JwAAAAAAAAAAAAAAAAAAAAA="),
        (0x001CF984, 0x001CFA00, "AqgURhAAIcYAAAFGEACg5wKwFEYUACHGAAABRhQAoOcYACqOGACqrxwADMbUpISPAB4FDBAApScYACHGQEEBPAAQgUSACAJGNBAARgkAAUUAAAAAAEIBPAAQgUSBCAJGNAACRgMAAUUAAAAAFZgICBgAoOfiMQgIAAAAAA=="),
        (0x001F444C, 0x001F44A0, "IgAJPLgvIcVaAQiGAACIRCAAgEYCAAFGJAAARgAACEQBAAopAQALJAtAagEAfQopAH0LJApAagFaAQimvC8hxWQBAMYCAAFGZAEA5ggA4AMAAAAA"),
        (0x001FF594, 0x001FF608, "kP+9JzAAv/84ALD/QACx/0gAsv9QALP/WAC0/2AAtOdkALXnaAC25y2AgAAtiKAALZAAAAgAoK+cpImPGQAMPA1mjDUYSCwBbjwMPF/zjDUhSCwBnKSJrwKcCQAcABTG2EEBPAAAgUQApQBGAkIICAAAAAA="),
        (0x00204C10, 0x00204C30, "YnJvb2QAAAAAAABAAAAAQAAAIEAABAIGAQUDBwAAAAA="),
        (0x00206240, 0x002062A0, "IAAJPBhMIcVaAQiGAACIRCAAgEYCAAFGJAAARgAACEQBAAopAQALJAtAagEAfQopAH0LJApAagFaAQimlgIIphxMIcVkAQDGAgABRmQBAOYIAOADAAAAAAAAAAAAAAAA"),
        (0x002083C0, 0x002083E0, "lAKIlAQACDECAAARIAAJPCBMLMXY/gQIAAAAAAAAAAA="),
        (0x0020C704, 0x0020C7A0, "AQBIJkJACAABAEkyAgAgFQAAAAAjQAgAQEMIACFAaAIgAKivzMMEDCEgAAFGBQBGpsMEDCAApI+GBQBGAqgURgAAoOcCsBRGBACg5xwADMbUpISPEAAlJi0woAMBAAckCCMFDCFAAACAPwE8AAiBRDQAAUYDAAFFAAAAAGE+BwgAAAAAAQBSJgUASC7c/wAVAAAAAPDqBAgAAAAA"),
        (0x00210808, 0x002108A0, "IAAJPCFIMgEkTCiRQEMIACFAaAL//wgxIACor8zDBAwhIAABRgUARqbDBAwgAKSPhgUARgKoFEYAAKDnArAURgQAoOdwQQE8AGCBRNSkhI8QAAUmLTCgAwEAByQIIwUMIUAAAIA/ATwACIFENAABRgMAAUUAAAAAbrIECAAAAABQlwgIAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x00222F28, 0x00222F80, "mplZPwAAgD4AAIA+MzMzPwAAAD8AAIA/7FEYPwAAAD4AAIA+mpkZPzMzcz/NzMw+XI8CPzMzcz7NzMw9mpkZPzMzcz/NzMw+XI8CPzMzcz7NzMw9AAAAAA=="),
        (0x00222FA8, 0x00222FD8, "U1BEUgMAAAAAAABAAAAAPwAAwD8AAMA/c3dvcmQAAABwaGFzZQAAAMgAZQAAAAAA"),
        (0x00223050, 0x00223070, "BAAKMQMAQBUAAAAAaKsECAAAAABiOAQIAAAAAAAAAAA="),
        (0x00225CF8, 0x00225D88, "BLsEDJgCBCQVAEAQLaBAAC0ggAIQAKUnIACmj7ixBgwtOAAAJAAIjpwABI0QAIUm//8GJKzHBwwtOAAA//8xJgcAIBIAAAAAAQBSJggASC4DAAARAAAAAAJCCAgAAAAA9RsGCAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x00226054, 0x002260C0, "nKSJjxkADDwNZow1GEgsAW48DDxf84w1IUgsAZykia8CTAkAIgALPNIvbJUbACwBEEgAANAvbJUhSCwBlgIJpi0gAAJ6ewcMISgAABAAqI8QAAiuFACojxQACK4YAKiPGAAIrpW5BAgAAAAA"),
        (0x0022D340, 0x0022D3C8, "GABAxRgAgcQBAAFGBQAARoBCATwACIFENAgARhgAAUUAAAAAEABCxRAAgcSBEAFGFABDxRQAgcTBGAFGghACRsIYA0aAEANGFkMBPAAIgURCCAFGNBABRgkAAUUAAAAA4UMBPAAIgURCCAFGNAgCRgMAAUUAAAAA2eoECAAAAAAIAOADAAAAAA==")
    };

    /// <summary>Version 2 (test 2's: Sword and Phase Spiders), which WorldExplorer recognizes and brings up to date: its hooks
    /// (the first eight of version 3's).</summary>
    public static readonly (int Va, uint Game, uint Patched)[] V2Hooks =
    {
        (0x00123080, 0x0C06B1B8, 0x0C05E307),
        (0x001230D8, 0x0C06AE74, 0x0C05E30A),
        (0x001ABCFC, 0x0C04A698, 0x0C04EAB3),
        (0x001AC3C4, 0x0060F809, 0x0C04ED7E),
        (0x001AC49C, 0x0060F809, 0x0C04ED7E),
        (0x001AC138, 0xE6200188, 0x0C04B91C),
        (0x00314C24, 0x001AC670, 0x00129EA8),
        (0x00314CD4, 0x001ABC08, 0x00129EB4)
    };

    /// <summary>Version 2's stretches (5, 6, 8, 9, 19, 20, 21, 22, 28, 35, 40, 68, 78, 83, 85), as it writes them whole.</summary>
    public static readonly (int Start, int End, string Base64)[] V2Stretches =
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
