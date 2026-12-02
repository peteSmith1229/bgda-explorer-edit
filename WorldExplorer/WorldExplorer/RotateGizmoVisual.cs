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
/// A single-axis rotation gizmo — one gold ring around the Z (yaw) axis — with a settable ring size.
///
/// <para>Both objects and elements in these games rotate only about Z, so one ring is all that's needed. Dragging the
/// ring with the left or right mouse button turns it; <see cref="TargetTransform"/> holds the rotation swept since the
/// gizmo appeared (controllers read the yaw with <c>atan2(M12, M11)</c>), and <see cref="DragCompleted"/> says when
/// the button is let go, so the controller can commit the edit.</para>
///
/// <para>The ring used to be HelixToolkit's RotateManipulator, which finds the cursor by projecting it onto the
/// ground plane. Zoomed in, with the camera looking across the ground, a pixel's move near the horizon swings that
/// point to the far side of the ring (above it, the ray meets the plane behind the camera), and the ring jumped or
/// turned the wrong way. This ring works out the angle on the
/// screen instead (<see cref="YawDragMath"/>), so it follows the cursor round its centre from any view. It also only
/// committed on a left-button release, so a right-button drag was never written.</para>
/// </summary>
public sealed class RotateGizmoVisual : ModelVisual3D
{
    /// <summary>The cumulative rotation produced by dragging the ring.</summary>
    public static readonly DependencyProperty TargetTransformProperty =
        DependencyProperty.Register(
            nameof(TargetTransform),
            typeof(Transform3D),
            typeof(RotateGizmoVisual),
            new FrameworkPropertyMetadata(
                Transform3D.Identity, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public Transform3D TargetTransform
    {
        get => (Transform3D)GetValue(TargetTransformProperty);
        set => SetValue(TargetTransformProperty, value);
    }

    /// <summary>Raised when the mouse button that started a drag is let go (or the drag is otherwise cut short).</summary>
    public event Action? DragCompleted;

    /// <param name="diameter">Outer diameter of the ring (≈ 2 × the arrow length looks balanced).</param>
    /// <param name="innerDiameter">Inner diameter; the gap to <paramref name="diameter"/> is the band thickness.</param>
    /// <param name="length">Ring depth along the Z axis (a thin flat band).</param>
    /// <param name="position">World position of the gizmo origin (the object/element centre).</param>
    public RotateGizmoVisual(double diameter, double innerDiameter, double length, Point3D position)
    {
        Children.Add(new YawRing(this, diameter, innerDiameter, length, position));
    }

    /// <summary>The ring: its geometry, hover highlight and drag.</summary>
    private sealed class YawRing : UIElement3D
    {
        private static readonly Vector3D ZAxis = new(0, 0, 1);
        private static readonly Material NormalMaterial = MaterialHelper.CreateMaterial(Colors.Gold);
        private static readonly Material HoverMaterial = MaterialHelper.CreateMaterial(Color.FromRgb(255, 240, 140));

        private readonly RotateGizmoVisual _owner;
        private readonly Point3D _centre;
        private readonly double _radius;
        private readonly GeometryModel3D _model;

        private bool _dragging;
        private MouseButton _button;
        private Viewport3D? _viewport;
        private bool _usePlane;                       // false: seen edge-on, turn by dragging sideways
        private Point _centreOnScreen;
        private (double X, double Y) _axisX, _axisY;  // the plane's +X and +Y as screen vectors from the centre
        private double? _lastAngle;
        private double _lastX;
        private double _total;                        // degrees turned since the gizmo appeared

        public YawRing(RotateGizmoVisual owner, double diameter, double innerDiameter, double length, Point3D centre)
        {
            _owner = owner;
            _centre = centre;
            _radius = diameter / 2;

            var mb = new MeshBuilder(false, false);
            mb.AddPipe(centre - ZAxis * (length / 2), centre + ZAxis * (length / 2), innerDiameter, diameter, 72);
            _model = new GeometryModel3D(mb.ToMesh(true), NormalMaterial) { BackMaterial = NormalMaterial };
            Visual3DModel = _model;
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            _model.Material = _model.BackMaterial = HoverMaterial;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_dragging) _model.Material = _model.BackMaterial = NormalMaterial;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (_dragging || e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;

            _viewport = FindViewport();
            if (_viewport?.Camera is not ProjectionCamera camera) return;

            SetUpScreenFrame(_viewport, camera);
            var p = e.GetPosition(_viewport);
            _lastAngle = _usePlane ? AngleAt(p) : null;
            _lastX = p.X;
            _button = e.ChangedButton;
            _dragging = CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging || _viewport == null) return;
            e.Handled = true;

            var p = e.GetPosition(_viewport);
            double delta;
            if (_usePlane)
            {
                if (AngleAt(p) is not { } angle) return;   // too close to the centre to say
                delta = _lastAngle is { } last ? YawDragMath.Delta(last, angle) : 0;
                _lastAngle = angle;
            }
            else
            {
                // Edge-on: pulling the near side of the ring to the right turns it anticlockwise seen from above.
                delta = (p.X - _lastX) * YawDragMath.EdgeOnDegreesPerPixel;
                _lastX = p.X;
            }

            if (delta == 0) return;
            _total += delta;
            _owner.TargetTransform = new RotateTransform3D(new AxisAngleRotation3D(ZAxis, _total), _centre);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging || e.ChangedButton != _button) return;
            e.Handled = true;   // after a right-button drag, no context menu
            EndDrag();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_dragging) EndDrag();
        }

