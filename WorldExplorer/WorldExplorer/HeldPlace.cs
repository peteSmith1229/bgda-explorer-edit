using HelixToolkit.Wpf;
using JetBlackEngineLib.Data.Equipment;
using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using WorldExplorer.Win3D;

namespace WorldExplorer;

/// <summary>Where a preview draws a held model of EQUIPMNT.LMP: on its own, or in a hero's hand.</summary>
/// <param name="Label">"On its own", "In Vahn's hand".</param>
/// <param name="Wearer">The hero's own models, or null on its own.</param>
internal sealed record HeldPlace(string Label, ArmourScene.Wearer? Wearer, HeldMount? Mount)
{
    public Transform3D Transform => Mount == null ? Transform3D.Identity : new MatrixTransform3D(Placement(Mount));

    /// <summary>The hero as models to draw beside it; none on its own.</summary>
    public IEnumerable<Model3D> Hero()
    {
        if (Wearer == null) yield break;
        yield return Conversions.CreateModel3D(Wearer.Body, Wearer.BodyTexture);
        yield return Conversions.CreateModel3D(Wearer.Hair, Wearer.HairTexture);
    }

    /// <summary>The mount as a WPF matrix (rows X, Y, Z, then the translation: the same row-vector convention).</summary>
    private static Matrix3D Placement(HeldMount m) => new(
        m.Rows[0], m.Rows[1], m.Rows[2], 0,
        m.Rows[3], m.Rows[4], m.Rows[5], 0,
        m.Rows[6], m.Rows[7], m.Rows[8], 0,
        m.Rows[9], m.Rows[10], m.Rows[11], 1);

    /// <summary>
    /// Points the camera at the model's box. On its own it lies flat, so it is looked at from above: a shield's face, a
    /// blade's whole length, pointing up.
    /// </summary>
    public void Frame(HelixViewport3D viewport, Rect3D bounds)
    {
        var isFlat = Mount == null && bounds.SizeZ < 0.6 * Math.Max(bounds.SizeX, bounds.SizeY);
        if (!isFlat || viewport.Camera is not PerspectiveCamera { FieldOfView: > 0 and < 180 } camera || viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0)
        {
            MainWindow.FrameBounds(viewport, bounds);
            return;
        }

        const double down = 65 * Math.PI / 180;
        var tall = bounds.SizeY * Math.Sin(down) + bounds.SizeZ * Math.Cos(down);
        // the field of view is the width's
        var half = Math.Tan(camera.FieldOfView * Math.PI / 360);
        var distance = Math.Max(1, 0.65 * Math.Max(bounds.SizeX / half, tall / half * viewport.ActualWidth / viewport.ActualHeight)) + bounds.SizeZ;
        camera.LookDirection = new Vector3D(0, distance * Math.Cos(down), -distance * Math.Sin(down));
        camera.Position = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2) - camera.LookDirection;
        camera.UpDirection = new Vector3D(0, 0, 1);
    }

    /// <summary>
    /// On its own, and in the hand of each hero whose models are found (HUMAN.LMP, ELF.LMP, DWARF.LMP in
    /// <paramref name="dataFolder"/>) and who has the model's mount.
    /// </summary>
    public static IReadOnlyList<HeldPlace> For(byte[] vif, string? dataFolder)
    {
        var places = new List<HeldPlace> { new("On its own", null, null) };
        var mount = HeldModel.Mount(vif);
        if (mount == HeldModel.NoMount) return places;
        foreach (var c in HeldMounts.Heroes)
        {
            if (ArmourScene.Find(c, dataFolder, out _) is not { } wearer) continue;
            var mounts = HeldMounts.FromBody(wearer.Models.BodyVif);
            if (mount < mounts.Length && mounts[mount] is { } hand) places.Add(new HeldPlace($"In {HeldMounts.HeroName(c)}'s hand", wearer, hand));
        }

        return places;
    }
}
