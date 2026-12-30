// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Animation/BgdaAnimation.cs
//
// A Dark Alliance animation (.anm): a skeleton, and where each of its bones is at every frame. Read as BdgaAnmDecoder reads it, and written, which that
// can't.
//
// The file: a header of 0x60 bytes, a byte for each bone (how many bones it is from the root: its parent is the last bone before it that is one nearer),
// the rest places at the next multiple of 32 (s16 x -64, 8 bytes a bone), the first pose (14 bytes a bone: place in 1/64 from the parent, turn w x y z in
// 1/4096), then the movement: a record is the frames since the last one, the bone (0x80 a turn, else a place; 0x40 bytes, else shorts) and its new speed, a
// turn's in 1/131072 a frame and a place's in 1/512. A speed holds until the bone's next record. After it, for most, the sounds: a table of names at +0x34
// and when they are heard at +0x38, both by their offset in the file.
//
// The game stops at a record it never reaches: FF 7F. It has no other end, so no two records may be more than 254 frames apart, and the last one no further
// from the end. The frames in the header are one less than the poses: in a loop the last pose is the first again. It plays 60 a second.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.Animation;

public sealed class BgdaAnimation
{
    public const int FramesPerSecond = 60, MostBones = 64;
    private const int HeaderSize = 0x60;

