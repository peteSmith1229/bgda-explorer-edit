using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Textures;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// How a level's water is coloured. The game mixes one picture (the .tex in the level's <c>waterenv.lmp</c>) over the
/// ground, tinted and at a strength that are the same for the whole level: one of 17 looks in the executable
/// (0x00256BC0, 0x24 bytes each), picked by the level's row of settings (+0x0C).
///
/// <para>A point of the surface shows the picture at 32 + 0.05 × the step in height to the next point, in pixels (the
/// vector unit's program 0x141), so calm water is the picture's pixel (32, 32) all over.</para>
/// </summary>
/// <param name="Number">Which of the game's looks it is, from 0.</param>
/// <param name="Strength">How strongly the picture is mixed over the ground, of 128.</param>
/// <param name="Tint">What the picture is multiplied by, a byte a colour with red the lowest: 128 leaves it as it is.</param>
/// <param name="FilmTint">The tint for flat films (<see cref="BgdaWater.FilmFlag"/>).</param>
/// <param name="FilmStrength">The strength for flat films.</param>
public readonly record struct BgdaWaterLook(int Number, int Strength, uint Tint, uint FilmTint = 0, int FilmStrength = 0)
{
    /// <summary>The game's looks: the same in every executable WorldExplorer has made so far.</summary>
    public static IReadOnlyList<BgdaWaterLook> Stock { get; } = new BgdaWaterLook[]
    {
        new(0, 0x62, 0x808080), new(1, 0x80, 0x359181), new(2, 0x62, 0x808080), new(3, 0x62, 0x808080),
        new(4, 0x6E, 0xFF9FA5), new(5, 0x27, 0x807D80), new(6, 0x4F, 0x359181), new(7, 0x4F, 0x767A83),
        new(8, 0x58, 0x806566), new(9, 0x5F, 0x5E5550), new(10, 0x4F, 0x359181), new(11, 0x39, 0xB98759),
        new(12, 0x68, 0xABA6A0, 0x808080, 0x50), new(13, 0x80, 0x65F792), new(14, 0x62, 0x6A5B5C, 0x806566, 0x50),
        new(15, 0x80, 0x6E9385), new(16, 0x62, 0x6A5B5C, 0x806566, 0x50),
    };

    /// <summary>The look each of the game's 46 rows of level settings names, in table order.</summary>
    internal static readonly byte[] RowLooks =
    {
        0, 2, 2, 0, 2, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 14, 14, 14, 14, 0, 0, 0, 16,
        16, 16, 0, 8, 8, 8, 5, 10, 10, 15, 6, 11, 10, 16, 10, 12, 13, 13, 13, 13, 13, 13, 0,
    };

    /// <summary>The colour of Town's and the sewers' picture (<c>greenwater.tex</c>) where calm water shows it: for a level without one.</summary>
    public static readonly (byte R, byte G, byte B) UsualPicture = (50, 64, 58);

    /// <summary>The look the game gives a level of this name (its GOB's, without .GOB), by its own rows.</summary>
    public static BgdaWaterLook For(string level) =>
        Stock[RowLooks[BgdaExecutable.LevelRowsStockRowFor(level.ToLowerInvariant()).Index]];

    /// <summary>
    /// Calm water over the ground: its colour, and how much of the ground it covers (0 clear, 255 all of it).
    /// </summary>
    /// <param name="picture">The colour of the level's picture where calm water shows it (<see cref="PictureOf"/>).</param>
    /// <param name="film">True for a flat film.</param>
    public (byte R, byte G, byte B, byte A) Calm((byte R, byte G, byte B) picture, bool film)
    {
        var tint = film ? FilmTint : Tint;
        byte Tinted(byte value, int shift) => (byte)Math.Min(255, value * (int)((tint >> shift) & 0xFF) / 128);
        return (Tinted(picture.R, 0), Tinted(picture.G, 8), Tinted(picture.B, 16),
            (byte)Math.Clamp(((film ? FilmStrength : Strength) * 255) / 128, 0, 255));
    }

    /// <summary>The colour of a level's water picture (the bytes of the .tex in its <c>waterenv.lmp</c>) where calm water shows it, or null when it can't be read.</summary>
    public static (byte R, byte G, byte B)? PictureOf(byte[] tex)
    {
        try
        {
            if (!Psmt8Texture.IsPsmt8(tex)) return null;
            var picture = Psmt8Texture.Read(tex);
            var at = ((Math.Min(32, picture.Height - 1) * picture.Width) + Math.Min(32, picture.Width - 1)) * 4;
            var bgra = picture.ToBgra();
            return (bgra[at + 2], bgra[at + 1], bgra[at]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }
}
