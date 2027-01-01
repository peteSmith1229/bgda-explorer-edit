// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutscenePlayback.cs
//
// A cutscene played from its first frame to its last, as the game does it (FUN_00157E60 is its clock, FUN_00155528 does what a keyframe says): where
// everybody is in every one of the 50 frames a second, which movements they are in, where the camera is, and which subtitle shows.
//
// A frame: everybody goes on first (they turn, walk a step and go on with their movements), then the keyframes whose time has come are done, then the
// camera is put where it is at that time. "Wait for the voice line" stops the clock while a line is heard, and a Gesture stops it until its line has
// begun; everybody goes on all the same. So a scene takes longer than its last keyframe says, and the times of the two aren't the same.
//
// Left out: getting round what is in the way, the heads that turn by themselves, and keeping a talking movement in step with its voice.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>What a cutscene is played with: the level it is in, and the files of the people in it. Everything can be left out.</summary>
public sealed record CutsceneStage
{
    /// <summary>The level's name ("bthrone").</summary>
    public string Level { get; init; } = "";

    /// <summary>The level's objects: a cast member that is "in the level" is one of them.</summary>
    public IReadOnlyList<ObjectData>? Objects { get; init; }

    public CutsceneFiles Files { get; init; } = new(_ => null);

    /// <summary>The floor under a place (x, y, z and how wide who stands there is), or null where there is none.</summary>
    public Func<double, double, double, double, double?>? Floor { get; init; }

    /// <summary>The level's list of voices, for how long each line is.</summary>
    public VoiceList? Voices { get; init; }

    public CutsceneSubtitles? Subtitles { get; init; }

    /// <summary>The heroes of players 1, 2 and 3: 0 the human, 1 the elf, 2 the dwarf.</summary>
    public IReadOnlyList<int> Heroes { get; init; } = new[] { 0, 1, 2 };

    /// <summary>
    /// The stage a level gives: its objects, its floor, its English voices and its English subtitles, each as far as it can be read.
    /// </summary>
    /// <param name="level">The level's own archive ("bthrone.lmp"), with the changes made to it.</param>
    public static CutsceneStage Of(LmpFile level, CutsceneFiles files)
    {
        level.EnsureDirectory();
        var names = level.EffectiveEntryNames();
        T? Read<T>(string? name, Func<byte[], T> read) where T : class
        {
            try
            {
                return name != null && level.GetEntryBytes(name) is { Length: > 0 } bytes ? read(bytes) : null;
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException)
            {
                return null; // a file that can't be read is left out
            }
        }

        string? Named(Func<string, bool> where) => names.FirstOrDefault(where);
        var world = Read(Named(n => n.EndsWith(".world", StringComparison.OrdinalIgnoreCase)), BgdaWorldParts.Read);
        return new CutsceneStage
        {
            Level = Path.GetFileNameWithoutExtension(level.Name), Files = files,
            Objects = Read(Named(n => n.Equals("objects.ob", StringComparison.OrdinalIgnoreCase)), b => ObDecoder.Decode(b, 0, b.Length)),
            Floor = world == null ? null : (x, y, z, radius) => world.Floor(x, y, z, radius) is var floor && floor > BgdaWorldParts.NoFloorHere ? floor : null,
            Voices = Read(Named(n => n == VoiceList.Languages[0].Entry), VoiceList.Read),
            Subtitles = Read(Named(n => n.Contains("_cut", StringComparison.Ordinal) && n.EndsWith(".uni", StringComparison.Ordinal) && CutsceneSubtitles.LanguageOf(n) == "English"),
                CutsceneSubtitles.Read)
        };
    }
}

