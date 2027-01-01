using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldExplorer;

/// <summary>
/// How large the Level view's arrows and ring are: in proportion to the level's pieces, times the Gizmo size chosen in
/// Settings.
/// </summary>
internal static class GizmoSize
{
    /// <summary>The setting that keeps the size chosen (1 is the usual).</summary>
    public const string Setting = "Editor.GizmoScale";

    /// <summary>
    /// The size to go by: that of the level's larger pieces, all but the largest in a hundred. Only how large each piece is
    /// counts, not where its mesh lies: a piece that swings on a hinge can keep its mesh 1,750 units from its origin, and
    /// two of those in the town, taken by the box around all the meshes, made the gizmo nine times as large.
    /// </summary>
    /// <param name="sides">The longest side of each piece's mesh.</param>
    public static double OfPieces(IEnumerable<double> sides)
    {
        var sorted = sides.Where(s => s > 0 && double.IsFinite(s)).OrderBy(s => s).ToList();
        return sorted.Count == 0 ? 0 : sorted[(int)((sorted.Count - 1) * 0.99)];
    }

    /// <summary>The ring's radius in scene units.</summary>
    /// <param name="pieceSize">From <see cref="OfPieces"/>; 0 when the level has no pieces.</param>
    /// <param name="setting">The Gizmo size chosen in Settings.</param>
    public static double Ring(double pieceSize, double setting) => (pieceSize > 0 ? Math.Max(2, pieceSize * 0.12) : 10) * setting;

    /// <summary>The length of an arrow: half the ring's radius.</summary>
    public static double Arrow(double pieceSize, double setting) => Ring(pieceSize, setting) / 2;
}