    /// <summary>A place in the game's units, z up.</summary>
    public readonly record struct Place(double X, double Y, double Z)
    {
        public static Place operator +(Place a, Place b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Place operator -(Place a, Place b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    }

    /// <summary>A turn, as a unit quaternion.</summary>
    public readonly record struct Turn(double X, double Y, double Z, double W)
    {
        public static readonly Turn None = new(0, 0, 0, 1);

        public static Turn operator *(Turn a, Turn b) => new(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        public Turn Back => new(-X, -Y, -Z, W);
        public Turn Negative => new(-X, -Y, -Z, -W);
        public double Dot(Turn o) => X * o.X + Y * o.Y + Z * o.Z + W * o.W;

        public Turn Unit()
        {
            var n = Math.Sqrt(Dot(this));
            return n > 1e-12 ? new Turn(X / n, Y / n, Z / n, W / n) : None;
        }

        public Place Apply(Place p)
        {
            var q = this * new Turn(p.X, p.Y, p.Z, 0) * Back;
            return new Place(q.X, q.Y, q.Z);
        }

        /// <summary>The angle between two turns, in degrees.</summary>
        public double DegreesFrom(Turn o) => 2 * Math.Acos(Math.Min(1, Math.Abs(Unit().Dot(o.Unit())))) * 180 / Math.PI;
    }

    /// <summary>Where a bone is, from its parent.</summary>
    public readonly record struct Pose(Place Place, Turn Turn);

    /// <param name="depths">How many bones each is from the root (0: a root).</param>
    /// <param name="rest">Where each bone is in the model as it is stored: the model's vertices go by these.</param>
    /// <param name="poses">[frame][bone], from the parent; at least two frames. In a loop the last is the first again.</param>
    public BgdaAnimation(IReadOnlyList<int> depths, IReadOnlyList<Place> rest, IReadOnlyList<Pose[]> poses)
    {
        if (depths.Count is 0 or > MostBones) throw new ArgumentException($"An animation has 1 to {MostBones} bones.");
        if (rest.Count != depths.Count || poses.Any(p => p.Length != depths.Count)) throw new ArgumentException("Every bone needs a rest place, and a pose in every frame.");
        if (poses.Count < 2) throw new ArgumentException("An animation needs at least two poses.");
        Depths = depths;
        Rest = rest;
        Poses = poses;
        Parents = ParentsOf(depths) ?? throw new ArgumentException("A bone is more than one step further from the root than the bone before it.");
    }

    public IReadOnlyList<int> Depths { get; }

    /// <summary>Each bone's parent, -1 for a root.</summary>
    public IReadOnlyList<int> Parents { get; }

    public IReadOnlyList<Place> Rest { get; }
    public IReadOnlyList<Pose[]> Poses { get; }
    public int Bones => Depths.Count;

    /// <summary>The frames the header says: one less than the poses.</summary>
    public int Frames => Poses.Count - 1;

    /// <summary>The parents that go with these depths, or null when they don't make a skeleton.</summary>
    public static int[]? ParentsOf(IReadOnlyList<int> depths)
    {
        var last = new List<int>();
        var parents = new int[depths.Count];
        for (var i = 0; i < depths.Count; i++)
        {
            if (depths[i] < 0 || depths[i] > last.Count) return null;
            parents[i] = depths[i] == 0 ? -1 : last[depths[i] - 1];
            last.RemoveRange(depths[i], last.Count - depths[i]);
            last.Add(i);
        }

        return parents;
    }

    /// <summary>Where each bone is in the world at a frame, and how it is turned from its rest.</summary>
    public Pose[] World(int frame)
    {
        var world = new Pose[Bones];
        for (var i = 0; i < Bones; i++)
        {
            var (place, turn) = Poses[frame][i];
            turn = turn.Unit();
            world[i] = Parents[i] < 0 ? new Pose(place, turn) : new Pose(world[Parents[i]].Turn.Apply(place) + world[Parents[i]].Place, (world[Parents[i]].Turn * turn).Unit());
        }

        return world;
    }

    // ───────────────────────────── reading ─────────────────────────────

    /// <summary>Why these bytes aren't an animation that can be read here, or null.</summary>
    public static string? Problem(byte[] anm)
    {
        try
        {
            Read(anm);
            return null;
        }
        catch (InvalidDataException ex)
        {
            return ex.Message;
        }
    }

    public static BgdaAnimation Read(byte[] anm)
    {
        InvalidDataException No() => new("This isn't one of the game's animations.");
        if (anm.Length < HeaderSize) throw No();
        int bones = I32(anm, 0), frames = I32(anm, 4), first = I32(anm, 8), rests = I32(anm, 0xC), depthsAt = I32(anm, 0x10);
        if (bones is < 1 or > MostBones || frames is < 1 or > 100000 || depthsAt < 0x14 || depthsAt + bones > anm.Length || rests < 0 || rests + 8 * bones > anm.Length ||
            first < 0 || first + 14 * bones > anm.Length) throw No();
        var depths = Enumerable.Range(0, bones).Select(i => (int)anm[depthsAt + i]).ToArray();
        if (ParentsOf(depths) == null) throw No();
        var rest = Enumerable.Range(0, bones).Select(i => new Place(-S16(anm, rests + 8 * i) / 64.0, -S16(anm, rests + 8 * i + 2) / 64.0, -S16(anm, rests + 8 * i + 4) / 64.0)).ToArray();

        // each bone's place and turn at its last record, and its speeds since
        var place = new double[bones][];
        var turn = new double[bones][];
        for (var i = 0; i < bones; i++)
        {
            var o = first + 14 * i;
            place[i] = new[] { S16(anm, o) / 64.0, S16(anm, o + 2) / 64.0, S16(anm, o + 4) / 64.0 };
            turn[i] = new[] { S16(anm, o + 8) / 4096.0, S16(anm, o + 10) / 4096.0, S16(anm, o + 12) / 4096.0, S16(anm, o + 6) / 4096.0 };
        }

        var (placeSpeed, turnSpeed) = (Enumerable.Range(0, bones).Select(_ => new double[3]).ToArray(), Enumerable.Range(0, bones).Select(_ => new double[4]).ToArray());
        var poses = new List<Pose[]>();
        void Reach(int frame)
        {
            for (; poses.Count < frame; Step())
                poses.Add(Enumerable.Range(0, bones).Select(i => new Pose(new Place(place[i][0], place[i][1], place[i][2]), new Turn(turn[i][0], turn[i][1], turn[i][2], turn[i][3]))).ToArray());
        }

        void Step()
        {
            for (var i = 0; i < bones; i++)
            {
                for (var k = 0; k < 3; k++) place[i][k] += placeSpeed[i][k];
                for (var k = 0; k < 4; k++) turn[i][k] += turnSpeed[i][k];
            }
        }

        var at = first + 14 * bones;
        var now = 0;
        while (at + 1 < anm.Length && now + anm[at] < frames)
        {
            now += anm[at];
            Reach(now);
            var what = anm[at + 1];
            var bone = what & 0x3F;
            var isTurn = (what & 0x80) != 0;
            var small = (what & 0x40) != 0;
            var count = isTurn ? 4 : 3;
            at += 2;
            if (bone >= bones || at + count * (small ? 1 : 2) > anm.Length) throw No();
            var v = Enumerable.Range(0, count).Select(k => small ? (sbyte)anm[at + k] : S16(anm, at + 2 * k)).Select(x => (double)x).ToArray();
            at += count * (small ? 1 : 2);
            if (isTurn) turnSpeed[bone] = new[] { v[1] / 131072, v[2] / 131072, v[3] / 131072, v[0] / 131072 };
            else placeSpeed[bone] = v.Select(x => x / 512).ToArray();
        }

        Reach(frames + 1);
        return new BgdaAnimation(depths, rest, poses);
    }

    /// <summary>The frames an animation file's sounds are heard at.</summary>
    public static IReadOnlyList<int> Sounds(byte[] anm)
    {
        var frames = new List<int>();
        if (SoundsOf(anm) == null) return frames;
        for (var o = I32(anm, 0x38); o + 28 <= anm.Length && I32(anm, o) != int.MaxValue; o += 28) frames.Add(I32(anm, o));
        return frames;
    }

    /// <summary>Where the sounds begin in the file, when it has them and they are laid out as the game's are.</summary>
    internal static int? SoundsOf(byte[] anm)
    {
        if (anm.Length < HeaderSize) return null;
        int names = I32(anm, 0x34), events = I32(anm, 0x38);
        if (names < HeaderSize || events < names || events + 4 > anm.Length || names % 4 != 0) return null;
        for (var o = names; o + 8 <= events; o += 8)
        {
            var name = I32(anm, o);
            if (name == 0) return names;
            if (name < names || name >= anm.Length) return null;
        }

        return null;
    }

    // ───────────────────────────── writing ─────────────────────────────

    /// <summary>
    /// The animation as a file. With <paramref name="soundsFrom"/>, an animation file, its sounds go with the new movement, at the same frames.
    /// </summary>
    public byte[] Write(byte[]? soundsFrom = null)
    {
        var records = new List<(int Frame, int Bone, bool Turn, int[] Speed)>();
        var start = new List<byte>();
        for (var i = 0; i < Bones; i++)
        {
            var bone = i;
            var close = Depths[i] <= 4 && Parents.Contains(i) ? 0.6 : 1.0;       // what much hangs on is kept closer
            var turns = Continuous(Poses.Select(p => p[bone].Turn.Unit()));
            var (q, speeds) = Fit(turns.Select(t => new[] { t.X, t.Y, t.Z, t.W }).ToArray(), 4096, 131072, 0.0013 * close);
            var prev = new int[4];
            foreach (var (frame, v) in speeds)
            {
                if (!v.SequenceEqual(prev)) records.Add((frame, i, true, new[] { v[3], v[0], v[1], v[2] }));
                prev = v;
            }

            var (p, moves) = Fit(Poses.Select(x => new[] { x[bone].Place.X, x[bone].Place.Y, x[bone].Place.Z }).ToArray(), 64, 512, 0.02);
            prev = new int[3];
            foreach (var (frame, v) in moves)
            {
                if (!v.SequenceEqual(prev)) records.Add((frame, i, false, v));
                prev = v;
            }

            foreach (var x in new[] { p[0] * 64, p[1] * 64, p[2] * 64, q[3] * 4096, q[0] * 4096, q[1] * 4096, q[2] * 4096 }) start.AddRange(BitConverter.GetBytes(Short(x, "A bone is too far from its parent")));
        }

        var ordered = records.OrderBy(r => r.Frame).ThenBy(r => r.Bone).ThenBy(r => r.Turn).ToList();
        var stream = new List<byte>();
        var now = 0;
        var rootSpeed = new[] { 0, 0, 0, 0 };
        void Add(int frame, int bone, bool turn, int[] speed)
        {
            var small = speed.All(x => x is >= -128 and <= 127);
            stream.Add((byte)(frame - now));
            stream.Add((byte)(bone | (turn ? 0x80 : 0) | (small ? 0x40 : 0)));
            foreach (var x in speed)
            {
                if (small) stream.Add((byte)(sbyte)x);
                else stream.AddRange(BitConverter.GetBytes((short)x));
            }

            now = frame;
        }

        // the first bone's speed said again where nothing changes for long
        void Until(int frame)
        {
            while (frame - now > LongestGap) Add(now + LongestGap, 0, true, rootSpeed);
        }

        foreach (var (frame, bone, turn, speed) in ordered)
        {
            Until(frame);
            Add(frame, bone, turn, speed);
            if (bone == 0 && turn) rootSpeed = speed;
        }

        Until(Frames - 1);
        stream.AddRange(new byte[] { 0xFF, 0x7F });

        var rests = (HeaderSize + Bones + 31) / 32 * 32;
        var first = rests + 8 * Bones;
        var file = new List<byte>(new byte[HeaderSize]);
        file.AddRange(Depths.Select(d => (byte)d));
        file.AddRange(new byte[rests - file.Count]);
        foreach (var r in Rest)
        {
            foreach (var x in new[] { r.X, r.Y, r.Z }) file.AddRange(BitConverter.GetBytes(Short(-x * 64, "A bone is too far from the model's middle")));
            file.AddRange(new byte[2]);
        }

        file.AddRange(start);
        file.AddRange(stream);
        while (file.Count % 4 != 0) file.Add(0);
        int names = 0, events = 0, kind = 0;
        if (soundsFrom != null && SoundsOf(soundsFrom) is { } from)
        {
            var tail = soundsFrom[from..];
            var moved = file.Count - from;
            for (var o = 0; I32(tail, o) != 0; o += 8) BitConverter.TryWriteBytes(tail.AsSpan(o, 4), I32(tail, o) + moved);
            (names, events, kind) = (from + moved, I32(soundsFrom, 0x38) + moved, I32(soundsFrom, 0x3C));
            file.AddRange(tail);
        }

        var made = file.ToArray();
        foreach (var (o, v) in new[] { (0, Bones), (4, Frames), (8, first), (0xC, rests), (0x10, HeaderSize), (0x34, names), (0x38, events), (0x3C, kind) }) BitConverter.TryWriteBytes(made.AsSpan(o, 4), v);
        return made;
    }

    /// <summary>The most frames between two records.</summary>
    private const int LongestGap = 250;

    /// <summary>The furthest a joint of <paramref name="other"/> is from where this has it, in units, and the furthest a bone is turned, in degrees.</summary>
    public (double Units, double Degrees) FurthestFrom(BgdaAnimation other)
    {
        var (units, degrees) = (0.0, 0.0);
        for (var f = 0; f < Math.Min(Poses.Count, other.Poses.Count); f++)
        {
            var (a, b) = (World(f), other.World(f));
            for (var i = 0; i < Bones; i++) (units, degrees) = (Math.Max(units, (a[i].Place - b[i].Place).Length), Math.Max(degrees, a[i].Turn.DegreesFrom(b[i].Turn)));
        }

        return (units, degrees);
    }

    /// <summary>A quaternion and its negative are the same turn; these are the ones each nearest to the last, so that a speed between two is the short way.</summary>
    private static List<Turn> Continuous(IEnumerable<Turn> turns)
    {
        var made = new List<Turn>();
        foreach (var t in turns) made.Add(made.Count > 0 && made[^1].Dot(t) < 0 ? t.Negative : t);
        return made;
    }

    /// <summary>
    /// The start and the speeds, from which frame, with which the game goes along a curve and is never further from it than <paramref name="near"/>. Each speed
    /// is worked out from where the game will have got to by then, so nothing adds up.
    /// </summary>
    private static (double[] Start, List<(int Frame, int[] Speed)> Speeds) Fit(double[][] curve, double startScale, double scale, double near)
    {
        var now = curve[0].Select(x => Math.Round(x * startScale) / startScale).ToArray();
        var start = (double[])now.Clone();
        var speeds = new List<(int, int[])>();
        var at = 0;
        while (at < curve.Length - 1)
        {
            (int To, int[] Speed) best = (at + 1, Speed(at + 1));
            for (var to = at + 2; to < curve.Length && to <= at + 120; to++)
            {
                var v = Speed(to);
                if (!Close(v, to)) break;
                best = (to, v);
            }

            speeds.Add((at, best.Speed));
            for (var k = 0; k < now.Length; k++) now[k] += best.Speed[k] / scale * (best.To - at);
            at = best.To;
        }

        return (start, speeds);

        int[] Speed(int to) => now.Select((x, k) => (int)Math.Clamp(Math.Round((curve[to][k] - x) / (to - at) * scale), short.MinValue, short.MaxValue)).ToArray();

        bool Close(int[] v, int to)
        {
            for (var f = at + 1; f <= to; f++)
            for (var k = 0; k < now.Length; k++)
                if (Math.Abs(now[k] + v[k] / scale * (f - at) - curve[f][k]) > near) return false;
            return true;
        }
    }

    private static short Short(double v, string what) =>
        Math.Round(v) is >= short.MinValue and <= short.MaxValue and var r ? (short)r : throw new InvalidDataException(what + ": the game can't hold it.");

    private static int I32(byte[] b, int o) => BitConverter.ToInt32(b, o);
    private static short S16(byte[] b, int o) => BitConverter.ToInt16(b, o);
}
