// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Animation/AnimationLayers.cs
//
// The movements a character is in, one over the other, as the game plays them (FUN_00138C50, FUN_00138D28 and FUN_00138BB8 add one, FUN_001368D0
// goes on a frame, FUN_001375B0 makes the pose). A new movement goes on top and comes in over some frames. One that plays once goes out again at
// its end, and shows what is below; one that holds stays at its last frame; one that replaces takes away everything below once it is fully in.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Animation;

/// <summary>A movement a character is in: at which of its frames, and how much of it shows over what is below it (0 to 1).</summary>
public readonly record struct AnimationLayer(BgdaAnimation Movement, float Frame, float Weight);

public sealed class AnimationLayers
{
    /// <summary>What a movement does when it is over, and to those below it.</summary>
    [Flags]
    public enum Ways
    {
        /// <summary>It goes away at its end.</summary>
        Once = 0,
        Loop = 1,

        /// <summary>It takes away those below it once it is fully in.</summary>
        Replace = 2,

        /// <summary>It stays at its last frame.</summary>
        Hold = 4
    }

    /// <summary>The game's frames a second, and the movements' own frames to one of them: a movement has 60 a second.</summary>
    public const int FramesPerSecond = 50;

    public const float Step = 1.2f;

    /// <summary>The most a character can have; one more takes the place of the one on top.</summary>
    public const int Most = 8;

    private sealed class Layer
    {
        public BgdaAnimation Movement = null!;
        public float In, InStep, Out = 1, OutStep, Frame;
        public Ways Ways;
    }

    private readonly List<Layer> _layers = new();

    public int Count => _layers.Count;

    /// <summary>The movement at the bottom: the character's main one.</summary>
    public BgdaAnimation? Main => _layers.Count > 0 ? _layers[0].Movement : null;

    /// <summary>Starts with a movement, fully in.</summary>
    public void Set(BgdaAnimation movement, Ways ways)
    {
        if (_layers.Count < Most) _layers.Add(new Layer { Movement = movement, In = 1, Ways = ways });
    }

    /// <summary>A movement that comes in over <paramref name="seconds"/>.</summary>
    public void Push(BgdaAnimation movement, Ways ways, float seconds)
    {
        MakeRoom();
        _layers.Add(new Layer { Movement = movement, InStep = StepFor(seconds), Ways = ways });
    }

    /// <summary>A movement that plays once: in over <paramref name="inSeconds"/>, and out again over <paramref name="outSeconds"/>, to be gone as long before its end.</summary>
    public void PushOnce(BgdaAnimation movement, float inSeconds, float outSeconds)
    {
        MakeRoom();
        var step = StepFor(outSeconds);
        _layers.Add(new Layer
        {
            Movement = movement, InStep = StepFor(inSeconds), OutStep = -step, Out = (movement.Frames / 60f - outSeconds) * step * FramesPerSecond
        });
    }

    /// <summary>A movement that shows, at once, when the one on top is over.</summary>
    public void Queue(BgdaAnimation movement, Ways ways)
    {
        if (_layers.Count is 0 or >= Most) return;
        var top = _layers[^1];
        _layers.Add(new Layer { Movement = movement, In = 1, Ways = ways, Frame = top.Frame - top.Movement.Frames });
    }

    private void MakeRoom()
    {
        if (_layers.Count >= Most) _layers.RemoveAt(_layers.Count - 1);
    }

    private static float StepFor(float seconds) => seconds < 0.02f ? 1 : 1 / (seconds * FramesPerSecond);

    /// <summary>
    /// What the last frame went over of the movement on top, whose sounds and steps are the ones that count: from this frame of it up to, and not
    /// with, that one. Two when a movement went round, or when the one on top went away.
    /// </summary>
    public IReadOnlyList<(BgdaAnimation Movement, float From, float To)> Passed => _passed;

    private readonly List<(BgdaAnimation, float, float)> _passed = new();

    /// <summary>How far the movement on top is, and the one below it; below 0 for one that waits (<see cref="Queue"/>). Null when there is none.</summary>
    public float? TopFrame => _layers.Count > 0 ? _layers[^1].Frame : null;

    public float? SecondFrame => _layers.Count > 1 ? _layers[^2].Frame : null;

    /// <summary>Moves all of them on, or back, by part of a frame, without what that would set off: how the game keeps a talking movement with its voice.</summary>
    public void Shift(float frames)
    {
        foreach (var layer in _layers) layer.Frame += frames;
    }

