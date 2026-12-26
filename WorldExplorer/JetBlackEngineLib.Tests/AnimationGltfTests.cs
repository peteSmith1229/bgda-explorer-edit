using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Characters;
using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Animations written (BgdaAnimation.cs) and brought back from glTF (AnimationGltf.cs), on the animations of the levels in Test_files (skipped when
/// there are none) and on small ones made here.
/// </summary>
[TestFixture]
public class AnimationGltfTests
{
    private readonly List<(string Name, byte[] Bytes)> _anims = new(), _models = new();

    [OneTimeSetUp]
    public void ReadTheGamesFiles()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Test_files"))) dir = dir.Parent;
        if (dir == null) return;
        var seen = new HashSet<string>();
        foreach (var name in new[] { "TAVERN.GOB", "TOWN.GOB", "CELLAR1.GOB", "SEWER1.GOB", "MINECAMP.GOB" })
        {
            var path = Path.Combine(dir.FullName, "Test_files", name);
            if (!File.Exists(path)) continue;
            foreach (var lmp in new GobFile(EngineVersion.DarkAlliance, path).Directory.Values)
            {
                lmp.ReadDirectory();
                foreach (var entry in lmp.EffectiveEntryNames())
                {
                    var list = entry.EndsWith(".anm") ? _anims : entry.EndsWith(".vif") ? _models : null;
                    if (list == null || lmp.GetEntryBytes(entry) is not { Length: > 0x80 } bytes) continue;
                    if (seen.Add(Convert.ToHexString(System.Security.Cryptography.MD5.HashData(bytes)))) list.Add((entry, bytes));
                }
            }
        }
    }

    private void NeedTheGame()
    {
        if (_anims.Count == 0) Assert.Ignore("No levels were found in Test_files.");
    }

    /// <summary>Three bones and a fourth beside the second: a root that walks, an arm that swings.</summary>
    private static BgdaAnimation Small(int frames = 90, double swing = 40, int still = 0)
    {
        var rest = new BgdaAnimation.Place[] { new(0, 0, 40), new(0, 0, 60), new(12, 0, 60), new(0, 0, 20) };
        var depths = new[] { 0, 1, 2, 1 };
        var poses = Enumerable.Range(0, frames + 1).Select(f =>
        {
            var t = Math.Min(f, frames - still) / 45.0 * Math.PI;
            var a = swing * Math.Sin(t) * Math.PI / 360;
            return new[]
            {
                new BgdaAnimation.Pose(new(3 * Math.Sin(t), 0, 40 + Math.Cos(t)), new(0, 0, Math.Sin(a / 4), Math.Cos(a / 4))),
                new BgdaAnimation.Pose(new(0, 0, 20), new(Math.Sin(a), 0, 0, Math.Cos(a))),
                new BgdaAnimation.Pose(new(12, 0, 0), new(0, Math.Sin(a), 0, Math.Cos(a))),
                new BgdaAnimation.Pose(new(0, 0, -20), BgdaAnimation.Turn.None)
            };
        }).ToList();
        return new BgdaAnimation(depths, rest, poses);
    }

    /// <summary>A box of the bones' own, for a file to be a skin's.</summary>
    private static ArmorGltf.Part Box(int bones)
    {
        var mesh = new ArmorMesh();
        for (var i = 0; i < 3 * bones; i++) mesh.Vertices.Add(new ArmorMesh.Vertex(i, i % 3, 10 + i % 2, 0, 0, 1, new[] { (i / 3, 255) }));
        for (var i = 0; i < bones; i++) mesh.Triangles.Add(new ArmorMesh.Triangle(new(3 * i, 0, 0), new(3 * i + 1, 8, 0), new(3 * i + 2, 0, 8)));
        return new ArmorGltf.Part("part 00", mesh, null, 64, 64);
    }

    private static byte[] Glb(params (string Name, BgdaAnimation Movement)[] movements) =>
        ArmorGltf.Write(new[] { Box(movements[0].Movement.Bones) }, new Dictionary<int, (double, double, double)>(), null, movements);

    /// <summary>The file with its JSON changed.</summary>
    private static byte[] Changed(byte[] glb, Action<JsonObject> change)
    {
        var (json, bin) = ArmorGltf.Split(glb);
        var root = JsonNode.Parse(json)!.AsObject();
        root["buffers"]![0]!["uri"] = "data:application/octet-stream;base64," + Convert.ToBase64String(bin!);
        change(root);
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    private static JsonObject Node(JsonObject root, string name) => root["nodes"]!.AsArray().Select(n => n!.AsObject()).First(n => (string?)n["name"] == name);

    [Test]
    public void EveryAnimationOfTheGameCanBeWrittenAgain()
    {
        NeedTheGame();
        var (units, degrees, before, after) = (0.0, 0.0, 0L, 0L);
        foreach (var (name, anm) in _anims)
        {
            var old = BgdaAnimation.Read(anm);
            var made = old.Write(anm);
            var now = BgdaAnimation.Read(made);
            Assert.That((now.Bones, now.Frames), Is.EqualTo((old.Bones, old.Frames)), name);
            Assert.That(now.Depths, Is.EqualTo(old.Depths), name);
            Assert.That(now.Rest, Is.EqualTo(old.Rest), name);
            var far = now.FurthestFrom(old);
            (units, degrees) = (Math.Max(units, far.Units), Math.Max(degrees, far.Degrees));
            // the game's own go faster than 28 degrees a frame in three places (a kobold knocked down, an attack): there it is a frame behind
            Assert.That(far.Units, Is.LessThan(Fastest(old) > 28 ? 3 : 1), name);
            Assert.That(BgdaAnimation.Sounds(made), Is.EqualTo(BgdaAnimation.Sounds(anm)), name);
            (before, after) = (before + anm.Length, after + made.Length);
        }

        TestContext.WriteLine($"{_anims.Count} animations, {_anims.Count(a => BgdaAnimation.Sounds(a.Bytes).Count > 0)} with sounds; furthest {units:0.00} units, {degrees:0.0} degrees; {before:N0} bytes, now {after:N0}");
    }

    private static double Fastest(BgdaAnimation a) => Enumerable.Range(1, a.Frames).Max(f => Enumerable.Range(0, a.Bones).Max(b => a.Poses[f][b].Turn.DegreesFrom(a.Poses[f - 1][b].Turn)));

    [Test]
    public void TheSoundsAreTheSameOnesInTheirNewPlace()
    {
        NeedTheGame();
        foreach (var (name, anm) in _anims.Where(a => BgdaAnimation.Sounds(a.Bytes).Count > 0))
        {
            var made = BgdaAnimation.Read(anm).Write(anm);
            Assert.That(Names(made), Is.EqualTo(Names(anm)), name);
            Assert.That(BitConverter.ToInt32(made, 0x3C), Is.EqualTo(BitConverter.ToInt32(anm, 0x3C)), name);
        }

        static List<string> Names(byte[] a)
        {
            var names = new List<string>();
            for (var o = BitConverter.ToInt32(a, 0x34); BitConverter.ToInt32(a, o) is > 0 and var at; o += 8) names.Add(Encoding.Latin1.GetString(a, at, Array.IndexOf(a, (byte)0, at) - at));
            return names;
        }
    }

    [Test]
    public void EveryAnimationGoesOutAndComesBack()
    {
        NeedTheGame();
        var body = _models.First(m => m.Name == "bartender.vif").Bytes;
        var (count, units) = (0, 0.0);
        foreach (var (name, anm) in _anims.Where((_, i) => i % 4 == 0))
        {
            var old = BgdaAnimation.Read(anm);
            var glb = CharacterGltf.Export("bartender.vif", body, null, 256, 256, new[] { (Path.GetFileNameWithoutExtension(name), old) });
            var back = AnimationGltf.Import(glb, AnimationGltf.Pick(AnimationGltf.Movements(glb), name), anm);
            Assert.That((back.Bones, back.Frames, back.NewSkeleton, back.SoundsTooLate), Is.EqualTo((old.Bones, old.Frames, false, BgdaAnimation.Sounds(anm).Count(f => f >= old.Frames))), name);
            var far = BgdaAnimation.Read(back.Anm).FurthestFrom(old);
            Assert.That(far.Units, Is.LessThan(Fastest(old) > 28 ? 3 : 1), name);
            (count, units) = (count + 1, Math.Max(units, far.Units));
        }

        TestContext.WriteLine($"{count} animations; furthest {units:0.00} units");
    }

    [Test]
    public void AModelWithItsSkeletonStillComesBackTheSame()
    {
        NeedTheGame();
        var vif = _models.First(m => m.Name == "bartender.vif").Bytes;
        var anm = _anims.Select(a => BgdaAnimation.Read(a.Bytes)).First(a => a.Bones > new ArmorModel(vif).GetWeights().SelectMany(w => w).Max(w => w.Bone));
        var glb = CharacterGltf.Export("bartender.vif", vif, null, 256, 256, new[] { ("idle", anm), ("again", anm) });
        Assert.That(AnimationGltf.Movements(glb), Is.EqualTo(new[] { "idle", "again" }));
        var (plain, posed) = (CharacterGltf.Import(CharacterGltf.Export("bartender.vif", vif, null, 256, 256), "bartender.vif", vif, 256, 256), CharacterGltf.Import(glb, "bartender.vif", vif, 256, 256));
        Assert.That(Keys(posed.Vif), Is.EqualTo(Keys(plain.Vif)));

        static List<string> Keys(byte[] v)
        {
            var m = new ArmorModel(v);
            return Enumerable.Range(0, m.MeshCount).SelectMany(k => ArmorMesh.FromModel(m, k).TriangleKeys(false)).OrderBy(x => x).ToList();
        }
    }

    [Test]
    public void AModelsMovementsAreItsOwn()
    {
        NeedTheGame();
        var tall = Small();
        var small = new BgdaAnimation(tall.Depths, tall.Rest.Select(r => r with { Z = r.Z * 0.6 }).ToList(), tall.Poses);
        var body = _models.Select(m => m.Bytes).First(v => CharacterGltf.Problem(v) == null && CharacterFiles.HighestBone(v) is >= 0 and < 4);
        var files = new Dictionary<string, byte[]>
        {
            ["nell.vif"] = body, ["nellold.vif"] = body, ["lownell.vif"] = body, ["nell_idle.anm"] = tall.Write(), ["nell_talk.anm"] = tall.Write(), ["nellold_idle.anm"] = small.Write(),
            ["notes.anm"] = new byte[300]
        };
        List<string> Of(string model) => CharacterFiles.MovementsOf(model, files.Keys, n => files[n]).Select(m => m.Name).ToList();
        Assert.That(Of("nell.vif"), Is.EqualTo(new[] { "nell_idle", "nell_talk" }));
        Assert.That(Of("nellold.vif"), Is.EqualTo(new[] { "nellold_idle" }));
        Assert.That(Of("lownell.vif"), Is.EqualTo(new[] { "nell_idle", "nell_talk" }));     // a far copy has the model's
        Assert.That(CharacterFiles.MovementsOf("nell.vif", new[] { "nell.vif" }, n => files[n]), Is.Empty);
    }

    [Test]
    public void ASmallOneIsAsItWasMade()
    {
        var made = Small();
        var back = BgdaAnimation.Read(made.Write());
        Assert.That((back.Bones, back.Frames), Is.EqualTo((4, 90)));
        Assert.That(back.Parents, Is.EqualTo(new[] { -1, 0, 1, 0 }));
        var far = back.FurthestFrom(made);
        Assert.That(far.Units, Is.LessThan(0.2));
        Assert.That(far.Degrees, Is.LessThan(0.6));
    }

    [Test]
    public void NoTwoRecordsAreFurtherApartThanTheGameCanTell()
    {
        // it moves for a second and stands still for twenty
        var anm = Small(1260, 40, 1200).Write();
        var (at, now, records) = (BitConverter.ToInt32(anm, 8) + 14 * 4, 0, 0);
        while (anm[at] != 0xFF)
        {
            now += anm[at];
            var what = anm[at + 1];
            at += 2 + ((what & 0x80) != 0 ? 4 : 3) * ((what & 0x40) != 0 ? 1 : 2);
            records++;
            Assert.That(anm[at] == 0xFF || anm[at] <= 254);
        }

        Assert.That(1260 - now, Is.LessThan(255), "the last record is near enough to the end");
        Assert.That(anm[at + 1], Is.EqualTo(0x7F));
        Assert.That(BgdaAnimation.Read(anm).FurthestFrom(Small(1260, 40, 1200)).Units, Is.LessThan(0.3));
    }

    [Test]
    public void AFasterTurnThanTheGameCanMakeIsSaid()
    {
        var poses = Enumerable.Range(0, 11).Select(f => new[] { new BgdaAnimation.Pose(new(0, 0, 10), new(0, 0, Math.Sin(f * 0.7), Math.Cos(f * 0.7))) }).ToList();
        var import = AnimationGltf.Import(Glb(("spin", new BgdaAnimation(new[] { 0 }, new BgdaAnimation.Place[] { new(0, 0, 10) }, poses))), 0);
        Assert.That(import.FurthestDegrees, Is.GreaterThan(5));
        Assert.That(import.Describe(), Does.Contain("faster than the game can follow"));
    }

    [Test]
    public void AProgramsOwnAxesForTheBonesDontCount()
    {
        // as Blender writes them: every joint turned at rest, the skin undoing it, and the keys turned with it
        var made = Small();
        var plain = AnimationGltf.Import(Glb(("swing", made)), 0);
        const double h = 0.70710678118654752;
        var turned = Changed(Glb(("swing", made)), root =>
        {
            // the root bone's own axes a quarter turn about x: its children and its keys are put the other way about
            var bone = Node(root, "bone 00");
            bone["rotation"] = new JsonArray(h, 0.0, 0.0, h);
            foreach (var child in new[] { "bone 01", "bone 03" })
            {
                var t = Node(root, child)["translation"]!.AsArray().Select(x => (double)x!).ToArray();
                Node(root, child)["translation"] = new JsonArray(t[0], t[2], -t[1]);
                Node(root, child)["rotation"] = new JsonArray(-h, 0.0, 0.0, h);
            }
        });
        Assert.That(plain.FurthestUnits, Is.LessThan(0.3));
        // the skin no longer undoes what the joints are at rest: the bones' rest is the skin's, whatever the nodes say when nothing moves them
        var back = BgdaAnimation.Read(AnimationGltf.Import(turned, 0).Anm);
        Assert.That(back.Rest, Is.EqualTo(made.Rest));
    }

    [Test]
    public void WhatTheGameCantDoIsRefused()
    {
        var glb = Glb(("swing", Small()));
        string Refused(byte[] file, int movement = 0) => Assert.Throws<InvalidDataException>(() => AnimationGltf.Import(file, movement))!.Message;
        Assert.That(Refused(Changed(glb, r => r.Remove("animations"))), Does.Contain("no animation"));
        Assert.That(Refused(glb, 1), Does.Contain("doesn't have that animation"));
        Assert.That(Refused(Changed(glb, r => Node(r, "bone 02")["name"] = "hand")), Does.Contain("\"hand\" has no number"));
        Assert.That(Refused(Changed(glb, r => Node(r, "bone 02")["name"] = "hand 01")), Does.Contain("Two bones have the number 1"));
        Assert.That(Refused(Changed(glb, r => (Node(r, "bone 02")["name"], Node(r, "bone 03")["name"]) = ("bone 03", "bone 02"))), Does.Contain("Bone 03 hangs on bone 01"));
        Assert.That(Refused(Changed(glb, r => (Node(r, "bone 01")["name"], Node(r, "bone 02")["name"]) = ("bone 02", "bone 01"))), Does.Contain("Bone 01 hangs on bone 02"));
        Assert.That(Refused(Changed(glb, r => Node(r, "Armature")["scale"] = new JsonArray(2.0, 2.0, 2.0))), Does.Contain("size"));
    }

    [Test]
    public void AMovementIsFoundByTheEntrysName()
    {
        Assert.That(AnimationGltf.Pick(new[] { "anything" }, "nell_idle.anm"), Is.EqualTo(0));
        Assert.That(AnimationGltf.Pick(new[] { "nell_talk", "nell_idle" }, "nell_idle.anm"), Is.EqualTo(1));
        Assert.That(AnimationGltf.Pick(new[] { "nell_talk_Armature", "NELL_IDLE_Armature.001" }, "nell_idle.anm"), Is.EqualTo(1));
        Assert.That(AnimationGltf.Pick(new[] { "nell_idle.001", "nell_talk" }, "nell_idle.anm"), Is.EqualTo(0));
        Assert.That(AnimationGltf.Pick(new[] { "walk", "run" }, "nell_idle.anm"), Is.EqualTo(-1));
        Assert.That(AnimationGltf.Pick(Array.Empty<string>(), "nell_idle.anm"), Is.EqualTo(-1));
    }

    [Test]
    public void ANewSkeletonIsSaid()
    {
        var old = Small().Write();
        var other = Small();
        var longer = new BgdaAnimation(other.Depths, other.Rest.Select(r => r with { Z = r.Z * 1.3 }).ToList(), other.Poses);
        Assert.That(AnimationGltf.Import(Glb(("a", other)), 0, old).NewSkeleton, Is.False);
        Assert.That(AnimationGltf.Import(Glb(("a", longer)), 0, old).NewSkeleton, Is.True);
        Assert.That(AnimationGltf.Import(Glb(("a", longer)), 0, old).Describe(), Does.Contain("skeleton isn't the one"));
    }

    [Test]
    public void OtherFilesArentAnimations()
    {
        Assert.That(BgdaAnimation.Problem(new byte[10]), Is.Not.Null);
        Assert.That(BgdaAnimation.Problem(new byte[400]), Is.Not.Null);
        foreach (var (name, vif) in _models.Take(40)) Assert.That(BgdaAnimation.Problem(vif), Is.Not.Null, name);
    }
}
