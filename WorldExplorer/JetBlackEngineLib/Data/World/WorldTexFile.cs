using JetBlackEngineLib.Data.Textures;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JetBlackEngineLib.Data.World;

public class WorldTexFile
{
    private readonly TexEntry[] _entries;

    public EngineVersion EngineVersion { get; }
    public byte[] FileData { get; }
    public string FileName { get; }

    private readonly int[] _backJumpTable = {-1, -16, -17, -15, -2};
    // A texture is decoded once for each look it's drawn with: the same texels
    // come out differently for a shaded piece and a see-through one.
    private readonly Dictionary<(int Offset, WorldTextureLook Look), WriteableBitmap> _texMap = new();

    public WorldTexFile(EngineVersion engineVersion, string filepath)
        : this(engineVersion, File.ReadAllBytes(filepath), Path.GetFileName(filepath))
    {
    }

    /// <summary>
    /// In-memory ctor — used when the texture data lives inside a CLP entry
    /// (BoS) rather than as a loose level texture file (BGDA).
    /// </summary>
    public WorldTexFile(EngineVersion engineVersion, byte[] data, string fileName)
    {
        EngineVersion = engineVersion;
        FileData = data;
        FileName = fileName;

        if (EngineVersion is EngineVersion.ReturnToArms or EngineVersion.JusticeLeagueHeroes)
        {
            _entries = ReadEntries(FileData);
        }
        else
        {
            _entries = Array.Empty<TexEntry>();
        }
    }

    public WriteableBitmap? GetBitmapRTA(WorldElementDataInfo dataInfo)
    {
        foreach (var entry in _entries)
        {
            var _div = entry.CellOffset / 100;
            var _mod = entry.CellOffset % 100;
            if (_mod == dataInfo.TextureMod && _div == dataInfo.TextureDiv)
            {
                return GetBitmap(entry.DirectoryOffset, dataInfo.TextureNumber);
            }
        }

        return null;
    }

    public WriteableBitmap? GetBitmapBGDA(WorldElementDataInfo dataInfo, WorldData worldData,
        WorldTextureLook look = WorldTextureLook.Flat)
    {
        if (worldData.TextureChunkOffsets == null) return null;
        return GetBitmap(
            worldData.TextureChunkOffsets[dataInfo.TextureDiv, dataInfo.TextureMod],
            dataInfo.TextureNumber,
            look
        );
    }

    public WriteableBitmap? GetBitmapRTA(int mod, int div, int textureNumber)
    {
        foreach (var entry in _entries)
        {
            var _div = entry.CellOffset / 100;
            var _mod = entry.CellOffset % 100;
            if (_mod == mod && _div == div)
            {
                return GetBitmap(entry.DirectoryOffset, textureNumber);
            }
        }

        return null;
    }

    /// <summary>
    /// Freezes every decoded bitmap held in the cache. A level decoded on a
    /// worker thread must call this before its textures are used on the UI
    /// thread: a frozen bitmap can be shared across threads, an unfrozen one
    /// stays tied to the thread that created it.
    /// </summary>
    public void FreezeCachedBitmaps()
    {
        foreach (var bitmap in _texMap.Values)
        {
            if (!bitmap.IsFrozen && bitmap.CanFreeze)
            {
                bitmap.Freeze();
            }
        }
    }

    public WriteableBitmap? GetBitmap(int chunkStartOffset, int textureNumber,
        WorldTextureLook look = WorldTextureLook.Flat)
    {
        // textureNumber is the byte offset within the chunk to the descriptor.
        // PS2 BGDA uses stride 0x40 (descriptors at 0x40, 0x80, 0xC0, …);
        // BoS Xbox uses stride 0x38 (descriptors at 0x40, 0x78, 0xB0, 0xE8, …).
        // Both store the byte offset directly in the element's TextureNum.
        var offset = chunkStartOffset + textureNumber;
        if (offset + 0x40 > FileData.Length) return null;
        if (_texMap.TryGetValue((offset, look), out var tex))
        {
            return tex;
        }

        tex = Decode(offset, chunkStartOffset, look);
        if (tex != null)
            _texMap.Add((offset, look), tex);

        return tex;
    }

    public WriteableBitmap? Decode(int offset, int chunkStartOffset, WorldTextureLook look = WorldTextureLook.Flat)
    {
        var pixels = DecodePixels(offset, chunkStartOffset, look, out var width, out var height);
        if (pixels == null) return null;

        WriteableBitmap image = new(width, height, 96, 96, PixelFormats.Bgra32, null);
        image.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
        return image;
    }