/// <summary>Somebody, or something, in a cutscene that plays.</summary>
/// <param name="Index">Their place in the cast.</param>
/// <param name="Name">Their class. For one taken from the level it is the object's own, which can be another than the cast says.</param>
/// <param name="Character">How the game makes them, or null for a thing and for one that isn't there.</param>
/// <param name="Model">What they are drawn with, or null for nothing.</param>
/// <param name="Taken">The object of the level they are, if they are one.</param>
public sealed record CutsceneMember(int Index, string Name, CutsceneCharacter? Character, BgdaObjectModel? Model, ObjectData? Taken)
{
    /// <summary>How many times the size of its model it is drawn. A mini beholder says so itself (<c>scale=</c>, in hundredths of Xantam).</summary>
    public double Scale => (Character?.Scale ?? 1) *
        (Name == LevelObjects.BeholderClass && Taken?.GetProperty("scale") is { } scale && LevelObjects.Atoi(scale) is > 0 and var of100 ? of100 / 100.0 : 1);

    /// <summary>The options of its model it is drawn with.</summary>
    public uint Options => Name == LevelObjects.ModelPropClass ? unchecked((uint)LevelObjects.Atoi(Taken?.GetProperty("animMask") ?? "0")) : Character?.Options ?? 0;

    /// <summary>
    /// How far round its model is drawn, in degrees anticlockwise seen from above. People and most things are made looking down -y and are turned a
    /// quarter more than they face; scenery and doors aren't, and a few things don't turn at all.
    /// </summary>
    public double DrawnTurn(ushort facing) =>
        (Unturning.Contains(Name) ? 0 : facing * 360.0 / 65536) + (Character == null && AsTheyFace.Contains(Name) ? 0 : 90);

    private static readonly HashSet<string> AsTheyFace = new(StringComparer.Ordinal)
    {
        "RollDoor", "Lever", "SaveCrystal", "Flag", "OnyxFlag1a", "OnyxFlag2a", "OnyxFlag3a", "OnyxFlag3b", "Bogtree", "Tree", "Hardwood", "EverSnw", "EverGrn",
        "CemetaryBlock", "CemetaryCorner", "CemetaryGate", "CemetaryWall", "Bush", "HutCloth"
    };

    private static readonly HashSet<string> Unturning = new(StringComparer.Ordinal) { "CryptPall", "Orb", "BTube", "GTube" };
}

/// <summary>Where a member of the cast is in a frame.</summary>
/// <param name="Shown">False when they aren't there.</param>
/// <param name="Facing">The game's angle, 65536 to the whole circle: 0 is +x, a quarter +y.</param>
/// <param name="Movements">What they are in, from the top down; none for a thing.</param>
public readonly record struct CutscenePlacing(bool Shown, CutscenePoint Place, ushort Facing, AnimationLayer[] Movements)
{
    public double FacingDegrees => Facing * 360.0 / 65536;
}

/// <summary>A frame of a cutscene.</summary>
/// <param name="Time">What the scene's clock says.</param>
/// <param name="Subtitle">Which of the level's subtitles shows, or -1.</param>
/// <param name="Voice">Which of the level's voices is heard, or -1.</param>
/// <param name="Waits">True while the clock stands still for a voice.</param>
public sealed record CutsceneMoment(float Time, CutsceneView View, int Subtitle, int Voice, bool Waits, CutscenePlacing[] Cast);

public sealed class CutscenePlayback
{
    public const int FramesPerSecond = AnimationLayers.FramesPerSecond;

    /// <summary>The longest scene that is played: ten minutes.</summary>
    private const int MostFrames = 10 * 60 * FramesPerSecond;

    /// <summary>How long a Gesture stops the clock for its line to begin, in frames: the first 2,048 bytes of it have to have been heard.</summary>
    private const int LineBegins = 8;

    /// <summary>How tall the game takes most things to be.</summary>
    private const double UsualHeight = 72;

    private readonly int[] _frameOfKeyframe;
    private readonly List<string> _notes = new();

    /// <summary>The frames, 50 a second. There is always one.</summary>
    public IReadOnlyList<CutsceneMoment> Frames { get; }

    public IReadOnlyList<CutsceneMember> Cast { get; }

    /// <summary>What isn't shown as it will be in the game, and why.</summary>
    public IReadOnlyList<string> Notes => _notes;

    public double Seconds => Frames.Count / (double)FramesPerSecond;

