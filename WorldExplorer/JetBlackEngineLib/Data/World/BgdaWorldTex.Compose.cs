using System.IO;

namespace JetBlackEngineLib.Data.World;

public static partial class BgdaWorldTex
{
    /// <summary>
    /// A new chunk holding copies of textures from other chunks, bit for bit: nothing is decoded and encoded again.
    /// Textures that shared a palette block or pixel blocks in one source chunk still share them.
    /// </summary>
    /// <param name="sources">The textures wanted, in the order the new chunk has them.</param>
    /// <param name="numbers">The new chunk's texture number (descriptor offset) for each source.</param>
    public static byte[] Compose(IReadOnlyList<(Chunk Chunk, Texture Texture)> sources, out int[] numbers)
    {
        var count = sources.Count;
        var regions = new Dictionary<(Chunk Chunk, bool IsPalette, int At), Region>();
        var groups = new Dictionary<(Chunk Chunk, int At), int>();
        var paletteOf = new Region[count];
        var blocksOf = new Region[count][];
        var pixels = new byte[256];
        var sequence = 0;
        for (var i = 0; i < count; i++)
        {
            var (chunk, texture) = sources[i];
            var data = chunk.Data;
            var paletteKey = (chunk, true, texture.PaletteAt);
            if (!regions.TryGetValue(paletteKey, out var palette))
            {
                groups[(chunk, texture.PaletteAt)] = groups.Count;
                var length = PaletteBlockLength(data, texture.PaletteAt);
                palette = new Region
                {
                    Order = (long)groups[(chunk, texture.PaletteAt)] << 40, IsPalette = true,
                    Bytes = data.AsSpan(texture.PaletteAt, length).ToArray(), Length = length,
                };
                regions[paletteKey] = palette;
            }

            paletteOf[i] = palette;
            var group = groups[(chunk, texture.PaletteAt)];
            Tables? tables = null;
            blocksOf[i] = new Region[texture.Blocks.Count];
            for (var b = 0; b < texture.Blocks.Count; b++)
            {
                var at = texture.Blocks[b].At;
                var key = (chunk, false, at);
                if (!regions.TryGetValue(key, out var block))
                {
                    tables ??= Tables.Read(data, texture.PaletteAt);
                    var length = Math.Min(BlockBytes(DecodeBlock(data, at, tables, pixels)), data.Length - at);
                    sequence++;
                    block = new Region { Order = ((long)group << 40) | (1L << 39) | (uint)sequence, Bytes = data.AsSpan(at, length).ToArray(), Length = length };
                    regions[key] = block;
                }

                blocksOf[i][b] = block;
            }
        }

        // each palette block, then the pixel blocks first met under it, in the order they were met
        var position = 0x40 + (count * DescriptorSize);
        foreach (var region in regions.Values.OrderBy(r => r.Order))
        {
            position = Place(position, region.Length, region.IsPalette ? 16 : 2, region.IsPalette ? region.Length + LineMargin : LineMargin);
            region.At = position;
            position += region.Length;
        }

        var listAt = new int[count];
        for (var i = 0; i < count; i++)
        {
            var texture = sources[i].Texture;
            var length = 4 + (texture.Rects.Count * 4) + (texture.Blocks.Count * 4) + 1;
            var room = Math.Max(length, (texture.PictureWidth / 16 * (texture.PictureHeight / 16) * 4) + 256);
            position = Place(position, length, 4, room);
            listAt[i] = position;
            position += length;
        }

        var result = new byte[position];
        BitConverter.GetBytes(count).CopyTo(result, 0);
        foreach (var region in regions.Values) Buffer.BlockCopy(region.Bytes!, 0, result, region.At, region.Length);
        numbers = new int[count];
        for (var i = 0; i < count; i++)
        {
            var (chunk, texture) = sources[i];
            var number = 0x40 + (i * DescriptorSize);
            numbers[i] = number;
            Buffer.BlockCopy(chunk.Data, texture.Number, result, number, DescriptorSize);
            result[number + 6] = 0;                                  // runtime fields, zero in the file
            result[number + 7] = 0;
            Array.Clear(result, number + 0x14, 4);
            Array.Clear(result, number + 0x1C, 4);
            var p = listAt[i];
            BitConverter.GetBytes(p - number).CopyTo(result, number + 0x10);
            BitConverter.GetBytes(paletteOf[i].At - number).CopyTo(result, p);
            p += 4;
            var b = 0;
            foreach (var (x0, y0, x1, y1) in texture.Rects)
            {
                result[p] = (byte)x0;
                result[p + 1] = (byte)y0;
                result[p + 2] = (byte)x1;
                result[p + 3] = (byte)y1;
                p += 4;
                for (var n = (x1 - x0 + 1) * (y1 - y0 + 1); n > 0; n--, p += 4)
                {
                    BitConverter.GetBytes(blocksOf[i][b++].At - number).CopyTo(result, p);
                }
            }

            result[p] = 0xFF;
        }

        return result;
    }

    /// <summary>The bytes each of a texture's pixel blocks takes in its chunk, by where it is: what <see cref="Compose"/> copies.</summary>
    internal static IEnumerable<(int At, int Length)> BlockLengths(Chunk chunk, Texture texture)
    {
        var tables = Tables.Read(chunk.Data, texture.PaletteAt);
        var pixels = new byte[256];
        foreach (var at in texture.Blocks.Select(b => b.At).Distinct())
            yield return (at, Math.Min(BlockBytes(DecodeBlock(chunk.Data, at, tables, pixels)), chunk.Data.Length - at));
    }

    /// <summary>
    /// A level's <c>.TEX</c> from its chunks, written in row order as the stock files are: sector 0 empty, every
    /// chunk on a sector start.
    /// </summary>
    /// <param name="table">Where each chunk went, and how long it is: what the level's table must say.</param>
    /// <param name="order">The cells in the order to write them (a stock file's own order isn't always row by row), or null.</param>
    public static byte[] WriteFile(IReadOnlyDictionary<(int X, int Y), byte[]> chunks, out Dictionary<(int X, int Y), (int Offset, int Size)> table,
        IEnumerable<(int X, int Y)>? order = null)
    {
        var output = new MemoryStream();
        output.SetLength(Sector);
        table = new Dictionary<(int X, int Y), (int Offset, int Size)>();
        foreach (var cell in order ?? chunks.Keys.OrderBy(c => c.Y).ThenBy(c => c.X))
        {
            var at = (int)Math.Max(Sector, (output.Length + Sector - 1) / Sector * Sector);
            output.SetLength(at);
            output.Position = at;
            output.Write(chunks[cell], 0, chunks[cell].Length);
            table[cell] = (at, chunks[cell].Length);
        }

        return output.ToArray();
    }

    /// <summary>How many 128 KB pieces the game needs at once for chunks of these sizes.</summary>
    public static int PoolNeeded(IReadOnlyDictionary<(int X, int Y), int> sizes) =>
        PoolNeeded(sizes.Select(s => new Cell { X = s.Key.X, Y = s.Key.Y, Size = s.Value }).ToList());
}
