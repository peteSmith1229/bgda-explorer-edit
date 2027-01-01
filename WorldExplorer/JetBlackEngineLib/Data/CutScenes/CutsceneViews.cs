// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutsceneViews.cs
//
// Putting a view that somebody flew the camera to in a cutscene's keyframes.
//
// The camera has three tracks, Position, Turn and Tilt, and the game's own scenes nearly always give all three a keyframe at the same time. So does this: it
// changes those that are there and adds those that aren't. What it must not do is change the shots on either side. A track without a keyframe at a Cut goes on
// from the one shot into the next (the Tilt of ethoncell.cut does), so that one is given a keyframe there, with what it was.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>Where in a cutscene a view would be put.</summary>
/// <param name="Time">The time its keyframes have or get.</param>
/// <param name="HasKeyframes">The camera has a Position, Turn or Tilt at that time already, which are changed.</param>
/// <param name="HasCut">There is a Cut at that time already.</param>
/// <param name="Earlier">When none is there: the time of the last ones before it, which could be changed instead. Null when there are none.</param>
/// <param name="LooksAt">The member of the cast a Look at turns the camera to at that time, or -1: Turn and Tilt don't count then.</param>
/// <param name="LooksNext">The member a later Look at is turning it to, or -1.</param>
public sealed record CutsceneViewSpot(float Time, bool HasKeyframes, bool HasCut, float? Earlier, int LooksAt, int LooksNext);

/// <summary>What was done to put a view in a cutscene.</summary>
/// <param name="Position">The keyframe with its place.</param>
/// <param name="Changed">Every keyframe that holds some of it, old and new.</param>
/// <param name="HasDirection">False when only its place was stored, because a Look at says where the camera looks.</param>
/// <param name="Kept">How many keyframes were added besides, so that what comes before and after stays as it was.</param>
public sealed record CutsceneStoredView(CutsceneKeyframe Position, IReadOnlyList<CutsceneKeyframe> Changed, bool HasDirection, int Kept);

public static class CutsceneViews
{
    private const short Position = 0, Turn = 1, Tilt = 2, SmoothStop = 4, CutAction = 5;
    private const float Apart = CutsceneCamera.Apart, Frame = 1f / CutscenePlayback.FramesPerSecond;

    /// <summary>
    /// Where a view goes that is stored while the scene's clock says <paramref name="time"/>: to the camera's keyframes that were done in that frame, or else to
    /// new ones at that time.
    /// </summary>
    public static CutsceneViewSpot Find(EditableCutscene cutscene, float time)
    {
        var all = OfCamera(cutscene).Where(k => k.Action is Position or Turn or Tilt or SmoothStop or CutAction).ToList();
        time = Math.Clamp(time, 0, cutscene.Duration);
        if (all.LastOrDefault(k => k.Time <= time && k.Time > time - Frame * 1.025f) is { } here) time = here.Time;
        else if (all.FirstOrDefault(k => k.Time > time) is { } next && next.Time - time < Frame * 0.75f)
        {
            // right before the next ones, such as a Cut: a little earlier, or the game would take them for one
            time = Math.Max(0, next.Time - Frame);
            if (all.LastOrDefault(k => k.Time < next.Time && Near(k.Time, time)) is { } there) time = there.Time;
        }

        var views = all.Where(k => k.Action is Position or Turn or Tilt).ToList();
        var has = views.Any(k => Near(k.Time, time));
        var (member, then) = new CutsceneCamera(cutscene.Keyframes).LooksAt(time);
        return new CutsceneViewSpot(time, has, all.Any(k => k.Action == CutAction && Near(k.Time, time)),
            has ? null : views.LastOrDefault(k => k.Time < time)?.Time, member, then);
    }

