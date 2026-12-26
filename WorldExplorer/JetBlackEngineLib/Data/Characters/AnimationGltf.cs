// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Characters/AnimationGltf.cs
//
// A movement from Blender into a Dark Alliance animation (.anm). Out goes with the model (CharacterGltf.Export with movements): the skeleton as the .anm
// files have it and an animation of each.
//
// Coming back, only the skeleton and its movement are read; the model in the file is another matter (CharacterGltf.Import). A joint is the bone whose number
// its name ends in. What a program does to the joints' own axes doesn't count (Blender turns them so that a bone lies along its length): a bone's turn is
// how far it is from its rest, which is what the game wants. The file is sampled 60 times a second, whatever its own keys are.
//
// The skeleton may be a new one, of up to 64 bones. The game finds a bone's parent by the order they are numbered in: the bones must be numbered from the root
// outwards, a bone and all that hangs on it before the next one beside it.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Armour;

namespace JetBlackEngineLib.Data.Characters;

/// <summary>What importing a movement gave.</summary>
public sealed record AnimationImport(byte[] Anm, string Name, int Bones, int Frames, double FurthestUnits, double FurthestDegrees)
{
    /// <summary>The skeleton isn't the old animation's: other bones, or in other places.</summary>
    public bool NewSkeleton { get; init; }

    /// <summary>The old animation's sounds, which go with this one at the same frames, and how many of them come after its end.</summary>
    public int Sounds { get; init; }

    public int SoundsTooLate { get; init; }

    /// <summary>What was read, for the question before it goes in.</summary>
    public string Describe()
    {
        var lines = new List<string> { $"“{Name}”: {Frames:N0} frames ({Frames / (double)BgdaAnimation.FramesPerSecond:0.0} seconds) of {Bones} bones, {Anm.Length:N0} bytes." };
        if (NewSkeleton) lines.Add("Its skeleton isn't the one this animation had. That is right for a new character; for one of the game's, its model won't fit.");
        if (FurthestUnits > 1 || FurthestDegrees > 5)
        {
            lines.Add($"A bone turns or moves faster than the game can follow (about 28 degrees a frame): it is up to {FurthestUnits:0.#} units and {FurthestDegrees:0} degrees behind.");
        }

        if (Sounds > 0) lines.Add($"The {(Sounds == 1 ? "sound" : $"{Sounds} sounds")} of the old one {(Sounds == 1 ? "stays at its frame" : "stay at their frames")}." +
                                  (SoundsTooLate > 0 ? $" {SoundsTooLate} of them come{(SoundsTooLate == 1 ? "s" : "")} after the new one has ended and won't be heard." : ""));
        return string.Join("\n", lines);
    }
}

public static class AnimationGltf
{
    /// <summary>A movement can't be longer: ten minutes.</summary>
    private const int LongestFrames = 36000;

    /// <summary>The names of the movements in a glTF file.</summary>
    public static IReadOnlyList<string> Movements(byte[] file)
    {
        using var doc = JsonDocument.Parse(ArmorGltf.Split(file).Json);
        return Names(doc.RootElement);
    }

