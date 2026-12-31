using HelixToolkit.Wpf;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media.Media3D;
using WorldExplorer.Win3D;

namespace WorldExplorer;

/// <summary>
/// The arrows that move the selected water: one square, or all of a pool at once. The sibling of
/// <see cref="ElementDragGizmo"/> for squares of water, whose place isn't turned with them and which move by whole
/// sixteenths, all alike, so that they stay side by side (<see cref="BgdaWater.Step"/>).
/// </summary>
internal sealed class WaterDragGizmo
{
    private static readonly DependencyPropertyDescriptor TargetTransformDpd =
        DependencyPropertyDescriptor.FromProperty(
            TranslateGizmoVisual.TargetTransformProperty, typeof(TranslateGizmoVisual));

    private readonly HelixViewport3D _viewport;

    private TranslateGizmoVisual? _manip;
    private LevelViewModel? _lvm;
    private List<(WorldElement Square, Vector3D Position, Rect3D Bounds)> _from = new();     // where each was when the arrows came
    private bool _dragStarted;

    public WaterDragGizmo(HelixViewport3D viewport) => _viewport = viewport;

    /// <summary>Raised whenever a drag moves the water, so the properties panel can show where it is.</summary>
    public event Action? WaterMoved;

    /// <summary>Puts the arrows in the middle of <paramref name="squares"/>, at their height.</summary>
    public void Attach(IReadOnlyList<WorldElement> squares, LevelViewModel lvm)
    {
        Detach();
        var box = BgdaWater.Box(squares);
        if (box.IsEmpty) return;
        _lvm = lvm;
        _from = squares.Select(s => (s, s.Position, s.BoundingBox)).ToList();

        // as large as an element's
        var size = (lvm.PieceSpan > 0 ? Math.Max(2.0, lvm.PieceSpan * 0.08) : 10.0) * App.Settings.Get("Editor.GizmoScale", 1.0) / 2;
        _manip = new TranslateGizmoVisual(length: size, diameter: size * 0.1,
            position: new Point3D(box.X + (box.SizeX / 2), box.Y + (box.SizeY / 2), box.Z));
        TargetTransformDpd.AddValueChanged(_manip, OnTransformChanged);
        _manip.DragCompleted += EndDrag;
        _viewport.Children.Insert(0, _manip);   // drawn before the level: water in front would hide what is drawn after it
        _dragStarted = false;
    }

    public void Detach()
    {
        if (_manip != null)
        {
            TargetTransformDpd.RemoveValueChanged(_manip, OnTransformChanged);
            _manip.DragCompleted -= EndDrag;
            _viewport.Children.Remove(_manip);
            _manip = null;
        }

        _lvm = null;
        _from.Clear();
        _dragStarted = false;
    }

    private void OnTransformChanged(object? sender, EventArgs e)
    {
        if (_manip == null || _lvm == null) return;
        if (!_dragStarted)
        {
            _lvm.PushUndoSnapshot();    // before anything moves
            _dragStarted = true;
        }

        // From where it all began, not from the last place: the step's limits count from there too.
        foreach (var (square, position, bounds) in _from) BgdaWater.Place(square, position, bounds, new Vector3D(0, 0, 0));
        var d = _manip.TargetTransform.Transform(new Point3D(0, 0, 0));
        var step = BgdaWater.Step(_from.Select(f => f.Square).ToList(), new Vector3D(d.X, d.Y, d.Z));
        foreach (var (square, position, bounds) in _from)
        {
            BgdaWater.Place(square, position, bounds, step);
            if (_lvm.GetElementVisual(square) is { } visual) visual.Transform = WaterVisuals.Place(square);
        }

        WaterMoved?.Invoke();
    }

    /// <summary>Called when the mouse button is let go: commits the move. Does nothing after a plain click.</summary>
    public void EndDrag()
    {
        if (!_dragStarted || _lvm == null) return;
        _dragStarted = false;
        _lvm.FinalizeEdit();
    }
}
