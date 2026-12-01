// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Cats.cs
//
// Friendly Cats: a Cat no longer stops the heroes talking, its color= property picks its coat, and a sitting cat (type=1) stays
// seated through cutscenes and conversations.
//
// The talk check FUN_001EF2A8 refuses ("Cannot talk when monsters are near", key CannotTalk) when any object
// within 180 units of the person spoken to has flag 0x10 in its flags word (+0xC) and none of 0x4, 0x20 and
// 0x40000. The base creature constructor FUN_0010D2F0 sets 0x10 on every creature; the friendly classes add
// 0x40000 (TownMale1, TownFemale1, TownFemale2, TownDwarf; NPC 0x40044, GhostMale 0x40005, DeadDwarf 0x40004),
// and nothing else tests that bit. The Cat (constructor FUN_00198AC0, no level of the game has one) never set
// it, so a cat counted as a monster. Its coat (+0x290, texture resource 2 + coat: cata.tex to cati.tex) was
// always random.
//
// The patch rewrites the end of the constructor in place, 0x00198BC0-0x00198C97 (54 words; room from a dead
// divide-by-zero check, a seed store the next one overwrites, two sw zero made one sd zero, and gp-relative
// string addresses). It:
//   • sets 0x40000 in the flags word, as the friendly classes do;
//   • reads color= with the game's integer-property reader FUN_0012CB48 ("color" is at 0x00325418): 1 to 9 is
//     the coat cata to cati; without it, or 0 or out of range, the coat stays random;
//   • does all the rest as before: type= (0x003253E0; non-zero: the cat starts sitting, state 0xB, and never
//     gets up, playing cat_sitidleb or cat_sitidlec every 200-600 frames; zero: it wanders), the random coat
//     and speed scale, the start state and animation.
// The words before it (the constructor from 0x00198AC0, which leaves the registers the patch uses) and the two
// property names are checked against the game's. The feats pool's stretches end at 0x00198ABF and start again
// at 0x00199A60, so no other patch writes here.
//
// Tested in PCSX2 (Pete's build, 30 Nov 2026): with these words in memory and the Tavern reloaded, its cat with
// color=3 and type=1 came out with coat 2 (catc), state 0xB, flags 0x00040010, and Pete talked to the Tavern's
// people with it close by.
//
// Sitting cats (1 Dec 2026). A cutscene start (FUN_00158848) and a conversation start (FUN_001880A0) run FUN_0011D9A0
// on every creature not in the scene, which calls its SetState(0), "stand". A sitting type=1 cat stood up, walked off
// and sat again only by chance. Worse, a stock bug could freeze any cat: FUN_00199BA8 runs every frame a cat isn't
// moving and sets animation layers 2 and 3 fading out (rate -0.04), meant for the walk's turn layers but done whatever
// they hold. A pose pushed into layer 2 (a stand order during a sitting idle) never blended in, the layers never
// collapsed back to one, and the think starts a walk only with one layer: the cat froze, twitching. Three more changes:
//   • the Cat's SetState (FUN_001990B0): its walk and gallop handlers were the same code but for the speed (20.0,
//     40.0), so they are one, the speed taken from the state (sll at,s1,22; lui t0,0x4160; addu). That frees 14 words
//     at 0x00199200 for: states 0, 1 and 3 with type= not 0 go to the sit handler (state 0xB); and a fade check;
//   • the SetState jump table at 0x00311F00: entries 0, 1 and 3 go to the type checks;
//   • the think (0x00198D24) calls the fade check, which fades layers 2 and 3 only when layer 2 is the walk blend
//     (layer flag 0x200).
// None of these is in the feats pool. Tested in PCSX2 (Pete's game, 1 Dec 2026): a stand order sent to a frozen type=1
// cat sat it down, and one sent during a sitting idle blended in and collapsed the layers to one.
// BGDA_patches/cat-friendly-2 (catpatch.py) writes the same bytes; executables with the first version
// (cat-friendly-1: the constructor only) are updated.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has Friendly Cats.</summary>
public enum FriendlyCatsState
{
    /// <summary>The game's Cat: it stops the heroes talking to people near it, and its coat is random.</summary>
    Off,

