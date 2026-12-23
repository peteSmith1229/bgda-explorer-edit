using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Media3D;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The collision map (<see cref="BgdaCollisionMap"/>), where the heroes can go (<see cref="BgdaCollisionReach"/>) and
/// collision edits (<see cref="BgdaCollisionEdits"/>), on the stock GOBs in Test_files (each test is skipped when its
/// GOB is not there).
/// </summary>
[TestFixture]
public class BgdaCollisionMapTests
{
    private string _dir = "";

    [OneTimeSetUp]
    public void FindTestFiles() => _dir = BgdaWorldCollisionTests.TestFiles();

    private byte[] World(string gob) => BgdaWorldCollisionTests.World(_dir, gob);

    /// <summary>The level's objects (objects.ob).</summary>
    private List<ObjectData> Objects(string gobName)
    {
        var gob = new GobFile(EngineVersion.DarkAlliance, Path.Combine(_dir, gobName));
        foreach (var lmp in gob.Directory.Values)
        {
            lmp.ReadDirectory();
            if (lmp.Directory.TryGetValue("objects.ob", out var entry))
                return ObDecoder.Decode(lmp.FileData, entry.StartOffset, entry.Length);
        }

        Assert.Fail($"{gobName} has no objects.ob");
        return new List<ObjectData>();
    }

    private static IEnumerable<(double X, double Y)> Starts(IEnumerable<ObjectData> objects) =>
        objects.Where(o => o.Name == "Player1").Select(o => ((double)o.Floats[0], (double)o.Floats[1]));

    private static IEnumerable<(double X, double Y)> Exits(IEnumerable<ObjectData> objects) =>
        objects.Where(o => o.Name == "PushTrigger").Select(o => ((double)o.Floats[0], (double)o.Floats[1]));

    /// <summary>The map cells whose centres are in a rectangle of world units.</summary>
    private static List<int> Cells(BgdaCollisionMap map, double x0, double y0, double x1, double y1)
    {
        var (a, b) = map.CellAt(x0, y0);
        var (c, d) = map.CellAt(x1, y1);
        var cells = new List<int>();
        for (var y = Math.Max(0, b); y <= Math.Min(map.Height - 1, d); y++)
        for (var x = Math.Max(0, a); x <= Math.Min(map.Width - 1, c); x++)
            cells.Add(map.IndexOf(x, y));
        return cells;
    }

    [Test]
    public void Tavern_StartPointsAreOnTheFloor_AndNoPit()
    {
        var map = BgdaCollisionMap.Build(World("TAVERN.GOB"), openDoors: true)!;
        var objects = Objects("TAVERN.GOB");
        var reach = BgdaCollisionReach.Compute(map, Starts(objects), Exits(objects));

        Assert.That(reach.StartsUsed, Is.EqualTo(2));
        Assert.That(reach.StuckCells, Is.EqualTo(0));
        var (gx, gy) = map.CellAt(2, 77);           // Player1 from=town
        Assert.That(map.Heights[map.IndexOf(gx, gy)], Is.EqualTo(0));
        Assert.That(reach.State[map.IndexOf(gx, gy)], Is.EqualTo(BgdaCollisionReach.Reachable));
    }

