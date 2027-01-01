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

    private readonly ModelVisual3D _level = new(), _people = new(), _others = new(), _seeThrough = new();
    private readonly List<(CutsceneSet.Piece Piece, ModelVisual3D Visual)> _still = new();
    private readonly List<Person> _cast = new();

    private CutscenePreviewViewModel? _model;
    private CutsceneSet? _drawnSet;
    private IReadOnlyList<CutsceneSet.Piece>? _drawnOthers;
    private TimeSpan? _lastTick;
    private bool _ticks;

    public CutscenePreviewView()
    {
        InitializeComponent();
        Picture.Camera = _camera;
        Picture.Children.Add(new ModelVisual3D { Content = new AmbientLight(Color.FromRgb(0xB0, 0xB0, 0xB0)) });
        Picture.Children.Add(new ModelVisual3D { Content = new DirectionalLight(Color.FromRgb(0x60, 0x60, 0x60), new Vector3D(0.4, 1, -1.6)) });
        foreach (var part in new[] { _level, _others, _people, _seeThrough }) Picture.Children.Add(part);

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
                _look.Children.Add(new GeometryModel3D(mesh, part.Material));
            }

            Visual.Transform = _place;
        }

        public void Show(CutscenePlacing placing)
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
                foreach (var piece in set?.Fires ?? Array.Empty<CutsceneSet.Piece>()) Put(piece, _seeThrough);
            }
            else
            {
                var gone = new HashSet<Visual3D>(_others.Children);
                _still.RemoveAll(s => gone.Contains(s.Visual));
            }

            _others.Children.Clear();
            if (set != null)
            {
                foreach (var piece in _model!.Others) Put(piece, _others);
            }
        }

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
            return;
        }

        var moment = playback.Frames[_model.Frame];
        var (at, look, up) = (moment.View.Place, moment.View.Direction, moment.View.Up);
        _camera.Position = new Point3D(at.X / CutsceneSet.Units, at.Y / CutsceneSet.Units, at.Z / CutsceneSet.Units);
        _camera.LookDirection = new Vector3D(look.X, look.Y, look.Z);
        _camera.UpDirection = new Vector3D(up.X, up.Y, up.Z);
        ShowSeen();
        for (var i = 0; i < _cast.Count; i++) _cast[i].Show(moment.Cast[i]);
        SubtitleText.Text = _model.SubtitleAt(moment) ?? "";
    }

    /// <summary>Leaves out the pieces that the camera doesn't see: a level can have thousands, and WPF would go through them all for every picture.</summary>
    private void ShowSeen()
    {
        var (ahead, up) = (_camera.LookDirection, _camera.UpDirection);
        var right = Vector3D.CrossProduct(ahead, up);
        var (wide, high) = (Math.Sqrt(1 + CutsceneCamera.HalfWidth * CutsceneCamera.HalfWidth), Math.Sqrt(1 + HalfShown * HalfShown));
        foreach (var (piece, visual) in _still)
        {
            var to = piece.Middle - _camera.Position;
            var far = Vector3D.DotProduct(to, ahead);
            var seen = far > -piece.Radius && Math.Abs(Vector3D.DotProduct(to, right)) <= CutsceneCamera.HalfWidth * far + piece.Radius * wide &&
                       Math.Abs(Vector3D.DotProduct(to, up)) <= HalfShown * far + piece.Radius * high;
            if (seen == (visual.Content != null)) continue;
            visual.Content = seen ? piece.Look : null;
        }
    }
}
