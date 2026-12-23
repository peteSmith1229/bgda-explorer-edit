using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>
/// The collision map of the level open in the Level view (<see cref="CollisionMapModel"/>): a picture of the
/// collision from above to zoom, pan and pick cells on. It follows the Level view: another level, an edit or an undo
/// there draws it again.
/// </summary>
public partial class CollisionWindow : Window
{
    private const double MinScale = 0.05, MaxScale = 64;

    private readonly LevelViewModel _level;
    private readonly Action<double, double, double>? _show3D;
    private readonly CollisionMapModel _model;
    private readonly List<(CollisionMarker Marker, FrameworkElement Shape)> _markerShapes = new();
    private WriteableBitmap? _bitmap;
    private double _scale = 1, _offsetX, _offsetY;
    private bool _framed, _refreshPending;
    private Point? _dragStart;
    private bool _panning, _panMoved;
    private Point _panFrom, _panDown;

    /// <param name="show3D">Points the Level view's camera at a world position (x, y, z).</param>
    public CollisionWindow(LevelViewModel level, Action<double, double, double>? show3D)
    {
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        _level = level;
        _show3D = show3D;
        _model = new CollisionMapModel(level);
        DataContext = _model;
        _model.PropertyChanged += Model_PropertyChanged;
        _level.PropertyChanged += Level_PropertyChanged;
        Closed += (_, _) =>
        {
            _model.PropertyChanged -= Model_PropertyChanged;
            _level.PropertyChanged -= Level_PropertyChanged;
        };
        Loaded += (_, _) =>
        {
            UpdatePicture();
            MakeMarkers();
            mapHost.Focus();
        };
    }

