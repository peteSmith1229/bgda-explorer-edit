using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>Text settings in a cutscene's header.</summary>
public enum CutsceneText
{
    /// <summary>The subtitle text the scene shows, e.g. "introcut_text1".</summary>
    Subtitles,

    /// <summary>The narration sound file, e.g. "nar_bushwacked.vag".</summary>
    Narration,

    /// <summary>The music file, e.g. "mx_cs_mugging_01_l.vag".</summary>
    Music
}

/// <summary>What a cutscene's header says about the game's own camera and everybody who isn't in the cast (FUN_00158848, FUN_001585A8).</summary>
[Flags]
public enum CutsceneOptions
{
    None = 0,

    /// <summary>The camera sets out from where the game's camera is and reaches the scene's first camera keyframes at their time, instead of jumping there.</summary>
    StartFromPlay = 2,

    /// <summary>At the end the camera goes back to where the game's camera is, which takes two seconds more, instead of jumping there.</summary>
    ReturnToPlay = 4,

    /// <summary>The heroes and every creature that isn't in the cast are put away until the scene is over: not drawn, not hit, standing still.</summary>
    OthersAway = 8
}

/// <summary>
/// A Baldur's Gate: Dark Alliance cutscene (.cut) that can be changed and
/// written back: the header's sound and subtitle names, its position and its options, the
/// cast (name, start position, facing, made by the scene or found in the level; copy or remove a member) and the
/// keyframes (time, values, which animation plays and how; copy or delete them).
/// <para>
/// Layout: a header, the cast (0x2C bytes each), the keyframes (0x14 bytes
/// each, in time order) and, in every scene shipped with the game, room for
/// eight more keyframes holding a copy of the first eight. The game uses that
/// room for six camera keyframes it adds when header flag 2 or 4 is set (start
/// from, or return to, the gameplay camera). Keyframes are kept in time order
/// and that copy is kept in step; everything else is written back as it was read.
/// </para>
/// <para>
/// Keyframes refer to cast members by position (their actor number, and the
/// target of a "Face" or camera "Look at" keyframe), so a copied member is added at the end of the
/// cast, and removing one renumbers the keyframes of the members after it.
/// </para>
/// </summary>
public sealed class EditableCutscene
{
    /// <summary>Longest sound or subtitle name (the field is 0x28 bytes, with its terminator).</summary>
    public const int MaxTextLength = 0x27;

    /// <summary>Longest cast member name.</summary>
    public const int MaxNameLength = CutsceneActor.NameSize - 1;

    /// <summary>
    /// Most cast members a scene can have here. The game has no fixed limit, but each member the scene
    /// creates takes a slot in the game's object pools while it plays:
    /// a player stand-in takes one of the 32 1 KB slots, which the players' own characters use too.
    /// </summary>
    public const int MaxCast = 32;

    private const int KeyframeOffsetField = 0x04;
    private const int KeyframeCountField = 0x08;
    private const int CastOffsetField = 0x0C;
    private const int CastCountField = 0x10;
    private const int PositionField = 0x14;
    private const int HeaderSize = 0x9C;

    private static readonly Dictionary<CutsceneText, int> TextFields = new()
    {
        [CutsceneText.Subtitles] = 0x20,
        [CutsceneText.Narration] = 0x48,
        [CutsceneText.Music] = 0x74
    };

    private const int TextFieldSize = 0x28;

    /// <summary>Everything before the keyframes: header, padding and cast (edited in place; replaced when the cast grows or shrinks).</summary>
    private byte[] _prefix;

    private readonly List<CutsceneKeyframe> _keyframes;
    private readonly List<CutsceneActor> _cast = new();

    /// <summary>The bytes after the keyframes.</summary>
    private byte[] _trailing;

    /// <summary>The trailing bytes are a copy of the first keyframes, kept in step when they change.</summary>
    private readonly bool _trailingMirrorsKeyframes;