    /// <summary>
    /// Decodes a texture to 0xAARRGGBB pixels, row by row, in a picture
    /// <paramref name="width"/> by <paramref name="height"/> (the texture's
    /// size rounded up to whole 16-pixel blocks). Null when there's no
    /// texture at <paramref name="offset"/>.
    /// </summary>
    public int[]? DecodePixels(int offset, int chunkStartOffset, WorldTextureLook look, out int width, out int height)
    {
        width = 0;
        height = 0;

        // Dark Alliance and BoS encode pointers as offsets from the entry in
        // the texture entry table. Return to Arms encodes them as offsets from
        // the current chunk loaded from the disc.
        var deltaOffset = EngineVersion is EngineVersion.DarkAlliance or EngineVersion.BrotherhoodOfSteel
            ? offset : chunkStartOffset;

        // Three descriptor variants observed in BoS atlas chunks:
        //   PS2     (+0x10 != 0): w@+0, h@+2, compressedDataOffset@+0x10. Used by PS2 BoS.
        //   XboxFull(+0x04==0x10C, +0x08 != 0): w@+0, h@+2, offset@+0x08.
        //                          ~15% of Xbox BoS descriptors.
        //   XboxCompact (+0x10==0, +0x08==0, +0x00 != 0): offset@+0x00, w/h
        //                          INHERITED from the most recent XboxFull
        //                          descriptor in the same chunk. ~15% of
        //                          Xbox BoS descriptors. These look like
        //                          mip/LOD aliases sharing dimensions with
        //                          the prior full descriptor.
        var pixelWidth = DataUtil.GetLeUShort(FileData, offset);
        var pixelHeight = DataUtil.GetLeUShort(FileData, offset + 2);
        var d04 = DataUtil.GetLeInt(FileData, offset + 4);
        var header10 = DataUtil.GetLeInt(FileData, offset + 0x10);
        if (header10 == 0)
        {
            var d08 = DataUtil.GetLeInt(FileData, offset + 0x08);
            if (d04 == 0x10C)
            {
                // XboxFull layout
                header10 = d08;
            }
            else if (d04 == 0 && d08 == 0)
            {
                // Possibly XboxCompact: only +0x00 holds the offset.
                // Walk back to find the previous full descriptor to inherit
                // width/height from. Stop at chunkStartOffset (which holds
                // the chunk's u32 numTexturesInChunk).
                header10 = DataUtil.GetLeInt(FileData, offset);
                var prev = offset - 0x40;
                pixelWidth = 0;
                pixelHeight = 0;
                while (prev > chunkStartOffset)
                {
                    if (DataUtil.GetLeInt(FileData, prev + 4) == 0x10C)
                    {
                        pixelWidth = DataUtil.GetLeUShort(FileData, prev);
                        pixelHeight = DataUtil.GetLeUShort(FileData, prev + 2);
                        break;
                    }
                    prev -= 0x40;
                }
                if (pixelWidth == 0 || pixelHeight == 0) return null;
            }
        }
        // Unused for now
        // var compressedDataLen = DataUtil.getLEInt(FileData, offset + 0x14);
        var compressedDataOffset = header10 + deltaOffset;
        if (compressedDataOffset <= 0 || compressedDataOffset >= FileData.Length)
        {
            return null;
        }

        var palOffset = DataUtil.GetLeInt(FileData, compressedDataOffset) + deltaOffset;

        var palette = PalEntry.UnswizzlePalette(PalEntry.ReadPalette(FileData, palOffset, 16, 16));
        var huffValues = DecodeHuff(palOffset + 0xc00);

        var p = compressedDataOffset + 4;

        width = (pixelWidth + 0x0f) & ~0x0f;
        height = (pixelHeight + 0x0f) & ~0x0f;

        // Each palette entry's colour on screen, worked out once.
        var colours = new int[palette.Length];
        for (var i = 0; i < colours.Length; ++i)
        {
            var entry = palette[i];
            colours[i] = look == WorldTextureLook.Flat
                ? entry.Argb()
                : BgdaWorldLight.Argb(entry.R, entry.G, entry.B, entry.A, look, PalEntry.ForceOpaque);
        }

        var image = new int[width * height];

        while (FileData[p] != 0xFF)
        {
            int x0 = FileData[p];
            int y0 = FileData[p + 1];
            int x1 = FileData[p + 2];
            int y1 = FileData[p + 3];
            p += 4;
            for (var yBlock = y0; yBlock <= y1; ++yBlock)
            for (var xBlock = x0; xBlock <= x1; ++xBlock)
            {
                var blockDataStart = DataUtil.GetLeInt(FileData, p) + deltaOffset;
                DecodeBlock(xBlock, yBlock, blockDataStart, palOffset + 0x400, image, width, height, colours, huffValues);
                p += 4;
            }
        }

        return image;
    }

