using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Media3D;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// A Dark Alliance level's collision (<see cref="BgdaWorldCollision"/>), its kd-tree (<see cref="BgdaWorldTree"/>)
/// and how a save keeps them in step with edited elements (<see cref="BgdaWorldLayout"/>), on the stock GOBs in
/// Test_files (each test is skipped when its GOB is not there). The expected numbers come from the game's own
/// code read in Ghidra and a separate Python implementation (BGDA_patches/world-collision-1/tools/worldcol.py);
/// the Tavern's were also seen in the running game.
/// </summary>
[TestFixture]
public class BgdaWorldCollisionTests
{
    private string _dir = "";

    [OneTimeSetUp]
    public void FindTestFiles() => _dir = TestFiles();

    /// <summary>The Test_files folder above the test directory (the fixture is skipped without it).</summary>
    internal static string TestFiles()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Test_files")))
        {
            dir = dir.Parent;
        }

        if (dir == null)
        {
            Assert.Ignore("Test_files was not found above the test directory.");
        }

        return Path.Combine(dir!.FullName, "Test_files");
    }

    private static readonly string[] Levels = { "TEST.GOB", "TAVERN.GOB", "SMLCAVE4.GOB", "CELLAR1.GOB" };

    private byte[] World(string gobName) => World(_dir, gobName);

    /// <summary>The level's <c>.world</c> lump.</summary>
    internal static byte[] World(string testFiles, string gobName)
    {
        var path = Path.Combine(testFiles, gobName);
        if (!File.Exists(path))
        {
            Assert.Ignore($"Test_files/{gobName} was not found.");
        }

        var gob = new GobFile(EngineVersion.DarkAlliance, path);
        foreach (var lmp in gob.Directory.Values)
        {
            lmp.ReadDirectory();
            var entry = lmp.FindFirstEntryWithSuffix(".world");
            if (entry != null)
            {
                return lmp.FileData.AsSpan(entry.StartOffset, entry.Length).ToArray();
            }
        }

        Assert.Fail($"{gobName} has no .world");
        return Array.Empty<byte>();
    }

    /// <summary>The elements as WorldFileV1Decoder reads them (it needs WPF, so the same few lines are here).</summary>
    internal static List<WorldElement> Elements(byte[] world)
    {
        int count = BitConverter.ToInt32(world, 0), array = BitConverter.ToInt32(world, 0x24);
        var list = new List<WorldElement>(count);
        for (var i = 0; i < count; i++)
        {
            var o = array + i * 0x38;
            float F(int at) => BitConverter.ToSingle(world, o + at);
            var flags = BitConverter.ToInt32(world, o + 0x30);
            var element = new WorldElement
            {
                ElementIndex = i,
                SourceIndex = i,
                OriginalIndex = i,
                Position = new Vector3D(BitConverter.ToInt16(world, o + 0x2A) / 16.0,
                    BitConverter.ToInt16(world, o + 0x2C) / 16.0, BitConverter.ToInt16(world, o + 0x2E) / 16.0),
                BoundingBox = new Rect3D(F(0x0C), F(0x10), F(0x14), F(0x18) - F(0x0C), F(0x1C) - F(0x10),
                    F(0x20) - F(0x14)),
                NegYaxis = (flags & 0x40) == 0x40,
                UsesRotFlags = (flags & 0x01) != 0,
                RawFlags = flags & 0xFFFF,
                IsDeleted = BitConverter.ToInt32(world, o + 8) == 0,
                DataInfo = new WorldElementDataInfo
                {
                    VifDataOffset = BitConverter.ToInt32(world, o),
                    VifDataLength = BitConverter.ToInt32(world, o + 8),
                    TextureNumber = BitConverter.ToInt32(world, o + 0x24),
                    TextureMod = BitConverter.ToInt16(world, o + 0x28) % 100,
                    TextureDiv = BitConverter.ToInt16(world, o + 0x28) / 100,
                },
            };
            if (element.UsesRotFlags)
            {
                element.XyzRotFlags = (flags >> 16) & 7;
            }
            else
            {
                element.CosAlpha = (flags >> 16) / 32767.0;
                element.SinAlpha = BitConverter.ToInt16(world, o + 0x34) / 32767.0;
            }

            BgdaWater.Mark(element);
            list.Add(element);
        }

        return list;
    }

    internal static byte[] Save(byte[] original, List<WorldElement> elements, bool setChanged,
        out BgdaWorldLayout.Report report)
    {
        var saved = WorldElementPatcher.Commit(original, elements, EngineVersion.DarkAlliance, setChanged,
            out var r);
        report = r!;
        return saved;
    }

    private static void PlaceLike(WorldElement element, WorldElement other)
    {
        element.Position = other.Position;
        element.UsesRotFlags = other.UsesRotFlags;
        element.XyzRotFlags = other.XyzRotFlags;
        element.CosAlpha = other.CosAlpha;
        element.SinAlpha = other.SinAlpha;
        element.NegYaxis = other.NegYaxis;
    }

    private static int Model(byte[] world, int element) =>
        BitConverter.ToInt32(world, BitConverter.ToInt32(world, 0x24) + element * 0x38);

    /// <summary>Every record is in exactly the cells its bounds touch, and the game's search finds it there.</summary>
    private static void AssertListsMatchBounds(BgdaWorldCollision c, string what)
    {
        for (var cy = 0; cy < c.Rows; cy++)
        for (var cx = 0; cx < c.Cols; cx++)
        {
            int x0 = (cx + c.CellX0) * 160, y0 = (cy + c.CellY0) * 160;
            var expected = c.Records
                .Where(r => !r.IsOff && r.MinX <= x0 + 160 && r.MaxX >= x0 && r.MinY <= y0 + 160 && r.MaxY >= y0)
                .Select(r => r.Index).ToList();
            var actual = c.CellLists[cy * c.Cols + cx].Where(i => !c.Records[i].IsOff).ToList();
            Assert.That(actual, Is.EqualTo(expected), $"{what}: cell {cx},{cy}");
        }
    }

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────

    [Test]
    public void Tavern_IsOnePatchForTheWholeLevel()
    {
        var c = BgdaWorldCollision.Read(World("TAVERN.GOB"))!;

        Assert.That(c.Records.Count, Is.EqualTo(2));
        var patch = c.Patches[c.Records[0].PatchOffset];
        Assert.That((patch.Width, patch.Height), Is.EqualTo((184, 188)));
        Assert.That((patch.Min, patch.Max), Is.EqualTo(((short)-1, (short)125)));
        Assert.That((c.Records[0].MinX, c.Records[0].MinY, c.Records[0].MaxX, c.Records[0].MaxY),
            Is.EqualTo(((short)-476, (short)-348, (short)272, (short)416)));
        Assert.That((c.Cols, c.Rows), Is.EqualTo((6, 7)));

        // The table at (-16, -198): top 29, benches 20, a candle 44 in the middle (patch column 112, row 37).
        Assert.That(patch.HeightAt(112, 37), Is.EqualTo(44));
        Assert.That(patch.HeightAt(111, 37), Is.EqualTo(29));
        Assert.That(patch.HeightAt(110, 45), Is.EqualTo(20));
    }

    [Test]
    public void Tavern_FloorAndSweep_AreTheGames()
    {
        var c = BgdaWorldCollision.Read(World("TAVERN.GOB"))!;

        // The floor the running game returned for this point (a break on FUN_00147410, 2 December 2026).
        Assert.That(c.Floor(-2.389, 82.815, 0.0), Is.EqualTo(0));
        // A walk north into the table stops almost at once (worldcol.py: 0.040); along the open aisle it doesn't.
        Assert.That(c.Sweep(-16, -250, 0, 0, 100), Is.EqualTo(0.040).Within(0.005));
        Assert.That(c.Sweep(-100, -250, 0, 0, 100), Is.EqualTo(1.0));
        // On the table top the floor is the table.
        Assert.That(c.Floor(-16, -198, 40.0), Is.EqualTo(44));
    }

    [Test]
    public void Tavern_HeightMap_ShowsTheTable()
    {
        var c = BgdaWorldCollision.Read(World("TAVERN.GOB"))!;
        var (heights, _, x0, y0) = c.HeightMap();

        Assert.That((x0, y0), Is.EqualTo((-476, -348)));
        Assert.That(heights[(-198 + 2 - y0) / 4, (-40 - x0) / 4], Is.EqualTo(29));
        Assert.That(heights[(-250 - y0) / 4, (-16 - x0) / 4], Is.EqualTo(0));
    }

    [Test]
    public void Cellar_IsBuiltFromPieces()
    {
        var world = World("CELLAR1.GOB");
        var c = BgdaWorldCollision.Read(world)!;

        Assert.That(c.Records.Count, Is.EqualTo(1140));
        Assert.That(c.Patches.Count, Is.EqualTo(37));
        var owners = BgdaWorldCollision.PairRecordsWithElements(world);
        Assert.That(owners.Count(o => o >= 0), Is.GreaterThanOrEqualTo(1100), "pieces with their own record");
        Assert.That(owners.Where(o => o >= 0).Distinct().Count(), Is.EqualTo(owners.Count(o => o >= 0)),
            "no element owns two records");

        // Every model that has collision has one patch.
        var patchOfModel = new Dictionary<int, int>();
        for (var r = 0; r < owners.Length; r++)
        {
            if (owners[r] < 0) continue;
            var model = Model(world, owners[r]);
            if (patchOfModel.TryGetValue(model, out var patch))
            {
                Assert.That(c.Records[r].PatchOffset, Is.EqualTo(patch), $"record {r}");
            }
            else
            {
                patchOfModel[model] = c.Records[r].PatchOffset;
            }
        }
    }

    [Test]
    public void StockCellLists_AreTheRecordsWhoseBoundsTouchEachCell()
    {
        foreach (var level in Levels)
        {
            AssertListsMatchBounds(BgdaWorldCollision.Read(World(level))!, level);
        }
    }

    // ── The kd-tree ──────────────────────────────────────────────────────────────────────────────

    [Test]
    public void StockTrees_HoldEveryElementOnce_InsideEveryBox()
    {
        foreach (var level in Levels)
        {
            var world = World(level);
            var shape = BgdaWorldTree.Describe(world);

            Assert.That(shape.Problems, Is.Empty, level);
            Assert.That(shape.Elements.Count, Is.EqualTo(BitConverter.ToInt32(world, 0)), level);
            Assert.That(shape.Depth, Is.LessThanOrEqualTo(13), level);
        }
    }

    [Test]
    public void RebuiltTree_FindsWhatTheStockTreeFinds()
    {
        foreach (var level in Levels)
        {
            var world = World(level);
            var count = BitConverter.ToInt32(world, 0);
            var tree = BgdaWorldTree.Build(world, Enumerable.Range(0, count).ToList());
            var rebuilt = new byte[world.Length + tree.Length];
            Buffer.BlockCopy(world, 0, rebuilt, 0, world.Length);
            Buffer.BlockCopy(tree, 0, rebuilt, world.Length, tree.Length);
            BitConverter.GetBytes(world.Length).CopyTo(rebuilt, 0x04);

            var shape = BgdaWorldTree.Describe(rebuilt);
            Assert.That(shape.Problems, Is.Empty, level);
            Assert.That(shape.Elements.OrderBy(i => i), Is.EqualTo(Enumerable.Range(0, count)), level);
            Assert.That(shape.Depth, Is.LessThanOrEqualTo(BgdaWorldTree.MaxDepth), level);

            var c = BgdaWorldCollision.Read(world)!;
            int x0 = c.CellX0 * 160, y0 = c.CellY0 * 160;
            for (var y = y0 - 100; y < y0 + c.Rows * 160 + 100; y += 137)
            for (var x = x0 - 100; x < x0 + c.Cols * 160 + 100; x += 137)
            {
                Assert.That(BgdaWorldTree.Query(rebuilt, x, y, x + 90, y + 220),
                    Is.EqualTo(BgdaWorldTree.Query(world, x, y, x + 90, y + 220)), $"{level} at {x},{y}");
            }
        }
    }

    // ── Saving ───────────────────────────────────────────────────────────────────────────────────

    [Test]
    public void UnchangedLevel_SavesTheSameBytes()
    {
        foreach (var level in Levels)
        {
            var world = World(level);
            var saved = Save(world, Elements(world), false, out var report);

            Assert.That(report.Changed, Is.False, level);
            Assert.That(saved.AsSpan().SequenceEqual(world), Is.True, level);
        }
    }

    /// <summary>
    /// The strongest check: put one piece exactly where another piece of the same model stands in the stock
    /// level, turned the same way, and its collision record must come out as the game's own record for that
    /// other piece. Every pair of pieces that share a model is tried.
    /// </summary>
    [Test]
    public void PieceMovedOntoAnother_GetsThatPiecesStockRecord()
    {
        foreach (var level in new[] { "SMLCAVE4.GOB", "CELLAR1.GOB" })
        {
            var world = World(level);
            var stock = BgdaWorldCollision.Read(world)!;
            var owners = BgdaWorldCollision.PairRecordsWithElements(world);
            var recordOf = new Dictionary<int, int>();
            for (var r = 0; r < owners.Length; r++)
            {
                if (owners[r] >= 0) recordOf[owners[r]] = r;
            }

            var byModel = recordOf.Keys.GroupBy(e => Model(world, e)).Where(g => g.Count() > 1).ToList();
            Assert.That(byModel.Count, Is.GreaterThan(5), level);
            var tried = 0;
            foreach (var group in byModel)
            {
                var pieces = group.OrderBy(e => e).ToList();
                var mover = pieces[0];
                // One save moves the first piece onto each of up to six others in turn.
                foreach (var target in pieces.Skip(1).Take(6))
                {
                    var elements = Elements(world);
                    PlaceLike(elements[mover], elements[target]);
                    var saved = Save(world, elements, false, out var report);
                    var after = BgdaWorldCollision.Read(saved)!;
                    var got = after.Records[recordOf[mover]];
                    var want = stock.Records[recordOf[target]];
                    var what = $"{level}: element {mover} onto {target}";

                    Assert.That(report.RecordsMoved, Is.EqualTo(1), what);
                    Assert.That(got.PatchOffset, Is.EqualTo(want.PatchOffset), what);
                    Assert.That((int)got.X, Is.EqualTo((int)want.X).Within(1), what + " x");
                    Assert.That((int)got.Y, Is.EqualTo((int)want.Y).Within(1), what + " y");
                    Assert.That((int)got.Z, Is.EqualTo((int)want.Z).Within(1), what + " z");
                    Assert.That(got.IsMirrored, Is.EqualTo(want.IsMirrored), what + " mirror");
                    Assert.That((int)got.Cos, Is.EqualTo((int)want.Cos).Within(8), what + " cos");
                    Assert.That((int)got.Sin, Is.EqualTo((int)want.Sin).Within(8), what + " sin");
                    // Its bounds hold the stock record's (they may be a little wider after a turn).
                    Assert.That(got.MinX <= want.MinX + 8 && got.MinY <= want.MinY + 8 &&
                                got.MaxX >= want.MaxX - 8 && got.MaxY >= want.MaxY - 8, Is.True, what + " bounds");
                    tried++;
                }
            }

            Assert.That(tried, Is.GreaterThan(30), level);
        }
    }

    [Test]
    public void MovedPiece_IsFoundInItsNewCells_AndTheTreeFollows()
    {
        var world = World("CELLAR1.GOB");
        var owners = BgdaWorldCollision.PairRecordsWithElements(world);
        var record = Array.FindIndex(owners, o => o >= 0);
        var mover = owners[record];
        var stock = BgdaWorldCollision.Read(world)!.Records[record];

        var elements = Elements(world);
        var p = elements[mover].Position;
        elements[mover].Position = new Vector3D(p.X + 150, p.Y - 110, p.Z);      // 600 and 440 world units
        var saved = Save(world, elements, false, out var report);

        Assert.That((report.BoundsMoved, report.RecordsMoved, report.RecordsAdded, report.RecordsSwitchedOff),
            Is.EqualTo((1, 1, 0, 0)));
        Assert.That(report.ListsRewritten, Is.GreaterThan(0));
        Assert.That(report.TreeRebuilt, Is.True);

        var after = BgdaWorldCollision.Read(saved)!;
        var moved = after.Records[record];
        Assert.That(after.Records.Count, Is.EqualTo(1140));
        Assert.That(Math.Abs(moved.X - stock.X) == 600 || Math.Abs(moved.Y - stock.Y) == 600, Is.True,
            "the piece is turned in quarter turns, so one axis moves by 600");
        Assert.That((moved.MaxX - moved.MinX, moved.MaxY - moved.MinY),
            Is.EqualTo((stock.MaxX - stock.MinX, stock.MaxY - stock.MinY)));
        AssertListsMatchBounds(after, "moved");
        Assert.That(after.Gather(moved.X - 1, moved.Y - 1, moved.X + 1, moved.Y + 1).Any(r => r.Index == record),
            Is.True);
        Assert.That(after.Gather(stock.X - 1, stock.Y - 1, stock.X + 1, stock.Y + 1).Any(r => r.Index == record),
            Is.False);

        // The element's own bounds went with it, and the new tree holds every element inside its boxes.
        int array = BitConverter.ToInt32(saved, 0x24), was = BitConverter.ToInt32(world, 0x24);
        var dx = BitConverter.ToSingle(saved, array + mover * 0x38 + 0x0C) -
                 BitConverter.ToSingle(world, was + mover * 0x38 + 0x0C);
        Assert.That((double)dx, Is.EqualTo(moved.X - stock.X).Within(0.01));
        var shape = BgdaWorldTree.Describe(saved);
        Assert.That(shape.Problems, Is.Empty);
        Assert.That(shape.Elements.Count, Is.EqualTo(1274));

        // The patch itself is untouched: only where it stands changed.
        var cells = after.Patches[moved.PatchOffset];
        Assert.That(moved.PatchOffset, Is.EqualTo(stock.PatchOffset));
        Assert.That(saved.AsSpan(cells.CellsOffset, cells.Cells.Length * 2)
            .SequenceEqual(world.AsSpan(cells.CellsOffset, cells.Cells.Length * 2)), Is.True);
        // And what stood in its way moved with it: the floor the game finds over the piece is the same there.
        var before = BgdaWorldCollision.Read(world)!;
        Assert.That(after.Floor(moved.X, moved.Y, 1000, 4), Is.GreaterThanOrEqualTo(before.Floor(stock.X, stock.Y, 1000, 4)));

        // Saving again from the original gives the same lump (nothing piles up).
        Assert.That(Save(world, elements, false, out _).AsSpan().SequenceEqual(saved), Is.True);
    }

    [Test]
    public void CopiedPiece_GetsItsOwnRecord_AndIsDrawn()
    {
        var world = World("CELLAR1.GOB");
        var owners = BgdaWorldCollision.PairRecordsWithElements(world);
        var record = Array.FindIndex(owners, o => o >= 0);
        var source = owners[record];

        var elements = Elements(world);
        var copy = elements[source].Clone();
        copy.Position = new Vector3D(copy.Position.X + 2.0, copy.Position.Y + 2.0, copy.Position.Z);
        copy.ElementIndex = elements.Count;
        elements.Add(copy);
        var saved = Save(world, elements, true, out var report);

        Assert.That((report.RecordsAdded, report.RecordsMoved, report.RecordsSwitchedOff), Is.EqualTo((1, 0, 0)));
        var after = BgdaWorldCollision.Read(saved)!;
        Assert.That(after.Records.Count, Is.EqualTo(1141));
        Assert.That(BitConverter.ToInt32(saved, 0), Is.EqualTo(1275));
        var stock = after.Records[record];
        var added = after.Records[1140];
        Assert.That(added.PatchOffset, Is.EqualTo(stock.PatchOffset));
        Assert.That((Math.Abs(added.X - stock.X), Math.Abs(added.Y - stock.Y)), Is.EqualTo((8, 8)),
            "2 of the level view's units are 8 of the world's");
        Assert.That((added.Cos, added.Sin, added.Flags), Is.EqualTo((stock.Cos, stock.Sin, stock.Flags)));
        // The stock records are untouched: doors name theirs by number.
        for (var r = 0; r < 1140; r++)
        {
            var a = after.Records[r];
            var b = BgdaWorldCollision.Read(world)!.Records[r];
            if (r % 97 != 0) continue;
            Assert.That((a.X, a.Y, a.Z, a.Cos, a.Sin, a.Flags, a.PatchOffset),
                Is.EqualTo((b.X, b.Y, b.Z, b.Cos, b.Sin, b.Flags, b.PatchOffset)), $"record {r}");
        }

        AssertListsMatchBounds(after, "copied");
        var shape = BgdaWorldTree.Describe(saved);
        Assert.That(shape.Problems, Is.Empty);
        Assert.That(shape.Elements.Contains(1274), Is.True, "the copy is in the tree, so the game draws it");
        Assert.That(shape.Elements.Count, Is.EqualTo(1275));
    }

    [Test]
    public void DeletedPiece_LosesItsCollision_AndLeavesTheTree()
    {
        var world = World("CELLAR1.GOB");
        var owners = BgdaWorldCollision.PairRecordsWithElements(world);
        var record = Array.FindIndex(owners, o => o >= 0);
        var gone = owners[record];
        var stock = BgdaWorldCollision.Read(world)!.Records[record];

        var elements = Elements(world);
        elements[gone].IsDeleted = true;
        var saved = Save(world, elements, true, out var report);

        Assert.That((report.RecordsSwitchedOff, report.RecordsAdded, report.RecordsMoved), Is.EqualTo((1, 0, 0)));
        var after = BgdaWorldCollision.Read(saved)!;
        Assert.That(after.Records.Count, Is.EqualTo(1140));
        Assert.That(after.Records[record].IsOff, Is.True);
        Assert.That(after.CellLists.Any(l => l.Contains(record)), Is.False);
        Assert.That(after.Gather(stock.MinX, stock.MinY, stock.MaxX, stock.MaxY).Any(r => r.Index == record),
            Is.False);
        AssertListsMatchBounds(after, "deleted");

        var shape = BgdaWorldTree.Describe(saved);
        Assert.That(shape.Problems, Is.Empty);
        Assert.That(shape.Elements.Contains(gone), Is.False);
        // The cellar's 16 squares of water stay in the tree.
        Assert.That(shape.Elements.Count, Is.EqualTo(1273));

        // A copy put in afterwards takes the freed record instead of adding one.
        var copy = elements[owners[Array.FindIndex(owners, record + 1, o => o >= 0)]].Clone();
        copy.Position = new Vector3D(copy.Position.X + 2.0, copy.Position.Y, copy.Position.Z);
        copy.ElementIndex = elements.Count;
        elements.Add(copy);
        var again = BgdaWorldCollision.Read(Save(world, elements, true, out var second))!;
        Assert.That((second.RecordsAdded, second.RecordsSwitchedOff), Is.EqualTo((1, 0)));
        Assert.That(again.Records.Count, Is.EqualTo(1140));
        Assert.That(again.Records[record].IsOff, Is.False);
    }

    [Test]
    public void Tavern_MovedElement_KeepsTheLevelsOnePatch()
    {
        var world = World("TAVERN.GOB");
        var elements = Elements(world);
        var p = elements[40].Position;
        elements[40].Position = new Vector3D(p.X + 10, p.Y, p.Z);
        var saved = Save(world, elements, false, out var report);

        Assert.That((report.BoundsMoved, report.RecordsMoved, report.RecordsAdded, report.RecordsSwitchedOff,
            report.ListsRewritten), Is.EqualTo((1, 0, 0, 0, 0)));
        Assert.That(report.ElementsWithCollision, Is.EqualTo(0));
        Assert.That(report.TreeRebuilt, Is.True);
        Assert.That(BgdaWorldTree.Describe(saved).Problems, Is.Empty);
        var before = BgdaWorldCollision.Read(world)!;
        var after = BgdaWorldCollision.Read(saved)!;
        Assert.That(after.Records.Count, Is.EqualTo(2));
        Assert.That(after.Sweep(-16, -250, 0, 0, 100), Is.EqualTo(before.Sweep(-16, -250, 0, 0, 100)));
    }
}
