// ═══════════════════════════════════════════════════════════════════════════════
// A texture as the colour areas see it: pixels that are numbers in a palette, whichever of the game's two kinds it is:
// characters' and worn armour's 256 colours (ArmorTexture), or held equipment's 16 (HeldTexture).
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Equipment;
using System;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

internal sealed class AreaPicture
{
    private readonly Func<byte[], byte[], byte[]> _write;

    public int Width { get; }
    public int Height { get; }

    /// <summary>Per pixel: its colour's number.</summary>
    public byte[] Indices { get; }

    /// <summary>The colours, 4 bytes each: red, green, blue and alpha as the file has them.</summary>
    public byte[] Palette { get; }

    /// <summary>How many colours it can hold.</summary>
    public int Colours => Palette.Length / 4;

    /// <summary>Per pixel: whether the file stores it.</summary>
    public bool[] Stored { get; }

    /// <summary>
    /// Whether it has so few colours that each stands for a thing of its own (gold, red), and lines a pixel wide matter; the
    /// shades and grain of 256 colours are evened out first to see what they are of.
    /// </summary>
    public bool IsPlain => Colours <= 16;

    /// <summary>
    /// How much a step of alpha counts beside a step of colour when two colours have to share. Among 256 a match can be found;
    /// among 16 a small difference of shine has to be let go before a colour is.
    /// </summary>
    public double AlphaWeight { get; }

    /// <summary>
    /// How many times harder than a new colour it is to move one of an area that isn't changed. Among 256 they needn't move to be
    /// seen; among 16 the new colours need a fair share, or a changed blade would be all one shade.
    /// </summary>
    public double KeptWeight { get; }

    private AreaPicture(int width, int height, byte[] indices, byte[] palette, bool[] stored, double alphaWeight, double keptWeight, Func<byte[], byte[], byte[]> write)
    {
        Width = width;
        Height = height;
        Indices = indices;
        Palette = palette;
        Stored = stored;
        AlphaWeight = alphaWeight;
        KeptWeight = keptWeight;
        _write = write;
    }

    /// <summary>The texture with another palette and other numbers, of the same size.</summary>
    public byte[] With(byte[] palette, byte[] indices) => _write(palette, indices);

    /// <summary>Why a texture can't be read as either kind, or null.</summary>
    public static string? Problem(byte[] tex) =>
        ArmorTexture.Problem(tex) is { } problem && HeldTexture.Problem(tex) != null ? problem : null;

    /// <exception cref="ArgumentException">It is neither kind (<see cref="Problem"/>).</exception>
    public static AreaPicture Of(byte[] tex)
    {
        if (ArmorTexture.Problem(tex) != null && HeldTexture.Problem(tex) == null)
        {
            var held = new HeldTexture(tex);
            return new AreaPicture(held.Width, held.Height, held.GetIndices(), held.Palette, Enumerable.Repeat(true, held.Width * held.Height).ToArray(),
                0.08, 3, (palette, indices) => held.With(palette, indices));
        }

        var texture = new ArmorTexture(tex);
        return new AreaPicture(texture.Width, texture.Height, texture.GetIndices(), texture.GetPalette(), texture.Coverage(), 1, 16, (palette, indices) =>
        {
            var made = new ArmorTexture(tex);
            made.SetPalette(palette);
            made.SetIndices(indices);
            return made.Data;
        });
    }
}