    /// <summary>The frame in which a keyframe is done: the one to look at for what it does.</summary>
    public int FrameOf(int keyframe) => keyframe >= 0 && keyframe < _frameOfKeyframe.Length ? _frameOfKeyframe[keyframe] : 0;

    /// <summary>
    /// The frame that goes with a frame of the scene as it was before a change: at the same time by the scene's clock, and, while that waits for a voice, as
    /// far into the wait.
    /// </summary>
    public int FrameLike(CutscenePlayback before, int frame)
    {
        frame = Math.Clamp(frame, 0, before.Frames.Count - 1);
        var time = before.Frames[frame].Time;
        var into = 0;
        while (frame - into > 0 && before.Frames[frame - into - 1].Time == time) into++;
        var at = 0;
        while (at < Frames.Count - 1 && Frames[at].Time < time) at++;
        for (; into > 0 && at < Frames.Count - 1 && Frames[at + 1].Time == Frames[at].Time; into--) at++;
        return at;
    }

    /// <summary>Somebody while the scene is worked out.</summary>
    private sealed class Actor
    {
        public CutsceneMember Member = null!;
        public bool Shown;
        public float X, Y, Z;
        public ushort Facing;
        public short Spin;
        public bool Walking;
        public float ToX, ToY;
        public int Faces = -1;
        public BgdaAnimation? Stand, Walk;
        public readonly AnimationLayers Movements = new();
    }

    public CutscenePlayback(EditableCutscene cutscene, CutsceneStage stage)
    {
        var actors = Actors(cutscene, stage);
        Cast = actors.Select(a => a.Member).ToList();

        var keyframes = cutscene.Keyframes;
        _frameOfKeyframe = new int[keyframes.Count];
        var camera = new CutsceneCamera(keyframes);
        CutscenePoint? Middle(int member) => member < actors.Count && actors[member] is var a && (a.Member.Character != null || BgdaObjectClasses.Find(a.Member.Name) != null)
            ? new CutscenePoint(a.X, a.Y, a.Z + (a.Member.Character?.Height ?? UsualHeight) / 2) : null;

        var voices = stage.Voices?.Clips;
        var line = (voices == null ? -1 : Index(voices, v => v.Name == cutscene.GetText(CutsceneText.Narration))) - 1;
        var hasVoices = line >= -1;
        var firstSubtitle = stage.Subtitles?.IndexOf(cutscene.GetText(CutsceneText.Subtitles)) ?? -1;
        var nextSubtitle = firstSubtitle;
        int subtitle = -1, heard = -1, lineEnds = 0, gesture = -1, gestureBegan = 0;

        var frames = new List<CutsceneMoment>();
        int clock = 0, done = 0;
        for (var frame = 0; frame < MostFrames; frame++)
        {
            foreach (var actor in actors) GoOn(actor, actors, stage);

            var time = clock * 0.02f;
            var waits = false;
            for (; done < keyframes.Count && keyframes[done].Time <= time; done++)
            {
                var k = keyframes[done];
                if (hasVoices && k is { Actor: CutsceneActions.SceneActor, Action: 3 } && frame < lineEnds) waits = true;
                if (hasVoices && k.AnimationMode == 4)
                {
                    if (gesture < done)
                    {
                        (gesture, gestureBegan) = (done, frame);
                        NextLine(frame);
                    }

                    if (frame < gestureBegan + LineBegins) waits = true;
                }

                if (waits) break;
                _frameOfKeyframe[done] = frame;
                if (k is { Actor: CutsceneActions.SceneActor })
                {
                    if (k.Action == 0 && nextSubtitle >= 0) subtitle = Math.Min(nextSubtitle++, stage.Subtitles!.Subtitles.Count - 1);
                    else if (k.Action == 1) subtitle = -1;
                    else if (k.Action == 2 && hasVoices) NextLine(frame);
                }
                else if (k.ActorKind == CutsceneActorKind.Cast)
                {
                    Do(k, actors[k.Actor], cutscene, stage);
                }
            }

            if (!waits) clock++;
            frames.Add(new CutsceneMoment(time, camera.At(time, Middle), subtitle, frame < lineEnds ? heard : -1, waits,
                actors.Select(a => new CutscenePlacing(a.Shown, new CutscenePoint(a.X, a.Y, a.Z), a.Facing, a.Shown ? a.Movements.Showing() : Array.Empty<AnimationLayer>())).ToArray()));
            if (done == keyframes.Count) break;
        }

        Frames = frames;
        if (!camera.HasPlace) _notes.Add("The scene has no camera Position: the game shows it from where its own camera is, which the preview doesn't know.");
        else if (cutscene.Options.HasFlag(CutsceneOptions.StartFromPlay))
            _notes.Add("The camera sets out from where the game's own camera is. The preview doesn't know that, and begins at the scene's first camera keyframes.");

        void NextLine(int frame)
        {
            line++;
            heard = line < voices!.Count ? line : -1;
            lineEnds = frame + (heard < 0 ? 0 : (int)Math.Ceiling(SecondsOf(voices[heard]) * FramesPerSecond));
        }
    }

