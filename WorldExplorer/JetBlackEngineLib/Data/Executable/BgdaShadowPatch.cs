// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_worldexplorer_shadows.py from shadows.py (version 1)
// (BGDA_patches/shadows-worldexplorer/tools).
// Drop into WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaShadowPatch.cs
//
// ShadowPatch: Shadows (shadows.py version 1, Shadows test 1's, played in the game 10 December 2026: "Shadows are
//   working perfectly"). A GhostMale with shadow= above 0 is a Shadow: the crypt ghost drawn dark and see-through, fighting.
//   It chases the heroes, drains health by touch (the game's blow, no swing: the ghost has no attack animation) and heals
//   by what it drains, blinks behind a hero as the Phase Spiders do, and fades away when it dies (the game's hit
//   processing, death script and XP). The game's GhostMale never gets its properties (its constructor looks for them at
//   +0x2C, where the factory doesn't put them); the patch puts them there to read shadow= and keeps them for a Shadow.
//   Its code (2,632 bytes), its vtable (the ghost's with three methods of its own) and its numbers are in 17 of
//   the fourth pool's stretches (Pool4), 3,220 bytes, each written whole (code or data, then nops). One hook, the factory's
//   GhostMale call.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

internal static class ShadowPatch
{
    /// <summary>The version WorldExplorer writes (1: Shadows test 1's).</summary>
    public const int Version = 1;

    /// <summary>The data block (in IceChunk's unused vtable): "SHDW", the version at +4, "shadow" at +8, then the numbers.</summary>
    public const int DataVa = 0x00311740, VersionAt = 4, KeyAt = 0x08;

    /// <summary>The Shadows' vtable (in ShatterSpell's unused vtable): the GhostMale's (0x00312710) with its think, draw and
    /// SetState.</summary>
    public const int VtableVa = 0x0031B410, GhostVtable = 0x00312710;

    public const string Mark = "SHDW";

    /// <summary>The class and the property the patch reads (as the game reads one: the first "shadow=", atoi; 0 without
    /// one).</summary>
    public const string ClassName = "GhostMale", Key = "shadow";

    /// <summary>The factors of the game's monster stats (FUN_0010D7C0) a Shadow gets: health, armour class, damage, to-hit,
    /// XP (a ghost has 1 for each; a skeleton 1, 1, 1.2, 1, 0.8).</summary>
    public const float Health = 1.25f, ArmourClass = 1.0f, Damage = 1.2f, ToHit = 1.0f, Xp = 1.5f;

    /// <summary>Its chase speed (a skeleton's 100), how far it sees a hero, its reach beyond the two radii, its touch's reach
    /// (the game's blow), its opacity (the ghost's 0.3).</summary>
    public const float Speed = 110.0f, Sight = 400.0f, Reach = 20.0f, TouchReach = 36.0f, Opacity = 0.55f;

    /// <summary>Its colour (the lights multiplied) and the glow it flashes as it heals.</summary>
    public static readonly float[] Dark = { 0.12f, 0.1f, 0.18f }, Glow = { 0.7f, 0.25f, 0.95f };

    /// <summary>In frames (50 a second): its touches (Min + 0 to Span - 1), its blinks' wait, its death's fade, the glow, the
    /// pause after a hit and when stuck, and how long after a blink it waits to touch.</summary>
    public const int TouchMin = 40, TouchSpan = 41, BlinkMin = 200, BlinkSpan = 101, Fade = 50, GlowFrames = 24,
        PauseHit = 12, PauseStuck = 50, AfterBlink = 30;

    /// <summary>How far from a hero (on the ground) it blinks from, and how far above or below him it may be.</summary>
    public const float BlinkNear = 150.0f, BlinkFar = 450.0f, BlinkLevel = 64.0f;

