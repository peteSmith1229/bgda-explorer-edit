using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Text;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Building new areas: a level taken apart and written again (<see cref="BgdaWorldParts"/>), a piece's triangles
/// (<see cref="BgdaPieceMesh"/>), texture chunks composed from others (<see cref="BgdaWorldTex.Compose"/>), a level
/// opened for building (<see cref="BgdaArea"/>), new levels (<see cref="BgdaNewArea"/>), the way between two
/// levels (<see cref="BgdaAreaDoor"/>) and the floor's shadows (<see cref="BgdaFloorPaint"/>).
/// </summary>
/// <remarks>
/// On the stock TAVERN.GOB and TAVERN.TEX in Test_files, and THIEVES1 and CELLAR1 where they are there too (each
/// test skips itself without its files). The digests are those of the Python tools that built the first two new
/// areas (the dwarf house and the Tavern's upper floor): <c>newworld.py</c>, <c>vifcut.py</c>, <c>wtex.py</c>,
/// <c>pieces.py</c> and <c>col.py</c>, run on the same files on 22 December 2026 (CELLAR1's level again on
/// 23 December, when <c>newworld.py</c> learned to carry water).
/// </remarks>
[TestFixture]
public class BgdaAreaTests
{
    private static string Md5(byte[] b) => Convert.ToHexString(MD5.HashData(b)).ToLowerInvariant();

