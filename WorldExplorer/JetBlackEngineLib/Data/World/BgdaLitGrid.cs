using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Where a Dark Alliance level is lit and where it is in the shade: a bit for every 12 by 12 units of it, in its <c>.world</c>. The game goes by it for how
/// much of the level's directional light falls on people and things (FUN_0014D950).
/// </summary>
public sealed class BgdaLitGrid
{
    private const int Square = 12, Header = 0x50, BlockSide = 16, BlockBytes = BlockSide * BlockSide / 8;

    private readonly byte[] _world;
    private readonly int _bits, _left, _bottom, _width, _height;

    private BgdaLitGrid(byte[] world, int bits, int left, int bottom, int width, int height) =>
        (_world, _bits, _left, _bottom, _width, _height) = (world, bits, left, bottom, width, height);

    /// <summary>A level's grid, or null when it has none.</summary>
    public static BgdaLitGrid? Read(byte[] world)
    {
        if (world.Length < Header) return null;
        int I(int at) => BitConverter.ToInt32(world, at);
        int width = I(0x44), height = I(0x48), bits = I(0x4C);
        if (width is < BlockSide or > 65536 || height is < BlockSide or > 65536 || bits < Header) return null;
        var size = (long)(width / BlockSide) * ((height + BlockSide - 1) / BlockSide) * BlockBytes;
        return bits + size > world.Length ? null : new BgdaLitGrid(world, bits, I(0x3C), I(0x40), width, height);
    }

    /// <summary>How much of the light falls on who stands here: 1 in the light, a quarter in the shade. 1 outside the grid as well.</summary>
    public double At(double x, double y)
    {
        double across = x / Square, along = y / Square;
        double wholeX = Math.Floor(across), wholeY = Math.Floor(along);
        if (Math.Abs(wholeX) > 1e6 || Math.Abs(wholeY) > 1e6) return 1;
        int column = (int)wholeX - 1 - _left, row = (int)wholeY - 1 - _bottom;
        if (column < 0 || row < 0 || column > _width - 4 || row > _height - 4) return 1;
        double partX = across - wholeX, partY = along - wholeY, lit = 0;
        for (var j = 0; j < 3; j++)
        {
            for (var i = 0; i < 3; i++)
                if (IsLit(column + i, row + j)) lit += (i == 0 ? 1 - partX : i == 2 ? partX : 1) * (j == 0 ? 1 - partY : j == 2 ? partY : 1);
        }

        return Math.Max(1, lit) / 4;
    }

    private bool IsLit(int column, int row)
    {
        var block = column / BlockSide + row / BlockSide * (_width / BlockSide);
        var bit = column % BlockSide + row % BlockSide * BlockSide;
        return (_world[_bits + block * BlockBytes + bit / 8] >> (bit % 8) & 1) != 0;
    }
}
