/*  Copyright (C) 2012 Ian Brown

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

using HelixToolkit.Wpf;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WorldExplorer;

/// <summary>
/// The arrows that move an object or element: one along each axis, dragged with the left or the right mouse button.
/// <see cref="TargetTransform"/> is the move so far (observe it with a <c>DependencyPropertyDescriptor</c>), and the
/// arrows go along with it.
///
/// <para><b>Why not the toolkit's.</b> <c>CombinedManipulator</c> can't size its arrows, and <c>TranslateManipulator</c>
/// lets the press go on to the camera, which takes the mouse away for a left drag (the view turned and the arrow stayed
/// where it was), and the release of a right drag go on to the right-click menu. It also moved things about four times as
/// far as the mouse. Here an arrow keeps the mouse to itself, and what it moves stays under the cursor
/// (<see cref="AxisDragMath"/>).</para>
/// </summary>
public sealed class TranslateGizmoVisual : ModelVisual3D
{
    /// <summary>The move made by dragging the arrows.</summary>
    public static readonly DependencyProperty TargetTransformProperty =
        DependencyProperty.Register(
            nameof(TargetTransform),
            typeof(Transform3D),
            typeof(TranslateGizmoVisual),
            new FrameworkPropertyMetadata(
                Transform3D.Identity, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (o, e) => ((TranslateGizmoVisual)o).Transform = (Transform3D)e.NewValue));

    public Transform3D TargetTransform
    {
        get => (Transform3D)GetValue(TargetTransformProperty);
        set => SetValue(TargetTransformProperty, value);
    }

    /// <summary>Raised when an arrow is let go, whichever button dragged it.</summary>
    public event Action? DragCompleted;

    /// <param name="length">Length of each arrow.</param>
    /// <param name="diameter">Thickness (arrow shaft) of each arrow.</param>
    /// <param name="position">World position of the gizmo's centre.</param>
    public TranslateGizmoVisual(double length, double diameter, Point3D position)
    {
        Children.Add(new Arrow(this, new Vector3D(1, 0, 0), Colors.Red, length, diameter, position));
        Children.Add(new Arrow(this, new Vector3D(0, 1, 0), Colors.Green, length, diameter, position));
        Children.Add(new Arrow(this, new Vector3D(0, 0, 1), Colors.Blue, length, diameter, position));
    }

    private sealed class Arrow : UIElement3D
    {
        /// <summary>How many times its distance from the camera at the start something can be dragged away.</summary>
        private const double Farthest = 20;

        private readonly TranslateGizmoVisual _owner;
        private readonly Vector3D _axis;
        private readonly Point3D _position;
        private readonly GeometryModel3D _model;
        private readonly Material _normal, _hover;

        private MouseButton? _button;   // the one dragging it
        private Viewport3D? _viewport;
        private Vector3D _movedBefore;  // by earlier drags of this gizmo
        private double _farthest;
        private double? _from;          // where along the axis it was pressed

        public Arrow(TranslateGizmoVisual owner, Vector3D axis, Color color, double length, double diameter, Point3D position)
        {
            _owner = owner;
            _axis = axis;
            _position = position;
            _normal = MaterialHelper.CreateMaterial(color);
            _hover = MaterialHelper.CreateMaterial(Color.FromRgb(Lighter(color.R), Lighter(color.G), Lighter(color.B)));

            var mb = new MeshBuilder(false, false);
            mb.AddArrow(position, position + axis * length, diameter);
            _model = new GeometryModel3D(mb.ToMesh(true), _normal) { BackMaterial = _normal };
            Visual3DModel = _model;
        }

        private static byte Lighter(byte part) => (byte)(part + (255 - part) / 2);

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            _model.Material = _model.BackMaterial = _hover;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_button == null) _model.Material = _model.BackMaterial = _normal;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (_button != null || e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;

            DependencyObject? node = this;
            while (node != null && node is not Viewport3D) node = VisualTreeHelper.GetParent(node);
            _viewport = node as Viewport3D;
            if (_viewport?.Camera is not ProjectionCamera camera) return;

            _movedBefore = (Vector3D)_owner.TargetTransform.Transform(new Point3D(0, 0, 0));
            _farthest = Math.Max(1, (_position + _movedBefore - camera.Position).Length) * Farthest;
            _from = Along(e.GetPosition(_viewport));
            if (CaptureMouse()) _button = e.ChangedButton;
            e.Handled = true;   // or the camera takes the mouse
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_button == null || _viewport == null) return;
            e.Handled = true;

            if (Along(e.GetPosition(_viewport)) is not { } at) return;
            _from ??= at;
            var move = _movedBefore + _axis * (at - _from.Value);
            if (move == (Vector3D)_owner.TargetTransform.Transform(new Point3D(0, 0, 0))) return;
            _owner.TargetTransform = new TranslateTransform3D(move);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (_button == null || e.ChangedButton != _button) return;
            e.Handled = true;   // after a right-button drag, no context menu
            EndDrag();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            EndDrag();
        }

        private void EndDrag()
        {
            if (_button == null) return;
            _button = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (!IsMouseOver) _model.Material = _model.BackMaterial = _normal;
            _owner.DragCompleted?.Invoke();
        }

        /// <summary>Where along the arrow's line the cursor points, or null when it doesn't.</summary>
        private double? Along(Point at)
        {
            if (_viewport?.GetRay(at) is not { } ray) return null;
            var p = _position + _movedBefore;
            return AxisDragMath.Along((p.X, p.Y, p.Z), (_axis.X, _axis.Y, _axis.Z),
                (ray.Origin.X, ray.Origin.Y, ray.Origin.Z), (ray.Direction.X, ray.Direction.Y, ray.Direction.Z), _farthest);
        }
    }
}
