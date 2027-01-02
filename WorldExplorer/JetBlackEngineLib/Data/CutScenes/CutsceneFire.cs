// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutsceneFire.cs
//
// A level's open fires, as the game makes them: nothing but particles and a glow (FUN_001EB340, FUN_001EBA58). In every frame a fire lets go of one to
// four small pictures of a flame. Each lives a second, rises, shrinks from 12 units to 2 and goes out, and is added to the picture as light. The pictures
// are in the executable: an atlas of 16 at 0x002571A0, of which a flame is the first, and the glow at 0x002922E0.
//
// What a fire looks like in a frame is worked out from that frame alone, so a scene can be looked at anywhere. The game draws lots as it goes; ours are
// drawn from the frame and the fire, and so are the same each time.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

public enum CutsceneFireKind { Torch, Campfire, Pot, LowPot, Lamp, Candle, Signal }

/// <summary>A flame's picture in a frame.</summary>
/// <param name="Size">Half its width, in units.</param>
/// <param name="Age">How much of its life is over, from 0 to 1.</param>
public readonly record struct CutsceneFlame(CutscenePoint Place, double Size, double Age);

public sealed record CutsceneFire(CutsceneFireKind Kind, CutscenePoint Place, int Number)
{
    /// <summary>How long a flame lives, in frames.</summary>
    public const int Life = 50;

    /// <summary>The pictures in the executable: the atlas, four by four of 32 by 32, and the glow, 32 by 32.</summary>
    public const int AtlasAt = 0x002571A0, GlowAt = 0x002922E0;

    // a size in the game's own numbers, in units: it is 100 times as much, of 1,024 to the picture's half width at one unit off, and drawn twice as wide
    private const double SizeUnit = 100 * 2 / 1024.0;
    private const double FirstSize = 30 * SizeUnit, LastSize = 5 * SizeUnit, GlowSize = 120 * SizeUnit, GlowFlickers = 3.52 * SizeUnit;

    // the game's speeds are a 16th of 1.2 times theirs a frame; its rise is 0.95, times 1.44, over 256
    private const double Speed = 1.2 / 16, Rise = 0.95 * 1.44 / 256;

    /// <summary>A level's fires.</summary>
    public static IReadOnlyList<CutsceneFire> Of(CutsceneStage stage)
    {
        var fires = new List<CutsceneFire>();
        foreach (var o in stage.Objects ?? Array.Empty<ObjectData>())
        {
            CutsceneFireKind? kind = o.Name switch
            {
                "Torch" => CutsceneFireKind.Torch, "Campfire" => CutsceneFireKind.Campfire, "Firepot" => CutsceneFireKind.Pot, "Firepot2" => CutsceneFireKind.LowPot,
                "OilLamp" => CutsceneFireKind.Lamp, "Candle" or "Candle2" or "Candle3" => CutsceneFireKind.Candle, "SignalFire" => CutsceneFireKind.Signal, _ => null
            };
            if (kind is not { } known || o.Floats.Length < 3 || LevelObjects.Atoi(o.GetProperty("hide") ?? "0") != 0) continue;
            if (LevelObjects.IsPlace(o.Floats[0], o.Floats[1], o.Floats[2])) fires.Add(new CutsceneFire(known, new CutscenePoint(o.Floats[0], o.Floats[1], o.Floats[2]), fires.Count));
        }

        return fires;
    }

    // ───────────────────────────── chance ─────────────────────────────

    private static uint Mix(uint n)
    {
        n = unchecked((n ^ n >> 16) * 0x45D9F3B);
        n = unchecked((n ^ n >> 16) * 0x45D9F3B);
        return n ^ n >> 16;
    }

    /// <summary>From -1 to 1, and back to other values every 16 steps (FUN_00130808).</summary>
    private double Wavers(int step, int which)
    {
        double Value(int at) => Mix(unchecked((uint)(at * 31 + Number * 7919 + which * 104729))) / (double)uint.MaxValue * 2 - 1;
        var part = (step & 15) / 16.0;
        return Value(step >> 4) * (1 - part) + Value((step >> 4) + 1) * part;
    }

