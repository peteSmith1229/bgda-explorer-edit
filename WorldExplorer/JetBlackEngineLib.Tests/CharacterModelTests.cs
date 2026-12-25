using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Characters;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Characters' models through glTF (CharacterGltf.cs) and textures of another size (Psmt8Texture.Resized), on the models and textures of the levels
/// and archives in Test_files (skipped when there are none).
/// </summary>
[TestFixture]
public class CharacterModelTests
{
    private readonly List<(string Name, byte[] Bytes)> _models = new(), _textures = new();

    [OneTimeSetUp]
    public void ReadTheGamesFiles()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Test_files"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files was not found above the test directory.");
        var seen = new HashSet<string>();
        void Take(LmpFile lmp)
        {
            lmp.ReadDirectory();
            foreach (var name in lmp.EffectiveEntryNames())
            {
                var list = name.EndsWith(".vif", StringComparison.OrdinalIgnoreCase) ? _models : name.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) ? _textures : null;
                if (list == null || lmp.GetEntryBytes(name) is not { Length: > 0x80 } bytes) continue;
                if (seen.Add(Convert.ToHexString(System.Security.Cryptography.MD5.HashData(bytes)))) list.Add((name, bytes));
            }
        }

        foreach (var name in new[] { "TAVERN.GOB", "TOWN.GOB", "CELLAR1.GOB", "SEWER1.GOB", "MINECAMP.GOB" })
        {
            var path = Path.Combine(dir!.FullName, "Test_files", name);
            if (!File.Exists(path)) continue;
            foreach (var lmp in new GobFile(EngineVersion.DarkAlliance, path).Directory.Values) Take(lmp);
        }

        if (_models.Count == 0) Assert.Ignore("No levels were found in Test_files.");
    }

    private byte[] Model(string name) => _models.First(m => m.Name == name).Bytes;

    /// <summary>The triangles of each part, whatever order they are in (without the normals, which come back within a step or so of what they were).</summary>
    private static List<List<string>> Triangles(byte[] vif)
    {
        var model = new ArmorModel(vif);
        return Enumerable.Range(0, model.MeshCount).Select(k => ArmorMesh.FromModel(model, k).TriangleKeys(false)).ToList();
    }

    /// <summary>A triangle with two corners in one place (a model has a few, and they aren't written again).</summary>
    private static bool DrawsNothing(string triangle) => triangle.Split(" | ").Select(c => c.Split('/')[0]).Distinct().Count() < 3;

    [Test]
    public void EveryCharacterGoesOutAndComesBackTheSame()
    {
        var (count, parts) = (0, 0);
        foreach (var (name, vif) in _models)
        {
            if (CharacterGltf.Problem(vif) != null) continue;
            var glb = CharacterGltf.Export(name, vif, null, 256, 128);
            var back = CharacterGltf.Import(glb, name, vif, 256, 128);
            var (was, now) = (Triangles(vif), Triangles(back.Vif));
            for (var k = 0; k < was.Count; k++)
            {
                Assert.That(now[k].Except(was[k]), Is.Empty, $"{name}, part {k}");
                Assert.That(was[k].Except(now[k]).Where(t => !DrawsNothing(t)), Is.Empty, $"{name}, part {k}");
            }

            Assert.That(back.WeightsFromOldModel, Is.EqualTo(0), name);
            Assert.That(ArmorYakTests.GameReadProblems(back.Vif, out _), Is.Empty, name);
            // the header is the old one but for the places of the meshes and their boxes
            var meshes = vif[0x12];
            var start = BitConverter.ToInt32(vif, 0x28);
            var free = 0x28 + 4 * (meshes + 1) + 10 * meshes;
            Assert.That(back.Vif[..0x28], Is.EqualTo(vif[..0x28]), name);
            for (var k = 0; k < meshes; k++)
            {
                var at = 0x28 + 4 * (meshes + 1) + 10 * k;
                Assert.That(back.Vif[(at + 6)..(at + 10)], Is.EqualTo(vif[(at + 6)..(at + 10)]), name);
            }

            Assert.That(back.Vif[free..start], Is.EqualTo(vif[free..start]), name);
            Assert.That(BitConverter.ToInt32(back.Vif, 0x28), Is.EqualTo(start), name);
            Assert.That(back.Vif.Length % 0x80, Is.EqualTo(0), name);
            count++;
            parts += meshes;
        }

        Assert.That(count, Is.GreaterThan(60));
        Assert.That(parts, Is.GreaterThan(count));
    }

    [Test]
    public void PartsLeftOutStayAndOnesWithNewShapesAreWritten()
    {
        var vif = Model("man1_blue.vif");
        var model = new ArmorModel(vif);
        var options = VifMeshOptions.Read(vif, "man1_blue.vif");
        Assert.That(CharacterGltf.PartName(18, options), Is.EqualTo("part 18 cap 3"));

        // the body with every triangle cut in four, unweighted, and a cap: two objects of a file, with one that is neither
        ArmorMesh Cut(ArmorMesh mesh, bool weighted)
        {
            var cut = new ArmorMesh();
            foreach (var v in mesh.Vertices) cut.Vertices.Add(weighted ? v : v with { Weights = Array.Empty<(int, int)>() });
            ArmorMesh.Corner Middle(ArmorMesh.Corner a, ArmorMesh.Corner b)
            {
                var (p, q) = (mesh.Vertices[a.Vertex], mesh.Vertices[b.Vertex]);
                cut.Vertices.Add(new ArmorMesh.Vertex((p.X + q.X) / 2, (p.Y + q.Y) / 2, (p.Z + q.Z) / 2, p.NX, p.NY, p.NZ, weighted ? p.Weights : Array.Empty<(int, int)>()));
                return new ArmorMesh.Corner(cut.Vertices.Count - 1, (a.U + b.U) / 2, (a.V + b.V) / 2);
            }

            foreach (var t in mesh.Triangles)
            {
                var (ab, bc, ca) = (Middle(t.A, t.B), Middle(t.B, t.C), Middle(t.C, t.A));
                cut.Triangles.AddRange(new[] { new ArmorMesh.Triangle(t.A, ab, ca), new(ab, t.B, bc), new(ca, bc, t.C), new(ab, bc, ca) });
            }

            return cut;
        }

        var body = Cut(ArmorMesh.FromModel(model, 0), false);
        var cap = ArmorMesh.FromModel(model, 18);
        var file = ArmorGltf.Write(new[]
        {
            new ArmorGltf.Part("part 00 body.001", body, null, 510, 154), new ArmorGltf.Part("Part_18", cap, null, 510, 154),
            new ArmorGltf.Part("Cube", cap, null, 510, 154)
        }, ArmorGltf.BoneCentres(new[] { ArmorMesh.FromModel(model) }));
        var made = CharacterGltf.Import(file, "man1_blue.vif", vif, 1020, 308);
        Assert.That(made.Parts.Where(p => p.Changed).Select(p => p.Name[..7]), Is.EqualTo(new[] { "part 00", "part 18" }));
        Assert.That(made.WeightsFromOldModel, Is.GreaterThanOrEqualTo(body.Vertices.Count));
        Assert.That(made.Skipped.Single(), Does.StartWith("Cube"));
        Assert.That(made.Describe(), Does.Contain("Not in the file"));
        Assert.That(ArmorYakTests.GameReadProblems(made.Vif, out _), Is.Empty);

        var now = new ArmorModel(made.Vif);
        Assert.That(now.MeshCount, Is.EqualTo(25));
        var was = ArmorMesh.FromModel(model, 0).Triangles.Count;
        Assert.That(ArmorMesh.FromModel(now, 0).Triangles.Count, Is.GreaterThan(was * 7 / 2).And.LessThanOrEqualTo(was * 4)); // (slivers can close up)
        foreach (var k in Enumerable.Range(1, 17).Concat(Enumerable.Range(19, 6)))
        {
            byte[] Part(byte[] data, int n) => data[BitConverter.ToInt32(data, 0x28 + 4 * n)..BitConverter.ToInt32(data, 0x2C + 4 * n)];
            Assert.That(Part(made.Vif, k), Is.EqualTo(Part(vif, k)), $"part {k}");
        }

        // read against the bigger texture, the coordinates are the bigger ones
        Assert.That(ArmorMesh.FromModel(now, 18).Triangles.Max(t => t.A.U), Is.EqualTo(cap.Triangles.Max(t => t.A.U) * 2).Within(0.13));

        // nothing in it for the model, or for a part it hasn't
        Assert.Throws<InvalidDataException>(() => CharacterGltf.Import(ArmorGltf.Write(new[] { new ArmorGltf.Part("Cube", cap, null, 64, 64) },
            ArmorGltf.BoneCentres(new[] { cap })), "man1_blue.vif", vif, 64, 64));
        Assert.That(Assert.Throws<InvalidDataException>(() => CharacterGltf.Import(ArmorGltf.Write(new[] { new ArmorGltf.Part("part 25", cap, null, 64, 64) },
            ArmorGltf.BoneCentres(new[] { cap })), "man1_blue.vif", vif, 64, 64))!.Message, Does.Contain("parts 00 to 24"));
        Assert.That(CharacterGltf.Problem(new byte[300]), Is.Not.Null);
    }

    [Test]
    public void CoordinatesScaleWithATexture()
    {
        var vif = Model("man1_blue.vif");
        var twice = CharacterGltf.ScaleUvs(vif, 2, 2);
        Assert.That(twice.Length, Is.EqualTo(vif.Length));
        var (a, b) = (new ArmorModel(vif), new ArmorModel(twice));
        Assert.That(b.GetUvs().SelectMany(u => u), Is.EqualTo(a.GetUvs().SelectMany(u => u).Select(u => u * 2)));
        Assert.That(b.GetPositions(), Is.EqualTo(a.GetPositions()));
        Assert.That(CharacterGltf.ScaleUvs(twice, 0.5, 0.5), Is.EqualTo(vif));
        Assert.Throws<ArgumentException>(() => CharacterGltf.ScaleUvs(vif, 100, 1));
    }

    private List<(string Name, byte[] Bytes)> Psmt8 => _textures.Where(t => Psmt8Texture.IsPsmt8(t.Bytes)).ToList();

    /// <summary>What the header says of the size is worked out as the game's own textures have it, those sent whole and those with parts left out.</summary>
    [Test]
    public void TextureHeadersAreAsTheGamesOwn()
    {
        var all = Psmt8;
        Assert.That(all.Count, Is.GreaterThan(70));
        foreach (var (name, tex) in all)
        {
            var read = Psmt8Texture.Read(tex);
            Assert.That(TexHeader.Blocks(read.Transfers) + 4, Is.EqualTo(BitConverter.ToUInt16(tex, 4)), name + ": texture memory");
            Assert.That((tex.Length - BitConverter.ToInt32(tex, 0x10)) / 16, Is.EqualTo(BitConverter.ToUInt16(tex, 6)), name + ": length");
            if (tex[9] != 4) // (scrolling waters)
            {
                Assert.That(TexHeader.Drawn(BitConverter.ToUInt32(tex, 0xC), read.Transfers[0].Dbw * 2, TexHeader.Psmt8, read.Width, read.Height),
                    Is.EqualTo(BitConverter.ToUInt32(tex, 0xC)), name + ": drawn size");
            }
        }
    }

    /// <summary>A texture made at another's size, from any with the same flags, is that one byte for byte but for its picture and palette.</summary>
    [Test]
    public void ResizedTexturesAreAsTheGamesOwn()
    {
        var count = 0;
        foreach (var group in Psmt8.GroupBy(t => BitConverter.ToUInt16(t.Bytes, 8)).Where(g => g.Key is 0x14 or 0x44))
        {
            var template = group.First().Bytes;
            foreach (var (name, tex) in group)
            {
                var read = Psmt8Texture.Read(tex);
                if (Psmt8Texture.SizeProblem(read.Width, read.Height) != null) continue;
                var made = Psmt8Texture.Resized(template, read.Width, read.Height);
                Assert.That(made[8..0x20], Is.EqualTo(tex[8..0x20]), name);
                Assert.That(made[..4], Is.EqualTo(tex[..4]), name);
                var whole = Psmt8Texture.Read(made).Transfers.Single();
                if (read.Transfers.Count > 1 || read.Transfers[0].Rrw != whole.Rrw || read.Transfers[0].Rrh != whole.Rrh) continue; // parts left out
                Assert.That(made[..0xE0], Is.EqualTo(tex[..0xE0]), name);
                Assert.That(made[0x4E0..0x550], Is.EqualTo(tex[0x4E0..0x550]), name);
                Assert.That(made.Length, Is.EqualTo(tex.Length), name);
                count++;
            }
        }

        Assert.That(count, Is.GreaterThan(10));
    }

    [Test]
    public void PicturesOfAnySizeComeBackAsTheyWere()
    {
        var tex = _textures.First(t => t.Name == "man1_blue.tex").Bytes;
        foreach (var (w, h) in new[] { (1020, 308), (17, 300), (1024, 496), (512, 1008), (1, 1), (128, 64) })
        {
            var blank = Psmt8Texture.Resized(tex, w, h);
            var made = Psmt8Texture.Read(blank);
            Assert.That((made.Width, made.Height), Is.EqualTo((w, h)));
            for (var i = 0; i < made.Indices.Length; i++) made.Indices[i] = (byte)(i * 7 + i / w * 13);
            Assert.That(Psmt8Texture.Read(made.Write(blank)).Indices.AsSpan().SequenceEqual(made.Indices), Is.True, $"{w} x {h}");
        }

        foreach (var (w, h) in new[] { (1025, 10), (10, 1025), (1024, 512), (0, 5) })
        {
            Assert.That(Psmt8Texture.SizeProblem(w, h), Is.Not.Null);
            Assert.Throws<NotSupportedException>(() => Psmt8Texture.Resized(tex, w, h));
        }
    }

    /// <summary>What is painted where a character's texture has nothing is there afterwards; a picture as it was keeps the layout.</summary>
    [Test]
    public void PaintingWhereATextureLeavesPartsOut()
    {
        var tex = _textures.First(t => t.Name == "man1_blue.tex").Bytes;
        var read = Psmt8Texture.Read(tex);
        Assert.That(read.Transfers.Count, Is.GreaterThan(1));
        var bgra = read.ToBgra();
        Assert.That(Psmt8Texture.WithPicture(tex, read.Width, read.Height, bgra, read.Palette, read.Indices), Is.EqualTo(tex));

        // the last row, where nothing is
        var row = (read.Height - 1) * read.Width;
        var other = (byte)Enumerable.Range(1, 255).First(k => read.Bgra(k) != read.Bgra(read.Indices[row]));
        for (var i = row; i < read.Indices.Length; i++)
        {
            read.Indices[i] = other;
            (bgra[4 * i], bgra[4 * i + 1], bgra[4 * i + 2], bgra[4 * i + 3]) = read.Bgra(other);
        }

        var painted = Psmt8Texture.WithPicture(tex, read.Width, read.Height, bgra, read.Palette, read.Indices);
        Assert.That(painted.Length, Is.GreaterThan(tex.Length));
        Assert.That(Psmt8Texture.Read(painted).Indices.AsSpan().SequenceEqual(read.Indices), Is.True);
        Assert.That(Psmt8Texture.Read(painted).Transfers.Count, Is.EqualTo(1));
    }

    /// <summary>What goes with a texture of a new size: its model, once, and the costumes left at the old size.</summary>
    [Test]
    public void WhatChangesWithATextureOfANewSize()
    {
        var names = new[]
        {
            "barpatron.vif", "barpatron.tex", "bp_costume2.tex", "bp_costume3.tex", "lowbarpatron.vif", "lowbarpatron.tex", "lowbp_costume2.tex", "idle.anm"
        };
        var sizes = names.Where(n => n.EndsWith(".tex")).ToDictionary(n => n, n => n.StartsWith("low") ? (128, 64) : (510, 154));
        (int, int)? SizeOf(string name) => sizes.TryGetValue(name, out var s) ? s : null;

        var first = CharacterFiles.Resize("barpatron.tex", (1020, 308), names, SizeOf);
        Assert.That(first.Models, Is.EqualTo(new[] { "barpatron.vif" }));
        Assert.That(first.AlreadyFit, Is.False);
        Assert.That(first.OtherTextures, Is.EqualTo(new[] { "bp_costume2.tex", "bp_costume3.tex" }));

        sizes["barpatron.tex"] = (1020, 308);
        var second = CharacterFiles.Resize("bp_costume2.tex", (1020, 308), names, SizeOf);
        Assert.That(second.Models, Is.EqualTo(new[] { "barpatron.vif" }));
        Assert.That(second.AlreadyFit, Is.True);
        Assert.That(second.OtherTextures, Is.EqualTo(new[] { "bp_costume3.tex" }));

        var far = CharacterFiles.Resize("lowbarpatron.tex", (256, 128), names, SizeOf);
        Assert.That(far.Models, Is.EqualTo(new[] { "lowbarpatron.vif" }));
        Assert.That(far.OtherTextures, Is.EqualTo(new[] { "lowbp_costume2.tex" }));
        Assert.That(CharacterFiles.Resize("sign.tex", (64, 64), new[] { "sign.tex", "a.vif", "b.vif" }, _ => (32, 32)).Models, Is.Empty);

        Assert.That(CharacterFiles.TextureOf("barpatron.vif", names, SizeOf), Is.EqualTo("barpatron.tex"));
        Assert.That(CharacterFiles.TextureOf("lowbarpatron.vif", names, SizeOf), Is.EqualTo("lowbarpatron.tex"));
        Assert.That(CharacterFiles.TextureOf("a.vif", new[] { "a.vif", "b.vif", "idle.anm" }, _ => null), Is.Null);
        Assert.That(CharacterFiles.Picture(_textures.First(t => t.Name == "man1_blue.tex").Bytes)!.Length, Is.EqualTo(511 * 330 * 4));
    }
}
