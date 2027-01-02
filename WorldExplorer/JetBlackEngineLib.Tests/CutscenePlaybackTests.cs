using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The cutscene preview: the camera, the people's walk and their movements, the clock that waits for voices, and who is in the scene. The numbers of the
/// camera, the walk and the layers are what the game's own routines gave for the same scenes, run in an emulator (stock SLES_506.72: FUN_00155AF8,
/// FUN_0011CCA8 with FUN_0010DEF0, and FUN_001368D0).
/// </summary>
[TestFixture]
public class CutscenePlaybackTests
{
    private const short Camera = CutsceneActions.CameraActor, Scene = CutsceneActions.SceneActor;

    private readonly record struct Key(float Time, short Actor, short Action, int A = 0, int B = 0, int C = 0);

    private readonly record struct Member(string Name, float X = 0, float Y = 0, float Z = 0, ushort Facing = 0, bool Created = true);

    /// <summary>A cutscene file with this cast and these keyframes.</summary>
    private static EditableCutscene Cut(Member[] cast, params Key[] keys) => Cut(0, "", "", cast, keys);

    private static EditableCutscene Cut(int flags, string subtitles, string narration, Member[] cast, params Key[] keys)
    {
        const int header = 0xA0;
        var at = header + cast.Length * 0x2C;
        var cut = new byte[at + keys.Length * 0x14];
        void Int(int o, int v) => BitConverter.GetBytes(v).CopyTo(cut, o);
        void Float(int o, float v) => BitConverter.GetBytes(v).CopyTo(cut, o);
        void Text(int o, string v) => Encoding.ASCII.GetBytes(v).CopyTo(cut, o);
        Int(0, flags);
        Int(4, at);
        Int(8, keys.Length);
        Int(0xC, header);
        Int(0x10, cast.Length);
        Text(0x20, subtitles);
        Text(0x48, narration);
        for (var i = 0; i < cast.Length; i++)
        {
            var o = header + i * 0x2C;
            Text(o + 8, cast[i].Name);
            Float(o + 0x1C, cast[i].X);
            Float(o + 0x20, cast[i].Y);
            Float(o + 0x24, cast[i].Z);
            BitConverter.GetBytes(cast[i].Facing).CopyTo(cut, o + 0x28);
            cut[o + 0x2B] = cast[i].Created ? (byte)1 : (byte)0;
        }

        for (var i = 0; i < keys.Length; i++)
        {
            var o = at + i * 0x14;
            Float(o, keys[i].Time);
            BitConverter.GetBytes(keys[i].Actor).CopyTo(cut, o + 4);
            BitConverter.GetBytes(keys[i].Action).CopyTo(cut, o + 6);
            Int(o + 8, keys[i].A);
            Int(o + 12, keys[i].B);
            Int(o + 16, keys[i].C);
        }

        return EditableCutscene.Load(cut);
    }

    private static readonly Member[] Nobody = Array.Empty<Member>();

    // ───────────────────────────── the camera ─────────────────────────────

    [Test]
    public void TheCamera_IsWhereTheGamePutsIt()
    {
        // positions, turns (one the short way round) and tilts at times of their own; a smooth stop, a cut, and a look at somebody and away again
        var camera = new CutsceneCamera(Cut(new[] { new Member("Karne", 50, 80) },
            new(0, Camera, 0, 0, 0, 100), new(0, Camera, 1, 16384), new(0, Camera, 2, 3000), new(2, Camera, 0, 200, 50, 150), new(2, Camera, 1, -20000),
            new(3, Camera, 2, 1000), new(4, Camera, 0, 300, -100, 120), new(4, Camera, 4), new(5, Camera, 3, 0), new(6, Camera, 0, 0, 0, 80),
            new(6, Camera, 1, 8192), new(6, Camera, 5), new(7, Camera, 3, -1), new(8, Camera, 0, 100, 100, 90), new(8, Camera, 2, 5000)).Keyframes);

        foreach (var (time, x, y, z, turn, tilt) in new[]
                 {
                     (0f, 0, 0, 100, 16384, 3000), (0.5f, 24.219, 10.156, 107.344, 20456, 2990), (1f, 81.25, 31.25, 123.75, -31598, 3282),
                     (2f, 200, 50, 150, -18002, 3316), (2.5f, 236.719, 19.531, 146.719, -16558, 3241), (3.5f, 291.406, -78.906, 125.156, -12405, 2693),
                     (4f, 300, -100, 120, -10928, 2640), (4.6f, 300, -100, 120, -10059, 2763), (5f, 300, -100, 120, -9875, 2777),
                     (5.5f, 300, -100, 120, -11457, 2818), (5.98f, 300, -100, 120, -14786, 3177), (6f, 0, 0, 80, 7009, 4088),
                     (6.5f, 15.625, 15.625, 81.562, 7711, 4417), (7f, 50, 50, 85, 8192, 4595), (7.5f, 84.375, 84.375, 88.438, 8192, 4891),
                     (8f, 100, 100, 90, 8192, 5000), (9f, 100.0, 100.0, 90.0, 8192, 5000)
                 })
        {
            var view = camera.At(time, member => member == 0 ? new CutscenePoint(50, 80, 36) : null);
            Assert.That(view.Place.X, Is.EqualTo(x).Within(0.01), $"x at {time}");
            Assert.That(view.Place.Y, Is.EqualTo(y).Within(0.01), $"y at {time}");
            Assert.That(view.Place.Z, Is.EqualTo(z).Within(0.01), $"z at {time}");
            Assert.That((int)view.Turn, Is.EqualTo(turn).Within(2), $"turn at {time}");
            Assert.That((int)view.Tilt, Is.EqualTo(tilt).Within(2), $"tilt at {time}");
        }
    }