    private struct Lots
    {
        private uint _state;
        public Lots(uint seed) => _state = Mix(seed);

        /// <summary>A point in the ball of radius 1.</summary>
        public (double X, double Y, double Z) InBall()
        {
            while (true)
            {
                double x = Next(), y = Next(), z = Next();
                if (x * x + y * y + z * z <= 1) return (x, y, z);
            }
        }

        private double Next()
        {
            _state = unchecked(_state * 0x19660D + 0x3C6EF35F);
            return (_state >> 16) / 32768.0 - 1;
        }
    }

    // ───────────────────────────── what it looks like ─────────────────────────────

    /// <summary>The flames there are in a frame. The fire has burnt since long before the scene.</summary>
    public IEnumerable<CutsceneFlame> Flames(int frame)
    {
        if (Kind == CutsceneFireKind.Candle)
        {
            // (a candle's flame is a picture of its own in the game)
            yield return new CutsceneFlame(Place with { Z = Place.Z + 2 }, 2.2 + 0.25 * Wavers(frame * 8, 1), 0.1);
            yield break;
        }

        var (each, wide, above) = Kind switch
        {
            CutsceneFireKind.Pot => (3, 10.0, 5.0), CutsceneFireKind.LowPot => (1, 5.0, 10.0), CutsceneFireKind.Lamp => (4, 15.0, 10.0),
            CutsceneFireKind.Signal => (4, 22.0, 14.0), _ => (1, 2.0, -1.0)
        };
        for (var age = Life - 1; age >= 0; age--)
        {
            for (var k = 0; k < each; k++)
            {
                var lots = new Lots(unchecked((uint)((frame - age) * 4099 + k * 101 + Number * 65537)));
                var (vx, vy, vz) = lots.InBall();
                var (x, y, z) = lots.InBall();
                var from = new CutscenePoint(Place.X + x * wide, Place.Y + y * wide, Place.Z + Math.Abs(above < 0 ? 2 * z : z + above) - 12);
                var (up, size) = ((vz * 2 + 4.8) * Speed, Kind == CutsceneFireKind.Signal ? 2.0 : 1);
                yield return new CutsceneFlame(
                    new CutscenePoint(from.X + vx * 2 * Speed * age, from.Y + vy * 2 * Speed * age, from.Z + (up * age + Rise * age * age) * size),
                    (FirstSize + (LastSize - FirstSize) * age / Life) * size, age / (double)Life);
            }
        }
    }

    /// <summary>Its glow: a picture as large as this, half its width in units.</summary>
    public CutsceneFlame Glow(int frame)
    {
        var at = Place with { Z = Place.Z + (Kind is CutsceneFireKind.LowPot or CutsceneFireKind.Lamp ? 6 : -6) };
        var size = Kind switch { CutsceneFireKind.Candle => 0.35, CutsceneFireKind.Signal => 2, _ => 1.0 };
        return new CutsceneFlame(at, (GlowSize + GlowFlickers * Wavers(frame * 16, 5)) * size, 0);
    }

    /// <summary>A flame's colours as it is let go of and as it goes out, of 128 for its picture's own, and how solid it is.</summary>
    public static readonly (double R, double G, double B, double Solid) First = (0xEE, 0xD2, 100, 0xB4), Last = (0x69, 0x3F, 4, 0), OfGlow = (0xFF, 0x96, 0, 0x30);

    // ───────────────────────────── its light ─────────────────────────────

    public double DistanceTo(CutscenePoint p) => Math.Sqrt((p.X - Place.X) * (p.X - Place.X) + (p.Y - Place.Y) * (p.Y - Place.Y) + (p.Z - Place.Z) * (p.Z - Place.Z));