    /// <summary>Friendly Cats is in: cats don't stop talking, and color=1 to 9 picks a cat's coat.</summary>
    On,

    /// <summary>The code there isn't the game's: WorldExplorer leaves it alone.</summary>
    Unknown,

    /// <summary>
    /// The first Friendly Cats (cat-friendly-1, before 1 Dec 2026): cats don't stop talking and color= picks a coat, but a cutscene
    /// or a conversation stands a sitting cat up, and can leave a cat frozen. Putting Friendly Cats in updates it.
    /// </summary>
    FirstVersion
}

/// <summary>What the game makes of a Cat's properties with an executable (<see cref="BgdaExecutable.CheckCat"/>).</summary>
/// <param name="Coat">The coat, 0-8 (cata to cati), or null when it is random.</param>
/// <param name="Sits">True when the cat sits (type= not 0); false when it wanders.</param>
/// <param name="Note">What the game makes of the cat, in a sentence or two.</param>
/// <param name="Problems">What would make the cat other than its properties say, worst first; empty when nothing does.</param>
public sealed record CatCheck(int? Coat, bool Sits, string Note, IReadOnlyList<string> Problems);

public partial class BgdaExecutable
{
    /// <summary>Where Friendly Cats goes: the end of the Cat constructor FUN_00198AC0.</summary>
    public const int FriendlyCatsVa = 0x00198BC0;

    /// <summary>The bytes Friendly Cats rewrites (54 instructions, up to the Cat's think function at 0x00198C98).</summary>
    public const int FriendlyCatsLength = 0xD8;

    private const int CatConstructorVa = 0x00198AC0;

    /// <summary>The Cat's SetState FUN_001990B0: its walk and gallop handlers, which Friendly Cats merges to make room.</summary>
    private const int CatSetStateHandlersVa = 0x00199200;

    /// <summary>The Cat's SetState jump table, entries 0 (stand) to 3 (gallop).</summary>
    private const int CatSetStateTableVa = 0x00311F00;

    /// <summary>The Cat's think FUN_00198C98: its call of FUN_00199BA8, the layer fade.</summary>
    private const int CatThinkFadeCallVa = 0x00198D24;
    private const int CatColorNameVa = 0x00325418, CatTypeNameVa = 0x003253E0;

    /// <summary>The constructor before the part the patch rewrites, as in the game: it leaves the registers the patch uses.</summary>
    private static readonly uint[] CatConstructorStart =
    {
        0x27BDFFA0, 0x00E0482D, 0xFFB00020, 0x00063400, 0x0080802D, 0xFFB10030, 0xE7B40050, 0x3C07002B, 0xFFBF0040,
        0x24E7D100, 0x68A20007, 0x6CA20000, 0x8CA30008, 0xB3A20007, 0xB7A20000, 0x00063403, 0xAFA30008, 0x26110040,
        0x0200202D, 0x27A50010, 0x6BAA0007, 0x6FAA0000, 0x8FAB0008, 0xB3AA0017, 0xB7AA0010, 0xAFAB0018, 0x0C0434BC,
        0x240803E8, 0x3C013F00, 0x4481A000, 0x3C0140A0, 0x44816000, 0x3C020031, 0x8F83A4C8, 0x24422060, 0x3C0141A0,
        0x44810800, 0x46006346, 0x3C014120, 0x44810000, 0x46006386, 0xE6140154, 0x460063C6, 0xAE000188, 0x46006406,
        0xA600015C, 0x0200202D, 0xAE000178, 0xAE020038, 0xE6010150, 0xE600001C, 0x0C0435F0, 0xAE030180, 0x8F83A49C,
        0x3C070019, 0x34E7660D, 0x3C083C6E, 0x00671818, 0x3508F35F, 0x24090009, 0x3C013780, 0x44810800, 0x3C013FC0,
        0x44811000
    };

