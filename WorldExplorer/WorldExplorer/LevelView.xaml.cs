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
using JetBlackEngineLib;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WorldExplorer.Controls;
using WorldExplorer.Infrastructure;
using WorldExplorer.TreeView;
using WorldExplorer.Win3D;
using WorldExplorer.WorldDefs;

namespace WorldExplorer;

/// <summary>
/// Interaction logic for LevelView.xaml
/// </summary>
public partial class LevelView
{
    private LevelViewModel? _lvm;
    private ObjectDragGizmo? _gizmo;
    private ElementDragGizmo? _elementGizmo;
    private ObjectRotateGizmo? _objectRotateGizmo;
    private ElementRotateGizmo? _elementRotateGizmo;
    private WaterDragGizmo? _waterGizmo;
    // True while we set the selection ourselves, so the PropertyChanged observer
    // syncs the gizmos once at the end instead of on each intermediate change
    // (and avoids re-entrancy via the properties panel's two-way binding).
    private bool _suppressSelectionSync;

    public LevelView()
    {
        InitializeComponent();
        DataContextChanged += LevelView_DataContextChanged;
        viewport.PreviewMouseLeftButtonDown += Viewport_PreviewMouseLeftButtonDown;
        viewport.PreviewMouseLeftButtonUp += Viewport_PreviewMouseLeftButtonUp;
        viewport.PreviewMouseRightButtonDown += (_, e) => MoveCursor(e, now: true);
        viewport.PreviewMouseRightButtonDown += (_, e) => PressGizmoBehindTrigger(e);   // the ring turns with either button
        viewport.PreviewMouseMove += Viewport_PreviewMouseMove;
        viewport.PreviewMouseWheel += Viewport_PreviewMouseWheel;
        viewport.PreviewKeyDown += Viewport_KeyDown;

        viewport.ContextMenu = BuildViewportContextMenu();

        _gizmo = new ObjectDragGizmo(viewport);
        _elementGizmo = new ElementDragGizmo(viewport);
        _gizmo.ObjectMoved += () =>
        {
            propertiesArea.RefreshObjectFields();
            ShowSelectedCoordinates();
        };
        _elementGizmo.ElementMoved += () => propertiesArea.RefreshElementFields();
        _waterGizmo = new WaterDragGizmo(viewport);
        _waterGizmo.WaterMoved += () =>
        {
            propertiesArea.RefreshWaterFields();
            ShowSelectedCoordinates();
        };
        propertiesArea.ChangesApplied += (_, _) => ShowSelectedCoordinates();

        _objectRotateGizmo = new ObjectRotateGizmo(viewport);
        _elementRotateGizmo = new ElementRotateGizmo(viewport);
        // after a turn, so Apply Changes (or Enter) doesn't write the old I6 or cos/sin back
        _objectRotateGizmo.ObjectRotated += () => propertiesArea.RefreshObjectFields();
        _elementRotateGizmo.ElementRotated += () => propertiesArea.RefreshElementFields();

        viewport.AddHandler(
            UIElement.MouseLeftButtonUpEvent,
            new MouseButtonEventHandler(Viewport_DragMouseUp),
            handledEventsToo: true);

        ElementSelected(null);
        ShowCursorCoordinates();
        ShowSelectedCoordinates();
    }

    private NotificationService? Notifications => _lvm?.MainViewModel.Notifications;

    private void Viewport_DragMouseUp(object sender, MouseButtonEventArgs e)
    {
        _gizmo?.EndDrag();
        _elementGizmo?.EndDrag();
        _waterGizmo?.EndDrag();
        _objectRotateGizmo?.EndDrag();
        _elementRotateGizmo?.EndDrag();
    }

    private void Viewport_KeyDown(object sender, KeyEventArgs e)
    {
        if (_lvm == null) return;

        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

        switch (e.Key)
        {
            case Key.Z when ctrl && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift:
                _lvm.Redo();          // Ctrl+Shift+Z = redo
                e.Handled = true;
                break;

            case Key.Z when ctrl:
                _lvm.Undo();
                e.Handled = true;
                break;

            case Key.Y when ctrl:
                _lvm.Redo();
                e.Handled = true;
                break;

            case Key.L when !ctrl:
                _lvm.EnableLevelSpecifiedLights = !_lvm.EnableLevelSpecifiedLights;
                e.Handled = true;
                break;

            case Key.C when ctrl:
                CopySelection();
                e.Handled = true;
                break;

            case Key.V when ctrl:
                Paste();
                e.Handled = true;
                break;

            case Key.PageUp:
                ZoomBy(1);
                e.Handled = true;
                break;

            case Key.PageDown:
                ZoomBy(-1);
                e.Handled = true;
                break;

            case Key.D when ctrl:
                DuplicateSelection();
                e.Handled = true;
                break;

            case Key.Delete:
                DeleteSelection();
                e.Handled = true;
                break;
        }
    }

