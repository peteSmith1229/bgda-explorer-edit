// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/WorldDefs/ObjectMarkers.cs
//
// How the level view draws a level's objects (Settings: Render models/objects) and what its colour-coded
// markers look like. Rendered (the default) draws each object with the model the game uses, and a marker for
// an object with no model of its own; Colour-coded markers draws every object as its marker; Yellow cubes
// draws every object as a plain yellow cube. Lights and triggers keep their own shapes in every mode. The
// colours are listed once here, for the markers and for the legend in Settings.
// ═══════════════════════════════════════════════════════════════════════════════
using HelixToolkit.Wpf;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WorldExplorer.WorldDefs;

/// <summary>How the level view draws a level's objects.</summary>
public enum ObjectRenderMode
{
    /// <summary>Each object's model (a marker for objects with none); the default.</summary>
    Rendered,

    /// <summary>Every object as a marker coloured by what it is: no models are loaded.</summary>
    Markers,

    /// <summary>Every object as a plain yellow cube.</summary>
    YellowCubes
}

/// <summary>One kind of marker: its colour, its shape and the words for it in the legend.</summary>
public sealed record ObjectMarkerStyle(BgdaMarkerKind Kind, string Label, Color Color, double Size, bool Sphere = false,
    bool SeeThrough = false);

public static class ObjectMarkers
{
    /// <summary>The setting that keeps the render mode.</summary>
    public const string RenderSetting = "Level.RenderObjects";

    /// <summary>The render mode chosen in Settings (Rendered unless the user picked another).</summary>
    public static ObjectRenderMode RenderMode =>
        Enum.TryParse<ObjectRenderMode>(App.Settings.Get(RenderSetting, nameof(ObjectRenderMode.Rendered)), out var mode)
            ? mode
            : ObjectRenderMode.Rendered;

    /// <summary>The yellow of a plain cube: a class the game doesn't create, or every object in Yellow cubes mode.</summary>
    public static readonly Color YellowCube = Color.FromRgb(255, 247, 0);

    /// <summary>The red of a cube whose model couldn't be loaded.</summary>
    public static readonly Color MissingModel = Color.FromRgb(255, 0, 0);

    /// <summary>The markers, in the order the legend lists them. Sizes are in the level view's units (a yellow cube is 5).</summary>
    public static readonly IReadOnlyList<ObjectMarkerStyle> All = new[]
    {
        new ObjectMarkerStyle(BgdaMarkerKind.Monster, "Monster", Color.FromRgb(176, 64, 224), 5),
        new ObjectMarkerStyle(BgdaMarkerKind.Character, "Character", Color.FromRgb(46, 184, 77), 5),
        new ObjectMarkerStyle(BgdaMarkerKind.Animal, "Animal", Color.FromRgb(169, 120, 63), 3),
        new ObjectMarkerStyle(BgdaMarkerKind.PlayerStart, "Player start", Color.FromRgb(25, 195, 255), 5),
        new ObjectMarkerStyle(BgdaMarkerKind.Prop, "Prop", Color.FromRgb(61, 107, 230), 4),
        new ObjectMarkerStyle(BgdaMarkerKind.Item, "Item", Color.FromRgb(242, 242, 242), 2.5),
        new ObjectMarkerStyle(BgdaMarkerKind.Effect, "Effect (flame, lamp, steam)", Color.FromRgb(255, 138, 31), 1.5, Sphere: true),
        new ObjectMarkerStyle(BgdaMarkerKind.Trap, "Trap", Color.FromRgb(255, 79, 174), 3),
        new ObjectMarkerStyle(BgdaMarkerKind.Mechanism, "Door or mechanism", Color.FromRgb(0, 168, 154), 4),
        new ObjectMarkerStyle(BgdaMarkerKind.Logic, "Game logic", Color.FromRgb(140, 140, 140), 3, SeeThrough: true),
    };

    /// <summary>
    /// The style for <paramref name="kind"/>; null for Unknown (a class the game doesn't create: a yellow cube) and Light (the
    /// character lights are drawn as lights in every mode, so they never need a marker).
    /// </summary>
    public static ObjectMarkerStyle? StyleOf(BgdaMarkerKind kind) => All.FirstOrDefault(s => s.Kind == kind);

    /// <summary>
    /// The marker for <paramref name="kind"/>, standing on the object's position (a sphere floats just above it), or a
    /// yellow cube for Unknown.
    /// </summary>
    public static ModelVisual3D Create(BgdaMarkerKind kind)
    {
        var style = StyleOf(kind);
        if (style == null) return CreateCube(5, YellowCube);

        var color = style.SeeThrough ? Color.FromArgb(150, style.Color.R, style.Color.G, style.Color.B) : style.Color;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var material = new DiffuseMaterial(brush);
        material.Freeze();

        if (style.Sphere)
        {
            return new SphereVisual3D
            {
                Center = new Point3D(0, 0, style.Size),
                Radius = style.Size,
                Material = material,
                BackMaterial = style.SeeThrough ? material : null
            };
        }

        return new BoxVisual3D
        {
            Center = new Point3D(0, 0, style.Size / 2),
            Width = style.Size,
            Length = style.Size,
            Height = style.Size,
            Material = material,
            BackMaterial = style.SeeThrough ? material : null
        };
    }

    /// <summary>A plain cube of <paramref name="size"/> centred on the object's position, as the level view has always drawn them.</summary>
    public static BoxVisual3D CreateCube(double size, Color color) => new()
    {
        Width = size,
        Height = size,
        Length = size,
        Material = new DiffuseMaterial(new SolidColorBrush(color))
    };
}