    /// <summary>The game's words at <see cref="FriendlyCatsVa"/>.</summary>
    private static readonly uint[] CatGameEnd =
    {
        0x3C050032, 0x24A553E0, 0x0200202D, 0x00681821, 0x0000302D, 0x00675018, 0x00031402, 0x0049001B, 0xAF83A49C,
        0x51200001, 0x000001CD, 0xAE000298, 0x01483821, 0xAE00029C, 0x00071402, 0x44820000, 0x46800020, 0x46010002,
        0x46140002, 0x46020000, 0xE6000168, 0x00005010, 0xAE0A0290, 0x0C04B2D2, 0xAF87A49C, 0xAE020294, 0x0C04E3FC,
        0x0220202D, 0x8E020294, 0x54400009, 0x8E030024, 0x8E020024, 0x0220202D, 0xA6000174, 0x24060001, 0x0C04E3B4,
        0x8C450074, 0x10000007, 0x00000000, 0x2402000B, 0xA6020174, 0x0220202D, 0x8C650084, 0x0C04E3B4, 0x24060001,
        0x0C0425CA, 0x0200202D, 0x0200102D, 0xDFBF0040, 0xDFB10030, 0xDFB00020, 0xC7B40050, 0x03E00008, 0x27BD0060
    };

    /// <summary>
    /// Friendly Cats' words at <see cref="FriendlyCatsVa"/>:
    /// <code>
    /// addu v1,v1,t0; mult t2,v1,a3; srl v0,v1,16; divu v0,t1         rand % 9 (as the game)
    /// addu a3,t2,t0; sd zero,0x298(s0); srl v0,a3,16; ... swc1 f0,0x168(s0)   speed scale (as the game)
    /// sw a3,seed; mfhi t2; sw t2,0x290(s0)                           the random coat
    /// a1 = "color"; a2 = 0; jal FUN_0012CB48 (a0 = s0); v0 -= 1; if (v0 &lt; 9u) sw v0,0x290(s0)
    /// a1 = "type";  a2 = 0; jal FUN_0012CB48 (a0 = s0); sw v0,0x294(s0)
    /// lhu v0,0xE(s0); ori v0,v0,4; sh v0,0xE(s0)                     flags |= 0x40000
    /// jal FUN_00138FF0 (s1); type 0: state 0, cat_idlea; else state 0xB, cat_sitidlea; jal FUN_00138ED0
    /// jal FUN_00109728 (s0); return s0                               (as the game)
    /// </code>
    /// </summary>
    private static readonly uint[] CatFriendlyEnd =
    {
        0x00681821, 0x00675018, 0x00031402, 0x0049001B, 0x01483821, 0xFE000298, 0x00071402, 0x44820000, 0x46800020,
        0x46010002, 0x46140002, 0x46020000, 0xE6000168, 0xAF87A49C, 0x00005010, 0xAE0A0290, 0x2785B4A8, 0x24060000,
        0x0C04B2D2, 0x0200202D, 0x2442FFFF, 0x2C430009, 0x54600001, 0xAE020290, 0x2785B470, 0x24060000, 0x0C04B2D2,
        0x0200202D, 0xAE020294, 0x9602000E, 0x34420004, 0xA602000E, 0x0C04E3FC, 0x0220202D, 0x8E020294, 0x8E030024,
        0x0220202D, 0x24060001, 0x10400003, 0x8C650074, 0x8C650084, 0x2402000B, 0x0C04E3B4, 0xA6020174, 0x0C0425CA,
        0x0200202D, 0x0200102D, 0xDFBF0040, 0xDFB10030, 0xDFB00020, 0xC7B40050, 0x03E00008, 0x27BD0060, 0x00000000
    };

    /// <summary>The game's words at <see cref="CatSetStateHandlersVa"/>: the walk handler, then the gallop handler.</summary>
    private static readonly uint[] CatSetStateGame =
    {
        0x0C04A5F2, 0x0200202D, 0x0200202D, 0x0C04648E, 0x2405012C, 0x8F84A49C, 0x3C020019, 0x3442660D, 0x3C033C6E,
        0x00822018, 0x3463F35F, 0x44801000, 0x3C0141A0, 0x44810800, 0x10000010, 0x240500FA, 0x0C04A5F2, 0x0200202D,
        0x0200202D, 0x0C04648E, 0x2405012C, 0x8F84A49C, 0x3C020019, 0x3442660D, 0x3C033C6E, 0x00822018, 0x3463F35F,
        0x240500FA, 0x44801000, 0x3C014220, 0x44810800
    };

