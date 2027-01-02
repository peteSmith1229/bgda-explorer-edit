// What the preview of a cutscene draws: the level the scene is in, its people and its things, ready to be shown. It is made on another thread than the
// window's, so everything in it that belongs to WPF is frozen. What happens in the scene is CutscenePlayback's; the window is Views/CutscenePreviewView.
using JetBlackEngineLib;
using JetBlackEngineLib.Core;
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Sound;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    private readonly Dictionary<(string Who, BgdaAnimation? Movement, int Light), Model3D> _still = new();
    private readonly YakFile? _armour;

    /// <summary>The level as the scene is played in it.</summary>
    public CutsceneStage Stage { get; }

    /// <summary>What is heard in the level's scenes.</summary>
    public CutsceneSounds Sounds { get; private init; } = null!;

    /// <summary>What there is to say about what isn't heard, or null.</summary>
    public string? SoundNote { get; private init; }

    /// <summary>The level's pieces, and its water.</summary>
    public IReadOnlyList<Piece> Level { get; }

    /// <summary>The level's open fires.</summary>
    public IReadOnlyList<CutsceneFire> Fires { get; }

    /// <summary>
    /// One of the level's other people or things. Who has a movement of their own goes on with it; what hasn't stands there as a <see cref="Piece"/>.
    /// </summary>
    public sealed record Other(CutsceneMember Member, CutscenePlacing Placing, IReadOnlyList<Part> Parts, Piece Still)
    {
        public bool Moves => Placing.Movements.Length > 0 && Placing.Movements[0].Movement.Frames > 1;
    }

    private CutsceneSet(CutsceneStage stage, IReadOnlyList<Piece> level, YakFile? armour)
    {
        (Stage, Level, _armour) = (stage, level, armour);
        Fires = CutsceneFire.Of(stage);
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

        var (sounds, note) = SoundsOf(world, stage, folders);
        return new CutsceneSet(stage, pieces, Armour(folders)) { Sounds = sounds, SoundNote = note, FireLook = FirePicturesOf(folders) };
    }

    /// <summary>The level's sounds: its voices and music (.VAT) and its background (.VA1), beside the GOB or in the data folder of the settings.</summary>
    private static (CutsceneSounds Sounds, string? Note) SoundsOf(World world, CutsceneStage stage, IReadOnlyList<string?> folders)
    {
        var level = stage.Level.ToUpperInvariant();
        var (_, extension, _) = VoiceList.Languages[0];
        var bank = PendingVoices.BankBeside(world.FilePath, extension) ?? ItemEditorModel.FindGameFile(level + extension, folders);
        SoundClip? background = null;
        try
        {
            if ((PendingVoices.BankBeside(world.FilePath, ".VA1") ?? ItemEditorModel.FindGameFile(level + ".VA1", folders)) is { } path) background = Background(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the level is silent
        }

        byte[]? Clip(VoiceClip clip)
        {
            if (world.Voices.Find(extension, clip) is { } added) return added;
            if (bank == null) return null;
            using var file = File.OpenRead(bank);
            if (clip.Start + clip.Length > file.Length) return null;
            var bytes = new byte[clip.Length];
            file.Position = clip.Start;
            file.ReadExactly(bytes);
            return bytes;
        }

        var missing = new[] { bank == null && stage.Voices is { Clips.Count: > 0 } ? level + extension : null, background == null ? level + ".VA1" : null,
            stage.Files.Archive(CutsceneSounds.CommonArchive) == null ? "FX.LMP" : null }.Where(n => n != null).ToList();
        return (new CutsceneSounds(stage, Clip, background), missing.Count == 0 ? null
            : $"{Wording.List(missing!)} {(missing.Count == 1 ? "wasn't" : "weren't")} found, so not everything is heard. Keep {(missing.Count == 1 ? "it" : "them")} beside the GOB, " +
              "or set the game's data folder in Settings (Files).");
    }

    private static (string Path, DateTime Stamp, SoundClip Clip)? _lastBackground;

    /// <summary>A level's background, decoded. The last one is kept: going from one of a level's scenes to another asks for it again.</summary>
    private static SoundClip Background(string path)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        if (_lastBackground is { } last && last.Path == path && last.Stamp == stamp) return last.Clip;
        var clip = SoundClip.TwoChannels(File.ReadAllBytes(path), SoundClip.BackgroundRate);
        _lastBackground = (path, stamp, clip);
        return clip;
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
        if (placing.Rolled != 0) m.Rotate(new Quaternion(new Vector3D(1, 0, 0), placing.Rolled));
        m.Rotate(new Quaternion(new Vector3D(0, 0, 1), member.DrawnTurn(placing.Facing)));
        m.Translate(new Vector3D(placing.Place.X / Units, placing.Place.Y / Units, placing.Place.Z / Units));
        return m;
    }

    /// <summary>
    /// A part's material in a light: how it takes the light all round, and the light from one side. What shows it has one light of each, both white.
    /// </summary>
    public static DiffuseMaterial Lit(Material material, (LightColor Around, LightColor Direct) light)
    {
        var lit = new DiffuseMaterial((material as DiffuseMaterial)?.Brush);
        SetLight(lit, light);
        return lit;
    }

    public static void SetLight(DiffuseMaterial material, (LightColor Around, LightColor Direct) light) => (material.AmbientColor, material.Color) = (ColorOf(light.Around), ColorOf(light.Direct));

    private static Color ColorOf(LightColor c)
    {
        static byte Part(double v) => (byte)Math.Clamp(v * 255, 0, 255);
        return Color.FromRgb(Part(c.R), Part(c.G), Part(c.B));
    }

    /// <summary>Half way up somebody, which is where the game asks for their light.</summary>
    public static CutscenePoint MiddleOf(CutsceneMember member, CutscenePlacing placing) => placing.Place with { Z = placing.Place.Z + (member.Character?.Height ?? 72) / 2 };

    private IReadOnlyList<Other> _others = Array.Empty<Other>();

    /// <summary>
    /// The level's other people and things, as they are while the scene plays. The same list as before when nothing in it is another.
    /// </summary>
    /// <param name="all">Everybody and everything there, with those that can't be drawn.</param>
    public IReadOnlyList<Other> Others(EditableCutscene cutscene, CutsceneLight light, out IReadOnlyList<CutsceneMember> all)
    {
        var others = new List<Other>();
        var there = CutscenePlayback.Others(cutscene, Stage);
        all = there.Select(o => o.Member).ToList();
        foreach (var (member, placing) in there)
        {
            var movement = placing.Movements.Length > 0 ? placing.Movements[0].Movement : null;

            // those in nearly the same light share a look: there are steps of a sixteenth
            var (around, direct) = light.On(MiddleOf(member, placing), 0);
            static int Step(double v) => (int)Math.Clamp(Math.Round(v * 16), 0, 16);
            static LightColor Stepped(LightColor c) => new(Step(c.R) / 16.0, Step(c.G) / 16.0, Step(c.B) / 16.0);
            var steps = new[] { around.R, around.G, around.B, direct.R, direct.G, direct.B }.Aggregate(0, (all, v) => all * 17 + Step(v));
            var key = (KeyOf(member), movement, steps);
            var parts = PartsOf(member, out _);
            if (!_still.TryGetValue(key, out var look))
            {
                var pose = AnimationLayers.World(placing.Movements);
                var group = new Model3DGroup();
                foreach (var part in parts)
                {
                    var (places, normals) = Shape(part, pose, movement);
                    group.Children.Add(new GeometryModel3D(
                        new MeshGeometry3D { Positions = places, Normals = normals, TextureCoordinates = part.TextureAt, TriangleIndices = part.Corners },
                        Lit(part.Material, (Stepped(around), Stepped(direct)))));
                }

                group.Freeze();
                _still[key] = look = group;
            }

            if (!look.Bounds.IsEmpty && LevelObjects.IsPlace(placing.Place.X, placing.Place.Y, placing.Place.Z))
                others.Add(new Other(member, placing, parts, NewPiece(look, new MatrixTransform3D(Stand(member, placing)))));
        }

        if (others.Count == _others.Count && others.Zip(_others).All(p => ReferenceEquals(p.First.Still.Look, p.Second.Still.Look) && p.First.Still.Place.Value == p.Second.Still.Place.Value))
            return _others;
        return _others = others;
    }

    // ───────────────────────────── fires ─────────────────────────────

    /// <summary>
    /// The pictures of a flame as it is let go of, at 16 ages side by side, and a fire's glow behind them. They are light: what shows them adds them to what
    /// is there.
    /// </summary>
    public Material FireLook { get; private init; } = null!;

    /// <summary>How many pictures <see cref="FireLook"/> has side by side: the flame's ages, and the glow.</summary>
    public const int FireAges = 16, FirePictures = FireAges + 1;

    /// <summary>The game's own pictures, from its executable, or round soft lights when that isn't at hand.</summary>
    private static Material FirePicturesOf(IReadOnlyList<string?> folders)
    {
        byte[]? executable = null;
        try
        {
            if (LevelItemPropCheck.FindExecutable(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), folders, out _) is { } path) executable = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the plain ones do
        }

        const int side = 32;
        var atlas = (executable == null ? null : CutsceneFire.Picture(executable, CutsceneFire.AtlasAt)) ?? CutsceneFire.PlainPicture(side);
        var glow = (executable == null ? null : CutsceneFire.Picture(executable, CutsceneFire.GlowAt)) ?? CutsceneFire.PlainPicture(side);
        var strip = new WriteableBitmap(FirePictures * side, side, 96, 96, PixelFormats.Bgr32, null);
        for (var i = 0; i < FirePictures; i++)
        {
            var light = i < FireAges ? CutsceneFire.LightOf(atlas, 0, 0, side, CutsceneFire.ColorAt((i + 0.5) / FireAges)) : CutsceneFire.LightOf(glow, 0, 0, side, CutsceneFire.OfGlow);
            strip.WritePixels(new Int32Rect(i * side, 0, side, side), light, side * 4, 0);
        }

        strip.Freeze();
        var look = new EmissiveMaterial(new ImageBrush(strip) { ViewportUnits = BrushMappingMode.Absolute });
        look.Freeze();
        return look;
    }
}
