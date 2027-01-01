// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutsceneCamera.cs
//
// Where a cutscene's camera is at any moment: the game's own routine (FUN_00155AF8) again, sum for sum.
//
// Position, Turn and Tilt are three tracks. Between two keyframes of a track the camera follows a curve (FUN_00131FB8) that leaves the first and
// reaches the second at a speed worked out from the keyframes on either side, unless there is a Smooth stop or a Cut at exactly the same time: then
// it starts or stops there. Up to a Cut the camera keeps still, and then it is somewhere else. Look at keyframes turn it towards somebody instead;
// between two of them it goes slowly over from the one to the other, which takes all the time between them (from the scene's start up to the first).
//
// The camera looks along (sin turn, cos turn), so 0 is +y and 90 is +x; its tilt is downwards. The picture is 64 degrees wide and 50 high, of which
// black bars cover the top and the bottom.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>A place in the level.</summary>
public readonly record struct CutscenePoint(double X, double Y, double Z);

/// <summary>Where the camera is and which way it looks. Turn and tilt are the game's: 65536 to the whole circle.</summary>
public readonly record struct CutsceneView(CutscenePoint Place, short Turn, short Tilt)
{
    public double TurnDegrees => CutsceneActions.ToDegrees(Turn);

    /// <summary>Downwards.</summary>
    public double TiltDegrees => CutsceneActions.ToDegrees(Tilt);

    /// <summary>The way it looks. The game draws the picture a quarter of a degree lower than its tilt says (0x3FD3 where a right angle is 0x4000).</summary>
    public CutscenePoint Direction
    {
        get
        {
            var (turn, tilt) = (Turn * Math.PI / 32768, (Tilt + LowerBy) * Math.PI / 32768);
            return new CutscenePoint(Math.Sin(turn) * Math.Cos(tilt), Math.Cos(turn) * Math.Cos(tilt), -Math.Sin(tilt));
        }
    }

    /// <summary>The way up in the picture.</summary>
    public CutscenePoint Up
    {
        get
        {
            var (turn, tilt) = (Turn * Math.PI / 32768, (Tilt + LowerBy) * Math.PI / 32768);
            return new CutscenePoint(Math.Sin(turn) * Math.Sin(tilt), Math.Cos(turn) * Math.Sin(tilt), Math.Cos(tilt));
        }
    }

    private const int LowerBy = 0x4000 - 0x3FD3;
}

/// <summary>A cutscene's camera.</summary>
public sealed class CutsceneCamera
{
    /// <summary>Half the picture's width, a unit in front of the camera: 64 degrees from side to side.</summary>
    public const double HalfWidth = 0.625;

    /// <summary>Half its height, black bars and all.</summary>
    public const double HalfHeight = 0.46875;

    /// <summary>The picture's lines, and the first and last that the black bars leave.</summary>
    public const int Lines = 512, FirstLine = 58, LastLine = 454;

    /// <summary>The line a subtitle stands on, in the lower bar.</summary>
    public const int SubtitleLine = 464;

    /// <summary>The game takes two keyframes of a track for different ones only when they are this far apart, in seconds.</summary>
    internal const float Apart = 0.01f;

    private const float Never = 1000000f;
    private const short FirstTurn = -0x2000, FirstTilt = 10000;

    private readonly record struct Key(float Time, double[] At);

    private readonly List<Key> _places = new(), _turns = new(), _tilts = new();
    private readonly List<(float Time, int Member)> _looks = new();
    private readonly HashSet<float> _stops = new(), _cuts = new();

    public CutsceneCamera(IEnumerable<CutsceneKeyframe> keyframes)
    {
        foreach (var k in keyframes)
        {
            if (k.ActorKind != CutsceneActorKind.Camera) continue;
            switch (k.Action)
            {
                case 0: _places.Add(new Key(k.Time, new double[] { k.Parameters[0], k.Parameters[1], k.Parameters[2] })); break;
                case 1: _turns.Add(new Key(k.Time, new double[] { (short)k.Parameters[0] })); break;
                case 2: _tilts.Add(new Key(k.Time, new double[] { (short)k.Parameters[0] })); break;
                case 3: _looks.Add((k.Time, k.Parameters[0])); break;
                case 4: _stops.Add(k.Time); break;
                case 5: _cuts.Add(k.Time); break;
            }
        }
    }

    /// <summary>False when no keyframe says where the camera is: the game then uses its own.</summary>
    public bool HasPlace => _places.Count > 0;

