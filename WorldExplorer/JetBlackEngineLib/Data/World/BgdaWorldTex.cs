using System.IO;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Reads and writes the textures of a Dark Alliance level's <c>.tex</c> file.
///
/// The file is a run of chunks, one for each texture cell of the level, each
/// starting on a 2,048-byte sector; the level's table at <c>+0x64</c> gives
/// each cell's chunk as (offset, size). A chunk is: a count; that many
/// 0x40-byte descriptors from 0x40 (an element's TextureNum is its
/// descriptor's offset); then, for each palette, the palette block followed
/// by the pictures' 16x16 pixel blocks; then each texture's block list.
///
/// Everything a descriptor points to is an offset from that descriptor:
/// <c>+0x10</c> is its list, the list's first word its palette block, then
/// rectangles of blocks (x0, y0, x1, y1 as bytes, then a word for each block,
/// row by row) up to a 0xFF byte. The palette block is 256 RGBA colours
/// (alpha 0..0x80, in the PS2's shuffled order), 256 rows of eight "what
/// usually follows this colour" guesses, and a Huffman code. A pixel block is
/// 256 Huffman symbols, most significant bit first in 16-bit words: a colour
/// (0..255), a copy of an earlier pixel of the block (0x100..0x104: left,
/// up, up-left, up-right, two left) or one of the eight guesses for the
/// pixel before it (0x105..0x10C). Textures may share a palette block and
/// pixel blocks. The game (FUN_00140308, FUN_00142010, FUN_00142a08 in the
/// PAL build) reads a chunk in 128 KB pieces that need not sit together in
/// memory, so nothing may lie across a 128 KB line of its chunk.
/// </summary>
public static partial class BgdaWorldTex
{
    /// <summary>The game holds a chunk in pieces of this size; the level's <c>+0x60</c> is how many it sets aside.</summary>
    public const int PoolBlock = 0x20000;

    /// <summary>Chunks start on a CD sector.</summary>
    public const int Sector = 0x800;

    public const int DescriptorSize = 0x40;

    private const int Table1Entries = 270;
    private const int Table0At = 0x400;
    private const int HuffmanAt = 0xC00;

    /// <summary>Palette, guesses and Huffman code: 3,756 bytes with the usual 270-entry symbol table.</summary>
    public const int PaletteBlockSize = HuffmanAt + 4 + (Table1Entries * 2) + 0x48 + 0x44;

    /// <summary>The size of the palette block at <paramref name="at"/>, whose symbol table says how long it is.</summary>
    internal static int PaletteBlockLength(byte[] data, int at)
    {
        Inside(data, at, HuffmanAt + 4);
        var entries = BitConverter.ToInt32(data, at + HuffmanAt);
        if (entries < 1 || entries > 0x1000) throw new InvalidDataException("A palette block has a symbol table of an unlikely size.");
        var length = HuffmanAt + 4 + (entries * 2) + 0x48 + 0x44;
        Inside(data, at, length);
        return length;
    }

    private const int SymbolCount = 0x10D;
    private const int MaxCodeLength = 16;
    private static readonly int[] Back = { -1, -16, -17, -15, -2 };

    // ── reading ──

    public sealed class Block
    {
        public int X;
        public int Y;
        /// <summary>Where its bits start in the chunk.</summary>
        public int At;
    }

    public sealed class Texture
    {
        /// <summary>The descriptor's offset in the chunk: an element's TextureNum.</summary>
        public int Number;
        public int Width;
        public int Height;
        /// <summary>The picture is the texture rounded up to whole 16-pixel blocks.</summary>
        public int PictureWidth => (Width + 15) & ~15;
        public int PictureHeight => (Height + 15) & ~15;
        public int PaletteAt;
        public List<(int X0, int Y0, int X1, int Y1)> Rects = new();
        /// <summary>The blocks in the order the list gives them.</summary>
        public List<Block> Blocks = new();
    }

    public sealed class Chunk
    {
        public byte[] Data = Array.Empty<byte>();
        public List<Texture> Textures = new();

        public Texture? Find(int textureNumber) => Textures.FirstOrDefault(t => t.Number == textureNumber);
    }

    /// <summary>Reads a chunk's descriptors and lists. Throws <see cref="InvalidDataException"/> on a chunk that isn't one.</summary>
    public static Chunk Parse(byte[] chunk)
    {
        if (chunk.Length < 0x40) throw new InvalidDataException("A texture chunk is at least 64 bytes.");
        var count = BitConverter.ToInt32(chunk, 0);
        if (count < 0 || 0x40 + ((long)count * DescriptorSize) > chunk.Length)
        {
            throw new InvalidDataException("The texture chunk's count doesn't fit it.");
        }

        var result = new Chunk { Data = chunk };
        for (var i = 0; i < count; i++)
        {
            var at = 0x40 + (i * DescriptorSize);
            if ((BitConverter.ToUInt16(chunk, at + 8) & 0x100) == 0)
            {
                throw new InvalidDataException($"Texture 0x{at:X} isn't a compressed texture.");
            }

            var texture = new Texture
            {
                Number = at,
                Width = BitConverter.ToUInt16(chunk, at),
                Height = BitConverter.ToUInt16(chunk, at + 2),
            };
            var p = Inside(chunk, at + BitConverter.ToInt32(chunk, at + 0x10), 5);
            texture.PaletteAt = Inside(chunk, at + BitConverter.ToInt32(chunk, p), HuffmanAt + 4);
            PaletteBlockLength(chunk, texture.PaletteAt);

            p += 4;
            while (chunk[Inside(chunk, p, 1)] != 0xFF)
            {
                Inside(chunk, p, 4);
                int x0 = (sbyte)chunk[p], y0 = (sbyte)chunk[p + 1], x1 = (sbyte)chunk[p + 2], y1 = (sbyte)chunk[p + 3];
                if (x0 < 0 || y0 < 0 || x1 < x0 || y1 < y0) throw new InvalidDataException("A block rectangle is inside out.");
                texture.Rects.Add((x0, y0, x1, y1));
                p += 4;
                for (var y = y0; y <= y1; y++)
                for (var x = x0; x <= x1; x++)
                {
                    Inside(chunk, p, 4);
                    texture.Blocks.Add(new Block { X = x, Y = y, At = Inside(chunk, at + BitConverter.ToInt32(chunk, p), 4) });
                    p += 4;
                }
            }

            result.Textures.Add(texture);
        }

        return result;
    }

