using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>Flying a cutscene's camera to a view, and putting that in its keyframes.</summary>
[TestFixture]
public class CutsceneViewsTests
{
    private const short Camera = CutsceneActions.CameraActor, Scene = CutsceneActions.SceneActor;

    private readonly record struct Key(float Time, short Actor, short Action, int A = 0, int B = 0, int C = 0);

    /// <summary>A cutscene file with one member in its cast and these keyframes.</summary>
    private static EditableCutscene Cut(params Key[] keys)
    {
        const int cast = 0xA0, at = cast + 0x2C;
        var cut = new byte[at + keys.Length * 0x14];
        void Int(int o, int v) => BitConverter.GetBytes(v).CopyTo(cut, o);
        Int(4, at);
        Int(8, keys.Length);
        Int(0xC, cast);
        Int(0x10, 1);
        System.Text.Encoding.ASCII.GetBytes("Karne").CopyTo(cut, cast + 8);
        for (var i = 0; i < keys.Length; i++)
        {
            var o = at + i * 0x14;
            BitConverter.GetBytes(keys[i].Time).CopyTo(cut, o);
            BitConverter.GetBytes(keys[i].Actor).CopyTo(cut, o + 4);
            BitConverter.GetBytes(keys[i].Action).CopyTo(cut, o + 6);
            Int(o + 8, keys[i].A);
            Int(o + 12, keys[i].B);
            Int(o + 16, keys[i].C);
        }

        return EditableCutscene.Load(cut);
    }

    /// <summary>All three of the camera's keyframes at a time.</summary>
    private static Key[] Shot(float time, int x, int turn, int tilt = 1000) =>
        new Key[] { new(time, Camera, 0, x, 20, 90), new(time, Camera, 1, turn), new(time, Camera, 2, tilt) };

    private static Key CutAt(float time) => new(time, Camera, 5);
    private static readonly Key End = new(20, Scene, 1);
    private static readonly CutsceneView Flown = new(new CutscenePoint(-311.4, 250.6, 133), -9000, 2100);

    private static CutscenePoint? Nobody(int member) => null;

    private static void IsFlown(EditableCutscene cut, float time)
    {
        var view = new CutsceneCamera(cut.Keyframes).At(time, Nobody);
        Assert.That(view, Is.EqualTo(Flown with { Place = new CutscenePoint(-311, 251, 133) }), $"at {time}");
    }

    // ───────────────────────────── where it goes ─────────────────────────────

    [Test]
    public void AView_GoesToTheKeyframesOfItsFrame_OrToNewOnes()
    {
        var cut = Cut(Shot(0, 1, 0).Concat(Shot(6.86f, 2, 0)).Append(new Key(9.5f, Camera, 5)).Append(End).ToArray());
        Assert.Multiple(() =>
        {
            // the frame in which the keyframes at 6.86 were done, and the next one
            Assert.That(CutsceneViews.Find(cut, 6.86f), Is.EqualTo(new CutsceneViewSpot(6.86f, true, false, null, -1, -1)));
            Assert.That(CutsceneViews.Find(cut, 6.88f).Time, Is.EqualTo(6.86f));
            Assert.That(CutsceneViews.Find(cut, 6.9f), Is.EqualTo(new CutsceneViewSpot(6.9f, false, false, 6.86f, -1, -1)));

            // a Cut alone: the three get its time exactly, or it wouldn't count for them
            Assert.That(CutsceneViews.Find(cut, 9.502f), Is.EqualTo(new CutsceneViewSpot(9.5f, false, true, 6.86f, -1, -1)));

            // the last frame before it: not so near that the game takes the two for one
            Assert.That(CutsceneViews.Find(cut, 9.492f).Time, Is.EqualTo(9.48f).Within(1e-4));

            // never behind the scene's last keyframe, which would make the scene longer
            Assert.That(CutsceneViews.Find(cut, 20.02f).Time, Is.EqualTo(20f));
        });
    }

    [Test]
    public void AView_BeforeEveryKeyframe_HasNoneEarlier()
    {
        var spot = CutsceneViews.Find(Cut(Shot(3, 1, 0).Append(End).ToArray()), 1);
        Assert.That(spot, Is.EqualTo(new CutsceneViewSpot(1, false, false, null, -1, -1)));
    }

    // ───────────────────────────── storing it ─────────────────────────────

