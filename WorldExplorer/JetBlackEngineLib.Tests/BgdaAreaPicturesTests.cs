using JetBlackEngineLib.Data.World;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>Pictures without the parts nobody sees (<see cref="BgdaArea.LeaveOutUnseen"/>), on the stock levels in Test_files (skipped without them).</summary>
[TestFixture]
public class BgdaAreaPicturesTests
{
    private static BgdaArea Open(string name, out byte[] tex)
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        string g = Path.Combine(dir, name + ".GOB"), t = Path.Combine(dir, name + ".TEX");
        if (!File.Exists(g) || !File.Exists(t)) Assert.Ignore($"{name}.GOB and {name}.TEX are not in Test_files.");
        return BgdaArea.Open(name, File.ReadAllBytes(g), tex = File.ReadAllBytes(t));
    }

    /// <summary>The game's makers left out everything no piece shows: there is nothing more to take.</summary>
    [TestCase("TAVERN")]
    [TestCase("TOWN")]
    [TestCase("CRYPT1")]
    [TestCase("THIEVES1")]
    [TestCase("THIEVES2")]
    [TestCase("SWAMP2")]
    public void AStockLevelHasNothingToLeaveOut(string name)
    {
        var area = Open(name, out var tex);
        var r = area.LeaveOutUnseen();
        Assert.That(r.Pictures, Is.GreaterThan(20));
        Assert.That(r.LeftOut, Is.EqualTo(0), $"{r.LeftOut} of {r.Blocks} blocks, in {r.Trimmed} pictures");
        Assert.That(area.Save(out _).Tex, Is.EqualTo(tex));
    }

    /// <summary>Pieces that lost a part of their mesh: their pictures lose what only that part showed, and nothing else changes.</summary>
    [Test]
    public void WhatShowsStaysAndTheRestGoes()
    {
        var area = Open("TAVERN", out var tex);
        var cut = new List<int>();
        var alone = area.Textures.GroupBy(t => t.Value).Where(g => g.Count() == 1).Select(g => g.First().Key).ToHashSet();
        for (var i = 0; i < area.World.Elements.Count; i++)
        {
            var e = area.World.Elements[i];
            if (!alone.Contains(e)) continue;
            var half = BgdaPieceMesh.Keep(e.Mesh, c => c % 2 == 0);
            if (half.Length == 0 || half.Length == e.Mesh.Length) continue;
            e.Mesh = half;
            e.MeshKey = area.World.NewMeshKey();
            cut.Add(i);
        }

        Assert.That(cut, Has.Count.GreaterThan(20));
        var before = Shown(area);
        var r = area.LeaveOutUnseen();
        Assert.That(r.Trimmed, Is.InRange(10, cut.Count));
        Assert.That(r.LeftOut, Is.InRange(r.Blocks / 50, r.Blocks / 2));
        Assert.That(area.LeaveOutUnseen().LeftOut, Is.EqualTo(0), "once is enough");

        var saved = area.Save(out var report);
        Assert.That(saved.Tex, Has.Length.LessThan(tex.Length));
        Assert.That(report.TexturesPainted, Is.EqualTo(0), "no picture is encoded again");
        var again = BgdaArea.Open("tavern", saved.Gob, saved.Tex);
        Assert.That(again.Textures.Values.Distinct().Sum(t => t.Texture.Blocks.Count), Is.LessThanOrEqualTo(r.Blocks - r.LeftOut));
        var after = Shown(again);
        Assert.That(after, Has.Count.EqualTo(before.Count));
        for (var i = 0; i < before.Count; i++) Assert.That(after[i], Is.EqualTo(before[i]), $"piece {i}");
    }

    // for each piece its triangles, and the colour its picture has at every corner and middle of them
    private static List<string> Shown(BgdaArea area)
    {
        var pictures = new Dictionary<BgdaArea.AreaTexture, (byte[] Rgba, bool[] Has)>();
        var result = new List<string>();
        foreach (var e in area.World.Elements)
        {
            if (!area.Textures.TryGetValue(e, out var t)) continue;
            if (!pictures.TryGetValue(t, out var p))
            {
                var rgba = BgdaWorldTex.Picture(t.Chunk, t.Texture, out var has);
                pictures[t] = p = (rgba, has);
            }

            var hash = new System.HashCode();
            foreach (var g in BgdaPieceMesh.Triangles(e.Mesh))
            {
                foreach (var c in g.A.Concat(g.B).Concat(g.C)) hash.Add(c);
                foreach (var (u, v) in new[] { (g.UvA.U, g.UvA.V), (g.UvB.U, g.UvB.V), (g.UvC.U, g.UvC.V), ((short)((g.UvA.U + g.UvB.U + g.UvC.U) / 3), (short)((g.UvA.V + g.UvB.V + g.UvC.V) / 3)) })
                {
                    int x = System.Math.Clamp(u / 16, 0, t.Texture.Width - 1), y = System.Math.Clamp(v / 16, 0, t.Texture.Height - 1), at = (y * t.Texture.PictureWidth) + x;
                    for (var k = 0; k < 4; k++) hash.Add(p.Rgba[(at * 4) + k]);
                }
            }

            result.Add($"{t.Texture.Width}x{t.Texture.Height}:{hash.ToHashCode()}");
        }

        return result;
    }
}
