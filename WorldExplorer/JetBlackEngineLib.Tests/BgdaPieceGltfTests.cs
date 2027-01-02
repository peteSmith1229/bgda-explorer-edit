using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Level pieces of any shape: the mesh writer (<see cref="BgdaPieceWriter"/>) and pieces to Blender and back (<see cref="BgdaPieceGltf"/>), on the stock Tavern
/// in Test_files (skipped without it).
/// </summary>
[TestFixture]
public class BgdaPieceGltfTests
{
    private BgdaArea _tavern = null!;

    [OneTimeSetUp]
    public void OpenTheTavern()
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        string gob = Path.Combine(dir, "TAVERN.GOB"), tex = Path.Combine(dir, "TAVERN.TEX");
        if (!File.Exists(gob) || !File.Exists(tex)) Assert.Ignore("TAVERN.GOB and TAVERN.TEX are not in Test_files.");
        _tavern = BgdaArea.Open("tavern", File.ReadAllBytes(gob), File.ReadAllBytes(tex));
    }

    /// <summary>A PNG as ArmorPng writes them: R, G, B, A, each row unfiltered.</summary>
    internal static BgdaPieceGltf.Image Decode(byte[] png)
    {
        int Big(int o) => (png[o] << 24) | (png[o + 1] << 16) | (png[o + 2] << 8) | png[o + 3];
        int width = Big(16), height = Big(20);
        using var data = new MemoryStream();
        for (var o = 8; o < png.Length; o += 12 + Big(o))
        {
            if (Encoding.ASCII.GetString(png, o + 4, 4) == "IDAT") data.Write(png, o + 8, Big(o));
        }

        data.Position = 0;
        using var unpacked = new MemoryStream();
        using (var z = new ZLibStream(data, CompressionMode.Decompress)) z.CopyTo(unpacked);
        var raw = unpacked.ToArray();
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            Assert.That(raw[y * ((width * 4) + 1)], Is.EqualTo(0));
            Buffer.BlockCopy(raw, (y * ((width * 4) + 1)) + 1, rgba, y * width * 4, width * 4);
        }

        return new BgdaPieceGltf.Image(rgba, width, height);
    }

    private BgdaPiece? Find(string level, int number) => level == "tavern" ? _tavern.Lift(new[] { number })[0] : null;

    private byte[] Head => _tavern.World.Elements.First(e => e.Mesh.Length > 0).Mesh;

    private BgdaPieceImport Import(byte[] file) => BgdaPieceGltf.Import(file, Find, BgdaPieceGltf.Sizes(_tavern.Textures.Values.Distinct()), Head, Decode);

    private List<int> Shapes() => Enumerable.Range(0, _tavern.World.Elements.Count).Where(i => _tavern.World.Elements[i].Mesh.Length > 0 && _tavern.World.Elements[i].Model == null).ToList();

    /// <summary>The triangles a piece draws, in whole quarters of a unit from a point, with their texture coordinates; in no order, and from whichever corner.</summary>
    private static List<string> Triangles(BgdaPiece piece, double x, double y, double z)
    {
        var element = new BgdaWorldParts.Element { Mesh = piece.Mesh, Flags = piece.Flags, Sin = piece.Sin, Position = piece.Position };
        return BgdaPieceMesh.Triangles(piece.Mesh).Select(t =>
        {
            var corners = new[] { (t.A, t.UvA), (t.B, t.UvB), (t.C, t.UvC) }.Select(c =>
            {
                var p = BgdaPieceMesh.Place(element, c.Item1);
                return FormattableString.Invariant($"{Math.Round((p.X - x) * 4)},{Math.Round((p.Y - y) * 4)},{Math.Round((p.Z - z) * 4)}/{c.Item2.U},{c.Item2.V}");
            }).ToArray();
            var first = Enumerable.Range(0, 3).OrderBy(i => corners[i], StringComparer.Ordinal).First();
            return string.Join(" ", Enumerable.Range(0, 3).Select(i => corners[(first + i) % 3]));
        }).OrderBy(t => t, StringComparer.Ordinal).ToList();
    }

    [Test]
    public void TheWriterMakesWhatThePythonOneMakes()
    {
        using var all = new MemoryStream();
        var seen = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        foreach (var mesh in Shapes().Select(i => _tavern.World.Elements[i].Mesh).Where(m => seen.Add(m)))
        {
            var ids = new Dictionary<(short, short, short, sbyte, sbyte, sbyte), int>();
            List<short[]> points = new();
            List<sbyte[]> normals = new();
            var triangles = BgdaPieceMesh.Triangles(mesh).Select(t => new[] { (t.A, t.UvA, t.NormalA!), (t.B, t.UvB, t.NormalB!), (t.C, t.UvC, t.NormalC!) }.Select(c =>
            {
                var key = (c.Item1[0], c.Item1[1], c.Item1[2], c.Item3[0], c.Item3[1], c.Item3[2]);
                if (!ids.TryGetValue(key, out var id))
                {
                    ids[key] = id = points.Count;
                    points.Add(c.Item1);
                    normals.Add(c.Item3);
                }

                return new BgdaPieceWriter.Corner(id, c.Item2.U, c.Item2.V);
            }).ToArray()).ToList();
            all.Write(BgdaPieceWriter.Write(points, normals, triangles, mesh));
        }

        Assert.That(Convert.ToHexString(MD5.HashData(all.ToArray())).ToLowerInvariant(), Is.EqualTo("f8975c8d035c0fd67f7b16a62b29dda5"));
    }

    [Test]
    public void EveryPieceGoesOutAndComesBackWithItsTexture()
    {
        var count = 0;
        foreach (var i in Shapes())
        {
            var piece = _tavern.Lift(new[] { i })[0];
            var back = Import(BgdaPieceGltf.Export(new[] { piece })).Pieces.Single();
            Assert.That(back.Texture, Is.SameAs(piece.Texture), $"piece {i}");
            Assert.That(back.Flags & 0xFFBE, Is.EqualTo(piece.Flags & 0xFFBE), $"piece {i}");
            Assert.That(back.From, Is.EqualTo($"tavern #{i}"));
            if ((piece.Flags & 1) == 0) continue; // (one at a free angle lands on whole quarters again, not always the same)
            double Whole(double v) => Math.Round(v * 4) / 4;
            double x = Whole((piece.Bounds[0] + piece.Bounds[3]) / 2.0), y = Whole((piece.Bounds[1] + piece.Bounds[4]) / 2.0), z = Whole(piece.Bounds[2]);
            var was = Triangles(piece, x, y, z);
            var now = Triangles(back, 0, 0, 0);
            Assert.That(now.Except(was), Is.Empty, $"piece {i}");
            // (a triangle with two corners in one place draws nothing, and isn't written)
            Assert.That(was.Except(now).Where(t => t.Split(' ').Select(c => c.Split('/')[0]).Distinct().Count() == 3), Is.Empty, $"piece {i}");
            count++;
        }

        Assert.That(count, Is.GreaterThan(50));
    }

    /// <summary>A material with a name of its own brings its picture: into a level, saved, and read again.</summary>
    [Test]
    public void APieceWithItsOwnPictureGoesIntoALevel()
    {
        var shapes = Shapes();
        var number = shapes.First(i => i > 9 && i < 100 && _tavern.Textures[_tavern.World.Elements[i]].Texture is { Width: > 60, Height: > 60 } && (_tavern.World.Elements[i].Flags & 0x610) == 0);
        var piece = _tavern.Lift(new[] { number })[0];
        var file = BgdaPieceGltf.Export(new[] { piece });
        var name = Encoding.ASCII.GetBytes($"\"tavern #{number}\"");
        var own = Encoding.ASCII.GetBytes($"\"my_ship_{number}\"");
        Assert.That(own.Length, Is.EqualTo(name.Length));
        for (var i = 0; i + name.Length <= file.Length; i++)
        {
            if (file.AsSpan(i, name.Length).SequenceEqual(name)) own.CopyTo(file, i);
        }

        var read = Import(file);
        var ship = read.Pieces.Single();
        Assert.That(ship.From, Is.EqualTo($"my_ship_{number}"));
        Assert.That(ship.Texture, Is.Not.SameAs(piece.Texture));
        Assert.That(ship.Texture!.Picture, Is.Not.Null);
        Assert.That((ship.Texture.Texture.Width, ship.Texture.Texture.Height), Is.EqualTo((piece.Texture!.Texture.Width, piece.Texture.Texture.Height)).Or.Not.EqualTo((0, 0)));
        Assert.That(ship.Flags, Is.EqualTo(1u));
        Assert.That(read.Notes[0], Does.Contain("its own picture"));

        var dir = BgdaWorldCollisionTests.TestFiles();
        var area = BgdaArea.Open("tavern", File.ReadAllBytes(Path.Combine(dir, "TAVERN.GOB")), File.ReadAllBytes(Path.Combine(dir, "TAVERN.TEX")));
        var before = area.World.Elements.Count;
        var report = area.Place(read.Pieces, 40, -30, 0, 0, BgdaPieceCollision.Shape);
        Assert.That(report.NewTextures, Is.EqualTo(1));
        Assert.That(report.CollisionCells, Is.GreaterThan(0));
        var (gob, tex) = area.Save(out _);
        var again = BgdaArea.Open("tavern", gob, tex);
        Assert.That(again.World.Elements.Count, Is.EqualTo(before + 1));
        var placed = again.Lift(new[] { before })[0];
        Assert.That(placed.Mesh, Is.EqualTo(ship.Mesh));
        Assert.That((placed.Bounds[0] + placed.Bounds[3]) / 2.0, Is.EqualTo(40).Within(0.26));
        Assert.That(placed.Bounds[2], Is.EqualTo(0).Within(0.26));

        // the picture is there, near enough: a level texture keeps 256 colours
        var texture = again.Textures[again.World.Elements[before]];
        var stored = BgdaWorldTex.Picture(texture.Chunk, texture.Texture, out _);
        double error = 0;
        for (var i = 0; i < stored.Length; i++) error += Math.Abs(stored[i] - ship.Texture.Picture![i]);
        Assert.That(error / stored.Length, Is.LessThan(4));
        Assert.That(Enumerable.Range(0, stored.Length / 4).All(i => stored[(4 * i) + 3] <= 8), Is.True); // lit: the light is in the picture itself
    }

    /// <summary>What a picture's alpha does is said in the piece's head, not by its flags alone: with a solid piece's head, a web stands in a black square.</summary>
    [Test]
    public void ASeeThroughPieceIsDrawnAsOne()
    {
        var solid = Head.AsSpan(0, 0x40).ToArray();
        var dir = BgdaWorldCollisionTests.TestFiles();
        int seeThrough = 0, others = 0;
        foreach (var level in new[] { "TAVERN", "THIEVES1", "GAUNTLET", "CRYPT1" })
        {
            var gob = Path.Combine(dir, level + ".GOB");
            if (!File.Exists(gob) || !File.Exists(Path.Combine(dir, level + ".TEX"))) continue;
            foreach (var e in BgdaArea.Open(level.ToLowerInvariant(), File.ReadAllBytes(gob), File.ReadAllBytes(Path.Combine(dir, level + ".TEX"))).World.Elements)
            {
                if (e.Mesh.Length < 0x40 || e.Mesh[0x28] != 0x42 || e.Mesh[0x38] != 0x47) continue;
                Assert.That(BgdaPieceWriter.HeadFor(e.Mesh, e.Flags), Is.EqualTo(e.Mesh[..0x40]), $"{level}: the game's own heads stay");
                if ((e.Flags & 0x400) != 0) continue;
                Assert.That(BgdaPieceWriter.HeadFor(solid, e.Flags), Is.EqualTo(e.Mesh[..0x40]), $"{level}, flags {e.Flags:x}");
                if ((e.Flags & 0x200) != 0) seeThrough++; else others++;
            }
        }

        Assert.That(others, Is.GreaterThan(50));
        if (File.Exists(Path.Combine(dir, "THIEVES1.GOB"))) Assert.That(seeThrough, Is.GreaterThan(70));

        // a picture of one's own with a clear corner
        var number = Shapes().First(i => i > 9 && _tavern.Textures[_tavern.World.Elements[i]].Texture is { Width: > 60, Height: > 60 } && (_tavern.World.Elements[i].Flags & 0x610) == 0);
        var latin = Encoding.Latin1;
        var file = latin.GetBytes(latin.GetString(BgdaPieceGltf.Export(_tavern.Lift(new[] { number }))).Replace($"\"tavern #{number}\"", $"\"my_web__{number}\""));
        BgdaPieceGltf.Image Clear(byte[] png)
        {
            var image = Decode(png);
            for (var i = 0; i < 40; i++) image.Rgba[(4 * i) + 3] = 0;
            return image;
        }

        var sizes = BgdaPieceGltf.Sizes(_tavern.Textures.Values.Distinct());
        var web = BgdaPieceGltf.Import(file, Find, sizes, Head, Clear).Pieces.Single();
        Assert.That(web.Flags, Is.EqualTo(0x201u));
        Assert.That(BitConverter.ToUInt64(web.Mesh, 0x20), Is.EqualTo(1));
        var plain = BgdaPieceGltf.Import(file, Find, sizes, web.Mesh, Decode).Pieces.Single();
        Assert.That(plain.Flags, Is.EqualTo(1u));
        Assert.That(BitConverter.ToUInt64(plain.Mesh, 0x20), Is.EqualTo(2), "whatever piece the head came from");
    }

    /// <summary>The game's own pictures leave out what no piece shows, and so do the pictures of pieces from a file.</summary>
    [Test]
    public void OnlyWhatThePiecesShowOfAPictureIsKept()
    {
        // what the Tavern's pieces show of their pictures is what their lists have
        int needed = 0, given = 0, lacking = 0;
        foreach (var group in Shapes().Select(i => _tavern.World.Elements[i]).Where(e => _tavern.Textures.ContainsKey(e)).GroupBy(e => _tavern.Textures[e]))
        {
            var texture = group.Key.Texture;
            var shown = BgdaWorldTex.ShownBlocks(group.SelectMany(e => BgdaPieceMesh.Triangles(e.Mesh)), texture.Width, texture.Height, -0.6);
            if (shown == null) continue;
            var have = texture.Blocks.Select(b => (b.X, b.Y)).ToHashSet();
            needed += shown.Count;
            given += have.Count;
            lacking += shown.Count(b => !have.Contains(b));
        }

        Assert.That(needed, Is.GreaterThan(15000));
        Assert.That(lacking, Is.LessThan(needed / 1000), $"{lacking} of {needed} blocks the pieces show aren't in the {given} the game has");

        // a corner of a picture, and a strip that crosses it
        BgdaPieceMesh.Triangle Of(int u0, int v0, int u1, int v1, int u2, int v2) =>
            new(default, default, default, ((short)(u0 * 16), (short)(v0 * 16)), ((short)(u1 * 16), (short)(v1 * 16)), ((short)(u2 * 16), (short)(v2 * 16)), -1, default, default, default);
        Assert.That(BgdaWorldTex.ShownBlocks(new[] { Of(2, 2, 12, 2, 2, 12) }, 64, 64), Is.EquivalentTo(new[] { (0, 0) }));
        var slanted = BgdaWorldTex.ShownBlocks(new[] { Of(0, 0, 62, 62, 62, 60) }, 64, 64)!;
        Assert.That(slanted, Does.Contain((0, 0)).And.Contain((3, 3)).And.Not.Contain((3, 0)).And.Not.Contain((0, 3)));
        Assert.That(BgdaWorldTex.ShownBlocks(new[] { Of(2, 2, 90, 2, 2, 12) }, 64, 64), Is.Null, "a picture that repeats is kept whole");

        // a piece that shows the upper half of its picture only: the level has that half, and the same colours in it
        var number = Shapes().First(i => _tavern.Textures[_tavern.World.Elements[i]].Texture is { Width: 253, Height: 237 });
        var file = BgdaPieceGltf.Export(_tavern.Lift(new[] { number }));
        var latin = Encoding.Latin1;
        var piece = Import(latin.GetBytes(latin.GetString(file).Replace($"\"tavern #{number}\"", $"\"half a pic{number}\"".PadLeft(1)[..($"\"tavern #{number}\"".Length - 1)] + "\""))).Pieces.Single();
        var all = piece.Texture!.Texture.PictureWidth / 16 * (piece.Texture.Texture.PictureHeight / 16);
        var uses = BgdaWorldTex.ShownBlocks(BgdaPieceMesh.Triangles(piece.Mesh), piece.Texture.Texture.Width, piece.Texture.Texture.Height)!;
        Assert.That(piece.Texture.Texture.Blocks.Select(b => (b.X, b.Y)), Is.EquivalentTo(uses));
        var kept = BgdaWorldTex.Keep(piece.Texture.Texture, uses.Where(b => b.Y < 4).ToHashSet());
        Assert.That(kept.Blocks, Has.Count.LessThan(all / 2 + 1).And.Count.GreaterThan(0));
        Assert.That(kept.Rects.Sum(r => (r.X1 - r.X0 + 1) * (r.Y1 - r.Y0 + 1)), Is.EqualTo(kept.Blocks.Count));
        var whole = BgdaWorldTex.Parse(BgdaWorldTex.Compose(new[] { (piece.Texture.Chunk, piece.Texture.Texture) }, out _));
        var half = BgdaWorldTex.Parse(BgdaWorldTex.Compose(new[] { (piece.Texture.Chunk, kept) }, out _));
        Assert.That(half.Data, Has.Length.LessThan(whole.Data.Length));
        var a = BgdaWorldTex.Picture(whole, whole.Textures[0], out _);
        var b = BgdaWorldTex.Picture(half, half.Textures[0], out var has);
        var stride = kept.PictureWidth;
        foreach (var block in kept.Blocks)
        for (var y = 0; y < 16; y++)
        {
            var at = (((block.Y * 16) + y) * stride) + (block.X * 16);
            Assert.That(b.AsSpan(at * 4, 64).SequenceEqual(a.AsSpan(at * 4, 64)), Is.True);
            Assert.That(has[at], Is.True);
        }
    }

    /// <summary>A material that kept its name but not its picture (painted over, or a level whose pieces have other numbers by now) brings the picture.</summary>
    [Test]
    public void AChangedPictureIsNoticed()
    {
        var number = Shapes().First(i => i > 9 && (_tavern.World.Elements[i].Flags & 0x610) == 0);
        var file = BgdaPieceGltf.Export(_tavern.Lift(new[] { number }));
        BgdaPieceGltf.Image Painted(byte[] png)
        {
            var image = Decode(png);
            for (var i = 0; i < image.Rgba.Length / 8; i++) image.Rgba[i] = (byte)(i % 4 == 3 ? 255 : 200);
            return image;
        }

        BgdaPieceImport With(Func<byte[], BgdaPieceGltf.Image> decode, Func<string, int, BgdaPiece?> find) =>
            BgdaPieceGltf.Import(file, find, BgdaPieceGltf.Sizes(_tavern.Textures.Values.Distinct()), Head, decode);
        Assert.That(With(Decode, Find).Pieces.Single().Texture!.Picture, Is.Null);
        Assert.That(With(Painted, Find).Pieces.Single().Texture!.Picture, Is.Not.Null);
        var other = Shapes().First(i => i > number && !ReferenceEquals(_tavern.Textures[_tavern.World.Elements[i]].Texture, _tavern.Textures[_tavern.World.Elements[number]].Texture));
        Assert.That(With(Decode, (_, _) => _tavern.Lift(new[] { other })[0]).Pieces.Single().Texture!.Picture, Is.Not.Null);
    }

    [Test]
    public void WhatCantComeInIsSaid()
    {
        Assert.Throws<InvalidDataException>(() => BgdaPieceGltf.Export(new[] { new BgdaPiece { From = "sea", WaterMoves = new byte[128] } }));
        var number = Shapes().First(i => i > 9 && i < 100);
        var file = Encoding.Latin1.GetString(BgdaPieceGltf.Export(_tavern.Lift(new[] { number })));
        var noUvs = Encoding.Latin1.GetBytes(file.Replace("TEXCOORD_0", "TEXCOORD_3"));
        Assert.That(Assert.Throws<InvalidDataException>(() => Import(noUvs))!.Message, Does.Contain("no UVs"));
        var noPicture = Encoding.Latin1.GetBytes(file.Replace("baseColorTexture", "baseColorPicture").Replace($"\"tavern #{number}\"", $"\"my_ship_{number}\""));
        Assert.That(Assert.Throws<InvalidDataException>(() => Import(noPicture))!.Message, Does.Contain("has no picture"));
    }
}