    private EditableCutscene(byte[] cut)
    {
        if (cut.Length < HeaderSize) throw Invalid("The cutscene is too short to have a header.");

        int Field(int offset) => BitConverter.ToInt32(cut, offset);
        var keyframeOffset = Field(KeyframeOffsetField);
        var keyframeCount = Field(KeyframeCountField);
        var castOffset = Field(CastOffsetField);
        var castCount = Field(CastCountField);

        if (castCount < 0 || castCount > 255 || castOffset < HeaderSize ||
            castOffset + (long)castCount * CutsceneActor.Size > keyframeOffset)
        {
            throw Invalid("The cast isn't where the header says.");
        }

        if (keyframeCount < 1 || keyframeCount > 0xFFFF ||
            keyframeOffset + (long)keyframeCount * CutsceneKeyframe.Size > cut.Length)
        {
            throw Invalid("The keyframes aren't where the header says.");
        }

        _prefix = cut.AsSpan(0, keyframeOffset).ToArray();
        ReadCast();

        _keyframes = new List<CutsceneKeyframe>(keyframeCount);
        for (var i = 0; i < keyframeCount; i++)
        {
            var keyframe = CutsceneKeyframe.Read(cut, keyframeOffset + i * CutsceneKeyframe.Size);
            if (!float.IsFinite(keyframe.Time) || keyframe.Time < 0)
            {
                throw Invalid($"Keyframe {i + 1} has no valid time.");
            }

            if (keyframe.ActorKind == CutsceneActorKind.Cast && (keyframe.Actor < 0 || keyframe.Actor >= castCount))
            {
                throw Invalid($"Keyframe {i + 1} is for cast member {keyframe.Actor}, but the cast has {castCount}.");
            }

            _keyframes.Add(keyframe);
        }

        var keyframesEnd = keyframeOffset + keyframeCount * CutsceneKeyframe.Size;
        _trailing = cut.AsSpan(keyframesEnd).ToArray();
        _trailingMirrorsKeyframes = _trailing.Length > 0 && _trailing.Length % CutsceneKeyframe.Size == 0 &&
                                    MirrorsKeyframes(cut, keyframeOffset, keyframesEnd, _trailing.Length);
    }

    /// <summary>Reads a cutscene; throws <see cref="InvalidDataException"/> when its layout isn't understood.</summary>
    public static EditableCutscene Load(byte[] cut) => new(cut);

    /// <summary>Reads a cutscene, or explains why it can't be edited.</summary>
    public static bool TryLoad(byte[] cut, [NotNullWhen(true)] out EditableCutscene? cutscene, out string error)
    {
        try
        {
            cutscene = new EditableCutscene(cut);
            error = "";
            return true;
        }
        catch (InvalidDataException ex)
        {
            cutscene = null;
            error = ex.Message;
            return false;
        }
    }

    public IReadOnlyList<CutsceneActor> Cast => _cast;

    /// <summary>The keyframes, in time order.</summary>
    public IReadOnlyList<CutsceneKeyframe> Keyframes => _keyframes;

    /// <summary>Where <paramref name="keyframe"/> is in time order, or -1 if it isn't in this cutscene.</summary>
    public int IndexOf(CutsceneKeyframe keyframe) => _keyframes.IndexOf(keyframe);

    /// <summary>The time of the last keyframe, in seconds.</summary>
    public float Duration => _keyframes.Count == 0 ? 0 : _keyframes[^1].Time;

    /// <summary>
    /// For a "Face" or camera "Look at" keyframe aimed at a player stand-in who isn't in every game (Player2,
    /// Player3), what happens in the games without them; otherwise null. Neither keyframe looks whether its
    /// target is there: up to ADRIANNA25 a Face then writes to address 0 (FUN_0015B080 links a node into the
    /// missing object) and a Look at aims the camera at whatever is at address 0x10. ADRIANNA26 skips such a
    /// Face and keeps the camera's own turn and tilt.
    /// </summary>
    public string? TargetWarning(CutsceneKeyframe keyframe)
    {
        if (keyframe.CastTarget is not { } target || target < 0 || target >= _cast.Count) return null;
        var member = _cast[target];
        if (!member.IsCreated) return null;
        var there = member.Name switch
        {
            "Player2" => "only in games with two or three players, while player 2 is alive",
            "Player3" => "only in three-player games, while player 3 is alive, and with ADRIANNA23 or later",
            _ => null
        };
        if (there == null) return null;
        return keyframe.FaceTarget != null
            ? $"{member.Name} is there {there}. Without {member.Name} this Face turns towards no one: ADRIANNA26 and " +
              "later skip it, but older executables write into the game's memory at address 0, which can crash it."
            : $"{member.Name} is there {there}. Without {member.Name} this Look at follows no one: ADRIANNA26 and " +
              "later keep the camera's own turn and tilt, but older executables point the camera at nothing.";
    }

