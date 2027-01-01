// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutsceneLight.cs
//
// The light on people and things, as the game has it (FUN_00106EE8, FUN_00106368, FUN_00106130). The level itself is drawn as it was painted.
//
// A level's objects.ob has three entries for it: charAmbient_Light, which is everywhere, charDirectional_Light, and charDirectional_LightD, where that
// comes from. Half of each colour is used, 128 of it being a texture's own brightness. A cutscene says how many tenths of the directional light there are
// (the New Game intro has 17). In the shade a quarter of it is left (BgdaLitGrid). To it come the three nearest fires.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>A colour of light: 1 shows a texture as bright as it is.</summary>
public readonly record struct LightColor(double R, double G, double B)
{
    public static LightColor operator +(LightColor a, LightColor b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    public static LightColor operator *(LightColor a, double by) => new(a.R * by, a.G * by, a.B * by);
}

public sealed class CutsceneLight
{
    private const double Full = 128, OfAmbient = 0.8;

    /// <summary>How far from a fire its light reaches, on average: it flickers by 22 units either way.</summary>
    public const double FireReach = 160, FireFlickers = 22;

    /// <summary>The light of a fire right beside it, and the signal fire's.</summary>
    private static readonly LightColor Fire = new(200 / Full, 150 / Full, 50 / Full), BigFire = new(250 / Full, 80 / Full, 30 / Full);

    private const int NearestFires = 3;

    private readonly LightColor _ambient, _direct;
    private readonly BgdaLitGrid? _lit;
    private readonly IReadOnlyList<CutsceneFire> _fires;

    /// <summary>Where the directional light comes from: the way to it, of length 1.</summary>
    public CutscenePoint From { get; }

    public CutsceneLight(CutsceneStage stage, double brightness)
    {
        (_lit, _fires) = (stage.Lit, CutsceneFire.Of(stage));
        ObjectData? Entry(string name) => stage.Objects?.LastOrDefault(o => o.Name == name && o.Floats.Length >= 3);

        // (what the game begins a level with, for one that has no such entry)
        int[] Half(string name, int else_) => Entry(name) is { } o ? o.Floats.Take(3).Select(f => Math.Clamp((int)(f * 0.5f), 0, 255)).ToArray() : new[] { else_, else_, else_ };
        var (ambient, direct) = (Half("charAmbient_Light", 0x20), Half("charDirectional_Light", 0x44));
        _ambient = new LightColor(ambient[0], ambient[1], ambient[2]) * (OfAmbient / Full);
        _direct = new LightColor(Math.Min(255, direct[0] * brightness), Math.Min(255, direct[1] * brightness), Math.Min(255, direct[2] * brightness)) * (1 / Full);
        var from = Entry("charDirectional_LightD")?.Floats ?? new float[] { 0, -1, 1 };
        var length = Math.Sqrt(from[0] * from[0] + from[1] * from[1] + from[2] * from[2]);
        From = length > 0 ? new CutscenePoint(from[0] / length, from[1] / length, from[2] / length) : new CutscenePoint(0, 0, 1);
    }

    /// <summary>
    /// The light on somebody: what there is all round, and what comes from <see cref="From"/>. The fires' light comes from their side in the game; here it is
    /// all round, as much as it is on average over somebody.
    /// </summary>
    /// <param name="middle">Half way up them.</param>
    /// <param name="frame">The frame, for how the fires flicker.</param>
    public (LightColor Around, LightColor Direct) On(CutscenePoint middle, int frame)
    {
        var around = _ambient;
        foreach (var (light, _) in _fires.Select(f => (f.LightAt(middle, frame), f.DistanceTo(middle))).Where(f => f.Item1 > 0).OrderBy(f => f.Item2).Take(NearestFires)
                     .Select(f => (f.Item1, f.Item2)))
            around += Fire * (light * AllRound);

        foreach (var big in _fires.Where(f => f.Kind == CutsceneFireKind.Signal))
            if (big.LightAt(middle, frame) is > 0 and var light) around += BigFire * (light * AllRound);
        return (around, _direct * (_lit?.At(middle.X, middle.Y) ?? 1));
    }

    /// <summary>How much of a light from one side falls on a round body on average, where it can be seen from.</summary>
    private const double AllRound = 0.4;
}
