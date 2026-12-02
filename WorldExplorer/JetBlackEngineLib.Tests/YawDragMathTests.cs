using System;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The rotate gizmo's arithmetic (WorldExplorer's YawDragMath): dragging round the ring follows the ring as it is drawn,
/// seen from above, below, mirrored, and zoomed in looking across the ground, and moving the cursor up past the horizon
/// doesn't make it jump (which projecting the cursor onto the ground, as HelixToolkit's ring did, does).
/// </summary>
public class YawDragMathTests
{
    /// <summary>A pin-hole camera with Z up and screen y down, projecting the way the viewport does.</summary>
    private sealed record Camera((double X, double Y, double Z) Position, (double X, double Y, double Z) Look,
        bool Mirrored = false)
    {
        private const double Focal = 800, Width = 1600, Height = 1000;

        public (double X, double Y)? Project((double X, double Y, double Z) p)
        {
            var (f, r, u) = Basis();
            var d = (p.X - Position.X, p.Y - Position.Y, p.Z - Position.Z);
            var z = Dot(d, f);
            if (z <= 1e-9) return null;
            var sx = Dot(d, r) / z * Focal;
            if (Mirrored) sx = -sx;
            return (Width / 2 + sx, Height / 2 - Dot(d, u) / z * Focal);
        }

        /// <summary>Where the ray under screen point <paramref name="s"/> meets the plane z = 0, in front of the camera or not.</summary>
        public (double X, double Y) OnGround((double X, double Y) s)
        {
            var (f, r, u) = Basis();
            var sx = (s.X - Width / 2) / Focal;
            if (Mirrored) sx = -sx;
            var sy = -(s.Y - Height / 2) / Focal;
            var dir = (f.X + r.X * sx + u.X * sy, f.Y + r.Y * sx + u.Y * sy, f.Z + r.Z * sx + u.Z * sy);
            var t = -Position.Z / dir.Item3;
            return (Position.X + t * dir.Item1, Position.Y + t * dir.Item2);
        }

        public double HorizonY => Height / 2 - Focal * Math.Tan(-Math.Atan2(Look.Z, Math.Sqrt(Look.X * Look.X + Look.Y * Look.Y)));

        private ((double X, double Y, double Z) F, (double X, double Y, double Z) R, (double X, double Y, double Z) U) Basis()
        {
            var f = Unit(Look);
            var r = Unit(Cross(f, (0, 0, 1)));
            return (f, r, Cross(r, f));
        }
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static (double X, double Y, double Z) Unit((double X, double Y, double Z) v)
    {
        var l = Math.Sqrt(Dot(v, v));
        return (v.X / l, v.Y / l, v.Z / l);
    }

    /// <summary>The ring's centre on the screen and the plane's X and Y axes (length <paramref name="r"/>) from it.</summary>
    private static ((double X, double Y) Centre, (double X, double Y) Ax, (double X, double Y) Ay) Frame(Camera camera, double r)
    {
        var c = camera.Project((0, 0, 0))!.Value;
        var x = camera.Project((r, 0, 0))!.Value;
        var y = camera.Project((0, r, 0))!.Value;
        return (c, (x.X - c.X, x.Y - c.Y), (y.X - c.X, y.Y - c.Y));
    }

    /// <summary>Walks the cursor once round the ring as drawn: every step turns it forwards, 360° in all.</summary>
    private static void AssertFollowsTheRing(Camera camera, double ring, double frame)
    {
        var (c, ax, ay) = Frame(camera, frame);
        Assert.That(YawDragMath.CanUsePlane(ax, ay), Is.True);
        double? last = null;
        double total = 0;
        for (var degrees = 0; degrees <= 360; degrees += 5)
        {
            var t = degrees * Math.PI / 180;
            var s = camera.Project((ring * Math.Cos(t), ring * Math.Sin(t), 0))!.Value;
            var angle = YawDragMath.PlaneAngle(ax, ay, (s.X - c.X, s.Y - c.Y));
            Assert.That(angle, Is.Not.Null, $"at {degrees}°");
            if (last is { } l)
            {
                var step = YawDragMath.Delta(l, angle!.Value);
                Assert.That(step, Is.GreaterThan(0), $"at {degrees}°");
                total += step;
            }

            last = angle;
        }

        Assert.That(total, Is.EqualTo(360).Within(25));
    }

    [Test]
    public void FromAbove() => AssertFollowsTheRing(new Camera((0, -1, 300), (0, 0.003, -1)), 20, 20);

    [Test]
    public void FromAbove_Mirrored() => AssertFollowsTheRing(new Camera((0, -1, 300), (0, 0.003, -1), Mirrored: true), 20, 20);

    [Test]
    public void FromBelow() => AssertFollowsTheRing(new Camera((5, -200, -120), (-5, 200, 120)), 20, 20);

    [Test]
    public void ZoomedIn_LookingAcross() => AssertFollowsTheRing(new Camera((0, -60, 12), (0, 60, -12)), 20, 15);

    [Test]
    public void CrossingTheHorizon_DoesNotJump()
    {
        var camera = new Camera((0, -60, 12), (0, 60, -12));
        var (c, ax, ay) = Frame(camera, 15);
        var x = c.X + 40;
        double largestStep = 0, largestGroundStep = 0;
        double? last = null, lastGround = null;
        for (var y = c.Y - 20; y > camera.HorizonY - 40; y -= 1)
        {
            var angle = YawDragMath.PlaneAngle(ax, ay, (x - c.X, y - c.Y))!.Value;
            var g = camera.OnGround((x, y));
            var ground = Math.Atan2(g.Y, g.X) * 180 / Math.PI;
            if (last is { } l) largestStep = Math.Max(largestStep, Math.Abs(YawDragMath.Delta(l, angle)));
            if (lastGround is { } lg) largestGroundStep = Math.Max(largestGroundStep, Math.Abs(YawDragMath.Delta(lg, ground)));
            last = angle;
            lastGround = ground;
        }

        Assert.That(largestStep, Is.LessThan(3), "a pixel never turns the ring more than a few degrees");
        Assert.That(largestGroundStep, Is.GreaterThan(90), "projecting onto the ground jumps at the horizon");
    }

    [Test]
    public void EdgeOn_TurnsBySidewaysDrag()
    {
        var (_, ax, ay) = Frame(new Camera((0, -200, 0.5), (0, 200, -0.5)), 20);
        Assert.That(YawDragMath.CanUsePlane(ax, ay), Is.False);
    }

    [Test]
    public void NearTheCentre_GivesNoAngle() =>
        Assert.That(YawDragMath.PlaneAngle((100, 0), (0, -100), (2, 3)), Is.Null);

    [TestCase(170, -170, 20)]
    [TestCase(-170, 170, -20)]
    [TestCase(10, 30, 20)]
    [TestCase(0, 180, 180)]
    public void Delta_IsTheShortWay(double from, double to, double expected) =>
        Assert.That(YawDragMath.Delta(from, to), Is.EqualTo(expected).Within(1e-9));
}
