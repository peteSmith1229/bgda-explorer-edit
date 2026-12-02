using System;

namespace WorldExplorer;

/// <summary>
/// The arithmetic behind dragging a yaw ring (<see cref="RotateGizmoVisual"/>), kept free of WPF so it can be tested.
///
/// <para>The ring lies in the level's ground plane. Projecting the cursor onto that plane (what HelixToolkit's
/// RotateManipulator does) breaks down when the camera is close and looks across the ground: near the horizon a
/// pixel's move swings that point to the far side of the ring, and above it the cursor's ray meets the plane behind
/// the camera, so the ring jumps or turns the wrong way. Instead, the drag works on the
/// screen: the plane's X and Y axes are projected once at the ring's centre, and each cursor position is written in
/// terms of them (the inverse of that local projection). Its angle is the yaw under the cursor, so the ring follows
/// the cursor round the centre whether the camera is above or below the plane, near or far, and never jumps by
/// crossing the horizon.</para>
/// </summary>
internal static class YawDragMath
{
    /// <summary>
    /// Below this, the ring is seen almost edge-on (it is roughly the sine of the camera's angle above the plane), too
    /// flat to say where on it the cursor is; dragging sideways turns the ring instead (<see cref="EdgeOnDegreesPerPixel"/>).
    /// </summary>
    public const double MinFlatness = 0.12;

    /// <summary>Degrees per pixel of sideways drag when the ring is seen edge-on.</summary>
    public const double EdgeOnDegreesPerPixel = 0.5;

    /// <summary>Cursor positions closer to the centre than this (a fraction of the projected axis length) give no angle.</summary>
    public const double MinRadius = 0.08;

    /// <summary>
    /// True when the ring, whose plane's X and Y axes project to the screen vectors <paramref name="ax"/> and
    /// <paramref name="ay"/> from its centre, is open enough for <see cref="PlaneAngle"/>: the area its axes span,
    /// against the longer of the two, is at least <see cref="MinFlatness"/>.
    /// </summary>
    public static bool CanUsePlane((double X, double Y) ax, (double X, double Y) ay)
    {
        var longest = Math.Max(ax.X * ax.X + ax.Y * ax.Y, ay.X * ay.X + ay.Y * ay.Y);
        if (longest < 1e-12) return false;
        return Math.Abs(Cross(ax, ay)) >= MinFlatness * longest;
    }

    /// <summary>
    /// The yaw in degrees (from the plane's +X towards +Y, as a positive rotation about +Z) of the point
    /// <paramref name="d"/> pixels from the ring's centre, given the projected axes <paramref name="ax"/> and
    /// <paramref name="ay"/>; null when the point is too close to the centre to say. Any screen convention works
    /// (y up or down) as long as all three vectors use the same one.
    /// </summary>
    public static double? PlaneAngle((double X, double Y) ax, (double X, double Y) ay, (double X, double Y) d)
    {
        var det = Cross(ax, ay);
        if (Math.Abs(det) < 1e-12) return null;
        var a = Cross(d, ay) / det;   // d = a·ax + b·ay
        var b = Cross(ax, d) / det;
        if (a * a + b * b < MinRadius * MinRadius) return null;
        return Math.Atan2(b, a) * 180.0 / Math.PI;
    }

    /// <summary>The change from <paramref name="from"/> to <paramref name="to"/> (degrees) the short way round, in (-180, 180].</summary>
    public static double Delta(double from, double to)
    {
        var d = (to - from) % 360.0;
        if (d > 180.0) d -= 360.0;
        else if (d <= -180.0) d += 360.0;
        return d;
    }

    private static double Cross((double X, double Y) u, (double X, double Y) v) => u.X * v.Y - u.Y * v.X;
}
