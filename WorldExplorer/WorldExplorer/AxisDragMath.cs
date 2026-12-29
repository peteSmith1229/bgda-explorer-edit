using System;

namespace WorldExplorer;

/// <summary>
/// Where along a gizmo's arrow the mouse points: the place on the arrow's line that is nearest to the line of sight
/// through the cursor. Dragging by the difference between two such places keeps the object under the cursor from any view.
/// </summary>
internal static class AxisDragMath
{
    /// <summary>Within about 3° of looking along the arrow, a pixel would be worth a great distance: it can't be dragged then.</summary>
    private const double SteepestSquared = 0.0027;

    /// <param name="point">A point the arrow's line goes through.</param>
    /// <param name="axis">The arrow's direction, of length 1.</param>
    /// <param name="eye">Where the line of sight starts: the camera.</param>
    /// <param name="sight">The direction of the line of sight, of any length.</param>
    /// <param name="farthest">How far from the camera the place may be. The line runs out to the horizon, where a pixel is worth any distance.</param>
    /// <returns>The distance along the axis from <paramref name="point"/>, or null when the cursor doesn't point at a place on it.</returns>
    public static double? Along((double X, double Y, double Z) point, (double X, double Y, double Z) axis,
        (double X, double Y, double Z) eye, (double X, double Y, double Z) sight, double farthest)
    {
        var length = Math.Sqrt(Dot(sight, sight));
        if (length <= 0 || double.IsNaN(length)) return null;
        sight = (sight.X / length, sight.Y / length, sight.Z / length);

        var from = (X: point.X - eye.X, Y: point.Y - eye.Y, Z: point.Z - eye.Z);
        var b = Dot(axis, sight);
        var steep = 1 - b * b;
        if (steep < SteepestSquared) return null;

        var d = Dot(axis, from);
        var e = Dot(sight, from);
        var ahead = (e - b * d) / steep;
        if (!(ahead > 0) || ahead > farthest) return null;   // behind the camera, past the horizon, or nearly there
        return (b * e - d) / steep;
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
