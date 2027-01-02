using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.World;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>The light on people in a cutscene's preview, the shade they stand in, and the fires.</summary>
public class CutsceneLightTests
{
    /// <summary>A level's grid of 32 by 32 squares, lit in a pattern, from (-4, -6) on.</summary>
    private static byte[] Grid()
    {
        var world = new byte[0x50 + 4 * 32];
        void Int(int at, int v) => BitConverter.GetBytes(v).CopyTo(world, at);
        Int(0x3C, -4);
        Int(0x40, -6);
        Int(0x44, 32);
        Int(0x48, 32);
        Int(0x4C, 0x50);
        for (var r = 0; r < 32; r++)
        {
            for (var c = 0; c < 32; c++)
            {
                if ((c * 7 + r * 13 + c * r) % 5 >= 2) continue;
                var bit = c % 16 + r % 16 * 16;
                world[0x50 + (c / 16 + r / 16 * 2) * 32 + bit / 8] |= (byte)(1 << bit % 8);
            }
        }

        return world;
    }

    /// <summary>Against the game's own FUN_0014D950 (check_light.py).</summary>
    [TestCase(0, 0, 0.5)]
    [TestCase(5, 7, 0.41493)]
    [TestCase(100, 50, 0.25)]
    [TestCase(-13, -20, 0.30556)]
    [TestCase(141.5, 203.25, 0.46354)]
    [TestCase(-40, -60, 1)]
    [TestCase(300, 200, 0.25)]
    [TestCase(-100, 0, 1)]
    [TestCase(77.7, -3.3, 0.46734)]
    [TestCase(250, 250, 0.46528)]
    public void TheShade_IsAsInTheGame(double x, double y, double lit) => Assert.That(BgdaLitGrid.Read(Grid())!.At(x, y), Is.EqualTo(lit).Within(0.0001));

    [Test]
    public void AGridThatIsntThere_IsNone()
    {
        Assert.That(BgdaLitGrid.Read(new byte[10]), Is.Null);
        Assert.That(BgdaLitGrid.Read(new byte[200]), Is.Null);
        Assert.That(BgdaLitGrid.Read(Grid()[..150]), Is.Null, "cut short");
    }

    private static ObjectData Object(string name, float x, float y, float z, params string[] properties) => new(name, 0, new[] { x, y, z }, properties.ToList());

    [Test]
    public void TheLight_IsTheLevels_AndTheScenesBrightness()
    {
        // the throne room's
        var objects = new List<ObjectData> { Object("charAmbient_Light", 41, 41, 41), Object("charDirectional_Light", 119, 113, 87), Object("charDirectional_LightD", 0.35f, -0.35f, 0.87f) };
        var stage = new CutsceneStage { Objects = objects };
        var (around, direct) = new CutsceneLight(stage, 1).On(new CutscenePoint(0, 0, 0), 0);
        Assert.That(around.R, Is.EqualTo(20 * 0.8 / 128).Within(1e-9));
        Assert.That((direct.R, direct.G, direct.B), Is.EqualTo((59 / 128.0, 56 / 128.0, 43 / 128.0)));
        Assert.That(new CutsceneLight(stage, 1).From.Z, Is.EqualTo(0.87).Within(0.01));

        var bright = new CutsceneLight(stage, 1.7).On(new CutscenePoint(0, 0, 0), 0);
        Assert.That(bright.Around, Is.EqualTo(around), "only what comes from one side is made brighter");
        Assert.That(bright.Direct.R, Is.EqualTo(59 * 1.7 / 128).Within(1e-9));
        Assert.That(new CutsceneLight(stage, 9).On(default, 0).Direct.R, Is.EqualTo(255 / 128.0));

        var shade = new CutsceneLight(stage with { Lit = BgdaLitGrid.Read(Grid()) }, 1).On(new CutscenePoint(100, 50, 0), 0);
        Assert.That(shade.Direct.R, Is.EqualTo(direct.R / 4).Within(1e-9));
        Assert.That(new CutsceneLight(new CutsceneStage(), 1).On(default, 0).Direct.R, Is.EqualTo(68 / 128.0), "what the game begins with");
    }