    [Test]
    public void Storing_ChangesTheKeyframesThatAreThere()
    {
        var cut = Cut(Shot(0, 1, 0).Concat(Shot(5, 2, 300)).Append(End).ToArray());
        var stored = CutsceneViews.Store(cut, 5, Flown);

        Assert.That(cut.Keyframes, Has.Count.EqualTo(7));
        Assert.That(stored.Changed, Is.EqualTo(cut.Keyframes.Skip(3).Take(3)));
        Assert.That((stored.HasDirection, stored.Kept), Is.EqualTo((true, 0)));
        IsFlown(EditableCutscene.Load(cut.ToArray()), 5);
        IsFlown(cut, 19);
        Assert.That(new CutsceneCamera(cut.Keyframes).At(0, Nobody).Place.X, Is.EqualTo(1));
    }

    [Test]
    public void Storing_AddsWhatIsMissing_InTimeOrder()
    {
        // only a Position at 5
        var cut = Cut(Shot(0, 1, 0).Append(new Key(5, Camera, 0, 2)).Append(new Key(5, Scene, 0)).Append(End).ToArray());
        CutsceneViews.Store(cut, 5, Flown);
        Assert.That(cut.Keyframes.Select(k => (k.Time, k.Actor, k.Action)), Is.EqualTo(new (float, short, short)[]
        {
            (0, Camera, 0), (0, Camera, 1), (0, Camera, 2), (5, Camera, 0), (5, Scene, 0), (5, Camera, 1), (5, Camera, 2), (20, Scene, 1)
        }));
        IsFlown(cut, 5);

        // and none at all at 2.5
        CutsceneViews.Store(cut, 2.5f, Flown);
        Assert.That(cut.Keyframes, Has.Count.EqualTo(11));
        IsFlown(EditableCutscene.Load(cut.ToArray()), 2.5f);
    }

    [Test]
    public void Storing_InASceneWithoutACamera_GivesItOne()
    {
        var cut = Cut(End);
        CutsceneViews.Store(cut, 0, Flown);
        IsFlown(cut, 0);
        IsFlown(cut, 20);
    }

    [Test]
    public void TheShotsOnEitherSide_StayAsTheyWere_ThoughATrackHasNoKeyframeAtTheirCuts()
    {
        // three shots: 0 to 5, 5 to 10, 10 to 20. The Tilt of the first goes on through them all
        var cut = Cut(Shot(0, 1, 0, 1234).Append(new Key(5, Camera, 0, 2)).Append(new Key(5, Camera, 1, 200)).Append(CutAt(5))
            .Append(new Key(10, Camera, 0, 3)).Append(new Key(10, Camera, 1, 300)).Append(CutAt(10)).Append(End).ToArray());
        var before = new CutsceneCamera(cut.Keyframes);
        var stored = CutsceneViews.Store(cut, 7, Flown);
        var after = new CutsceneCamera(cut.Keyframes);

        Assert.That(stored.Kept, Is.EqualTo(2));
        IsFlown(cut, 7);
        foreach (var time in new[] { 0, 2, 4.9f, 5, 10, 12, 20 }) Assert.That(after.At(time, Nobody), Is.EqualTo(before.At(time, Nobody)), $"at {time}");

        // stored where the shot begins, it needs only the one behind it
        cut = Cut(Shot(0, 1, 0, 1234).Append(CutAt(5)).Append(CutAt(10)).Append(End).ToArray());
        Assert.That(CutsceneViews.Store(cut, 5, Flown).Kept, Is.EqualTo(3));
        IsFlown(cut, 9.9f);
        Assert.That(new CutsceneCamera(cut.Keyframes).At(10, Nobody), Is.EqualTo(new CutsceneView(new CutscenePoint(1, 20, 90), 0, 1234)));
        Assert.That(new CutsceneCamera(cut.Keyframes).At(4.9f, Nobody), Is.EqualTo(new CutsceneView(new CutscenePoint(1, 20, 90), 0, 1234)));
    }

