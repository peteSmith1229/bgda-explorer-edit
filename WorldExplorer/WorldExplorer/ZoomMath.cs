using System;

namespace WorldExplorer;

/// <summary>
/// How far one notch of the wheel moves the Level view's camera.
///
/// <para>Zooming towards a fixed point, as the 3D control does by itself, takes a share of what is left each time:
/// the steps shrink to nothing at that point and the camera never gets past it, wherever the thing you want to look
/// at is. Here a notch covers a share of the distance to whatever is in the middle of the view, never less than a
/// small step, and the point the camera looks at is pushed ahead of it. So it is quick over a big level, slows down
/// near a surface, and goes through and on.</para>
/// </summary>
internal static class ZoomMath
{
    /// <summary>What a notch leaves of the distance.</summary>
    public const double Share = 0.85;

    /// <param name="distance">How far ahead the point is that the camera looks at.</param>
    /// <param name="depth">How far ahead the nearest thing in the middle of the view is, or null when there is none.</param>
    /// <param name="notches">Wheel notches: positive zooms in, negative out.</param>
    /// <param name="nearest">The closest the point looked at may come; it also sets the smallest step.</param>
    /// <param name="farthest">The farthest zooming out takes that point: beyond it the level is a dot.</param>
    /// <returns>How far to move the camera along its view (negative: back), and how far ahead the point looked at is then.</returns>
    public static (double Move, double Distance) Zoom(double distance, double? depth, double notches, double nearest,
        double farthest = double.PositiveInfinity)
    {
        // Turning, panning and zooming out all go by the point looked at, so while zooming in it is put on what is seen.
        var from = notches > 0 && depth is { } d ? d : distance;
        if (double.IsNaN(from) || double.IsInfinity(from)) from = nearest;
        from = Math.Max(from, nearest);

        var move = from * (1 - Math.Pow(Share, notches));
        if (move < 0) move = Math.Min(0, Math.Max(move, from - Math.Max(farthest, nearest)));
        return (move, Math.Max(from - move, nearest));
    }
}
