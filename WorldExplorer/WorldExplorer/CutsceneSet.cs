// What the preview of a cutscene draws: the level the scene is in, its people and its things, ready to be shown. It is made on another thread than the
// window's, so everything in it that belongs to WPF is frozen. What happens in the scene is CutscenePlayback's; the window is Views/CutscenePreviewView.
using JetBlackEngineLib;
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using WorldExplorer.Win3D;

namespace WorldExplorer;

public sealed class CutsceneSet
{
    /// <summary>The game's units to one of the scene's, as in the Level view.</summary>
    public const double Units = 4;

    /// <summary>
    /// Something that stays where it is: what it looks like, where it stands, and the ball it is in, to leave it out when the camera doesn't see it.
    /// What is seen through is drawn after everything else.
    /// </summary>
    public sealed record Piece(Model3D Look, Transform3D Place, Point3D Middle, double Radius, bool SeenThrough);

    /// <summary>A part of somebody who moves: where it is on its texture never changes, where its points are does.</summary>
    public sealed record Part(PosedModel Model, Material Material, PointCollection TextureAt, Int32Collection Corners);

    private readonly Dictionary<string, (IReadOnlyList<Part> Parts, string? Problem)> _parts = new();
    private readonly Dictionary<string, Material> _materials = new();
    private readonly Dictionary<(string Who, BgdaAnimation? Movement), Model3D> _still = new();
    private readonly YakFile? _armour;

    /// <summary>The level as the scene is played in it.</summary>
    public CutsceneStage Stage { get; }

    /// <summary>The level's pieces, and its water.</summary>
    public IReadOnlyList<Piece> Level { get; }

    /// <summary>Flames for the level's open fires. They are WorldExplorer's own: the game makes its flames as it goes.</summary>
    public IReadOnlyList<Piece> Fires { get; }

    private CutsceneSet(CutsceneStage stage, IReadOnlyList<Piece> level, YakFile? armour)
    {
        (Stage, Level, _armour) = (stage, level, armour);
        Fires = CutscenePlayback.Fires(stage).Select(Flame).ToList();
    }

    /// <summary>
    /// Makes the set of a level. It reads files, so it is for another thread than the window's.
    /// </summary>
    /// <param name="level">The level's own archive, with its changes.</param>
    /// <param name="objects">The level's objects when the Level view holds them, else null: those in the archive.</param>
    /// <param name="elements">Its pieces that are there, in <paramref name="data"/>; both null when they couldn't be read.</param>
    /// <param name="geometry">The pieces' models, made or to be made.</param>
    public static CutsceneSet Make(World world, LmpFile level, IReadOnlyList<ObjectData>? objects, IReadOnlyList<WorldElement>? elements, WorldData? data,
        ElementGeometryCache geometry)
    {
        var folders = new[] { world.DataPath, App.Settings.Get("Files.DataPath", "") };
        var files = new CutsceneFiles(name => Archive(world, folders, name));
        var stage = CutsceneStage.Of(level, files);
        if (objects != null) stage = stage with { Objects = objects };
        var pieces = new List<Piece>();
        if (elements != null && data != null)
        {
            WaterVisuals? water = null;
            foreach (var element in elements)
            {
                Model3D? look;
                Transform3D place;
                if (element.IsWater)
                {
                    if (!WaterVisuals.Show) continue;
                    water ??= WaterVisuals.For(stage.Level, world.WorldGob, App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), folders);
                    (look, place) = (water.Get(element), WaterVisuals.Place(element));
                }
                else
                {
                    look = data.GetElementModel(element) is { } model ? geometry.Get(model, element.Texture) : null;
                    place = SceneTransforms.BuildElementTransform(element);
                }

                if (look == null) continue;
                var box = place.TransformBounds(look.Bounds);
                if (!box.IsEmpty && SceneTransforms.IsInReach(box)) pieces.Add(NewPiece(look, place, element.IsWater));
            }
        }