    [Test]
    public void Tavern_RaiseThenLower_GivesTheStockLumpBack()
    {
        var world = World("TAVERN.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var cells = Cells(map, 40, 120, 80, 160);
        var edits = new BgdaCollisionEdits();

        Assert.That(edits.Change(map, cells, BgdaCollisionChange.Raise, 20), Is.EqualTo(cells.Count));
        var raised = edits.Apply((byte[])world.Clone(), out var report);
        // The Tavern's one patch is used by one record, so it changes where it is.
        Assert.That((report.PatchesCopied, report.BytesAdded, raised.Length), Is.EqualTo((0, 0, world.Length)));
        var after = BgdaCollisionMap.Build(raised, world, openDoors: true)!;
        Assert.That(cells.All(i => after.Heights[i] == map.Heights[i] + 20), Is.True);
        Assert.That(BgdaWorldCollision.Read(raised)!.Floor(60, 140, 40), Is.EqualTo(20), "the game's own floor test");
        foreach (var p in BgdaWorldCollision.Read(raised)!.Patches.Values)
            Assert.That((p.Min, p.Max), Is.EqualTo(BgdaCollisionEdits.Range(p.Cells)));

        // Made again from the stock lump, the same edits give the same bytes.
        Assert.That(edits.Apply((byte[])world.Clone(), out _).SequenceEqual(raised), Is.True);

        // An edit made on the edited map lands on the same patch cells.
        edits.Change(after, cells, BgdaCollisionChange.Lower, 20);
        Assert.That(edits.Apply((byte[])world.Clone(), out _).SequenceEqual(world), Is.True);
    }

    [Test]
    public void Cellar_ASharedPatch_IsCopiedForTheOnePieceThatChanges()
    {
        var world = World("CELLAR1.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var cells = Cells(map, 2480, 1220, 2520, 1260);     // in the room the heroes come down to
        var records = cells.SelectMany(i => map.HitsAt(i % map.Width, i / map.Width)).Select(h => h.Record).Distinct().ToList();
        Assert.That(records, Has.Count.EqualTo(1));
        var shared = map.SharedBy(records[0]);
        Assert.That(shared, Is.GreaterThan(1));

        var edits = new BgdaCollisionEdits();
        edits.Change(map, cells, BgdaCollisionChange.SetTo, 30);
        var saved = edits.Apply((byte[])world.Clone(), out var report);

        Assert.That((report.RecordsChanged, report.PatchesCopied, report.CellsChanged), Is.EqualTo((1, 1, cells.Count)));
        Assert.That(saved.Length, Is.GreaterThan(world.Length));
        var after = BgdaCollisionMap.Build(saved, world, openDoors: true)!;
        Assert.That(cells.All(i => after.Heights[i] == 30), Is.True);
        Assert.That(Enumerable.Range(0, map.Heights.Length).Count(i => after.Heights[i] != map.Heights[i]), Is.EqualTo(cells.Count),
            "nothing else changed");
        var before = BgdaWorldCollision.Read(world)!;
        var collision = BgdaWorldCollision.Read(saved)!;
        Assert.That(collision.Floor(2500, 1240, 30), Is.EqualTo(30));
        Assert.That(collision.Records[records[0]].PatchOffset, Is.GreaterThanOrEqualTo(world.Length));
        foreach (var p in before.Patches.Values)
            Assert.That(collision.Patches[p.Offset].Cells.SequenceEqual(p.Cells), Is.True, "stock patches are untouched");
        Assert.That(collision.Records.Count(r => r.PatchOffset == before.Records[records[0]].PatchOffset), Is.EqualTo(shared - 1));

        // A second change on the edited map changes the same copy.
        edits.Change(after, cells, BgdaCollisionChange.SetTo, 31);
        var again = edits.Apply((byte[])world.Clone(), out var report2);
        Assert.That((report2.PatchesCopied, again.Length), Is.EqualTo((1, saved.Length)));
        Assert.That(BgdaWorldCollision.Read(again)!.Floor(2500, 1240, 31), Is.EqualTo(31));
    }

    [Test]
    public void Mine2_CellsThatStopMonstersOnly_LetHeroesThrough_AndBlockStopsThem()
    {
        var world = World("MINE2.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var some = Enumerable.Range(0, map.Heights.Length).Where(map.BlocksMonstersOnly).ToList();
        Assert.That(some, Has.Count.GreaterThan(3000));
        Assert.That(some.Any(map.Blocks), Is.False);

        // one well inside such a place, and nothing that stops everyone near it
        const int near = 4;
        var middle = some.First(i => Enumerable.Range(-near, (2 * near) + 1).All(dy => Enumerable.Range(-near, (2 * near) + 1).All(dx =>
            map.BlocksMonstersOnly(i + (dy * map.Width) + dx) && Math.Abs(map.Heights[i + (dy * map.Width) + dx] - map.Heights[i]) < 6)));
        var (x, y) = map.CentreOf(middle % map.Width, middle / map.Width);
        double z = map.Heights[middle];
        var collision = BgdaWorldCollision.Read(world)!;
        Assert.That(collision.Sweep(x - 4, y, z, 8, 0, 8, BgdaCollisionMap.BlockEveryone), Is.EqualTo(1), "a hero");
        Assert.That(collision.Sweep(x - 4, y, z, 8, 0, 8, BgdaCollisionMap.BlockFlags), Is.LessThan(1), "a monster");
        Assert.That(BgdaCollisionReach.StandHeights(map)[middle], Is.GreaterThan(BgdaCollisionMap.Hole), "a hero can stand here");

        // Block makes it stop everyone; Unblock lets everyone through
        var edits = new BgdaCollisionEdits();
        var cells = new List<int> { middle - 1, middle, middle + 1 };
        Assert.That(edits.Change(map, cells, BgdaCollisionChange.Block, 0), Is.EqualTo(3));
        var blocked = edits.Apply((byte[])world.Clone(), out _);
        Assert.That(BgdaWorldCollision.Read(blocked)!.Sweep(x - 4, y, z, 8, 0, 8, BgdaCollisionMap.BlockEveryone), Is.LessThan(1));
        var after = BgdaCollisionMap.Build(blocked, world, openDoors: true)!;
        Assert.That(cells.All(after.Blocks) && !cells.Any(after.BlocksMonstersOnly), Is.True);
        edits.Change(after, cells, BgdaCollisionChange.Unblock, 0);
        var open = BgdaCollisionMap.Build(edits.Apply((byte[])world.Clone(), out _), world, openDoors: true)!;
        Assert.That(cells.Any(open.Blocks) || cells.Any(open.BlocksMonstersOnly), Is.False);
    }

    [Test]
    public void Cellar_BlockedCells_StopAMove_AndUnblockingLetsItThrough()
    {
        var world = World("CELLAR1.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var band = Cells(map, 2560, 1000, 2572, 1500);
        var edits = new BgdaCollisionEdits();
        Assert.That(edits.Change(map, band, BgdaCollisionChange.Block, 0), Is.GreaterThan(0));
        var blocked = edits.Apply((byte[])world.Clone(), out _);

        Assert.That(BgdaWorldCollision.Read(world)!.Sweep(2530, 1183, 0, 80, 0), Is.EqualTo(1.0));
        Assert.That(BgdaWorldCollision.Read(blocked)!.Sweep(2530, 1183, 0, 80, 0), Is.LessThan(1.0));
        var after = BgdaCollisionMap.Build(blocked, world, openDoors: true)!;
        Assert.That(band.Where(after.HasFloor).All(after.Blocks), Is.True);

        edits.Change(after, band, BgdaCollisionChange.Unblock, 0);
        Assert.That(BgdaWorldCollision.Read(edits.Apply((byte[])world.Clone(), out _))!.Sweep(2530, 1183, 0, 80, 0),
            Is.EqualTo(1.0));
    }

    [Test]
    public void Cellar_WithTheDoorsOpen_TheHeroesReachTheWholeDungeon()
    {
        var world = World("CELLAR1.GOB");
        var objects = Objects("CELLAR1.GOB");
        var open = BgdaCollisionReach.Compute(BgdaCollisionMap.Build(world, openDoors: true)!, Starts(objects), Exits(objects));
        var shut = BgdaCollisionReach.Compute(BgdaCollisionMap.Build(world)!, Starts(objects), Exits(objects));

        Assert.That(BgdaCollisionMap.DoorRecordsOf(world), Has.Count.EqualTo(18));
        Assert.That(open.ReachableCells, Is.GreaterThan(shut.ReachableCells * 5));
        Assert.That(open.StuckAreas, Is.Empty);
    }

    [Test]
    public void Cellar_Edits_FollowAMovedPiece_AndGoWithADeletedOne()
    {
        var world = World("CELLAR1.GOB");
        var owners = BgdaWorldCollision.PairRecordsWithElements(world);
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var record = Enumerable.Range(0, owners.Length).First(r =>
        {
            if (owners[r] < 0 || map.SharedBy(r) < 2) return false;
            var rec = map.Collision.Records[r];
            var (cx, cy) = map.CellAt((rec.MinX + rec.MaxX) / 2.0, (rec.MinY + rec.MaxY) / 2.0);
            return map.Contains(cx, cy) && map.Top[map.IndexOf(cx, cy)] == r;
        });
        var stock = map.Collision.Records[record];
        var (sx, sy) = map.CellAt((stock.MinX + stock.MaxX) / 2.0, (stock.MinY + stock.MaxY) / 2.0);
        var cells = new List<int>();
        for (var y = sy - 2; y <= sy + 2; y++)
        for (var x = sx - 2; x <= sx + 2; x++)
            if (map.Top[map.IndexOf(x, y)] == record) cells.Add(map.IndexOf(x, y));
        var edits = new BgdaCollisionEdits();
        edits.Change(map, cells, BgdaCollisionChange.Raise, 30);

        // The level view saves the elements first, then puts the collision edits on top.
        var elements = BgdaWorldCollisionTests.Elements(world);
        var p = elements[owners[record]].Position;
        elements[owners[record]].Position = new Vector3D(p.X + 150, p.Y - 110, p.Z);
        var moved = BgdaWorldCollisionTests.Save(world, elements, false, out _);
        var saved = edits.Apply((byte[])moved.Clone(), out var report);
        Assert.That((report.PatchesCopied, report.RecordsSkipped), Is.EqualTo((1, 0)));

        var after = BgdaCollisionMap.Build(saved, moved, openDoors: true)!;
        var now = after.Collision.Records[record];
        foreach (var i in cells)
        {
            var (wx, wy) = map.CentreOf(i % map.Width, i / map.Width);
            var (gx, gy) = after.CellAt(wx + now.X - stock.X, wy + now.Y - stock.Y);
            Assert.That(after.HitsAt(gx, gy).Any(h => h.Record == record && h.WorldHeight == map.Heights[i] + 30), Is.True);
        }

        // A deleted piece's record is switched off: its edits are left out and nothing is added.
        elements = BgdaWorldCollisionTests.Elements(world);
        elements[owners[record]].IsDeleted = true;
        var deleted = BgdaWorldCollisionTests.Save(world, elements, true, out _);
        var withEdits = edits.Apply((byte[])deleted.Clone(), out var report2);
        Assert.That(report2.RecordsSkipped, Is.EqualTo(1));
        Assert.That(withEdits.SequenceEqual(deleted), Is.True);
    }

    [Test]
    public void Edits_ForAPieceThatIsNoLongerThere_AreLeftOut()
    {
        var world = World("CELLAR1.GOB");
        var edits = new BgdaCollisionEdits();
        var record = BgdaWorldCollision.Read(world)!.Records[5];
        edits.SetCell(5, record.PatchOffset + 16, 0, 0, BgdaCollisionEdits.MakeCell(40, 0));     // another patch
        var saved = edits.Apply((byte[])world.Clone(), out var report);
        Assert.That(report.RecordsSkipped, Is.EqualTo(1));
        Assert.That(saved.SequenceEqual(world), Is.True);
    }

    [Test]
    public void Shells_ThePit_IsFound_AndFillingItLetsTheHeroesOut()
    {
        var world = World("SHELLS1.GOB");
        var objects = Objects("SHELLS1.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var reach = BgdaCollisionReach.Compute(map, Starts(objects), Exits(objects));
        Assert.That(reach.StuckAreas, Has.Count.EqualTo(1));
        var pit = reach.StuckAreas[0];
        Assert.That((pit.Floor, pit.Rim), Is.EqualTo((-131, 1)));

        var edits = new BgdaCollisionEdits();
        var cells = BgdaCollisionReach.Dilate(map, reach.CellsOf(pit), BgdaCollisionReach.BodyCells);
        edits.Change(map, cells, BgdaCollisionChange.RaiseTo, pit.Rim);
        var filled = edits.Apply((byte[])world.Clone(), out _);
        var after = BgdaCollisionReach.Compute(BgdaCollisionMap.Build(filled, world, openDoors: true)!, Starts(objects),
            Exits(objects));
        Assert.That(after.StuckCells, Is.EqualTo(0));
    }

    [Test]
    public void Horde_IsPlacedOnReachableFloor_AwayFromTheStarts_AndOnTheGamesFloor()
    {
        var world = World("CELLAR1.GOB");
        var objects = Objects("CELLAR1.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var reach = BgdaCollisionReach.Compute(map, Starts(objects), Exits(objects));
        var starts = Starts(objects).ToList();
        var result = BgdaHorde.Place(reach, new BgdaHorde.Request { Count = 30, Avoid = starts });

        Assert.That((result.Spots.Count, result.Groups, result.Shortfall), Is.EqualTo((30, 8, (string?)null)));
        var collision = BgdaWorldCollision.Read(world)!;
        foreach (var spot in result.Spots)
        {
            var (gx, gy) = map.CellAt(spot.X, spot.Y);
            Assert.That(reach.State[map.IndexOf(gx, gy)], Is.EqualTo(BgdaCollisionReach.Reachable));
            Assert.That(starts.All(a => Math.Sqrt((a.X - spot.X) * (a.X - spot.X) + (a.Y - spot.Y) * (a.Y - spot.Y)) >= 280), Is.True);
            Assert.That((double)spot.Z, Is.EqualTo(collision.Floor(spot.X, spot.Y, spot.Z) + 2.0).Within(0.01));
        }

        var closest = result.Spots.SelectMany((a, i) => result.Spots.Skip(i + 1)
            .Select(b => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)))).Min();
        Assert.That(closest, Is.GreaterThanOrEqualTo(32));
    }

    [Test]
    public void Horde_InPickedCells_StaysInThem_AndSaysWhenThereIsNoRoom()
    {
        var world = World("CELLAR1.GOB");
        var objects = Objects("CELLAR1.GOB");
        var map = BgdaCollisionMap.Build(world, openDoors: true)!;
        var reach = BgdaCollisionReach.Compute(map, Starts(objects), Exits(objects));
        var cells = Cells(map, 2300, 1000, 2600, 1300);

        var five = BgdaHorde.Place(reach, new BgdaHorde.Request { Count = 5, Cells = cells });
        Assert.That(five.Spots, Has.Count.EqualTo(5));
        Assert.That(five.Spots.All(s => s.X >= 2300 && s.X <= 2604 && s.Y >= 1000 && s.Y <= 1304), Is.True);

        var many = BgdaHorde.Place(reach, new BgdaHorde.Request { Count = 500, Cells = cells });
        Assert.That(many.Spots.Count, Is.LessThan(500));
        Assert.That(many.Shortfall, Is.Not.Null);
    }

    [Test]
    public void PatchRange_LeavesOutNoFloor()
    {
        short Cell(int h) => BgdaCollisionEdits.MakeCell(h, 0);
        var noFloor = (short)(BgdaCollisionMap.NoFloor << 4);
        Assert.That(BgdaCollisionEdits.Range(new[] { Cell(3), noFloor, Cell(-7), Cell(12) }), Is.EqualTo(((short)-7, (short)12)));
        Assert.That(BgdaCollisionEdits.Range(new[] { noFloor, noFloor }), Is.EqualTo(((short)32000, (short)-32000)));
        Assert.That(BgdaCollisionEdits.MakeCell(5000, 1) >> 4, Is.EqualTo(BgdaCollisionEdits.MaxLocalHeight));
        Assert.That(BgdaCollisionEdits.MakeCell(-2000, 0) >> 4, Is.EqualTo(BgdaCollisionEdits.MinLocalHeight));
        Assert.That(BgdaCollisionEdits.MakeCell(10, 0x13) & 0xF, Is.EqualTo(3));
    }
}