    /// <summary>Goes on a game frame.</summary>
    /// <param name="rate">How many times as fast as they were made.</param>
    public void Advance(double rate = 1)
    {
        _passed.Clear();
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];
            var from = layer.Frame;
            layer.Frame += Step * (float)rate;
            if (layer.Frame < 0) continue;
            var onTop = i == _layers.Count - 1;
            if (onTop) _passed.Add((layer.Movement, from, layer.Frame));
            float length = Math.Max(1, layer.Movement.Frames);
            if (layer.Frame >= length)
            {
                if ((layer.Ways & Ways.Loop) != 0)
                {
                    if (onTop) _passed.Add((layer.Movement, 0, layer.Frame - length));
                    while (layer.Frame >= length) layer.Frame -= length;
                }
                else if ((layer.Ways & Ways.Hold) != 0)
                {
                    layer.Frame = length;
                }
                else
                {
                    (layer.Out, layer.OutStep) = (0, 0);
                }
            }

            layer.In += layer.InStep * (float)rate;
            layer.Out += layer.OutStep * (float)rate;
            if (layer.Out <= 0)
            {
                _layers.RemoveAt(i);
            }
            else if ((layer.Ways & Ways.Replace) != 0 && Math.Min(layer.In, layer.Out) >= 1 && i > 0)
            {
                _layers.RemoveRange(0, i);
                return;
            }
        }
    }

    /// <summary>Those that show, from the top down.</summary>
    public AnimationLayer[] Showing()
    {
        var showing = new List<AnimationLayer>();
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];
            var weight = Math.Clamp(Math.Min(layer.In, layer.Out), 0, 1);
            if (layer.Frame < 0 || weight <= 0) continue;
            showing.Add(new AnimationLayer(layer.Movement, layer.Frame, weight));
            if (weight >= 1) break;
        }

        return showing.ToArray();
    }

    // ───────────────────────────── the pose ─────────────────────────────

    /// <summary>
    /// Where each bone is, and how it is turned from its rest, with these movements one over the other; null when there are none.
    /// </summary>
    public static BgdaAnimation.Pose[]? World(IReadOnlyList<AnimationLayer> layers)
    {
        if (layers.Count == 0) return null;
        var first = layers[0].Movement;
        var pose = new BgdaAnimation.Pose[first.Bones];
        for (var i = 0; i < pose.Length; i++) pose[i] = At(first, layers[0].Frame, i);

        var left = 1 - layers[0].Weight;
        for (var k = 1; k < layers.Count && left > 0.001f; k++)
        {
            var layer = layers[k];
            if (layer.Movement.Bones != pose.Length) continue;
            var share = layer.Weight * left;
            left -= share;
            for (var i = 0; i < pose.Length; i++) pose[i] = Between(pose[i], At(layer.Movement, layer.Frame, i), share);
        }

        var parents = first.Parents;
        for (var i = 0; i < pose.Length; i++)
        {
            var turn = pose[i].Turn.Unit();
            if (parents[i] < 0)
            {
                pose[i] = new BgdaAnimation.Pose(pose[i].Place, turn);
                continue;
            }

            var parent = pose[parents[i]];
            pose[i] = new BgdaAnimation.Pose(parent.Turn.Apply(pose[i].Place) + parent.Place, (parent.Turn * turn).Unit());
        }

        return pose;
    }

    private static BgdaAnimation.Pose At(BgdaAnimation movement, float frame, int bone)
    {
        var whole = Math.Clamp((int)frame, 0, movement.Poses.Count - 1);
        var part = frame - whole;
        var pose = movement.Poses[whole][bone];
        return part <= 0 || whole + 1 >= movement.Poses.Count ? pose : Between(pose, movement.Poses[whole + 1][bone], part);
    }

    private static BgdaAnimation.Pose Between(BgdaAnimation.Pose a, BgdaAnimation.Pose b, double share)
    {
        var turn = a.Turn.Dot(b.Turn) < 0 ? b.Turn.Negative : b.Turn;
        double Mix(double x, double y) => x + (y - x) * share;
        return new BgdaAnimation.Pose(
            new BgdaAnimation.Place(Mix(a.Place.X, b.Place.X), Mix(a.Place.Y, b.Place.Y), Mix(a.Place.Z, b.Place.Z)),
            new BgdaAnimation.Turn(Mix(a.Turn.X, turn.X), Mix(a.Turn.Y, turn.Y), Mix(a.Turn.Z, turn.Z), Mix(a.Turn.W, turn.W)));
    }
}
