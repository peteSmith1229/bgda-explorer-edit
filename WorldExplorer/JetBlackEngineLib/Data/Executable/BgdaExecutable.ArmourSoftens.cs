// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.ArmourSoftens.cs
//
// Armour softens blows (armourclass.py). In the game armour class does one thing: an attack's chance to hit is the attacker's to-hit
// divided by it (FUN_0011F838). Monsters' to-hit grows far past anything a hero can wear, so late in the game and on Extreme nearly every
// attack lands and armour is worth nothing. With this a hero also takes less from what does land:
//
//     a blunt, ranged or bladed blow costs  damage x H / (H + armour class),  rounded up, so at least 1 (H = 200 unless set otherwise)
//
// so each point of armour class is worth the same again on top of the last and none is ever wasted. Fire, cold, lightning, magic, poison
// and the rest are as they were, and so is the roll to hit.
//
// Every hit a hero takes goes through FUN_001663F8 (damage in a1, its kind in a3). Its first part, which blocks with a shield, is written
// shorter here (stores to the stack that nothing reads are left out), which frees the room for the cut: nothing else of the game's is
// used, so it goes with every other patch and takes no bytes of the pools. 0x001664C8-0x001664E0, which the feats patch checks, stay.
// Checked by running both versions of the whole function on 18,000 hits (test_ac.py): blocked and not, every kind, armour class 0 to 9,999.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether a hero's armour class takes something off the blows that land.</summary>
public enum ArmourSoftensState
{
    /// <summary>Not in: the game's own code.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it.</summary>
    On,

    /// <summary>Something else is where the patch goes: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

internal static class ArmourSoftensPatch
{
    /// <summary>The function's second instruction, and the part from its eleventh on that is written anew.</summary>
    public const int KindVa = 0x001663FC, Va = 0x00166424;

    public const uint KindGame = 0x24020007, KindPatched = 0x30E3000D;

    /// <summary>The word of <see cref="Patched"/> that holds H (addiu v0, zero, H).</summary>
    public const int HalfWord = 3;

    public const uint HalfInstruction = 0x24020000;

    public static readonly uint[] Game =
    {
        0x8E0303D8, 0x14620027, 0x00E0882D, 0x32220040, 0x54400025, 0x9602015C, 0x0C04C3CC, 0x86040034, 0x86040034, 0x0C04C3A6, 0x46000506,
        0xC6030010, 0xC6420010, 0xC6410014, 0xC6040014, 0x46031081, 0xE7B40000, 0x46040841, 0xE7A00004, 0x4602A502, 0xAFA00008, 0xE7A20010,
        0x46010002, 0xC7A30008, 0xE7A10014, 0x4600A500, 0x46141834, 0x00000000, 0x4500000C, 0xAFA00018, 0x0C05A66E, 0x0200202D, 0x3C02FFDF,
        0x3C030008, 0x3442FFFF, 0x02228824, 0x02231824, 0x1060002E, 0x001317C2, 0x02621021, 0x00029843
    };

    public static readonly uint[] Patched =
    {
        0x00E0882D, 0x10600008, 0x86030176, 0x240200C8, 0x00621821, 0x02629818, 0x02639821, 0x2673FFFF, 0x0263001A, 0x00009812, 0x8E0303D8,
        0x24020007, 0x1462001C, 0x32220040, 0x5440001B, 0x9602015C, 0x0C04C3A6, 0x86040034, 0x0C04C3CC, 0x46000506, 0xC6030010, 0xC6420010,
        0xC6410014, 0xC6040014, 0x46031081, 0x46040841, 0x46020002, 0x4601A502, 0x46140500, 0x4402A000, 0x3C030020, 0x18400009, 0x0200202D,
        0x02238825, 0x0C05A66E, 0x02238826, 0x00111B00, 0x0461002E, 0x001317C2, 0x02621021, 0x00029843
    };
}

public partial class BgdaExecutable
{
    /// <summary>The card's name on Executable Tuning's Enhancements tab.</summary>
    public const string ArmourSoftensCardName = "Armour Softens Blows";

    /// <summary>The armour class that halves a blow unless it is set otherwise, and the least and most it can be set to.</summary>
    public const int ArmourHalfDefault = 200, ArmourHalfMin = 50, ArmourHalfMax = 2000;

