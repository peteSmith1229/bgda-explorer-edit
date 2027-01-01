using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Media3D;
using static JetBlackEngineLib.Tests.BgdaWorldCollisionTests;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The water of an opened level (<see cref="BgdaWater"/>), how it is saved when it is changed, and its colour
/// (<see cref="BgdaWaterLook"/>), on the stock GOBs in Test_files (a level whose GOB isn't there is left out).
/// </summary>
[TestFixture]
public class BgdaWaterTests
{
    private string _dir = "";

    [OneTimeSetUp]
    public void FindTestFiles() => _dir = TestFiles();

    /// <summary>The stock levels with water, and how many squares each has.</summary>
    private static readonly (string Level, int Squares)[] Levels =
    {
        ("BOG1", 753), ("BURNEYE1", 68), ("BURNEYE4", 119), ("BURNFRST", 27), ("CELLAR1", 16), ("CHAPEL", 143),
        ("CHEKEEP1", 735), ("CHEKEEP2", 78), ("CHELIMB1", 655), ("CUTTOWN", 16), ("ICECAVE1", 83), ("ICECAVE2", 200),
        ("MINE2", 9), ("MINE3", 167), ("SEWER1", 243), ("SEWER2", 272), ("SHELLS1", 17), ("SWAMP1", 1010),
        ("SWAMP2", 3037), ("TEMPLE1", 218), ("THIEVES2", 34), ("TOWER4", 16), ("TOWERB", 404), ("TOWN", 16),
    };

    private IEnumerable<(string Level, int Squares, byte[] World)> Present()
    {
        var any = false;
        foreach (var (level, squares) in Levels)
        {
            if (!File.Exists(Path.Combine(_dir, level + ".GOB"))) continue;
            any = true;
            yield return (level, squares, World(_dir, level + ".GOB"));
        }

        if (!any) Assert.Ignore("None of the levels with water is in Test_files.");
    }

    private static List<WorldElement> WaterIn(IEnumerable<WorldElement> elements) => elements.Where(e => e.IsWater && !e.IsDeleted).ToList();

    private static int Field(byte[] world, int element, int at) =>
        BitConverter.ToInt32(world, BitConverter.ToInt32(world, 0x24) + (element * 0x38) + at);

    private static float Number(byte[] world, int element, int at) => BitConverter.Int32BitsToSingle(Field(world, element, at));

    /// <summary>A square's record: south, north, west, east, then the mask of where it moves.</summary>
    private static (short[] Beside, byte[] Moves) Record(byte[] world, int element)
    {
        var at = Field(world, element, 0);
        return (Enumerable.Range(0, 4).Select(k => BitConverter.ToInt16(world, at + (k * 2))).ToArray(), world.AsSpan(at + 0x10, 128).ToArray());
    }

    /// <summary>What must hold of any lump saved: the tree is sound, and no square names a piece that isn't water beside it.</summary>
    private static void AssertSound(byte[] world, string what)
    {
        var shape = BgdaWorldTree.Describe(world);
        Assert.That(shape.Problems, Is.Empty, what);
        var elements = Elements(world);
        var inTree = new HashSet<int>(shape.Elements);
        var reached = new HashSet<int>(WaterTheGameFinds(world));
        var records = new HashSet<int>();
        foreach (var square in WaterIn(elements))
        {
            var i = square.ElementIndex;
            Assert.That(inTree.Contains(i), Is.True, $"{what}: water {i} is in the tree");
            Assert.That(reached.Contains(i), Is.True, $"{what}: the game finds water {i}, so that it can ripple");
            Assert.That(records.Add(Field(world, i, 0)), Is.True, $"{what}: water {i} has a record of its own");
            foreach (var n in Record(world, i).Beside)
                Assert.That(n == -1 || (n >= 0 && n < elements.Count && elements[n].IsWater && !elements[n].IsDeleted), Is.True, $"{what}: water {i} names {n}");
        }

        BgdaWorldParts.Read(world);     // Build Area opens it
    }