    [Test]
    public void StoringAsACut_JumpsThere_AndLetsTheMoveBeforeItGoOn()
    {
        var keys = Shot(0, 0, 0, 0).Concat(Shot(10, 1000, 10000, 0)).Append(End).ToArray();
        var (glides, jumps) = (Cut(keys), Cut(keys));
        var before = new CutsceneCamera(Cut(keys).Keyframes);

        CutsceneViews.Store(glides, 5, Flown);
        Assert.That(glides.Keyframes.Count(k => k.Action == 5), Is.Zero);

        var stored = CutsceneViews.Store(jumps, 5, Flown, cut: true);
        Assert.That(stored.Kept, Is.EqualTo(2), "the Tilt doesn't move");
        var after = new CutsceneCamera(jumps.Keyframes);
        IsFlown(jumps, 5);

        // it goes from where it went to where it was by then, only easing to a stop there
        var last = 0.0;
        foreach (var time in new[] { 1f, 2.5f, 4, 4.9f })
        {
            Assert.That(after.At(time, Nobody).Place.X, Is.GreaterThan(last), $"at {time}");
            last = after.At(time, Nobody).Place.X;
        }

        Assert.That(after.At(4.98f, Nobody).Place.X, Is.EqualTo(before.At(4.98f, Nobody).Place.X).Within(0.51));

        // with a Cut there already, no other is added
        Assert.That(CutsceneViews.Find(jumps, 5).HasCut);
        var count = jumps.Keyframes.Count;
        CutsceneViews.Store(jumps, 5, Flown, cut: true);
        Assert.That(jumps.Keyframes, Has.Count.EqualTo(count));
    }

    [Test]
    public void ALookAt_SaysWhereTheCameraLooks_SoOnlyThePlaceIsStored()
    {
        var cut = Cut(Shot(0, 1, 0).Append(new Key(2, Camera, 3, 0)).Append(new Key(8, Camera, 3, -1)).Append(End).ToArray());
        Assert.That(CutsceneViews.Find(cut, 1) is { LooksAt: -1, LooksNext: 0 });
        Assert.That(CutsceneViews.Find(cut, 5) is { LooksAt: 0, LooksNext: -1 });
        Assert.That(CutsceneViews.Find(cut, 9) is { LooksAt: -1, LooksNext: -1 });

        var stored = CutsceneViews.Store(cut, 5, Flown);
        Assert.That(stored.HasDirection, Is.False);
        Assert.That(stored.Changed.Single().Description, Is.EqualTo("Position"));
        Assert.That(cut.Keyframes, Has.Count.EqualTo(7));
    }

