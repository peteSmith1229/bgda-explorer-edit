using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.CutScenes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WorldExplorer.Views;

/// <summary>
/// Draws a cutscene's preview: the level through the scene's camera, and its people in their movements. What is where, and when, is the view model's.
/// </summary>
public partial class CutscenePreviewView : UserControl
{
    /// <summary>Half the height of what shows between the black bars, a unit in front of the camera.</summary>
    private const double HalfShown = CutsceneCamera.HalfHeight * (CutsceneCamera.LastLine - CutsceneCamera.FirstLine) / CutsceneCamera.Lines;

    private readonly PerspectiveCamera _camera = new()
    {
        FieldOfView = 2 * Math.Atan(CutsceneCamera.HalfWidth) * 180 / Math.PI, NearPlaneDistance = 0.5, UpDirection = new Vector3D(0, 0, 1)
    };

    private readonly ModelVisual3D _level = new(), _people = new(), _others = new(), _seeThrough = new(), _fires = new();

    // The level is drawn as it was painted: the light all round is white. People and things take less of it, and some of the light from one side, each as
    // their materials say (CutsceneSet.Lit). That one can't make the level any brighter than it is.
    private readonly DirectionalLight _sideLight = new(Colors.White, new Vector3D(0, 0, -1));

    private readonly List<(CutsceneSet.Piece Piece, ModelVisual3D Visual)> _still = new();
    private readonly List<(CutsceneSet.Other Other, Person Person, double Ahead)> _movers = new();
    private readonly List<Person> _cast = new();

    private CutscenePreviewViewModel? _model;
    private CutsceneSet? _drawnSet;
    private IReadOnlyList<CutsceneSet.Other>? _drawnOthers;
    private TimeSpan? _lastTick;
    private bool _ticks;

    public CutscenePreviewView()
    {
        InitializeComponent();
        Picture.Camera = _camera;
        Picture.Children.Add(new ModelVisual3D { Content = new AmbientLight(Colors.White) });
        Picture.Children.Add(new ModelVisual3D { Content = _sideLight });
        foreach (var part in new[] { _level, _others, _people, _seeThrough, _fires }) Picture.Children.Add(part);

        // it works only while it can be seen: another view may be in front of it, or the preview may be off
        DataContextChanged += (_, _) => AttachSeen();
        IsVisibleChanged += (_, _) => AttachSeen();
    }

    private void AttachSeen() => Attach(IsVisible ? DataContext as CutscenePreviewViewModel : null);