    /// <summary>A copy of a lump whose tree doesn't say where there is water, as WorldExplorer used to write it.</summary>
    internal static byte[] WithoutWaterMarks(byte[] world, out int cleared)
    {
        var copy = (byte[])world.Clone();
        var n = 0;
        foreach (var node in Nodes(world))
        {
            var head = BitConverter.ToUInt16(world, node);
            if ((head & 0x4000) == 0) continue;
            BitConverter.GetBytes((ushort)(head & ~0x4000)).CopyTo(copy, node);
            n++;
        }

        cleared = n;
        return copy;
    }

    private static List<int> Nodes(byte[] world)
    {
        var nodes = new List<int>();
        var open = new Stack<int>();
        open.Push(BitConverter.ToInt32(world, 4));
        while (open.Count > 0)
        {
            var at = open.Pop();
            if ((BitConverter.ToUInt16(world, at) & 0x8000) == 0) continue;
            nodes.Add(at);
            open.Push(at + 12);
            open.Push(at + 10 + (BitConverter.ToInt16(world, at + 10) * 2));
        }

        return nodes;
    }

    /// <summary>The water the game can find: it goes down only the nodes that say there is some below (FUN_0014c050).</summary>
    private static List<int> WaterTheGameFinds(byte[] world)
    {
        var found = new List<int>();
        var open = new Stack<int>();
        open.Push(BitConverter.ToInt32(world, 4));
        while (open.Count > 0)
        {
            var at = open.Pop();
            var head = BitConverter.ToUInt16(world, at);
            if ((head & 0x8000) == 0)
            {
                for (var k = 1; k <= head; k++)
                {
                    var i = BitConverter.ToUInt16(world, at + (k * 2));
                    if ((Field(world, i, 0x30) & 0x80) != 0) found.Add(i);
                }
            }
            else if ((head & 0x4000) != 0)
            {
                open.Push(at + 12);
                open.Push(at + 10 + (BitConverter.ToInt16(world, at + 10) * 2));
            }
        }

        return found.OrderBy(i => i).ToList();
    }

    private static WorldElement Copy(List<WorldElement> elements, WorldElement of, Vector3D step)
    {
        var copy = of.Clone();
        BgdaWater.Move(copy, step);
        copy.ElementIndex = elements.Count;
        elements.Add(copy);
        return copy;
    }

    // ── What the tree says of water ──────────────────────────────────────────────────────────────

    [Test]
    public void StockTrees_SayWhereTheWaterIs()
    {
        foreach (var (level, squares, world) in Present())
        {
            Assert.That(WaterTheGameFinds(world), Has.Count.EqualTo(squares), level);
            Assert.That(BgdaWorldTree.Describe(world).Problems, Is.Empty, level);      // six of these split some nodes by height
            var copy = (byte[])world.Clone();
            Assert.That(BgdaWorldTree.MarkWater(copy), Is.Zero, level);
            Assert.That(copy, Is.EqualTo(world), level);
        }
    }

    [Test]
    public void ATreeThatDoesNotSay_IsReported_AndPutRight()
    {
        foreach (var (level, _, world) in Present())
        {
            var old = WithoutWaterMarks(world, out var cleared);
            Assert.That(cleared, Is.GreaterThan(0), level);
            Assert.That(WaterTheGameFinds(old), Is.Empty, level);
            var shape = BgdaWorldTree.Describe(old);
            Assert.That((shape.NodesMissingWater, shape.NodesWithoutWater, shape.Problems.Count), Is.EqualTo((cleared, 0, 1)), level);

            // the next save of such a level marks it, even one that leaves the tree as it is
            var saved = WorldElementPatcher.Commit(old, Elements(old), EngineVersion.DarkAlliance, false, out var report);
            Assert.That((report!.TreeRebuilt, report.TreeNodesMarked), Is.EqualTo((false, cleared)), level);
            Assert.That(saved, Is.EqualTo(world), level);
        }
    }