    /// <summary>Its hook: the address, the game's word, the patch's word and what the game's does.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x00122C08, 0x0C0670CE, 0x0C065A2D, "jal 0x0019C338: the factory's GhostMale")
    };

    /// <summary>Its stretches of the fourth pool (9, 10, 11, 13, 14, 16, 17, 20, 21, 22, 24, 25, 26, 27, 29, 31, 32), each as the patch writes it whole (base64).</summary>
    public static readonly (int Start, int End, string Base64)[] Stretches =
    {
        (0x0019683C, 0x00196A98, "dmEEDC0gAAINAEAUAAAAALBgBAwtIAACBwBAEC2IQABmbAUMpAEEJqQBBCYtKCACIGwFDC0wIAL7QwgIAAAAAKQBCI4MAAWNMQAJPGgXLMUtIAAC0KcEDP9/BiT2/0AQAAAAAC0gAAKKLwgMAwAFJPtDCAgAAAAA0P+9JyAAv/8AALD/CACl/xAApv8tgIAALAAHrjEABTxIF6Uk0rIEDC0wAAAAEAIAGACirwIAQBwAAAAALAAAri0gAAIIAKXfznAGDBAApt8YAKKPAwBAGAAAAACcJQgMAAAAAC0QAAIgAL/fAACw3wgA4AMwAL0noAIIjgEACCWgAgiuAQAJJBEACRUxAAk8LSAAAnp7BwwhKAAAMgAEPBhKhCQwAAU8EuoEDDA7pSQhIEAALSgAAoA/ATwAYIFE0MkHDAAAAAD7QwgIAAAAAJgXKZUDAAkVAAAAAMIlBAwtIAAC+0MICAAAAACEF2DFAgAVRngXbMUAYwBGiBdgxQIAFUZ8F23FQGsARowXYMUCABVGgBduxQYgBAyAcwBGqP4EDAajAEYkAAiODAAFjRQABo0tOAAA+DYEDC0gAALkHwQMAAAAADAAv98gALDfEAC0xxQAtcec/gQIQAC9JwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=="),
        (0x00197AFC, 0x00197BA8, "dmEEDC0gAAIGAEAUAAAAAC0gAAKKLwgMAAAFJPtDCAgAAAAA8mAGDC0gAAKkAQiO+v8AEQAAAAAMABGN9/8gEjEACTxsFyHFHAAAxgADAUYcACDGAGMARi0gAAItKCAC0KcEDKAPBiQMAEAUAAAAABwAAMYcACHGQAMBRgBwgESWQwE8AGCBRC0gAAJacAQMLSggAvtDCAgAAAAAp4EHCAAAAAAAAAAAAAAAAA=="),
        (0x001983C8, 0x00198468, "kgKIlAMAABH//wglCADgA5ICiKTIpImPcQGKgCZQKgEfAEoxGQBAFXIBipAXAEAVPAKKjBUAQBVaAYqEEwBAGUgCipAyAEotEABAEXQBi4T9/2slDQBgFaQBiowLAEARAAAAAAwASo0IAEARAAAAAAwAS40kAGsxIABrOQMAYBUAAAAAMUIICAAAAAAIAOADAAAAAAAAAAAAAAAAAAAAAA=="),
        (0x001E069C, 0x001E0728, "QAIIjpQCCY4qUAkBHQBAFQAAAACcpImPGQAMPA1mjDUYSCwBbjwMPF/zjDUhSCwBnKSJrwJMCQAxAAs8khdslRsALAEQSAAAkBdslSFILAEhSCgBlAIJrlwBMoZwF2zFpBdojV4BBYZgAQaGYgEHhsKmBAwtIAACXAEohqy5CAgjQBIB+0MICAAAAAA="),
        (0x001E0A2C, 0x001E0AAC, "AqgURhAAIcYAAAFGEACg5wKwFEYUACHGAAABRhQAoOcYACqOGACqrxwADMbUpISPAB4FDBAApScYACHGQEEBPAAQgUSACAJGNBAARgkAAUUAAAAAAEIBPAAQgUSBCAJGNAACRgMAAUUAAAAArxsICBgAoOcjOwgIAAAAAAAAAAA="),
        (0x001FFC34, 0x001FFCA0, "FAAsxhQAAMYBYwBGEAAtxhAAAMZBawBGksMEDAAAAAA0AAKmOrUEDC0gAAItIAACensHDCEoAAAyAAQ8GEqEJDAABTwS6gQMKDSlJCEgQAAtKAACgD8BPABggUTQyQcMAAAAAGpCCAgAAAAA"),
        (0x00206EBC, 0x00206F78, "nKSJjxkADDwNZow1GEgsAW48DDxf84w1IUgsAZykia8CTAkAMQALPJYXbJUbACwBEEgAAJQXbJUhSCwBkgIJpqAXbJVAAgiOIUAMAZQCCY4qUCgBC0gKAZQCCa4tIAACensHDCEoAAAQAKiPEAAIrhQAqI8UAAiuGACojxgACK4N/wcIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x002087E0, 0x002088A0, "DACIjAAECTwkQAkBAwAAEQAAAAAIAOADAAAAAMD/vScwAL//IACw/xAAtOcUALXnLYCAADEACzx0F3TFdAEIhgkACSQKAAkVmBdplaACCI4jUCgBFQBAGQAAikQgAIBGAAiJRGAIgEYDAAFGAqUARsikiI+cAgmOI0AJAZoXaZUrUAkBBwBAEQCogEQjUCgBAACKRCAAgEYACIlEYAiARkMFAUZoWgYIAAAAADAAv98gALDfEAC0xwgA4ANAAL0n"),
        (0x00209670, 0x00209720, "8P+9JwAAv/8yAAg8ELQIJTgACK4MAAiO+/8JPPr/KTUkQAkBDAAIrhAACCRYAQiiBAAIJFkBCKIxAAk8UBcsxVQXLcVYFy7FXBcvxWAXMMXwNQQMLSAAAloBCIaQAgimkgIAppQCAK6YAgCuoAIArsikiI8Y/AglnAIIrgAAv98IAOADEAC9JwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x0020BE28, 0x0020BF18, "4P+9JxAAv/8AALD/LYCAAAkACCQkAKgQAwAIJAwAqBAIAAgkFgCoEAUACCQXAKgQJAAIjhwABY1AAAQmAwAGJBTjBAxMj4zHHwAAEHQBAKYkAAiOJAAFjUAABCYDAAYkFOMEDFCPjMcxAAk8ZBcgxVABAOYDAAgkEwAAEHQBCKYxAAk8AwAAEJwXKpUxAAk8nhcqlUACCI4hQAoBmAIIrgkAABB0AQWmOAAIjpwAGY2YAAmFCfggAyEgCQKgAgCuCQAIJHQBCKYQAL/fAACw3wgA4AMgAL0nAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (0x0020EC08, 0x0020ECA4, "AQBIJkJACAABAEkyAgAgFQAAAAAjQAgAQEMIACFAaAIgAKivzMMEDCEgAAFGBQBGpsMEDCAApI+GBQBGAqgURgAAoOcCsBRGBACg5xwADMbUpISPEAAlJi0woAMBAAckCCMFDCFAAACAPwE8AAiBRDQAAUYDAAFFAAAAAIuCBwgAAAAAAQBSJgUASC7c/wAVAAAAAGpCCAgAAAAA"),
        (0x002108C4, 0x002109E0, "GABAxRgAgcQBAAFGBQAARoBCATwACIFENAgARhgAAUUAAAAAEABCxRAAgcSBEAFGFABDxRQAgcTBGAFGghACRsIYA0aAEANGFkMBPAAIgURCCAFGNBABRgkAAUUAAAAA4UMBPAAIgURCCAFGNAgCRgMAAUUAAAAAU0IICAAAAAAIAOADAAAAAJD/vScwAL//OACw/0AAsf9IALL/UACz/1gAtOdcALXnYAC25y2AgAAtiEABLZAAAAgAoK80ADOGAIBzJhwAFMYcACDGAKUARqBBATwAAIFEAKUARgI7CAgAAAAAMAC/3zgAsN9AALHfSACy31AAs99YALTHXAC1x2AAtscIAOADcAC9JwAAAAAAAAAAAAAAAAAAAAA="),
        (0x00210F1C, 0x00211004, "wP+9JzAAv/8gALD/GACx/xAAsv8tgIAAdAEIhgkACSQpAAkRXAEIhgQAABkEAgmO8v8KJCRIKgEEAgmuJAAIjgwABY0AZQQMLSAAAiQACI4MAAWN8mwEDC0gAAItIAACRKgEDFgCBSSAPwE8AGCBRJimBAwtIAACgD8BPABggURwdAQMLSAAAnQBCIYJAAkkDQAJEQMACSQHAAkRBQAJJAcACREIAAkkBQAJEQAAAAAPWgYIAAAAAL9eBggAAAAA4kYICAAAAABLWgYIAAAAADAAv98gALDfGACx3xAAst8IAOADQAC9Jw=="),
        (0x00211B88, 0x00211BB0, "QAIIjpgCCY4qUAkBBABAFQAAAAAtIAACii8IDAMABST7QwgIAAAAAA=="),
        (0x0022E6B0, 0x0022E720, "FgAAGVoBCYYUACAZkAIKhipYKgERAGARIUgoASpYSQELSEsBWgEJpsikiI+cAgiuMgAEPBhKhCQwAAU8EuoEDDA7pSQhIEAALSgAAoA/ATwAYIFE0MkHDAAAAAD7QwgIAAAAAAAAAAAAAAAAAAAAAA=="),
        (0x00311740, 0x003117C0, "U0hEVwEAAABzaGFkb3cAAAAAoD8AAIA/mpmZPwAAgD8AAMA/AADcQgAAyEMAAKBBAAAQQs3MDD+PwvU9zczMPexROD7hehQ/mpkZPrgeRT8oACkAyABlADIAGAAMADIAHgAAAAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
        (0x0031B410, 0x0031B4B0, "AAAAADjJGQAAAAAAiMkZAAAAAABAlRIAAAAAAFjkEgAAAAAAHA8hAAAAAADghyAAAAAAAGDVEQAAAAAAOJUSAAAAAACI1REAAAAAAKCXEgAAAAAAeJcSAAAAAABI2hEAAAAAANDjEgAAAAAA6JESAAAAAADA4xIAAAAAALjjEgAAAAAAsJESAAAAAADw3hAAAAAAACi+IAAAAAAAcOAQAA==")
    };
}
