// The 3D view of Build Area: a level to look at, with pieces lit up, a group of pieces where it would be set down,
// spots marked and a box drawn on the floor. All places are in the game's units (4 to one of the scene's), as the
// Level view shows them. AreaScene is a level read for it.
using HelixToolkit.Wpf;
using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WorldExplorer.Win3D;

namespace WorldExplorer;

/// <summary>A level read from its two files: what it is made of, and its pieces ready to draw.</summary>
internal sealed class AreaScene
{
    /// <summary>The level as Build Area's steps see it: its piece numbers are the ones shown here.</summary>
    public BgdaArea Area { get; }

    public WorldData Data { get; }
    public ElementGeometryCache Geometry { get; }

    /// <summary>What its water is drawn with.</summary>
    public WaterVisuals Water { get; }
    public string Name => Area.Name;

    private AreaScene(BgdaArea area, WorldData data, ElementGeometryCache geometry, WaterVisuals water) =>
        (Area, Data, Geometry, Water) = (area, data, geometry, water);

    /// <summary>What a piece looks like: its mesh, or water's sheet; null for one that isn't drawn here (a model from another archive).</summary>
    public Model3D? Look(WorldElement element) =>
        element.IsWater ? Water.Get(element) : Data.GetElementModel(element) is { } model ? Geometry.Get(model, element.Texture) : null;

    /// <summary>Where it stands in the scene.</summary>
    public static Transform3D Place(WorldElement element) => element.IsWater ? WaterVisuals.Place(element) : SceneTransforms.BuildElementTransform(element);

    /// <summary>Reads a level. Everything in it is frozen, so this can run on another thread than the window's.</summary>
    public static AreaScene Load(string name, byte[] gob, byte[] tex)
    {
        var area = BgdaArea.Open(name, gob, tex);
        var gobFile = new GobFile(EngineVersion.DarkAlliance, name + ".gob", gob);
        var lmp = gobFile.Directory.First(d => d.Key.Equals(name + ".lmp", StringComparison.OrdinalIgnoreCase)).Value;
        lmp.EnsureDirectory();
        var world = lmp.GetEntryBytes(area.WorldEntry) ?? throw new InvalidDataException($"{name} has no .world file.");
        var texFile = new WorldTexFile(EngineVersion.DarkAlliance, tex, name + ".tex");
        var data = new WorldFileV1Decoder().Decode(world, texFile);
        MainWindowViewModel.FreezeWorld(data, texFile);
        var water = WaterVisuals.For(name, gobFile, App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), new[] { App.Settings.Get("Files.DataPath", "") });
        return new AreaScene(area, data, ElementGeometryCache.BuildFor(data), water);
    }
}

/// <summary>A spot marked in the view: a post with a name, a ring of its reach and an arrow the way it faces.</summary>
internal sealed record AreaMarker(string Label, Color Color, Point3D At, double? Facing = null, double Reach = 0);

/// <summary>Where the view was clicked: the piece there (null beside the level) and the point of it.</summary>
internal readonly record struct AreaPick(int? Piece, Point3D At);

internal sealed class AreaPreview : Grid
{
    private const double Units = 4;   // the game's to one of the scene's

    private readonly HelixViewport3D _viewport;
    private readonly ModelVisual3D _level = new(), _ghost = new(), _markers = new(), _hole = new();
    private readonly LinesVisual3D _outline = new() { Thickness = 2 }, _boxLines = new() { Thickness = 2, Color = Colors.OrangeRed };
    private readonly TextBlock _under = new() { FontSize = 12 };
    private readonly Border _underPanel;
    private readonly Dictionary<ModelVisual3D, int> _pieceOf = new();
    private readonly Dictionary<int, ModelVisual3D> _visualOf = new();
    private readonly Dictionary<string, (Point3D Position, Vector3D Look, Vector3D Up)> _cameras = new();
    private readonly HashSet<int> _lit = new(), _water = new();
    private Color _litColor;
    private Rect3D _bounds = Rect3D.Empty;
    private AreaScene? _scene;
    private Point? _pressedAt;
    private Point3D? _boxFrom;
    private Point _hoverAt;
    private bool _hoverPosted;

    /// <summary>A click (not a drag, which turns the view).</summary>
    public event Action<AreaPick>? Picked;

    /// <summary>With <see cref="DrawsBox"/>: the two corners of the box as it is dragged, both at the height the drag began on.</summary>
    public event Action<Point3D, Point3D>? BoxDrawn;

