// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaPropPatches.cs
//
// The words of the two patches for the characters in the background, the models placed as a UserParamProp (a seated bar patron,
// the townswoman behind the counter). What they do is in BgdaExecutable.Props.cs. Both were played in the game on 25 December
// 2026 as propawake.py's and propswitch2.py's ("props2").
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.Executable;

/// <summary>Background characters keep moving: how near the point 600 in front of the camera a prop has to be to be updated every frame.</summary>
internal static class PropsAwakePatch
{
    /// <summary>li a2, 480 in the prop's update (FUN_0012B670), before its call of FUN_0012A1D0.</summary>
    public const int Va = 0x0012B6B0;

    public const uint Game = 0x240601E0, Patched = 0x24060280;

    /// <summary>The distances the two words hold.</summary>
    public const int GameDistance = 480, Distance = 640;
}

/// <summary>Detailed background characters: a prop is drawn from its low copy when the camera is far away.</summary>
internal static class PropModelsPatch
{
    /// <summary>The words of the prop's draw (FUN_00113E78) that go to the patch and use what it chose.</summary>
    public static readonly (int Va, uint Game, uint Patched, string What)[] Hooks =
    {
        (0x00113F18, 0x8E24003C, 0x0C06FDAD, "the call"),
        (0x00113F1C, 0x0200382D, 0x8E22003C, "the call's delay slot: the model as loaded"),
        (0x00113F38, 0x8E24003C, 0x8FA40048, "the model to draw"),
        (0x00113F40, 0x8E250040, 0x8FA50058, "the texture to draw")
    };

    /// <summary>
    /// The stretches of game code nothing runs that it takes, and what goes in them: three of the fourth pool (BgdaPool4.cs) and two of the
    /// third (BgdaPool3.cs).
    /// </summary>
    public static readonly (int Start, bool ThirdPool, uint[] Words)[] Stretches =
    {
        // the model and texture as loaded, and the prop's archive (lump=)
        (0x001BF6B4, false, new uint[]
        {
            0x27BDFFA0, 0xFFBF0048, 0x8E230040, 0xAFA200A8, 0xAFA300B8, 0x0220202D,
            0x2785A120, 0x0C04B310, 0x0000302D, 0x080883E6, 0xAFA20050
        }),
        // how far the camera is, squared: the first part
        (0x00220F98, false, new uint[]
        {
            0x3C080023, 0xC5003D68, 0xC5013D6C, 0xC5023D70, 0xC6230010, 0xC6240014,
            0xC6250018, 0x460018C1, 0x46012101, 0x46022941, 0x460318C2, 0x46042102,
            0x080831F1, 0x46052942
        }),
        // the rest of it, and the comparison
        (0x0020C7C4, false, new uint[]
        {
            0x460418C0, 0x460518C0, 0x8389A948, 0x3C014761, 0x55200001, 0x3C0147B0,
            0x44813800, 0x0804E2A4, 0x46033834
        }),
        // far away: look for the two low files; what to draw
        (0x00138A90, true, new uint[]
        {
            0x8FA20050, 0x4500000D, 0x2785A128, 0x1040000B, 0x00000000, 0x0C0896D6,
            0x00000000, 0x10400007, 0xAFA20054, 0x0C0896D6, 0x2785A130, 0x10400003,
            0x8FA80054, 0xAFA800A8, 0xAFA200B8, 0xDFBF0048, 0x8FA400A8, 0x0200382D,
            0x03E00008, 0x27BD0060
        }),
        // the file "low" + the property a1 names, in the prop's archive, or 0
        (0x00225B58, true, new uint[]
        {
            0xFFBF0040, 0x0220202D, 0x0C04B310, 0x0000302D, 0x10400007, 0x03A0202D,
            0x2785B998, 0x0C089830, 0x0040302D, 0x8FA40050, 0x0C04EA12, 0x03A0282D,
            0xDFBF0040, 0x03E00008, 0x00000000, 0x00000000
        })
    };
}