    private void Attach(CutscenePreviewViewModel? model)
    {
        if (ReferenceEquals(model, _model)) return;
        if (_model != null)
        {
            _model.SceneChanged -= Rebuild;
            _model.FrameChanged -= Draw;
            _model.PropertyChanged -= ModelChanged;
            _model.Close();
        }

        _model = model;
        if (_model != null)
        {
            _model.SceneChanged += Rebuild;
            _model.FrameChanged += Draw;
            _model.PropertyChanged += ModelChanged;
        }

        Rebuild();
        Draw();
        Tick();
        _model?.Open();
    }

    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CutscenePreviewViewModel.IsPlaying)) Tick();
    }

    // ───────────────────────────── playing ─────────────────────────────

    /// <summary>Goes on with every picture WPF draws while the scene plays, and not otherwise.</summary>
    private void Tick()
    {
        var wanted = _model?.IsPlaying == true;
        if (wanted == _ticks) return;
        _ticks = wanted;
        _lastTick = null;
        if (wanted) CompositionTarget.Rendering += Rendering;
        else CompositionTarget.Rendering -= Rendering;
    }

    private void Rendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_lastTick == now) return; // it is raised more than once for some pictures
        var gone = _lastTick is { } last ? (now - last).TotalSeconds : 0;
        _lastTick = now;
        _model?.GoOn(gone);
    }

    // ───────────────────────────── drawing ─────────────────────────────

    /// <summary>Somebody, or something that is in the cast: their place and their shape change from frame to frame.</summary>
    private sealed class Person
    {
        private readonly CutsceneMember _member;
        private readonly IReadOnlyList<CutsceneSet.Part> _parts;
        private readonly List<MeshGeometry3D> _meshes = new();
        private readonly List<DiffuseMaterial> _materials = new();
        private readonly Model3DGroup _look = new();
        private readonly MatrixTransform3D _place = new();
        private bool _hasShape;

        public ModelVisual3D Visual { get; } = new();

        public Person(CutsceneMember member, IReadOnlyList<CutsceneSet.Part> parts)
        {
            (_member, _parts) = (member, parts);
            foreach (var part in parts)
            {
                var mesh = new MeshGeometry3D { TextureCoordinates = part.TextureAt, TriangleIndices = part.Corners };
                _meshes.Add(mesh);
                var material = CutsceneSet.Lit(part.Material, default);
                _materials.Add(material);
                _look.Children.Add(new GeometryModel3D(mesh, material));
            }

            Visual.Transform = _place;
        }

        public void Hide() => Visual.Content = null;

        public void Show(CutscenePlacing placing, CutsceneLight? light, int frame)
        {
            if (!placing.Shown || _parts.Count == 0)
            {
                Visual.Content = null;
                return;
            }

            if (placing.Movements.Length > 0 || !_hasShape)
            {
                var pose = AnimationLayers.World(placing.Movements);
                var movement = placing.Movements.Length > 0 ? placing.Movements[0].Movement : null;
                for (var i = 0; i < _parts.Count; i++) (_meshes[i].Positions, _meshes[i].Normals) = CutsceneSet.Shape(_parts[i], pose, movement);
                _hasShape = true;
            }

            if (light != null)
            {
                var on = light.On(CutsceneSet.MiddleOf(_member, placing), frame);
                foreach (var material in _materials) CutsceneSet.SetLight(material, on);
            }

            _place.Matrix = CutsceneSet.Stand(_member, placing);
            Visual.Content = _look;
        }
    }

    /// <summary>Puts up the scene's set and its people: another scene, or the same one changed.</summary>
    private void Rebuild()
    {
        var set = _model?.Playback == null ? null : _model.Set;
        if (!ReferenceEquals(set, _drawnSet) || !ReferenceEquals(_model?.Others, _drawnOthers))
        {
            var sameLevel = ReferenceEquals(set, _drawnSet);
            _drawnSet = set;
            _drawnOthers = _model?.Others;
            if (!sameLevel)
            {
                _level.Children.Clear();
                _seeThrough.Children.Clear();
                _still.Clear();
                foreach (var piece in set?.Level ?? Array.Empty<CutsceneSet.Piece>()) Put(piece, piece.SeenThrough ? _seeThrough : _level);
            }
            else
            {
                var gone = new HashSet<Visual3D>(_others.Children);
                _still.RemoveAll(s => gone.Contains(s.Visual));
            }

            _others.Children.Clear();
            _movers.Clear();
            if (set != null)
            {
                foreach (var other in _model!.Others)
                {
                    if (!other.Moves)
                    {
                        Put(other.Still, _others);
                        continue;
                    }

                    // (each begins somewhere else in their movement, so that two of a kind aren't in step)
                    var person = new Person(other.Member, other.Parts);
                    _movers.Add((other, person, _movers.Count * 37 % other.Placing.Movements[0].Movement.Frames));
                    _others.Children.Add(person.Visual);
                }
            }
        }

        if (_model?.Light is { } light) _sideLight.Direction = new Vector3D(-light.From.X, -light.From.Y, -light.From.Z);

        _people.Children.Clear();
        _cast.Clear();
        if (_model?.Playback is not { } playback) return;
        for (var i = 0; i < playback.Cast.Count; i++)
        {
            var person = new Person(playback.Cast[i], _model.Cast[i]);
            _cast.Add(person);
            _people.Children.Add(person.Visual);
        }

        void Put(CutsceneSet.Piece piece, ModelVisual3D where)
        {
            var visual = new ModelVisual3D { Transform = piece.Place }; // what it looks like is put in when the camera sees it
            _still.Add((piece, visual));
            where.Children.Add(visual);
        }
    }

    private void Draw()
    {
        if (_model?.Playback is not { } playback)
        {
            SubtitleText.Text = "";
            _fires.Content = null;
            return;
        }

        var moment = playback.Frames[_model.Frame];
        var (at, look, up) = (moment.View.Place, moment.View.Direction, moment.View.Up);
        _camera.Position = new Point3D(at.X / CutsceneSet.Units, at.Y / CutsceneSet.Units, at.Z / CutsceneSet.Units);
        _camera.LookDirection = new Vector3D(look.X, look.Y, look.Z);
        _camera.UpDirection = new Vector3D(up.X, up.Y, up.Z);
        var frame = _model.Frame;
        ShowSeen(moment.Far / CutsceneSet.Units);
        for (var i = 0; i < _cast.Count; i++) _cast[i].Show(moment.Cast[i], _model.Light, frame);
        ShowMovers(moment.Far / CutsceneSet.Units, frame);
        ShowFires(moment.Far / CutsceneSet.Units, frame);
        SubtitleText.Text = _model.SubtitleAt(moment) ?? "";
    }

    /// <summary>Leaves out the pieces that the camera doesn't see: a level can have thousands, and WPF would go through them all for every picture.</summary>
    /// <param name="furthest">How far the scene shows the level.</param>
    private void ShowSeen(double furthest)
    {
        foreach (var (piece, visual) in _still)
        {
            var seen = IsSeen(piece.Middle, piece.Radius, furthest);
            if (seen == (visual.Content != null)) continue;
            visual.Content = seen ? piece.Look : null;
        }
    }

    private static readonly double Wide = Math.Sqrt(1 + CutsceneCamera.HalfWidth * CutsceneCamera.HalfWidth), High = Math.Sqrt(1 + HalfShown * HalfShown);

    /// <summary>Whether any of a ball is in the picture.</summary>
    private bool IsSeen(Point3D middle, double radius, double furthest)
    {
        var (ahead, up) = (_camera.LookDirection, _camera.UpDirection);
        var to = middle - _camera.Position;
        var far = Vector3D.DotProduct(to, ahead);
        return far > -radius && far - radius < furthest &&
               Math.Abs(Vector3D.DotProduct(to, Vector3D.CrossProduct(ahead, up))) <= CutsceneCamera.HalfWidth * far + radius * Wide &&
               Math.Abs(Vector3D.DotProduct(to, up)) <= HalfShown * far + radius * High;
    }

    /// <summary>
    /// The level's other people go on with their movements. Each takes a new pose in every third frame, in turn: it can't be told from every frame, and a
    /// tavern full of guests is much to work out.
    /// </summary>
    private void ShowMovers(double furthest, int frame)
    {
        for (var i = 0; i < _movers.Count; i++)
        {
            var (other, person, ahead) = _movers[i];
            if (!IsSeen(other.Still.Middle, other.Still.Radius * 1.3, furthest))
            {
                person.Hide();
                continue;
            }

            if (person.Visual.Content != null && (frame + i) % 3 != 0 && _model!.IsPlaying) continue;
            var movement = other.Placing.Movements[0].Movement;
            var at = (float)((ahead + frame * AnimationLayers.Step) % movement.Frames);
            person.Show(other.Placing with { Movements = new[] { new AnimationLayer(movement, at, 1) } }, _model!.Light, frame);
        }
    }

    /// <summary>
    /// The flames and glows of the fires in the picture, all in one shape of sheets that face the camera, from the furthest to the nearest.
    /// </summary>
    private void ShowFires(double furthest, int frame)
    {
        const double fireRadius = 70 / CutsceneSet.Units, inset = 0.5 / 32, glowForward = 5;
        var sheets = new List<(double Far, Point3D Place, double Size, int Picture)>();
        var (ahead, up) = (_camera.LookDirection, _camera.UpDirection);
        foreach (var fire in _model?.Set?.Fires ?? Array.Empty<CutsceneFire>())
        {
            if (!IsSeen(In(fire.Place), fireRadius, furthest)) continue;
            foreach (var flame in fire.Flames(frame)) Add(flame, Math.Min((int)(flame.Age * CutsceneSet.FireAges), CutsceneSet.FireAges - 1), 0);
            Add(fire.Glow(frame), CutsceneSet.FireAges, glowForward / CutsceneSet.Units);
        }

        if (sheets.Count == 0)
        {
            _fires.Content = null;
            return;
        }

        sheets.Sort((a, b) => b.Far.CompareTo(a.Far));
        var right = Vector3D.CrossProduct(ahead, up);
        var (places, on, corners) = (new Point3DCollection(sheets.Count * 4), new PointCollection(sheets.Count * 4), new Int32Collection(sheets.Count * 6));
        foreach (var (_, place, size, picture) in sheets)
        {
            var (x, y, first) = (right * size, up * size, places.Count);
            places.Add(place - x + y);
            places.Add(place + x + y);
            places.Add(place + x - y);
            places.Add(place - x - y);
            double left = (picture + inset) / CutsceneSet.FirePictures, end = (picture + 1 - inset) / CutsceneSet.FirePictures;
            on.Add(new Point(left, inset));
            on.Add(new Point(end, inset));
            on.Add(new Point(end, 1 - inset));
            on.Add(new Point(left, 1 - inset));
            foreach (var corner in new[] { 0, 3, 2, 0, 2, 1 }) corners.Add(first + corner);
        }

        var shape = new MeshGeometry3D { Positions = places, TextureCoordinates = on, TriangleIndices = corners };
        shape.Freeze();
        _fires.Content = new GeometryModel3D(shape, _model!.Set!.FireLook) { BackMaterial = _model.Set.FireLook };

        static Point3D In(CutscenePoint p) => new(p.X / CutsceneSet.Units, p.Y / CutsceneSet.Units, p.Z / CutsceneSet.Units);

        void Add(CutsceneFlame flame, int picture, double forward)
        {
            var place = In(flame.Place) - ahead * forward;
            sheets.Add((Vector3D.DotProduct(place - _camera.Position, ahead), place, flame.Size / CutsceneSet.Units, picture));
        }
    }
}