    /// <summary>
    /// Friendly Cats' words at <see cref="CatSetStateHandlersVa"/>:
    /// <code>
    /// 0x00199200  lw v0,0x294(s0); bnel v0,zero,0x00199170; li s1,0xB    stand (0): type not 0 -> the sit handler
    ///             b 0x001990F0; lw v0,-0x5B64(gp)                         else the game's stand handler
    /// 0x00199214  lhu v0,0xA4(a0); andi v0,v0,0x200                       the fade check: layer 2's flags
    ///             bnel v0,zero,0x00199BAC; lwc1 f0,-0x7158(gp); jr ra; nop    the walk blend: fade layers 2 and 3
    /// 0x0019922C  lw v0,0x294(s0); bnel v0,zero,0x00199170; li s1,0xB    walk (1), gallop (3): type not 0 -> sit
    /// 0x00199238  the walk and gallop handler, as the game's but with the speed from the state:
    ///             sll at,s1,22; lui t0,0x4160; addu at,at,t0; mtc1 at,f1     1: 20.0, 3: 40.0
    /// </code>
    /// </summary>
    private static readonly uint[] CatSetStateSitting =
    {
        0x8E020294, 0x5440FFDA, 0x2411000B, 0x1000FFB8, 0x8F82A49C, 0x948200A4, 0x30420200, 0x54400263, 0xC7808EA8,
        0x03E00008, 0x00000000, 0x8E020294, 0x5440FFCF, 0x2411000B, 0x0C04A5F2, 0x0200202D, 0x0200202D, 0x0C04648E,
        0x2405012C, 0x8F84A49C, 0x3C020019, 0x3442660D, 0x3C033C6E, 0x00822018, 0x3463F35F, 0x240500FA, 0x44801000,
        0x00110D80, 0x3C084160, 0x00280821, 0x44810800
    };

    /// <summary>The game's jump table entries 0-3 at <see cref="CatSetStateTableVa"/>: stand, walk, (2), gallop.</summary>
    private static readonly uint[] CatSetStateTableGame = { 0x001990EC, 0x00199200, 0x001992D4, 0x00199240 };

    /// <summary>Friendly Cats' entries: stand to the first type check, walk and gallop to the second; 2 as the game's.</summary>
    private static readonly uint[] CatSetStateTableSitting = { 0x00199200, 0x0019922C, 0x001992D4, 0x0019922C };

    /// <summary>The think's call: jal FUN_00199BA8 in the game, jal 0x00199214 (the fade check) with Friendly Cats.</summary>
    private static readonly uint[] CatThinkFadeCallGame = { 0x0C0666EA };

    private static readonly uint[] CatThinkFadeCallSitting = { 0x0C066485 };

    /// <summary>Everything Friendly Cats writes after the constructor: where, its name, the game's words and the patch's.</summary>
    private static readonly (int Va, string Name, uint[] Game, uint[] Patch)[] CatSittingParts =
    {
        (CatSetStateHandlersVa, "the Cat's SetState handlers", CatSetStateGame, CatSetStateSitting),
        (CatSetStateTableVa, "the Cat's SetState jump table", CatSetStateTableGame, CatSetStateTableSitting),
        (CatThinkFadeCallVa, "the Cat's think", CatThinkFadeCallGame, CatThinkFadeCallSitting),
    };

    /// <summary>The coats a cat can have: cata.tex to cati.tex in CAT.LMP.</summary>
    public const int CatCoats = 9;

