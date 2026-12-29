using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>Dragging a gizmo's arrow in the Level view (WorldExplorer's AxisDragMath): the object stays under the cursor.</summary>
public class AxisDragMathTests
{
    private static readonly (double X, double Y, double Z) Eye = (60, 690, 160), Kobold = (47.7, 657, 90);

    private static (double, double, double) SightTo(double x, double y, double z) => (x - Eye.X, y - Eye.Y, z - Eye.Z);

    [TestCase(1, 0, 0)]
    [TestCase(0, 1, 0)]
    [TestCase(0, 0, 1)]
    public void PointingAtAPlaceOnTheArrowsLine_GivesThatPlace(double x, double y, double z)
    {
        foreach (var at in new[] { -20.0, -3, 0, 2.9, 7.7, 40 })
        {
            var sight = SightTo(Kobold.X + x * at, Kobold.Y + y * at, Kobold.Z + z * at);
            Assert.That(AxisDragMath.Along(Kobold, (x, y, z), Eye, sight, 2000), Is.EqualTo(at).Within(1e-6));
        }
    }

    [Test]
    public void PointingBesideTheLine_GivesTheNearestPlaceOnIt()
    {
        // From 100 above, at a point of the floor 30 to the side of the arrow: the line of sight comes nearest to the
        // arrow a little above the floor, after 10,000 of 10,900 parts of the way down.
        var along = AxisDragMath.Along((0, 0, 0), (1, 0, 0), (0, 0, 100), (5, 30, -100), 2000);
        Assert.That(along, Is.EqualTo(5 * 10_000 / 10_900.0).Within(1e-6));
    }

    [Test]
    public void AlongTheLineOfSight_BehindTheCamera_AndPastTheHorizon_GiveNothing()
    {
        Assert.That(AxisDragMath.Along((0, 0, 0), (1, 0, 0), (-100, 0, 0), (1, 0.01, 0), 2000), Is.Null, "looking along the arrow");
        Assert.That(AxisDragMath.Along((0, 0, 0), (1, 0, 0), (0, 0, 100), (1, 0, 0.2), 2000), Is.Null, "above the horizon");
        Assert.That(AxisDragMath.Along((0, 0, 0), (1, 0, 0), (0, 0, 100), (1, 0, -0.03), 2000), Is.Null, "nearly at it");
        Assert.That(AxisDragMath.Along((0, 0, 0), (1, 0, 0), (0, 0, 100), (0, 0, 0), 2000), Is.Null, "no line of sight");
    }
}