    /// <summary>
    /// Where the camera is at a time. Before a track's first keyframe it is at that keyframe (the game has its own camera there, which a file doesn't know).
    /// </summary>
    /// <param name="middle">Where the camera looks when it looks at a member of the cast (<see cref="CutscenePlayback"/>), or null when they aren't there.</param>
    public CutsceneView At(float time, Func<int, CutscenePoint?> middle)
    {
        var (at, turn, tilt) = Own(time);
        if (_looks.Count == 0) return new CutsceneView(at, turn, tilt);
        var (since, who, until, then) = Looks(time);
        var (fromTurn, fromTilt) = Towards(who);
        var (toTurn, toTilt) = Towards(then);
        var gone = Curve((time - since) / (until - since), 0, 1, 0, 0);
        return new CutsceneView(at, Short(fromTurn + (short)(toTurn - fromTurn) * gone), Short(fromTilt + (short)(toTilt - fromTilt) * gone));

        (short Turn, short Tilt) Towards(int member)
        {
            if (member < 0 || middle(member) is not { } m) return (turn, tilt);
            double dx = m.X - at.X, dy = m.Y - at.Y, dz = m.Z - at.Z;
            return (Short(16384 - Angle(dy, dx)), Short(-Angle(dz, Math.Sqrt(dx * dx + dy * dy))));
        }
    }

    /// <summary>Where its Position, Turn and Tilt keyframes put it, whoever it looks at.</summary>
    public CutsceneView Own(float time)
    {
        var place = Along(_places, time) ?? new double[3];
        return new CutsceneView(new CutscenePoint(place[0], place[1], place[2]), Along(_turns, time, true) is { } turn ? Short(turn[0]) : FirstTurn,
            Along(_tilts, time) is { } tilt ? Short(tilt[0]) : FirstTilt);
    }

    /// <summary>
    /// The member of the cast it looks at, and the one it is going over to, both by position in the cast and -1 for nobody. It goes its own way, by its Turn and
    /// Tilt, as long as both are nobody.
    /// </summary>
    public (int Member, int Next) LooksAt(float time)
    {
        var (_, who, _, then) = Looks(time);
        return (who, then);
    }

    /// <summary>The Look at in force, and the next one. Before the first it looks at nobody, from the scene's start.</summary>
    private (float Since, int Who, float Until, int Then) Looks(float time)
    {
        var (since, who) = (0f, -1);
        for (var i = 0; i < _looks.Count && _looks[i].Time <= time; i++) (since, who) = _looks[i];
        var (until, then) = (Never, -1);
        for (var i = _looks.Count - 1; i >= 0 && _looks[i].Time >= since + Apart; i--) (until, then) = _looks[i];
        return (since, who, until, then);
    }

    /// <summary>A track's value at a time, or null when it has no keyframes.</summary>
    /// <param name="round">True for an angle that goes the short way round.</param>
    private double[]? Along(List<Key> track, float time, bool round = false)
    {
        if (track.Count == 0) return null;
        var a = Last(track, time);
        if (a < 0) return track[0].At;
        var from = track[a];
        var p = Last(track, from.Time - Apart);
        var b = First(track, from.Time + Apart);
        if (b < 0) return from.At;
        var to = track[b];
        var n = First(track, to.Time + Apart);

        var held = _cuts.Contains(to.Time);
        var starts = p < 0 || _stops.Contains(from.Time) || _cuts.Contains(from.Time) || held;
        var stops = n < 0 || _stops.Contains(to.Time) || held || _cuts.Contains(track[n].Time);
        var gone = (time - from.Time) / (to.Time - from.Time);
        var at = new double[from.At.Length];
        for (var i = 0; i < at.Length; i++)
        {
            var v0 = from.At[i];
            double Near(double v, double near) => round ? near + (short)(int)(v - near) : v;
            var v1 = held ? v0 : Near(to.At[i], v0);
            double m0 = 0, m1 = 0;
            if (!starts) m0 = (v1 - v0 + (v0 - Near(track[p].At[i], v0)) * ((to.Time - from.Time) / (from.Time - track[p].Time))) * 0.5;
            if (!stops) m1 = ((Near(track[n].At[i], v1) - v1) * ((to.Time - from.Time) / (track[n].Time - to.Time)) + (v1 - v0)) * 0.5;
            at[i] = Curve(gone, v0, v1, m0, m1);
        }

        return at;
    }

    private static int Last(List<Key> track, float time)
    {
        for (var i = track.Count - 1; i >= 0; i--)
        {
            if (track[i].Time <= time) return i;
        }

        return -1;
    }

    private static int First(List<Key> track, float time)
    {
        for (var i = 0; i < track.Count; i++)
        {
            if (track[i].Time >= time) return i;
        }

        return -1;
    }

    /// <summary>From <paramref name="from"/> to <paramref name="to"/> as <paramref name="t"/> goes from 0 to 1, setting out and arriving at these speeds (FUN_00131FB8).</summary>
    internal static double Curve(double t, double from, double to, double startSpeed, double endSpeed)
    {
        double t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * from + (3 * t2 - 2 * t3) * to + (t3 - 2 * t2 + t) * startSpeed + (t3 - t2) * endSpeed;
    }

    /// <summary>The angle of (x, y), 65536 to the whole circle (FUN_00130E48).</summary>
    internal static int Angle(double y, double x) => (int)(Math.Atan2(y, x) * (32768 / Math.PI));

    private static short Short(double v) => unchecked((short)(int)v);
}