    /// <summary>Whether this executable has Friendly Cats; <paramref name="detail"/> says what that means in a sentence.</summary>
    public FriendlyCatsState GetFriendlyCatsState(out string detail)
    {
        if (FileOffset(FriendlyCatsVa) + FriendlyCatsLength > _data.Length || FileOffset(CatColorNameVa) + 8 > _data.Length ||
            FileOffset(CatSetStateTableVa) + 4 * CatSetStateTableGame.Length > _data.Length)
        {
            detail = "The file is too short to be this build, so Friendly Cats can't go in.";
            return FriendlyCatsState.Unknown;
        }

        for (var i = 0; i < CatConstructorStart.Length; i++)
        {
            var va = CatConstructorVa + 4 * i;
            if (ReadU32(FileOffset(va)) != CatConstructorStart[i])
            {
                detail = $"The Cat constructor isn't the game's (0x{va:X8} has been changed by another patch?), so WorldExplorer " +
                         "leaves Friendly Cats alone.";
                return FriendlyCatsState.Unknown;
            }
        }

        if (ReadAscii(FileOffset(CatColorNameVa), 8) != LevelObjects.CatColorKey ||
            ReadAscii(FileOffset(CatTypeNameVa), 8) != LevelObjects.CatTypeKey)
        {
            detail = "The property names the Cat reads (\"color\" at 0x00325418, \"type\" at 0x003253E0) aren't the game's, so " +
                     "WorldExplorer leaves Friendly Cats alone.";
            return FriendlyCatsState.Unknown;
        }

        var gameEnd = WordsAre(FriendlyCatsVa, CatGameEnd);
        var friendlyEnd = !gameEnd && WordsAre(FriendlyCatsVa, CatFriendlyEnd);
        if (!gameEnd && !friendlyEnd)
        {
            detail = $"The Cat constructor has been changed at 0x{FriendlyCatsVa:X8}-0x{FriendlyCatsVa + FriendlyCatsLength - 1:X8} " +
                     "by something else, so WorldExplorer leaves Friendly Cats alone.";
            return FriendlyCatsState.Unknown;
        }

        var sittingGame = true;
        var sittingPatched = true;
        foreach (var (va, name, game, patch) in CatSittingParts)
        {
            var isGame = WordsAre(va, game);
            var isPatch = !isGame && WordsAre(va, patch);
            if (!isGame && !isPatch)
            {
                detail = $"{char.ToUpperInvariant(name[0])}{name[1..]} has been changed at 0x{va:X8}-0x{va + 4 * game.Length - 1:X8} " +
                         "by something else, so WorldExplorer leaves Friendly Cats alone.";
                return FriendlyCatsState.Unknown;
            }

            sittingGame &= isGame;
            sittingPatched &= isPatch;
        }

        if (gameEnd && sittingGame)
        {
            detail = "The game's Cat: a cat stops the heroes talking to people near it (\"Cannot talk when monsters are near\"), " +
                     "its coat is random, and a cutscene or a conversation makes a sitting cat stand up.";
            return FriendlyCatsState.Off;
        }

        if (friendlyEnd && sittingPatched)
        {
            detail = "Friendly Cats is in: cats don't stop the heroes talking, color=1 to 9 picks a cat's coat, and a sitting cat " +
                     "stays seated through cutscenes and conversations.";
            return FriendlyCatsState.On;
        }

        if (friendlyEnd && sittingGame)
        {
            detail = "The first version of Friendly Cats is in: cats don't stop the heroes talking and color=1 to 9 picks a cat's " +
                     "coat, but a cutscene or a conversation makes a sitting cat stand up and wander, and can leave a cat frozen.";
            return FriendlyCatsState.FirstVersion;
        }

        detail = "The Cat's code is part game's and part Friendly Cats', so WorldExplorer leaves Friendly Cats alone.";
        return FriendlyCatsState.Unknown;
    }

    public FriendlyCatsState GetFriendlyCatsState() => GetFriendlyCatsState(out _);

    /// <summary>True when Friendly Cats is in.</summary>
    public bool HasFriendlyCats => GetFriendlyCatsState() == FriendlyCatsState.On;

    /// <summary>
    /// Puts Friendly Cats in (the end of the Cat constructor, its SetState handlers and jump table, and its think's fade call become
    /// the patch's; the first version is updated) or takes it out (the game's words go back).
    /// Throws <see cref="InvalidOperationException"/> when the code there isn't the game's (<see cref="FriendlyCatsState.Unknown"/>).
    /// </summary>
    public void SetFriendlyCats(bool on)
    {
        if (GetFriendlyCatsState(out var detail) == FriendlyCatsState.Unknown) throw new InvalidOperationException(detail);
        WriteWords(FriendlyCatsVa, on ? CatFriendlyEnd : CatGameEnd);
        foreach (var (va, _, game, patch) in CatSittingParts) WriteWords(va, on ? patch : game);
    }