    [Test]
    public void AFire_LightsWhoStandsByIt()
    {
        var stage = new CutsceneStage { Objects = new List<ObjectData> { Object("charAmbient_Light", 0, 0, 0), Object("Campfire", 100, 0, 0), Object("Torch", 5000, 0, 0), Object("Torch", 60, 0, 0, "hide=1") } };
        var light = new CutsceneLight(stage, 1);
        LightColor At(double x) => light.On(new CutscenePoint(x, 0, 0), 10).Around;

        Assert.That(CutsceneFire.Of(stage), Has.Count.EqualTo(2), "a hidden one doesn't burn");
        Assert.That(At(100).R, Is.EqualTo(200 / 128.0 * 0.4).Within(1e-9));
        Assert.That(At(100).B, Is.EqualTo(50 / 128.0 * 0.4).Within(1e-9), "it is orange");
        Assert.That(At(180).R, Is.LessThan(At(140).R));
        Assert.That(At(290).R, Is.EqualTo(0), "190 units off");
        Assert.That(Enumerable.Range(0, 200).Select(f => light.On(new CutscenePoint(220, 0, 0), f).Around.R).Distinct().Count(), Is.GreaterThan(50), "it flickers");
    }

    [Test]
    public void Flames_RiseAndShrinkAndGoOut()
    {
        var fire = new CutsceneFire(CutsceneFireKind.Campfire, new CutscenePoint(10, 20, 30), 0);
        var flames = fire.Flames(1000).ToList();

        Assert.That(flames, Has.Count.EqualTo(50), "one in each frame, and each lives for 50");
        Assert.That(new CutsceneFire(CutsceneFireKind.Lamp, default, 0).Flames(1000).Count(), Is.EqualTo(200), "an oil lamp lets go of four");
        Assert.That(flames.Min(f => f.Place.Z), Is.InRange(17.9, 20), "12 units below where the fire is, and up to 2 above that");
        Assert.That(flames.Max(f => f.Place.Z), Is.InRange(40, 60));
        Assert.That(flames.Max(f => f.Size), Is.EqualTo(5.86).Within(0.01));
        Assert.That(flames.Min(f => f.Size), Is.InRange(0.97, 1.1));
        foreach (var f in flames) Assert.That(Math.Abs(f.Place.X - 10) + Math.Abs(f.Place.Y - 20), Is.LessThan(20));

        // one of them, a frame later, is where it was going
        var next = fire.Flames(1001).ToList();
        var (now, then) = (flames.Single(f => f.Age == 0.4), next.Single(f => f.Age == 0.42));
        Assert.That(then.Place.Z - now.Place.Z, Is.InRange(0.2, 0.9));
        Assert.That(Math.Abs(then.Place.X - now.Place.X), Is.LessThanOrEqualTo(0.15));
        Assert.That(fire.Flames(1000), Is.EqualTo(flames), "the same whenever it is looked at");
    }

    [Test]
    public void TheFiresPictures_AreInTheExecutable()
    {
        if (BgdaWorldCollisionTests.TestFiles() is var folder && !System.IO.File.Exists(System.IO.Path.Combine(folder, "SLES_506.72"))) Assert.Ignore("Test_files/SLES_506.72 was not found.");
        var executable = System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder, "SLES_506.72"));
        var (width, height, atlas) = CutsceneFire.Picture(executable, CutsceneFire.AtlasAt)!.Value;
        Assert.That((width, height), Is.EqualTo((128, 128)));
        int Texel(int x, int y, int c) => atlas[(y * 128 + x) * 4 + c];
        Assert.That(Texel(15, 15, 2), Is.GreaterThan(Texel(15, 15, 0) + 50), "the flame's middle is yellow, not blue");
        Assert.That(Texel(15, 15, 3), Is.GreaterThan(100));
        Assert.That(Texel(1, 1, 3), Is.LessThan(8), "and its corner is see-through");

        var glow = CutsceneFire.Picture(executable, CutsceneFire.GlowAt)!.Value;
        Assert.That((glow.Width, glow.Height), Is.EqualTo((32, 32)));
        Assert.That(CutsceneFire.Picture(new byte[100], CutsceneFire.AtlasAt), Is.Null);

        byte Middle(double age) => CutsceneFire.LightOf((width, height, atlas), 0, 0, 32, CutsceneFire.ColorAt(age))[(15 * 32 + 15) * 4 + 2];
        Assert.That(Middle(0), Is.GreaterThan(200));
        Assert.That(Middle(0.5), Is.LessThan(Middle(0)));
        Assert.That(Middle(1), Is.EqualTo(0), "it has gone out");
    }
}