    [Test]
    public void ATreeThatSaysThereIsWaterWhereThereIsNone_IsReported_AndPutRight()
    {
        foreach (var (level, _, world) in Present())
        {
            var wrong = (byte[])world.Clone();
            var dry = Nodes(world).Where(n => (BitConverter.ToUInt16(world, n) & 0x4000) == 0).ToList();
            foreach (var n in dry) BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(world, n) | 0x4000)).CopyTo(wrong, n);
            Assert.That(BgdaWorldTree.Describe(wrong).NodesWithoutWater, Is.EqualTo(dry.Count), level);
            Assert.That(BgdaWorldTree.MarkWater(wrong), Is.EqualTo(dry.Count), level);
            Assert.That(wrong, Is.EqualTo(world), level);
        }
    }

    [Test]
    public void ALevelWrittenAnew_SaysWhereTheWaterIs()
    {
        foreach (var (level, squares, world) in Present())
        {
            var written = BgdaWorldParts.Read(world).Write();       // as Build Area does
            Assert.That(WaterTheGameFinds(written), Has.Count.EqualTo(squares), level);
            var shape = BgdaWorldTree.Describe(written);
            Assert.That(shape.Problems, Is.Empty, level);
        }
    }

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────

    [Test]
    public void EveryLevelsWaterIsRead_AndNothingElseIsWater()
    {
        foreach (var (level, squares, world) in Present())
        {
            var elements = Elements(world);
            Assert.That(WaterIn(elements).Count, Is.EqualTo(squares), level);
            foreach (var square in WaterIn(elements))
            {
                Assert.That(square.DataInfo, Is.Null, level);
                // The sheet is square: the game goes by the bounds' width alone, though 55 stock squares aren't quite as deep.
                var sheet = BgdaWater.Sheet(square);
                Assert.That(sheet.SizeX, Is.InRange(5, 64), level);
                Assert.That((sheet.SizeY, sheet.SizeZ), Is.EqualTo((sheet.SizeX, 0.0)), level);
                if (level is "MINE2" or "TOWER4") continue;     // a mine's puddles lie 1.6 units off, and the forge's position is a corner
                var b = square.BoundingBox;
                Assert.That((b.X + (b.SizeX / 2)) / 4, Is.EqualTo(square.Position.X).Within(0.1), level);
                Assert.That((b.Y + (b.SizeY / 2)) / 4, Is.EqualTo(square.Position.Y).Within(0.1), level);
            }

            // Pieces that stand for a model of another archive have no mesh either, and stay out of sight as they did.
            Assert.That(elements.Where(e => e.IsDeleted).All(e => (e.RawFlags & 0x800) != 0), Is.True, level);
        }
    }

    [Test]
    public void AnUnchangedLevelIsSavedAsItWas()
    {
        foreach (var (level, _, world) in Present())
        {
            Assert.That(Save(world, Elements(world), false, out var report).AsSpan().SequenceEqual(world), Is.True, level);
            Assert.That(report.Changed, Is.False, level);
        }
    }

    [Test]
    public void Pools_AreTheWaterThatTouches()
    {
        foreach (var (level, squares, world) in Present())
        {
            var water = WaterIn(Elements(world));
            var left = new HashSet<WorldElement>(water, ReferenceEqualityComparer.Instance);
            var pools = new List<List<WorldElement>>();
            while (left.Count > 0)
            {
                var pool = BgdaWater.Pool(water, left.First());
                Assert.That(pool.All(left.Remove), Is.True, $"{level}: a square is in one pool only");
                pools.Add(pool);
            }

            Assert.That(pools.Sum(p => p.Count), Is.EqualTo(squares), level);

            // From any other square of it, it is the same pool; and the game's own joins stay within one.
            foreach (var pool in pools.Take(3)) Assert.That(BgdaWater.Pool(water, pool[^1]), Is.EqualTo(pool), level);
            var number = pools.SelectMany((p, i) => p.Select(e => (e.ElementIndex, i))).ToDictionary(t => t.ElementIndex, t => t.i);
            foreach (var square in water)
            foreach (var n in Record(world, square.ElementIndex).Beside.Where(n => n >= 0))
            {
                // Two kinds of join cross from one pool to another: ten in the Onyx Tower's basement from a film to the water
                // 22 units below its edge, and two between puddles of a mine 12 units apart.
                if (level == "TOWERB" && BgdaWater.IsFilm(square) != BgdaWater.IsFilm(water.First(e => e.ElementIndex == n))) continue;
                if (level == "MINE3" && square.ElementIndex is 758 or 763) continue;
                Assert.That(number[n], Is.EqualTo(number[square.ElementIndex]), $"{level}: {square.ElementIndex} and {n}");
            }
        }
    }

    [Test]
    public void TownsFountain_IsOnePoolOfSixteen()
    {
        var water = WaterIn(Elements(World(_dir, "TOWN.GOB")));
        var pool = BgdaWater.Pool(water, water[0]);
        Assert.That(pool.Count, Is.EqualTo(16));
        var map = BgdaCollisionMap.Build(World(_dir, "TOWN.GOB"))!;
        var ground = BgdaWater.Depth(map, pool.Select(BgdaWater.Sheet));
        Assert.That(ground.Deepest, Is.EqualTo(12).Within(1));
        Assert.That(ground.Floor, Is.GreaterThan(0.2));
    }

    // ── Changing ─────────────────────────────────────────────────────────────────────────────────

    [Test]
    public void AMovedPool_KeepsItsJoins_AndNothingElseMoves()
    {
        foreach (var (level, _, world) in Present())
        {
            var elements = Elements(world);
            var pool = BgdaWater.Pool(elements, WaterIn(elements)[0]);
            var members = pool.Select(e => (int)e.ElementIndex).ToHashSet();
            var step = BgdaWater.Step(pool, new Vector3D(0.03, -2.99, 7.51));         // nearest sixteenths: 0, -3, 7.5
            Assert.That((step.X, step.Y, step.Z), Is.EqualTo((0.0, -3.0, 7.5)));
            foreach (var square in pool) BgdaWater.Move(square, step);
            var saved = Save(world, elements, false, out var report);

            Assert.That((report.BoundsMoved, report.RecordsMoved, report.RecordsAdded, report.RecordsSwitchedOff, report.WaterAdded),
                Is.EqualTo((pool.Count, 0, 0, 0, 0)), level);
            Assert.That(report.TreeRebuilt, Is.True, level);
            AssertSound(saved, level);
            var again = Elements(saved);
            for (var i = 0; i < elements.Count; i++)
            {
                var moved = members.Contains(i);
                Assert.That(Number(saved, i, 0x10), Is.EqualTo(Number(world, i, 0x10) - (moved ? 12 : 0)).Within(0.01), $"{level} {i}: -3 of the view's units are -12 of the game's");
                Assert.That(Number(saved, i, 0x14), Is.EqualTo(Number(world, i, 0x14) + (moved ? 30 : 0)).Within(0.01), $"{level} {i}");
                Assert.That(Number(saved, i, 0x0C), Is.EqualTo(Number(world, i, 0x0C)), $"{level} {i}");
                Assert.That(Field(saved, i, 0x30), Is.EqualTo(Field(world, i, 0x30)), $"{level} {i}: the flags and the turn stay");
                Assert.That((again[i].Position.X, again[i].Position.Y, again[i].Position.Z),
                    Is.EqualTo((elements[i].Position.X, elements[i].Position.Y, elements[i].Position.Z)), $"{level} {i}");
                if (!elements[i].IsWater) continue;
                Assert.That(again[i].BoundingBox.X, Is.EqualTo(elements[i].BoundingBox.X).Within(0.001), "the view shows what is saved");
                Assert.That(again[i].BoundingBox.Y, Is.EqualTo(elements[i].BoundingBox.Y).Within(0.001), "the view shows what is saved");
            }

            // Its squares are beside each other as before.
            foreach (var square in pool)
            {
                var was = Record(world, square.ElementIndex);
                var now = Record(saved, square.ElementIndex);
                Assert.That(now.Moves, Is.EqualTo(was.Moves), level);
                for (var side = 0; side < 4; side++)
                    if (was.Beside[side] >= 0 && members.Contains(was.Beside[side])) Assert.That(now.Beside[side], Is.EqualTo(was.Beside[side]), $"{level} {square.ElementIndex}");
            }

            // Put back, the level is the one it was; and saving starts from the original each time.
            Assert.That(Save(world, elements, false, out _).AsSpan().SequenceEqual(saved), Is.True, level);
            foreach (var square in pool) BgdaWater.Move(square, new Vector3D(-step.X, -step.Y, -step.Z));
            Assert.That(Save(world, elements, false, out _).AsSpan().SequenceEqual(world), Is.True, level);
        }
    }

    /// <summary>A square of the level with others on all of the sides asked for.</summary>
    private static WorldElement? Joined(byte[] world, List<WorldElement> elements, int least) =>
        WaterIn(elements).FirstOrDefault(e => Record(world, e.ElementIndex).Beside.Count(n => n >= 0) >= least);

    [Test]
    public void ARaisedSquare_IsPartedFromTheOthers_AndJoinedAgainWhenItComesBack()
    {
        foreach (var (level, _, world) in Present())
        {
            var elements = Elements(world);
            if (Joined(world, elements, 2) is not { } square) continue;
            var i = square.ElementIndex;
            var others = Record(world, i).Beside;
            BgdaWater.Move(square, new Vector3D(0, 0, 5));
            var raised = Save(world, elements, false, out _);
            AssertSound(raised, level);
            Assert.That(Record(raised, i).Beside.All(n => n == -1), Is.True, level);
            for (var side = 0; side < 4; side++)
                if (others[side] >= 0) Assert.That(Record(raised, others[side]).Beside[side ^ 1], Is.EqualTo(-1), $"{level}: its neighbour lets go of it");

            // Opened again from the raised file and lowered, it is joined to the same squares.
            var again = Elements(raised);
            BgdaWater.Move(again[i], new Vector3D(0, 0, -5));
            var back = Save(raised, again, false, out var report);
            AssertSound(back, level);
            Assert.That(Record(back, i).Beside, Is.EqualTo(others), level);
            Assert.That(report.WaterJoined, Is.EqualTo(others.Count(n => n >= 0)), level);
        }
    }

    [Test]
    public void ACopiedSquare_GetsARecordOfItsOwn_AndIsJoinedToWhatItLiesBeside()
    {
        foreach (var (level, _, world) in Present())
        {
            var elements = Elements(world);
            var count = elements.Count;
            var source = WaterIn(elements)[0];
            var step = BgdaWater.Beside(elements, new[] { source });
            Assert.That(Math.Abs(step.X) + Math.Abs(step.Y), Is.EqualTo(source.BoundingBox.SizeX / 4).Within(0.07), $"{level}: straight on, one square away");
            var copy = Copy(elements, source, step);
            var saved = Save(world, elements, true, out var report);

            Assert.That((report.WaterAdded, report.RecordsAdded, report.RecordsSwitchedOff), Is.EqualTo((1, 0, 0)), level);
            AssertSound(saved, level);
            Assert.That(BitConverter.ToInt32(saved, 0), Is.EqualTo(count + 1), level);
            var again = Elements(saved)[count];
            Assert.That(again.IsWater, Is.True, level);
            Assert.That((again.Position.X, again.Position.Y, again.Position.Z), Is.EqualTo((copy.Position.X, copy.Position.Y, copy.Position.Z)), level);
            Assert.That(Record(saved, count).Moves, Is.EqualTo(Record(world, source.ElementIndex).Moves), level);

            // A square is a whole number of quarter units wide in most levels; where it isn't, the copy is still near enough to join.
            var side = step.Y < 0 ? 0 : step.Y > 0 ? 1 : step.X < 0 ? 2 : 3;
            if (Record(world, source.ElementIndex).Beside[side] < 0)
            {
                Assert.That(Record(saved, source.ElementIndex).Beside[side], Is.EqualTo(count), $"{level}: joined");
                Assert.That(Record(saved, count).Beside[side ^ 1], Is.EqualTo(source.ElementIndex), $"{level}: and the other way");
            }

            // Its neighbours aside, no other water is touched.
            foreach (var square in WaterIn(Elements(world)))
            {
                var (was, now) = (Record(world, square.ElementIndex).Beside, Record(saved, square.ElementIndex).Beside);
                Assert.That(now.Where((n, k) => n != was[k]).All(n => n == count), Is.True, $"{level} {square.ElementIndex}");
            }
        }
    }

    [Test]
    public void ACopiedPool_IsJoinedAsTheOneItCameFrom()
    {
        foreach (var (level, _, world) in Present())
        {
            var elements = Elements(world);
            var count = elements.Count;
            var pool = BgdaWater.Pool(elements, WaterIn(elements)[0]);
            if (pool.Count > 400) continue;
            var up = BgdaWater.Step(pool, new Vector3D(0, 0, 100));
            foreach (var square in pool) Copy(elements, square, up);
            var saved = Save(world, elements, true, out var report);

            AssertSound(saved, level);
            Assert.That(report.WaterAdded, Is.EqualTo(pool.Count), level);
            var index = pool.Select((e, k) => (e.ElementIndex, count + k)).ToDictionary(t => t.ElementIndex, t => t.Item2);
            foreach (var square in pool)
            {
                var from = Record(world, square.ElementIndex).Beside;
                var to = Record(saved, index[square.ElementIndex]).Beside;
                Assert.That(Record(saved, square.ElementIndex).Beside, Is.EqualTo(from), $"{level}: the pool itself is as it was");
                if (level == "TOWERB" || from.Any(n => n >= 0 && !index.ContainsKey(n))) continue;
                Assert.That(to.Zip(from).All(t => t.First == (t.Second < 0 ? -1 : index[t.Second]) || t.Second < 0), Is.True, $"{level} {square.ElementIndex}");
            }
        }
    }

    [Test]
    public void DeletedWater_LeavesTheTree_AndIsNoLongerWaterWhenTheLevelIsOpenedAgain()
    {
        foreach (var (level, squares, world) in Present())
        {
            var elements = Elements(world);
            var pool = BgdaWater.Pool(elements, WaterIn(elements)[^1]);
            foreach (var square in pool) square.IsDeleted = true;
            var saved = Save(world, elements, true, out var report);

            Assert.That((report.RecordsSwitchedOff, report.RecordsAdded, report.RecordsMoved), Is.EqualTo((0, 0, 0)), level);
            Assert.That(report.TreeRebuilt, Is.True, level);
            AssertSound(saved, level);
            var again = Elements(saved);
            Assert.That(again.Count, Is.EqualTo(elements.Count), $"{level}: no piece changes its number");
            Assert.That(WaterIn(again).Count, Is.EqualTo(squares - pool.Count), level);
            var tree = new HashSet<int>(BgdaWorldTree.Describe(saved).Elements);
            foreach (var square in pool)
            {
                Assert.That(again[square.ElementIndex].IsDeleted && !again[square.ElementIndex].IsWater, Is.True, level);
                Assert.That(tree.Contains(square.ElementIndex), Is.False, level);
            }

            // The rest is drawn as before, and a level opened and saved again stays as it is.
            Assert.That(tree.Count, Is.EqualTo(elements.Count - pool.Count), level);
            Assert.That(Save(saved, again, false, out _).AsSpan().SequenceEqual(saved), Is.True, level);

            // Undone, it is the level it was.
            foreach (var square in pool) square.IsDeleted = false;
            Assert.That(Save(world, elements, false, out _).AsSpan().SequenceEqual(world), Is.True, level);
        }
    }

    [Test]
    public void OtherPiecesEdits_LeaveTheWaterAlone()
    {
        foreach (var (level, _, world) in Present())
        {
            var elements = Elements(world);
            var piece = elements.First(e => !e.IsWater && !e.IsDeleted);
            piece.Position = new Vector3D(piece.Position.X + 3, piece.Position.Y, piece.Position.Z);
            var saved = Save(world, elements, false, out var report);
            Assert.That((report.WaterAdded, report.WaterJoined), Is.EqualTo((0, 0)), level);
            foreach (var square in WaterIn(elements))
            {
                Assert.That(world.AsSpan(Field(world, square.ElementIndex, 0), 0x90).SequenceEqual(saved.AsSpan(Field(saved, square.ElementIndex, 0), 0x90)), Is.True, level);
                Assert.That(Number(saved, square.ElementIndex, 0x0C), Is.EqualTo(Number(world, square.ElementIndex, 0x0C)), level);
            }

            AssertSound(saved, level);
        }
    }

    /// <summary>The floor of a pool is often exactly as large as the square over it: its collision goes with the floor, not with the water.</summary>
    [Test]
    public void WaterOwnsNoCollision_AndTheFloorUnderItKeepsItsOwn()
    {
        foreach (var (level, _, world) in Present())
        {
            var elements = Elements(world);
            var owners = BgdaWorldCollision.PairRecordsWithElements(world);
            Assert.That(owners.Any(o => o >= 0 && elements[o].IsWater), Is.False, level);

            // A floor exactly under a square, lowered: its record goes down with it, and the water stays.
            var under = owners.FirstOrDefault(o => o >= 0 && WaterIn(elements).Any(w => Math.Abs(w.BoundingBox.X - elements[o].BoundingBox.X) < 0.5 &&
                Math.Abs(w.BoundingBox.Y - elements[o].BoundingBox.Y) < 0.5 && Math.Abs(w.BoundingBox.SizeX - elements[o].BoundingBox.SizeX) < 0.5), -1);
            if (under < 0) continue;
            var record = Array.IndexOf(owners, under);
            elements[under].Position = new Vector3D(elements[under].Position.X, elements[under].Position.Y, elements[under].Position.Z - 2);
            var saved = Save(world, elements, false, out var report);
            Assert.That((report.RecordsMoved, report.WaterAdded, report.WaterJoined), Is.EqualTo((1, 0, 0)), level);
            Assert.That((int)BgdaWorldCollision.Read(saved)!.Records[record].Z, Is.EqualTo(BgdaWorldCollision.Read(world)!.Records[record].Z - 8), level);
        }
    }

    [Test]
    public void ALevelSavedByBuildAreasFirstVersion_GetsItsRecordsWhenItsWaterIsChanged()
    {
        var world = World(_dir, "CELLAR1.GOB");
        var elements = Elements(world);
        var square = WaterIn(elements)[0];
        // that version left the address of whatever came next: here, a mesh
        var mesh = Field(world, elements.First(e => !e.IsWater).ElementIndex, 0);
        var broken = (byte[])world.Clone();
        BitConverter.GetBytes(mesh).CopyTo(broken, BitConverter.ToInt32(broken, 0x24) + (square.ElementIndex * 0x38));

        elements = Elements(broken);
        Assert.That(Save(broken, elements, false, out _).AsSpan().SequenceEqual(broken), Is.True, "left alone while no water changes");
        var other = WaterIn(elements).First(e => e.ElementIndex != square.ElementIndex);
        BgdaWater.Move(other, new Vector3D(0, 0, 1));
        var saved = Save(broken, elements, false, out var report);
        Assert.That(report.WaterAdded, Is.EqualTo(1));
        Assert.That(Record(saved, square.ElementIndex).Moves.All(b => b == 0xFF), Is.True);
        Assert.That(saved.AsSpan(mesh, 0x90).SequenceEqual(world.AsSpan(mesh, 0x90)), Is.True, "the mesh it named isn't written over");
        AssertSound(saved, "mended");
    }

    [Test]
    public void AStep_KeepsEverySquareWhereAPositionCanSay()
    {
        var elements = Elements(World(_dir, "TOWN.GOB"));
        var pool = BgdaWater.Pool(elements, WaterIn(elements)[0]);
        var far = BgdaWater.Step(pool, new Vector3D(1e9, double.NaN, -1e9));
        foreach (var square in pool) BgdaWater.Move(square, far);
        Assert.That(pool.Max(e => e.Position.X) * 16, Is.EqualTo(short.MaxValue));
        Assert.That(pool.Min(e => e.Position.Z) * 16, Is.EqualTo(short.MinValue));
        Assert.That(far.Y, Is.EqualTo(0));
    }

    // ── Colour ───────────────────────────────────────────────────────────────────────────────────

    [Test]
    public void Looks_AreTheExecutables()
    {
        var path = Path.Combine(_dir, "SLES_506.72");
        if (!File.Exists(path)) Assert.Ignore("Test_files/SLES_506.72 was not found.");
        var exe = BgdaExecutable.Open(path);
        foreach (var level in Levels.Select(l => l.Level).Concat(new[] { "TAVERN", "docks1", "dwarf1", "SNOWPEAK" }))
            Assert.That(exe.GetWaterLook(level), Is.EqualTo(BgdaWaterLook.For(level)), level);
        for (var i = 0; i < BgdaWaterLook.RowLooks.Length; i++)
        {
            var row = BgdaExecutable.LevelRowsStockTable[i];
            if (row.Name != "default") Assert.That(exe.GetWaterLook(row.Name), Is.EqualTo(BgdaWaterLook.For(row.Name)), row.Name);
        }
    }

    [Test]
    public void ALevelWithSettingsOfItsOwn_HasItsRowsLook()
    {
        var path = Path.Combine(_dir, "SLES_506.72");
        if (!File.Exists(path)) Assert.Ignore("Test_files/SLES_506.72 was not found.");
        var exe = BgdaExecutable.Open(path);
        Assert.That(exe.GetWaterLook("docks1")!.Value.Number, Is.EqualTo(0));
        exe.SetLevelRows(new[] { LevelRowSetting.UsingRow("docks1", "swamp1"), LevelRowSetting.OwnRow("pier", "tower1", 0x00080020) });
        Assert.That(exe.GetWaterLook("DOCKS1")!.Value.Number, Is.EqualTo(10));
        Assert.That(exe.GetWaterLook("pier")!.Value.Number, Is.EqualTo(13));
        Assert.That(exe.GetWaterLook("town")!.Value.Number, Is.EqualTo(2));
    }

    [TestCase("TOWN", 50, 64, 58, 195, false)]
    [TestCase("CELLAR1", 42, 54, 52, 195, false)]
    [TestCase("SWAMP2", 40, 40, 11, 157, false)]
    [TestCase("TOWER4", 223, 189, 20, 255, false)]
    [TestCase("TOWERB", 30, 31, 32, 207, false)]
    [TestCase("TOWERB", 24, 24, 24, 159, true)]
    public void CalmWater_HasTheLevelsColour(string level, int r, int g, int b, int a, bool film)
    {
        var path = Path.Combine(_dir, level + ".GOB");
        if (!File.Exists(path)) Assert.Ignore($"Test_files/{level}.GOB was not found.");
        var gob = new GobFile(EngineVersion.DarkAlliance, path);
        var lmp = gob.Directory.First(d => d.Key.Equals("waterenv.lmp", StringComparison.OrdinalIgnoreCase)).Value;
        lmp.EnsureDirectory();
        var picture = BgdaWaterLook.PictureOf(lmp.GetEntryBytes(lmp.Directory.Keys.First(k => k.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)))!);
        Assert.That(picture, Is.Not.Null);
        if (level == "TOWN") Assert.That(picture!.Value, Is.EqualTo(BgdaWaterLook.UsualPicture));
        var (cr, cg, cb, ca) = BgdaWaterLook.For(level).Calm(picture!.Value, film);
        Assert.That(((int)cr, (int)cg, (int)cb, (int)ca), Is.EqualTo((r, g, b, a)));
    }

    [Test]
    public void APictureThatIsNoTexture_HasNoColour() => Assert.That(BgdaWaterLook.PictureOf(new byte[40]), Is.Null);
}