    /// <summary>What a hero with <paramref name="armourClass"/> loses to a blow of <paramref name="damage"/>.</summary>
    public static int SoftenedBlow(int damage, int armourClass, int half = ArmourHalfDefault) =>
        damage <= 0 ? damage : (damage * half + half + armourClass - 1) / (half + armourClass);

    /// <summary>Whether armour softens blows; <paramref name="detail"/> says what was found.</summary>
    public ArmourSoftensState GetArmourSoftensState(out string detail)
    {
        if (NotOnUs($"{ArmourSoftensCardName} isn't converted") is { } us)
        {
            detail = us;
            return ArmourSoftensState.Unrecognized;
        }

        if (FileOffset(ArmourSoftensPatch.Va) + 4 * ArmourSoftensPatch.Game.Length > _data.Length)
        {
            detail = "The file is too short to be this game's executable.";
            return ArmourSoftensState.Unrecognized;
        }

        var kind = ReadU32(FileOffset(ArmourSoftensPatch.KindVa));
        var words = Enumerable.Range(0, ArmourSoftensPatch.Game.Length).Select(i => ReadU32(FileOffset(ArmourSoftensPatch.Va + 4 * i))).ToArray();
        if (kind == ArmourSoftensPatch.KindGame && words.SequenceEqual(ArmourSoftensPatch.Game))
        {
            detail = "Not in this executable: armour class only makes a hero harder to hit, and every blow that lands costs its full damage.";
            return ArmourSoftensState.Off;
        }

        var half = (int)(words[ArmourSoftensPatch.HalfWord] - ArmourSoftensPatch.HalfInstruction);
        if (kind == ArmourSoftensPatch.KindPatched && half is >= ArmourHalfMin and <= ArmourHalfMax && words.SequenceEqual(ArmourSoftensWords(half)))
        {
            detail = $"In: weapon blows cost a hero less the higher the armour class, half at {half:N0}.";
            return ArmourSoftensState.On;
        }

        detail = $"The game's code that hurts a hero (0x{ArmourSoftensPatch.KindVa:X8}-0x{ArmourSoftensPatch.Va + 4 * words.Length:X8}) has been changed " +
                 "by something else, so WorldExplorer leaves it alone.";
        return ArmourSoftensState.Unrecognized;
    }

    public ArmourSoftensState GetArmourSoftensState() => GetArmourSoftensState(out _);

    /// <summary>The armour class that halves a blow in this executable, or null when <see cref="ArmourSoftensCardName"/> isn't in.</summary>
    public int? GetArmourHalf() => GetArmourSoftensState() == ArmourSoftensState.On
        ? (int)(ReadU32(FileOffset(ArmourSoftensPatch.Va + 4 * ArmourSoftensPatch.HalfWord)) - ArmourSoftensPatch.HalfInstruction)
        : null;

    /// <summary>
    /// Puts Armour Softens Blows in with <paramref name="half"/> as the armour class that halves a blow (or changes it), or takes it out
    /// (null: the game's own code back). Throws <see cref="ArgumentOutOfRangeException"/> for a number outside <see cref="ArmourHalfMin"/> to
    /// <see cref="ArmourHalfMax"/> and <see cref="InvalidOperationException"/> when something else has changed the code.
    /// </summary>
    public void SetArmourSoftens(int? half)
    {
        if (half is < ArmourHalfMin or > ArmourHalfMax)
            throw new ArgumentOutOfRangeException(nameof(half), $"The armour class that halves a blow must be {ArmourHalfMin} to {ArmourHalfMax}.");
        if (GetArmourSoftensState(out var detail) == ArmourSoftensState.Unrecognized)
            throw new InvalidOperationException($"{ArmourSoftensCardName} can't be put in or taken out: {detail}");
        WriteU32(FileOffset(ArmourSoftensPatch.KindVa), half == null ? ArmourSoftensPatch.KindGame : ArmourSoftensPatch.KindPatched);
        var words = half is { } h ? ArmourSoftensWords(h) : ArmourSoftensPatch.Game;
        for (var i = 0; i < words.Length; i++) WriteU32(FileOffset(ArmourSoftensPatch.Va + 4 * i), words[i]);
    }

    private static uint[] ArmourSoftensWords(int half)
    {
        var words = (uint[])ArmourSoftensPatch.Patched.Clone();
        words[ArmourSoftensPatch.HalfWord] = ArmourSoftensPatch.HalfInstruction | (uint)half;
        return words;
    }
}