    [Test]
    public void TheCamera_LooksAlongItsTurn_AndDownItsTilt()
    {
        static CutsceneView View(int turn, int tilt) => new(default, unchecked((short)turn), (short)tilt);

        Assert.That(View(0, 0).Direction.Y, Is.EqualTo(1).Within(0.001), "0 is +y");
        Assert.That(View(0x4000, 0).Direction.X, Is.EqualTo(1).Within(0.001), "a quarter is +x");
        Assert.That(View(0, 0x2000).Direction.Z, Is.LessThan(-0.7), "a tilt is downwards");
        foreach (var view in new[] { View(0, 0), View(5000, 3000), View(-20000, -4000), View(30000, 12000) })
        {
            var (d, u) = (view.Direction, view.Up);
            Assert.That(d.X * u.X + d.Y * u.Y + d.Z * u.Z, Is.EqualTo(0).Within(1e-9));
            Assert.That(u.Z, Is.GreaterThan(0));
        }
    }

    [Test]
    public void ASceneWithoutACameraPlace_SaysSo()
    {
        var play = new CutscenePlayback(Cut(Nobody, new Key(0, Camera, 1, 100), new Key(1, Scene, 1)), new CutsceneStage());

        Assert.That(play.Notes, Has.Some.Contains("no camera Position"));
        Assert.That(play.Frames, Has.Count.EqualTo(51));
    }

    // ───────────────────────────── walking ─────────────────────────────

    [Test]
    public void Karne_WalksAsInTheGame()
    {
        var play = new CutscenePlayback(Cut(new[] { new Member("Karne", Facing: 0x2000) },
            new(0, Camera, 0), new(0.095f, 0, 0, -150, 120), new(6, Scene, 1)), new CutsceneStage { Level = "bthrone" });

        foreach (var (frame, x, y, facing) in new[]
                 {
                     (5, 0, 0, 8192), (6, 0.84, 0.86, 8332), (15, 6.67, 9.86, 12470), (30, 6.39, 27.51, 19634), (60, -16.09, 54.97, 25934),
                     (120, -79.18, 89.39, 28303), (160, -117.62, 106.29, 28549), (239, -117.62, 106.29, 28549)
                 })
        {
            var at = play.Frames[frame].Cast[0];
            Assert.That(at.Place.X, Is.EqualTo(x).Within(0.05), $"x in frame {frame}");
            Assert.That(at.Place.Y, Is.EqualTo(y).Within(0.05), $"y in frame {frame}");
            Assert.That((int)at.Facing, Is.EqualTo(facing).Within(30), $"facing in frame {frame}");
        }
    }

    [Test]
    public void EverybodyStops_TwiceTheirRadiusAway_AndFollowsTheFloor()
    {
        foreach (var name in new[] { "Thief1", "Guard", "BugBear", "Player2", "GhostMale" })
        {
            var play = new CutscenePlayback(Cut(new[] { new Member(name, 0, 0, 50) }, new(0, Camera, 0), new(0, 0, 0, 300), new(15, Scene, 1)),
                new CutsceneStage { Floor = (x, _, _, _) => 50 + x / 10 });
            var (character, end) = (play.Cast[0].Character!, play.Frames[^1].Cast[0].Place);

            Assert.That(300 - end.X, Is.LessThan(character.Stops).And.GreaterThan(character.Stops - character.Speed / 50 - 0.01), name);
            Assert.That(end.Z, Is.EqualTo(50 + end.X / 10).Within(0.01), name);
        }
    }