    /// <summary>In every camera scene of the game that is here, at times all through it: the view is there, and the other shots are as they were.</summary>
    [Test]
    public void InTheGamesOwnScenes_AViewIsStored_AndTheOtherShotsStay()
    {
        var folder = BgdaWorldCollisionTests.TestFiles();
        var scenes = new Dictionary<string, byte[]>();
        foreach (var path in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.GOB") : Array.Empty<string>())
        {
            var gob = new GobFile(EngineVersion.DarkAlliance, path);
            foreach (var (name, lump) in gob.Directory)
            {
                if (!name.EndsWith(".lmp", StringComparison.OrdinalIgnoreCase)) continue;
                lump.EnsureDirectory();
                foreach (var entry in lump.Directory.Keys.Where(e => e.EndsWith(".cut", StringComparison.OrdinalIgnoreCase))) scenes.TryAdd($"{Path.GetFileName(path)} {entry}", lump.GetEntryBytes(entry)!);
            }
        }

        if (scenes.Count == 0) Assert.Ignore("None of the game's GOB files is in Test_files.");
        var tried = 0;
        foreach (var (name, bytes) in scenes)
        {
            if (!EditableCutscene.TryLoad(bytes, out var scene, out _)) continue;
            var before = new CutsceneCamera(scene.Keyframes);
            var cuts = scene.Keyframes.Where(k => k.Actor == Camera && k.Action == 5).Select(k => k.Time).ToList();
            for (var i = 0; i <= 12; i++)
            {
                foreach (var jumps in new[] { false, true })
                {
                    var cut = EditableCutscene.Load(bytes);
                    var spot = CutsceneViews.Find(cut, MathF.Round(scene.Duration * i / 12 * 50) * 0.02f);
                    CutsceneViews.Store(cut, spot.Time, Flown, jumps);
                    cut = EditableCutscene.Load(cut.ToArray());
                    tried++;

                    // while a Look at turns the camera (melt.cut) only the place is stored, and Turn and Tilt are as they were
                    var own = new CutsceneCamera(cut.Keyframes).Own(spot.Time);
                    var there = spot.LooksAt < 0 ? Flown : before.Own(spot.Time);
                    Assert.That(own, Is.EqualTo(there with { Place = new CutscenePoint(-311, 251, 133) }), $"{name} at {spot.Time}");

                    var from = cuts.Where(c => c <= spot.Time).DefaultIfEmpty(0).Max();
                    var to = cuts.Where(c => c > spot.Time).DefaultIfEmpty(float.PositiveInfinity).Min();
                    var after = new CutsceneCamera(cut.Keyframes);
                    for (var time = 0f; time <= scene.Duration; time += 0.1f)
                    {
                        if (time >= from && time < to) continue;
                        var (was, now) = (before.Own(time), after.Own(time));
                        Assert.That(Math.Abs(was.Place.X - now.Place.X) + Math.Abs(was.Place.Y - now.Place.Y) + Math.Abs(was.Place.Z - now.Place.Z), Is.LessThan(0.01), $"{name} at {spot.Time}: place at {time}");
                        Assert.That(Math.Abs((short)(was.Turn - now.Turn)) + Math.Abs(was.Tilt - now.Tilt), Is.LessThan(8), $"{name} at {spot.Time}: direction at {time}");
                    }
                }
            }
        }

        TestContext.WriteLine($"{scenes.Count} scenes, {tried} views");
    }

    // ───────────────────────────── flying ─────────────────────────────

    [Test]
    public void Flying_GoesTheWayItLooks_AndToItsRight()
    {
        // looks along +y; its right is +x
        var flight = new CutsceneFlight(new CutsceneView(new CutscenePoint(0, 0, 0), 0, 0));
        flight.Go(100, 0, 0);
        flight.Go(0, 30, 7);
        Assert.That(flight.View.Place.X, Is.EqualTo(30).Within(0.01));
        Assert.That(flight.View.Place.Y, Is.EqualTo(100).Within(0.01));
        Assert.That(flight.View.Place.Z, Is.EqualTo(7).Within(0.5), "(the game draws its picture a quarter of a degree lower)");

        // a quarter to the right is +x, and then its right is -y
        flight = new CutsceneFlight(new CutsceneView(new CutscenePoint(0, 0, 0), 0, 0));
        flight.Look(90, 30);
        Assert.That(flight.View.TurnDegrees, Is.EqualTo(90).Within(0.01));
        Assert.That(flight.View.TiltDegrees, Is.EqualTo(30).Within(0.01));
        flight.Slide(10, 0);
        Assert.That(flight.View.Place.Y, Is.EqualTo(-10).Within(0.01));
        flight.Go(100, 0, 0);
        Assert.That(flight.View.Place.Z, Is.EqualTo(-50).Within(0.5));
    }

    [Test]
    public void Flying_TurnsAllTheWayRound_AndNeverUpsideDown()
    {
        var flight = new CutsceneFlight(Flown);
        Assert.That(flight.View, Is.EqualTo(Flown), "as it was before it moves");
        for (var i = 0; i < 40; i++) flight.Look(9, 9);
        Assert.That(flight.View.Turn, Is.EqualTo(Flown.Turn).Within(1));
        Assert.That(flight.View.TiltDegrees, Is.EqualTo(88).Within(0.01));
        for (var i = 0; i < 40; i++) flight.Look(0, -9);
        Assert.That(flight.View.TiltDegrees, Is.EqualTo(-88).Within(0.01));
    }

    [TestCase(0.0)]
    [TestCase(90.0)]
    [TestCase(200.0)]
    public void WithoutACamera_ItBeginsInFrontOfSomebody_AndLooksAtThem(double facing)
    {
        var (middle, view) = (new CutscenePoint(500, -300, 36), CutsceneFlight.Before(new CutscenePoint(500, -300, 36), facing).View);
        var (dx, dy, dz) = (middle.X - view.Place.X, middle.Y - view.Place.Y, middle.Z - view.Place.Z);
        var far = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        var look = view.Direction;
        Assert.That((dx * look.X + dy * look.Y + dz * look.Z) / far, Is.GreaterThan(0.9999));
        Assert.That(Math.Cos(facing * Math.PI / 180) * -dx + Math.Sin(facing * Math.PI / 180) * -dy, Is.EqualTo(240).Within(0.1), "before them");
    }
}
