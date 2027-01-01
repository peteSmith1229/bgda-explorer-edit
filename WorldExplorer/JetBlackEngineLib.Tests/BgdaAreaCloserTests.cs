using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>Pictures laid closer together (<see cref="BgdaArea.LayCloser"/>), on the stock levels in Test_files (skipped without them).</summary>
[TestFixture]
public class BgdaAreaCloserTests
{
    private static BgdaArea Open(string name, out byte[] tex)
    {
        var dir = BgdaWorldCollisionTests.TestFiles();
        string g = Path.Combine(dir, name + ".GOB"), t = Path.Combine(dir, name + ".TEX");
        if (!File.Exists(g) || !File.Exists(t)) Assert.Ignore($"{name}.GOB and {name}.TEX are not in Test_files.");
        return BgdaArea.Open(name, File.ReadAllBytes(g), tex = File.ReadAllBytes(t));
    }

    /// <summary>Every piece shows the same picture, and has it from everywhere it had it before; the level asks for no more than it needs.</summary>
    [TestCase("MINECAMP", 4)]
    [TestCase("TOWN", 0)]
    [TestCase("CRYPT1", 0)]
    [TestCase("TAVERN", 0)]
    public void EveryPieceKeepsItsPicture(string name, int atLeast)
    {
        var area = Open(name, out _);
        var before = Shown(area);
        var home = area.World.Elements.Select(e => (e.TexCell % 100, e.TexCell / 100)).ToList();
        var r = area.LayCloser();
        TestContext.WriteLine($"{name}: {r.PiecesBefore} -> {r.PiecesAfter} pieces, {r.PicturesMoved} pictures of {r.ShownBy} pieces, seen from {string.Join(" ", r.Around)}");
        Assert.That(r.PiecesBefore - r.PiecesAfter, Is.GreaterThanOrEqualTo(atLeast));
        Assert.That(r.PicturesMoved > 0, Is.EqualTo(r.PiecesAfter < r.PiecesBefore), "nothing is moved for nothing");

        var saved = area.Save(out var report);
        Assert.That(report.TexturesPainted, Is.EqualTo(0), "no picture is encoded again");
        Assert.That(report.TexturePieces, Is.EqualTo(r.PiecesAfter));
        var again = BgdaArea.Open(name, saved.Gob, saved.Tex);
        Assert.That(again.World.Elements, Has.Count.EqualTo(home.Count));
        var after = Shown(again);
        for (var i = 0; i < before.Count; i++) Assert.That(after[i], Is.EqualTo(before[i]), $"piece {i}");

        static bool Near((int X, int Y) a, int x, int y) => Math.Abs(a.X - x) <= 1 && Math.Abs(a.Y - y) <= 1;
        Assert.That(r.Around, Is.Not.Empty);
        foreach (var (x, y) in r.Around)
        for (var i = 0; i < home.Count; i++)
        {
            if (before[i] == "" || !Near(home[i], x, y)) continue;
            var e = again.World.Elements[i];
            Assert.That(Near((e.TexCell % 100, e.TexCell / 100), x, y), Is.True, $"piece {i} has no picture when the heroes are in cell {x}, {y}");
        }
    }

    [Test]
    public void ALevelWithoutAStartIsLeftAlone()
    {
        var area = Open("TAVERN", out _);
        area.Objects.RemoveAll(o => o.Name == "Player1");
        Assert.That(() => area.LayCloser(), Throws.InstanceOf<InvalidDataException>().With.Message.Contains("Player1"));
    }

    // each piece's picture, as its pixels' sum and size ("" for a piece without one)
    private static List<string> Shown(BgdaArea area)
    {
        var done = new Dictionary<BgdaArea.AreaTexture, string>();
        return area.World.Elements.Select(e =>
        {
            if (!area.Textures.TryGetValue(e, out var t)) return "";
            if (!done.TryGetValue(t, out var s))
            {
                var rgba = BgdaWorldTex.Picture(t.Chunk, t.Texture, out var has);
                done[t] = s = $"{t.Texture.Width} x {t.Texture.Height} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rgba))} {has.Count(h => h)}";
            }

            return s;
        }).ToList();
    }
}
