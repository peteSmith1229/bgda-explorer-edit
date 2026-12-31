// A Dark Alliance level's water in a 3D view: each square is a flat see-through sheet in the colour the level's calm water has
// in the game (BgdaWaterLook), without its waves and ripples.
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WorldExplorer.Win3D;

/// <summary>
/// The sheets one level's water is drawn with, shared by the squares of a size. Everything it returns is frozen.
/// Water is see-through: add it to a scene after what is solid.
/// </summary>
public sealed class WaterVisuals
{
    /// <summary>The setting that shows or hides water in the Level view and Build Area.</summary>
    public const string ShowSetting = "Level.ShowWater";

    /// <summary>Whether water is shown (unless the user turned it off in Settings).</summary>
    public static bool Show => App.Settings.Get(ShowSetting, true);

    /// <summary>The frame round each selected square.</summary>
    private static readonly Color Frame = Color.FromRgb(0x9C, 0xF0, 0xFF);

    /// <summary>However faint a level's water is, this much of it (of 255) is shown, so it can be found.</summary>
    private const byte Faintest = 0x28;

    private readonly Color _water, _film;
    private readonly Dictionary<(double Side, bool Film, bool Selected), Model3D> _sheets = new();

    private WaterVisuals(Color water, Color film) => (_water, _film) = (water, film);

    /// <summary>
    /// The water of a level: tinted by the look its settings name in the executable the level view checks objects against
    /// (<see cref="LevelItemPropCheck.FindExecutable"/>; the game's own when there is none), over the picture in its GOB.
    /// </summary>
    public static WaterVisuals For(string level, GobFile? gob, string? remembered, IReadOnlyList<string?> dataFolders)
    {
        BgdaWaterLook? look = null;
        if (LevelItemPropCheck.FindExecutable(remembered, dataFolders, out _) is { } path)
            look = LevelItemPropCheck.LoadExecutable(path).Exe?.GetWaterLook(level);
        var used = look ?? BgdaWaterLook.For(level);
        var picture = PictureIn(gob) ?? BgdaWaterLook.UsualPicture;
        return new WaterVisuals(ColorOf(used.Calm(picture, false)), ColorOf(used.Calm(picture, true)));
    }

    private static Color ColorOf((byte R, byte G, byte B, byte A) c) => Color.FromArgb(Math.Max(c.A, Faintest), c.R, c.G, c.B);

    private static (byte R, byte G, byte B)? PictureIn(GobFile? gob)
    {
        try
        {
            var lmp = gob?.Directory.FirstOrDefault(d => d.Key.Equals("waterenv.lmp", StringComparison.OrdinalIgnoreCase)).Value;
            if (lmp == null) return null;
            lmp.EnsureDirectory();
            var name = lmp.EffectiveEntryNames().FirstOrDefault(n => n.EndsWith(".tex", StringComparison.OrdinalIgnoreCase));
            return name != null && lmp.GetEntryBytes(name) is { } tex ? BgdaWaterLook.PictureOf(tex) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or System.IO.IOException)
        {
            return null;    // an archive that can't be read: the usual colour does
        }
    }

    /// <summary>The sheet of a square, from its corner; <see cref="Place"/> puts it where it lies.</summary>
    public Model3D Get(WorldElement square, bool selected = false)
    {
        var key = (Side: Math.Round(BgdaWater.Sheet(square).SizeX, 3), Film: BgdaWater.IsFilm(square), Selected: selected);
        if (_sheets.TryGetValue(key, out var model)) return model;
        var color = key.Film ? _film : _water;
        model = Flat(Square(0, 0, key.Side, key.Side, 0), color);
        if (selected)
        {
            var wide = Math.Clamp(key.Side * 0.02, 0.1, 0.5);
            var mesh = new MeshGeometry3D();
            foreach (var strip in new[]
                     {
                         Square(0, 0, key.Side, wide, 0.05), Square(0, key.Side - wide, key.Side, wide, 0.05),
                         Square(0, wide, wide, key.Side - (2 * wide), 0.05), Square(key.Side - wide, wide, wide, key.Side - (2 * wide), 0.05),
                     })
            {
                var first = mesh.Positions.Count;
                foreach (var p in strip.Positions) mesh.Positions.Add(p);
                foreach (var i in strip.TriangleIndices) mesh.TriangleIndices.Add(first + i);
            }

            model = new Model3DGroup { Children = { model, Flat(mesh, Frame) } };
        }

        model.Freeze();
        _sheets[key] = model;
        return model;
    }

    /// <summary>Where a square's sheet goes in the scene.</summary>
    public static Transform3D Place(WorldElement square)
    {
        var sheet = BgdaWater.Sheet(square);
        return new TranslateTransform3D(sheet.X, sheet.Y, sheet.Z);
    }

    private static MeshGeometry3D Square(double x, double y, double wide, double deep, double z) => new()
    {
        Positions = { new Point3D(x, y, z), new Point3D(x + wide, y, z), new Point3D(x + wide, y + deep, z), new Point3D(x, y + deep, z) },
        TriangleIndices = { 0, 1, 2, 0, 2, 3 },
    };

    /// <summary>A mesh in one colour whatever light falls on it: black covers as much of what is behind as the colour does, and the colour is added.</summary>
    private static GeometryModel3D Flat(MeshGeometry3D mesh, Color color)
    {
        var material = new MaterialGroup
        {
            Children =
            {
                new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(color.A, 0, 0, 0))),
                new EmissiveMaterial(new SolidColorBrush(color)),
            },
        };
        return new GeometryModel3D(mesh, material) { BackMaterial = material };
    }
}
