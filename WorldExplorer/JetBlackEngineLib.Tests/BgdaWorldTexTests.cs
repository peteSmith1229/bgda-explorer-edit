using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Reading and writing a Dark Alliance level's <c>.tex</c> file (<see cref="BgdaWorldTex"/>,
/// <see cref="BgdaWorldTexEdits"/>), on the stock CELLAR1.GOB and CELLAR1.TEX in Test_files (skipped when they
/// are not there).
/// </summary>
[TestFixture]
public class BgdaWorldTexTests
{
    private byte[] _world = Array.Empty<byte>();
    private byte[] _tex = Array.Empty<byte>();
    private List<WorldElement> _elements = new();
    private List<BgdaWorldTex.Cell> _cells = new();

    [OneTimeSetUp]
    public void ReadCellar()
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        var texPath = Path.Combine(dir, "CELLAR1.TEX");
        if (!File.Exists(texPath)) Assert.Ignore("CELLAR1.TEX is not in Test_files.");
        _world = BgdaWorldCollisionTests.World(dir, "CELLAR1.GOB");
        _tex = File.ReadAllBytes(texPath);
        _elements = BgdaWorldCollisionTests.Elements(_world);
        _cells = BgdaWorldTex.Cells(_world);
    }

    private byte[] ChunkOf(int element) => new BgdaWorldTexEdits(_tex, _world).Chunk(_elements[element].DataInfo!)!;

    private static List<byte[]> Pictures(byte[] chunk)
    {
        var parsed = BgdaWorldTex.Parse(chunk);
        return parsed.Textures.Select(t => BgdaWorldTex.Picture(parsed, t, out _)).ToList();
    }

    private static int Distance(byte[] a, byte[] b, int pixel)
    {
        var sum = 0;
        for (var c = 0; c < 4; c++)
        {
            var d = (a[(pixel * 4) + c] - b[(pixel * 4) + c]) * (c == 3 ? 2 : 1);
            sum += d * d;
        }

        return sum;
    }

    /// <summary>The picture, with a 40 x 40 patch given the lightest alpha found in it: a shadow painted out.</summary>
    private static byte[] Lightened(BgdaWorldTexEdits.TexturePicture picture, out HashSet<int> patch)
    {
        var rgba = (byte[])picture.Rgba.Clone();
        patch = new HashSet<int>();
        byte lightest = 255;
        for (var y = 16; y < 56; y++)
        for (var x = 16; x < 56; x++)
        {
            patch.Add((y * picture.Width) + x);
            if (picture.Has[(y * picture.Width) + x]) lightest = Math.Min(lightest, rgba[(((y * picture.Width) + x) * 4) + 3]);
        }

        foreach (var pixel in patch) rgba[(pixel * 4) + 3] = lightest;
        return rgba;
    }

    [Test]
    public void StockChunks_AreAccountedForByteForByte()
    {
        Assert.That(_cells.Count, Is.EqualTo(80));
        foreach (var cell in _cells)
        {
            var problem = BgdaWorldTex.Verify(_tex.AsSpan(cell.Offset, cell.Size).ToArray());
            Assert.That(problem == null, Is.True, $"cell {cell.X},{cell.Y}: {problem}");
        }

        // Counted separately in Python: the level's 80 chunks hold 582 textures.
        Assert.That(_cells.Sum(c => BgdaWorldTex.Parse(_tex.AsSpan(c.Offset, c.Size).ToArray()).Textures.Count), Is.EqualTo(582));
    }

    [Test]
    public void StockFile_IsWrittenBackAsItWas()
    {
        var rebuilt = BgdaWorldTex.Rebuild(_tex, _cells, new Dictionary<(int, int), byte[]>(), _world, out var world, out var report);
        Assert.That(rebuilt.AsSpan().SequenceEqual(_tex), Is.True);
        Assert.That(world.AsSpan().SequenceEqual(_world), Is.True);
        Assert.That(report.NewPool, Is.EqualTo(65));
        Assert.That(BgdaWorldTex.PoolNeeded(_cells), Is.EqualTo(65), "the stock level sets aside exactly what its worst neighbourhood needs");
    }

    /// <summary>The table runs from the first cell's number to the last's, so a cell past the last one's column is in it too.</summary>
    [TestCase("TOWN", 25, 3)]
    [TestCase("CUTTOWN", 17, 2)]
    public void CellsPastTheLastColumn_AreInTheTable_AndKept(string level, int cells, int past)
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        var texPath = Path.Combine(dir, level + ".TEX");
        if (!File.Exists(texPath)) Assert.Ignore($"{level}.TEX is not in Test_files.");
        var world = BgdaWorldCollisionTests.World(dir, level + ".GOB");
        var tex = File.ReadAllBytes(texPath);
        var all = BgdaWorldTex.Cells(world);
        Assert.That(all.Count, Is.EqualTo(cells));
        Assert.That(all.Count(c => c.X > BitConverter.ToInt32(world, 0x5C) % 100), Is.EqualTo(past));

        var rebuilt = BgdaWorldTex.Rebuild(tex, all, new Dictionary<(int, int), byte[]>(), world, out var newWorld, out _);
        Assert.That(rebuilt.AsSpan().SequenceEqual(tex), Is.True);
        Assert.That(newWorld.AsSpan().SequenceEqual(world), Is.True);
    }

    [Test]
    public void SamePicture_ChangesNothing()
    {
        var edits = new BgdaWorldTexEdits(_tex, _world);
        foreach (var element in new[] { 0, 1, 200, 600 })
        {
            var info = _elements[element].DataInfo!;
            var picture = edits.Picture(info)!;
            var result = edits.Import(info, picture.Rgba);
            Assert.That(result.Unchanged, Is.True, $"element {element}");
            Assert.That(result.Report.BlocksChanged, Is.EqualTo(0));
            Assert.That(result.Report.KeptPaletteBlock, Is.True);
        }

        Assert.That(edits.Any, Is.False);
    }

    [Test]
    public void LightenedPatch_ChangesOnlyItsBlocks()
    {
        var edits = new BgdaWorldTexEdits(_tex, _world);
        var info = _elements[0].DataInfo!;
        var before = ChunkOf(0);
        var picture = edits.Picture(info)!;
        Assert.That((picture.TextureWidth, picture.TextureHeight, picture.Width, picture.Height), Is.EqualTo((232, 123, 240, 128)));

        var result = edits.Import(info, Lightened(picture, out var patch));
        var after = edits.Chunk(info)!;
        Assert.That(result.Unchanged, Is.False);
        Assert.That(result.Report.KeptPaletteBlock, Is.True, "this texture's palette has the lighter colours");
        Assert.That(result.Report.BlocksChanged, Is.EqualTo(9), "a 40 x 40 patch from 16,16 touches 3 x 3 blocks");
        Assert.That(result.Report.Error, Is.LessThanOrEqualTo(4.0));
        Assert.That(BgdaWorldTex.Verify(after) == null, Is.True, BgdaWorldTex.Verify(after));

        // Every other texture of the chunk reads as it did; this one changed only inside the patch.
        var index = BgdaWorldTex.Parse(before).Textures.FindIndex(t => t.Number == info.TextureNumber);
        List<byte[]> was = Pictures(before), now = Pictures(after);
        for (var t = 0; t < was.Count; t++)
        {
            if (t != index) Assert.That(now[t].AsSpan().SequenceEqual(was[t]), Is.True, $"texture {t}");
        }

        long alphaWas = 0, alphaNow = 0;
        for (var pixel = 0; pixel < picture.Has.Length; pixel++)
        {
            if (!picture.Has[pixel]) continue;
            if (patch.Contains(pixel))
            {
                alphaWas += was[index][(pixel * 4) + 3];
                alphaNow += now[index][(pixel * 4) + 3];
            }
            else if (Distance(was[index], now[index], pixel) != 0)
            {
                Assert.Fail($"pixel {pixel} outside the patch changed");
            }
        }

        Assert.That(alphaNow < alphaWas, Is.True, "the patch is lighter");
    }

    [Test]
    public void NewPicture_GetsAPaletteOfItsOwn()
    {
        var info = _elements[0].DataInfo!;
        var before = ChunkOf(0);
        var parsed = BgdaWorldTex.Parse(before);
        var texture = parsed.Find(info.TextureNumber)!;
        int width = texture.PictureWidth, height = texture.PictureHeight;

        // Far more colours than a palette holds.
        var many = new byte[width * height * 4];
        var random = new Random(5);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var o = ((y * width) + x) * 4;
            many[o] = (byte)(x * 255 / width);
            many[o + 1] = (byte)(y * 255 / height);
            many[o + 2] = (byte)(((x + y) * 127 / (width + height)) + random.Next(8));
            many[o + 3] = (byte)(x * 64 / width);
        }

        var after = BgdaWorldTex.Replace(before, info.TextureNumber, many, out var report);
        Assert.That(report.KeptColours, Is.False);
        Assert.That(report.KeptPaletteBlock, Is.False);
        Assert.That(report.Error, Is.LessThanOrEqualTo(10.0), "256 colours for some 30,000");
        Assert.That(BgdaWorldTex.Verify(after) == null, Is.True, BgdaWorldTex.Verify(after));
        var index = parsed.Textures.IndexOf(texture);
        List<byte[]> was = Pictures(before), now = Pictures(after);
        for (var t = 0; t < was.Count; t++)
        {
            if (t != index) Assert.That(now[t].AsSpan().SequenceEqual(was[t]), Is.True, $"texture {t}");
        }

        BgdaWorldTex.Picture(parsed, texture, out var has);
        double squares = 0;
        var pixels = 0;
        for (var pixel = 0; pixel < has.Length; pixel++)
        {
            if (!has[pixel]) continue;
            squares += Distance(many, now[index], pixel);
            pixels++;
        }

        Assert.That(Math.Sqrt(squares / pixels), Is.EqualTo(report.Error).Within(0.01), "the report's error is what reading it back gives");
        AssertShownAs(after, info.TextureNumber, now[index], has);

        // A picture of a few colours none of which the texture has comes back exactly; alpha past 0x80 is 0x80.
        var few = new byte[width * height * 4];
        for (var pixel = 0; pixel < width * height; pixel++)
        {
            var check = ((pixel % width / 8) + (pixel / width / 8)) % 3;
            new byte[] { (byte)(check * 120), 250, (byte)(13 + check), (byte)(check == 2 ? 200 : check * 7) }.CopyTo(few, pixel * 4);
        }

        var exact = BgdaWorldTex.Replace(before, info.TextureNumber, few, out var fewReport);
        Assert.That(fewReport.Error, Is.EqualTo(0.0));
        var read = Pictures(exact)[index];
        for (var pixel = 0; pixel < has.Length; pixel++)
        {
            if (!has[pixel]) continue;
            few[(pixel * 4) + 3] = Math.Min(few[(pixel * 4) + 3], (byte)0x80);
            if (Distance(few, read, pixel) != 0) Assert.Fail($"pixel {pixel} didn't come back");
        }

        AssertShownAs(exact, info.TextureNumber, read, has);
    }

    /// <summary>
    /// WorldExplorer's older decoder, written from the game's files rather than with this writer, must read a
    /// chunk's texture as the same colours (a chunk reads as a small file of its own).
    /// </summary>
    private static void AssertShownAs(byte[] chunk, int textureNumber, byte[] rgba, bool[] has)
    {
        var wasOpaque = PalEntry.ForceOpaque;
        try
        {
            PalEntry.ForceOpaque = true;
            var shown = new WorldTexFile(EngineVersion.DarkAlliance, chunk, "chunk")
                .DecodePixels(textureNumber, 0, WorldTextureLook.Flat, out _, out _)!;
            for (var pixel = 0; pixel < shown.Length; pixel++)
            {
                if (!has[pixel]) continue;
                var colour = (rgba[pixel * 4] << 16) | (rgba[(pixel * 4) + 1] << 8) | rgba[(pixel * 4) + 2];
                if ((shown[pixel] & 0xFFFFFF) != colour) Assert.Fail($"pixel {pixel} is shown as another colour");
            }
        }
        finally
        {
            PalEntry.ForceOpaque = wasOpaque;
        }
    }

    [Test]
    public void OwnEncoding_ReadsTheSame_AndIsNoBigger()
    {
        foreach (var element in new[] { 0, 1, 200, 600 })
        {
            var before = ChunkOf(element);
            var again = BgdaWorldTex.Reencode(before, _elements[element].DataInfo!.TextureNumber, out var oldBits, out var newBits);
            Assert.That(Pictures(again).Zip(Pictures(before), (a, b) => a.AsSpan().SequenceEqual(b)).All(same => same), Is.True);
            Assert.That(BgdaWorldTex.Verify(again) == null, Is.True);
            Assert.That(newBits <= oldBits * 1.02, Is.True, $"element {element}: {newBits} bits against the stock {oldBits}");
        }
    }

    [Test]
    public void Save_WritesAPairThatReadsBack()
    {
        var edits = new BgdaWorldTexEdits(_tex, _world);
        var info = _elements[600].DataInfo!;
        var picture = edits.Picture(info)!;
        var result = edits.Import(info, Lightened(picture, out _));
        Assert.That(edits.Any, Is.True);
        var cell = BgdaWorldTex.CellOf(_cells, info)!;

        var tex = edits.Save(_world, out var world, out var report);
        Assert.That(report.ChunksReplaced, Is.EqualTo(1));
        Assert.That(report.NewPool, Is.EqualTo(result.PoolAfter));
        Assert.That(report.NewPool, Is.GreaterThanOrEqualTo(65));

        // The level differs only in its texture table and the pool count.
        int table = BitConverter.ToInt32(_world, 0x64), tableEnd = _cells.Max(c => c.TableAt) + 8;
        for (var i = 0; i < world.Length; i++)
        {
            if (world[i] != _world[i] && !(i >= table && i < tableEnd) && !(i >= 0x60 && i < 0x64)) Assert.Fail($"level byte 0x{i:X} changed");
        }

        var cells = BgdaWorldTex.Cells(world);
        Assert.That(cells.Count, Is.EqualTo(_cells.Count));
        Assert.That(cells.Max(c => c.Offset + c.Size), Is.EqualTo(tex.Length));
        foreach (var now in cells)
        {
            var was = _cells.First(c => c.X == now.X && c.Y == now.Y);
            Assert.That(now.Offset % BgdaWorldTex.Sector, Is.EqualTo(0));
            var bytes = tex.AsSpan(now.Offset, now.Size);
            var expected = was == cell ? edits.Chunk(info)! : _tex.AsSpan(was.Offset, was.Size).ToArray();
            Assert.That(bytes.SequenceEqual(expected), Is.True, $"cell {now.X},{now.Y}");
        }

        // WorldExplorer's own decoder reads the new file through the new table as the picture that went in.
        var wasOpaque = PalEntry.ForceOpaque;
        try
        {
            PalEntry.ForceOpaque = true;
            var moved = BgdaWorldTex.CellOf(cells, info)!;
            var shown = new WorldTexFile(EngineVersion.DarkAlliance, tex, "CELLAR1.TEX")
                .DecodePixels(moved.Offset + info.TextureNumber, moved.Offset, WorldTextureLook.Flat, out var width, out var height)!;
            var now = new BgdaWorldTexEdits(tex, world).Picture(info)!;
            Assert.That((width, height), Is.EqualTo((now.Width, now.Height)));
            for (var pixel = 0; pixel < shown.Length; pixel++)
            {
                if (!now.Has[pixel]) continue;
                var colour = (now.Rgba[pixel * 4] << 16) | (now.Rgba[(pixel * 4) + 1] << 8) | now.Rgba[(pixel * 4) + 2];
                if ((shown[pixel] & 0xFFFFFF) != colour) Assert.Fail($"pixel {pixel} is shown as another colour");
            }
        }
        finally
        {
            PalEntry.ForceOpaque = wasOpaque;
        }

        // Undo: putting an earlier set of chunks back is the whole of it.
        edits.Chunks = new Dictionary<(int X, int Y), byte[]>();
        Assert.That(edits.Save(_world, out world, out _).AsSpan().SequenceEqual(_tex), Is.True);
        Assert.That(world.AsSpan().SequenceEqual(_world), Is.True);
    }

    [Test]
    public void Pool_IsTheWorstNeighbourhood()
    {
        BgdaWorldTex.Cell At(int x, int y, int size) => new() { X = x, Y = y, Size = size };
        var cells = new List<BgdaWorldTex.Cell> { At(50, 50, 0x20000), At(51, 50, 0x20001), At(52, 50, 64), At(54, 50, 0x60000) };
        // 51,50 sees 1 + 2 + 1; 54,50 stands alone with 3.
        Assert.That(BgdaWorldTex.PoolNeeded(cells), Is.EqualTo(4));
        cells.Add(At(53, 51, 0x40000));
        Assert.That(BgdaWorldTex.PoolNeeded(cells), Is.EqualTo(6), "53,51 sees 52,50 and 54,50");
    }

    [Test]
    public void Light_IsAlphaTurnedRound_AndComesBack()
    {
        Assert.That(BgdaWorldTexEdits.LightFromAlpha(0), Is.EqualTo(255));
        Assert.That(BgdaWorldTexEdits.LightFromAlpha(0x80), Is.EqualTo(0));
        Assert.That(BgdaWorldTexEdits.LightFromAlpha(0xFF), Is.EqualTo(0));
        for (var alpha = 0; alpha <= 0x80; alpha++)
        {
            Assert.That(BgdaWorldTexEdits.AlphaFromLight(BgdaWorldTexEdits.LightFromAlpha((byte)alpha)), Is.EqualTo(alpha));
        }
    }
}
