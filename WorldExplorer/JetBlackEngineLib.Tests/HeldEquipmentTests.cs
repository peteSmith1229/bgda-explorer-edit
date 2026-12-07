using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Equipment;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Held equipment (EQUIPMNT.LMP): the game's own file from Test_files, and the heroes' HUMAN.LMP, ELF.LMP and DWARF.LMP
/// next to it (skipped when they are not there): effect points, mounts, the writer, glTF both ways, recolour, reshape.
/// </summary>
[TestFixture]
public class HeldEquipmentTests
{
    private const string StockMd5 = "2984969304926c4c61c4eacf219d85aa";

    private string? _folder;
    private byte[]? _equipment;

    [OneTimeSetUp]
    public void FindEquipment()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "EQUIPMNT.LMP"))) dir = dir.Parent;
        if (dir == null) return;
        _folder = Path.Combine(dir.FullName, "Test_files");
        _equipment = File.ReadAllBytes(Path.Combine(_folder, "EQUIPMNT.LMP"));
    }

    private LmpFile Equipment()
    {
        if (_equipment == null) Assert.Ignore("Test_files/EQUIPMNT.LMP was not found above the test directory.");
        Assert.That(Convert.ToHexString(MD5.HashData(_equipment!)).ToLowerInvariant(), Is.EqualTo(StockMd5),
            "Test_files/EQUIPMNT.LMP is not the game's own file.");
        var lmp = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", _equipment!, 0, _equipment!.Length);
        lmp.ReadDirectory();
        return lmp;
    }

    private static byte[] Entry(LmpFile lmp, string name)
    {
        var e = lmp.Directory[name];
        return lmp.FileData.AsSpan(e.StartOffset, e.Length).ToArray();
    }

    /// <summary>Each model file once (the archive lists some under two names).</summary>
    private static List<(string Name, byte[] Vif)> Models(LmpFile lmp) =>
        lmp.Directory.Where(e => e.Key.EndsWith(".vif", StringComparison.Ordinal))
            .GroupBy(e => e.Value.StartOffset).Select(g => g.OrderBy(e => e.Key, StringComparer.Ordinal).First())
            .OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => (e.Key, Entry(lmp, e.Key))).ToList();

    private List<HeldGltf.Hero> Heroes()
    {
        Equipment();
        var heroes = new List<HeldGltf.Hero>();
        foreach (var child in HeldMounts.Heroes)
        {
            var (archive, _, _) = ArmorWearer.Files(child);
            var path = Path.Combine(_folder!, archive);
            if (!File.Exists(path)) Assert.Ignore($"Test_files/{archive} was not found.");
            heroes.Add(new HeldGltf.Hero(child, ArmorWearer.FromArchive(child, File.ReadAllBytes(path), out _)!));
        }

        return heroes;
    }

    private static int MeshStart(byte[] vif) => BitConverter.ToInt32(vif, 0x28);

    [Test]
    public void TheGamesEffectPoints_AreRebuiltByteForByte()
    {
        var lmp = Equipment();
        var withPoints = 0;
        foreach (var (name, vif) in Models(lmp))
        {
            var points = HeldModel.ReadEffectPoints(vif);
            if (points == null)
            {
                Assert.That(vif[0x24], Is.Zero, name);
                continue;
            }

            withPoints++;
            Assert.That(vif[0x24], Is.EqualTo(HeldModel.PacketQword), name);
            Assert.That(points.Count, Is.InRange(11, 214), name);
            Assert.That(HeldModel.EffectPointPacket(points), Is.EqualTo(vif.AsSpan(0x60, MeshStart(vif) - 0x60).ToArray()), name);
            Assert.That(HeldModel.Problem(vif), Is.Null, name);
        }

        // every weapon and bow (Drizzt's two swords have none)
        Assert.That(withPoints, Is.EqualTo(47));
        Assert.That(HeldModel.ReadEffectPoints(Entry(lmp, "long_sword1.vif"))!.Count, Is.EqualTo(33));
        Assert.That(HeldModel.ReadEffectPoints(Entry(lmp, "drizswd_frost.vif")), Is.Null);
        Assert.Throws<ArgumentException>(() => HeldModel.EffectPointPacket(Array.Empty<EffectPoint>()));
    }

    [Test]
    public void TheMounts_AreThoseTheGamesModelsUse()
    {
        var lmp = Equipment();
        var mounts = Models(lmp).ToDictionary(m => m.Name, m => HeldModel.Mount(m.Vif));
        Assert.That(mounts["long_sword1.vif"], Is.EqualTo(0));
        Assert.That(mounts["dbl_hand_axe1.vif"], Is.EqualTo(1));
        Assert.That(mounts["shield1.vif"], Is.EqualTo(2));
        Assert.That(mounts["arrow1.vif"], Is.EqualTo(3));
        Assert.That(mounts["compbow1.vif"], Is.EqualTo(5));
        Assert.That(mounts["staff1.vif"], Is.EqualTo(6));
        Assert.That(mounts["ring1.vif"], Is.EqualTo(HeldModel.NoMount));
        Assert.That(mounts.Values.Distinct().OrderBy(m => m), Is.EqualTo(new[] { -1, 0, 1, 2, 3, 5, 6 }));
    }

    [Test]
    public void EachHerosMounts_AreInTheirOwnBodyModel()
    {
        var heroes = Heroes();
        var human = heroes[0].Mounts;
        var elf = heroes[1].Mounts;
        var dwarf = heroes[2].Mounts;
        Assert.That(new[] { human[0]!.Bone, elf[0]!.Bone, dwarf[0]!.Bone }, Is.EqualTo(new[] { 46, 48, 45 }));
        Assert.That(new[] { human[2]!.Bone, elf[2]!.Bone, dwarf[2]!.Bone }, Is.EqualTo(new[] { 29, 31, 28 }));
        // staffs: the right hand for Vahn and Kromlech, the left for Adrianna
        Assert.That(new[] { human[6]!.Bone, elf[6]!.Bone, dwarf[6]!.Bone }, Is.EqualTo(new[] { 46, 32, 45 }));
        Assert.That(new[] { human[4], elf[4], dwarf[4] }, Is.All.Null);
        Assert.That(new[] { elf[7], elf[8], elf[9] }, Is.All.Null);
        // the right hand in the bind pose (arms out, the hero facing -y)
        var (x, _, z) = elf[0]!.Place(0, 0, 0);
        Assert.That(x, Is.EqualTo(-27.5).Within(0.1));
        Assert.That(z, Is.EqualTo(54.5).Within(0.1));
        foreach (var hero in heroes)
        {
            foreach (var m in hero.Mounts.Where(m => m != null))
            {
                var p = m!.Place(3, -7, 11);
                var back = m.Unplace(p.X, p.Y, p.Z);
                Assert.That(new[] { back.X, back.Y, back.Z }, Is.EqualTo(new[] { 3.0, -7.0, 11.0 }).Within(1e-9));
                var n = m.Turn(0.6, 0, 0.8);
                var nb = m.Unturn(n.X, n.Y, n.Z);
                Assert.That(new[] { nb.X, nb.Y, nb.Z }, Is.EqualTo(new[] { 0.6, 0, 0.8 }).Within(1e-3));
            }
        }
    }

    [Test]
    public void EveryModel_IsWrittenAgainWithItsEffectPoints()
    {
        var lmp = Equipment();
        long before = 0, after = 0;
        foreach (var (name, vif) in Models(lmp))
        {
            var points = HeldModel.ReadEffectPoints(vif);
            var mesh = HeldModel.Mesh(vif);
            var written = HeldModel.Write(mesh, vif, points).Vif;
            Assert.That(HeldModel.Problem(written), Is.Null, name);
            Assert.That(HeldModel.ReadEffectPoints(written), Is.EqualTo(points), name);
            Assert.That(HeldModel.Mount(written), Is.EqualTo(HeldModel.Mount(vif)), name);
            Assert.That(BitConverter.ToUInt16(written, 0x10), Is.EqualTo(BitConverter.ToUInt16(vif, 0x10)), name);
            if (points != null)
            {
                Assert.That(written.AsSpan(0x60, MeshStart(written) - 0x60).ToArray(),
                    Is.EqualTo(vif.AsSpan(0x60, MeshStart(vif) - 0x60).ToArray()), name);
            }

            // the same triangles (the game's zero-area strip leftovers aside)
            var back = HeldModel.Mesh(written);
            Assert.That(Shape(back).SetEquals(Shape(mesh)), Is.True, name);
            before += vif.Length;
            after += written.Length;
        }

        // the game's strips are wasteful: written again with their points kept, the models take less memory
        Assert.That(before, Is.EqualTo(712_736));
        Assert.That(after, Is.LessThan(before));
    }

    [Test]
    public void AModelWithoutEffectPoints_IsWrittenWithout_AndAWeaponMustKeepOne()
    {
        var lmp = Equipment();
        var shield = Entry(lmp, "shield1.vif");
        var written = HeldModel.Write(HeldModel.Mesh(shield), shield, null).Vif;
        Assert.That(written[0x24], Is.Zero);
        Assert.That(MeshStart(written), Is.EqualTo(0x80));
        // a weapon written without its points has none; a shield can be given some
        var sword = Entry(lmp, "long_sword1.vif");
        Assert.That(HeldModel.ReadEffectPoints(HeldModel.Write(HeldModel.Mesh(sword), sword, null).Vif), Is.Null);
        var given = HeldModel.Write(HeldModel.Mesh(shield), shield, new[] { EffectPoint.At(0, 0, 1, 1024) }).Vif;
        Assert.That(HeldModel.ReadEffectPoints(given)!.Count, Is.EqualTo(1));
        Assert.That(HeldModel.Problem(given), Is.Null);
        Assert.Throws<ArgumentException>(() => HeldModel.Write(HeldModel.Mesh(sword), sword, Array.Empty<EffectPoint>()));
    }

    [Test]
    public void EffectPoints_AreChangedInPlace_OrWrittenAgainWhenTheirNumberChanges()
    {
        var lmp = Equipment();
        var sword = Entry(lmp, "long_sword1.vif");
        var points = HeldModel.ReadEffectPoints(sword)!.ToList();
        var moved = points.Select(p => p with { Size = (short)(p.Size + 1) }).ToList();
        var inPlace = HeldModel.WithEffectPoints(sword, moved);
        Assert.That(inPlace.Length, Is.EqualTo(sword.Length));
        Assert.That(HeldModel.ReadEffectPoints(inPlace), Is.EqualTo(moved));
        Assert.That(inPlace.AsSpan(MeshStart(sword)).ToArray(), Is.EqualTo(sword.AsSpan(MeshStart(sword)).ToArray()));

        // 46 points: two blocks
        var more = points.Concat(points.Take(13)).ToList();
        var grown = HeldModel.WithEffectPoints(sword, more);
        Assert.That(HeldModel.ReadEffectPoints(grown), Is.EqualTo(more));
        Assert.That(HeldModel.Problem(grown), Is.Null);
        Assert.That(Shape(HeldModel.Mesh(grown)).SetEquals(Shape(HeldModel.Mesh(sword))), Is.True);
    }

    [Test]
    public void Reshape_ScalesPastTheGrip_AndThePointsFollow()
    {
        var lmp = Equipment();
        var sword = Entry(lmp, "long_sword1.vif");
        var longer = HeldModel.Reshaped(sword, 1.7, 1.3, 1.5, from: 3.3);
        Assert.That(HeldModel.Problem(longer), Is.Null);
        Assert.That(longer.Length, Is.EqualTo(sword.Length), "in place");
        var (lo0, hi0) = HeldModel.Box(HeldModel.Mesh(sword));
        var (lo1, hi1) = HeldModel.Box(HeldModel.Mesh(longer));
        Assert.That(lo1[1], Is.EqualTo(lo0[1]), "the grip's end stays");
        Assert.That(hi1[1], Is.EqualTo(3.3 + (hi0[1] - 3.3) * 1.3).Within(1 / 16.0));
        var before = HeldModel.ReadEffectPoints(sword)!;
        var after = HeldModel.ReadEffectPoints(longer)!;
        Assert.That(after.Count, Is.EqualTo(before.Count));
        for (var i = 0; i < before.Count; i++)
        {
            var expected = before[i].UnitsY <= 3.3 ? before[i].UnitsY : 3.3 + (before[i].UnitsY - 3.3) * 1.3;
            Assert.That(after[i].UnitsY, Is.EqualTo(expected).Within(1 / 32.0), $"point {i}");
        }

        Assert.That(HeldModel.Reshaped(sword, 1, 1, 1), Is.EqualTo(sword), "scales of 1 change nothing");
        Assert.Throws<ArgumentException>(() => HeldModel.Reshaped(sword, 0, 1, 1));
    }

    [Test]
    public void EveryTexture_IsRead_AndRecolouringByNothingChangesNothing()
    {
        var lmp = Equipment();
        var textures = lmp.Directory.Keys.Where(k => k.EndsWith(".tex", StringComparison.Ordinal)).ToList();
        Assert.That(textures, Has.Count.EqualTo(110));
        foreach (var name in textures)
        {
            var tex = Entry(lmp, name);
            Assert.That(HeldTexture.Problem(tex), Is.Null, name);
            var t = new HeldTexture(tex);
            Assert.That(t.Width, Is.EqualTo(BitConverter.ToUInt16(tex, 0)), name);
            Assert.That(t.Height, Is.EqualTo(BitConverter.ToUInt16(tex, 2)), name);
            Assert.That(t.ToRgba(), Has.Length.EqualTo(t.Width * t.Height * 4), name);
            Assert.That(t.Recoloured(0, 1, 1), Is.EqualTo(tex), name);
            var turned = new HeldTexture(t.Recoloured(120, 1, 1));
            var p0 = t.Palette;
            var p1 = turned.Palette;
            for (var i = 0; i < 16; i++) Assert.That(p1[4 * i + 3], Is.EqualTo(p0[4 * i + 3]), $"{name}: alpha kept");
        }

        // darker is a change
        var sword = new HeldTexture(Entry(lmp, "long_sword1.tex"));
        Assert.That(sword.Recoloured(0, 1, 0.5), Is.Not.EqualTo(sword.Data));
    }

    [Test]
    public void TheTexture_IsFoundByName()
    {
        var names = new HashSet<string> { "long_sword1.vif", "long_sword1.tex", "pksorc_boot.vif", "pksorc_acc.tex", "pksorc_body.tex" };
        Assert.That(HeldTexture.NameFor("long_sword1.vif", names.Contains), Is.EqualTo("long_sword1.tex"));
        Assert.That(HeldTexture.NameFor("pksorc_boot.vif", names.Contains), Is.EqualTo("pksorc_acc.tex"));
        Assert.That(HeldTexture.NameFor("missing.vif", names.Contains), Is.Null);
    }

    /// <summary>
    /// The triangles that draw something (no two corners at one place: the game's strips leave some that don't, with
    /// their own texture coordinates, and the writer drops them), without normals (glTF keeps them unit length; the
    /// game's are 1-2% longer).
    /// </summary>
    private static HashSet<string> Shape(ArmorMesh mesh)
    {
        var drawn = new ArmorMesh();
        drawn.Vertices.AddRange(mesh.Vertices);
        (double, double, double) At(int v) => (Math.Round(mesh.Vertices[v].X * 16), Math.Round(mesh.Vertices[v].Y * 16), Math.Round(mesh.Vertices[v].Z * 16));
        drawn.Triangles.AddRange(mesh.Triangles.Where(t => At(t.A.Vertex) != At(t.B.Vertex) && At(t.B.Vertex) != At(t.C.Vertex) && At(t.A.Vertex) != At(t.C.Vertex)));
        return drawn.TriangleKeys(false).ToHashSet();
    }

    [Test]
    public void EveryModel_ComesBackFromGltf_OnItsOwn()
    {
        var lmp = Equipment();
        foreach (var (name, vif) in Models(lmp))
        {
            var texName = HeldTexture.NameFor(name, lmp.Directory.ContainsKey);
            var tex = texName == null ? null : Entry(lmp, texName);
            var t = tex == null ? null : new HeldTexture(tex);
            var file = HeldGltf.Write(name, vif, tex, null);
            var read = HeldGltf.Read(file, t?.Width ?? 1, t?.Height ?? 1, HeldModel.Mount(vif), Array.Empty<HeldGltf.Hero>());
            Assert.That(read.Hero, Is.Null, name);
            Assert.That(read.Points, Is.EqualTo(HeldModel.ReadEffectPoints(vif)?.ToList()), name);
            if (t == null) continue; // texture coordinates come back only against the texture
            var again = HeldModel.Write(read.Mesh, vif, read.Points).Vif;
            Assert.That(Shape(HeldModel.Mesh(again)).SetEquals(Shape(HeldModel.Mesh(vif))), Is.True, name);
        }
    }

    [Test]
    public void AModel_ComesBackFromGltf_InEachHerosHand()
    {
        var heroes = Heroes();
        var lmp = Equipment();
        foreach (var name in new[] { "long_sword1.vif", "morningstar1.vif", "dbl_hand_axe1.vif", "shield1.vif", "arrow1.vif", "compbow1.vif", "staff1.vif" })
        {
            var vif = Entry(lmp, name);
            var tex = Entry(lmp, HeldTexture.NameFor(name, lmp.Directory.ContainsKey)!);
            var t = new HeldTexture(tex);
            foreach (var hero in heroes)
            {
                var file = HeldGltf.Write(name, vif, tex, hero);
                var read = HeldGltf.Read(file, t.Width, t.Height, HeldModel.Mount(vif), heroes);
                Assert.That(read.Hero?.Child, Is.EqualTo(hero.Child), $"{name} in {hero.Name}'s hand");
                Assert.That(read.Body?.LinesUp, Is.True, $"{name} in {hero.Name}'s hand");
                Assert.That(read.Points, Is.EqualTo(HeldModel.ReadEffectPoints(vif)?.ToList()), $"{name} in {hero.Name}'s hand");
                var again = HeldModel.Write(read.Mesh, vif, read.Points).Vif;
                Assert.That(Shape(HeldModel.Mesh(again)).SetEquals(Shape(HeldModel.Mesh(vif))), Is.True, $"{name} in {hero.Name}'s hand");
            }
        }

        // a pickup isn't held by anyone
        Assert.Throws<ArgumentException>(() => HeldGltf.Write("ring1.vif", Entry(lmp, "ring1.vif"), null, heroes[0]));
    }

    [Test]
    public void EffectPoints_MadeInBlender_AreRead()
    {
        var lmp = Equipment();
        var vif = Entry(lmp, "long_sword1.vif");
        var tex = new HeldTexture(Entry(lmp, "long_sword1.tex"));
        // the model and an "effect points" object of four diamonds, as Blender writes them: any separate pieces, and with
        // flat shading each face has corners of its own (the last two); the third touches the second's tip
        var diamonds = new ArmorMesh();
        var wanted = new[] { (0.0, 10.0, 0.0, 1.0), (0.5, 20.0, 0.0, 2.0), (0.5, 24.0, 0.0, 2.0), (0.0, 44.25, -0.5, 0.75) };
        var faces = new[] { (0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5) };
        for (var k = 0; k < wanted.Length; k++)
        {
            var (x, y, z, r) = wanted[k];
            var corners = new[] { (r, 0.0, 0.0), (-r, 0.0, 0.0), (0.0, r, 0.0), (0.0, -r, 0.0), (0.0, 0.0, r), (0.0, 0.0, -r) }
                .Select(d => new ArmorMesh.Vertex(x + d.Item1, y + d.Item2, z + d.Item3, 0, 0, 1, new[] { (0, 255) })).ToArray();
            int Corner(int c)
            {
                diamonds.Vertices.Add(corners[c]);
                return diamonds.Vertices.Count - 1;
            }

            var first = diamonds.Vertices.Count;
            if (k < 2) foreach (var _ in corners) Corner(diamonds.Vertices.Count - first);
            foreach (var (a, b, c) in faces)
            {
                var (ia, ib, ic) = k < 2 ? (first + a, first + b, first + c) : (Corner(a), Corner(b), Corner(c));
                diamonds.Triangles.Add(new ArmorMesh.Triangle(new(ia, 0, 0), new(ib, 0, 0), new(ic, 0, 0)));
            }
        }

        var file = ArmorGltf.Write(new[]
        {
            new ArmorGltf.Part("held: long_sword1.vif", HeldModel.Mesh(vif), tex.ToRgba(), tex.Width, tex.Height),
            new ArmorGltf.Part("effect points.001", diamonds, null, 0, 0)
        }, new Dictionary<int, (double X, double Y, double Z)> { [0] = (0, 0, 0) });
        var read = HeldGltf.Read(file, tex.Width, tex.Height, 0, Array.Empty<HeldGltf.Hero>());
        Assert.That(read.Objects, Is.EqualTo(new[] { "held: long_sword1.vif" }));
        Assert.That(read.Points, Is.EqualTo(wanted.Select(w => EffectPoint.At(w.Item1, w.Item2, w.Item3, w.Item4 / HeldGltf.PointRadiusPerSize)).ToList()));
    }
}