    private void DecodeBlock(int xBlock, int yBlock, int blockDataStart, int table0Start, int[] image,
        int width, int height, int[] colours, HuffVal[] huffValues)
    {
        var tableOffset = table0Start + 0x800;
        var table1Len = DataUtil.GetLeInt(FileData, tableOffset) * 2;
        var table1Start = tableOffset + 4;
        var table2Start = table1Start + table1Len;
        var table3Start = table2Start + 0x48;

        var pix8s = new int[16 * 16];
        var curpix8 = 0;
        var startBit = 0;
        var prevPixel = 0;
        for (var y = 0; y < 16; ++y)
        for (var x = 0; x < 16; ++x)
        {
            var startWordIdx = startBit / 16;
            int word1 = DataUtil.GetLeUShort(FileData, blockDataStart + (startWordIdx * 2));
            int word2 = DataUtil.GetLeUShort(FileData, blockDataStart + (startWordIdx * 2) + 2);
            // if startBit is 0, word == word1
            // if startBit is 1, word is 15 bits of word1 and 1 bit of word2
            var word = (((word1 << 16) | word2) >> (16 - (startBit & 0x0f))) & 0xFFFF;

            var byte1 = (word >> 8) & 0xff;
            var hv = huffValues[byte1];
            int pixCmd;
            if (hv.numBits != 0)
            {
                pixCmd = hv.val;
                startBit += hv.numBits;
            }
            else
            {
                // Must be more than an 8 bit code
                var bit = 9;
                var a = word >> (16 - bit);
                var v = DataUtil.GetLeInt(FileData, table3Start + (bit * 4));
                while (v < a)
                {
                    ++bit;
                    if (bit > 16)
                    {
                        throw new Exception("A decoding error occured");
                    }

                    a = word >> (16 - bit);
                    v = DataUtil.GetLeInt(FileData, table3Start + (bit * 4));
                }

                startBit += bit;
                var val = DataUtil.GetLeInt(FileData, table2Start + (bit * 4));
                var table1Index = a + val;

                pixCmd = DataUtil.GetLeShort(FileData, table1Start + (table1Index * 2));
            }

            int pix8;
            if (pixCmd < 0x100)
            {
                pix8 = pixCmd;
            }
            else if (pixCmd < 0x105)
            {
                var backjump = _backJumpTable[pixCmd - 0x100];
                if (curpix8 + backjump >= 0)
                {
                    pix8 = pix8s[curpix8 + backjump];
                }
                else
                {
                    throw new Exception("Something went wrong");
                }
            }
            else
            {
                var table0Index = pixCmd - 0x105 + (prevPixel * 8);
                pix8 = FileData[table0Start + table0Index] & 0xFF;
            }

            pix8s[curpix8++] = pix8;

            prevPixel = pix8 & 0xFF;
            var xpos = (xBlock * 16) + x;
            var ypos = (yBlock * 16) + y;
            // Malformed chunk data can point past the picture.
            if (xpos < 0 || ypos < 0 || xpos >= width || ypos >= height) continue;
            image[(ypos * width) + xpos] = colours[pix8 & 0xFF];
        }
    }

    private HuffVal[] DecodeHuff(int tableOffset)
    {
        var huffOut = new HuffVal[256];

        var table1Len = DataUtil.GetLeInt(FileData, tableOffset) * 2;
        var table1Start = tableOffset + 4;
        var table2Start = table1Start + table1Len;
        var table3Start = table2Start + 0x48;

        for (var i = 0; i < 256; ++i)
        {
            var bit = 1;
            var a = i >> (8 - bit);
            var v = DataUtil.GetLeInt(FileData, table3Start + (bit * 4));
            while (v < a)
            {
                ++bit;
                if (bit > 8)
                {
                    break;
                }

                a = i >> (8 - bit);
                v = DataUtil.GetLeInt(FileData, table3Start + (bit * 4));
            }

            huffOut[i] = new HuffVal();
            if (bit <= 8)
            {
                var val = DataUtil.GetLeInt(FileData, table2Start + (bit * 4));
                var table1Index = a + val;
                huffOut[i].val = DataUtil.GetLeShort(FileData, table1Start + (table1Index * 2));
                huffOut[i].numBits = (short)bit;
            }
        }

        return huffOut;
    }

    public static TexEntry[] ReadEntries(byte[] fileData)
    {
        List<TexEntry> entries = new();

        DataReader reader = new(fileData);

        // Unknown
        reader.ReadInt32();

        while (true)
        {
            TexEntry entry = new()
            {
                CellOffset = reader.ReadInt32(), DirectoryOffset = reader.ReadInt32(), Size = reader.ReadInt32()
            };

            if (entry.CellOffset < 0)
            {
                break;
            }

            entries.Add(entry);
        }

        return entries.ToArray();
    }

    private class HuffVal
    {
        public short numBits;
        public short val;
    }

    public class TexEntry
    {
        public int CellOffset;
        public int DirectoryOffset;
        public int Size;
    }
}