    /// <summary>How long a voice line takes: 16 bytes are 28 samples, 22,050 of them a second.</summary>
    public static double SecondsOf(VoiceClip clip) => clip.Length / 16 * 28 / 22050.0;

    private static int Index<T>(IReadOnlyList<T> list, Func<T, bool> where)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (where(list[i])) return i;
        }

        return -1;
    }

    private void Note(string text)
    {
        if (!_notes.Contains(text)) _notes.Add(text);
    }

    // ───────────────────────────── who is there ─────────────────────────────

    private List<Actor> Actors(EditableCutscene cutscene, CutsceneStage stage)
    {
        var taken = stage.Objects == null ? null : BgdaWaitingMonsters.Takes(cutscene, stage.Objects, stage.Level);
        var actors = new List<Actor>();
        foreach (var c in cutscene.Cast)
        {
            var hero = c.Name switch { "Player" or "Player1" => 0, "Player2" => 1, "Player3" => 2, _ => -1 };
            var o = c.IsCreated ? null : taken?[c.Index];
            var name = o?.Name ?? c.Name;
            var character = hero >= 0 && o == null ? CutsceneCharacters.Hero(stage.Heroes.ElementAtOrDefault(hero)) : CutsceneCharacters.Find(name, stage.Level);
            var model = ModelOf(name, character, o);
            var actor = new Actor
            {
                Member = new CutsceneMember(c.Index, name, character, model, o), Shown = model != null,
                X = o?.Floats[0] ?? c.X, Y = o?.Floats[1] ?? c.Y, Z = (o?.Floats[2] ?? c.Z) + (float)(character?.Lift ?? 0),
                Facing = o != null ? unchecked((ushort)o.I6) : c.FacingUnits
            };
            actors.Add(actor);
            if (!c.IsCreated && o == null && hero < 0 && taken != null)
                Note($"{c.Name} is taken from the level, where nothing starts within {BgdaWaitingMonsters.CastReach:0} units of this place. " +
                     "The preview shows one all the same; in the game it is there only if it has come there by then.");

            if (model == null)
            {
                Note($"{name} isn't shown: it has no model of its own.");
                continue;
            }

            if (character == null) continue;
            if (character.Strolls) Note($"{name} goes for a walk when nobody tells them anything, and the game decides where to. That isn't shown.");
            var files = stage.Files;
            if (files.Archive(character.Archive) == null)
            {
                Note($"{character.Archive.ToUpperInvariant()} wasn't found, so {name} stands still.");
                continue;
            }

            actor.Stand = files.Movement(character.Archive, character.Stand);
            actor.Walk = files.Movement(character.Archive, character.Walk);
            if (actor.Stand != null) actor.Movements.Set(actor.Stand, AnimationLayers.Ways.Loop);
        }

        return actors;
    }

    private static BgdaObjectModel? ModelOf(string name, CutsceneCharacter? character, ObjectData? o)
    {
        if (character != null) return new BgdaObjectModel(character.Archive, character.Model, character.Texture);
        if (name != LevelObjects.ModelPropClass) return BgdaObjectModels.Find(name);
        return o?.GetProperty("lump") is { } archive && o.GetProperty("model") is { } model && o.GetProperty("texture") is { } texture
            ? new BgdaObjectModel(archive, model, texture) : null;
    }

    /// <summary>
    /// What else is in the level while the scene plays: its other objects, and, unless the scene puts everybody else away, its other people and monsters,
    /// who stand where the level has them. Nothing for an object that is hidden or has no model.
    /// </summary>
    public static IReadOnlyList<(CutsceneMember Member, CutscenePlacing Placing)> Others(EditableCutscene cutscene, CutsceneStage stage)
    {
        var others = new List<(CutsceneMember, CutscenePlacing)>();
        if (stage.Objects == null) return others;
        var taken = new HashSet<ObjectData?>(BgdaWaitingMonsters.Takes(cutscene, stage.Objects, stage.Level), ReferenceEqualityComparer.Instance);
        foreach (var o in stage.Objects)
        {
            if (taken.Contains(o) || o.Floats.Length < 3 || LevelObjects.Atoi(o.GetProperty("hide") ?? "0") != 0) continue;
            var character = CutsceneCharacters.Find(o.Name, stage.Level);
            if ((character != null && cutscene.Options.HasFlag(CutsceneOptions.OthersAway)) || ModelOf(o.Name, character, o) is not { } model) continue;
            var movement = stage.Files.Movement(model.Archive, character != null ? character.Stand : o.GetProperty("anim"));
            others.Add((new CutsceneMember(-1, o.Name, character, model, o), new CutscenePlacing(true,
                new CutscenePoint(o.Floats[0], o.Floats[1], o.Floats[2] + (character?.Lift ?? 0)), unchecked((ushort)o.I6),
                movement == null ? Array.Empty<AnimationLayer>() : new[] { new AnimationLayer(movement, 0, 1) })));
        }

        return others;
    }

    /// <summary>The level's open fires, and how wide and high their flames are: they have no model.</summary>
    public static IReadOnlyList<(CutscenePoint Place, double Width, double Height)> Fires(CutsceneStage stage) =>
        (stage.Objects ?? Array.Empty<ObjectData>()).Where(o => o.Floats.Length >= 3).Select(o => (o, Size: o.Name switch
        {
            "Campfire" or "SignalFire" => (Width: 30.0, Height: 32.0),
            "Firepot" or "Firepot2" or "Torch" or "OilLamp" => (Width: 20.0, Height: 24.0),
            "Candle" or "Candle2" or "Candle3" => (Width: 3.0, Height: 6.0),
            _ => default
        })).Where(x => x.Size.Height > 0).Select(x => (new CutscenePoint(x.o.Floats[0], x.o.Floats[1], x.o.Floats[2]), x.Size.Width, x.Size.Height)).ToList();

    // ───────────────────────────── what a keyframe does ─────────────────────────────

    private void Do(CutsceneKeyframe k, Actor actor, EditableCutscene cutscene, CutsceneStage stage)
    {
        var (member, character) = (actor.Member, actor.Member.Character);
        switch (k.Action)
        {
            case 0 when character != null: // Move to
                if (!character.Walks)
                {
                    Note($"{member.Name} doesn't go where a Move to says: its class has no walk for that, so it stays where it is here.");
                    break;
                }

                (actor.Walking, actor.ToX, actor.ToY, actor.Faces) = (true, k.Parameters[0], k.Parameters[1], -1);
                if (actor.Walk != null) actor.Movements.Push(actor.Walk, AnimationLayers.Ways.Loop | AnimationLayers.Ways.Replace, (float)character.Blend);
                else if (stage.Files.Archive(character.Archive) != null) Note($"{member.Name} has no walking animation in {character.Archive}, so {member.Name} shouldn't be told to move.");
                break;

            case 1 when character != null: // Face
                actor.Walking = false;
                actor.Faces = character.IsTownsperson ? -1 : k.FaceTarget ?? -1;
                if (k.FaceTarget >= 0)
                {
                    Note(character.IsTownsperson
                        ? $"{member.Name} doesn't turn for a Face: townspeople and the players' stand-ins only stop walking."
                        : $"Face is a guess: {member.Name} turns on the spot here, and in the game is ready to fight.");
                }

                break;

            case CutsceneAnimations.Action when character != null:
                var movement = k.AnimationHash is { } hash ? stage.Files.Movement(character.Archive, hash)
                    : stage.Files.Movement(character.Archive, character.MovementAt(k.AnimationPosition ?? -1));
                if (movement == null)
                {
                    if (stage.Files.Archive(character.Archive) != null)
                        Note(k.AnimationHash == null ? $"One of {member.Name}'s animations is picked by its place in a list, which the preview can't look up."
                            : $"An animation {member.Name} should play isn't in {character.Archive}; the game plays nothing either.");
                    break;
                }

                switch (k.AnimationMode)
                {
                    case 0: actor.Movements.PushOnce(movement, 0.2f, 0.2f); break;
                    case 1: actor.Movements.Push(movement, AnimationLayers.Ways.Hold, 0.2f); break;
                    case 2: actor.Movements.Push(movement, AnimationLayers.Ways.Loop, 0.2f); break;
                    case 3: actor.Movements.PushOnce(movement, 0.02f, 0.02f); break;
                    case 4:
                        var main = actor.Movements.Main;
                        actor.Movements.Push(movement, AnimationLayers.Ways.Hold | AnimationLayers.Ways.Replace, 0.3f);
                        if (main != null) actor.Movements.Queue(main, AnimationLayers.Ways.Loop | AnimationLayers.Ways.Replace);
                        break;
                    case 5: actor.Movements.Push(movement, AnimationLayers.Ways.Loop | AnimationLayers.Ways.Replace, 0.2f); break;
                }

                break;

            case 3 or 4 when actor.Shown:
                Note($"{member.Name} {(k.Action == 3 ? "starts" : "stops")} something of its own ({CutsceneActions.Describe(CutsceneActorKind.Cast, k.Action)}), which isn't shown.");
                break;

            case 7:
                actor.Shown = false;
                break;
        }
    }

    // ───────────────────────────── a frame of somebody's ─────────────────────────────

    private static void GoOn(Actor actor, List<Actor> actors, CutsceneStage stage)
    {
        if (actor.Member.Character is not { } character) return;
        actor.Movements.Advance(actor.Walking ? character.WalkRate : 1);
        if (actor.Walking)
        {
            TurnTo(actor, actor.ToX, actor.ToY, character.Turn);
            var angle = actor.Facing * Math.PI / 32768;
            actor.X += (float)(Math.Cos(angle) * character.Speed / FramesPerSecond);
            actor.Y += (float)(Math.Sin(angle) * character.Speed / FramesPerSecond);
            if (stage.Floor?.Invoke(actor.X, actor.Y, actor.Z, character.Radius) is { } floor) actor.Z = (float)floor;
            float dx = actor.ToX - actor.X, dy = actor.ToY - actor.Y;
            if (Math.Sqrt(dx * dx + dy * dy) >= character.Stops) return;
            actor.Walking = false;
            if (actor.Stand != null) actor.Movements.Push(actor.Stand, AnimationLayers.Ways.Loop | AnimationLayers.Ways.Replace, (float)character.Blend);
        }
        else if (actor.Faces >= 0 && actor.Faces < actors.Count)
        {
            TurnTo(actor, actors[actor.Faces].X, actors[actor.Faces].Y, character.Turn);
        }
    }

    /// <summary>A frame's turn towards a place: it gathers way, and slows down as it comes round (FUN_0010DEF0).</summary>
    private static void TurnTo(Actor actor, float x, float y, double turn)
    {
        var most = (int)(turn * 1310.72);
        var off = (short)(CutsceneCamera.Angle(y - actor.Y, x - actor.X) - actor.Facing);
        var spin = (ushort)actor.Spin + (int)(off * 0.01f);
        spin -= (int)(0.2f * (short)spin);
        actor.Spin = (short)Math.Clamp((int)(short)spin, -most, most);
        actor.Facing = unchecked((ushort)(actor.Facing + actor.Spin));
    }
}