    /// <summary>True while a left drag draws a box on the floor; the right button turns the view then.</summary>
    public bool DrawsBox
    {
        get => _drawsBox;
        set
        {
            _drawsBox = value;
            _viewport.RotateGesture = new MouseGesture(value ? MouseAction.RightClick : MouseAction.LeftClick);
        }
    }

    private bool _drawsBox;

    /// <summary>True while a click is for the ground: water is seen through, as it is with Shift held at any time.</summary>
    public bool ThroughWater { get; set; }

    public AreaScene? Scene => _scene;

    public AreaPreview()
    {
        _viewport = new HelixViewport3D
        {
            ClipToBounds = true, IsChangeFieldOfViewEnabled = false, IsInertiaEnabled = false, UpDownPanSensitivity = 10, LeftRightPanSensitivity = 10,
            RotateAroundMouseDownPoint = true, ShowCoordinateSystem = false, ShowViewCube = false,
            Camera = new PerspectiveCamera(new Point3D(0, -200, 200), new Vector3D(0, 200, -200), new Vector3D(0, 0, 1), 50) { NearPlaneDistance = 0.05 },
        };
        MainWindow.SetupViewport(_viewport);
        _viewport.Children.Add(new ModelVisual3D { Content = new AmbientLight(Color.FromRgb(0xA0, 0xA0, 0xA0)) });
        _viewport.Children.Add(new ModelVisual3D { Content = new DirectionalLight(Color.FromRgb(0x70, 0x70, 0x70), new Vector3D(0.4, 1, -1.6)) });
        foreach (var part in new Visual3D[] { _level, _ghost, _markers, _hole, _outline, _boxLines }) _viewport.Children.Add(part);
        Children.Add(_viewport);

        _underPanel = new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10), Child = _under, Padding = new Thickness(10, 5, 10, 5), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _underPanel.SetResourceReference(StyleProperty, "OverlayPanel");
        Children.Add(_underPanel);