    /// <summary>How much of its light comes to a place: 1 beside it, and nothing beyond its reach.</summary>
    public double LightAt(CutscenePoint p, int frame)
    {
        if (Kind == CutsceneFireKind.Candle) return 0;
        var reach = Kind == CutsceneFireKind.Signal ? 300 : CutsceneLight.FireReach + CutsceneLight.FireFlickers * Wavers(frame * 16, 5);
        var far = DistanceTo(p);
        return far >= reach ? 0 : 1 - far * far / (reach * reach);
    }

    // ───────────────────────────── its pictures ─────────────────────────────

    /// <summary>
    /// A picture of the executable, or null when it isn't there: its width, its height, and four bytes a texel (blue, green, red, and how solid it is, 128
    /// being all of it).
    /// </summary>
    /// <param name="address">Where it is in memory: <see cref="AtlasAt"/> or <see cref="GlowAt"/>.</param>
    /// <param name="executable">Dark Alliance's PAL executable.</param>
    public static (int Width, int Height, byte[] Bgra)? Picture(byte[] executable, int address)
    {
        const int baseAddress = 0xFF000, gifAt = 0x80;
        var at = address - baseAddress;
        var side = address == AtlasAt ? 128 : 32;
        if (at + 0x20 > executable.Length || BitConverter.ToUInt16(executable, at) != side || BitConverter.ToUInt16(executable, at + 2) != side) return null;
        var length = gifAt + BitConverter.ToUInt16(executable, at + 6) * 16;
        if (at + length > executable.Length) return null;
        var tex = executable.AsSpan(at, length).ToArray();
        if (!Psmt8Texture.IsPsmt8(tex)) return null;
        var read = Psmt8Texture.Read(tex);
        var picture = new byte[side * side * 4];
        for (var i = 0; i < read.Indices.Length; i++)
        {
            var from = read.Indices[i] * 4;
            (picture[4 * i], picture[4 * i + 1], picture[4 * i + 2], picture[4 * i + 3]) =
                (read.Palette[from + 2], read.Palette[from + 1], read.Palette[from], read.Palette[from + 3]);
        }

        return (side, side, picture);
    }

    /// <summary>
    /// What a flame (or the glow) adds to the picture in a part of its life, as a picture of light: blue, green, red and 255, ready to be added.
    /// </summary>
    public static byte[] LightOf((int Width, int Height, byte[] Bgra) picture, int left, int top, int side, (double R, double G, double B, double Solid) color)
    {
        var light = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var from = ((top + y) * picture.Width + left + x) * 4;
                var to = (y * side + x) * 4;
                var solid = Math.Min(255, picture.Bgra[from + 3] * color.Solid / 128) / 128;
                byte Part(int i, double c) => (byte)Math.Clamp(Math.Min(255, picture.Bgra[from + i] * c / 128) * solid, 0, 255);
                (light[to], light[to + 1], light[to + 2], light[to + 3]) = (Part(0, color.B), Part(1, color.G), Part(2, color.R), 255);
            }
        }

        return light;
    }

    /// <summary>A flame's colour at an age.</summary>
    public static (double R, double G, double B, double Solid) ColorAt(double age) =>
        (First.R + (Last.R - First.R) * age, First.G + (Last.G - First.G) * age, First.B + (Last.B - First.B) * age, First.Solid + (Last.Solid - First.Solid) * age);

    /// <summary>Pictures to go by when the executable isn't at hand: a round soft light, in the game's sizes.</summary>
    public static (int Width, int Height, byte[] Bgra) PlainPicture(int side)
    {
        var picture = new byte[side * side * 4];
        for (var i = 0; i < side * side; i++)
        {
            double x = (i % 32 - 15.5) / 15.5, y = (i / side % 32 - 15.5) / 15.5;
            var near = Math.Max(0, 1 - Math.Sqrt(x * x + y * y));
            (picture[4 * i], picture[4 * i + 1], picture[4 * i + 2], picture[4 * i + 3]) = ((byte)(40 * near), (byte)(90 + 110 * near), 230, (byte)(120 * near * near));
        }

        return (side, side, picture);
    }
}