    [Test]
    public void SomeClassesDontWalk_AndItSaysSo()
    {
        var play = new CutscenePlayback(Cut(new[] { new Member("Dragon", 10, 20, 30) }, new(0, Camera, 0), new(0, 0, 0, 300), new(2, Scene, 1)), new CutsceneStage());

        Assert.That(play.Frames[^1].Cast[0].Place, Is.EqualTo(new CutscenePoint(10, 20, 30)));
        Assert.That(play.Notes, Has.Some.Contains("Dragon doesn't go where a Move to says"));
    }

    [Test]
    public void TheLevelDecidesWhichKarne()
    {
        Assert.That(CutsceneCharacters.Find("Karne", "CUTTOWN")!.Archive, Is.EqualTo("tkarne.lmp"));
        Assert.That(CutsceneCharacters.Find("Karne", "bthrone")!.Archive, Is.EqualTo("karne.lmp"));
        Assert.That(CutsceneCharacters.Find("Karne")!.Archive, Is.EqualTo("karne.lmp"));
        Assert.That(CutsceneCharacters.Find("RollDoor"), Is.Null);
        Assert.That(CutsceneCharacters.Find("Karne")!.MovementAt(4), Is.EqualTo("krn_idle1.anm"));
        Assert.That(CutsceneCharacters.All.Select(c => c.Name), Is.Unique);
        foreach (var c in CutsceneCharacters.All)
        {
            Assert.That(BgdaObjectClasses.Find(c.Name), Is.Not.Null, c.Name);
            Assert.That(c.Model, Does.EndWith(".vif"), c.Name);
        }
    }

    // ───────────────────────────── movements ─────────────────────────────

    /// <summary>A movement of one bone that is at (frame, 0, 0) in every frame, and never turns.</summary>
    private static BgdaAnimation Movement(int frames) => new(new[] { 0 }, new[] { new BgdaAnimation.Place(0, 0, 0) },
        Enumerable.Range(0, frames + 1).Select(f => new[] { new BgdaAnimation.Pose(new BgdaAnimation.Place(f, 0, 0), BgdaAnimation.Turn.None) }).ToList());

    private static string Text(AnimationLayers layers) => string.Join(" | ", layers.Showing().Select(l => FormattableString.Invariant($"{l.Movement.Frames}@{l.Frame:0.0}x{l.Weight:0.00}")));