    private void WriteWords(int va, uint[] words)
    {
        for (var i = 0; i < words.Length; i++) WriteU32(FileOffset(va + 4 * i), words[i]);
    }

    /// <summary>What the game makes of a Cat with <paramref name="properties"/> with this executable.</summary>
    public CatCheck CheckCat(IReadOnlyList<string> properties)
    {
        var state = GetFriendlyCatsState(out var detail);
        var check = DescribeCatWith(properties, state == FriendlyCatsState.Unknown ? null : state);
        if (state != FriendlyCatsState.Unknown) return check;
        var problems = new List<string> { detail + " Unless that code makes cats friendly, this cat stops the heroes talking." };
        problems.AddRange(check.Problems);
        return check with { Problems = problems };
    }

    /// <summary>
    /// What the game makes of a Cat with <paramref name="properties"/>: with Friendly Cats in (<paramref name="friendly"/> true),
    /// out (false), or not known (null: no executable, or one WorldExplorer doesn't patch).
    /// </summary>
    public static CatCheck DescribeCat(IReadOnlyList<string> properties, bool? friendly) =>
        DescribeCatWith(properties, friendly switch
        {
            true => FriendlyCatsState.On,
            false => FriendlyCatsState.Off,
            null => (FriendlyCatsState?)null
        });

    /// <summary>What the game makes of a Cat with <paramref name="properties"/> with Friendly Cats <paramref name="state"/> (null: not known).</summary>
    private static CatCheck DescribeCatWith(IReadOnlyList<string> properties, FriendlyCatsState? state)
    {
        bool? friendly = state switch
        {
            FriendlyCatsState.On or FriendlyCatsState.FirstVersion => true,
            FriendlyCatsState.Off => false,
            _ => null
        };
        var problems = new List<string>(LevelObjects.CatUnread(properties));
        var type = LevelObjects.CatTypeValue(properties) ?? 0;
        var sits = type != 0;
        var color = LevelObjects.CatColorValue(properties);
        var coat = LevelObjects.CatCoat(color);

        var does = !sits
            ? "It wanders: it stands, walks, gallops and sits down by itself (type=1 would make it sit for good)."
            : state switch
            {
                FriendlyCatsState.On =>
                    $"It sits for good (type={type}), even through cutscenes and conversations, now and then playing another sitting idle.",
                null =>
                    $"It sits (type={type}), now and then playing another sitting idle; with Friendly Cats it stays seated even " +
                    "through cutscenes and conversations.",
                _ =>
                    $"It sits (type={type}), now and then playing another sitting idle, but a cutscene or a conversation makes it " +
                    "stand up and wander until it happens to sit again."
            };
        string coatText;
        if (friendly == false)
        {
            coatText = "Its coat is random: the game reads color= only with Friendly Cats.";
            if (color != null) problems.Add("Without Friendly Cats the game doesn't read color=, so this cat's coat is random.");
        }
        else if (coat is { } c)
        {
            coatText = $"Its coat is cat{(char)('a' + c)}.tex (color={c + 1}).";
        }
        else
        {
            coatText = "Its coat is random (color=1 to 9 picks cata to cati).";
        }

        var talk = friendly switch
        {
            true => "It doesn't stop the heroes talking to people near it.",
            false => "Without Friendly Cats it stops the heroes talking to people near it (\"Cannot talk when monsters are near\").",
            null => ""
        };
        if (friendly == false)
            problems.Insert(0, "The executable hasn't Friendly Cats: this cat stops the heroes talking to anyone within 180 " +
                               "units of it (X and Y, as the position boxes give them). Adding a cat, or applying changes to " +
                               "one, puts it in.");
        if (state == FriendlyCatsState.FirstVersion)
            problems.Insert(0, "The executable has the first version of Friendly Cats: a cutscene or a conversation makes a " +
                               "sitting cat stand up and wander, and can leave a cat frozen on the spot. Adding a cat, or " +
                               "applying changes to one, updates it.");

        var note = string.Join(" ", new[] { does, coatText, talk }).Trim();
        return new CatCheck(friendly == false ? null : coat, sits, note, problems);
    }
}