        private void EndDrag()
        {
            _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (!IsMouseOver) _model.Material = _model.BackMaterial = NormalMaterial;
            _owner.DragCompleted?.Invoke();
        }

        /// <summary>
        /// Projects the ring's centre and the plane's X and Y axes onto the screen, once per drag (the camera doesn't
        /// move while dragging). With a perspective camera the axes are measured over a short distance in front of
        /// the camera, so they stay valid when the camera is close to (or inside) the ring.
        /// </summary>
        private void SetUpScreenFrame(Viewport3D viewport, ProjectionCamera camera)
        {
            _usePlane = false;
            var r = _radius;
            if (camera is PerspectiveCamera perspective)
            {
                r = Math.Min(r, (_centre - perspective.Position).Length * 0.25);
            }

            if (r <= 0) return;
            var px = _centre + new Vector3D(r, 0, 0);
            var py = _centre + new Vector3D(0, r, 0);
            if (!InFront(camera, _centre) || !InFront(camera, px) || !InFront(camera, py)) return;

            _centreOnScreen = viewport.Point3DtoPoint2D(_centre);
            var sx = viewport.Point3DtoPoint2D(px);
            var sy = viewport.Point3DtoPoint2D(py);
            _axisX = (sx.X - _centreOnScreen.X, sx.Y - _centreOnScreen.Y);
            _axisY = (sy.X - _centreOnScreen.X, sy.Y - _centreOnScreen.Y);
            _usePlane = YawDragMath.CanUsePlane(_axisX, _axisY);
        }

        private double? AngleAt(Point p) =>
            YawDragMath.PlaneAngle(_axisX, _axisY, (p.X - _centreOnScreen.X, p.Y - _centreOnScreen.Y));

        private static bool InFront(ProjectionCamera camera, Point3D point) =>
            camera is not PerspectiveCamera perspective ||
            Vector3D.DotProduct(point - perspective.Position, perspective.LookDirection) >
            1e-6 * perspective.LookDirection.Length;

        private Viewport3D? FindViewport()
        {
            DependencyObject? node = this;
            while (node != null && node is not Viewport3D) node = VisualTreeHelper.GetParent(node);
            return node as Viewport3D;
        }
    }
}