    private static (byte[] Gob, byte[] Tex) Level(string name)
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        string gob = Path.Combine(dir, name + ".GOB"), tex = Path.Combine(dir, name + ".TEX");
        if (!File.Exists(gob) || !File.Exists(tex)) Assert.Ignore($"{name}.GOB and {name}.TEX are not in Test_files.");
        return (File.ReadAllBytes(gob), File.ReadAllBytes(tex));
    }

    private static byte[] WorldOf(byte[] gob, string level)
    {
        var file = new GobFile(EngineVersion.DarkAlliance, level + ".gob", gob);
        var lmp = file.Directory[file.Directory.Keys.First(k => k.Equals(level + ".lmp", StringComparison.OrdinalIgnoreCase))];
        lmp.EnsureDirectory();
        return lmp.GetEntryBytes(lmp.EffectiveEntryNames().First(n => n.EndsWith(".world", StringComparison.OrdinalIgnoreCase)))!;
    }

    private static Dictionary<string, byte[]> FilesOf(byte[] gob, string level)
    {
        var file = new GobFile(EngineVersion.DarkAlliance, level + ".gob", gob);
        var lmp = file.Directory[file.Directory.Keys.First(k => k.Equals(level + ".lmp", StringComparison.OrdinalIgnoreCase))];
        lmp.EnsureDirectory();
        return lmp.EffectiveEntryNames().ToDictionary(n => n, n => lmp.GetEntryBytes(n)!, StringComparer.OrdinalIgnoreCase);
    }

    // ── a level taken apart and written again ──

    [TestCase("TAVERN", 1, 1081392, "5a1cc6e3aefb23f4ca802796998354a1")]
    [TestCase("THIEVES1", 18, 1731736, "493b7fb2d4724a690984b15515da05d2")]
    [TestCase("CELLAR1", 18, 1715568, "ada0b68316fa294c795f0590dad7ee24")]
    public void World_WrittenFromItsPartsIsWhatThePythonWriterMakes(string level, int doors, int length, string digest)
    {
        var world = WorldOf(Level(level).Gob, level.ToLowerInvariant());
        var parts = BgdaWorldParts.Read(world);
        Assert.That(parts.Doors, Has.Count.EqualTo(doors));

        // with its doors: what is written reads back the same, and writes the same again
        var whole = parts.Write();
        var again = BgdaWorldParts.Read(whole);
        Assert.That(again.Write(), Is.EqualTo(whole));
        Assert.That(again.Elements, Has.Count.EqualTo(parts.Elements.Count));
        Assert.That(again.Records, Has.Count.EqualTo(parts.Records.Count));
        for (var i = 0; i < doors; i++)
        {
            Assert.That(again.Elements.IndexOf(again.Doors[i].Pieces[0]), Is.EqualTo(parts.Elements.IndexOf(parts.Doors[i].Pieces[0])));
            Assert.That(again.Records.IndexOf(again.Doors[i].Record!), Is.EqualTo(parts.Records.IndexOf(parts.Doors[i].Record!)));
            Assert.That((again.Doors[i].X, again.Doors[i].Y, again.Doors[i].Cos, again.Doors[i].Sin),
                Is.EqualTo((parts.Doors[i].X, parts.Doors[i].Y, parts.Doors[i].Cos, parts.Doors[i].Sin)));
        }

        // the Python writer has no doors, and didn't know that the tree says where there is water: without them the two
        // write the same bytes
        parts.Doors.Clear();
        var plain = BgdaWaterTests.WithoutWaterMarks(parts.Write(), out _);
        Assert.That(plain, Has.Length.EqualTo(length));
        Assert.That(Md5(plain), Is.EqualTo(digest));
    }

    [Test]
    public void World_ADoorWhosePieceIsGoneIsRefused()
    {
        var parts = BgdaWorldParts.Read(WorldOf(Level("TAVERN").Gob, "tavern"));
        parts.Elements.Remove(parts.Doors[0].Pieces[0]);
        Assert.That(() => parts.Write(), Throws.InvalidOperationException);
    }

    // ── water ──

    /// <summary>A square of water's record straight from the file: who is beside it, and its mask.</summary>
    private static Dictionary<int, (short[] Beside, byte[] Moves)> WaterOf(byte[] world)
    {
        var h = BgdaWorldParts.Header.Read(world);
        var result = new Dictionary<int, (short[], byte[])>();
        for (var i = 0; i < h.Elements; i++)
        {
            var o = h.ElementsAt + (i * BgdaWorldParts.ElementSize);
            if ((BitConverter.ToUInt32(world, o + 0x30) & BgdaWorldParts.WaterFlag) == 0) continue;
            var at = BitConverter.ToInt32(world, o);
            result[i] = (Enumerable.Range(0, 4).Select(k => BitConverter.ToInt16(world, at + (k * 2))).ToArray(), world.AsSpan(at + 0x10, 128).ToArray());
        }

        return result;
    }

    private static void SameWater(Dictionary<int, (short[] Beside, byte[] Moves)> now, Dictionary<int, (short[] Beside, byte[] Moves)> was, Func<int, int> renumbered)
    {
        Assert.That(now, Has.Count.EqualTo(was.Count));
        foreach (var (index, (beside, moves)) in was)
        {
            var (nowBeside, nowMoves) = now[renumbered(index)];
            Assert.That(nowBeside, Is.EqualTo(beside.Select(n => n < 0 ? n : (short)renumbered(n)).ToArray()), $"beside #{index}");
            Assert.That(nowMoves, Is.EqualTo(moves), $"mask of #{index}");
        }
    }

    [Test]
    public void Water_KeepsItsRecordAndItsNeighboursNumbersFollowThem()
    {
        var world = WorldOf(Level("CELLAR1").Gob, "cellar1");
        var stock = WaterOf(world);
        Assert.That(stock, Is.Not.Empty);
        Assert.That(stock.Values.Any(w => w.Beside.Any(n => n >= 0)), Is.True);
        var parts = BgdaWorldParts.Read(world);
        SameWater(WaterOf(parts.Write()), stock, i => i);

        // a piece in front of all the water taken out: every number after it goes down by one
        var first = Enumerable.Range(0, stock.Keys.Min()).First(i => !parts.Doors.Any(d => d.Pieces.Contains(parts.Elements[i])));
        parts.Elements.RemoveAt(first);
        SameWater(WaterOf(parts.Write()), stock, i => i > first ? i - 1 : i);

        // a square of water taken out: the ones beside it have nothing there, and no one names another piece instead
        var gone = parts.Elements.First(e => e.Water?.North != null || e.Water?.East != null);
        parts.Elements.Remove(gone);
        var left = WaterOf(parts.Write());
        Assert.That(left, Has.Count.EqualTo(stock.Count - 1));
        Assert.That(left.Values.SelectMany(w => w.Beside).Where(n => n >= 0).All(n => left.ContainsKey(n)), Is.True);
    }

    [Test]
    public void Water_ALevelSavedWithoutItsRecordsIsJoinedUpAgain()
    {
        // as Build Area's first version left it: each square's address is the next mesh's
        var world = WorldOf(Level("CELLAR1").Gob, "cellar1");
        var stock = WaterOf(world);
        var h = BgdaWorldParts.Header.Read(world);
        int Address(int i) => BitConverter.ToInt32(world, h.ElementsAt + (i * BgdaWorldParts.ElementSize));
        foreach (var i in stock.Keys)
        {
            var mesh = Enumerable.Range(0, h.Elements).First(k => !stock.ContainsKey(k) && k != i && Address(k) != 0);
            BitConverter.GetBytes(Address(mesh)).CopyTo(world, h.ElementsAt + (i * BgdaWorldParts.ElementSize));
        }

        var mended = WaterOf(BgdaWorldParts.Read(world).Write());
        foreach (var (i, (beside, _)) in stock)
        {
            Assert.That(mended[i].Moves, Is.All.EqualTo((byte)0xFF));
            for (var k = 0; k < 4; k++)
            {
                if (beside[k] >= 0) Assert.That(mended[i].Beside[k], Is.EqualTo(beside[k]), $"#{i} side {k}");
            }
        }
    }

    [Test]
    public void Water_SetDownElsewhereIsJoinedAndTurned()
    {
        var (cellarGob, cellarTex) = Level("CELLAR1");
        var (gob, tex) = Level("TAVERN");
        var from = BgdaArea.Open("cellar1", cellarGob, cellarTex);
        var one = from.World.Elements.First(e => e.Water?.East != null);
        var pair = from.Lift(new[] { from.World.Elements.IndexOf(one), from.World.Elements.IndexOf(one.Water!.East!) });
        var side = one.Bounds[3] - one.Bounds[0];

        // a quarter turn anticlockwise: what was the east one is now the north one
        var area = BgdaArea.Open("tavern", gob, tex);
        var before = area.World.Elements.Count;
        var records = area.World.Records.Count;
        var report = area.Place(pair, 40, -24, -30, 1, BgdaPieceCollision.Shape);
        Assert.That(report.CollisionCells, Is.Zero);
        Assert.That(area.World.Records, Has.Count.EqualTo(records));
        var now = WaterOf(WorldOf(area.Save(out _).Gob, "tavern"));
        Assert.That(now.Keys, Is.EquivalentTo(new[] { before, before + 1 }));
        Assert.That(now[before].Beside, Is.EqualTo(new short[] { -1, (short)(before + 1), -1, -1 }));
        Assert.That(now[before + 1].Beside, Is.EqualTo(new short[] { (short)before, -1, -1, -1 }));

        bool Moves(byte[] m, int x, int y) => (m[((y * 32) + x) >> 3] >> (x & 7) & 1) != 0;
        for (var y = 0; y < 32; y++)
        for (var x = 0; x < 32; x++)
        {
            Assert.That(Moves(now[before].Moves, 31 - y, x), Is.EqualTo(Moves(one.Water.Moves, x, y)));
        }

        var first = report.Elements[0];
        Assert.That(first.Bounds[3] - first.Bounds[0], Is.EqualTo(side).Within(0.01));
        Assert.That(first.Bounds[2], Is.EqualTo(-30).Within(0.01));
        Assert.That(first.Position[0] / 4.0, Is.EqualTo((first.Bounds[0] + first.Bounds[3]) / 2.0).Within(0.2));

        // another square beside them later joins on
        var third = area.Place(pair.Take(1).ToList(), 40, -24 + (1.5 * side), -30, 1, BgdaPieceCollision.None);
        Assert.That(third.Elements[0].Water!.South, Is.SameAs(report.Elements[1]));
        Assert.That(report.Elements[1].Water!.North, Is.SameAs(third.Elements[0]));
    }

    // ── a piece's triangles ──

    [TestCase("TAVERN", "05c7f79c312989f5f367c9357737139f")]
    [TestCase("THIEVES1", "dd99eed5ecdeaa9d46c2fc59908310fc")]
    public void Mesh_TrianglesAndHidingAreWhatThePythonReaderGives(string level, string digest)
    {
        var parts = BgdaWorldParts.Read(WorldOf(Level(level).Gob, level.ToLowerInvariant()));
        var text = new StringBuilder();
        foreach (var e in parts.Elements)
        {
            var triangles = BgdaPieceMesh.Triangles(e.Mesh);
            long sum = 0, words = 0;
            foreach (var t in triangles)
            {
                sum += t.A[0] + (2 * t.A[1]) + (3 * t.A[2]) + (5 * t.B[0]) + (7 * t.B[1]) + (11 * t.B[2]) + (13 * t.C[0]) + (17 * t.C[1]) + (19 * t.C[2]) +
                       (23 * t.UvA.U) + (29 * t.UvB.V) + (31 * t.UvC.U);
                words += t.HideAt;
            }

            var hidden = Enumerable.Range(0, triangles.Count).Select(i => i % 3 == 1).ToArray();
            var cut = BgdaPieceMesh.Hide(e.Mesh, hidden);
            Assert.That(cut, Has.Length.EqualTo(e.Mesh.Length));
            for (var i = 0; i < cut.Length; i++)
            {
                if (cut[i] != e.Mesh[i]) Assert.That(i % 2 == 1 && cut[i] == (e.Mesh[i] | 0x80), $"byte 0x{i:X} of a mesh changed by more than a strip word's top bit");
            }

            var left = BgdaPieceMesh.Triangles(cut).Count;
            Assert.That(left, Is.EqualTo(triangles.Count - hidden.Count(h => h)));
            text.Append(CultureInfo.InvariantCulture, $"{triangles.Count} {sum} {words} {Md5(cut)} {left}\n");
        }

        Assert.That(Md5(Encoding.ASCII.GetBytes(text.ToString())), Is.EqualTo(digest));
    }

    [Test]
    public void Mesh_TheEightCodedTurnsAreTheirMatrices()
    {
        var seen = new HashSet<(double, double, double, double)>();
        for (var r = 0u; r < 8; r++)
        {
            var (a, b, c, d) = BgdaPieceMesh.Turn(1 | (r << 16), 0);
            Assert.That(Math.Abs((a * d) - (b * c)), Is.EqualTo(1));
            Assert.That(seen.Add((a, b, c, d)), "two codes give the same turn");
        }

        Assert.That(BgdaPieceMesh.Turn(1, 0), Is.EqualTo((1.0, 0.0, 0.0, 1.0)));
        var free = BgdaPieceMesh.Turn(unchecked((uint)(23170 << 16)), 23170);          // 45 degrees
        Assert.That(free.A, Is.EqualTo(0.7071).Within(0.001));
        Assert.That(free.C, Is.EqualTo(0.7071).Within(0.001));
    }

    // ── texture chunks ──

    [Test]
    public void Tex_ChunksComposedFromOthersAreWhatThePythonComposerMakes()
    {
        var (gob, tex) = Level("TAVERN");
        var world = WorldOf(gob, "tavern");
        var all = new List<(BgdaWorldTex.Chunk, BgdaWorldTex.Texture)>();
        var text = new StringBuilder();
        foreach (var cell in BgdaWorldTex.Cells(world).OrderBy(c => c.Y).ThenBy(c => c.X))
        {
            var bytes = tex.AsSpan(cell.Offset, cell.Size).ToArray();
            var chunk = BgdaWorldTex.Parse(bytes);
            var sources = chunk.Textures.Select(t => (chunk, t)).ToList();
            var same = BgdaWorldTex.Compose(sources, out _);
            Assert.That(BgdaWorldTex.Verify(same), Is.Null);
            sources.Reverse();
            var reversed = BgdaWorldTex.Compose(sources, out var numbers);
            Assert.That(BgdaWorldTex.Verify(reversed), Is.Null);

            // every texture's picture is the one it had
            var back = BgdaWorldTex.Parse(reversed);
            for (var i = 0; i < sources.Count; i += 7)
            {
                Assert.That(BgdaWorldTex.Picture(back, back.Find(numbers[i])!, out _), Is.EqualTo(BgdaWorldTex.Picture(chunk, sources[i].Item2, out _)));
            }

            text.Append(CultureInfo.InvariantCulture, $"{cell.X},{cell.Y} {Md5(same)} {Md5(reversed)} {string.Join(",", numbers.Take(3))} ok\n");
            all.AddRange(chunk.Textures.Where((_, i) => i % 4 == 0).Select(t => (chunk, t)));
        }

        var big = BgdaWorldTex.Compose(all, out _);
        Assert.That(BgdaWorldTex.Verify(big), Is.Null);
        text.Append(CultureInfo.InvariantCulture, $"all {all.Count} {big.Length} {Md5(big)} ok\n");
        Assert.That(Md5(Encoding.ASCII.GetBytes(text.ToString())), Is.EqualTo("e038832f06f62dba4c5a3aeb12842b68"));
    }

    // ── a level opened for building ──

    [TestCase("TAVERN")]
    [TestCase("CELLAR1")]
    [TestCase("TOWN")]
    [TestCase("CUTTOWN")]
    public void Area_SavedUnchangedKeepsItsTextureFileAndItsOtherArchives(string level)
    {
        var (gob, tex) = Level(level);
        var name = level.ToLowerInvariant();
        var area = BgdaArea.Open(name, gob, tex);
        var (newGob, newTex) = area.Save(out var report);
        Assert.That(newTex, Is.EqualTo(tex));
        Assert.That(report.ChunksWritten, Is.Zero);
        var before = new GobFile(EngineVersion.DarkAlliance, name + ".gob", gob);
        var after = new GobFile(EngineVersion.DarkAlliance, name + ".gob", newGob);
        Assert.That(after.Directory.Keys, Is.EqualTo(before.Directory.Keys));
        foreach (var key in before.Directory.Keys.Where(k => k != name + ".lmp"))
        {
            Assert.That(after.Directory[key].GetRawData(), Is.EqualTo(before.Directory[key].GetRawData()), key);
        }

        Dictionary<string, byte[]> was = FilesOf(gob, name), now = FilesOf(newGob, name);
        Assert.That(now.Keys, Is.EquivalentTo(was.Keys));
        foreach (var (file, data) in was.Where(f => !f.Key.EndsWith(".world", StringComparison.OrdinalIgnoreCase))) Assert.That(now[file], Is.EqualTo(data), file);

        // and opened and saved again it is the same bytes
        var (twiceGob, twiceTex) = BgdaArea.Open(name, newGob, newTex).Save(out _);
        Assert.That(twiceGob, Is.EqualTo(newGob));
        Assert.That(twiceTex, Is.EqualTo(newTex));
    }

    /// <summary>
    /// The town's east wall and two corners of the burnt town have their textures in cells past the last column of the
    /// level's table (52 where it ends at 51). Building on the level left them out, and the wall came out as a chequerboard.
    /// </summary>
    [TestCase("TOWN", 23)]
    [TestCase("CUTTOWN", 3)]
    public void Area_BuiltOn_KeepsTheTexturesPastTheTablesLastColumn(string level, int pieces)
    {
        var (gob, tex) = Level(level);
        var name = level.ToLowerInvariant();
        var world = WorldOf(gob, name);
        var last = BitConverter.ToInt32(world, 0x5C) % 100;
        var wall = BgdaWorldCollisionTests.Elements(world).Where(e => !e.IsWater && !e.IsDeleted && e.DataInfo!.TextureMod > last).ToList();
        Assert.That(wall.Count, Is.EqualTo(pieces));

        // paint one texture elsewhere, so the file is written anew
        var area = BgdaArea.Open(name, gob, tex);
        var texture = area.World.Elements.Where(e => e.TexCell % 100 < last).Select(e => area.Textures.GetValueOrDefault(e)).First(t => t != null)!;
        var picture = BgdaWorldTex.Picture(texture.Chunk, texture.Texture, out _);
        for (var i = 0; i < picture.Length; i += 4) picture[i] = (byte)(picture[i] / 2);
        area.Repaint(texture, picture);
        var (newGob, newTex) = area.Save(out _);
        Assert.That(newTex.AsSpan().SequenceEqual(tex), Is.False);

        BgdaWorldTexEdits before = new(tex, world), after = new(newTex, WorldOf(newGob, name));
        var now = BgdaWorldCollisionTests.Elements(WorldOf(newGob, name));
        foreach (var piece in wall)
        {
            var was = before.Picture(piece.DataInfo!);
            var kept = after.Picture(now[piece.ElementIndex].DataInfo!);
            Assert.That(was != null && kept != null, Is.True, $"piece {piece.ElementIndex} has its picture");
            Assert.That(kept!.Rgba.AsSpan().SequenceEqual(was!.Rgba), Is.True, $"piece {piece.ElementIndex}");
        }
    }

    // ── new levels ──

    [Test]
    public void NewArea_NamesAreChecked()
    {
        Assert.That(BgdaNewArea.CheckName("tavern2"), Is.Null);
        Assert.That(BgdaNewArea.CheckName(""), Is.Not.Null);
        Assert.That(BgdaNewArea.CheckName("ninechars"), Is.Not.Null);
        Assert.That(BgdaNewArea.CheckName("Tavern2"), Is.Not.Null);
        Assert.That(BgdaNewArea.CheckName("2tavern"), Is.Not.Null);
        Assert.That(BgdaNewArea.CheckName("my inn"), Is.Not.Null);
    }

    [Test]
    public void NewArea_AShellIsTheBuildingAlone()
    {
        var (gob, tex) = Level("TAVERN");
        var (newGob, newTex) = BgdaNewArea.Copy("tavern", gob, tex, "inn2", false, out var report);
        Assert.That(newTex, Is.EqualTo(tex));
        Assert.That(report.Archives, Is.EqualTo(new[] { "env.lmp", "waterenv.lmp", "inn2.lmp" }));
        Assert.That(report.ArchivesLeftOut, Does.Contain("bartend.lmp"));
        var files = FilesOf(newGob, "inn2");
        Assert.That(files.Keys, Is.EquivalentTo(new[] { "dialog.bin", "objects.ob", "script.scr", BgdaNewArea.ShellWorldEntry }));
        Assert.That(files[BgdaNewArea.ShellWorldEntry], Is.EqualTo(WorldOf(gob, "tavern")), "the level itself is the stock bytes");
        Assert.That(files["script.scr"], Is.Empty);
        Assert.That(files["dialog.bin"], Is.EqualTo(new byte[68]));
        var objects = BgdaAreaDoor.Objects(newGob, "inn2");
        Assert.That(objects[0].Name, Is.EqualTo("Player1"));
        Assert.That(objects[0].Properties, Is.EqualTo(new[] { "default=1" }));
        Assert.That(objects.Count(o => o.Name == "Player1"), Is.EqualTo(1));
        Assert.That(objects.Select(o => o.Name), Does.Not.Contain("Bartender").And.Not.Contain("SaveCrystal").And.Not.Contain("PushTrigger"));
        Assert.That(objects.Count(o => o.Name.Contains("Light")), Is.EqualTo(9));
        Assert.That(objects.Single(o => o.Name == "DoorSwing").Properties, Is.Empty, "the door's key isn't this level's");
        Assert.That(objects.Count(o => o.Name == "Torch"), Is.EqualTo(2));

        Assert.That(() => BgdaNewArea.Copy("tavern", gob, tex, "tavern", false, out _), Throws.ArgumentException);
        Assert.That(() => BgdaNewArea.Copy("tavern", gob, tex, "Bad Name", false, out _), Throws.ArgumentException);
        Assert.That(() => BgdaNewArea.Copy("cellar1", gob, tex, "inn2", false, out _), Throws.InstanceOf<InvalidDataException>());
    }

    [Test]
    public void NewArea_EverythingComesAlongUnderTheNewName()
    {
        var (gob, tex) = Level("TAVERN");
        var (newGob, _) = BgdaNewArea.Copy("tavern", gob, tex, "inn3", true, out var report);
        Assert.That(newGob, Has.Length.EqualTo(gob.Length));
        Assert.That(report.ArchivesLeftOut, Is.Empty);
        Dictionary<string, byte[]> was = FilesOf(gob, "tavern"), now = FilesOf(newGob, "inn3");
        Assert.That(now.Keys, Does.Contain("inn3.uni").And.Contain("inn3_sp.uni").And.Contain("act1.uni").And.Not.Contain("tavern.uni"));
        Assert.That(now["inn3_fr.uni"], Is.EqualTo(was["tavern_fr.uni"]));
        Assert.That(now["objects.ob"], Is.EqualTo(was["objects.ob"]));
        Assert.That(now["script.scr"], Is.EqualTo(was["script.scr"]));
    }

    [Test]
    public void NewArea_AnEmptyLevelIsAFloorWithAnEdge()
    {
        var (gob, tex) = Level("TAVERN");
        var source = BgdaArea.Open("tavern", gob, tex);
        Assert.That(BgdaNewArea.FloorPieces(source).Select(f => f.Element), Does.Contain(57).And.Contain(74));
        var (newGob, newTex) = BgdaNewArea.Empty("hall1", 8, 6, source, 57, out var report);
        Assert.That(report.Pieces, Is.EqualTo(48));
        Assert.That(report.Archives, Is.EqualTo(new[] { "env.lmp", "waterenv.lmp", "hall1.lmp" }));
        var world = WorldOf(newGob, "hall1");
        var parts = BgdaWorldParts.Read(world);
        Assert.That(parts.Write(), Is.EqualTo(world));
        Assert.That(parts.Elements.Select(e => e.MeshKey).Distinct().Count(), Is.EqualTo(1), "one mesh, drawn 48 times");

        // the automap and the path grid are the Python tools' for the same rectangle
        Assert.That(Md5(parts.Automap!), Is.EqualTo("7f3f80748334c04beaabdcb64e3b0918"));
        var path = new byte[parts.Path.Length * 2];
        Buffer.BlockCopy(parts.Path, 0, path, 0, path.Length);
        Assert.That(Md5(path), Is.EqualTo("8975213881e9eee748aee20cc6cf512b"));

        // a hero stands on it, walks across it, and is stopped at its edge
        Assert.That(parts.Floor(0, 0, 20), Is.EqualTo(0));
        Assert.That(parts.Sweep(0, 0, 0, 100, 0), Is.EqualTo(1));
        Assert.That(parts.Sweep(200, 0, 0, 100, 0), Is.LessThan(1));
        Assert.That(parts.Sweep(0, 150, 0, 0, 100), Is.LessThan(1));
        Assert.That(Enumerable.Range(0, parts.LightCols * parts.LightRows).All(i => parts.IsLit(i % parts.LightCols, i / parts.LightCols)));

        var objects = BgdaAreaDoor.Objects(newGob, "hall1");
        Assert.That(objects[0].Name, Is.EqualTo("Player1"));
        Assert.That(objects.Count(o => o.Name.Contains("Light")), Is.EqualTo(9));

        // it opens as a level, every piece with its texture, and saves as it is
        var area = BgdaArea.Open("hall1", newGob, newTex);
        Assert.That(area.Textures, Has.Count.EqualTo(48));
        var (again, againTex) = area.Save(out _);
        Assert.That(again, Is.EqualTo(newGob));
        Assert.That(againTex, Is.EqualTo(newTex));
        Assert.That(() => BgdaNewArea.Empty("hall1", 200, 40, source, 57, out _), Throws.ArgumentException);
        Assert.That(() => BgdaNewArea.Empty("hall1", 2, 2, source, 42, out _), Throws.ArgumentException, "the staircase's room isn't a floor");
    }

    [Test]
    public void Place_MonstersGoRoundWhatWasSetDown()
    {
        var (gob, tex) = Level("TAVERN");
        var tavern = BgdaArea.Open("tavern", gob, tex);
        var (hall, hallTex) = BgdaNewArea.Empty("hall1", 8, 6, tavern, 57, out _);
        var area = BgdaArea.Open("hall1", hall, hallTex);
        area.Place(tavern.Lift(new[] { 52 }), 6, -5, 0, 0, BgdaPieceCollision.Box);
        var (newGob, _) = area.Save(out _);
        var parts = BgdaWorldParts.Read(WorldOf(newGob, "hall1"));
        var steps = new[] { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };
        int open = 0, shut = 0;
        for (var j = 1; j < parts.PathRows - 1; j++)
        for (var i = 1; i < parts.PathCols - 1; i++)
        {
            // cell (i, j) is the place (24 i, 24 j) itself: there the game sends a monster (FUN_00147E88)
            double x = (parts.PathX0 + i) * 24, y = (parts.PathY0 + j) * 24;
            for (var k = 0; k < 8; k++)
            {
                double dx = steps[k].Item1 * 24, dy = steps[k].Item2 * 24;
                double here = parts.Floor(x, y, 20), there = parts.Floor(x + dx, y + dy, 20);
                var clear = here > -1000 && there > -1000 && Math.Abs(here - there) < BgdaWorldParts.Step
                            && parts.Sweep(x, y, here, dx, dy) >= 1 && parts.Sweep(x + dx, y + dy, there, -dx, -dy) >= 1;
                var way = (parts.Path[(j * parts.PathCols) + i] & (1 << k)) != 0;
                Assert.That(way, Is.EqualTo(clear), $"from {x}, {y} by {dx}, {dy}");
                if (way) open++;
                else if (Math.Abs(x) < 120 && Math.Abs(y) < 90) shut++;
            }
        }

        Assert.That(open, Is.GreaterThan(400));
        Assert.That(shut, Is.GreaterThan(8), "the thing set down is in the way");
    }

    [Test]
    public void NewArea_AWideFloorHasItsCollisionInTilesAndABigAutomap()
    {
        var (gob, tex) = Level("TAVERN");
        var source = BgdaArea.Open("tavern", gob, tex);
        var piece = source.World.Elements[57].Bounds;
        int columns = (int)(6000 / Math.Round(piece[3] - piece[0])), rows = (int)(2400 / Math.Round(piece[4] - piece[1]));
        var (newGob, _) = BgdaNewArea.Empty("hall2", columns, rows, source, 57, out _);
        var world = WorldOf(newGob, "hall2");
        var parts = BgdaWorldParts.Read(world);
        Assert.That(parts.Write(), Is.EqualTo(world));
        Assert.That(parts.Records, Has.Count.GreaterThan(500));
        Assert.That(parts.Records.Select(r => r.Patch).Distinct().Count(), Is.LessThan(16), "tiles that look the same are stored once");
        Assert.That(BgdaAutomapTex.Decode(parts.Automap!, 0).Width, Is.GreaterThan(700));

        // the same floor to walk on, and the same edge
        var collision = BgdaWorldCollision.Read(world)!;
        double x1 = columns * Math.Round(piece[3] - piece[0]) / 2, y1 = rows * Math.Round(piece[4] - piece[1]) / 2;
        for (var x = -x1 + 40; x < x1 - 160; x += 116)
        {
            Assert.That(collision.Floor(x, 0, 20), Is.EqualTo(0));
            Assert.That(collision.Sweep(x, x % 700, 0, 120, 0, 12, 1), Is.EqualTo(1));
        }

        Assert.That(collision.Sweep(x1 - 60, 0, 0, 100, 0, 12, 1), Is.LessThan(1));
        Assert.That(collision.Sweep(0, -y1 + 60, 0, 0, -100, 12, 1), Is.LessThan(1));
    }

    // ── a piece that swings ──

    /// <summary>
    /// The turn each hung piece gets. Pieces hung these eight ways were opened in the game's own code (FUN_001467E8, FUN_001AF510, FUN_00146B98 of
    /// SLES_506.72, run in emulation on 27 December 2026) with player 1 on either side: each was found by its DoorSwing, stayed on its hinge and in
    /// its box, turned 122 degrees, and went away from him or towards him as asked.
    /// </summary>
    [TestCase(4, false, 90, -1, 0)]
    [TestCase(4, true, 90, 1, 0)]
    [TestCase(5, false, 270, 1, 0)]
    [TestCase(5, true, 270, -1, 0)]
    [TestCase(6, false, 0, 0, 1)]
    [TestCase(6, true, 0, 0, -1)]
    [TestCase(7, false, 180, 0, -1)]
    [TestCase(7, true, 180, 0, 1)]
    public void Swing_AHungPieceStaysInItsPlaceAndIsADoorOfTheLevel(int side, bool towards, int leaf, int cosine, int sine)
    {
        var (gob, tex) = Level("TAVERN");
        foreach (var number in new[] { 16, 43 })
        {
            var area = BgdaArea.Open("tavern", gob, tex);
            var e = area.World.Elements[number];
            string Corners(BgdaWorldParts.Element x) => string.Join("\n", BgdaPieceMesh.Triangles(x.Mesh).Select(t => (Place: BgdaPieceMesh.Place(x, t), Uv: new[] { t.UvA, t.UvB, t.UvC }))
                .Where(t => t.Place.Distinct().Count() == 3)
                .Select(t => string.Join(" ", Enumerable.Range(0, 3).Select(k => $"{t.Place[k]}{t.Uv[k]}").OrderBy(c => c, StringComparer.Ordinal))).OrderBy(c => c, StringComparer.Ordinal));
            var (before, records, objects, bounds) = (Corners(e), area.World.Records.Count, area.Objects.Count, (float[])e.Bounds.Clone());
            var hinge = BgdaArea.HingePlaces(e)[side];
            var report = area.MakeDoor(number, hinge.X, hinge.Y, towards, new[] { "callName=Case" });
            Assert.That(Corners(e), Is.EqualTo(before), "shut, it is drawn as it was, corner by corner");
            Assert.That(report.Leaf, Is.EqualTo(leaf));
            Assert.That(((short)(e.Flags >> 16), e.Sin, e.Flags & 0xFFFF), Is.EqualTo(((short)(cosine * 32767), (short)(sine * 32767), 0x22u)));

            // the box is round enough for every place it swings through, and no higher
            Assert.That(e.Bounds[3] - e.Bounds[0], Is.EqualTo(2 * report.Reach).Within(0.01));
            Assert.That((e.Bounds[2], e.Bounds[5]), Is.EqualTo((bounds[2], bounds[5])));

            var back = BgdaArea.Open("tavern", area.Save(out _).Gob, area.Save(out _).Tex);
            Assert.That(back.World.Doors, Has.Count.EqualTo(2));
            var door = back.World.Doors[1];
            Assert.That(ReferenceEquals(door.Pieces.Single(), back.World.Elements[number]), Is.True);
            Assert.That((door.X, door.Y, door.Z, door.Cos, door.Sin), Is.EqualTo((e.Position[0], e.Position[1], e.Position[2], (short)(cosine * 32767), (short)(sine * 32767))));
            Assert.That(Corners(back.World.Elements[number]), Is.EqualTo(before));
            Assert.That(back.World.Records, Has.Count.EqualTo(records + 1));
            Assert.That(ReferenceEquals(door.Record, back.World.Records[^1]), Is.True);
            Assert.That((door.Record!.Flags, (double)door.Record.X, (double)door.Record.Y), Is.EqualTo(((ushort)0, Math.Round(report.Hinge.X), Math.Round(report.Hinge.Y))));
            var swing = back.Objects[^1];
            Assert.That((back.Objects.Count, swing.Name, swing.GetProperty("callName")), Is.EqualTo((objects + 1, "DoorSwing", "Case")));
            Assert.That(swing.Floats, Is.EqualTo(new[] { (float)report.Hinge.X, (float)report.Hinge.Y, (float)report.Hinge.Z }));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Vanish_PiecesStayWhereTheyAreAndAreFarAwayAfterOneFrame(bool ground)
    {
        var (gob, tex) = Level("TAVERN");
        var area = BgdaArea.Open("tavern", gob, tex);
        var numbers = new[] { 43, 16, 17 };
        var pieces = numbers.Select(n => area.World.Elements[n]).ToList();
        List<string> Corners(IEnumerable<BgdaWorldParts.Element> list) => list.SelectMany(x => BgdaPieceMesh.Triangles(x.Mesh).Select(t => (Place: BgdaPieceMesh.Place(x, t), Uv: new[] { t.UvA, t.UvB, t.UvC })))
            .Where(t => t.Place.Distinct().Count() == 3)
            .Select(t => string.Join(" ", Enumerable.Range(0, 3).Select(k => $"{t.Place[k]}{t.Uv[k]}").OrderBy(c => c, StringComparer.Ordinal))).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var (before, all, records, count) = (Corners(pieces), Corners(area.World.Elements), area.World.Records.Count, area.World.Elements.Count);
        var boxes = pieces.Select(p => (float[])p.Bounds.Clone()).ToList();
        var report = area.MakeVanish(numbers, "Glass", ground);

        Assert.That(Corners(pieces), Is.EqualTo(before), "until then they are drawn as they were, corner by corner");
        Assert.That(pieces.Select(p => p.Bounds), Is.EqualTo(boxes), "and left out of the picture as they were");
        Assert.That(report.Pieces, Is.EqualTo(new[] { count - 3, count - 2, count - 1 }));
        Assert.That(report.FirstFrame, Is.GreaterThan(300));
        Assert.That(report.CellsOpened, ground ? Is.GreaterThan(0) : Is.EqualTo(0));

        var back = BgdaArea.Open("tavern", area.Save(out _).Gob, area.Save(out _).Tex);
        Assert.That(Corners(back.World.Elements), Is.EqualTo(all), "nothing else in the level has moved");
        var door = back.World.Doors[1];
        Assert.That(door.Pieces.Select(p => back.World.Elements.FindIndex(e => ReferenceEquals(e, p))), Is.EqualTo(report.Pieces), "one entry, three pieces in a row");
        Assert.That(Corners(door.Pieces), Is.EqualTo(before));
        Assert.That((back.World.Records.Count, ReferenceEquals(door.Record, back.World.Records[^1])), Is.EqualTo((records + 1, true)));
        var swing = back.Objects[^1];
        Assert.That((swing.Name, swing.GetProperty("callName"), swing.GetProperty("sound")), Is.EqualTo(("DoorSwing", "Glass", "none")));
        Assert.That((swing.Floats[0] * 4, swing.Floats[1] * 4), Is.EqualTo(((float)door.X, (float)door.Y)), "it stands on the hinge, where the game looks for the door");

        // turned by what the game turns a door in its first frame, not a corner is left within 300 units of where it was
        var (sine, cosine) = Math.SinCos(3.3 * Math.PI / 180.0);
        foreach (var way in new[] { 1, -1 })
        foreach (var piece in door.Pieces)
        foreach (var p in BgdaPieceMesh.Triangles(piece.Mesh).SelectMany(t => BgdaPieceMesh.Place(piece, t)))
        {
            double x = p.X - (door.X / 4.0), y = p.Y - (door.Y / 4.0);
            Assert.That(Math.Abs((x * way * sine) + (y * cosine) - y), Is.GreaterThan(300));
        }
    }

    [Test]
    public void Vanish_WhatCantBeIsRefused()
    {
        var (gob, tex) = Level("TAVERN");
        var area = BgdaArea.Open("tavern", gob, tex);
        Assert.That(() => area.MakeVanish(Array.Empty<int>(), "Glass", false), Throws.InvalidOperationException);
        Assert.That(() => area.MakeVanish(new[] { 16, 7 }, "Glass", false), Throws.InvalidOperationException.With.Message.Contains("swings already"));
        var plate = BgdaNewArea.FloorPieces(area)[0].Element;
        Assert.That(() => area.MakeVanish(new[] { plate }, "Glass", true), Throws.InvalidOperationException.With.Message.Contains("units tall"));
        Assert.That((area.World.Doors.Count, area.Objects.Count(o => o.Name == "DoorSwing")), Is.EqualTo((1, 1)), "and nothing has changed");
    }

    [Test]
    public void Swing_AShutDoorStopsAHeroAndAnOpenOneLetsHimThrough()
    {
        var (gob, tex) = Level("TAVERN");
        var tavern = BgdaArea.Open("tavern", gob, tex);
        var (newGob, newTex) = BgdaNewArea.Empty("hall", 6, 6, tavern, BgdaNewArea.FloorPieces(tavern)[0].Element, out _);
        var area = BgdaArea.Open("hall", newGob, newTex);
        var number = area.World.Elements.Count;
        area.Place(tavern.Lift(new[] { 43 }), 0, 0, 0, 0, BgdaPieceCollision.Shape);
        var b = area.World.Elements[number].Bounds;
        Assert.That(area.World.Sweep(0, b[1] - 40, 0, 0, b[4] - b[1] + 80), Is.LessThan(1), "it stands in the way as any piece does");
        var report = area.MakeDoor(number, b[0], (b[1] + b[4]) / 2.0);
        Assert.That(report.CellsCleared, Is.GreaterThan(0));
        var hall = BgdaWorldParts.Read(WorldOf(area.Save(out _).Gob, "hall"));
        var record = hall.Doors.Single().Record!;
        Assert.That(hall.Sweep(0, b[1] - 40, 0, 0, b[4] - b[1] + 80), Is.LessThan(1), "shut");
        record.Flags |= 2;      // what the game does when it opens
        Assert.That(hall.Sweep(0, b[1] - 40, 0, 0, b[4] - b[1] + 80), Is.EqualTo(1), "open");
        Assert.That(hall.Floor(0, 0, 0), Is.EqualTo(0), "with floor where it stood");
    }

    [Test]
    public void Swing_WhatCantBeHungIsRefused()
    {
        var (gob, tex) = Level("TAVERN");
        var area = BgdaArea.Open("tavern", gob, tex);
        var b = area.World.Elements[16].Bounds;
        Assert.That(area.DoorProblem(7), Does.Contain("swings already"));
        Assert.That(area.DoorProblem(999), Does.Contain("no piece"));
        Assert.That(area.DoorProblem(16), Is.Null);
        Assert.That(() => area.MakeDoor(7, -193, 20), Throws.InvalidOperationException);
        Assert.That(() => area.MakeDoor(16, b[0] - 60, b[1]), Throws.InvalidOperationException.With.Message.Contains("from piece 16"));
        Assert.That(() => area.MakeDoor(16, (b[0] + b[3]) / 2.0, (b[1] + b[4]) / 2.0), Throws.InvalidOperationException.With.Message.Contains("middle"));
        var plate = BgdaNewArea.FloorPieces(area)[0].Element;
        var f = area.World.Elements[plate].Bounds;
        Assert.That(() => area.MakeDoor(plate, f[0], f[1]), Throws.InvalidOperationException.With.Message.Contains("units tall"));
        Assert.That(area.World.Doors, Has.Count.EqualTo(1));
        Assert.That(area.Objects.Count(o => o.Name == "DoorSwing"), Is.EqualTo(1));
        var cellar = Level("CELLAR1");
        var wet = BgdaArea.Open("cellar1", cellar.Gob, cellar.Tex);
        Assert.That(wet.DoorProblem(wet.World.Elements.FindIndex(e => e.Water != null)), Does.Contain("water"));
    }

    // ── the way between two levels ──

    [Test]
    public void Door_AddsTheTriggerTheArrivalAndTheText()
    {
        var gob = Level("TAVERN").Gob;
        var end = new BgdaDoorEnd { TriggerX = -162, TriggerY = -194, ArriveX = -150, ArriveY = -160, Icon = "up", PromptKey = "UpToRooms" };
        end.Prompts[0] = "Upstairs To The Guest Rooms";
        end.Prompts[2] = "Hinauf zu den Gästezimmern";
        Assert.That(BgdaAreaDoor.FloorAt(gob, "tavern", end.ArriveX, end.ArriveY, 20), Is.EqualTo(0));
        var before = BgdaAreaDoor.Objects(gob, "tavern");
        var newGob = BgdaAreaDoor.Add(gob, "tavern", "tavern2", end, out var report);
        var after = BgdaAreaDoor.Objects(newGob, "tavern");
        Assert.That(after, Has.Count.EqualTo(before.Count + 2));
        for (var i = 0; i < before.Count; i++)
        {
            Assert.That((after[i].Name, after[i].I6), Is.EqualTo((before[i].Name, before[i].I6)));
            Assert.That(after[i].Floats, Is.EqualTo(before[i].Floats));
            Assert.That(after[i].Properties, Is.EqualTo(before[i].Properties));
        }

        Assert.That(after[^2].Name, Is.EqualTo("PushTrigger"));
        Assert.That(after[^2].Properties, Is.EqualTo(new[] { "action=+tavern2", "message=UpToRooms", "icon=up" }));
        Assert.That(after[^1].Name, Is.EqualTo("Player1"));
        Assert.That(after[^1].Properties, Is.EqualTo(new[] { "from=tavern2" }));
        Dictionary<string, byte[]> was = FilesOf(gob, "tavern"), now = FilesOf(newGob, "tavern");
        Assert.That(UniTextFile.Read(now["tavern.uni"]).Get("UpToRooms"), Is.EqualTo("Upstairs To The Guest Rooms"));
        Assert.That(UniTextFile.Read(now["tavern_ge.uni"]).Get("UpToRooms"), Is.EqualTo("Hinauf zu den Gästezimmern"));
        Assert.That(UniTextFile.Read(now["tavern_fr.uni"]).Get("UpToRooms"), Is.EqualTo("Upstairs To The Guest Rooms"), "a language given no text takes the English");
        Assert.That(now.Keys.Where(k => now[k].AsSpan().SequenceEqual(was[k]) == false),
            Is.EquivalentTo(new[] { "objects.ob", "tavern.uni", "tavern_fr.uni", "tavern_ge.uni", "tavern_it.uni", "tavern_sp.uni" }));
        Assert.That(report.TextFiles, Has.Count.EqualTo(5));

        Assert.That(() => BgdaAreaDoor.Add(newGob, "tavern", "tavern2", end, out _), Throws.InvalidOperationException, "it already leads there");
        end.Icon = "sideways";
        Assert.That(() => BgdaAreaDoor.Add(gob, "tavern", "tavern2", end, out _), Throws.ArgumentException);
    }

    // ── pieces from another level ──

    private const string PlacedLikePython = @"5a780001 -23172 633 -300 8 117.000 -99.750 0.000 199.000 -52.750 33.250
5a780001 -23172 633 -300 8 117.000 -103.250 0.000 199.000 -52.750 33.250
5a780001 -23172 632 -620 8 116.750 -179.250 0.000 198.750 -135.000 33.250
5a780001 -23172 632 -620 8 116.750 -183.250 0.000 198.750 -132.750 33.250
89bd0001 -12539 1040 192 4 3.000 -275.000 0.000 93.000 -245.000 43.750
76410002 -12539 528 -778 4 31.264 -246.310 0.000 64.644 -213.359 73.750
cf030011 -30273 -489 -528 4 97.500 36.000 0.000 146.750 228.000 44.750
5a850001 -23170 -368 -699 5 -185.250 47.250 0.000 -164.250 136.750 124.750
5a850001 -23170 -368 -699 5 -188.000 51.000 7.500 -167.500 133.000 104.000
5a850201 -23170 -368 -699 5 -184.750 51.250 6.500 -170.250 133.000 121.250
30fd0001 30273 -1168 -960 0 -252.500 248.500 0.000 -227.500 335.500 55.500
89bb0011 -12539 -112 1040 172 23.000 -264.750 43.000 33.000 -255.250 73.750
89bf0002 12539 -193 -419 0 67.542 61.463 -1.000 100.922 94.414 72.750
5a7e0001 -23172 245 1479 -1 -396.750 21.000 0.000 -347.000 103.000 33.000
";

    [Test]
    public void ARoomOfAnotherLevelComesWithTheGroundItHasThere()
    {
        var (gob, tex) = Level("CRYPT1");
        var crypt = BgdaArea.Open("crypt1", gob, tex);
        var (tavernGob, tavernTex) = Level("TAVERN");
        var tavern = BgdaArea.Open("tavern", tavernGob, tavernTex);
        var picked = Enumerable.Range(0, crypt.World.Elements.Count).Where(i =>
        {
            var b = crypt.World.Elements[i].Bounds;
            double x = (b[0] + b[3]) / 2, y = (b[1] + b[4]) / 2;
            return (crypt.World.Elements[i].Flags & 0x20) == 0 && x is > -2403 and < -1077 && y is > -1323 and < -837;
        }).ToList();
        Assert.That(picked, Has.Count.EqualTo(69));
        var there = BgdaCollisionMap.Build(WorldOf(gob, "crypt1"), openDoors: true)!;

        foreach (var turns in new[] { 0, 1, 2, 3 })
        {
            var (made, madeTex) = BgdaNewArea.Empty("crypt9", 30, 30, tavern, BgdaNewArea.FloorPieces(tavern)[0].Element, out _);
            var area = BgdaArea.Open("crypt9", made, madeTex);
            var report = area.Place(crypt.Lift(picked), 100, -40, null, turns, BgdaPieceCollision.OwnLevel, crypt);
            Assert.That(report.Ground!.Records, Is.GreaterThan(30));
            Assert.That(report.Ground.OfDoors, Is.EqualTo(crypt.World.Doors.Count(d => d.Record!.MinX < -1080 && d.Record.MaxX > -2400 && d.Record.MinY < -840 && d.Record.MaxY > -1320)));
            var here = BgdaCollisionMap.Build(WorldOf(area.Save(out _).Gob, "crypt9"))!;
            int same = 0, of = 0;
            for (var x = -2390.0; x < -1090; x += 4)
            for (var y = -1310.0; y < -850; y += 4)
            {
                // the middle of the pieces, (-1740, -1080), is set down at (100, -40)
                double dx = x + 1740, dy = y + 1080;
                var (tx, ty) = turns switch { 1 => (-dy, dx), 2 => (-dx, -dy), 3 => (dy, -dx), _ => (dx, dy) };
                var (ax, ay) = there.CellAt(x, y);
                var (bx, by) = here.CellAt(tx + 100, ty - 40);
                int a = there.IndexOf(ax, ay), b = here.IndexOf(bx, by);
                if (!there.HasFloor(a)) continue;
                of++;
                if (Math.Max(0, (int)there.Heights[a]) == here.Heights[b] && there.Blocks(a) == here.Blocks(b) && there.BlocksMonstersOnly(a) == here.BlocksMonstersOnly(b)) same++;
            }

            Assert.That(same / (double)of, Is.GreaterThan(0.97), $"{same} of {of} cells after {turns} quarter turns");
        }

        // a piece that wasn't picked keeps its record, and the level has to be there
        var one = picked.MaxBy(i => crypt.World.Elements[i].Bounds is var b ? (b[3] - b[0]) * (b[4] - b[1]) : 0);
        var (gob2, tex2) = BgdaNewArea.Empty("crypt9", 30, 30, tavern, BgdaNewArea.FloorPieces(tavern)[0].Element, out _);
        var small = BgdaArea.Open("crypt9", gob2, tex2);
        var records = small.World.Records.Count;
        var alone = small.Place(crypt.Lift(new[] { one }), 0, 0, 0, 0, BgdaPieceCollision.OwnLevel, crypt);
        Assert.That(alone.Ground!.OfOthers, Is.GreaterThan(0));
        Assert.That(small.World.Records, Has.Count.EqualTo(records + alone.Ground.Records));
        Assert.That(() => small.Place(crypt.Lift(new[] { one }), 0, 0, 0, 0, BgdaPieceCollision.OwnLevel), Throws.InstanceOf<ArgumentException>());

        // the Tavern has one record for all of its ground: a table brings the part of it that it stands on
        var inn = BgdaArea.Open("crypt9", gob2, tex2);
        var table = inn.Place(tavern.Lift(new[] { 52, 121, 122, 54 }), 0, 0, 0, 0, BgdaPieceCollision.OwnLevel, tavern);
        Assert.That(table.Ground!.Records, Is.EqualTo(1));
        Assert.That(table.Ground.Cells, Is.InRange(100, 1500));
    }

    [Test]
    public void Pieces_FromTheThievesGuildAreSetDownInTheTavernAsThePythonToolsSetThem()
    {
        var (gob, tex) = Level("TAVERN");
        var (thievesGob, thievesTex) = Level("THIEVES1");
        var area = BgdaArea.Open("tavern", gob, tex);
        var thieves = BgdaArea.Open("thieves1", thievesGob, thievesTex);
        var text = new StringBuilder();
        var reports = new List<BgdaArea.PlaceReport>();
        void Put(string pieces, double x, double y, double? z, int turn, BgdaPieceCollision kind)
        {
            var report = area.Place(thieves.Lift(pieces.Split(',').Select(int.Parse)), x, y, z, turn, kind);
            reports.Add(report);
            foreach (var e in report.Elements)
            {
                text.Append(CultureInfo.InvariantCulture, $"{e.Flags:x} {e.Sin} {e.Position[0]} {e.Position[1]} {e.Position[2]} ");
                text.Append(string.Join(" ", e.Bounds.Select(b => b.ToString("0.000", CultureInfo.InvariantCulture)))).Append('\n');
            }
        }

        Put("10,11", 158, -78, 0, 3, BgdaPieceCollision.Box);
        Put("16,17", 158, -158, 0, 3, BgdaPieceCollision.Box);
        Put("29", 48, -260, 0, 0, BgdaPieceCollision.Shape);
        Put("176", 48, -230, 0, 0, BgdaPieceCollision.Shape);
        Put("162", 122, 132, 0, 1, BgdaPieceCollision.Shape);
        Put("227,228,229", -176, 92, 0, 3, BgdaPieceCollision.Box);
        Put("59", -240, 292, 0, 1, BgdaPieceCollision.Box);
        Put("48", 28, -260, 43, 0, BgdaPieceCollision.None);
        Put("176", 84, 78, null, 2, BgdaPieceCollision.Shape);
        Put("9", -372, 62, 0, 0, BgdaPieceCollision.Box);
        Assert.That(text.ToString(), Is.EqualTo(PlacedLikePython.Replace("\r", "")));
        Assert.That(reports[7].CollisionCells, Is.Zero, "a candle stops nobody");
        Assert.That(reports[4].CollisionCells, Is.GreaterThan(400), "the long table does");
        Assert.That(reports[8].NewTextures, Is.EqualTo(1), "the second chair stands in another texture cell, which gets its own copy of the texture");
        var third = area.Place(thieves.Lift(new[] { 176 }), 160, 78, null, 0, BgdaPieceCollision.Shape);
        Assert.That(third.NewTextures, Is.Zero, "a third chair in that cell shares it");

        var before = BgdaWorldParts.Read(WorldOf(gob, "tavern"));
        Assert.That(before.Sweep(60, 132, 0, 60, 0), Is.EqualTo(1), "the hall was open there");
        var (newGob, newTex) = area.Save(out var saved);
        Assert.That(saved.Pieces, Is.EqualTo(167));
        var world = WorldOf(newGob, "tavern");
        var parts = BgdaWorldParts.Read(world);
        Assert.That(parts.Sweep(60, 132, 0, 60, 0), Is.LessThan(1), "the long table stops a hero");
        Assert.That(parts.Doors, Has.Count.EqualTo(1));

        // the level reads back: every piece has its texture, in a chunk that checks out; the kd-tree finds every piece
        var back = BgdaArea.Open("tavern", newGob, newTex);
        Assert.That(back.Textures, Has.Count.EqualTo(167));
        foreach (var cell in BgdaWorldTex.Cells(world)) Assert.That(BgdaWorldTex.Verify(newTex.AsSpan(cell.Offset, cell.Size).ToArray()), Is.Null);
        var picture = back.Textures[back.World.Elements[^2]];
        var lifted = thieves.Lift(new[] { 9 })[0].Texture!;
        Assert.That(BgdaWorldTex.Picture(picture.Chunk, picture.Texture, out _), Is.EqualTo(BgdaWorldTex.Picture(lifted.Chunk, lifted.Texture, out _)),
            "the bed's texture came along bit for bit");
        for (var x = -460f; x < 260; x += 53)
        for (var y = -340f; y < 400; y += 47)
        {
            var expected = Enumerable.Range(0, parts.Elements.Count).Where(i =>
                parts.Elements[i].Bounds[0] <= x + 60 && x <= parts.Elements[i].Bounds[3] && parts.Elements[i].Bounds[1] <= y + 60 && y <= parts.Elements[i].Bounds[4]);
            Assert.That(BgdaWorldTree.Query(world, x, y, x + 60, y + 60).OrderBy(i => i), Is.EqualTo(expected));
        }
    }

    [Test]
    public void Pieces_ATintIsSharedAndTheLightGainsWarmTheThievesFurnitureForTheTavern()
    {
        var (gob, tex) = Level("TAVERN");
        var area = BgdaArea.Open("tavern", gob, tex);
        var table = area.Lift(new[] { 52 })[0];
        var warm = area.Tinted(table.Texture!, 1.3, 1.0, 0.9);
        Assert.That(area.Tinted(table.Texture!, 1.3, 1.0, 0.9), Is.SameAs(warm));
        Assert.That(area.Tinted(table.Texture!, 1.0, 1.0, 1.0), Is.SameAs(table.Texture));
        var plain = BgdaWorldTex.Picture(table.Texture!.Chunk, table.Texture.Texture, out _);
        Assert.That(warm.Picture![0], Is.EqualTo((byte)Math.Min(255, Math.Round(plain[0] * 1.3))));
        Assert.That(warm.Picture[3], Is.EqualTo(plain[3]), "alpha is left alone");

        ObjectData Light(string name, float r, float g, float b) => new(name, 0, new[] { r, g, b }, new List<string>());
        var thieves = new[] { Light("Ambient_Light", 41, 82, 118), Light("Directional_Light", 113, 92, 57) };
        var gains = BgdaArea.LightGains(thieves, area.Objects);
        Assert.That(gains.Red, Is.EqualTo(1.32).Within(0.02));
        Assert.That(gains.Green, Is.EqualTo(1));
        Assert.That(gains.Blue, Is.EqualTo(0.87).Within(0.02));
        Assert.That(BgdaArea.LightGains(Array.Empty<ObjectData>(), area.Objects), Is.EqualTo((1.0, 1.0, 1.0)));
    }

    // ── holes ──

    [Test]
    public void Hole_SwitchesOffTheTrianglesInsideAndClosesTheFloor()
    {
        var (gob, tex) = Level("TAVERN");
        var area = BgdaArea.Open("tavern", gob, tex);
        var meshes = area.World.Elements.Select(e => e.Mesh).ToList();
        var cells = (short[])area.World.Records[0].Patch.Cells.Clone();
        var report = area.CutHole(-190, -160, -100, -60, -1, 1);
        Assert.That(report.Triangles, Is.EqualTo(31));
        Assert.That(report.Pieces, Is.EqualTo(3));
        Assert.That(report.CellsClosed, Is.EqualTo(573));
        var changed = 0;
        for (var i = 0; i < meshes.Count; i++)
        {
            var e = area.World.Elements[i];
            if (ReferenceEquals(e.Mesh, meshes[i])) continue;
            changed++;
            for (var k = 0; k < e.Mesh.Length; k++)
            {
                if (e.Mesh[k] != meshes[i][k]) Assert.That(k % 2 == 1 && e.Mesh[k] == (meshes[i][k] | 0x80));
            }

            // what is left is every triangle with a corner outside the box
            var element = new BgdaWorldParts.Element { Mesh = meshes[i], Flags = e.Flags, Sin = e.Sin, Position = e.Position };
            var outside = BgdaPieceMesh.Triangles(meshes[i]).Count(t => BgdaPieceMesh.Place(element, t)
                .Any(p => p.X < -190.01 || p.X > -99.99 || p.Y < -160.01 || p.Y > -59.99 || Math.Abs(p.Z) > 1.01));
            Assert.That(BgdaPieceMesh.Triangles(e.Mesh), Has.Count.EqualTo(outside));
        }

        Assert.That(changed, Is.EqualTo(3));
        var now = area.World.Records[0].Patch.Cells;
        for (var i = 0; i < cells.Length; i++)
        {
            if (now[i] != cells[i]) Assert.That(now[i], Is.EqualTo((short)(cells[i] | 1)), "a closed cell keeps its height");
        }

        var (newGob, _) = area.Save(out var saved);
        Assert.That(saved.PathCellsChanged, Is.GreaterThan(0));
        var parts = BgdaWorldParts.Read(WorldOf(newGob, "tavern"));
        Assert.That(parts.Sweep(-60, -110, 0, -60, 0), Is.LessThan(1), "a hero walking at the hole is stopped at its edge");
        Assert.That(BgdaWorldParts.Read(WorldOf(gob, "tavern")).Sweep(-60, -110, 0, -60, 0), Is.EqualTo(1));
    }

    // what a level draws: every triangle with its place, picture and texture coordinates, and how often
    private static Dictionary<string, int> Drawn(BgdaArea area)
    {
        var drawn = new Dictionary<string, int>();
        foreach (var e in area.World.Elements.Where(e => e.Mesh.Length > 0))
        foreach (var t in BgdaPieceMesh.Triangles(e.Mesh))
        {
            var key = $"{e.TexCell} {e.TexNum} {e.Flags} {string.Join(' ', BgdaPieceMesh.Place(e, t))} {t.UvA} {t.UvB} {t.UvC}";
            drawn[key] = drawn.GetValueOrDefault(key) + 1;
        }

        return drawn;
    }

    // The Town has one stretch of wall in twelve places. A doorway through two of them takes only the strips it touches
    // out of the shared mesh: the ten other houses look as they did, and it costs 16 KB instead of 160.
    [Test]
    public void Hole_InAMeshOtherPlacesUse_LeavesThemWholeAndCopiesOnlyTheStripsItTouches()
    {
        var (gob, tex) = Level("TOWN");
        var area = BgdaArea.Open("town", gob, tex);
        var before = Drawn(area);
        var pieces = area.World.Elements.Count;
        var key = area.World.Elements[283].MeshKey;
        var places = area.World.Elements.Count(e => e.MeshKey == key);
        Assert.That(places, Is.EqualTo(12));
        var size = area.World.Elements[283].Mesh.Length;

        var report = area.CutHole(750, -413, 752, -333, 2.9, 110, new[] { 283, 318 }, false);
        Assert.That(report.Triangles, Is.EqualTo(261));
        Assert.That(report.Pieces, Is.EqualTo(2));
        Assert.That((report.PlacesDivided, report.PiecesAdded, area.World.Elements.Count), Is.EqualTo((12, 12, pieces + 12)));
        Assert.That(report.MeshBytes, Is.InRange(1, 20 * 1024));
        Assert.That(size * 2, Is.GreaterThan(150 * 1024), "what a copy for each would have taken");

        void OnlyTheDoorwayIsGone(Dictionary<string, int> after)
        {
            Assert.That(after.All(d => before.GetValueOrDefault(d.Key) >= d.Value), "nothing new is drawn");
            Assert.That(before.Values.Sum() - after.Values.Sum(), Is.EqualTo(261));
        }

        OnlyTheDoorwayIsGone(Drawn(area));
        foreach (var e in area.World.Elements.Skip(pieces))
        {
            Assert.That(area.Textures.ContainsKey(e), "every new piece has its picture");
        }

        // saved and read again: each new piece is in the drawing tree, and draws the same
        var (newGob, newTex) = area.Save(out _);
        var world = WorldOf(newGob, "town");
        Assert.That(BgdaWorldTree.Describe(world).Elements, Has.Count.EqualTo(pieces + 12));
        var again = BgdaArea.Open("town", newGob, newTex);
        Assert.That(again.World.Elements.Skip(pieces).Select(e => e.MeshKey).Distinct().Count(), Is.EqualTo(3), "one for the ten, one each for the two");
        Assert.That(Drawn(again).Values.Sum(), Is.EqualTo(before.Values.Sum() - 261));
    }

    [Test]
    public void Mesh_WithSomeOfItsChunks_DrawsTheirTriangles()
    {
        var (gob, tex) = Level("TAVERN");
        var area = BgdaArea.Open("tavern", gob, tex);
        foreach (var mesh in area.World.Elements.Where(e => e.Mesh.Length > 0).Select(e => e.Mesh).Take(60))
        {
            var chunks = BgdaPieceMesh.Chunks(mesh);
            var all = BgdaPieceMesh.Triangles(mesh);
            Assert.That(chunks.Sum(c => c.Triangles), Is.EqualTo(all.Count));
            string Text(BgdaPieceMesh.Triangle t) => $"{string.Join(',', t.A)} {string.Join(',', t.B)} {string.Join(',', t.C)} {t.UvA} {t.UvB} {t.UvC}";
            var even = BgdaPieceMesh.Triangles(BgdaPieceMesh.Keep(mesh, c => c % 2 == 0)).Select(Text).ToList();
            var odd = BgdaPieceMesh.Triangles(BgdaPieceMesh.Keep(mesh, c => c % 2 == 1)).Select(Text).ToList();
            var expected = new[] { new List<string>(), new List<string>() };
            var at = 0;
            for (var c = 0; c < chunks.Count; c++)
            {
                expected[c % 2].AddRange(all.Skip(at).Take(chunks[c].Triangles).Select(Text));
                at += chunks[c].Triangles;
            }

            Assert.That(even, Is.EqualTo(expected[0]));
            Assert.That(odd, Is.EqualTo(expected[1]));
            Assert.That(BgdaPieceMesh.Keep(mesh, _ => true), Is.EqualTo(mesh));
        }
    }

    // ── taking pieces out, and the floor's shadows ──

    [Test]
    public void Floor_OldShadowsArePaintedOutNewOnesInAndTheFloorUnderTheBarIsLaid()
    {
        var (gob, tex) = Level("TAVERN");
        var source = BgdaArea.Open("tavern", gob, tex);
        var (shellGob, shellTex) = BgdaNewArea.Copy("tavern", gob, tex, "tavern2", false, out _);
        var area = BgdaArea.Open("tavern2", shellGob, shellTex);

        // the bar and what stood on it go, and the door with its collision record; a table of the hall moves to the south-east room
        var bar = new[] { 0, 1, 2, 3, 70, 4, 5, 10, 14, 15, 20, 22, 25, 26, 46, 79, 84, 86, 89, 76, 80, 82, 83, 88, 77, 90, 91, 111, 112, 113, 120, 108, 7 };
        var table = area.Lift(new[] { 52, 121, 122, 54 });
        Assert.That(area.Remove(bar.Concat(new[] { 52, 121, 122, 54 }), true), Is.GreaterThan(1000));
        Assert.That(area.World.Doors, Is.Empty);
        Assert.That(area.World.Records, Has.Count.EqualTo(1));
        area.Place(table, 60, -150, null, 1, BgdaPieceCollision.Shape);

        var report = BgdaFloorPaint.Run(area, source);
        Assert.That(report.FloorZ, Is.Zero);
        Assert.That((report.PeriodX, report.PeriodY), Is.EqualTo((64.0, 64.0)), "the flagstones repeat every 64 units");
        Assert.That(report.Light.X, Is.EqualTo(0.707).Within(0.01));
        Assert.That(report.PiecesGone, Is.GreaterThanOrEqualTo(25));
        Assert.That(report.PiecesNew, Is.EqualTo(4));
        Assert.That(report.Cleaned, Is.GreaterThan(50000));
        Assert.That(report.Copied, Is.GreaterThan(report.Cleaned * 0.95), "nearly every shadowed texel found clean floor to copy");
        Assert.That(report.Shaded, Is.GreaterThan(2000));
        Assert.That(report.TilesAdded, Is.GreaterThan(5), "the Tavern has no floor under its bar");
        Assert.That(report.TexturesPainted, Is.GreaterThan(3));

        // where the bar's shadow lay the floor is now about as bright as the open floor beside it
        var (builtGob, builtTex) = area.Save(out var saved);
        Assert.That(saved.TexturesPainted, Is.GreaterThan(report.TilesAdded));
        Assert.That(saved.TexturePieces, Is.LessThanOrEqualTo(28), "no more texture memory than the Tavern");
        var built = BgdaArea.Open("tavern2", builtGob, builtTex);
        Assert.That(built.World.Elements, Has.Count.EqualTo(area.World.Elements.Count));

        // painted again from the same source nothing more is laid, and a third time nothing changes at all
        var second = BgdaFloorPaint.Run(built, source);
        Assert.That(second.TilesAdded, Is.Zero);
        Assert.That(second.Cleaned, Is.EqualTo(report.Cleaned).Within(report.Cleaned / 50));
        var (secondGob, secondTex) = built.Save(out _);
        var third = BgdaArea.Open("tavern2", secondGob, secondTex);
        BgdaFloorPaint.Run(third, source);
        var (thirdGob, thirdTex) = third.Save(out _);
        Assert.That(thirdGob, Is.EqualTo(secondGob));
        Assert.That(thirdTex, Is.EqualTo(secondTex));
    }

    [Test]
    public void Floor_AFloorLaidElsewhereOnlyGetsItsNewFurnituresShadows()
    {
        var (gob, tex) = Level("TAVERN");
        var source = BgdaArea.Open("tavern", gob, tex);
        var (hallGob, hallTex) = BgdaNewArea.Empty("hall1", 8, 6, source, 74, out _);
        var area = BgdaArea.Open("hall1", hallGob, hallTex);
        area.Place(source.Lift(new[] { 52, 121, 122, 54 }), 0, 0, 0, 0, BgdaPieceCollision.Shape);
        var report = BgdaFloorPaint.Run(area, source);
        Assert.That(report.PiecesGone, Is.Zero, "the Tavern's furniture never stood on this floor");
        Assert.That(report.Cleaned, Is.Zero);
        Assert.That(report.TilesAdded, Is.Zero);
        Assert.That(report.PiecesNew, Is.EqualTo(4));
        Assert.That(report.Shaded, Is.GreaterThan(2000));
        Assert.That(report.TexturesMadeOwn, Is.InRange(1, 20), "only the tiles under the table get a picture of their own");
        var (builtGob, builtTex) = area.Save(out _);
        var again = BgdaArea.Open("hall1", builtGob, builtTex);
        var second = BgdaFloorPaint.Run(again, source);
        Assert.That(second.TexturesMadeOwn, Is.Zero);
        Assert.That(second.Shaded, Is.EqualTo(report.Shaded));
        Assert.That(again.World.Elements, Has.Count.EqualTo(52));
    }

    // ── the automap ──

    /// <summary>
    /// A map drawn from a level's floor lies over the level as its own does: the same size, light where that one is light,
    /// and worse with either moved by ten pixels. (The Tavern's own map is of the building, wider than its floor.)
    /// </summary>
    [TestCase("TAVERN", 0.7)]
    [TestCase("TOWN", 0.92)]
    [TestCase("THIEVES1", 0.92)]
    [TestCase("CELLAR1", 0.92)]
    public void TheMapIsDrawnFromTheFloor(string name, double least)
    {
        var (gob, tex) = Level(name);
        var area = BgdaArea.Open(name, gob, tex);
        var stock = BgdaAutomapTex.Decode(area.World.Automap!, 0);
        var report = BgdaAreaMap.Redraw(area);
        var drawn = BgdaAutomapTex.Decode(area.World.Automap!, 0);
        Assert.That((report.Width, report.Height), Is.EqualTo((drawn.Width, drawn.Height)));
        Assert.That(Math.Abs(drawn.Width - stock.Width), Is.LessThanOrEqualTo(2));
        Assert.That(Math.Abs(drawn.Height - stock.Height), Is.LessThanOrEqualTo(2));

        // light is anything but the clear colour; both pictures have their middle on the level's
        double Agree(int dx, int dy)
        {
            int both = 0, either = 0;
            for (var y = 12; y < stock.Height - 12; y++)
            for (var x = 12; x < stock.Width - 12; x++)
            {
                int xd = x - (stock.Width / 2) + (drawn.Width / 2) + dx, yd = y - (stock.Height / 2) + (drawn.Height / 2) + dy;
                bool a = stock.Index[(y * stock.Width) + x] != 0, b = drawn.Index[(yd * drawn.Width) + xd] != 0;
                if (a && b) both++;
                if (a || b) either++;
            }

            return both / (double)either;
        }

        var here = Agree(0, 0);
        Assert.That(here, Is.GreaterThan(least));
        foreach (var (dx, dy) in new[] { (10, 0), (-10, 0), (0, 10), (0, -10) }) Assert.That(Agree(dx, dy), name == "TAVERN" ? Is.LessThanOrEqualTo(here) : Is.LessThan(here));

        // and it goes into the level's file and comes back
        var (after, _) = area.Save(out _);
        Assert.That(BgdaAutomapTex.Decode(BgdaWorldParts.Read(WorldOf(after, name.ToLowerInvariant())).Automap!, 0).Index, Is.EqualTo(drawn.Index));
    }
}