    /// <summary>
    /// The header's flags. 2, 4 and 8 are <see cref="Options"/>; 1 is the game's own mark that it has made room for its camera keyframes;
    /// 16 isn't known.
    /// </summary>
    public int Flags => BitConverter.ToInt32(_prefix, 0);

    /// <summary>The flags whose meaning is known.</summary>
    public const CutsceneOptions KnownOptions = CutsceneOptions.StartFromPlay | CutsceneOptions.ReturnToPlay | CutsceneOptions.OthersAway;

    /// <summary>What the header says about the game's camera and everybody who isn't in the cast.</summary>
    public CutsceneOptions Options => (CutsceneOptions)Flags & KnownOptions;

    /// <summary>
    /// Turns one of the <see cref="Options"/> on or off; the other flags stay. The game writes up to six keyframes of its own behind the
    /// scene's when its camera is asked for, so a file without that room gets it.
    /// </summary>
    public void SetOption(CutsceneOptions option, bool on)
    {
        if (option is not (CutsceneOptions.StartFromPlay or CutsceneOptions.ReturnToPlay or CutsceneOptions.OthersAway))
        {
            throw new ArgumentOutOfRangeException(nameof(option));
        }

        BitConverter.GetBytes(on ? Flags | (int)option : Flags & ~(int)option).CopyTo(_prefix, 0);
        const int room = SpareKeyframes * CutsceneKeyframe.Size;
        if (on && option != CutsceneOptions.OthersAway && _trailing.Length < room) Array.Resize(ref _trailing, room);
    }

    /// <summary>How many keyframes' room the game's own scenes have behind the last one.</summary>
    private const int SpareKeyframes = 8;

    /// <summary>
    /// How many tenths of the level's directional light fall on people and things while the scene plays: 10 is as at other times, and the New Game intro has 17.
    /// 0 is taken for 10 (FUN_00158848, FUN_001581F0, FUN_00106368).
    /// </summary>
    public int LightTenths => BitConverter.ToInt32(_prefix, LightField) is var tenths && tenths == 0 ? UsualLight : tenths;

    public const int UsualLight = 10, MostLight = 50;

    private const int LightField = 0x70;

    public void SetLightTenths(int tenths)
    {
        if (tenths is < 1 or > MostLight) throw new ArgumentOutOfRangeException(nameof(tenths));
        BitConverter.GetBytes(tenths).CopyTo(_prefix, LightField);
    }

    /// <summary>A point in the level stored in the header (x, y, z).</summary>
    public float PositionX => BitConverter.ToSingle(_prefix, PositionField);

    public float PositionY => BitConverter.ToSingle(_prefix, PositionField + 4);
    public float PositionZ => BitConverter.ToSingle(_prefix, PositionField + 8);

