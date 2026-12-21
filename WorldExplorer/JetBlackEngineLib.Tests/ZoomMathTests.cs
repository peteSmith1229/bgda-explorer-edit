using System;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>The Level view's zoom (WorldExplorer's ZoomMath): it never runs out, and is quick from far away.</summary>
[TestFixture]
public class ZoomMathTests
{
    private const double Nearest = 4;

    [Test]
    public void ZoomingInNeverStops()
    {
        double position = 0, distance = 500;
        for (var i = 0; i < 400; i++)
        {
            var (move, ahead) = ZoomMath.Zoom(distance, null, 1, Nearest);
            Assert.That(move >= Nearest * (1 - ZoomMath.Share) - 1e-9, Is.True, $"notch {i} moves {move}");
            position += move;
            distance = ahead;
        }

        Assert.That(position > 500, Is.True, "past the point first looked at");
        Assert.That(distance, Is.EqualTo(Nearest));
    }

    [Test]
    public void ABigLevelIsCrossedInAFewNotches()
    {
        double left = 5000, distance = 20;   // the point looked at is close by, the floor far off
        var notches = 0;
        while (left > Nearest && notches < 1000)
        {
            var (move, ahead) = ZoomMath.Zoom(distance, left, 1, Nearest);
            left -= move;
            distance = ahead;
            notches++;
        }

        Assert.That(notches < 50, Is.True, $"{notches} notches");
    }

    [Test]
    public void ItLooksAtWhatIsAhead()
    {
        var (move, ahead) = ZoomMath.Zoom(900, 100, 1, Nearest);
        Assert.That(Math.Abs(move - 15) < 1e-9, Is.True);
        Assert.That(Math.Abs(ahead - 85) < 1e-9, Is.True, "turning and panning then go by the thing seen");
    }

    [Test]
    public void ZoomingOutUndoesZoomingIn()
    {
        var (forward, near) = ZoomMath.Zoom(200, null, 1, Nearest);
        var (back, far) = ZoomMath.Zoom(near, null, -1, Nearest);
        Assert.That(Math.Abs(forward + back) < 1e-9, Is.True);
        Assert.That(Math.Abs(far - 200) < 1e-9, Is.True);
    }

    [Test]
    public void ZoomingOutStopsAtTheFarthest()
    {
        var distance = 200.0;
        for (var i = 0; i < 100; i++)
        {
            var (move, ahead) = ZoomMath.Zoom(distance, null, -1, Nearest, 3000);
            Assert.That(move <= 0, Is.True);
            distance = ahead;
        }

        Assert.That(Math.Abs(distance - 3000) < 1e-6, Is.True);
        Assert.That(ZoomMath.Zoom(5000, null, -1, Nearest, 3000).Move, Is.EqualTo(0), "farther already: it stays");
    }

    [Test]
    public void AnOddDistanceDoesNoHarm()
    {
        Assert.That(ZoomMath.Zoom(1e-9, null, 1, Nearest).Distance, Is.EqualTo(Nearest));
        Assert.That(double.IsFinite(ZoomMath.Zoom(double.PositiveInfinity, null, 1, Nearest).Move), Is.True);
        Assert.That(double.IsFinite(ZoomMath.Zoom(double.NaN, null, 1, Nearest).Move), Is.True);
    }
}