    /// <summary>
    /// Puts a view in the camera's keyframes at a time (one that <see cref="Find"/> gave): changes the Position, Turn and Tilt that are there and adds those that
    /// aren't. Only the Position when a Look at says where the camera looks.
    /// </summary>
    /// <param name="cut">The camera jumps to it: a Cut is added when there is none.</param>
    public static CutsceneStoredView Store(EditableCutscene cutscene, float time, CutsceneView view, bool cut = false)
    {
        var before = new CutsceneCamera(cutscene.Keyframes);
        var hasDirection = before.LooksAt(time).Member < 0;
        var cuts = OfCamera(cutscene).Where(k => k.Action == CutAction).Select(k => k.Time).Distinct().ToList();
        var newCut = cut && !cuts.Any(c => Near(c, time));
        var kept = new List<(float Time, short Action)>();
        foreach (var track in hasDirection ? new[] { Position, Turn, Tilt } : new[] { Position })
        {
            var times = OfCamera(cutscene).Where(k => k.Action == track).Select(k => k.Time).ToList();
            if (times.Count == 0) continue;
            var last = times.Where(t => t < time && !Near(t, time)).DefaultIfEmpty(-1).Max();
            var next = times.Where(t => t > time && !Near(t, time)).DefaultIfEmpty(float.PositiveInfinity).Min();

            // the shot before this one, and the one after it, where they have no keyframe of their own
            foreach (var c in cuts.Where(c => c < time && !Near(c, time) && c >= last + Apart).TakeLast(1)) Keep(c, track);
            foreach (var c in cuts.Where(c => c > time && !Near(c, time) && c <= next - Apart).Take(1)) Keep(c, track);

            // up to a Cut the camera stands still: one that moved gets a keyframe right before it
            var from = cuts.Where(c => c < time && !Near(c, time)).Append(last).Max();
            if (newCut && from >= 0 && time - Frame >= from + Apart && !Of(before.Own(time - Frame), track).SequenceEqual(Of(before.Own(from), track))) Keep(time - Frame, track);
        }

        cutscene.RequireRoom(kept.Count + 4);
        var changed = new List<CutsceneKeyframe>();
        Put(Position);
        if (hasDirection)
        {
            Put(Turn);
            Put(Tilt);
        }

        foreach (var (at, track) in kept) cutscene.AddCamera(at, track, Of(before.Own(at), track));
        if (newCut) cutscene.AddCamera(time, CutAction);
        return new CutsceneStoredView(changed[0], changed, hasDirection, kept.Count);

        void Keep(float at, short track) => kept.Add((at, track));

        void Put(short track)
        {
            var values = Of(view, track);
            var there = OfCamera(cutscene).Where(k => k.Action == track && Near(k.Time, time)).ToList();
            foreach (var k in there)
            {
                for (var i = 0; i < values.Length; i++) k.SetParameter(i, values[i]);
            }

            if (there.Count == 0) there.Add(cutscene.AddCamera(time, track, values));
            changed.AddRange(there);
        }
    }

    private static IEnumerable<CutsceneKeyframe> OfCamera(EditableCutscene cutscene) => cutscene.Keyframes.Where(k => k.Actor == CutsceneActions.CameraActor);

    private static bool Near(float a, float b) => Math.Abs(a - b) < Apart;

    /// <summary>What a track's keyframe holds for a view.</summary>
    private static int[] Of(CutsceneView view, short track) => track switch
    {
        Position => new[] { Whole(view.Place.X), Whole(view.Place.Y), Whole(view.Place.Z) },
        Turn => new int[] { view.Turn },
        _ => new int[] { view.Tilt }
    };

    private static int Whole(double v) => (int)Math.Round(v);
}

/// <summary>The camera in somebody's hands: it turns, tilts and flies from where it was.</summary>
public sealed class CutsceneFlight
{
    /// <summary>How fast it flies, in units a second (a hero is 72 tall), and how many times that in a hurry.</summary>
    public const double Speed = 260, Hurry = 4;

    private const double MostTilt = 88, Furthest = 1e6;

    private double _x, _y, _z, _turn, _tilt;

    public CutsceneFlight(CutsceneView from) => (_x, _y, _z, _turn, _tilt) = (from.Place.X, from.Place.Y, from.Place.Z, from.TurnDegrees, from.TiltDegrees);

    /// <summary>A few steps in front of somebody who faces this way, and looking at them: for a scene that doesn't say where its camera is.</summary>
    public static CutsceneFlight Before(CutscenePoint middle, double facingDegrees)
    {
        const double away = 240, above = 60;
        var (sin, cos) = Math.SinCos(facingDegrees * Math.PI / 180);
        return new CutsceneFlight(new CutsceneView(new CutscenePoint(middle.X + cos * away, middle.Y + sin * away, middle.Z + above),
            Angle(Math.Atan2(-cos, -sin) * 180 / Math.PI), Angle(Math.Atan2(above, away) * 180 / Math.PI)));
    }

    /// <summary>What it shows now, as a keyframe would hold it but for the place, which that holds in whole units.</summary>
    public CutsceneView View => new(new CutscenePoint(_x, _y, _z), Angle(_turn), Angle(_tilt));

    /// <summary>Turns it to the right and tilts it down, in degrees.</summary>
    public void Look(double right, double down)
    {
        _turn = Math.IEEERemainder(_turn + right, 360);
        _tilt = Math.Clamp(_tilt + down, -MostTilt, MostTilt);
    }

    /// <summary>Flies the way it looks, to its right, and straight up, in units.</summary>
    public void Go(double ahead, double right, double up)
    {
        var look = View.Direction;
        Move(look.X * ahead, look.Y * ahead, look.Z * ahead + up);
        Slide(right, 0);
    }

    /// <summary>Moves it to the right and up as the picture has it, in units.</summary>
    public void Slide(double right, double up)
    {
        var (sin, cos) = Math.SinCos(_turn * Math.PI / 180);
        var above = View.Up;
        Move(cos * right + above.X * up, -sin * right + above.Y * up, above.Z * up);
    }

    private void Move(double x, double y, double z) => (_x, _y, _z) =
        (Math.Clamp(_x + x, -Furthest, Furthest), Math.Clamp(_y + y, -Furthest, Furthest), Math.Clamp(_z + z, -Furthest, Furthest));

    private static short Angle(double degrees) => (short)CutsceneActions.FromDegrees(degrees);
}