    private void LevelView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // Stop listening to the previous view-model.
        if (_lvm != null)
            _lvm.PropertyChanged -= Lvm_PropertyChanged;
        ForgetCursor();

        if (DataContext is not LevelViewModel lvm)
        {
            // Cleared level view
            _lvm = null;
            SyncGizmosToSelection();   // detaches any gizmos
            return;
        }

        _lvm = lvm;
        _lvm.PropertyChanged += Lvm_PropertyChanged;
        SyncGizmosToSelection();       // reflect any pre-existing selection
    }

    /// <summary>
    /// Keeps the gizmos in step with the view-model's selection. Any code that
    /// sets <see cref="LevelViewModel.SelectedObject"/> or
    /// <see cref="LevelViewModel.SelectedElement"/> — the viewport hit-test, the
    /// tree, paste/duplicate — drives the gizmos through here.
    /// </summary>
    private void Lvm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressSelectionSync) return;
        if (e.PropertyName is nameof(LevelViewModel.SelectedObject) or nameof(LevelViewModel.SelectedElement)
            or nameof(LevelViewModel.IsEditable))
        {
            SyncGizmosToSelection();
        }
        else if (e.PropertyName == nameof(LevelViewModel.WorldData))
        {
            ForgetCursor();   // another level
        }
        else if (e.PropertyName == nameof(LevelViewModel.Scene))
        {
            // After any edit: a move takes the ring along, and a turn the arrows' idea of which way the element faces.
            AttachGizmos();
        }
    }

    /// <summary>
    /// Attaches the move + rotate gizmos for whichever of object / element is
    /// currently selected (or detaches all when nothing is). Exactly one of the
    /// two selections is expected to be non-null; object wins if both are set.
    /// Read-only previews get no gizmos.
    /// </summary>
    private void SyncGizmosToSelection()
    {
        AttachGizmos();

        // Open the Properties panel when something is selected (any source).
        if (_lvm?.HasSelection == true && PropertiesToggle.IsChecked != true)
            PropertiesToggle.IsChecked = true;
    }

    /// <summary>Puts the gizmos where the selection stands now, or takes them away.</summary>
    internal void AttachGizmos()
    {
        var obj = _lvm?.SelectedObject;
        var ele = _lvm?.SelectedElement;
        var editable = _lvm?.IsEditable == true;

        // Nothing far outside the level goes into the view, a gizmo either.
        if (obj?.OutOfView == true) obj = null;
        if (ele != null && _lvm?.OutOfViewElements.Contains(ele.WorldElement) == true) ele = null;

        var water = _lvm != null && editable && obj == null && ele?.WorldElement.IsWater == true;
        if (water) _waterGizmo?.Attach(_lvm!.SelectedWater, _lvm);
        else _waterGizmo?.Detach();

        if (_lvm != null && editable && obj != null)
        {
            _elementGizmo?.Detach();
            _elementRotateGizmo?.Detach();
            _gizmo?.Attach(obj, _lvm);
            _objectRotateGizmo?.Attach(obj, _lvm);
        }
        else if (_lvm != null && editable && ele != null && !water)
        {
            _gizmo?.Detach();
            _objectRotateGizmo?.Detach();
            _elementGizmo?.Attach(ele.WorldElement, _lvm);
            _elementRotateGizmo?.Attach(ele.WorldElement, _lvm);
        }
        else
        {
            _gizmo?.Detach();
            _objectRotateGizmo?.Detach();
            _elementGizmo?.Detach();
            _elementRotateGizmo?.Detach();
        }

        ShowSelectedCoordinates();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Picking with the mouse
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>A thing of the level found under the mouse: an object or an element, and the point of it hit.</summary>
    private readonly record struct Picked(VisualObjectData? Object, WorldElement? Element, Point3D Position, double Distance);

    /// <summary>
    /// The nearest object or element at <paramref name="at"/> (a point of the 3D control), or null. The gizmos and the
    /// sky are looked through: zoomed in, a gizmo can cover the whole view. So are the triggers' boxes, unless there is
    /// nothing behind them. Over water it is the surface.
    /// </summary>
    private Picked? Pick(Point at)
    {
        var seen = Seen(at);
        foreach (var picked in seen)
            if (picked.Object is not { SeeThrough: true }) return picked;
        return seen.Count > 0 ? seen[0] : null;
    }

    /// <summary>What is seen at a point, the nearest first: triggers' boxes and water, and the first thing that can't be seen through.</summary>
    private List<Picked> Seen(Point at)
    {
        var seen = new List<Picked>();
        if (_lvm == null) return seen;
        foreach (var hit in viewport.Viewport.FindHits(at))   // the nearest first
        {
            if (hit.Visual is not ModelVisual3D visual) continue;
            if (_lvm.ObjectManager.HitTest(visual) is { } obj)
            {
                if (seen.Exists(p => p.Object == obj)) continue;   // the far side of a box
                seen.Add(new Picked(obj, null, hit.Position, hit.Distance));
                if (!obj.SeeThrough) break;
            }
            else if (_lvm.GetElementForVisual(visual) is { } element)
            {
                if (seen.Exists(p => p.Element == element)) continue;   // the frame round selected water
                seen.Add(new Picked(null, element, hit.Position, hit.Distance));
                if (!element.IsWater) break;
            }
        }

        return seen;
    }

    private bool _selecting;   // Ctrl+click under way
    private (Point At, Point3D From, Vector3D Look)? _lastSelect;   // the last Ctrl+click's place, and the camera's then

    /// <summary>
    /// Ctrl+click selects, whatever is in front: it is taken before the gizmos see it, or one that fills the view when
    /// zoomed in would swallow every click.
    /// </summary>
    private void Viewport_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _selecting = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        if (!_selecting)
        {
            PressGizmoBehindTrigger(e);
            return;
        }

        viewport.CameraController?.Focus();   // so the keys go to the view, as after any other click
        e.Handled = true;
    }

    /// <summary>
    /// A gizmo in a trigger's box (the trigger's own is always in it) or under water is seen through it, but the mouse finds the
    /// box or the water first. The press is handed on to the gizmo, which then follows the mouse as if it had been pressed itself.
    /// </summary>
    private void PressGizmoBehindTrigger(MouseButtonEventArgs e)
    {
        if (_lvm == null) return;
        var behind = false;
        foreach (var hit in viewport.Viewport.FindHits(e.GetPosition(viewport.Viewport)))   // the nearest first
        {
            if (hit.Visual is UIElement3D part)
            {
                if (!behind) return;   // it gets the press itself
                part.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, e.ChangedButton) { RoutedEvent = Mouse.MouseDownEvent });
                e.Handled = true;
                return;
            }

            if (hit.Visual is not ModelVisual3D visual) continue;
            if (_lvm.ObjectManager.HitTest(visual) is { SeeThrough: true } || _lvm.GetElementForVisual(visual) is { IsWater: true }) behind = true;
            else return;
        }
    }

    private void Viewport_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_selecting) return;
        _selecting = false;
        e.Handled = true;
        if (_lvm?.WorldNode is not { } worldNode)
        {
            ElementSelected(null);
            return;
        }

        var at = e.GetPosition(viewport.Viewport);
        var seen = Seen(at);
        var next = PickOrder.Next(
            seen.Select(p => (p.Object is { SeeThrough: true } || p.Element is { IsWater: true }, p.Object != null)).ToList(),
            seen.FindIndex(p => p.Object != null ? p.Object == _lvm.SelectedObject : p.Element == _lvm.SelectedElement?.WorldElement),
            IsSamePlace(at));
        if (next < 0) ElementSelected(null);
        else if (seen[next].Object is { } obj) ObjectSelected(obj);
        else ElementSelected(NodeOf(worldNode, seen[next].Element));
    }

    /// <summary>Whether this Ctrl+click is where the last one was, with the camera as it was then; it is remembered for the next.</summary>
    private bool IsSamePlace(Point at)
    {
        if (viewport.Camera is not ProjectionCamera camera) return false;
        var same = _lastSelect is { } last && (at - last.At).Length <= 4 && last.From == camera.Position && last.Look == camera.LookDirection;
        _lastSelect = (at, camera.Position, camera.LookDirection);
        return same;
    }

    /// <summary>An element's node in the Explorer, which is what gets selected.</summary>
    private static WorldElementTreeViewModel? NodeOf(WorldFileTreeViewModel worldNode, WorldElement? element)
    {
        if (element == null) return null;
        if (worldNode.HasDummyChild) worldNode.ForceLoadChildren();
        return worldNode.Children
            .OfType<WorldElementTreeViewModel>()
            .FirstOrDefault(n => ReferenceEquals(n.WorldElement, element));
    }

    /// <summary>
    /// Selects what isn't shown, as it stands far outside the level, so it can be given a place or deleted: the first such
    /// object or element, or the one after the selected one.
    /// </summary>
    private void SelectOutOfView_Click(object sender, RoutedEventArgs e)
    {
        if (_lvm == null) return;
        var objects = _lvm.ObjectManager.OutOfView.ToList();
        var elements = _lvm.OutOfViewElements;
        var count = objects.Count + elements.Count;
        if (count == 0) return;

        var selected = _lvm.SelectedObject is { } obj ? objects.IndexOf(obj) : -1;
        if (selected < 0 && _lvm.SelectedElement is { } ele && elements.ToList().IndexOf(ele.WorldElement) is >= 0 and var index)
            selected = objects.Count + index;
        var next = (selected + 1) % count;
        if (next < objects.Count) ObjectSelected(objects[next]);
        else if (_lvm.WorldNode is { } worldNode) ElementSelected(NodeOf(worldNode, elements[next - objects.Count]));
        viewport.CameraController?.Focus();   // so Delete deletes it
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Coordinates
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The game's units are 4 to one of the scene's (ObjectManager puts an object at Floats / 4).</summary>
    private const double GameUnits = 4;

    private Point? _cursorAt;          // where the mouse last was over the view
    private Point3D? _cursorWorld;     // the point there, in scene units; null when not worked out or off the ground
    private bool _cursorOnLevel;       // that point is on the level, not on the plane z = 0 beside it
    private bool _cursorStale;         // _cursorWorld is behind _cursorAt
    private bool _cursorPosted;        // UpdateCursor is waiting to run

    private void Viewport_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed)
        {
            // Turning, panning or dragging a gizmo: only the selection's place can change.
            if (_lvm?.HasSelection == true) ShowSelectedCoordinates();
            _cursorAt = e.GetPosition(viewport.Viewport);
            _cursorStale = true;
            return;
        }

        MoveCursor(e, now: false);
    }

    /// <summary>
    /// Notes where the mouse is. The point of the level there is worked out once the input waiting has been dealt with
    /// (in a big level that takes a moment, and only the last place matters), or straight away.
    /// </summary>
    private void MoveCursor(MouseEventArgs e, bool now)
    {
        _cursorAt = e.GetPosition(viewport.Viewport);
        FindCursor(now);
    }

    private void FindCursor(bool now)
    {
        _cursorStale = true;
        if (now)
        {
            UpdateCursor();
        }
        else if (!_cursorPosted)
        {
            _cursorPosted = true;
            Dispatcher.BeginInvoke(() =>
            {
                _cursorPosted = false;
                UpdateCursor();
            }, DispatcherPriority.Background);
        }
    }

    private void UpdateCursor()
    {
        if (!_cursorStale) return;
        _cursorStale = false;
        if (_cursorAt is not { } at || _lvm?.Scene == null) return;

        var picked = Pick(at);
        _cursorOnLevel = picked != null;
        _cursorWorld = picked?.Position ?? viewport.Viewport.UnProject(at, new Point3D(0, 0, 0), new Vector3D(0, 0, 1));
        ShowCursorCoordinates();
    }

    /// <summary>
    /// Where the mouse last was over the level (scene units): what is pasted or added goes there. Beside the level it is
    /// the point on the plane z = 0; null when it hasn't been over the view.
    /// </summary>
    private Point3D? CursorWorld()
    {
        UpdateCursor();
        return _cursorWorld;
    }

    private void ForgetCursor()
    {
        _cursorAt = null;
        _cursorWorld = null;
        _cursorOnLevel = _cursorStale = false;
        ShowCursorCoordinates();
        ShowSelectedCoordinates();
    }

    private static string Coordinate(double scene) => !LevelObjects.IsPlace(scene * GameUnits, 0, 0)
        ? (scene * GameUnits).ToString("0.##E+0", CultureInfo.InvariantCulture)   // far outside the level: 22 digits, or no number
        : (Math.Round(scene * GameUnits, 1) + 0.0).ToString("0.0", CultureInfo.InvariantCulture);   // + 0.0: no "-0.0"

    private void ShowCursorCoordinates()
    {
        var at = _cursorOnLevel ? _cursorWorld : null;
        CursorX.Text = at is { } x ? Coordinate(x.X) : "–";
        CursorY.Text = at is { } y ? Coordinate(y.Y) : "–";
        CursorZ.Text = at is { } z ? Coordinate(z.Z) : "–";
    }

    /// <summary>Where the selection stands (the second row; hidden when nothing is selected).</summary>
    private void ShowSelectedCoordinates()
    {
        Point3D? at = null;
        if (_lvm?.SelectedObject?.ObjectData is { } data)
        {
            at = _gizmo?.DragPosition is { } dragged
                ? (Point3D)dragged
                : new Point3D(data.Floats[0] / GameUnits, data.Floats[1] / GameUnits, data.Floats[2] / GameUnits);
            SelectedKind.Text = "Object";
        }
        else if (_lvm?.SelectedWater is { Count: > 0 } water)
        {
            var box = BgdaWater.Box(water);
            at = new Point3D(box.X + box.SizeX / 2, box.Y + box.SizeY / 2, box.Z);
            SelectedKind.Text = "Water";
        }
        else if (_lvm?.SelectedElement?.WorldElement is { } element &&
                 _lvm.GetElementVisual(element) is { Content: { } content } visual)
        {
            // Many pieces have their place in the mesh itself, all with the same Position: the box they fill says where they are.
            var box = visual.Transform.TransformBounds(content.Bounds);
            if (!box.IsEmpty) at = new Point3D(box.X + box.SizeX / 2, box.Y + box.SizeY / 2, box.Z);
            SelectedKind.Text = "Element";
        }

        if (at is { } p)
        {
            SelectedX.Text = Coordinate(p.X);
            SelectedY.Text = Coordinate(p.Y);
            SelectedZ.Text = Coordinate(p.Z);
        }

        var shown = at != null ? Visibility.Visible : Visibility.Collapsed;
        foreach (var part in new[] { SelectedKind, SelectedAxisX, SelectedX, SelectedAxisY, SelectedY, SelectedAxisZ, SelectedZ })
            part.Visibility = shown;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Zoom
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The closest the point the camera looks at comes to it, in scene units: about a hero's height.</summary>
    private const double NearestTarget = 4;

    private void Viewport_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        ZoomBy(e.Delta / 120.0);
        e.Handled = true;
    }

    /// <summary>
    /// Moves the camera along its view, by a share of the distance to what is in the middle of it (<see cref="ZoomMath"/>):
    /// there is no point it can't be moved past.
    /// </summary>
    private void ZoomBy(double notches)
    {
        if (viewport.Camera is not PerspectiveCamera camera || camera.IsFrozen) return;
        var look = camera.LookDirection;
        var distance = look.Length;
        if (notches == 0 || distance <= 0 || double.IsNaN(distance)) return;
        look.Normalize();

        var view = viewport.Viewport;
        double? depth = notches > 0 ? Pick(new Point(view.ActualWidth / 2, view.ActualHeight / 2))?.Distance : null;
        var level = _lvm?.WorldBounds ?? Rect3D.Empty;
        var farthest = level.IsEmpty ? double.PositiveInfinity : Math.Max(1000, 5 * ((Vector3D)level.Size).Length);
        var (move, ahead) = ZoomMath.Zoom(distance, depth, notches, NearestTarget, farthest);
        camera.Position += look * move;
        camera.LookDirection = look * ahead;
        if (_cursorAt != null) FindCursor(now: false);   // another point is under the mouse now
    }

    private void ElementSelected(WorldElementTreeViewModel? ele)
    {
        if (_lvm == null) return;

        _suppressSelectionSync = true;
        _lvm.SelectedObject = null;
        _lvm.SelectedElement = ele;
        _suppressSelectionSync = false;

        SyncGizmosToSelection();
    }

    private void ObjectSelected(VisualObjectData? obj)
    {
        if (_lvm == null) return;

        _suppressSelectionSync = true;
        _lvm.SelectedElement = null;
        _lvm.SelectedObject = obj;
        _suppressSelectionSync = false;

        SyncGizmosToSelection();
    }

    private void Frame_Click(object sender, RoutedEventArgs e)
    {
        (Window.GetWindow(this) as MainWindow)?.ResetCamera(ContentView.Level, animate: true);
    }

    private void HideProperties_Click(object sender, RoutedEventArgs e)
    {
        PropertiesToggle.IsChecked = false;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Selection actions (also used by the Edit menu)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Copies the selected object to the system clipboard as JSON, or remembers the selected element for this level.
    /// </summary>
    public void CopySelection()
    {
        if (_lvm?.SelectedObject?.ObjectData is { } data)
        {
            ObjectClipboard.Copy(data);
            Notifications?.Info($"Copied '{data.Name}'");
            return;
        }

        if (_lvm?.SelectedElement is { } element && _lvm.CopySelectedElement())
        {
            var water = _lvm.SelectedWater.Count;
            var what = water > 1 ? $"a pool of {LevelSummary.WaterCount(water)}" : element.Label;
            try
            {
                // In place of an object copied before, so Ctrl+V pastes what was copied last.
                Clipboard.SetText($"{what} of {_lvm.WorldNode?.Label}");
            }
            catch (Exception)
            {
                // Another program has the clipboard: the menu's Paste Element still works.
            }

            Notifications?.Info($"Copied {what}", "Paste puts a copy of it at the mouse, in this level.");
            return;
        }

        Notifications?.Info("Nothing to copy", "Ctrl+click an object or element in the Level view first.");
    }

    /// <summary>What Ctrl+V pastes: the object on the clipboard, else the element copied in this level.</summary>
    private bool PastesElement => _lvm?.CanPasteElement == true && !ObjectClipboard.HasObject();

    /// <summary>Pastes what was copied last: an object or an element.</summary>
    public void Paste()
    {
        if (PastesElement) PasteElement();
        else PasteObject();
    }

    /// <summary>Pastes the copied element where the mouse is over the level, and selects it.</summary>
    private void PasteElement() => _lvm?.PasteElement(CursorWorld(), _cursorOnLevel);

    /// <summary>
    /// The copy and paste items' texts and whether they can be used now, for the selection: an element's when one is
    /// selected (water is called so, or a pool), an object's when one is, otherwise for what would be pasted.
    /// </summary>
    public (string Copy, bool CanCopy, string Paste, bool CanPaste, string Kind) EditItems()
    {
        var editable = _lvm?.IsEditable == true;
        if (_lvm?.SelectedObject != null)
            return ("Copy Object", true, "Paste Object", editable && ObjectClipboard.HasObject(), "Object");
        var pasteElement = "Paste " + (_lvm?.CopiedKind ?? "Element");
        if (_lvm?.SelectedElement != null)
            return ("Copy " + _lvm.SelectedKind, editable, pasteElement, _lvm.CanPasteElement, _lvm.SelectedKind);
        return ("Copy", false, PastesElement ? pasteElement : "Paste Object",
            PastesElement || (editable && ObjectClipboard.HasObject()), "Selection");
    }

    /// <summary>The menus' Paste: an element while one is selected, an object while one is, else what was copied last.</summary>
    public void PasteForSelection()
    {
        if (_lvm?.SelectedObject != null) PasteObject();
        else if (_lvm?.SelectedElement != null) PasteElement();
        else Paste();
    }

    /// <summary>
    /// Pastes the clipboard object into the level.  Position priority:
    ///   1. The 3D cursor position (where the mouse is over level geometry),
    ///   2. otherwise the source position nudged by a couple of units so the
    ///      copy is visibly distinct from the original.
    /// Remember: ObjectData.Floats are 4× the displayed world offset
    /// (ObjectManager computes Offset = Floats / 4).
    /// </summary>
    private void PasteObject()
    {
        if (_lvm == null || !_lvm.IsEditable) return;

        if (!ObjectClipboard.HasObject())
        {
            Notifications?.Info("Nothing to paste",
                "Select an object or element (Ctrl+click) and press Ctrl+C first. An element can only be pasted in the level it is from.");
            return;
        }

        var pasted = ObjectClipboard.TryPaste();
        if (pasted == null)
        {
            Notifications?.Warning("Couldn't paste", "The clipboard content could not be read as an object.");
            return;
        }

        var cursor = CursorWorld();
        if (cursor.HasValue)
        {
            pasted.Floats[0] = (float)(cursor.Value.X * 4.0);
            pasted.Floats[1] = (float)(cursor.Value.Y * 4.0);
            pasted.Floats[2] = (float)(cursor.Value.Z * 4.0);
        }
        else
        {
            pasted.Floats[0] += 8.0f;
            pasted.Floats[1] += 8.0f;
        }

        var vod = _lvm.AddObjectToLevel(pasted);
        if (vod != null)
        {
            ObjectSelected(vod);
        }
        else
        {
            // Parse produced no visual (e.g. a black light) — the object IS in
            // the level data and will be saved, it just has nothing to render.
            Notifications?.Info($"'{pasted.Name}' added",
                "It has no visual (some object types, such as black lights, render nothing).");
        }

        PutPatchIn(pasted, _lvm.MainViewModel.World?.DataPath, Notifications);
    }

    private void AddObject_Click(object sender, RoutedEventArgs e) => AddObject();

    private CollisionWindow? _collisionWindow;

    private void CollisionMap_Click(object sender, RoutedEventArgs e) => OpenCollisionMap();

    /// <summary>
    /// Opens the collision map of the level shown here (Dark Alliance), or brings it to the front: where the heroes
    /// can walk, the pits they can't get out of, and the collision heights and block flags to change.
    /// </summary>
    public void OpenCollisionMap()
    {
        if (_lvm == null) return;
        if (_lvm.MainViewModel.EngineVersion != EngineVersion.DarkAlliance)
        {
            Notifications?.Info("Not for this game yet", "The collision map reads the collision of Baldur's Gate: Dark Alliance levels.");
            return;
        }

        if (_collisionWindow != null)
        {
            if (_collisionWindow.WindowState == WindowState.Minimized) _collisionWindow.WindowState = WindowState.Normal;
            _collisionWindow.Activate();
            return;
        }

        _collisionWindow = new CollisionWindow(_lvm, ShowWorldPoint) { Owner = Window.GetWindow(this) };
        _collisionWindow.Closed += (_, _) => _collisionWindow = null;
        _collisionWindow.Show();
    }

    /// <summary>Points the camera at a world position (the scene is in units of 4 of the game's).</summary>
    private void ShowWorldPoint(double x, double y, double z)
    {
        const double half = 24;
        var centre = new Point3D(x / 4, y / 4, z / 4);
        viewport.ZoomExtents(new Rect3D(centre.X - half, centre.Y - half, centre.Z - 4, half * 2, half * 2, 16), 400);
    }

    /// <summary>
    /// Adds a new object (one of the game's classes, or a model from an
    /// archive) to the level and selects it. <paramref name="archive"/> starts
    /// the dialog on what that archive holds.
    /// </summary>
    public void AddObject(string? archive = null)
    {
        if (_lvm?.WorldNode == null || !_lvm.IsEditable)
        {
            Notifications?.Info("Open a level first", "Select a level (.world) in the explorer, then add objects to it.");
            return;
        }

        if (_lvm.MainViewModel.EngineVersion != EngineVersion.DarkAlliance)
        {
            Notifications?.Info("Not for this game yet", "Adding objects knows the object classes of Baldur's Gate: Dark Alliance.");
            return;
        }

        var (position, facing, hint) = NewObjectPlacement();
        var dialog = new AddObjectWindow(_lvm.MainViewModel.World?.WorldGob, position, facing, hint, archive,
            _lvm.MainViewModel.World?.DataPath, _lvm.GameVersion, _lvm.ReadLevelText)
        {
            Owner = Window.GetWindow(this)
        };
        if (dialog.ShowDialog() != true || dialog.Result is not { } added) return;

        var vod = _lvm.AddObjectToLevel(added);
        if (vod != null)
        {
            ObjectSelected(vod);
        }

        Notifications?.Success($"{added.Name} added to {_lvm.WorldNode.Label}",
            "Save the GOB (Ctrl+S) to write it into the level.");
        PutPatchIn(added, _lvm.MainViewModel.World?.DataPath, Notifications);
    }

    /// <summary>
    /// When <paramref name="obj"/> is a Cat or a spittingFish, puts the patch it needs into the executable the level view checks
    /// against (LevelPatch: the one last opened or saved in Executable Tuning, or SLES_506.72 next to the game's data): Friendly
    /// Cats, so cats don't stop the heroes talking and color= picks a cat's coat, or Spitting Fish, without which the game makes
    /// nothing of a fish. Says what it did, and nothing when the executable has it already. Called when such an object is added,
    /// pasted or duplicated, and when its changes are applied.
    /// </summary>
    internal static void PutPatchIn(ObjectData? obj, string? dataPath, NotificationService? notifications)
    {
        var patch = obj?.Name?.Trim() switch
        {
            LevelObjects.CatClass => LevelCatCheck.Patch,
            LevelObjects.FishClass => LevelFishCheck.Patch,
            _ => null
        };
        if (patch == null) return;
        var result = patch.PutIn(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""),
            new[] { dataPath, App.Settings.Get("Files.DataPath", "") });
        switch (result.Outcome)
        {
            case LevelPatchOutcome.PutIn:
                notifications?.Success(result.Title, result.Message);
                break;
            case LevelPatchOutcome.NotPutIn:
                notifications?.Warning(result.Title, result.Message);
                break;
        }
    }

    /// <summary>Where a new object starts: under the mouse, next to the selection, or by the players' start.</summary>
    private ((float X, float Y, float Z) Position, double Facing, string Hint) NewObjectPlacement()
    {
        var objects = _lvm?.ObjectManager.Objects ?? Array.Empty<ObjectData>();
        var cursor = CursorWorld();
        if (cursor.HasValue)
        {
            // From above, the mouse is often over a roof: stand it as high as the nearest character instead.
            var (x, y) = ((float)(cursor.Value.X * 4.0), (float)(cursor.Value.Y * 4.0));
            var nearest = objects
                .Where(o => BgdaObjectClasses.Find(o.Name)?.Kind is BgdaObjectKind.Npc or BgdaObjectKind.Monster
                    or BgdaObjectKind.Ambient or BgdaObjectKind.PlayerStart)
                .OrderBy(o => (o.Floats[0] - x) * (o.Floats[0] - x) + (o.Floats[1] - y) * (o.Floats[1] - y))
                .FirstOrDefault();
            return nearest != null
                ? ((x, y, nearest.Floats[2]), 0,
                    $"It starts where the mouse last was over the level, as high as the nearest {nearest.Name}.")
                : ((x, y, (float)(cursor.Value.Z * 4.0)), 0, "It starts where the mouse last was over the level.");
        }

        if (_lvm?.SelectedObject?.ObjectData is { } selected)
        {
            return ((selected.Floats[0] + 8, selected.Floats[1] + 8, selected.Floats[2]),
                LevelObjects.FacingOf(selected.I6), $"It starts next to the selected {selected.Name}.");
        }

        var start = objects.FirstOrDefault(o => o.Name == "Player1" && o.GetProperty("default") == "1") ??
                    objects.FirstOrDefault(o => o.Name == "Player1");
        if (start != null)
        {
            return ((start.Floats[0] + 8, start.Floats[1] + 8, start.Floats[2]),
                LevelObjects.FacingOf(start.I6), "It starts next to where the players start.");
        }

        return ((0, 0, 0), 0, "It starts at the middle of the level.");
    }

    /// <summary>
    /// Duplicates the selected object (small offset, clipboard untouched) or
    /// the selected element, and selects the copy.
    /// </summary>
    public void DuplicateSelection()
    {
        if (_lvm == null || !_lvm.IsEditable) return;

        var selected = _lvm.SelectedObject;
        if (selected?.ObjectData != null)
        {
            var clone = ObjectClipboard.Clone(selected.ObjectData);
            clone.Floats[0] += 8.0f;   // 2 world units × 4
            clone.Floats[1] += 8.0f;

            var vod = _lvm.AddObjectToLevel(clone);
            if (vod != null)
            {
                ObjectSelected(vod);
            }

            PutPatchIn(clone, _lvm.MainViewModel.World?.DataPath, Notifications);
            return;
        }

        if (_lvm.SelectedElement != null)
        {
            _lvm.DuplicateSelectedElement();
            return;
        }

        Notifications?.Info("Nothing selected", "Ctrl+click an object or element to select it.");
    }

    /// <summary>Deletes the selected object or element.</summary>
    public void DeleteSelection()
    {
        if (_lvm == null || !_lvm.IsEditable) return;

        var selected = _lvm.SelectedObject;
        if (selected != null)
        {
            _lvm.DeleteObjectFromLevel(selected);
            ObjectSelected(null);   // collapse selection in the properties panel
            return;
        }

        if (_lvm.SelectedElement != null)
        {
            _lvm.DeleteSelectedElement();
        }
    }

    /// <summary>
    /// Builds the viewport right-click menu. Item visibility/enablement is
    /// refreshed each time the menu opens: it says Object while an object is
    /// selected and Element while an element is.
    /// </summary>
    private ContextMenu BuildViewportContextMenu()
    {
        MenuItem Item(string header, string gesture, string iconKey, Action action)
        {
            var item = new MenuItem
            {
                Header = header,
                InputGestureText = gesture,
                Icon = new GeometryIcon { Data = TryFindResource(iconKey) as Geometry }
            };
            item.Click += (_, _) => action();
            return item;
        }

        var addItem = Item("Add Object…", "", "Icon.Add", () => AddObject());
        var copyItem = Item("Copy", "Ctrl+C", "Icon.Copy", CopySelection);
        var pasteItem = Item("Paste", "Ctrl+V", "Icon.Paste", PasteForSelection);
        var duplicateItem = Item("Duplicate", "Ctrl+D", "Icon.Duplicate", DuplicateSelection);
        var deleteItem = Item("Delete", "Del", "Icon.Delete", DeleteSelection);
        var frameItem = Item("Frame Level", "Ctrl+Home", "Icon.Frame",
            () => (Window.GetWindow(this) as MainWindow)?.ResetCamera(ContentView.Level, animate: true));

        var menu = new ContextMenu();
        menu.Items.Add(addItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(copyItem);
        menu.Items.Add(pasteItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(duplicateItem);
        menu.Items.Add(deleteItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(frameItem);

        menu.Opened += (_, _) =>
        {
            var editable = _lvm?.IsEditable == true;
            var hasSelection = _lvm?.HasSelection == true;
            var items = EditItems();

            addItem.IsEnabled = editable && _lvm?.MainViewModel.EngineVersion == EngineVersion.DarkAlliance;
            copyItem.Header = items.Copy;
            copyItem.IsEnabled = items.CanCopy;
            pasteItem.Header = items.Paste;
            pasteItem.IsEnabled = items.CanPaste;
            // Ctrl+V pastes what was copied last, which needn't be the kind selected.
            pasteItem.InputGestureText = items.Paste != "Paste Object" == PastesElement ? "Ctrl+V" : "";
            duplicateItem.IsEnabled = editable && hasSelection;
            deleteItem.IsEnabled = editable && hasSelection;
            duplicateItem.Header = "Duplicate " + items.Kind;
            deleteItem.Header = "Delete " + items.Kind;
        };

        return menu;
    }
}