    private static List<string> Names(JsonElement root) => root.TryGetProperty("animations", out var a)
        ? a.EnumerateArray().Select((x, i) => x.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } s ? s : $"animation {i + 1}").ToList()
        : new List<string>();

    /// <summary>
    /// The movement of <paramref name="names"/> that is meant for <paramref name="entry"/> ("nell_idle.anm"): the only one, or the one of its name, as far as
    /// Blender may have added to it ("nell_idle_Armature", "nell_idle.001"). -1 when that doesn't say.
    /// </summary>
    public static int Pick(IReadOnlyList<string> names, string entry)
    {
        if (names.Count == 1) return 0;
        var want = Path.GetFileNameWithoutExtension(entry);
        static string Plain(string name) => Regex.Replace(Regex.Replace(name, @"\.anm$|\.\d{3}$", "", RegexOptions.IgnoreCase), @"_Armature(\.\d{3})?$", "", RegexOptions.IgnoreCase);
        var same = Enumerable.Range(0, names.Count).Where(i => string.Equals(names[i], want, StringComparison.OrdinalIgnoreCase)).ToList();
        if (same.Count == 0) same = Enumerable.Range(0, names.Count).Where(i => string.Equals(Plain(Plain(names[i])), want, StringComparison.OrdinalIgnoreCase)).ToList();
        return same.Count == 1 ? same[0] : -1;
    }

    /// <summary>
    /// The movement in a glTF file as an animation file. <paramref name="old"/> is the animation it takes the place of: its sounds go with the new one.
    /// <paramref name="external"/> loads a .gltf's other files. Throws <see cref="InvalidDataException"/> with what's wrong.
    /// </summary>
    public static AnimationImport Import(byte[] file, int movement, byte[]? old = null, Func<string, byte[]?>? external = null)
    {
        var (json, glb) = ArmorGltf.Split(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement[] Array(string name) => root.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().ToArray() : System.Array.Empty<JsonElement>();
        var (nodes, skins, accessors, views, clips) = (Array("nodes"), Array("skins"), Array("accessors"), Array("bufferViews"), Array("animations"));
        if (clips.Length == 0) throw new InvalidDataException("The file has no animation. In Blender's glTF export, Animation must be ticked.");
        if (movement < 0 || movement >= clips.Length) throw new InvalidDataException("The file doesn't have that animation.");
        var buffers = Array("buffers").Select((b, i) =>
        {
            if (!b.TryGetProperty("uri", out var uri)) return glb ?? throw new InvalidDataException($"Buffer {i} has no data.");
            var s = uri.GetString() ?? "";
            return s.StartsWith("data:", StringComparison.Ordinal)
                ? Convert.FromBase64String(s[(s.IndexOf(',') + 1)..])
                : external?.Invoke(Uri.UnescapeDataString(s)) ?? throw new InvalidDataException($"The file's data is in \"{s}\", which isn't next to it.");
        }).ToArray();

        double[][] Accessor(int index)
        {
            var a = accessors[index];
            if (a.TryGetProperty("sparse", out _)) throw new InvalidDataException("Sparse accessors aren't supported.");
            var width = a.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, var t => throw new InvalidDataException($"Accessor type {t} isn't supported.") };
            var type = a.GetProperty("componentType").GetInt32();
            var size = type switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5126 => 4, _ => throw new InvalidDataException($"Component type {type} isn't supported.") };
            static int At(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetInt32() : 0;
            var view = views[a.GetProperty("bufferView").GetInt32()];
            var data = buffers[At(view, "buffer")];
            var start = At(view, "byteOffset") + At(a, "byteOffset");
            var stride = At(view, "byteStride") is > 0 and var st ? st : size * width;
            return Enumerable.Range(0, a.GetProperty("count").GetInt32()).Select(i => Enumerable.Range(0, width).Select(k =>
            {
                var o = start + i * stride + k * size;
                return type switch
                {
                    5120 => Math.Max((sbyte)data[o] / 127.0, -1),
                    5121 => data[o] / 255.0,
                    5122 => Math.Max(BitConverter.ToInt16(data, o) / 32767.0, -1),
                    5123 => BitConverter.ToUInt16(data, o) / 65535.0,
                    _ => BitConverter.ToSingle(data, o)
                };
            }).ToArray()).ToArray();
        }

        // the bones: the joints of the file's skins, by the numbers in their names
        string NodeName(int i) => nodes[i].TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        var parent = Enumerable.Repeat(-1, nodes.Length).ToArray();
        for (var i = 0; i < nodes.Length; i++)
            if (nodes[i].TryGetProperty("children", out var ch)) foreach (var c in ch.EnumerateArray()) parent[c.GetInt32()] = i;
        if (skins.Length == 0) throw new InvalidDataException("The file has no skeleton: export the armature with a mesh that it moves.");
        var joint = new Dictionary<int, (int Node, double[] InverseBind)>();
        foreach (var skin in skins)
        {
            var joints = skin.GetProperty("joints").EnumerateArray().Select(j => j.GetInt32()).ToArray();
            var inverse = skin.TryGetProperty("inverseBindMatrices", out var ib) ? Accessor(ib.GetInt32()) : joints.Select(_ => ArmorGltf.Identity()).ToArray();
            for (var k = 0; k < joints.Length; k++)
            {
                var name = NodeName(joints[k]);
                if (Regex.Match(name, @"(\d+)\s*$") is not { Success: true } m || !int.TryParse(m.Groups[1].Value, out var bone) || bone >= BgdaAnimation.MostBones)
                    throw new InvalidDataException($"The bone \"{name}\" has no number. The game knows bones by number: name them \"bone 00\", \"bone 01\" …");
                if (joint.TryGetValue(bone, out var had) && had.Node != joints[k]) throw new InvalidDataException($"Two bones have the number {bone}: \"{NodeName(had.Node)}\" and \"{name}\".");
                joint[bone] = (joints[k], inverse[k]);
            }
        }

        // their order: a parent before its children, and nothing between a bone and what hangs on it
        var number = joint.ToDictionary(j => j.Value.Node, j => j.Key);
        int Up(int bone)
        {
            for (var n = parent[joint[bone].Node]; n >= 0; n = parent[n]) if (number.TryGetValue(n, out var b)) return b;
            return -1;
        }

        // bones at the end that hang on nothing and that nothing hangs on are the model's, not the skeleton's, unless the old animation has them too
        var before = old != null && BgdaAnimation.Problem(old) == null ? BgdaAnimation.Read(old) : null;
        var count = joint.Keys.Max() + 1;
        if (joint.Keys.Any(b => Up(b) >= 0)) while (!joint.ContainsKey(count - 1) || (Up(count - 1) < 0 && !joint.Keys.Any(b => Up(b) == count - 1))) count--;
        if (before != null && before.Bones > count && Enumerable.Range(0, before.Bones).All(b => joint.ContainsKey(b) && Up(b) == before.Parents[b])) count = before.Bones;
        for (var b = 0; b < count; b++) if (!joint.ContainsKey(b)) throw new InvalidDataException($"There is no bone {b:00}: the bones must be numbered from 00 without a gap.");
        var depths = new int[count];
        for (var b = 0; b < count; b++)
        {
            var up = Up(b);
            if (up >= b) throw new InvalidDataException($"Bone {b:00} hangs on bone {up:00}: a bone must have a higher number than the one it hangs on.");
            depths[b] = up < 0 ? 0 : depths[up] + 1;
        }

        var parents = BgdaAnimation.ParentsOf(depths)!;
        for (var b = 0; b < count; b++)
            if (parents[b] != Up(b)) throw new InvalidDataException($"Bone {b:00} hangs on bone {Up(b):00}, but the game would hang it on bone {parents[b]:00}: all that hangs on a bone must be numbered right after it, before the next bone beside it.");

        // the movement: each node's own place, turn and size at any time
        var clip = clips[movement];
        var tracks = new Dictionary<(int Node, string Path), (double[] Times, double[][] Values, string How)>();
        var samplers = clip.GetProperty("samplers").EnumerateArray().ToArray();
        foreach (var channel in clip.GetProperty("channels").EnumerateArray())
        {
            var target = channel.GetProperty("target");
            if (!target.TryGetProperty("node", out var node)) continue;
            var sampler = samplers[channel.GetProperty("sampler").GetInt32()];
            tracks[(node.GetInt32(), target.GetProperty("path").GetString() ?? "")] = (Accessor(sampler.GetProperty("input").GetInt32()).Select(t => t[0]).ToArray(),
                Accessor(sampler.GetProperty("output").GetInt32()), sampler.TryGetProperty("interpolation", out var how) ? how.GetString() ?? "LINEAR" : "LINEAR");
        }

        var moving = tracks.Where(t => t.Value.Times.Length > 0).ToList();
        if (moving.Count == 0) throw new InvalidDataException("Nothing moves in the file's animation.");
        var (begin, end) = (moving.Min(t => t.Value.Times[0]), moving.Max(t => t.Value.Times[^1]));
        var frames = Math.Max(1, (int)Math.Round((end - begin) * BgdaAnimation.FramesPerSecond));
        if (frames > LongestFrames) throw new InvalidDataException($"The animation is {(end - begin) / 60:0} minutes long.");

        double[] LocalAt(int node, double time)
        {
            if (!tracks.Keys.Any(k => k.Node == node)) return ArmorGltf.Local(nodes[node]);
            double[] Get(string path, double[] otherwise) => tracks.TryGetValue((node, path), out var t) && t.Times.Length > 0 ? Sample(t, time, path == "rotation")
                : nodes[node].TryGetProperty(path, out var v) ? v.EnumerateArray().Select(x => x.GetDouble()).ToArray() : otherwise;
            return Matrix(Get("translation", new double[] { 0, 0, 0 }), Get("rotation", new double[] { 0, 0, 0, 1 }), Get("scale", new double[] { 1, 1, 1 }));
        }

        // the rest: where the skin has each joint
        var rest = new BgdaAnimation.Place[count];
        var toRest = new BgdaAnimation.Turn[count];
        for (var b = 0; b < count; b++)
        {
            var (place, turn, size) = Taken(Inverse(joint[b].InverseBind));
            if (Math.Abs(size - 1) > 0.02) throw new InvalidDataException($"The armature is {size:0.##} times its size: apply its scale (Object › Apply › Scale) and export it again.");
            (rest[b], toRest[b]) = (place, turn.Back);
        }

        var poses = new List<BgdaAnimation.Pose[]>();
        var smaller = 1.0;
        for (var f = 0; f <= frames; f++)
        {
            var time = begin + f / (double)BgdaAnimation.FramesPerSecond;
            var world = new Dictionary<int, double[]>();
            double[] World(int node)
            {
                if (!world.TryGetValue(node, out var m)) world[node] = m = parent[node] < 0 ? LocalAt(node, time) : ArmorGltf.Mul(World(parent[node]), LocalAt(node, time));
                return m;
            }

            var at = new BgdaAnimation.Pose[count];
            var pose = new BgdaAnimation.Pose[count];
            for (var b = 0; b < count; b++)
            {
                var (place, turn, size) = Taken(World(joint[b].Node));
                if (Math.Abs(size - 1) > Math.Abs(smaller - 1)) smaller = size;
                at[b] = new BgdaAnimation.Pose(place, (turn * toRest[b]).Unit());
                pose[b] = parents[b] < 0 ? at[b] : new BgdaAnimation.Pose(at[parents[b]].Turn.Back.Apply(place - at[parents[b]].Place), (at[parents[b]].Turn.Back * at[b].Turn).Unit());
            }

            poses.Add(pose);
        }

        if (Math.Abs(smaller - 1) > 0.02) throw new InvalidDataException("The animation changes a bone's size, which the game can't do: only turns and places.");
        var made = new BgdaAnimation(depths, rest, poses);
        var anm = made.Write(old);
        var (furthest, degrees) = BgdaAnimation.Read(anm).FurthestFrom(made);
        var sounds = old != null ? BgdaAnimation.Sounds(old) : System.Array.Empty<int>();
        return new AnimationImport(anm, Names(root)[movement], count, frames, furthest, degrees)
        {
            NewSkeleton = before != null && !CharacterFiles.SameSkeleton(before, made),
            Sounds = sounds.Count,
            SoundsTooLate = sounds.Count(f => f >= frames)
        };
    }

    /// <summary>A track's value at a time, as glTF says to work it out between its keys.</summary>
    private static double[] Sample((double[] Times, double[][] Values, string How) t, double time, bool turn)
    {
        var cubic = t.How == "CUBICSPLINE";
        double[] Key(int k) => t.Values[cubic ? 3 * k + 1 : k];
        var i = System.Array.BinarySearch(t.Times, time);
        if (i >= 0) return Key(i);
        i = ~i;
        if (i == 0) return Key(0);
        if (i == t.Times.Length) return Key(i - 1);
        if (t.How == "STEP") return Key(i - 1);
        var (a, b, span) = (Key(i - 1), Key(i), t.Times[i] - t.Times[i - 1]);
        var s = (time - t.Times[i - 1]) / span;
        if (cubic)
        {
            var (o, n) = (t.Values[3 * (i - 1) + 2], t.Values[3 * i]);
            double s2 = s * s, s3 = s2 * s;
            return a.Select((x, k) => (2 * s3 - 3 * s2 + 1) * x + (s3 - 2 * s2 + s) * span * o[k] + (3 * s2 - 2 * s3) * b[k] + (s3 - s2) * span * n[k]).ToArray();
        }

        if (!turn) return a.Select((x, k) => x + (b[k] - x) * s).ToArray();
        var dot = a.Select((x, k) => x * b[k]).Sum();
        var way = dot < 0 ? -1 : 1;
        var angle = Math.Acos(Math.Min(1, Math.Abs(dot)));
        var (p, q) = angle < 1e-4 ? (1 - s, s) : (Math.Sin((1 - s) * angle) / Math.Sin(angle), Math.Sin(s * angle) / Math.Sin(angle));
        return a.Select((x, k) => p * x + way * q * b[k]).ToArray();
    }

    /// <summary>A joint's matrix as a place and a turn in the game's axes, and how much it makes things bigger.</summary>
    private static (BgdaAnimation.Place Place, BgdaAnimation.Turn Turn, double Size) Taken(double[] m)
    {
        double Long(int c) => Math.Sqrt(m[4 * c] * m[4 * c] + m[4 * c + 1] * m[4 * c + 1] + m[4 * c + 2] * m[4 * c + 2]);
        var size = new[] { Long(0), Long(1), Long(2) };
        double R(int row, int c) => size[c] > 1e-9 ? m[4 * c + row] / size[c] : 0;
        double w = R(0, 0) + R(1, 1) + R(2, 2), x, y, z;
        if (w > 0)
        {
            var s = Math.Sqrt(w + 1) * 2;
            (w, x, y, z) = (s / 4, (R(2, 1) - R(1, 2)) / s, (R(0, 2) - R(2, 0)) / s, (R(1, 0) - R(0, 1)) / s);
        }
        else if (R(0, 0) > R(1, 1) && R(0, 0) > R(2, 2))
        {
            var s = Math.Sqrt(1 + R(0, 0) - R(1, 1) - R(2, 2)) * 2;
            (w, x, y, z) = ((R(2, 1) - R(1, 2)) / s, s / 4, (R(0, 1) + R(1, 0)) / s, (R(0, 2) + R(2, 0)) / s);
        }
        else if (R(1, 1) > R(2, 2))
        {
            var s = Math.Sqrt(1 + R(1, 1) - R(0, 0) - R(2, 2)) * 2;
            (w, x, y, z) = ((R(0, 2) - R(2, 0)) / s, (R(0, 1) + R(1, 0)) / s, s / 4, (R(1, 2) + R(2, 1)) / s);
        }
        else
        {
            var s = Math.Sqrt(1 + R(2, 2) - R(0, 0) - R(1, 1)) * 2;
            (w, x, y, z) = ((R(1, 0) - R(0, 1)) / s, (R(0, 2) + R(2, 0)) / s, (R(1, 2) + R(2, 1)) / s, s / 4);
        }

        var place = ArmorGltf.FromGltf(m[12], m[13], m[14]);
        var turn = ArmorGltf.FromGltf(x, y, z);
        return (new BgdaAnimation.Place(place.X, place.Y, place.Z), new BgdaAnimation.Turn(turn.X, turn.Y, turn.Z, w).Unit(), size.MaxBy(v => Math.Abs(v - 1)));
    }

    private static double[] Matrix(double[] t, double[] r, double[] s)
    {
        var n = Math.Sqrt(r.Sum(v => v * v));
        double x = r[0] / n, y = r[1] / n, z = r[2] / n, w = r[3] / n;
        return new[]
        {
            (1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y + z * w) * s[0], 2 * (x * z - y * w) * s[0], 0,
            2 * (x * y - z * w) * s[1], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z + x * w) * s[1], 0,
            2 * (x * z + y * w) * s[2], 2 * (y * z - x * w) * s[2], (1 - 2 * (x * x + y * y)) * s[2], 0,
            t[0], t[1], t[2], 1
        };
    }

    /// <summary>The inverse of a matrix that places, turns and sizes.</summary>
    private static double[] Inverse(double[] m)
    {
        double a = m[0], b = m[4], c = m[8], d = m[1], e = m[5], f = m[9], g = m[2], h = m[6], i = m[10];
        var det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-12) throw new InvalidDataException("The file's skeleton can't be read.");
        var r = new[]
        {
            (e * i - f * h) / det, (f * g - d * i) / det, (d * h - e * g) / det, 0,
            (c * h - b * i) / det, (a * i - c * g) / det, (b * g - a * h) / det, 0,
            (b * f - c * e) / det, (c * d - a * f) / det, (a * e - b * d) / det, 0,
            0, 0, 0, 1
        };
        for (var k = 0; k < 3; k++) r[12 + k] = -(r[k] * m[12] + r[4 + k] * m[13] + r[8 + k] * m[14]);
        return r;
    }
}