        return new CutsceneSet(stage, pieces, Armour(folders));
    }

    /// <summary>An archive as the game finds it: in the GOB, else on the disc (the opened file's folder, then the data folder of the settings).</summary>
    private static LmpFile? Archive(World world, IReadOnlyList<string?> folders, string name)
    {
        var open = world.WorldGob?.Directory.FirstOrDefault(d => d.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        if (open == null && world.WorldLmp is { } single && Path.GetFileName(single.Name).Equals(name, StringComparison.OrdinalIgnoreCase)) open = single;
        if (open != null)
        {
            open.EnsureDirectory();
            return open;
        }

        if (ItemEditorModel.FindGameFile(name.ToUpperInvariant(), folders) is not { } path) return null;
        var bytes = File.ReadAllBytes(path);
        return new LmpFile(EngineVersion.DarkAlliance, name, bytes, 0, bytes.Length);
    }

    private static (string Path, DateTime Stamp, YakFile File)? _lastArmour;

    private static YakFile? Armour(IReadOnlyList<string?> folders)
    {
        try
        {
            if (ItemEditorModel.FindGameFile("ARMOR.YAK", folders) is not { } path) return null;
            var stamp = File.GetLastWriteTimeUtc(path);
            if (_lastArmour is { } last && last.Path == path && last.Stamp == stamp) return last.File;
            var yak = new YakFile(EngineVersion.DarkAlliance, "ARMOR.YAK", File.ReadAllBytes(path));
            yak.ReadEntries();
            _lastArmour = (path, stamp, yak);
            return yak;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or InvalidDataException)
        {
            return null; // the heroes go without clothes
        }
    }

    private static Piece NewPiece(Model3D look, Transform3D place, bool seenThrough = false)
    {
        if (look.CanFreeze) look.Freeze();
        if (place.CanFreeze) place.Freeze();
        var box = place.TransformBounds(look.Bounds);
        return box.IsEmpty ? new Piece(look, place, new Point3D(), 0, seenThrough)
            : new Piece(look, place, new Point3D(box.X + box.SizeX / 2, box.Y + box.SizeY / 2, box.Z + box.SizeZ / 2), new Vector3D(box.SizeX, box.SizeY, box.SizeZ).Length / 2,
                seenThrough);
    }

    // ───────────────────────────── people and things ─────────────────────────────

    /// <summary>What a member of the cast is drawn with; none, with a <paramref name="problem"/>, when it can't be.</summary>
    public IReadOnlyList<Part> PartsOf(CutsceneMember member, out string? problem)
    {
        var key = KeyOf(member);
        if (!_parts.TryGetValue(key, out var made))
        {
            var parts = CutsceneModels.Of(member, Stage.Files, _armour, out problem).Select(p =>
            {
                var at = new PointCollection(p.Model.Points);
                for (var i = 0; i < p.Model.Points; i++) at.Add(new Point(p.Model.TextureAt[2 * i], p.Model.TextureAt[2 * i + 1]));
                at.Freeze();

                // each triangle both ways round, as the game draws both its sides
                var corners = new Int32Collection(p.Model.Triangles.Length * 2);
                for (var i = 0; i < p.Model.Triangles.Length; i += 3)
                {
                    var (a, b, c) = (p.Model.Triangles[i], p.Model.Triangles[i + 1], p.Model.Triangles[i + 2]);
                    foreach (var corner in new[] { a, b, c, a, c, b }) corners.Add(corner);
                }

                corners.Freeze();
                return new Part(p.Model, MaterialOf(p), at, corners);
            }).ToList();
            _parts[key] = made = (parts, problem);
        }

        problem = made.Problem;
        return made.Parts;
    }

    private static string KeyOf(CutsceneMember member) =>
        $"{member.Character?.Hero}|{member.Model?.Archive}|{member.Model?.Model}|{member.Model?.Texture}|{member.Options}";

    private Material MaterialOf(CutscenePart part)
    {
        if (_materials.TryGetValue(part.Name, out var made)) return made;
        var picture = TexDecoder.Decode(part.Texture);
        if (picture is { IsFrozen: false, CanFreeze: true }) picture.Freeze();
        return _materials[part.Name] = Conversions.GetMaterial(picture);
    }

    /// <summary>A part's shape in a pose, ready to draw.</summary>
    public static (Point3DCollection Places, Vector3DCollection Normals) Shape(Part part, IReadOnlyList<BgdaAnimation.Pose>? pose, BgdaAnimation? movement)
    {
        var (p, n) = part.Model.Pose(pose, movement?.Rest);
        var places = new Point3DCollection(p.Length / 3);
        var normals = new Vector3DCollection(p.Length / 3);
        for (var i = 0; i < p.Length; i += 3)
        {
            places.Add(new Point3D(p[i], p[i + 1], p[i + 2]));
            normals.Add(new Vector3D(n[i], n[i + 1], n[i + 2]));
        }

        places.Freeze();
        normals.Freeze();
        return (places, normals);
    }

    /// <summary>Where somebody stands, and which way round.</summary>
    public static Matrix3D Stand(CutsceneMember member, CutscenePlacing placing)
    {
        var m = Matrix3D.Identity;
        m.Scale(new Vector3D(member.Scale / Units, member.Scale / Units, member.Scale / Units));
        m.Rotate(new Quaternion(new Vector3D(0, 0, 1), member.DrawnTurn(placing.Facing)));
        m.Translate(new Vector3D(placing.Place.X / Units, placing.Place.Y / Units, placing.Place.Z / Units));
        return m;
    }

    private IReadOnlyList<Piece> _others = Array.Empty<Piece>();

    /// <summary>The level's other people and things, who stand still while the scene plays. The same list as before when nothing in it is another.</summary>
    public IReadOnlyList<Piece> Others(EditableCutscene cutscene)
    {
        var pieces = new List<Piece>();
        foreach (var (member, placing) in CutscenePlayback.Others(cutscene, Stage))
        {
            var movement = placing.Movements.Length > 0 ? placing.Movements[0].Movement : null;
            var key = (KeyOf(member), movement);
            if (!_still.TryGetValue(key, out var look))
            {
                var pose = AnimationLayers.World(placing.Movements);
                var group = new Model3DGroup();
                foreach (var part in PartsOf(member, out _))
                {
                    var (places, normals) = Shape(part, pose, movement);
                    group.Children.Add(new GeometryModel3D(
                        new MeshGeometry3D { Positions = places, Normals = normals, TextureCoordinates = part.TextureAt, TriangleIndices = part.Corners }, part.Material));
                }

                group.Freeze();
                _still[key] = look = group;
            }

            if (!look.Bounds.IsEmpty && LevelObjects.IsPlace(placing.Place.X, placing.Place.Y, placing.Place.Z))
                pieces.Add(NewPiece(look, new MatrixTransform3D(Stand(member, placing))));
        }

        if (pieces.Count == _others.Count && pieces.Zip(_others).All(p => ReferenceEquals(p.First.Look, p.Second.Look) && p.First.Place.Value == p.Second.Place.Value)) return _others;
        return _others = pieces;
    }

    // ───────────────────────────── fires ─────────────────────────────

    private static readonly Lazy<Model3D> FlameLook = new(() =>
    {
        var glow = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.72), GradientOrigin = new Point(0.5, 0.85), RadiusX = 0.42, RadiusY = 0.7,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0xF0, 0xFF, 0xF4, 0xB0), 0), new GradientStop(Color.FromArgb(0xD0, 0xFF, 0xB4, 0x3C), 0.45),
                new GradientStop(Color.FromArgb(0x70, 0xF0, 0x60, 0x10), 0.8), new GradientStop(Color.FromArgb(0, 0xC0, 0x30, 0), 1)
            }
        };
        var mesh = new MeshGeometry3D();
        foreach (var (x, y) in new[] { (0.5, 0.0), (0.0, 0.5) }) // two sheets, crossed
        {
            var first = mesh.Positions.Count;
            foreach (var (side, z) in new[] { (-1, 1), (1, 1), (1, 0), (-1, 0) })
            {
                mesh.Positions.Add(new Point3D(side * x, side * y, z));
                mesh.Normals.Add(new Vector3D(0, 0, 1));
                mesh.TextureCoordinates.Add(new Point((side + 1) / 2.0, 1 - z));
            }

            foreach (var corner in new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }) mesh.TriangleIndices.Add(first + corner);
        }

        var look = new GeometryModel3D(mesh, new DiffuseMaterial(glow));
        look.Freeze();
        return look;
    });

    private static Piece Flame((CutscenePoint Place, double Width, double Height) fire)
    {
        var m = Matrix3D.Identity;
        m.Scale(new Vector3D(fire.Width / Units, fire.Width / Units, fire.Height / Units));
        m.Translate(new Vector3D(fire.Place.X / Units, fire.Place.Y / Units, fire.Place.Z / Units));
        return NewPiece(FlameLook.Value, new MatrixTransform3D(m), true);
    }
}