    /// <summary>Draws the map again once the Level view has settled (several changes make one refresh).</summary>
    public void RefreshLater()
    {
        if (_refreshPending) return;
        _refreshPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            _refreshPending = false;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                _model.Refresh();
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }, DispatcherPriority.Background);
    }

    private void Level_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LevelViewModel.Scene) or nameof(LevelViewModel.WorldData) or nameof(LevelViewModel.WorldNode))
            RefreshLater();
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CollisionMapModel.PictureVersion):
                UpdatePicture();
                break;
            case nameof(CollisionMapModel.Markers):
                MakeMarkers();
                break;
        }
    }

    // ── The picture ──────────────────────────────────────────────────────────────────────────────

    private void UpdatePicture()
    {
        int w = _model.PictureWidth, h = _model.PictureHeight;
        if (w == 0 || h == 0 || _model.Pixels.Length != w * h * 4)
        {
            _bitmap = null;
            mapImage.Source = null;
            return;
        }

        if (_bitmap == null || _bitmap.PixelWidth != w || _bitmap.PixelHeight != h)
        {
            _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
            mapImage.Source = _bitmap;
            mapImage.Width = w;
            mapImage.Height = h;
            _framed = false;
        }

        _bitmap.WritePixels(new Int32Rect(0, 0, w, h), _model.Pixels, w * 4, 0);
        if (!_framed) Frame();
    }

    private void Frame()
    {
        int w = _model.PictureWidth, h = _model.PictureHeight;
        if (w == 0 || h == 0 || mapHost.ActualWidth <= 0 || mapHost.ActualHeight <= 0) return;
        ZoomTo(0, 0, w, h);
        _framed = true;
    }

    /// <summary>Fits a rectangle of picture pixels in the view.</summary>
    private void ZoomTo(double x0, double y0, double x1, double y1)
    {
        double w = Math.Max(1, x1 - x0), h = Math.Max(1, y1 - y0);
        _scale = Math.Clamp(Math.Min(mapHost.ActualWidth / w, mapHost.ActualHeight / h) * 0.92, MinScale, MaxScale);
        _offsetX = mapHost.ActualWidth / 2 - (x0 + w / 2) * _scale;
        _offsetY = mapHost.ActualHeight / 2 - (y0 + h / 2) * _scale;
        ApplyTransform();
    }

    private void ApplyTransform()
    {
        mapCanvas.RenderTransform = new MatrixTransform(_scale, 0, 0, _scale, _offsetX, _offsetY);
        PlaceMarkers();
    }

    private void MakeMarkers()
    {
        markerCanvas.Children.Clear();
        _markerShapes.Clear();
        foreach (var m in _model.Markers)
        {
            var (size, fill) = m.Kind switch
            {
                CollisionMarkerKind.Start => (11.0, Color.FromRgb(0xFA, 0xCC, 0x15)),
                CollisionMarkerKind.Exit => (10.0, Color.FromRgb(0xF9, 0x73, 0x16)),
                _ => (6.0, Color.FromRgb(0xD4, 0xD4, 0xD8)),
            };
            Shape shape = m.Kind == CollisionMarkerKind.Exit ? new Rectangle() : new Ellipse();
            shape.Width = size;
            shape.Height = size;
            shape.Fill = new SolidColorBrush(fill);
            shape.Stroke = new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x14));
            shape.StrokeThickness = 1.5;
            shape.ToolTip = m.Label;
            markerCanvas.Children.Add(shape);
            _markerShapes.Add((m, shape));
        }

        PlaceMarkers();
    }

    private void PlaceMarkers()
    {
        foreach (var (m, shape) in _markerShapes)
        {
            Canvas.SetLeft(shape, m.X * _scale + _offsetX - shape.Width / 2);
            Canvas.SetTop(shape, m.Y * _scale + _offsetY - shape.Height / 2);
        }
    }

    /// <summary>The picture pixel under a point of the map view.</summary>
    private (int X, int Y) PixelAt(Point p) =>
        ((int)Math.Floor((p.X - _offsetX) / _scale), (int)Math.Floor((p.Y - _offsetY) / _scale));

    // ── Mouse ────────────────────────────────────────────────────────────────────────────────────

    private void Map_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_framed) Frame();
        else ApplyTransform();
    }

    private void Map_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        Zoom(e.GetPosition(mapHost), Math.Pow(1.25, e.Delta / 120.0));
        e.Handled = true;
    }

    private void Zoom(Point at, double factor)
    {
        var scale = Math.Clamp(_scale * factor, MinScale, MaxScale);
        _offsetX = at.X - (at.X - _offsetX) * scale / _scale;
        _offsetY = at.Y - (at.Y - _offsetY) * scale / _scale;
        _scale = scale;
        ApplyTransform();
    }

    private void Map_MouseDown(object sender, MouseButtonEventArgs e)
    {
        mapHost.Focus();
        var p = e.GetPosition(mapHost);
        if (e.ChangedButton == MouseButton.Left)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            {
                var (px, py) = PixelAt(p);
                _model.PickHeight(px, py);
                e.Handled = true;
                return;
            }

            _dragStart = p;
            mapHost.CaptureMouse();
            e.Handled = true;
        }
        else if (e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        {
            _panning = true;
            _panMoved = false;
            _panFrom = _panDown = p;
            mapHost.CaptureMouse();
            e.Handled = true;
        }
    }

    private void Map_MouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(mapHost);
        if (_panning)
        {
            _offsetX += p.X - _panFrom.X;
            _offsetY += p.Y - _panFrom.Y;
            _panFrom = p;
            if ((p - _panDown).Length > 3) _panMoved = true;
            ApplyTransform();
        }

        if (_dragStart is { } start)
        {
            dragBox.Visibility = Visibility.Visible;
            dragBox.Margin = new Thickness(Math.Min(start.X, p.X), Math.Min(start.Y, p.Y), 0, 0);
            dragBox.Width = Math.Abs(p.X - start.X);
            dragBox.Height = Math.Abs(p.Y - start.Y);
        }

        var (px, py) = PixelAt(p);
        _model.Hover(px, py);
    }

    private void Map_MouseUp(object sender, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(mapHost);
        if (e.ChangedButton == MouseButton.Left && _dragStart is { } start)
        {
            _dragStart = null;
            dragBox.Visibility = Visibility.Collapsed;
            mapHost.ReleaseMouseCapture();
            var (x0, y0) = PixelAt(start);
            var (x1, y1) = PixelAt(p);
            _model.SelectRectangle(x0, y0, x1, y1, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            e.Handled = true;
        }
        else if (e.ChangedButton is MouseButton.Right or MouseButton.Middle && _panning)
        {
            _panning = false;
            mapHost.ReleaseMouseCapture();
            if (e.ChangedButton == MouseButton.Right && !_panMoved) ShowMenu(p);
            e.Handled = true;
        }
    }

    private void Map_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!mapHost.IsMouseCaptured) _model.Hover(-1, -1);
    }

    private void ShowMenu(Point p)
    {
        var map = _model.Map;
        if (map == null) return;
        var (px, py) = PixelAt(p);
        if (px < 0 || py < 0 || px >= map.Width || py >= map.Height) return;
        int gx = px, gy = map.Height - 1 - py;
        var i = map.IndexOf(gx, gy);
        var (x, y) = map.CentreOf(gx, gy);
        var floor = map.Heights[i] > BgdaCollisionMap.Hole ? map.Heights[i] : 0;

        var menu = new ContextMenu { PlacementTarget = mapHost };
        void Add(string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        Add("Show this spot in the 3D view", () => _show3D?.Invoke(x, y, floor), _show3D != null);
        Add($"Take this height ({floor})", () => _model.PickHeight(px, py), map.Heights[i] > BgdaCollisionMap.Hole);
        var area = _model.Reach is { } reach && reach.State[i] == BgdaCollisionReach.Stuck
            ? _model.Areas.FirstOrDefault(a => reach.CellsOf(a.Area).Contains(i))
            : null;
        if (area != null) Add("Pick this place they can't get out of", () => _model.SelectArea(area));
        menu.Items.Add(new Separator());
        Add("Pick nothing", _model.ClearSelection, _model.HasSelection);
        Add("Show the whole level", Frame);
        menu.IsOpen = true;
    }

    // ── Buttons and keys ─────────────────────────────────────────────────────────────────────────

    private void ZoomIn_Click(object sender, RoutedEventArgs e) =>
        Zoom(new Point(mapHost.ActualWidth / 2, mapHost.ActualHeight / 2), 1.5);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) =>
        Zoom(new Point(mapHost.ActualWidth / 2, mapHost.ActualHeight / 2), 1 / 1.5);

    private void Frame_Click(object sender, RoutedEventArgs e) => Frame();

    private void ShowArea_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CollisionAreaItem item || _model.Map is not { } map) return;
        _model.SelectArea(item);
        var a = item.Area;
        double x0 = a.MinX, x1 = a.MaxX + 1, y0 = map.Height - 1 - a.MaxY, y1 = map.Height - a.MinY;
        var pad = Math.Max(x1 - x0, y1 - y0) * 1.5 + 20;
        ZoomTo(x0 - pad, y0 - pad, x1 + pad, y1 + pad);
    }

    private void ShowArea3D_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is CollisionAreaItem item) _show3D?.Invoke(item.X, item.Y, item.Area.Floor);
    }

    private void ShowIssue_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not LevelIssueItem { Issue: { X: { } x, Y: { } y } } || _model.Map is not { } map)
            return;
        double px = (x - map.OriginX) / BgdaWorldCollision.PatchUnits, py = map.Height - (y - map.OriginY) / BgdaWorldCollision.PatchUnits;
        const double around = 60;      // cells: 240 units either way
        ZoomTo(px - around, py - around, px + around, py + around);
        var (gx, gy) = map.CellAt(x, y);
        _model.SelectRectangle(gx - 1, map.Height - 2 - gy, gx + 1, map.Height - gy, false);
    }

    private void ShowIssue3D_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LevelIssueItem { Issue: { X: { } x, Y: { } y } issue })
            _show3D?.Invoke(x, y, issue.Z ?? 0);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var inText = Keyboard.FocusedElement is TextBox;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (ctrl && e.Key == Key.S)
        {
            // Saving is the main window's: the GOB with every edit in it.
            AppCommands.Save.Execute(null, Owner as IInputElement);
            e.Handled = true;
        }
        else if (!inText && ctrl && (e.Key == Key.Y || e.Key == Key.Z && shift))
        {
            _level.Redo();
            e.Handled = true;
        }
        else if (!inText && ctrl && e.Key == Key.Z)
        {
            _level.Undo();
            e.Handled = true;
        }
        else if (!inText && e.Key == Key.Escape && _model.HasSelection)
        {
            _model.ClearSelection();
            e.Handled = true;
        }
        else if (!inText && e.Key == Key.Home)
        {
            Frame();
            e.Handled = true;
        }
    }
}