    private static int Inside(byte[] data, int at, int length)
    {
        if (at < 0 || (long)at + length > data.Length) throw new InvalidDataException("The texture chunk points outside itself.");
        return at;
    }

    /// <summary>The texture's 256 colours as R, G, B, A bytes in index order; alpha is the PS2's, 0..0x80.</summary>
    public static byte[] Palette(Chunk chunk, Texture texture)
    {
        var colours = new byte[0x400];
        for (var i = 0; i < 256; i++)
        {
            Buffer.BlockCopy(chunk.Data, texture.PaletteAt + (Shuffled(i) * 4), colours, i * 4, 4);
        }

        return colours;
    }

    /// <summary>The PS2 keeps a 256-colour palette with the middle two eights of every 32 swapped.</summary>
    private static int Shuffled(int index) => (index & 0x18) is 0x08 or 0x10 ? index ^ 0x18 : index;

    /// <summary>
    /// The texture as palette indices, row by row over the picture; -1 where
    /// the texture has no block (some leave part of their picture empty).
    /// </summary>
    public static int[] Indices(Chunk chunk, Texture texture)
    {
        int width = texture.PictureWidth, height = texture.PictureHeight;
        var picture = new int[width * height];
        Array.Fill(picture, -1);
        var tables = Tables.Read(chunk.Data, texture.PaletteAt);
        var pixels = new byte[256];
        foreach (var block in texture.Blocks)
        {
            DecodeBlock(chunk.Data, block.At, tables, pixels);
            if ((block.X * 16) >= width || (block.Y * 16) >= height) continue;
            for (var i = 0; i < 256; i++)
            {
                picture[(((block.Y * 16) + (i >> 4)) * width) + (block.X * 16) + (i & 15)] = pixels[i];
            }
        }

        return picture;
    }