    [Test]
    public void AMovementPlayedOnce_ComesInAndGoesOutAgain()
    {
        var layers = new AnimationLayers();
        layers.Set(Movement(600), AnimationLayers.Ways.Loop);
        layers.PushOnce(Movement(60), 0.2f, 0.2f);

        layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("60@1.2x0.10 | 600@1.2x1.00"));
        for (var i = 1; i < 20; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("60@24.0x1.00"));
        for (var i = 20; i < 35; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("60@42.0x0.50 | 600@42.0x1.00"), "it is gone a fifth of a second before its end, and begins to go a fifth before that");
        for (var i = 35; i < 41; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("600@49.2x1.00"));
        Assert.That(layers.Count, Is.EqualTo(1));
    }

    [Test]
    public void AGesture_TakesThePlaceOfWhatWasPlayed_AndThenTheMainMovementGoesOn()
    {
        var layers = new AnimationLayers();
        layers.Set(Movement(600), AnimationLayers.Ways.Loop);
        layers.Push(Movement(35), AnimationLayers.Ways.Hold | AnimationLayers.Ways.Replace, 0.3f);
        layers.Queue(layers.Main!, AnimationLayers.Ways.Loop | AnimationLayers.Ways.Replace);

        for (var i = 0; i < 10; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("35@12.0x0.67 | 600@12.0x1.00"));
        for (var i = 10; i < 29; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("35@34.8x1.00"));
        layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("600@1.0x1.00"), "at once, without going over");
        Assert.That(layers.Count, Is.EqualTo(1));
    }

    [Test]
    public void AMovementThatHolds_StaysAtItsLastFrame_AndOneThatLoopsGoesRound()
    {
        var layers = new AnimationLayers();
        layers.Set(Movement(10), AnimationLayers.Ways.Loop);
        for (var i = 0; i < 9; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("10@0.8x1.00"));

        layers.Push(Movement(12), AnimationLayers.Ways.Hold, 0);
        for (var i = 0; i < 30; i++) layers.Advance();
        Assert.That(Text(layers), Is.EqualTo("12@12.0x1.00"));
        Assert.That(layers.Count, Is.EqualTo(2), "what is below it stays, for when something else goes over it");
    }

    [Test]
    public void APose_IsBetweenItsFrames_AndBetweenItsLayers()
    {
        var pose = AnimationLayers.World(new[] { new AnimationLayer(Movement(10), 2.5f, 0.25f), new AnimationLayer(Movement(30), 20, 1) })!;

        Assert.That(pose[0].Place.X, Is.EqualTo(2.5 * 0.25 + 20 * 0.75).Within(1e-6));
        Assert.That(AnimationLayers.World(Array.Empty<AnimationLayer>()), Is.Null);
    }

    // ───────────────────────────── voices, subtitles, and the clock ─────────────────────────────

    /// <summary>A level's voices, a second and a half each (20,480 bytes are 35,840 samples of 23,977 a second, 1.49 s, in ten pieces).</summary>
    private static VoiceList Voices(params string[] names)
    {
        var list = VoiceList.Empty();
        foreach (var name in names) list.Add(name, 20480);
        return list;
    }

    [Test]
    public void TheClockWaitsForAVoice_WhileTheCastGoesOn()
    {
        var cut = Cut(0, "", "b.vag", new[] { new Member("Thief1") }, new(0, Camera, 0), new(0, 0, 0, 1000), new(1, Scene, 2), new(1.5f, Scene, 3),
            new(2, Scene, 2), new(2, Scene, 3), new(3, Scene, 1));
        var play = new CutscenePlayback(cut, new CutsceneStage { Voices = Voices("a.vag", "b.vag", "c.vag") });
        const int length = 73; // the last of its ten pieces has gone to the sound chip: 5 frames until the first does, and 7.47 for each of the other nine

        Assert.That(play.Frames.First(f => f.Voice >= 0).Voice, Is.EqualTo(1), "the header's narration comes first");
        Assert.That(play.FrameOf(3) - play.FrameOf(2), Is.EqualTo(length));
        Assert.That(play.FrameOf(5) - play.FrameOf(4), Is.EqualTo(length));
        Assert.That(play.Frames[play.FrameOf(4)].Voice, Is.EqualTo(2), "then the one after it");
        Assert.That(play.Frames[play.FrameOf(3)].Time, Is.EqualTo(1.5f).Within(0.021f));
        Assert.That(play.Frames.Count(f => f.Waits), Is.EqualTo(2 * length - 25).Within(2));
        var (from, to) = (play.Frames[play.FrameOf(4) + 10].Cast[0].Place.X, play.Frames[play.FrameOf(4) + 60].Cast[0].Place.X);
        Assert.That(to - from, Is.EqualTo(120).Within(0.5), "120 units in a second, with the clock standing still");

        var silent = new CutscenePlayback(cut, new CutsceneStage());
        Assert.That(silent.Frames, Has.Count.EqualTo(151).Within(1), "without the level's voices there is nothing to wait for");
    }

    [Test]
    public void ALine_IsHeardTwoPiecesAfterItIsAskedFor_AndTheNextOneTakesItsPlace()
    {
        var cut = Cut(0, "", "b.vag", Nobody, new(0, Camera, 0), new(1, Scene, 2), new(1.5f, Scene, 2), new(3, Scene, 1));
        var play = new CutscenePlayback(cut, new CutsceneStage { Voices = Voices("a.vag", "b.vag", "c.vag") });

        Assert.That(play.Sounds.Select(s => s.Name), Is.EqualTo(new[] { "b.vag", "c.vag" }));
        Assert.That(play.Sounds[0].From, Is.EqualTo(1 + 5 / 50.0 + 2048 / 16 * 28 / 23976.5625).Within(0.021));
        Assert.That(play.Sounds[0].To, Is.EqualTo(play.Sounds[1].From));
        Assert.That(play.Sounds[1].To, Is.EqualTo(double.PositiveInfinity));
        Assert.That(play.Sounds.All(s => s is { Kind: CutsceneSoundKind.Voice, Left: 1, Right: 1, Pitch: 1 }));
    }

    [Test]
    public void TheMusic_GoesOnToTheNextPart_AndKeepsTheAmbienceAway()
    {
        var voices = Voices("a.vag", "m1_l.vag", "m2_l.vag", "drip_l.vag", "drop_l.vag", "once_l.vag");
        var ambience = new[]
        {
            new AmbientGroup("drips", 1, 2, 154, 5, new[] { "drip_l.vag", "drop_l.vag" }), new AmbientGroup("one", 1, 2, 154, 5, new[] { "once_l.vag" })
        };
        EditableCutscene With(params Key[] keys)
        {
            var cut = Cut(0, "", "", Nobody, keys);
            cut.SetText(CutsceneText.Music, "m1_l.vag");
            return cut;
        }

        var stage = new CutsceneStage { Voices = voices, Ambience = ambience };
        var play = new CutscenePlayback(With(new(0, Camera, 0), new(1, Scene, 7), new(4, Scene, 7), new(20, Scene, 1)), stage);
        Assert.That(play.Sounds.Select(s => (s.Kind, s.Name)), Is.EqualTo(new[] { (CutsceneSoundKind.Music, "m1_l.vag"), (CutsceneSoundKind.Music, "m2_l.vag") }));
        Assert.That(play.Sounds[0].To, Is.EqualTo(play.Sounds[1].From));
        Assert.That(play.Sounds[0].Left, Is.EqualTo(0.78125));

        var quiet = new CutscenePlayback(With(new(0, Camera, 0), new(20, Scene, 1)), stage);
        Assert.That(quiet.Sounds, Has.Count.GreaterThan(3), "every second or two, when the last one is over");
        Assert.That(quiet.Sounds.All(s => s is { Kind: CutsceneSoundKind.Ambience, Left: > 0.55 and <= 1 }));
        Assert.That(quiet.Sounds.Count(s => s.Name == "once_l.vag"), Is.EqualTo(1), "the game never comes back to the only clip of a group");
        for (var i = 1; i < quiet.Sounds.Count; i++) Assert.That(quiet.Sounds[i].From - quiet.Sounds[i - 1].From, Is.GreaterThan(20480 / 32 * 28 / 23976.5625 - 0.2), "one at a time");
        Assert.That(new CutscenePlayback(With(new(0, Camera, 0), new(20, Scene, 1)), stage).Sounds, Is.EqualTo(quiet.Sounds), "the same each time it is worked out");
    }

    /// <summary>Against the game's own FUN_001F3B98, for a camera at (100, 200, 50) whose right is (0.6, -0.8, 0).</summary>
    [TestCase(100, 200, 50, 1, 1)]
    [TestCase(300, 100, 50, 0.7619, 1.2381)]
    [TestCase(-200, 500, 20, 1.2959, 0.4320)]
    [TestCase(700, 300, 60, 0.3217, 0.6434)]
    [TestCase(1000, 1000, 0, 0, 0)]
    public void ASound_IsAsLoudAsInTheGame(double x, double y, double z, double left, double right)
    {
        var view = new CutsceneView(new CutscenePoint(100, 200, 50), (short)Math.Round(Math.Atan2(0.8, 0.6) * 32768 / Math.PI), 0);
        var heard = CutsceneSounds.HeardAt(view, new CutscenePoint(x, y, z), 0.5);
        Assert.That(heard.Left, Is.EqualTo(left / 2).Within(0.0005));
        Assert.That(heard.Right, Is.EqualTo(right / 2).Within(0.0005));
    }

    [TestCase("tavern2", "fs_boot_wd")]
    [TestCase("crypt1", "fs_boot_dirt")]
    [TestCase("burneye1", "fs_boot_dirt")]
    [TestCase("burneye3", "fs_boot_snow")]
    [TestCase("icecave2", "fs_boot_ice")]
    [TestCase("bthrone", "fs_boot_stone")]
    public void Steps_SoundLikeTheLevelsFloor(string level, string step) => Assert.That(CutsceneSounds.StepOf(level), Is.EqualTo(step));

    [Test]
    public void Subtitles_AreTheHeadersAndThoseAfterIt()
    {
        var all = CutsceneSubtitles.Create();
        foreach (var key in new[] { "other", "first", "second" }) all.Subtitles.Add(new CutsceneSubtitle(key, key + "!"));
        var play = new CutscenePlayback(Cut(0, "first", "", Nobody, new(0, Camera, 0), new(1, Scene, 0), new(2, Scene, 0), new(3, Scene, 1), new(4, Scene, 0),
            new(5, Scene, 6)), new CutsceneStage { Subtitles = all });

        int At(double seconds) => play.Frames[(int)(seconds * 50)].Subtitle;
        Assert.That(new[] { At(0.5), At(1.5), At(2.5), At(3.5), At(4.5) }, Is.EqualTo(new[] { -1, 1, 2, -1, 2 }), "at the end of the file the last one stays");
    }

    [Test]
    public void AfterAChange_ItShowsTheSameMoment()
    {
        Key[] keys = { new(0, Camera, 0), new(1, Scene, 2), new(1.5f, Scene, 3), new(3, Scene, 1) };
        var stage = new CutsceneStage { Voices = Voices("a.vag") };
        var before = new CutscenePlayback(Cut(0, "", "a.vag", Nobody, keys), stage);
        var after = new CutscenePlayback(Cut(0, "", "a.vag", Nobody, keys.Prepend(new Key(0, Camera, 2, 50)).ToArray()), stage);

        foreach (var frame in new[] { 0, 30, 80, 100, 140, before.Frames.Count - 1 }) Assert.That(after.FrameLike(before, frame), Is.EqualTo(frame));
        var shorter = new CutscenePlayback(Cut(Nobody, new Key(0, Camera, 0), new Key(1, Scene, 1)), stage);
        Assert.That(shorter.FrameLike(before, before.Frames.Count - 1), Is.EqualTo(shorter.Frames.Count - 1));
    }

    // ───────────────────────────── who is there ─────────────────────────────

    [Test]
    public void SomebodyOfTheLevel_IsTheObjectThatStandsThere()
    {
        ObjectData Object(string name, float x, float y, int facing, params string[] properties) =>
            new(name, unchecked((short)facing), new[] { x, y, 7 }, properties.ToList());
        var bugbear = Object("BugBear", 105, 200, 0x8000);
        var objects = new List<ObjectData>
        {
            bugbear, Object("Kobold", 400, 400, 0), Object("Barrel", 10, 0, 0x4000), Object("Kobold", 500, 0, 0, "hide=1"), Object("Campfire", 0, 50, 0),
            Object("UserParamProp", 1, 2, 0, "lump=tman2.lmp", "model=barpatron.vif", "texture=barpatron.tex", "animMask=8203"), Object("CemetaryWall", 0, 0, 0x4000)
        };
        var stage = new CutsceneStage { Level = "tavern", Objects = objects };
        Member[] cast = { new("BugBear", 100, 200, 0, 5, false), new("Karne", 1, 1), new("Fayed", 900, 900, 0, 0, false) };
        var cut = Cut(cast, new Key(0, Camera, 0), new Key(0.5f, 1, 7), new Key(1, Scene, 1));
        var play = new CutscenePlayback(cut, stage);

        Assert.That(play.Cast[0].Taken, Is.SameAs(bugbear));
        Assert.That(play.Frames[0].Cast[0].Place, Is.EqualTo(new CutscenePoint(105, 200, 7)), "where the object is, not where the cast says");
        Assert.That(play.Frames[0].Cast[0].Facing, Is.EqualTo(0x8000));
        Assert.That(play.Notes, Has.Some.Contains("Fayed is taken from the level"));
        Assert.That(play.Frames[10].Cast[1].Shown, Is.True);
        Assert.That(play.Frames[30].Cast[1].Shown, Is.False, "put away by a keyframe");

        var others = CutscenePlayback.Others(cut, stage);
        Assert.That(others.Select(o => o.Member.Name), Is.EqualTo(new[] { "Kobold", "Barrel", "UserParamProp", "CemetaryWall" }));
        Assert.That(others[2].Member.Model, Is.EqualTo(new BgdaObjectModel("tman2.lmp", "barpatron.vif", "barpatron.tex")));
        Assert.That(others[2].Member.Options, Is.EqualTo(8203));
        Assert.That(others.Select(o => o.Member.DrawnTurn(o.Placing.Facing)), Is.EqualTo(new[] { 90.0, 180, 90, 90 }), "scenery is drawn as it faces, the rest a quarter more");
        cut.SetOption(CutsceneOptions.OthersAway, true);
        Assert.That(CutscenePlayback.Others(cut, stage).Select(o => o.Member.Name), Has.None.EqualTo("Kobold"));
        Assert.That(CutsceneFire.Of(stage).Single().Place, Is.EqualTo(new CutscenePoint(0, 50, 7)));
    }

    [Test]
    public void ARoundDoor_RollsOutOfTheWay()
    {
        var cut = Cut(new[] { new Member("RollDoor", 100, 200, 0, 0x4000) }, new(0, Camera, 0), new(1, 0, 3), new(4.5f, Scene, 1));
        var play = new CutscenePlayback(cut, new CutsceneStage());
        CutscenePlacing At(int frame) => play.Frames[frame].Cast[0];

        Assert.That(play.Notes.Any(n => n.Contains("Event 3")), Is.False, "it is shown");
        Assert.That((At(50).Place, At(50).Rolled), Is.EqualTo((new CutscenePoint(100, 200, 0), 0.0)));
        Assert.That(At(100).Place.X, Is.EqualTo(100 + 0.01 * 49 * 48 / 2).Within(0.6), "faster and faster, to the side");
        Assert.That(At(100).Place.Y, Is.EqualTo(200).Within(0.01));
        Assert.That(At(200).Place.X, Is.EqualTo(100 + 0.01 * 126 * 125 / 2).Within(0.1), "and then it stands still");
        Assert.That(At(200).Rolled, Is.InRange(-87, -85));
        Assert.That(At(220), Is.EqualTo(At(200)));
    }

    [Test]
    public void TheViewDistance_IsTheScenes()
    {
        var play = new CutscenePlayback(Cut(Nobody, new(0, Camera, 0), new(1, Camera, 6, 77), new(2, Scene, 1)), new CutsceneStage());
        Assert.That((play.Frames[10].Far, play.Frames[60].Far), Is.EqualTo((3000.0, 924.0)));
    }

    // ───────────────────────────── the game's own scenes ─────────────────────────────

    private static string? File(string name)
    {
        var path = Path.Combine(BgdaWorldCollisionTests.TestFiles(), name);
        return System.IO.File.Exists(path) ? path : null;
    }

    private static (CutsceneStage Stage, EditableCutscene Cut) Stock(string gobName, string cut)
    {
        if (File(gobName) is not { } path) Assert.Ignore($"Test_files/{gobName} was not found.");
        var gob = new GobFile(EngineVersion.DarkAlliance, File(gobName)!);
        var level = gob.Directory.Values.First(l =>
        {
            l.EnsureDirectory();
            return l.Directory.ContainsKey("objects.ob");
        });
        var files = new CutsceneFiles(name =>
        {
            if (gob.Directory.TryGetValue(name, out var inGob)) return inGob;
            if (File(name.ToUpperInvariant()) is not { } at) return null;
            var bytes = System.IO.File.ReadAllBytes(at);
            return new LmpFile(EngineVersion.DarkAlliance, name, bytes, 0, bytes.Length);
        });
        return (CutsceneStage.Of(level, files), EditableCutscene.Load(level.GetEntryBytes(cut)!));
    }

    [TestCase("CUTTOWN.GOB", "intro.cut", 111.0)]
    [TestCase("BTHRONE.GOB", "karne1.cut", 97.5)]
    [TestCase("SEWER1.GOB", "bugbear.cut", 18.1)]
    [TestCase("CRYPT2.GOB", "orbroom.cut", 15.4)]
    public void TheGamesScenes_PlayToTheirEnd(string gob, string cut, double seconds)
    {
        var (stage, scene) = Stock(gob, cut);
        var play = new CutscenePlayback(scene, stage);

        Assert.That(play.Seconds, Is.EqualTo(seconds).Within(0.1));
        Assert.That(play.Frames[^1].Time, Is.EqualTo(scene.Duration).Within(0.03));
        for (var i = 1; i < scene.Keyframes.Count; i++) Assert.That(play.FrameOf(i), Is.GreaterThanOrEqualTo(play.FrameOf(i - 1)));
        foreach (var moment in play.Frames) Assert.That(double.IsFinite(moment.View.Place.X + moment.View.Place.Y + moment.View.Place.Z), Is.True);
    }

    [Test]
    public void TheIntro_IsSpokenByThoseWhoseLinesTheyAre()
    {
        var (stage, scene) = Stock("CUTTOWN.GOB", "intro.cut");
        var play = new CutscenePlayback(scene, stage);
        var heard = play.Frames.Where(f => f.Voice >= 0).Select(f => stage.Voices!.Clips[f.Voice].Name).Distinct().ToList();

        Assert.That(heard.Take(5), Is.EqualTo(new[] { "nar_bushwacked.vag", "tf1_01a.vag", "karn04a.vag", "cw1_01.vag", "tf1_01b.vag" }));
        Assert.That(heard, Has.Count.EqualTo(15));
        var said = play.Frames.Where(f => f.Subtitle >= 0).Select(f => stage.Subtitles!.Subtitles[f.Subtitle].Key).Distinct().ToList();
        Assert.That(said[0], Is.EqualTo("introcut_text1"));
        Assert.That(said, Has.Count.EqualTo(14));
    }

    [Test]
    public void TheIntro_SoundsLikeWhatHappens()
    {
        foreach (var name in new[] { "FX.LMP", "THIEF1.LMP", "THIEF2.LMP", "HUMAN.LMP" })
        {
            if (File(name) == null) Assert.Ignore($"Test_files/{name} was not found.");
        }

        var (stage, scene) = Stock("CUTTOWN.GOB", "intro.cut");
        var play = new CutscenePlayback(scene, stage);
        double At(string name) => play.Sounds.First(s => s.Name.StartsWith(name, StringComparison.Ordinal)).From;

        Assert.That(play.Sounds.Where(s => s.Kind == CutsceneSoundKind.Music).Select(s => s.Name), Is.EqualTo(new[]
            { "mx_cs_mugging_01_l.vag", "mx_cs_mugging_02_l.vag", "mx_cs_mugging_03_l.vag" }));
        Assert.That(At("swshmedium"), Is.EqualTo(34.4).Within(0.1), "a thief swings his club, as the narration ends");
        Assert.That(At("hitfleshbludg") - At("swshmedium"), Is.InRange(0.02, 0.2), "and hits");
        Assert.That(At("arch_dha_death2a") - At("hitfleshbludg"), Is.InRange(0.1, 0.8), "the hero cries out");
        Assert.That(play.Sounds.Count(s => s.Name.StartsWith("fs_ston", StringComparison.Ordinal)), Is.InRange(25, 45), "the others' steps; a hero's walk has none");
        foreach (var sound in play.Sounds.Where(s => s.Kind == CutsceneSoundKind.Movement))
            Assert.That(stage.Files.Bytes(sound.Archive!, sound.Name + (sound.Name.EndsWith(".vag", StringComparison.Ordinal) ? "" : ".vag")) ?? stage.Files.Bytes("fx.lmp", sound.Name),
                Is.Not.Null, sound.Name);
    }

    [Test]
    public void ThoseWhoseArchivesAreMissing_AreSaidInOneLine()
    {
        var files = new CutsceneFiles(name => name == "chest.lmp" ? new LmpFile(EngineVersion.DarkAlliance, name, new byte[4], 0, 4) : null);
        static CutsceneMember Member(string name, string? archive) => new(0, name, null, archive == null ? null : new BgdaObjectModel(archive, "a.vif", "a.tex"), null);
        Assert.That(CutsceneModels.MissingNote(new[] { Member("Chest", "chest.lmp"), Member("Torch", null) }, files), Is.Null);
        Assert.That(CutsceneModels.MissingNote(new[] { Member("Karne", "tkarne.lmp"), Member("Chest", "chest.lmp") }, files),
            Is.EqualTo("TKARNE.LMP is neither in the level nor in the game's data folder (Settings), so Karne isn't shown."));
        var guards = new[] { Member("NPCGuard1", "watchmen.lmp"), Member("NPCGuard2", "watchmen.lmp"), Member("Cat", "cat.lmp"), Member("Cat", "cat.lmp") };
        Assert.That(CutsceneModels.MissingNote(guards, files),
            Is.EqualTo("WATCHMEN.LMP and CAT.LMP are neither in the level nor in the game's data folder (Settings), so NPCGuard1, NPCGuard2 and Cat aren't shown."));
        var many = Enumerable.Range(0, 9).Select(i => Member($"M{i}", $"m{i}.lmp"));
        Assert.That(CutsceneModels.MissingNote(many, files), Does.Contain("M5.LMP and 3 others are neither"));
    }

    [Test]
    public void EverybodyInTheScenes_HasTheirModelAndMovements()
    {
        foreach (var name in new[] { "KARNE.LMP", "TKARNE.LMP", "THIEF1.LMP", "THIEF2.LMP", "WATCHMEN.LMP", "HUMAN.LMP" })
        {
            if (File(name) == null) Assert.Ignore($"Test_files/{name} was not found.");
        }

        var (stage, scene) = Stock("CUTTOWN.GOB", "intro.cut");
        var play = new CutscenePlayback(scene, stage);
        Assert.That(play.Notes, Is.Empty);
        foreach (var member in play.Cast)
        {
            var parts = CutsceneModels.Of(member, stage.Files, null, out var problem);
            Assert.That(problem, Is.Null);
            Assert.That(parts, Is.Not.Empty);

            // in every frame each of them is as big as somebody: a wrong bone or a wrong rest place would tear them apart
            foreach (var frame in new[] { 0, 1000, 1750, 3000, 4500 })
            {
                var placing = play.Frames[frame].Cast[member.Index];
                var pose = AnimationLayers.World(placing.Movements);
                var (places, normals) = parts[0].Model.Pose(pose, placing.Movements[0].Movement.Rest);
                for (var axis = 0; axis < 3; axis++)
                {
                    var along = Enumerable.Range(0, places.Length / 3).Select(i => places[3 * i + axis]).ToList();
                    Assert.That(along.Max() - along.Min(), Is.InRange(5, 130), $"{member.Name}, frame {frame}, axis {axis}");
                }

                var facing = Math.Sqrt(normals[0] * normals[0] + normals[1] * normals[1] + normals[2] * normals[2]);
                Assert.That(facing, Is.EqualTo(1).Within(0.15));
            }
        }
    }

    [Test]
    public void EveryCharacterWhoseArchiveIsThere_CanBeDrawnAndMoved()
    {
        var files = new CutsceneFiles(name => File(name.ToUpperInvariant()) is { } at && System.IO.File.ReadAllBytes(at) is var bytes
            ? new LmpFile(EngineVersion.DarkAlliance, name, bytes, 0, bytes.Length) : null);
        var seen = 0;
        foreach (var c in CutsceneCharacters.All.Where(c => files.Archive(c.Archive) != null))
        {
            seen++;
            var parts = CutsceneModels.Of(new CutsceneMember(0, c.Name, c, new BgdaObjectModel(c.Archive, c.Model, c.Texture), null), files, null, out var problem);
            Assert.That(problem, Is.Null, c.Name);
            Assert.That(parts, Is.Not.Empty, c.Name);
            Assert.That(files.Movement(c.Archive, c.Stand), Is.Not.Null, $"{c.Name} stands with {c.Stand}");
        }

        if (seen == 0) Assert.Ignore("None of the characters' archives is in Test_files.");
    }
}