        _viewport.PreviewMouseLeftButtonDown += Pressed;
        _viewport.PreviewMouseMove += Moved;
        _viewport.PreviewMouseLeftButtonUp += Released;
        _viewport.PreviewMouseWheel += (_, e) =>
        {
            Zoom(e.Delta / 120.0);
            e.Handled = true;
        };
        _viewport.MouseLeave += (_, _) => _underPanel.Visibility = Visibility.Collapsed;
    }

    // ───────────────────────────── the level ─────────────────────────────

    /// <summary>
    /// Shows a level (or nothing). The camera stays where it was when that level was last looked at, unless
    /// <paramref name="frame"/>.
    /// </summary>
    public void Show(AreaScene? scene, bool frame = false)
    {
        if (_viewport.Camera is PerspectiveCamera camera && _scene != null) _cameras[_scene.Name] = (camera.Position, camera.LookDirection, camera.UpDirection);
        _scene = scene;
        _level.Children.Clear();
        _pieceOf.Clear();
        _visualOf.Clear();
        _water.Clear();
        _lit.Clear();
        _bounds = Rect3D.Empty;
        ClearGhost();
        SetMarkers(Array.Empty<AreaMarker>());
        SetBox(null);
        _outline.Points = new Point3DCollection();
        if (scene == null) return;

        // water last: it is see-through (and it doesn't count for the size of the level: a sea can be far larger)
        foreach (var element in scene.Data.WorldElements.OrderBy(e => e.IsWater))
        {
            if ((element.IsWater && !WaterVisuals.Show) || scene.Look(element) is not { } look) continue;
            var visual = new ModelVisual3D { Content = look, Transform = AreaScene.Place(element) };
            _pieceOf[visual] = element.ElementIndex;
            _visualOf[element.ElementIndex] = visual;
            if (element.IsWater) _water.Add(element.ElementIndex);
            else _bounds.Union(visual.Transform.TransformBounds(visual.Content.Bounds));
            _level.Children.Add(visual);
        }

        if (!frame && _cameras.TryGetValue(scene.Name, out var was) && _viewport.Camera is PerspectiveCamera now)
        {
            (now.Position, now.LookDirection, now.UpDirection) = was;
        }
        else
        {
            Frame();
        }
    }

    /// <summary>The whole level, seen from above and a little to the south.</summary>
    public void Frame() => Look(new Vector3D(0, 1, -1.5), _bounds);

    /// <summary>The whole level straight from above, as on a map: north (+y) is up.</summary>
    public void FrameFromAbove() => Look(new Vector3D(0, 0.0001, -1), _bounds);

    private void Look(Vector3D direction, Rect3D bounds)
    {
        if (bounds.IsEmpty || _viewport.Camera is not PerspectiveCamera camera) return;
        direction.Normalize();
        double width = ActualWidth > 0 ? ActualWidth : 800, height = ActualHeight > 0 ? ActualHeight : 600;
        var half = Math.Tan(camera.FieldOfView * Math.PI / 360);
        // the field of view is the width's
        var distance = 1.05 * Math.Max(bounds.SizeX / 2 / half, (bounds.SizeY + (bounds.SizeZ / 2)) / 2 / (half * height / width));
        var middle = new Point3D(bounds.X + (bounds.SizeX / 2), bounds.Y + (bounds.SizeY / 2), bounds.Z);
        camera.Position = middle - (direction * distance);
        camera.LookDirection = direction * distance;
        camera.UpDirection = new Vector3D(0, 0, 1);
        if (Math.Abs(direction.Z) > 0.999) camera.UpDirection = new Vector3D(0, 1, 0);
    }

    private void Zoom(double notches)
    {
        if (_viewport.Camera is not PerspectiveCamera camera) return;
        var look = camera.LookDirection;
        var distance = look.Length;
        if (distance <= 0) return;
        look.Normalize();
        var depth = notches > 0 ? Hit(new Point(_viewport.Viewport.ActualWidth / 2, _viewport.Viewport.ActualHeight / 2))?.Distance : null;
        var farthest = _bounds.IsEmpty ? double.PositiveInfinity : Math.Max(1000, 5 * ((Vector3D)_bounds.Size).Length);
        var (move, ahead) = ZoomMath.Zoom(distance, depth, notches, 4, farthest);
        camera.Position += look * move;
        camera.LookDirection = look * ahead;
    }

    // ───────────────────────────── the mouse ─────────────────────────────

    private (int Piece, Point3D At, double Distance)? Hit(Point at)
    {
        var through = ThroughWater || (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        foreach (var hit in _viewport.Viewport.FindHits(at))   // the nearest first
        {
            if (hit.Visual is ModelVisual3D visual && _pieceOf.TryGetValue(visual, out var piece) && !(through && _water.Contains(piece)))
                return (piece, hit.Position, hit.Distance);
        }

        return null;
    }

    /// <summary>The floor under the mouse, seen through the beams and roofs above it; the nearest thing there when none of it is floor.</summary>
    private Point3D? FloorUnder(Point at)
    {
        Point3D? first = null;
        foreach (var hit in _viewport.Viewport.FindHits(at))
        {
            if (hit.Visual is not ModelVisual3D visual || !_pieceOf.ContainsKey(visual)) continue;
            first ??= hit.Position;
            var p = ToGame(hit.Position);
            if (_scene != null && Math.Abs(_scene.Area.World.Floor(p.X, p.Y, p.Z + 5, 4) - p.Z) < 3) return hit.Position;
        }

        return first;
    }

    private static Point3D ToGame(Point3D p) => new(Math.Round(p.X * Units, 1), Math.Round(p.Y * Units, 1), Math.Round(p.Z * Units, 1));
    private static Point3D ToScene(double x, double y, double z) => new(x / Units, y / Units, z / Units);

    private void Pressed(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(_viewport.Viewport);
        if (!DrawsBox) return;
        e.Handled = true;
        if (FloorUnder(_pressedAt.Value) is not { } floor) return;
        _boxFrom = floor;
        _viewport.CaptureMouse();
    }

    private void Moved(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(_viewport.Viewport);
        if (_boxFrom is { } from)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            if (_viewport.Viewport.UnProject(at, from, new Vector3D(0, 0, 1)) is { } to) BoxDrawn?.Invoke(ToGame(from), ToGame(to));
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed) return;
        _hoverAt = at;
        if (_hoverPosted) return;
        _hoverPosted = true;   // looked up once the input waiting has been dealt with: only the last place matters
        Dispatcher.BeginInvoke(() =>
        {
            _hoverPosted = false;
            var hit = Hit(_hoverAt);
            _underPanel.Visibility = hit != null && _viewport.IsMouseOver ? Visibility.Visible : Visibility.Collapsed;
            if (hit is not { } h) return;
            var p = ToGame(h.At);
            var water = _water.Contains(h.Piece);
            _under.Text = FormattableString.Invariant($"{(water ? "Water" : "Piece")} {h.Piece}   ·   X {p.X:0.#}   Y {p.Y:0.#}   Z {p.Z:0.#}") +
                          (water ? "   ·   Shift+click for what is under it" : "");
        }, DispatcherPriority.Background);
    }

    private void Released(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(_viewport.Viewport);
        if (_boxFrom != null)
        {
            _boxFrom = null;
            _viewport.ReleaseMouseCapture();
            e.Handled = true;
        }

        if (_pressedAt is not { } from) return;
        _pressedAt = null;
        if (DrawsBox || (at - from).Length > 4) return;
        if (Hit(at) is { } hit) Picked?.Invoke(new AreaPick(hit.Piece, ToGame(hit.At)));
    }

    // ───────────────────────────── what is drawn over it ─────────────────────────────

    /// <summary>Lights up pieces of the level, and no others.</summary>
    public void Light(IReadOnlyCollection<int> pieces, Color color)
    {
        if (_scene == null) return;
        foreach (var piece in _lit.Where(p => !pieces.Contains(p) || color != _litColor).ToList())
        {
            if (Plain(piece) is { } plain) _visualOf[piece].Content = plain;
            _lit.Remove(piece);
        }

        _litColor = color;
        foreach (var piece in pieces)
        {
            if (!_lit.Add(piece) || !_visualOf.TryGetValue(piece, out var visual) || Plain(piece) is not { } plain) continue;
            visual.Content = Glowing(plain, color);
        }

        var points = new Point3DCollection();
        foreach (var piece in _lit)
        {
            if (!_visualOf.TryGetValue(piece, out var visual)) continue;
            var box = visual.Transform.TransformBounds(visual.Content.Bounds);
            if (!box.IsEmpty) AddBox(points, box.X, box.Y, box.Z, box.X + box.SizeX, box.Y + box.SizeY, box.Z + box.SizeZ);
        }

        _outline.Color = color;
        _outline.Points = points;
    }

    private Model3D? Plain(int piece)
    {
        var element = _scene?.Data.WorldElements.FirstOrDefault(e => e.ElementIndex == piece);
        return element != null ? _scene!.Look(element) : null;
    }

    private static Model3D Glowing(Model3D model, Color color)
    {
        var glow = new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(0x80, color.R, color.G, color.B)));
        return With(model);

        Model3D With(Model3D m)
        {
            switch (m)
            {
                case Model3DGroup group:
                {
                    var made = new Model3DGroup { Transform = group.Transform };
                    foreach (var child in group.Children) made.Children.Add(With(child));
                    return made;
                }
                case GeometryModel3D geometry:
                    return new GeometryModel3D(geometry.Geometry, Lit(geometry.Material)) { BackMaterial = Lit(geometry.BackMaterial), Transform = geometry.Transform };
                default:
                    return m;
            }
        }

        Material? Lit(Material? material) => material == null ? null : new MaterialGroup { Children = { material, glow } };
    }

    /// <summary>
    /// Shows pieces of a level as they would stand here once set down (<see cref="BgdaArea.Place"/>): the middle of
    /// their box at x, y, their foot at z, or at the height they had when that is null.
    /// </summary>
    public void ShowGhost(AreaScene from, IReadOnlyList<int> pieces, double x, double y, double? z, int quarterTurns)
    {
        ClearGhost();
        var boxes = pieces.Where(p => p < from.Area.World.Elements.Count).Select(p => from.Area.World.Elements[p].Bounds).ToList();
        if (boxes.Count == 0) return;
        double cx = (boxes.Min(b => b[0]) + boxes.Max(b => b[3])) / 2, cy = (boxes.Min(b => b[1]) + boxes.Max(b => b[4])) / 2, foot = boxes.Min(b => b[2]);
        var (a, b2, c, d) = (((quarterTurns % 4) + 4) % 4) switch { 1 => (0, -1, 1, 0), 2 => (-1, 0, 0, -1), 3 => (0, 1, -1, 0), _ => (1, 0, 0, 1) };
        var move = new Vector3D(x - ((a * cx) + (b2 * cy)), y - ((c * cx) + (d * cy)), z == null ? 0 : z.Value - foot) / Units;
        var place = new MatrixTransform3D(new Matrix3D(a, c, 0, 0, b2, d, 0, 0, 0, 0, 1, 0, move.X, move.Y, move.Z, 1));

        var box = Rect3D.Empty;
        foreach (var element in from.Data.WorldElements.Where(e => pieces.Contains(e.ElementIndex)).OrderBy(e => e.IsWater))
        {
            if (from.Look(element) is not { } look) continue;
            var visual = new ModelVisual3D
            {
                Content = look,
                Transform = new Transform3DGroup { Children = { AreaScene.Place(element), place } },
            };
            box.Union(visual.Transform.TransformBounds(visual.Content.Bounds));
            _ghost.Children.Add(visual);
        }

        if (box.IsEmpty) return;
        var points = new Point3DCollection();
        AddBox(points, box.X, box.Y, box.Z, box.X + box.SizeX, box.Y + box.SizeY, box.Z + box.SizeZ);
        _ghost.Children.Add(new LinesVisual3D { Points = points, Color = Colors.LimeGreen, Thickness = 2 });
    }

    public void ClearGhost() => _ghost.Children.Clear();

    public void SetMarkers(IEnumerable<AreaMarker> markers)
    {
        _markers.Children.Clear();
        foreach (var m in markers)
        {
            var foot = ToScene(m.At.X, m.At.Y, m.At.Z);
            var brush = new SolidColorBrush(m.Color);
            var material = new MaterialGroup { Children = { new DiffuseMaterial(brush), new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(0x90, m.Color.R, m.Color.G, m.Color.B))) } };
            _markers.Children.Add(new PipeVisual3D { Point1 = foot, Point2 = foot + new Vector3D(0, 0, 16), Diameter = 1.2, InnerDiameter = 0, Material = material });
            _markers.Children.Add(new SphereVisual3D { Center = foot + new Vector3D(0, 0, 16), Radius = 1.6, Material = material });
            if (m.Facing is { } degrees)
            {
                var angle = degrees * Math.PI / 180;
                var up = new Vector3D(0, 0, 2);
                _markers.Children.Add(new ArrowVisual3D
                {
                    Point1 = foot + up, Point2 = foot + up + new Vector3D(12 * Math.Cos(angle), 12 * Math.Sin(angle), 0), Diameter = 1.2, HeadLength = 3, Material = material,
                });
            }

            if (m.Reach > 0)
            {
                var ring = new Point3DCollection();
                for (var i = 0; i < 48; i++)
                {
                    foreach (var k in new[] { i, i + 1 })
                    {
                        var t = k * Math.PI / 24;
                        ring.Add(ToScene(m.At.X + (m.Reach * Math.Cos(t)), m.At.Y + (m.Reach * Math.Sin(t)), m.At.Z + 1.5));
                    }
                }

                _markers.Children.Add(new LinesVisual3D { Points = ring, Color = m.Color, Thickness = 2 });
            }

            _markers.Children.Add(new BillboardTextVisual3D
            {
                Text = m.Label, Position = foot + new Vector3D(0, 0, 21), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x20, 0x22, 0x26)), Padding = new Thickness(5, 2, 5, 2),
            });
        }
    }

    /// <summary>Draws a box (two opposite corners), with the triangles of the level that are to go coloured; null takes it away.</summary>
    public void SetBox((Point3D From, Point3D To)? box, IReadOnlyList<(double X, double Y, double Z)>? corners = null)
    {
        var points = new Point3DCollection();
        if (box is var (from, to))
        {
            AddBox(points, Math.Min(from.X, to.X) / Units, Math.Min(from.Y, to.Y) / Units, Math.Min(from.Z, to.Z) / Units,
                Math.Max(from.X, to.X) / Units, Math.Max(from.Y, to.Y) / Units, Math.Max(from.Z, to.Z) / Units);
        }

        _boxLines.Points = points;
        if (corners is not { Count: > 0 })
        {
            _hole.Content = null;
            return;
        }

        var mesh = new MeshGeometry3D();
        for (var i = 0; i < corners.Count; i++)
        {
            mesh.Positions.Add(ToScene(corners[i].X, corners[i].Y, corners[i].Z + 0.4));   // just above what it covers
            mesh.TriangleIndices.Add(i);
        }

        var red = new MaterialGroup { Children = { new DiffuseMaterial(Brushes.Black), new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(0xE0, 0x40, 0x20))) } };
        _hole.Content = new GeometryModel3D(mesh, red) { BackMaterial = red };
    }

    private static void AddBox(Point3DCollection lines, double x0, double y0, double z0, double x1, double y1, double z1)
    {
        var p = new[]
        {
            new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0),
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1),
        };
        for (var i = 0; i < 4; i++)
        {
            lines.Add(p[i]); lines.Add(p[(i + 1) % 4]);
            lines.Add(p[i + 4]); lines.Add(p[((i + 1) % 4) + 4]);
            lines.Add(p[i]); lines.Add(p[i + 4]);
        }
    }
}
