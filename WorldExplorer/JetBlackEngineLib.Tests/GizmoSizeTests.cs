using JetBlackEngineLib.Data.World;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>The size of the Level view's gizmos (WorldExplorer's GizmoSize).</summary>
public class GizmoSizeTests
{
    [Test]
    public void AFewOddPieces_DontChangeTheSize()
    {
        var level = Enumerable.Repeat(48.0, 400).Concat(Enumerable.Repeat(120.0, 100)).ToList();
        var size = GizmoSize.OfPieces(level);
        Assert.That(size, Is.EqualTo(120));
        Assert.That(GizmoSize.OfPieces(level.Concat(new[] { 1800.0, 1800.0 })), Is.EqualTo(size));
        Assert.That(GizmoSize.OfPieces(level.Concat(new[] { double.NaN, double.PositiveInfinity, 0 })), Is.EqualTo(size));
    }

    [Test]
    public void TheSetting_IsTheProportion()
    {
        Assert.That(GizmoSize.Ring(100, 1), Is.EqualTo(12).Within(1e-9));
        Assert.That(GizmoSize.Ring(100, 0.5), Is.EqualTo(6).Within(1e-9));
        Assert.That(GizmoSize.Arrow(100, 10), Is.EqualTo(60).Within(1e-9));
        Assert.That(GizmoSize.Ring(1, 1), Is.EqualTo(2).Within(1e-9), "not too small to grab");
        Assert.That(GizmoSize.Ring(GizmoSize.OfPieces(Array.Empty<double>()), 1), Is.EqualTo(10).Within(1e-9), "a level with no pieces");
    }

    /// <summary>The ring is a hero or so across (a hero is about 19 units tall in the scene) in small levels and large.</summary>
    [TestCase("TOWN.GOB")]
    [TestCase("TAVERN.GOB")]
    [TestCase("CELLAR1.GOB")]
    [TestCase("THIEVES1.GOB")]
    public void InTheGamesLevels_TheRingIsAFewUnits(string gob)
    {
        var parts = BgdaWorldParts.Read(BgdaWorldCollisionTests.World(BgdaWorldCollisionTests.TestFiles(), gob));
        var ring = GizmoSize.Ring(GizmoSize.OfPieces(parts.Elements.Where(e => e.Mesh.Length > 0).Select(Side)), 1);
        Assert.That(ring, Is.GreaterThan(4));
        Assert.That(ring, Is.LessThan(17));
    }

    private static double Side(BgdaWorldParts.Element element)
    {
        var corners = BgdaPieceMesh.Triangles(element.Mesh).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
        return corners.Count == 0 ? 0 : Enumerable.Range(0, 3).Max(k => (corners.Max(c => c[k]) - corners.Min(c => c[k])) / 16.0);
    }
}