    /// <summary>A copy of the cutscene's current bytes.</summary>
    public byte[] ToArray()
    {
        var keyframeOffset = _prefix.Length;
        var data = new byte[keyframeOffset + _keyframes.Count * CutsceneKeyframe.Size + _trailing.Length];
        _prefix.CopyTo(data, 0);
        BitConverter.GetBytes(_keyframes.Count).CopyTo(data, KeyframeCountField);

        for (var i = 0; i < _keyframes.Count; i++)
        {
            _keyframes[i].Write(data, keyframeOffset + i * CutsceneKeyframe.Size);
        }

        var trailingStart = keyframeOffset + _keyframes.Count * CutsceneKeyframe.Size;
        _trailing.CopyTo(data, trailingStart);
        if (_trailingMirrorsKeyframes)
        {
            var copies = Math.Min(_trailing.Length / CutsceneKeyframe.Size, _keyframes.Count);
            for (var i = 0; i < copies; i++)
            {
                _keyframes[i].Write(data, trailingStart + i * CutsceneKeyframe.Size);
            }
        }

        return data;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Header
    // ─────────────────────────────────────────────────────────────────────────

    public string GetText(CutsceneText text)
    {
        var start = TextFields[text];
        var end = start;
        while (end < start + TextFieldSize && _prefix[end] != 0) end++;
        return Encoding.ASCII.GetString(_prefix, start, end - start);
    }

    /// <summary>Why <paramref name="value"/> can't be used as a sound or subtitle name, or null when it can (empty means none).</summary>
    public static string? CheckText(string value) => CheckAscii(value, MaxTextLength, allowEmpty: true);

    public void SetText(CutsceneText text, string value)
    {
        Require(CheckText(value));
        var bytes = Encoding.ASCII.GetBytes(value);
        var start = TextFields[text];
        for (var i = 0; i < TextFieldSize; i++) _prefix[start + i] = i < bytes.Length ? bytes[i] : (byte)0;
    }

    /// <summary>Sets one coordinate (0 = x, 1 = y, 2 = z) of the header's position.</summary>
    public void SetPosition(int axis, float value)
    {
        if (axis is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(axis));
        Require(CheckDecimal(value));
        BitConverter.GetBytes(value).CopyTo(_prefix, PositionField + axis * 4);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Cast
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Why <paramref name="name"/> can't be a cast member's name, or null when it can.</summary>
    public static string? CheckName(string name) => CheckAscii(name, MaxNameLength, allowEmpty: false);

    public void SetName(CutsceneActor actor, string name)
    {
        CheckOwner(actor);
        Require(CheckName(name));
        actor.Name = name;
    }

    /// <summary>Sets one coordinate (0 = x, 1 = y, 2 = z) of where a cast member starts.</summary>
    public void SetPosition(CutsceneActor actor, int axis, float value)
    {
        CheckOwner(actor);
        Require(CheckDecimal(value));
        switch (axis)
        {
            case 0: actor.X = value; break;
            case 1: actor.Y = value; break;
            case 2: actor.Z = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(axis));
        }
    }

    /// <summary>
    /// Why <paramref name="actor"/> can't be made by the scene (<paramref name="created"/>) or taken from the level, or null when it can.
    /// The players' stand-ins are always made: the level has no object called Player.
    /// </summary>
    public string? CheckCreated(CutsceneActor actor, bool created)
    {
        CheckOwner(actor);
        return !created && CutsceneActor.IsPlayerName(actor.Name)
            ? $"{actor.Name} is a stand-in for a hero, which only the scene can make."
            : null;
    }

    /// <summary>
    /// Says whether the scene makes the cast member as it starts and takes them away at the end, or uses the object that stands there
    /// (<see cref="CutsceneActor.IsCreated"/>).
    /// </summary>
    public void SetCreated(CutsceneActor actor, bool created)
    {
        Require(CheckCreated(actor, created));
        actor.IsCreated = created;
    }

    public void SetFacing(CutsceneActor actor, double degrees)
    {
        CheckOwner(actor);
        Require(CheckDecimal(degrees));
        actor.Facing = degrees;
    }

    /// <summary>
    /// A name for a copy of <paramref name="actor"/>. A player stand-in's copy is the first player the cast
    /// doesn't have yet (Player → Player2 → Player3; with all three, the same name). Anyone else's copy keeps
    /// the name: it is the character's class, so another Thief1 is "Thief1" (Thief2 and Thief3 are other
    /// characters with their own animations).
    /// </summary>
    public string SuggestCopyName(CutsceneActor actor)
    {
        CheckOwner(actor);
        if (!CutsceneActor.IsPlayerName(actor.Name)) return actor.Name;
        return CutsceneActor.PlayerNames.FirstOrDefault(player => _cast.All(a => a.Name != player)) ?? actor.Name;
    }

    /// <summary>Why <paramref name="actor"/> can't be copied, or null when it can.</summary>
    public string? CheckCopy(CutsceneActor actor, bool withKeyframes)
    {
        CheckOwner(actor);
        if (_cast.Count >= MaxCast) return $"The cast already has {MaxCast} members.";
        var added = withKeyframes ? _keyframes.Count(k => k.Actor == actor.Index) : 0;
        return _keyframes.Count + added > 0xFFFF ? "The cutscene can't have more keyframes." : null;
    }

    /// <summary>
    /// Adds a copy of <paramref name="actor"/> at the end of the cast (every member keeps its position, so
    /// no keyframe changes), named <paramref name="name"/> and starting (<paramref name="dx"/>,
    /// <paramref name="dy"/>, <paramref name="dz"/>) from it. With <paramref name="withKeyframes"/>, each of
    /// its keyframes is copied for the new member at the same time (after the keyframes already at that
    /// time), with its Move to points moved by the same offset.
    /// </summary>
    public CutsceneActor CopyActor(CutsceneActor actor, string name, float dx, float dy, float dz, bool withKeyframes)
    {
        Require(CheckName(name));
        Require(CheckDecimal(dx));
        Require(CheckDecimal(dy));
        Require(CheckDecimal(dz));
        var problem = CheckCopy(actor, withKeyframes);
        if (problem != null) throw new InvalidOperationException(problem);

        var source = actor.Index;
        var index = (short)_cast.Count;
        var castOffset = BitConverter.ToInt32(_prefix, CastOffsetField);
        var at = castOffset + _cast.Count * CutsceneActor.Size;   // straight after the last member

        var entry = _prefix.AsSpan(castOffset + source * CutsceneActor.Size, CutsceneActor.Size).ToArray();
        Array.Clear(entry, 0, CutsceneActor.RuntimeSize);
        var prefix = new byte[_prefix.Length + CutsceneActor.Size];
        _prefix.AsSpan(0, at).CopyTo(prefix);
        entry.CopyTo(prefix, at);
        _prefix.AsSpan(at).CopyTo(prefix.AsSpan(at + CutsceneActor.Size));
        SetPrefix(prefix, _cast.Count + 1);

        var copy = _cast[index];
        copy.Name = name;
        copy.X += dx;
        copy.Y += dy;
        copy.Z += dz;

        if (withKeyframes)
        {
            var offset = new[] { (int)Math.Round(dx), (int)Math.Round(dy), (int)Math.Round(dz) };
            foreach (var keyframe in _keyframes.Where(k => k.Actor == source).ToList())
            {
                var added = keyframe.Clone();
                added.Actor = index;
                if (added.Action == 0)
                {
                    for (var i = 0; i < 3; i++) added.SetParameter(i, unchecked(added.Parameters[i] + offset[i]));
                }

                var after = _keyframes.FindLastIndex(k => k.Time <= added.Time);
                _keyframes.Insert(after + 1, added);
            }
        }

        return copy;
    }

    /// <summary>Why <paramref name="actor"/> can't be removed, or null when it can.</summary>
    public string? CheckRemove(CutsceneActor actor)
    {
        CheckOwner(actor);
        return _keyframes.All(k => k.Actor == actor.Index)
            ? "This member has every keyframe of the cutscene, and a cutscene needs at least one."
            : null;
    }

    /// <summary>
    /// Removes a cast member and its keyframes. The members after it move up one place, and the keyframes
    /// are renumbered to match: their actor number and the target of "Face" and camera "Look at" keyframes.
    /// One that turned towards the removed member now turns towards no one (-1).
    /// </summary>
    public void RemoveActor(CutsceneActor actor)
    {
        var problem = CheckRemove(actor);
        if (problem != null) throw new InvalidOperationException(problem);

        var index = actor.Index;
        var castOffset = BitConverter.ToInt32(_prefix, CastOffsetField);
        var at = castOffset + index * CutsceneActor.Size;
        var prefix = new byte[_prefix.Length - CutsceneActor.Size];
        _prefix.AsSpan(0, at).CopyTo(prefix);
        _prefix.AsSpan(at + CutsceneActor.Size).CopyTo(prefix.AsSpan(at));

        _keyframes.RemoveAll(k => k.Actor == index);
        foreach (var keyframe in _keyframes)
        {
            if (keyframe.CastTarget is { } target && target >= 0)
            {
                keyframe.SetParameter(0, target == index ? -1 : target > index ? target - 1 : target);
            }

            if (keyframe.ActorKind == CutsceneActorKind.Cast && keyframe.Actor > index) keyframe.Actor--;
        }

        SetPrefix(prefix, _cast.Count - 1);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Keyframes
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Why <paramref name="seconds"/> can't be a keyframe time, or null when it can.</summary>
    public static string? CheckTime(double seconds) =>
        double.IsFinite(seconds) && seconds is >= 0 and <= 3600 ? null : "Enter a time from 0 to 3600 seconds.";

    /// <summary>Moves a keyframe in time; the keyframes stay in time order.</summary>
    public void SetTime(CutsceneKeyframe keyframe, double seconds)
    {
        var index = RequireIndex(keyframe);
        Require(CheckTime(seconds));
        keyframe.Time = (float)seconds;

        // Stable re-sort: the keyframe goes after any others at the same time.
        _keyframes.RemoveAt(index);
        var at = _keyframes.FindIndex(k => k.Time > keyframe.Time);
        _keyframes.Insert(at < 0 ? _keyframes.Count : at, keyframe);
    }

    /// <summary>Why <paramref name="value"/> can't be stored in <paramref name="field"/>, or null when it can.</summary>
    public static string? CheckValue(CutsceneField field, double value) => field.Kind switch
    {
        CutsceneValueKind.Integer => double.IsFinite(value) && Math.Round(value) is >= int.MinValue and <= int.MaxValue
            ? null
            : "Enter a whole number.",
        _ => CheckDecimal(value)
    };

    public void SetValue(CutsceneKeyframe keyframe, CutsceneField field, double value)
    {
        RequireIndex(keyframe);
        if (!keyframe.Fields.Contains(field)) throw new ArgumentException("The keyframe has no such value.", nameof(field));
        Require(CheckValue(field, value));
        keyframe.SetValue(field, value);
    }

    /// <summary>Adds a copy of <paramref name="keyframe"/> straight after it (same time) and returns it.</summary>
    public CutsceneKeyframe Duplicate(CutsceneKeyframe keyframe)
    {
        var index = RequireIndex(keyframe);
        RequireRoom(1);
        var copy = keyframe.Clone();
        _keyframes.Insert(index + 1, copy);
        return copy;
    }

    /// <summary>Adds a keyframe of the camera's, after the others at its time.</summary>
    internal CutsceneKeyframe AddCamera(float time, short action, params int[] values)
    {
        Require(CheckTime(time));
        RequireRoom(1);
        var parameters = new int[3];
        values.CopyTo(parameters, 0);
        var added = new CutsceneKeyframe(time, CutsceneActions.CameraActor, action, parameters);
        _keyframes.Insert(_keyframes.FindLastIndex(k => k.Time <= time) + 1, added);
        return added;
    }

    /// <summary>Throws when <paramref name="more"/> keyframes don't fit.</summary>
    internal void RequireRoom(int more)
    {
        if (_keyframes.Count + more > 0xFFFF) throw new InvalidOperationException("The cutscene can't have more keyframes.");
    }

    public void Remove(CutsceneKeyframe keyframe)
    {
        var index = RequireIndex(keyframe);
        if (_keyframes.Count == 1) throw new InvalidOperationException("A cutscene needs at least one keyframe.");
        _keyframes.RemoveAt(index);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Animations ("Play animation" keyframes)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Why <paramref name="name"/> can't name an animation ("nw_deatha" or "nw_deatha.anm"), or null when it can.</summary>
    public static string? CheckAnimationName(string name)
    {
        if (name.Length == 0) return "Enter an animation, such as nw_deatha.";
        var longest = CutsceneAnimations.MaxFileNameLength - CutsceneAnimations.Extension.Length;
        if (CutsceneAnimations.FileName(name).Length > CutsceneAnimations.MaxFileNameLength)
        {
            return $"Use {longest} characters or fewer.";
        }

        return name.Any(c => c <= 0x20 || c > 0x7E) ? "Use plain ASCII letters, digits and punctuation, without spaces." : null;
    }

    /// <summary>
    /// Makes a "Play animation" keyframe play the animation file <paramref name="name"/> ("nw_deatha" or
    /// "nw_deatha.anm") of the character's archive. The keyframe then names its animation by hash; its play
    /// mode stays.
    /// </summary>
    public void SetAnimation(CutsceneKeyframe keyframe, string name)
    {
        RequireAnimation(keyframe);
        Require(CheckAnimationName(name));
        SetAnimationHash(keyframe, CutsceneAnimations.Hash(CutsceneAnimations.FileName(name)));
    }

    /// <summary>Makes a "Play animation" keyframe name its animation by <paramref name="hash"/> (see <see cref="CutsceneAnimations.Hash"/>).</summary>
    public void SetAnimationHash(CutsceneKeyframe keyframe, int hash)
    {
        RequireAnimation(keyframe);
        keyframe.SetParameter(0, hash);
        keyframe.SetParameter(2, CutsceneAnimations.ByName);
    }

    /// <summary>
    /// Makes a "Play animation" keyframe pick its animation by <paramref name="position"/> in the character's
    /// list (counting from 0), as intro2p.cut does.
    /// </summary>
    public void SetAnimationPosition(CutsceneKeyframe keyframe, int position)
    {
        RequireAnimation(keyframe);
        if (position < 0) throw new ArgumentException("Enter a position from 0.", nameof(position));
        keyframe.SetParameter(0, position);
        if (keyframe.Parameters[2] == CutsceneAnimations.ByName) keyframe.SetParameter(2, 0);
    }

    /// <summary>Why <paramref name="mode"/> can't be a play mode, or null when it can.</summary>
    public static string? CheckAnimationMode(int mode) => CutsceneAnimations.ModeOf(mode) != null
        ? null
        : $"Choose a play mode from 0 to {CutsceneAnimations.Modes.Count - 1}.";

    /// <summary>Sets how a "Play animation" keyframe plays its animation (see <see cref="CutsceneAnimations.Modes"/>).</summary>
    public void SetAnimationMode(CutsceneKeyframe keyframe, int mode)
    {
        RequireAnimation(keyframe);
        Require(CheckAnimationMode(mode));
        keyframe.SetParameter(1, mode);
    }

    private void RequireAnimation(CutsceneKeyframe keyframe)
    {
        RequireIndex(keyframe);
        if (!keyframe.IsPlayAnimation)
        {
            throw new ArgumentException("The keyframe doesn't play an animation.", nameof(keyframe));
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Reads the cast members from <see cref="_prefix"/>.</summary>
    private void ReadCast()
    {
        var castOffset = BitConverter.ToInt32(_prefix, CastOffsetField);
        var castCount = BitConverter.ToInt32(_prefix, CastCountField);
        _cast.Clear();
        for (var i = 0; i < castCount; i++)
        {
            _cast.Add(new CutsceneActor(_prefix, castOffset + i * CutsceneActor.Size, i));
        }
    }

    /// <summary>Puts in a new header-and-cast block with <paramref name="castCount"/> members (the keyframes follow it).</summary>
    private void SetPrefix(byte[] prefix, int castCount)
    {
        BitConverter.GetBytes(prefix.Length).CopyTo(prefix, KeyframeOffsetField);
        BitConverter.GetBytes(castCount).CopyTo(prefix, CastCountField);
        _prefix = prefix;
        ReadCast();
    }

    private static bool MirrorsKeyframes(byte[] cut, int keyframeOffset, int keyframesEnd, int trailingLength)
    {
        var length = Math.Min(trailingLength, keyframesEnd - keyframeOffset);
        return cut.AsSpan(keyframesEnd, length).SequenceEqual(cut.AsSpan(keyframeOffset, length));
    }

    private int RequireIndex(CutsceneKeyframe keyframe)
    {
        var index = _keyframes.IndexOf(keyframe);
        if (index < 0) throw new ArgumentException("The keyframe belongs to another cutscene.", nameof(keyframe));
        return index;
    }

    private void CheckOwner(CutsceneActor actor)
    {
        if (actor.Index >= _cast.Count || !ReferenceEquals(_cast[actor.Index], actor))
        {
            throw new ArgumentException("The cast member belongs to another cutscene.", nameof(actor));
        }
    }

    /// <summary>Why <paramref name="value"/> can't be stored as a number here, or null when it can.</summary>
    public static string? CheckDecimal(double value) =>
        double.IsFinite(value) && Math.Abs(value) <= 1e7 ? null : "Enter a number between -10,000,000 and 10,000,000.";

    private static string? CheckAscii(string value, int maxLength, bool allowEmpty)
    {
        if (value.Length == 0) return allowEmpty ? null : "Enter a name.";
        if (value.Length > maxLength) return $"Use {maxLength} characters or fewer.";
        foreach (var c in value)
        {
            if (c < 0x20 || c > 0x7E) return "Use plain ASCII letters, digits and punctuation.";
        }

        return null;
    }

    private static void Require(string? problem)
    {
        if (problem != null) throw new ArgumentException(problem);
    }

    private static InvalidDataException Invalid(string message) => new(message);
}