    /// <summary>
    /// The texture as R, G, B, A bytes over the picture (alpha the PS2's,
    /// 0..0x80), and which pixels the texture really has.
    /// </summary>
    public static byte[] Picture(Chunk chunk, Texture texture, out bool[] has)
    {
        var indices = Indices(chunk, texture);
        var palette = Palette(chunk, texture);
        var rgba = new byte[indices.Length * 4];
        has = new bool[indices.Length];
        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] < 0) continue;
            has[i] = true;
            Buffer.BlockCopy(palette, indices[i] * 4, rgba, i * 4, 4);
        }

        return rgba;
    }

    // ── the Huffman code and the guesses ──

    private sealed class Tables
    {
        public byte[] Guesses = new byte[0x800];
        public int[] Length = new int[SymbolCount];
        public int[] Code = new int[SymbolCount];
        public short[] Table1 = new short[Table1Entries];
        public int Entries = Table1Entries;
        public int[] Offset = new int[18];
        // Indexed by code length. The file has 18 offsets but only 17 largest codes (lengths 0..16).
        public int[] MaxCode = new int[17];

        public static Tables Read(byte[] data, int paletteAt)
        {
            var tables = new Tables();
            Buffer.BlockCopy(data, paletteAt + Table0At, tables.Guesses, 0, 0x800);
            PaletteBlockLength(data, paletteAt);
            tables.Entries = BitConverter.ToInt32(data, paletteAt + HuffmanAt);
            tables.Table1 = new short[tables.Entries];
            var at = paletteAt + HuffmanAt + 4;
            for (var i = 0; i < tables.Entries; i++) tables.Table1[i] = BitConverter.ToInt16(data, at + (i * 2));
            at += tables.Entries * 2;
            for (var i = 0; i < 18; i++) tables.Offset[i] = BitConverter.ToInt32(data, at + (i * 4));
            for (var i = 0; i < 17; i++) tables.MaxCode[i] = BitConverter.ToInt32(data, at + 0x48 + (i * 4));

            // The codes of one length run upwards from where the shorter ones stopped.
            var code = 0;
            for (var length = 1; length <= MaxCodeLength; length++)
            {
                for (; code <= tables.MaxCode[length]; code++)
                {
                    var index = code + tables.Offset[length];
                    if (index < 0 || index >= tables.Entries) throw new InvalidDataException("A texture's Huffman code is damaged.");
                    int symbol = tables.Table1[index];
                    if (symbol < 0 || symbol >= SymbolCount) throw new InvalidDataException("A texture's Huffman code is damaged.");
                    tables.Length[symbol] = length;
                    tables.Code[symbol] = code;
                }

                code <<= 1;
            }

            return tables;
        }

        /// <summary>Builds the code for symbols that have these lengths (0: no code), as the game's files lay it out.</summary>
        public static Tables FromLengths(int[] lengths, byte[] guesses)
        {
            var tables = new Tables { Guesses = guesses };
            Array.Copy(lengths, tables.Length, SymbolCount);
            int code = 0, index = 0;
            tables.MaxCode[0] = -1;
            for (var length = 1; length <= MaxCodeLength; length++)
            {
                tables.Offset[length] = index - code;
                var first = code;
                for (var symbol = 0; symbol < SymbolCount; symbol++)
                {
                    if (lengths[symbol] != length) continue;
                    tables.Table1[index++] = (short)symbol;
                    tables.Code[symbol] = code++;
                }

                tables.MaxCode[length] = code > first ? code - 1 : -1;
                code <<= 1;
            }

            // What the stock files have past the longest code.
            tables.Offset[17] = 2000000000;
            return tables;
        }

        public void Write(byte[] block)
        {
            Buffer.BlockCopy(Guesses, 0, block, Table0At, 0x800);
            BitConverter.GetBytes(Table1Entries).CopyTo(block, HuffmanAt);
            var at = HuffmanAt + 4;
            for (var i = 0; i < Table1Entries; i++) BitConverter.GetBytes(Table1[i]).CopyTo(block, at + (i * 2));
            at += Table1Entries * 2;
            for (var i = 0; i < 18; i++) BitConverter.GetBytes(Offset[i]).CopyTo(block, at + (i * 4));
            for (var i = 0; i < 17; i++) BitConverter.GetBytes(MaxCode[i]).CopyTo(block, at + 0x48 + (i * 4));
        }
    }

    /// <summary>Decodes one block's 256 pixels as the game does; returns how many bits it took.</summary>
    private static int DecodeBlock(byte[] data, int at, Tables tables, byte[] pixels)
    {
        var bit = 0;
        var previous = 0;
        for (var i = 0; i < 256; i++)
        {
            var word = at + ((bit >> 4) * 2);
            if (word + 4 > data.Length) throw new InvalidDataException("A texture block runs off its chunk.");
            var window = (int)((((uint)BitConverter.ToUInt16(data, word) << 16) | BitConverter.ToUInt16(data, word + 2))
                << (bit & 15) >> 16);
            var length = 1;
            while ((window >> (16 - length)) > tables.MaxCode[length])
            {
                if (++length > MaxCodeLength) throw new InvalidDataException("A texture block has a code the palette block doesn't.");
            }

            bit += length;
            int symbol = tables.Table1[(window >> (16 - length)) + tables.Offset[length]];
            int pixel;
            if (symbol < 0x100)
            {
                pixel = symbol;
            }
            else if (symbol < 0x105)
            {
                var from = i + Back[symbol - 0x100];
                if (from < 0) throw new InvalidDataException("A texture block copies a pixel from before its start.");
                pixel = pixels[from];
            }
            else
            {
                pixel = tables.Guesses[(previous * 8) + symbol - 0x105];
            }

            pixels[i] = (byte)pixel;
            previous = pixel;
        }

        return bit;
    }

    /// <summary>How many bytes the stock files give a block of this many bits: its words, and a word or two to spare.</summary>
    private static int BlockBytes(int bits) => (((bits + 13) >> 4) + 2) * 2;

    /// <summary>The shortest symbol for each pixel under these lengths; a symbol with no code costs more than any that has one.</summary>
    private static int Choose(byte[] pixels, int i, int previous, byte[] guesses, int[] lengths)
    {
        int pixel = pixels[i];
        var best = pixel;
        var bestLength = Cost(lengths[pixel]);
        for (var b = 0; b < Back.Length; b++)
        {
            var from = i + Back[b];
            if (from < 0 || pixels[from] != pixel) continue;
            var cost = Cost(lengths[0x100 + b]);
            if (cost < bestLength) (best, bestLength) = (0x100 + b, cost);
        }

        for (var g = 0; g < 8; g++)
        {
            if (guesses[(previous * 8) + g] != pixel) continue;
            var cost = Cost(lengths[0x105 + g]);
            if (cost < bestLength) (best, bestLength) = (0x105 + g, cost);
        }

        return best;
    }

    private static int Cost(int length) => length == 0 ? MaxCodeLength + 1 : length;

    /// <summary>Encodes a block with a code; null when a pixel has no symbol with a code.</summary>
    private static byte[]? EncodeBlock(byte[] pixels, Tables tables)
    {
        var words = new List<ushort>(96);
        ulong pending = 0;
        int pendingBits = 0, bits = 0, previous = 0;
        for (var i = 0; i < 256; i++)
        {
            var symbol = Choose(pixels, i, previous, tables.Guesses, tables.Length);
            var length = tables.Length[symbol];
            if (length == 0) return null;
            pending = (pending << length) | (uint)tables.Code[symbol];
            pendingBits += length;
            bits += length;
            while (pendingBits >= 16)
            {
                words.Add((ushort)(pending >> (pendingBits - 16)));
                pendingBits -= 16;
            }

            previous = pixels[i];
        }

        if (pendingBits > 0) words.Add((ushort)(pending << (16 - pendingBits)));
        var bytes = new byte[BlockBytes(bits)];
        for (var i = 0; i < words.Count; i++) BitConverter.GetBytes(words[i]).CopyTo(bytes, i * 2);
        return bytes;
    }

    /// <summary>For each colour, the eight colours that most often follow it where copying the pixel to the left won't do.</summary>
    private static byte[] BuildGuesses(List<byte[]> blocks)
    {
        var follows = new int[256, 256];
        foreach (var pixels in blocks)
        {
            var previous = 0;
            for (var i = 0; i < 256; i++)
            {
                if (i == 0 || pixels[i] != previous) follows[previous, pixels[i]]++;
                previous = pixels[i];
            }
        }

        var guesses = new byte[0x800];
        var order = new int[256];
        for (var previous = 0; previous < 256; previous++)
        {
            for (var i = 0; i < 256; i++) order[i] = i;
            var row = previous;
            Array.Sort(order, (a, b) => follows[row, b] != follows[row, a] ? follows[row, b].CompareTo(follows[row, a]) : a.CompareTo(b));
            for (var g = 0; g < 8; g++) guesses[(previous * 8) + g] = (byte)order[g];
        }

        return guesses;
    }

    /// <summary>Huffman code lengths for these counts, none longer than 16 bits.</summary>
    private static int[] CodeLengths(long[] counts)
    {
        var lengths = new int[SymbolCount];
        var used = Enumerable.Range(0, SymbolCount).Where(s => counts[s] > 0).ToList();
        if (used.Count == 0) return lengths;
        if (used.Count == 1)
        {
            lengths[used[0]] = 1;
            return lengths;
        }

        // Plain Huffman: join the two rarest until one tree is left.
        var weight = new List<long>();
        var parent = new List<int>();
        var queue = new PriorityQueue<int, (long, int)>();
        foreach (var symbol in used)
        {
            queue.Enqueue(weight.Count, (counts[symbol], weight.Count));
            weight.Add(counts[symbol]);
            parent.Add(-1);
        }

        while (queue.Count > 1)
        {
            int a = queue.Dequeue(), b = queue.Dequeue();
            parent[a] = parent[b] = weight.Count;
            queue.Enqueue(weight.Count, (weight[a] + weight[b], weight.Count));
            weight.Add(weight[a] + weight[b]);
            parent.Add(-1);
        }

        var perLength = new int[64];
        for (var i = 0; i < used.Count; i++)
        {
            var depth = 0;
            for (var node = i; parent[node] >= 0; node = parent[node]) depth++;
            perLength[Math.Min(depth, 63)]++;
        }

        // Too long a code: shorten it the way JPEG does (Annex K.3), which keeps the code whole.
        for (var length = 63; length > MaxCodeLength; length--)
        {
            while (perLength[length] > 0)
            {
                var shorter = length - 2;
                while (perLength[shorter] == 0) shorter--;
                perLength[length] -= 2;
                perLength[length - 1]++;
                perLength[shorter + 1] += 2;
                perLength[shorter]--;
            }
        }

        // The commonest symbols get the shortest codes.
        used.Sort((a, b) => counts[b] != counts[a] ? counts[b].CompareTo(counts[a]) : a.CompareTo(b));
        var next = 0;
        for (var length = 1; length <= MaxCodeLength; length++)
        {
            for (var n = 0; n < perLength[length]; n++) lengths[used[next++]] = length;
        }

        return lengths;
    }

    /// <summary>A code and guesses made for these blocks.</summary>
    private static Tables BuildTables(List<byte[]> blocks)
    {
        var guesses = BuildGuesses(blocks);

        // Which symbol is shortest depends on the code, and the code on which symbols are used: start from
        // lengths like the stock files' and let the two settle.
        var lengths = new int[SymbolCount];
        for (var s = 0; s < SymbolCount; s++) lengths[s] = s < 0x100 ? 10 : s == 0x100 ? 1 : s < 0x105 ? 6 : 3 + ((s - 0x105) / 2);
        for (var pass = 0; pass < 4; pass++)
        {
            var counts = new long[SymbolCount];
            foreach (var pixels in blocks)
            {
                var previous = 0;
                for (var i = 0; i < 256; i++)
                {
                    counts[Choose(pixels, i, previous, guesses, lengths)]++;
                    previous = pixels[i];
                }
            }

            lengths = CodeLengths(counts);
        }

        return Tables.FromLengths(lengths, guesses);
    }

    // ── a palette for a picture ──

    /// <summary>How far apart two colours are; alpha counts double, as it runs to 0x80 where the others run to 0xFF.</summary>
    private static int Distance(byte[] a, int ai, byte[] b, int bi)
    {
        int dr = a[ai] - b[bi], dg = a[ai + 1] - b[bi + 1], db = a[ai + 2] - b[bi + 2], da = (a[ai + 3] - b[bi + 3]) * 2;
        return (dr * dr) + (dg * dg) + (db * db) + (da * da);
    }

    /// <summary>
    /// Up to 256 colours for these (colour, how many pixels) pairs: the colours
    /// themselves when there are few enough, else median cut.
    /// </summary>
    private static byte[] BuildPalette(List<(uint Colour, int Count)> colours)
    {
        var palette = new byte[0x400];
        if (colours.Count <= 256)
        {
            for (var i = 0; i < colours.Count; i++) BitConverter.GetBytes(colours[i].Colour).CopyTo(palette, i * 4);
            return palette;
        }

        var boxes = new List<List<(uint Colour, int Count)>> { colours };
        while (boxes.Count < 256)
        {
            // Split the box that spreads furthest, along the channel it spreads on, where half its pixels lie each side.
            int pick = -1, pickChannel = 0;
            long pickSpread = 0;
            for (var b = 0; b < boxes.Count; b++)
            {
                if (boxes[b].Count < 2) continue;
                for (var channel = 0; channel < 4; channel++)
                {
                    int low = 255, high = 0;
                    long pixels = 0;
                    foreach (var (colour, count) in boxes[b])
                    {
                        var value = Channel(colour, channel);
                        low = Math.Min(low, value);
                        high = Math.Max(high, value);
                        pixels += count;
                    }

                    var spread = (long)(high - low) * (channel == 3 ? 2 : 1) * 1000000 + Math.Min(pixels, 999999);
                    if (high > low && spread > pickSpread) (pick, pickChannel, pickSpread) = (b, channel, spread);
                }
            }

            if (pick < 0) break;
            var box = boxes[pick];
            var by = pickChannel;
            box.Sort((x, y) => Channel(x.Colour, by) != Channel(y.Colour, by)
                ? Channel(x.Colour, by).CompareTo(Channel(y.Colour, by))
                : x.Colour.CompareTo(y.Colour));
            long total = box.Sum(c => (long)c.Count), running = 0;
            var cut = 1;
            for (var i = 0; i < box.Count - 1; i++)
            {
                running += box[i].Count;
                cut = i + 1;
                if (running * 2 >= total) break;
            }

            // One value of the channel stays on one side: move the cut to the nearest change of value.
            bool Splits(int at) => Channel(box[at].Colour, by) != Channel(box[at - 1].Colour, by);
            int up = cut, down = cut;
            while (up < box.Count - 1 && !Splits(up)) up++;
            while (down > 1 && !Splits(down)) down--;
            cut = Splits(up) && (!Splits(down) || up - cut <= cut - down) ? up : down;

            boxes[pick] = box.GetRange(0, cut);
            boxes.Add(box.GetRange(cut, box.Count - cut));
        }

        for (var b = 0; b < boxes.Count; b++)
        {
            long pixels = 0;
            var sums = new long[4];
            foreach (var (colour, count) in boxes[b])
            {
                pixels += count;
                for (var channel = 0; channel < 4; channel++) sums[channel] += (long)Channel(colour, channel) * count;
            }

            for (var channel = 0; channel < 4; channel++) palette[(b * 4) + channel] = (byte)((sums[channel] + (pixels / 2)) / pixels);
        }

        return palette;
    }

    private static int Channel(uint colour, int channel) => (int)(colour >> (channel * 8)) & 0xFF;

    /// <summary>The nearest palette entry to each of these colours, and the summed squared distance over their pixels.</summary>
    private static Dictionary<uint, int> Nearest(List<(uint Colour, int Count)> colours, byte[] palette, int entries, out double error)
    {
        var map = new Dictionary<uint, int>(colours.Count);
        var one = new byte[4];
        error = 0;
        foreach (var (colour, count) in colours)
        {
            BitConverter.GetBytes(colour).CopyTo(one, 0);
            int best = 0, bestDistance = int.MaxValue;
            for (var i = 0; i < entries && bestDistance > 0; i++)
            {
                var distance = Distance(one, 0, palette, i * 4);
                if (distance < bestDistance) (best, bestDistance) = (i, distance);
            }

            map[colour] = best;
            error += (double)bestDistance * count;
        }

        return map;
    }

    // ── replacing a texture ──

    public sealed class ReplaceReport
    {
        /// <summary>The texture kept its palette block (colours, guesses and code), so blocks that didn't change kept their bits.</summary>
        public bool KeptPaletteBlock;
        /// <summary>The picture's colours were close enough to the texture's own palette to use it.</summary>
        public bool KeptColours;
        public int BlocksChanged;
        public int BlocksKept;
        /// <summary>Root mean square distance between what was asked for and what the palette could give, per pixel.</summary>
        public double Error;
        public int OldSize;
        public int NewSize;
    }

    /// <summary>
    /// Returns the chunk with one texture's picture replaced. <paramref name="rgba"/>
    /// is R, G, B, A bytes over the texture's picture (PictureWidth x
    /// PictureHeight; alpha the PS2's, 0..0x80, larger values count as 0x80);
    /// pixels the texture has no block for are ignored. The texture keeps its
    /// size and its block layout. Its colours stay if the picture can be drawn
    /// with them about as well as with a palette of its own; and while it also
    /// keeps its Huffman code, blocks that didn't change keep the bits they
    /// had, shared with the textures that share them.
    /// </summary>
    public static byte[] Replace(byte[] chunkBytes, int textureNumber, byte[] rgba, out ReplaceReport report)
    {
        var chunk = Parse(chunkBytes);
        var texture = chunk.Find(textureNumber) ?? throw new ArgumentException($"The chunk has no texture 0x{textureNumber:X}.");
        int width = texture.PictureWidth, height = texture.PictureHeight;
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException($"The picture must be {width} x {height} pixels.");
        }

        report = new ReplaceReport { OldSize = chunkBytes.Length };
        var tables = Tables.Read(chunk.Data, texture.PaletteAt);
        var palette = Palette(chunk, texture);

        // What each block has now, and the colours wanted for it.
        var old = new List<byte[]>();
        var wanted = new List<byte[]>();
        foreach (var block in texture.Blocks)
        {
            var pixels = new byte[256];
            DecodeBlock(chunk.Data, block.At, tables, pixels);
            old.Add(pixels);
            var colours = new byte[256 * 4];
            var inPicture = (block.X * 16) < width && (block.Y * 16) < height;
            for (var i = 0; i < 256; i++)
            {
                if (inPicture)
                {
                    Buffer.BlockCopy(rgba, ((((block.Y * 16) + (i >> 4)) * width) + (block.X * 16) + (i & 15)) * 4, colours, i * 4, 4);
                    colours[(i * 4) + 3] = Math.Min(colours[(i * 4) + 3], (byte)0x80);
                }
                else
                {
                    Buffer.BlockCopy(palette, pixels[i] * 4, colours, i * 4, 4);
                }
            }

            wanted.Add(colours);
        }

        // Pixels that still have their own colour keep their index whatever else the palette holds.
        var counts = new Dictionary<uint, int>();
        long pixelCount = 0;
        for (var b = 0; b < wanted.Count; b++)
        {
            for (var i = 0; i < 256; i++)
            {
                pixelCount++;
                if (Distance(wanted[b], i * 4, palette, old[b][i] * 4) == 0) continue;
                var colour = BitConverter.ToUInt32(wanted[b], i * 4);
                counts[colour] = counts.TryGetValue(colour, out var n) ? n + 1 : 1;
            }
        }

        var changed = counts.Select(c => (c.Key, c.Value)).OrderBy(c => c.Key).ToList();
        var toOwn = Nearest(changed, palette, 256, out var ownError);

        // Would a palette made for this picture do much better?
        var all = new Dictionary<uint, int>();
        foreach (var colours in wanted)
        {
            for (var i = 0; i < 256; i++)
            {
                var colour = BitConverter.ToUInt32(colours, i * 4);
                all[colour] = all.TryGetValue(colour, out var n) ? n + 1 : 1;
            }
        }

        var allColours = all.Select(c => (c.Key, c.Value)).OrderBy(c => c.Key).ToList();
        var made = BuildPalette(allColours);
        var toMade = Nearest(allColours, made, Math.Min(allColours.Count, 256), out var madeError);
        report.KeptColours = ownError / pixelCount <= (madeError / pixelCount) + KeepColoursWithin;
        report.Error = Math.Sqrt((report.KeptColours ? ownError : madeError) / pixelCount);

        var fresh = new List<byte[]>();
        for (var b = 0; b < wanted.Count; b++)
        {
            var pixels = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                var colour = BitConverter.ToUInt32(wanted[b], i * 4);
                pixels[i] = !report.KeptColours ? (byte)toMade[colour]
                    : Distance(wanted[b], i * 4, palette, old[b][i] * 4) == 0 ? old[b][i]
                    : (byte)toOwn[colour];
            }

            fresh.Add(pixels);
        }

        // With its own colours and code, only the blocks that changed need new bits - if the code has their symbols.
        var streams = new byte[]?[fresh.Count];
        byte[]? paletteBlock = null;
        var keepBlock = report.KeptColours;
        if (keepBlock)
        {
            for (var b = 0; b < fresh.Count && keepBlock; b++)
            {
                if (fresh[b].AsSpan().SequenceEqual(old[b])) continue;
                streams[b] = EncodeBlock(fresh[b], tables);
                keepBlock = streams[b] != null;
            }
        }

        if (!keepBlock)
        {
            var built = BuildTables(fresh);
            paletteBlock = new byte[PaletteBlockSize];
            if (report.KeptColours)
            {
                Buffer.BlockCopy(chunk.Data, texture.PaletteAt, paletteBlock, 0, 0x400);
            }
            else
            {
                for (var i = 0; i < 256; i++) Buffer.BlockCopy(made, i * 4, paletteBlock, Shuffled(i) * 4, 4);
            }

            built.Write(paletteBlock);
            for (var b = 0; b < fresh.Count; b++)
            {
                streams[b] = EncodeBlock(fresh[b], built) ?? throw new InvalidOperationException("The new code can't encode its own picture.");
            }
        }

        report.KeptPaletteBlock = keepBlock;
        report.BlocksChanged = streams.Count(s => s != null);
        report.BlocksKept = streams.Length - report.BlocksChanged;
        var result = Layout(chunk, texture, paletteBlock, streams);
        report.NewSize = result.Length;
        return result;
    }

    /// <summary>
    /// For tests: gives a texture a palette block and bits of its own, made by this class from the picture it
    /// already has, and says how many bits its blocks took before and after.
    /// </summary>
    internal static byte[] Reencode(byte[] chunkBytes, int textureNumber, out long oldBits, out long newBits)
    {
        var chunk = Parse(chunkBytes);
        var texture = chunk.Find(textureNumber) ?? throw new ArgumentException("No such texture.");
        var tables = Tables.Read(chunk.Data, texture.PaletteAt);
        var blocks = new List<byte[]>();
        oldBits = 0;
        foreach (var block in texture.Blocks)
        {
            var pixels = new byte[256];
            oldBits += DecodeBlock(chunk.Data, block.At, tables, pixels);
            blocks.Add(pixels);
        }

        var built = BuildTables(blocks);
        var paletteBlock = new byte[PaletteBlockSize];
        Buffer.BlockCopy(chunk.Data, texture.PaletteAt, paletteBlock, 0, 0x400);
        built.Write(paletteBlock);
        var streams = blocks.Select(b => EncodeBlock(b, built)).ToArray();
        var check = new byte[256];
        newBits = streams.Sum(s => (long)DecodeBlock(s!.Concat(new byte[4]).ToArray(), 0, built, check));
        return Layout(chunk, texture, paletteBlock, streams);
    }

    /// <summary>
    /// The texture's own colours are kept while their mean squared distance from the picture is within this of
    /// what a palette made for the picture manages: two levels a channel is not worth a new palette block.
    /// </summary>
    private const double KeepColoursWithin = 4.0;

    private sealed class Region
    {
        public long Order;
        public bool IsPalette;
        public byte[]? Bytes;
        public int From;
        public int Length;
        public int At;
    }

    /// <summary>Lays the chunk out again as the stock files are, with one texture's palette block and block bits replaced (null: as they were).</summary>
    private static byte[] Layout(Chunk chunk, Texture? replaced, byte[]? paletteBlock, byte[]?[]? streams)
    {
        var data = chunk.Data;
        var palettes = new Dictionary<int, Region>();
        var blocks = new Dictionary<int, Region>();
        var paletteOf = new Dictionary<Texture, Region>();
        var blocksOf = new Dictionary<Texture, Region[]>();
        var pixels = new byte[256];
        foreach (var texture in chunk.Textures)
        {
            var isReplaced = ReferenceEquals(texture, replaced);
            if (isReplaced && paletteBlock != null)
            {
                paletteOf[texture] = new Region { Order = ((long)texture.PaletteAt * 2) + 1, IsPalette = true, Bytes = paletteBlock, Length = paletteBlock.Length };
            }
            else
            {
                if (!palettes.TryGetValue(texture.PaletteAt, out var palette))
                {
                    palette = new Region { Order = (long)texture.PaletteAt * 2, IsPalette = true, From = texture.PaletteAt, Length = PaletteBlockLength(data, texture.PaletteAt) };
                    palettes[texture.PaletteAt] = palette;
                }

                paletteOf[texture] = palette;
            }

            Tables? tables = null;
            var regions = new Region[texture.Blocks.Count];
            for (var b = 0; b < regions.Length; b++)
            {
                var at = texture.Blocks[b].At;
                if (isReplaced && streams?[b] != null)
                {
                    regions[b] = new Region { Order = ((long)at * 2) + 1, Bytes = streams[b], Length = streams[b]!.Length };
                    continue;
                }

                if (!blocks.TryGetValue(at, out var block))
                {
                    tables ??= Tables.Read(data, texture.PaletteAt);
                    var length = Math.Min(BlockBytes(DecodeBlock(data, at, tables, pixels)), data.Length - at);
                    block = new Region { Order = (long)at * 2, From = at, Length = length };
                    blocks[at] = block;
                }

                regions[b] = block;
            }

            blocksOf[texture] = regions;
        }

        // Palette blocks and pixel blocks go in the order they had, each once; anything nothing points to is dropped.
        var placed = paletteOf.Values.Concat(blocksOf.Values.SelectMany(r => r)).Distinct().OrderBy(r => r.Order).ToList();
        var position = 0x40 + (chunk.Textures.Count * DescriptorSize);
        foreach (var region in placed)
        {
            position = Place(position, region.Length, region.IsPalette ? 16 : 2, region.IsPalette ? region.Length + LineMargin : LineMargin);
            region.At = position;
            position += region.Length;
        }

        var listAt = new Dictionary<Texture, int>();
        foreach (var texture in chunk.Textures)
        {
            var length = 4 + (texture.Rects.Count * 4) + (texture.Blocks.Count * 4) + 1;

            // The stock files leave a list room for every block its picture could have, and 256 bytes more.
            var room = Math.Max(length, (texture.PictureWidth / 16 * (texture.PictureHeight / 16) * 4) + 256);
            position = Place(position, length, 4, room);
            listAt[texture] = position;
            position += length;
        }

        var result = new byte[position];
        Buffer.BlockCopy(data, 0, result, 0, 0x40 + (chunk.Textures.Count * DescriptorSize));
        foreach (var region in placed)
        {
            Buffer.BlockCopy(region.Bytes ?? data, region.Bytes != null ? 0 : region.From, result, region.At, region.Length);
        }

        foreach (var texture in chunk.Textures)
        {
            var p = listAt[texture];
            BitConverter.GetBytes(p - texture.Number).CopyTo(result, texture.Number + 0x10);
            BitConverter.GetBytes(paletteOf[texture].At - texture.Number).CopyTo(result, p);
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
                    BitConverter.GetBytes(blocksOf[texture][b++].At - texture.Number).CopyTo(result, p);
                }
            }

            result[p] = 0xFF;
        }

        return result;
    }

    /// <summary>
    /// The next place for something of this length. Nothing may lie across a
    /// 128 KB line of its chunk, and the stock files keep further clear of a
    /// line than that: whatever is placed needs <paramref name="room"/> bytes
    /// before the line, or it starts on the line. Keeping their margins means
    /// a stock chunk comes back as it was.
    /// </summary>
    private static int Place(int position, int length, int align, int room)
    {
        position = (position + align - 1) / align * align;
        var left = PoolBlock - (position % PoolBlock);
        if (left < Math.Max(room, length)) position += left;
        return position;
    }

    /// <summary>The stock files don't start a pixel block in the last 300 bytes before a line, nor a palette block that would end there.</summary>
    private const int LineMargin = 300;

    /// <summary>The chunk laid out afresh with nothing changed. A stock chunk comes back byte for byte.</summary>
    public static byte[] Repack(byte[] chunk) => Layout(Parse(chunk), null, null, null);

    /// <summary>
    /// Checks that a chunk is one this class fully accounts for, so that
    /// writing it again can't lose anything: laid out afresh it must come back
    /// byte for byte, and each palette block's Huffman tables must be the ones
    /// this class would write for the same code. Returns what is wrong, or
    /// null. Every chunk of the stock levels checked passes.
    /// </summary>
    public static string? Verify(byte[] chunkBytes)
    {
        try
        {
            var chunk = Parse(chunkBytes);
            foreach (var paletteAt in chunk.Textures.Select(t => t.PaletteAt).Distinct())
            {
                var read = Tables.Read(chunkBytes, paletteAt);
                var built = Tables.FromLengths(read.Length, read.Guesses);
                var codes = read.Length.Count(l => l > 0);
                for (var length = 1; length <= MaxCodeLength; length++)
                {
                    if (read.MaxCode[length] != built.MaxCode[length] ||
                        (built.MaxCode[length] >= 0 && read.Offset[length] != built.Offset[length]))
                    {
                        return $"The Huffman code at 0x{paletteAt:X} isn't laid out as expected ({length}-bit codes).";
                    }
                }

                // Symbols of one length may come in any order; each must have one code.
                if (read.Table1.AsSpan(0, codes).ToArray().Distinct().Count() != codes)
                {
                    return $"The Huffman code at 0x{paletteAt:X} gives a symbol two codes.";
                }
            }

            var again = Layout(chunk, null, null, null);
            if (again.Length != chunkBytes.Length) return $"Laid out afresh the chunk is {again.Length} bytes, not {chunkBytes.Length}.";
            for (var i = 0; i < again.Length; i++)
            {
                if (again[i] != chunkBytes[i]) return $"Laid out afresh the chunk differs at 0x{i:X}.";
            }

            return null;
        }
        catch (InvalidDataException e)
        {
            return e.Message;
        }
    }

    // ── the file, and the level's table of it ──

    public sealed class Cell
    {
        public int X;
        public int Y;
        /// <summary>Where the cell's (offset, size) pair is in the level.</summary>
        public int TableAt;
        public int Offset;
        public int Size;
        public int PoolBlocks => (Size + PoolBlock - 1) / PoolBlock;
    }

    /// <summary>
    /// The cells of a level's texture table as the game takes them (FUN_00142a08): every cell number, y × 100 + x, from
    /// <paramref name="first"/> (header +0x58) to <paramref name="last"/> (+0x5C). That is more than the rectangle between
    /// the two: a cell past the last one's column has its entry too, in every row but the last. The town's east wall
    /// (52,49 to 52,51 in a table from 47,48 to 51,52) and two cells of the burnt town are such cells.
    /// </summary>
    /// <returns>Each cell, and where its (offset, size) pair is in a level of <paramref name="length"/> bytes.</returns>
    internal static IEnumerable<(int X, int Y, int At)> TableCells(int first, int last, int table, int length)
    {
        for (var number = Math.Max(first, 0); number <= Math.Min(last, 9999); number++)
        {
            var at = table + ((number - first) * 8L);
            if (at >= 0 && at + 8 <= length) yield return (number % 100, number / 100, (int)at);
        }
    }

    /// <summary>The level's texture cells that have a chunk, in file order.</summary>
    public static List<Cell> Cells(byte[] world)
    {
        var cells = new List<Cell>();
        foreach (var (x, y, at) in TableCells(BitConverter.ToInt32(world, 0x58), BitConverter.ToInt32(world, 0x5C), BitConverter.ToInt32(world, 0x64), world.Length))
        {
            var cell = new Cell { X = x, Y = y, TableAt = at, Offset = BitConverter.ToInt32(world, at), Size = BitConverter.ToInt32(world, at + 4) };
            if (cell.Size > 0) cells.Add(cell);
        }

        return cells.OrderBy(c => c.Offset).ToList();
    }

    /// <summary>The cell an element's texture is in (its TexCellXY).</summary>
    public static Cell? CellOf(List<Cell> cells, WorldElementDataInfo info) =>
        cells.FirstOrDefault(c => c.X == info.TextureMod && c.Y == info.TextureDiv);

    /// <summary>How many 128 KB pieces the game needs at once: the most any cell and its eight neighbours add up to.</summary>
    public static int PoolNeeded(IReadOnlyCollection<Cell> cells)
    {
        var blocks = cells.ToDictionary(c => (c.X, c.Y), c => c.PoolBlocks);
        var most = 0;
        foreach (var (x, y) in blocks.Keys)
        {
            var sum = 0;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                sum += blocks.TryGetValue((x + dx, y + dy), out var n) ? n : 0;
            }

            most = Math.Max(most, sum);
        }

        return most;
    }

    public sealed class RebuildReport
    {
        public int ChunksReplaced;
        public int OldPool;
        public int NewPool;
        public int OldSize;
        public int NewSize;
    }

    /// <summary>
    /// Writes the <c>.tex</c> file again with some chunks replaced, and the
    /// level with its table pointing at the new file. <paramref name="cells"/>
    /// is the table that goes with <paramref name="tex"/> (from
    /// <see cref="Cells"/> on the level it was read with);
    /// <paramref name="world"/> may be a later save of that level, so long as
    /// it has the same texture cells. The level's <c>+0x60</c> grows when a
    /// cell and its neighbours now need more 128 KB pieces than it set aside.
    /// </summary>
    public static byte[] Rebuild(byte[] tex, IReadOnlyList<Cell> cells, IReadOnlyDictionary<(int X, int Y), byte[]> newChunks,
        byte[] world, out byte[] newWorld, out RebuildReport report)
    {
        newWorld = (byte[])world.Clone();
        var table = Cells(world).ToDictionary(c => (c.X, c.Y));
        report = new RebuildReport { OldSize = tex.Length, OldPool = BitConverter.ToInt32(world, 0x60) };
        var output = new MemoryStream(tex.Length + 0x10000);
        var moved = new List<Cell>();
        foreach (var cell in cells.OrderBy(c => c.Offset))
        {
            if (!table.TryGetValue((cell.X, cell.Y), out var entry))
            {
                throw new InvalidDataException("The level and its texture file don't have the same texture cells.");
            }

            byte[] chunk;
            if (newChunks.TryGetValue((cell.X, cell.Y), out var replaced))
            {
                chunk = replaced;
                report.ChunksReplaced++;
            }
            else
            {
                if (cell.Offset < 0 || (long)cell.Offset + cell.Size > tex.Length)
                {
                    throw new InvalidDataException("The texture file is shorter than the level says.");
                }

                chunk = tex.AsSpan(cell.Offset, cell.Size).ToArray();
            }

            // Sector 0 is empty in the stock files; every chunk starts on a sector after it.
            output.SetLength(Math.Max(Sector, (output.Length + Sector - 1) / Sector * Sector));
            output.Position = output.Length;
            var at = (int)output.Position;
            output.Write(chunk, 0, chunk.Length);
            BitConverter.GetBytes(at).CopyTo(newWorld, entry.TableAt);
            BitConverter.GetBytes(chunk.Length).CopyTo(newWorld, entry.TableAt + 4);
            moved.Add(new Cell { X = cell.X, Y = cell.Y, Offset = at, Size = chunk.Length });
        }

        report.NewPool = Math.Max(report.OldPool, PoolNeeded(moved));
        BitConverter.GetBytes(report.NewPool).CopyTo(newWorld, 0x60);
        var result = output.ToArray();
        report.NewSize = result.Length;
        return result;
    }
}
