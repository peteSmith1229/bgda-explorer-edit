// ═══════════════════════════════════════════════════════════════════════════════
// glTF 2.0 for ARMOR.YAK pieces and the characters wearing them, to model armour in Blender (or any
// tool that reads and writes glTF) and bring it back through ArmorModelWriter.
//
// Writing (.glb): one object per part (the piece, and the wearer's body parts named "body: …"),
// all skinned to one skin of the game's 64 bones ("bone 00" … "bone 63", children of "Armature").
// The game keeps no skeleton with the models, so each bone sits at the weighted centre of the
// vertices it moves (BoneCentres, from the wearer's body); the inverse bind matrices undo exactly
// that, so the bind pose is the model as the game stores it. Y up (game (x, y, z) → (x, z, -y)),
// game units, texture coordinates in 0..1 of the piece's texture (embedded as PNG), unit normals
// (ArmorModelWriter turns them back into the game's bytes, 98% exactly), weights as stored (/255).
// Both sides drawn.
//
// With movements (.anm files, for a character's model) the bones are the skeleton those have, one under the other, and the
// file has an animation of each; AnimationGltf.cs brings one back.
//
// Reading (.glb, or .gltf with embedded or neighbouring buffers): every mesh object not named
// "body: …" becomes part of the piece, posed by its skin (or its node transforms when it has none),
// back to Z up. Weights come from the skin's joints by name (any name ending in the bone's number,
// as Blender keeps them); an object without weights takes them from the nearest vertex of the
// wearer's body when one is given. Texture coordinates are read against the piece's texture size.
// The "body: …" objects are compared with the game's character (ArmorBodyCheck): if the whole
// character was moved, turned or scaled in the file, the armour is put back with it.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using JetBlackEngineLib.Data.Animation;

namespace JetBlackEngineLib.Data.Armour;

public static class ArmorGltf
{
    public const int BoneCount = 64;

    /// <summary>Objects named with this are the wearer's, shown for reference and never read back as armour.</summary>
    public const string BodyPrefix = "body: ";

    /// <summary>An object to write: geometry, and its texture as RGBA (or none).</summary>
    public sealed record Part(string Name, ArmorMesh Mesh, byte[]? Rgba, int TextureWidth, int TextureHeight);

    public static string BoneName(int bone) => $"bone {bone:00}";

    /// <summary>Each bone's position: the centre of the vertices it moves, weighted by how much.</summary>
    public static Dictionary<int, (double X, double Y, double Z)> BoneCentres(IEnumerable<ArmorMesh> meshes)
    {
        var sum = new Dictionary<int, (double X, double Y, double Z, double W)>();
        foreach (var mesh in meshes)
        {
            foreach (var v in mesh.Vertices)
            {
                foreach (var (bone, weight) in v.Weights)
                {
                    var s = sum.GetValueOrDefault(bone);
                    sum[bone] = (s.X + v.X * weight, s.Y + v.Y * weight, s.Z + v.Z * weight, s.W + weight);
                }
            }
        }

        return sum.Where(s => s.Value.W > 0).ToDictionary(s => s.Key, s => (s.Value.X / s.Value.W, s.Value.Y / s.Value.W, s.Value.Z / s.Value.W));
    }

    /// <summary>
    /// A .glb of entry <paramref name="entry"/>'s piece (object "armour: <paramref name="name"/>") and, with
    /// <paramref name="withWearer"/>, the character wearing it as the game shows them together: one "body: …" object per
    /// body part the piece doesn't hide (named as <see cref="ArmorYakInfo.BodyParts"/>) and "body: hair" unless it's a
    /// helmet, with their textures. The bones sit on the character's body (on the piece when there's no wearer, as for
    /// class 3).
    /// </summary>
    public static byte[] WritePiece(string name, int entry, byte[] vif, byte[] tex, int child, ArmorWearer? wearer,
        bool withWearer)
    {
        var texture = new ArmorTexture(tex);
        var piece = ArmorMesh.FromModel(new ArmorModel(vif));
        var parts = new List<Part> { new($"armour: {name}", piece, texture.ToRgba(), texture.Width, texture.Height) };
        ArmorMesh? body = null;
        if (wearer != null)
        {
            var bodyModel = new ArmorModel(wearer.BodyVif);
            body = ArmorMesh.FromModel(bodyModel);
            if (withWearer)
            {
                var bodyTexture = new ArmorTexture(wearer.BodyTex);
                var rgba = bodyTexture.ToRgba();
                var names = ArmorYakInfo.BodyParts(child);
                var hair = ArmorWearer.HairShownWith(entry);
                foreach (var m in wearer.VisibleMeshes(new ArmorModel(vif).HiddenBodyParts, hair))
                {
                    parts.Add(new Part($"{BodyPrefix}{(m < names.Count ? names[m] : $"mesh {m}")}", ArmorMesh.FromModel(bodyModel, m),
                        rgba, bodyTexture.Width, bodyTexture.Height));
                }

                if (hair)
                {
                    var hairTexture = new ArmorTexture(wearer.HairTex);
                    parts.Add(new Part($"{BodyPrefix}hair", ArmorMesh.FromModel(new ArmorModel(wearer.HairVif)),
                        hairTexture.ToRgba(), hairTexture.Width, hairTexture.Height));
                }
            }
        }

        var note = $"ARMOR.YAK {name}, {ArmorYakInfo.Characters[child]}: model the armour as you like (new objects are " +
                   "read back too), weight it to the game's bones, keep its UVs on this texture. Objects named " +
                   $"\"{BodyPrefix}…\" are the character, for reference: they aren't read back.";
        return Write(parts, BoneCentres(new[] { body ?? piece }), note);
    }

    internal static (double X, double Y, double Z) ToGltf(double x, double y, double z) => (x, z, -y);
    internal static (double X, double Y, double Z) FromGltf(double x, double y, double z) => (x, -z, y);

    // ───────────────────────────── writing ─────────────────────────────

    /// <summary>
    /// A .glb file with <paramref name="parts"/> skinned to the game's bones at <paramref name="bones"/>. With <paramref name="movements"/> the bones are
    /// the first one's skeleton, each at its rest place and under its parent, and every movement is an animation of its name; a bone the skeleton
    /// doesn't have stays by itself. They must all have one skeleton.
    /// </summary>
    public static byte[] Write(IReadOnlyList<Part> parts, IReadOnlyDictionary<int, (double X, double Y, double Z)> bones,
        string? note = null, IReadOnlyList<(string Name, BgdaAnimation Movement)>? movements = null)
    {
        var bin = new List<byte>();
        var bufferViews = new JsonArray();
        var accessors = new JsonArray();
        var meshes = new JsonArray();
        var nodes = new JsonArray();
        var materials = new JsonArray();
        var textures = new JsonArray();
        var images = new JsonArray();

        int View(byte[] data, int? target)
        {
            while (bin.Count % 4 != 0) bin.Add(0);
            var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Count, ["byteLength"] = data.Length };
            if (target is { } t) view["target"] = t;
            bin.AddRange(data);
            bufferViews.Add(view);
            return bufferViews.Count - 1;
        }

        int Accessor(byte[] data, int? target, int componentType, int count, string type, double[]? min = null,
            double[]? max = null)
        {
            var a = new JsonObject
            {
                ["bufferView"] = View(data, target), ["componentType"] = componentType, ["count"] = count, ["type"] = type
            };
            if (min != null) a["min"] = new JsonArray(min.Select(x => (JsonNode)x).ToArray());
            if (max != null) a["max"] = new JsonArray(max.Select(x => (JsonNode)x).ToArray());
            accessors.Add(a);
            return accessors.Count - 1;
        }

        static byte[] Floats(IEnumerable<double> values) => values.SelectMany(v => BitConverter.GetBytes((float)v)).ToArray();

        // the skeleton: "Armature" with the 64 bones under it, or as the movements have them
        var skeleton = movements is { Count: > 0 } ? movements[0].Movement : null;
        int ParentOf(int bone) => skeleton != null && bone < skeleton.Bones ? skeleton.Parents[bone] : -1;
        JsonArray Under(int bone) => new(Enumerable.Range(0, BoneCount).Where(b => ParentOf(b) == bone).Select(b => (JsonNode)(b + 1)).ToArray());
        nodes.Add(new JsonObject { ["name"] = "Armature", ["children"] = Under(-1) });
        var centres = new (double X, double Y, double Z)[BoneCount];
        for (var b = 0; b < BoneCount; b++)
        {
            centres[b] = skeleton != null && b < skeleton.Bones ? ToGltf(skeleton.Rest[b].X, skeleton.Rest[b].Y, skeleton.Rest[b].Z) :
                bones.TryGetValue(b, out var c) ? ToGltf(c.X, c.Y, c.Z) : (0, 0, 0);
            var from = ParentOf(b) is >= 0 and var up ? centres[up] : (X: 0, Y: 0, Z: 0);
            var node = new JsonObject
            {
                ["name"] = BoneName(b),
                ["translation"] = new JsonArray(centres[b].X - from.X, centres[b].Y - from.Y, centres[b].Z - from.Z)
            };
            if (Under(b) is { Count: > 0 } children) node["children"] = children;
            nodes.Add(node);
        }

        var inverseBind = new List<double>();
        foreach (var c in centres)
        {
            inverseBind.AddRange(new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -c.X, -c.Y, -c.Z, 1 });
        }

        var skin = new JsonObject
        {
            ["name"] = "game bones",
            ["inverseBindMatrices"] = Accessor(Floats(inverseBind), null, 5126, BoneCount, "MAT4"),
            ["joints"] = new JsonArray(Enumerable.Range(1, BoneCount).Select(i => (JsonNode)i).ToArray()),
            ["skeleton"] = 0
        };

        var sceneNodes = new JsonArray(0);
        var materialOf = new Dictionary<byte[], int>(ReferenceEqualityComparer.Instance);
        foreach (var part in parts)
        {
            if (part.Mesh.Triangles.Count == 0) continue;
            var materialName = part.Name.StartsWith(BodyPrefix, StringComparison.Ordinal) ? "body" : part.Name;

            // one glTF vertex per corner (vertex with its texture coordinates)
            var index = new Dictionary<(int, double, double), int>();
            var order = new List<(int Vertex, double U, double V)>();
            var indices = new List<byte>();
            foreach (var t in part.Mesh.Triangles)
            {
                if (t.A.Vertex == t.B.Vertex || t.B.Vertex == t.C.Vertex || t.A.Vertex == t.C.Vertex) continue; // draws nothing
                foreach (var c in new[] { t.A, t.B, t.C })
                {
                    var key = (c.Vertex, c.U, c.V);
                    if (!index.TryGetValue(key, out var i))
                    {
                        i = order.Count;
                        index[key] = i;
                        order.Add(key);
                    }

                    indices.AddRange(BitConverter.GetBytes((uint)i));
                }
            }

            var positions = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();
            var joints = new List<byte>();
            var weights = new List<double>();
            foreach (var (vi, u, v) in order)
            {
                var x = part.Mesh.Vertices[vi];
                var p = ToGltf(x.X, x.Y, x.Z);
                positions.AddRange(new[] { p.X, p.Y, p.Z });
                var n = ToGltf(x.NX, x.NY, x.NZ);
                var len = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                if (len == 0) (n, len) = ((0, 1, 0), 1);
                normals.AddRange(new[] { n.X / len, n.Y / len, n.Z / len }); // glTF wants unit normals
                uvs.Add(part.TextureWidth > 0 ? u / part.TextureWidth : u);
                uvs.Add(part.TextureHeight > 0 ? v / part.TextureHeight : v);
                var w = x.Weights.Take(4).ToList();
                for (var k = 0; k < 4; k++)
                {
                    joints.Add((byte)(k < w.Count ? w[k].Bone : 0));
                    weights.Add(k < w.Count ? w[k].Weight / 255.0 : 0);
                }
            }

            var count = order.Count;
            var min = Enumerable.Range(0, 3).Select(a => Enumerable.Range(0, count).Min(i => (double)(float)positions[3 * i + a])).ToArray();
            var max = Enumerable.Range(0, 3).Select(a => Enumerable.Range(0, count).Max(i => (double)(float)positions[3 * i + a])).ToArray();
            var attributes = new JsonObject
            {
                ["POSITION"] = Accessor(Floats(positions), 34962, 5126, count, "VEC3", min, max),
                ["NORMAL"] = Accessor(Floats(normals), 34962, 5126, count, "VEC3"),
                ["TEXCOORD_0"] = Accessor(Floats(uvs), 34962, 5126, count, "VEC2"),
                ["JOINTS_0"] = Accessor(joints.ToArray(), 34962, 5121, count, "VEC4"),
                ["WEIGHTS_0"] = Accessor(Floats(weights), 34962, 5126, count, "VEC4")
            };
            var primitive = new JsonObject
            {
                ["attributes"] = attributes,
                ["indices"] = Accessor(indices.ToArray(), 34963, 5125, indices.Count / 4, "SCALAR"),
                ["mode"] = 4
            };

            if (part.Rgba != null && materialOf.TryGetValue(part.Rgba, out var shared))
            {
                primitive["material"] = shared; // the same texture as an earlier part (the body's parts)
            }
            else if (part.Rgba != null && part.TextureWidth > 0 && part.TextureHeight > 0)
            {
                images.Add(new JsonObject
                {
                    ["name"] = materialName,
                    ["mimeType"] = "image/png",
                    ["bufferView"] = View(ArmorPng.Encode(part.Rgba, part.TextureWidth, part.TextureHeight), null)
                });
                textures.Add(new JsonObject { ["sampler"] = 0, ["source"] = images.Count - 1 });
                var alphas = Enumerable.Range(0, part.TextureWidth * part.TextureHeight).Select(i => part.Rgba[4 * i + 3]).ToList();
                var alphaMode = alphas.All(a => a >= 250) ? "OPAQUE" : alphas.All(a => a >= 250 || a <= 5) ? "MASK" : "BLEND";
                var material = new JsonObject
                {
                    ["name"] = materialName,
                    ["pbrMetallicRoughness"] = new JsonObject
                    {
                        ["baseColorTexture"] = new JsonObject { ["index"] = textures.Count - 1 },
                        ["metallicFactor"] = 0.0,
                        ["roughnessFactor"] = 1.0
                    },
                    ["doubleSided"] = true,
                    ["alphaMode"] = alphaMode
                };
                materials.Add(material);
                primitive["material"] = materials.Count - 1;
                materialOf[part.Rgba] = materials.Count - 1;
            }

            meshes.Add(new JsonObject { ["name"] = part.Name, ["primitives"] = new JsonArray(primitive) });
            nodes.Add(new JsonObject { ["name"] = part.Name, ["mesh"] = meshes.Count - 1, ["skin"] = 0 });
            sceneNodes.Add(nodes.Count - 1);
        }

        // the movements: every bone's turn at every frame, and its place where that changes
        var animations = new JsonArray();
        foreach (var (name, movement) in movements ?? Array.Empty<(string, BgdaAnimation)>())
        {
            var samplers = new JsonArray();
            var channels = new JsonArray();
            var frames = movement.Poses.Count;
            var times = Accessor(Floats(Enumerable.Range(0, frames).Select(f => f / (double)BgdaAnimation.FramesPerSecond)), null, 5126, frames, "SCALAR",
                new[] { 0.0 }, new[] { (double)(float)(movement.Frames / (double)BgdaAnimation.FramesPerSecond) });
            void Channel(int bone, string path, IEnumerable<double> values, string type)
            {
                samplers.Add(new JsonObject { ["input"] = times, ["output"] = Accessor(Floats(values), null, 5126, frames, type), ["interpolation"] = "LINEAR" });
                channels.Add(new JsonObject { ["sampler"] = samplers.Count - 1, ["target"] = new JsonObject { ["node"] = bone + 1, ["path"] = path } });
            }

            for (var b = 0; b < movement.Bones; b++)
            {
                var bone = b;
                var turns = new List<double>();
                var last = BgdaAnimation.Turn.None;
                foreach (var pose in movement.Poses)
                {
                    var t = pose[bone].Turn.Unit();
                    if (t.Dot(last) < 0) t = t.Negative;
                    last = t;
                    var (x, y, z) = ToGltf(t.X, t.Y, t.Z);
                    turns.AddRange(new[] { x, y, z, t.W });
                }

                Channel(b, "rotation", turns, "VEC4");
                var rest = movement.Parents[b] < 0 ? movement.Rest[b] : movement.Rest[b] - movement.Rest[movement.Parents[b]];
                if (movement.Poses.Any(p => (p[bone].Place - rest).Length > 0.01))
                {
                    Channel(b, "translation", movement.Poses.SelectMany(p =>
                    {
                        var (x, y, z) = ToGltf(p[bone].Place.X, p[bone].Place.Y, p[bone].Place.Z);
                        return new[] { x, y, z };
                    }), "VEC3");
                }
            }

            animations.Add(new JsonObject { ["name"] = name, ["samplers"] = samplers, ["channels"] = channels });
        }

        var asset = new JsonObject { ["version"] = "2.0", ["generator"] = "WorldExplorer (ARMOR.YAK)" };
        if (note != null) asset["extras"] = new JsonObject { ["note"] = note };
        while (bin.Count % 4 != 0) bin.Add(0);
        var root = new JsonObject
        {
            ["asset"] = asset,
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = sceneNodes }),
            ["nodes"] = nodes,
            ["meshes"] = meshes,
            ["skins"] = new JsonArray(skin),
            ["accessors"] = accessors,
            ["bufferViews"] = bufferViews,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Count })
        };
        if (animations.Count > 0) root["animations"] = animations;
        if (images.Count > 0)
        {
            root["materials"] = materials;
            root["textures"] = textures;
            root["images"] = images;
            root["samplers"] = new JsonArray(new JsonObject
            {
                ["magFilter"] = 9728, ["minFilter"] = 9728, ["wrapS"] = 10497, ["wrapT"] = 10497
            });
        }

        var json = Encoding.UTF8.GetBytes(root.ToJsonString());
        var jsonLength = (json.Length + 3) & ~3;
        using var glb = new MemoryStream();
        void U32(uint v) => glb.Write(BitConverter.GetBytes(v));
        U32(0x46546C67); // glTF
        U32(2);
        U32((uint)(12 + 8 + jsonLength + 8 + bin.Count));
        U32((uint)jsonLength);
        U32(0x4E4F534A); // JSON
        glb.Write(json);
        for (var i = json.Length; i < jsonLength; i++) glb.WriteByte(0x20);
        U32((uint)bin.Count);
        U32(0x004E4942); // BIN
        glb.Write(bin.ToArray());
        return glb.ToArray();
    }

    // ───────────────────────────── reading ─────────────────────────────

    /// <summary>What a glTF file gave.</summary>
    public sealed class Imported
    {
        public ArmorMesh Mesh { get; } = new();

        /// <summary>The objects read into the piece.</summary>
        public List<string> Objects { get; } = new();

        /// <summary>Objects left out (the wearer's, and anything that isn't triangles), with why.</summary>
        public List<string> Skipped { get; } = new();

        /// <summary>Vertices that had no weights and took the nearest body vertex's.</summary>
        public int WeightsFromWearer { get; set; }

        /// <summary>
        /// How the file's character ("body: …") lies against the game's, when the character was given and the file has
        /// it; when it had been moved (turned, scaled) the armour was put back with it.
        /// </summary>
        public ArmorBodyCheck? Body { get; set; }

        /// <summary>
        /// Objects set aside by name (<c>aside</c> in <see cref="Read"/>): posed and put back as the armour is, but not part
        /// of it (a held weapon's effect points). Their vertices keep their bones when they have any; texture
        /// coordinates are optional.
        /// </summary>
        public Dictionary<string, ArmorMesh> Aside { get; } = new();

        /// <summary>
        /// With <c>parts</c> in <see cref="Read"/>: the objects of a model with several meshes, by the number in their names ("part 03 hair" is 3; two
        /// objects of one number are one mesh). Those without one are in <see cref="Skipped"/>.
        /// </summary>
        public Dictionary<int, ArmorMesh> Parts { get; } = new();
    }

    /// <summary>The number of the mesh an object is, by its name ("part 03 hair", "Part 3.001"), or null.</summary>
    public static int? PartNumber(string name) =>
        Regex.Match(name, @"^\s*part[ _]*(\d{1,2})(?!\d)", RegexOptions.IgnoreCase) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    /// <summary>
    /// The armour in a glTF file (.glb, or .gltf whose other files <paramref name="external"/> loads by their relative
    /// path), its texture coordinates read against a texture of <paramref name="textureWidth"/> ×
    /// <paramref name="textureHeight"/>. Unweighted vertices take the nearest <paramref name="wearer"/> vertex's weights.
    /// With the <paramref name="character"/> the game draws (body and hair), the file's copy of it is compared with it
    /// (<see cref="Imported.Body"/>), and armour on a character moved in the file is put back. Objects whose names start
    /// with one of <paramref name="aside"/> go to <see cref="Imported.Aside"/> instead of the armour. With <paramref name="parts"/> the objects are a
    /// model's meshes (<see cref="Imported.Parts"/>). Throws
    /// <see cref="InvalidDataException"/> with what's wrong.
    /// </summary>
    public static Imported Read(byte[] file, int textureWidth, int textureHeight, Func<string, byte[]?>? external = null,
        ArmorMesh? wearer = null, IReadOnlyCollection<ArmorMesh>? character = null, IReadOnlyCollection<string>? aside = null, bool parts = false)
    {
        var (json, glbBin) = Split(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement[] Array(string name) =>
            root.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().ToArray() : System.Array.Empty<JsonElement>();

        var buffers = Array("buffers").Select((b, i) =>
        {
            if (!b.TryGetProperty("uri", out var uri)) return glbBin ?? throw new InvalidDataException($"Buffer {i} has no data.");
            var s = uri.GetString() ?? "";
            if (s.StartsWith("data:", StringComparison.Ordinal))
            {
                var comma = s.IndexOf(',');
                return Convert.FromBase64String(s[(comma + 1)..]);
            }

            return external?.Invoke(Uri.UnescapeDataString(s)) ??
                   throw new InvalidDataException($"The file's data is in \"{s}\", which isn't next to it.");
        }).ToArray();
        var bufferViews = Array("bufferViews");
        var accessors = Array("accessors");
        var nodes = Array("nodes");
        var meshes = Array("meshes");
        var skins = Array("skins");

        double[][] Accessor(int accessor)
        {
            var a = accessors[accessor];
            if (a.TryGetProperty("sparse", out _)) throw new InvalidDataException("Sparse accessors aren't supported.");
            var count = a.GetProperty("count").GetInt32();
            var width = a.GetProperty("type").GetString() switch
            {
                "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16,
                var t => throw new InvalidDataException($"Accessor type {t} isn't supported.")
            };
            var type = a.GetProperty("componentType").GetInt32();
            var normalized = a.TryGetProperty("normalized", out var nz) && nz.GetBoolean();
            var size = type switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException($"Component type {type} isn't supported.") };
            var result = new double[count][];
            if (!a.TryGetProperty("bufferView", out var bv))
            {
                for (var i = 0; i < count; i++) result[i] = new double[width];
                return result;
            }

            var view = bufferViews[bv.GetInt32()];
            var data = buffers[view.GetProperty("buffer").GetInt32()];
            var start = (view.TryGetProperty("byteOffset", out var vo) ? vo.GetInt32() : 0) +
                        (a.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            var stride = view.TryGetProperty("byteStride", out var st) ? st.GetInt32() : size * width;
            for (var i = 0; i < count; i++)
            {
                var e = new double[width];
                for (var k = 0; k < width; k++)
                {
                    var o = start + i * stride + k * size;
                    e[k] = type switch
                    {
                        5120 => normalized ? Math.Max((sbyte)data[o] / 127.0, -1) : (sbyte)data[o],
                        5121 => normalized ? data[o] / 255.0 : data[o],
                        5122 => normalized ? Math.Max(BitConverter.ToInt16(data, o) / 32767.0, -1) : BitConverter.ToInt16(data, o),
                        5123 => normalized ? BitConverter.ToUInt16(data, o) / 65535.0 : BitConverter.ToUInt16(data, o),
                        5125 => BitConverter.ToUInt32(data, o),
                        _ => BitConverter.ToSingle(data, o)
                    };
                }

                result[i] = e;
            }

            return result;
        }

        // world transforms, from the scene's roots
        var world = new double[nodes.Length][];
        var parent = new int[nodes.Length];
        System.Array.Fill(parent, -1);
        for (var i = 0; i < nodes.Length; i++)
        {
            if (!nodes[i].TryGetProperty("children", out var ch)) continue;
            foreach (var c in ch.EnumerateArray()) parent[c.GetInt32()] = i;
        }

        double[] World(int i)
        {
            if (world[i] != null) return world[i];
            var local = Local(nodes[i]);
            return world[i] = parent[i] < 0 ? local : Mul(World(parent[i]), local);
        }

        string NodeName(int i) => nodes[i].TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        var result = new Imported();
        IEnumerable<int> sceneNodes;
        if (root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0)
        {
            var scene = root.TryGetProperty("scene", out var si) ? si.GetInt32() : 0;
            var all = new List<int>();
            void Walk(int n)
            {
                all.Add(n);
                if (nodes[n].TryGetProperty("children", out var ch)) foreach (var c in ch.EnumerateArray()) Walk(c.GetInt32());
            }

            if (scenes[scene].TryGetProperty("nodes", out var sn)) foreach (var n in sn.EnumerateArray()) Walk(n.GetInt32());
            sceneNodes = all;
        }
        else
        {
            sceneNodes = Enumerable.Range(0, nodes.Length);
        }

        // the objects: the character's ("body: …") and the armour
        var objects = new List<(int Node, string Name, bool Body)>();
        foreach (var ni in sceneNodes)
        {
            if (!nodes[ni].TryGetProperty("mesh", out var mi)) continue;
            var mesh = meshes[mi.GetInt32()];
            var name = NodeName(ni);
            var meshName = mesh.TryGetProperty("name", out var mn) ? mn.GetString() ?? "" : "";
            if (name.Length == 0) name = meshName;
            var body = name.StartsWith(BodyPrefix.Trim(), StringComparison.OrdinalIgnoreCase) ||
                       meshName.StartsWith(BodyPrefix.Trim(), StringComparison.OrdinalIgnoreCase);
            if (body) result.Skipped.Add($"{name} (the wearer's)");
            objects.Add((ni, name, body));
        }

        // each vertex's matrix (blended from its skin's joints, or the node's own) and its game bones; joints that
        // aren't game bones are refused for the armour (strict) and only posed for the character
        (double[] Matrix, List<(int Bone, double Weight)> Bones, double Total)[] Posed(int ni, string name,
            JsonElement attributes, int count, bool strict)
        {
            var node = nodes[ni];
            var nodeWorld = World(ni);
            var each = new (double[] Matrix, List<(int Bone, double Weight)> Bones, double Total)[count];
            var blended = new double[count][];
            var bones = new List<(int Bone, double Weight)>[count];
            for (var i = 0; i < count; i++) bones[i] = new List<(int, double)>();
            var totals = new double[count];
            if (node.TryGetProperty("skin", out var sk))
            {
                var skin = skins[sk.GetInt32()];
                var joints = skin.GetProperty("joints").EnumerateArray().Select(j => j.GetInt32()).ToArray();
                var inverse = skin.TryGetProperty("inverseBindMatrices", out var ib)
                    ? Accessor(ib.GetInt32())
                    : joints.Select(_ => Identity()).ToArray();
                var jointMatrices = joints.Select((j, k) => Mul(World(j), inverse[k])).ToArray();
                var jointBones = joints.Select(j =>
                {
                    var m = Regex.Match(NodeName(j), @"(\d+)\s*$");
                    return m.Success && int.TryParse(m.Groups[1].Value, out var b) && b < BoneCount ? b : -1;
                }).ToArray();
                int? Attr(string a) => attributes.TryGetProperty(a, out var x) ? x.GetInt32() : null;
                for (var set = 0; Attr($"JOINTS_{set}") is { } ja && Attr($"WEIGHTS_{set}") is { } wa; set++)
                {
                    var js = Accessor(ja);
                    var ws = Accessor(wa);
                    for (var i = 0; i < count; i++)
                    {
                        for (var k = 0; k < 4; k++)
                        {
                            var w = ws[i][k];
                            if (w <= 0) continue;
                            var joint = (int)js[i][k];
                            var bone = jointBones[joint];
                            if (bone < 0 && strict)
                            {
                                throw new InvalidDataException(
                                    $"{name} is weighted to \"{NodeName(joints[joint])}\", " +
                                    "which isn't one of the game's bones (bone 00 to bone 63).");
                            }

                            if (bone >= 0) bones[i].Add((bone, w));
                            totals[i] += w;
                            blended[i] = blended[i] == null ? Scale(jointMatrices[joint], w) : Add(blended[i], Scale(jointMatrices[joint], w));
                        }
                    }
                }
            }

            for (var i = 0; i < count; i++)
            {
                each[i] = (blended[i] != null && totals[i] > 0 ? Scale(blended[i], 1 / totals[i]) : nodeWorld, bones[i], totals[i]);
            }

            return each;
        }

        // the character in the file against the game's: where it was moved, turned or scaled to
        if (character != null && objects.Any(o => o.Body))
        {
            var points = new List<(double X, double Y, double Z)>();
            foreach (var (ni, name, _) in objects.Where(o => o.Body))
            {
                foreach (var prim in meshes[nodes[ni].GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    var attributes = prim.GetProperty("attributes");
                    if (!attributes.TryGetProperty("POSITION", out var pa)) continue;
                    var positions = Accessor(pa.GetInt32());
                    var posed = Posed(ni, name, attributes, positions.Length, false);
                    for (var i = 0; i < positions.Length; i++)
                    {
                        var p = Transform(posed[i].Matrix, positions[i], 1);
                        points.Add(FromGltf(p[0], p[1], p[2]));
                    }
                }
            }

            result.Body = ArmorBodyCheck.Compare(points, character);
        }

        var fit = result.Body is { Moved: true } moved ? moved : null;
        foreach (var (ni, name, _) in objects.Where(o => !o.Body))
        {
            var mesh = meshes[nodes[ni].GetProperty("mesh").GetInt32()];
            var read = false;
            var isAside = aside != null && aside.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            ArmorMesh target;
            if (isAside)
            {
                if (!result.Aside.TryGetValue(name, out target!)) result.Aside[name] = target = new ArmorMesh();
            }
            else if (parts)
            {
                if ((PartNumber(name) ?? PartNumber(mesh.TryGetProperty("name", out var pn) ? pn.GetString() ?? "" : "")) is not { } number)
                {
                    result.Skipped.Add($"{name} (its name doesn't start with \"part\" and a number)");
                    continue;
                }

                if (!result.Parts.TryGetValue(number, out target!)) result.Parts[number] = target = new ArmorMesh();
            }
            else
            {
                target = result.Mesh;
            }

            foreach (var prim in mesh.GetProperty("primitives").EnumerateArray())
            {
                var mode = prim.TryGetProperty("mode", out var md) ? md.GetInt32() : 4;
                if (mode is not (4 or 5 or 6))
                {
                    result.Skipped.Add($"{name} (points or lines, not triangles)");
                    continue;
                }

                var attributes = prim.GetProperty("attributes");
                int? Attr(string a) => attributes.TryGetProperty(a, out var x) ? x.GetInt32() : null;
                var positions = Accessor(Attr("POSITION") ?? throw new InvalidDataException($"{name} has no positions."));
                var count = positions.Length;
                var normals = Attr("NORMAL") is { } na ? Accessor(na) : null;
                var uvs = Attr("TEXCOORD_0") is { } ua ? Accessor(ua) :
                    isAside ? Enumerable.Range(0, count).Select(_ => new double[2]).ToArray() :
                    throw new InvalidDataException($"{name} has no texture coordinates (UV-unwrap it onto the piece's texture).");
                var posed = Posed(ni, name, attributes, count, true);

                var baseVertex = target.Vertices.Count;
                for (var i = 0; i < count; i++)
                {
                    var (m, bones, total) = posed[i];
                    var p = Transform(m, positions[i], 1);
                    var (x, y, z) = FromGltf(p[0], p[1], p[2]);
                    double nx = 0, ny = 0, nz = 1;
                    if (normals != null)
                    {
                        var n = NormalTransform(m, normals[i]);
                        (nx, ny, nz) = FromGltf(n[0], n[1], n[2]);
                    }

                    if (fit != null)
                    {
                        (x, y, z) = fit.PutBack(x, y, z);
                        if (normals != null) (nx, ny, nz) = fit.TurnBack(nx, ny, nz);
                    }

                    (int Bone, int Weight)[] weights;
                    if (total > 0)
                    {
                        weights = bones.GroupBy(b => b.Bone)
                            .Select(g => (g.Key, (int)Math.Round(g.Sum(b => b.Weight) / total * 255000))).ToArray();
                        weights = ArmorModelWriter.NormalisedWeights(weights, baseVertex + i);
                    }
                    else if (isAside)
                    {
                        weights = System.Array.Empty<(int, int)>();
                    }
                    else if (wearer is { Vertices.Count: > 0 })
                    {
                        weights = wearer.Vertices.MinBy(v => (v.X - x) * (v.X - x) + (v.Y - y) * (v.Y - y) + (v.Z - z) * (v.Z - z))!.Weights;
                        result.WeightsFromWearer++;
                    }
                    else
                    {
                        throw new InvalidDataException($"{name} has vertices that no bone moves (weight them to the game's bones).");
                    }

                    target.Vertices.Add(new ArmorMesh.Vertex(x, y, z, nx, ny, nz, weights));
                }

                // triangles
                var index = prim.TryGetProperty("indices", out var ix)
                    ? Accessor(ix.GetInt32()).Select(e => (int)e[0]).ToArray()
                    : Enumerable.Range(0, count).ToArray();
                var triangles = new List<(int, int, int)>();
                if (mode == 4)
                {
                    for (var t = 0; t + 2 < index.Length; t += 3) triangles.Add((index[t], index[t + 1], index[t + 2]));
                }
                else if (mode == 5)
                {
                    for (var t = 0; t + 2 < index.Length; t++)
                    {
                        triangles.Add(t % 2 == 0 ? (index[t], index[t + 1], index[t + 2]) : (index[t + 1], index[t], index[t + 2]));
                    }
                }
                else
                {
                    for (var t = 1; t + 1 < index.Length; t++) triangles.Add((index[0], index[t], index[t + 1]));
                }

                ArmorMesh.Corner C(int i) => new(baseVertex + i, uvs[i][0] * textureWidth, uvs[i][1] * textureHeight);
                foreach (var (a, b, c) in triangles) target.Triangles.Add(new ArmorMesh.Triangle(C(a), C(b), C(c)));
                if (normals == null) SmoothNormals(target, baseVertex);
                read = true;
            }

            if (read && !isAside) result.Objects.Add(name);
        }

        if (parts ? result.Parts.Values.All(p => p.Triangles.Count == 0) : result.Mesh.Triangles.Count == 0)
        {
            if (parts) throw new InvalidDataException("The file has no object that is a part of the model: their names start with \"part\" and a number, as in the exported file.");
            throw new InvalidDataException(result.Skipped.Count > 0
                ? "The file has no armour: every object in it is the wearer's (named \"body: …\")."
                : "The file has no triangles.");
        }

        return result;
    }

    /// <summary>The JSON and, for a .glb, its binary chunk.</summary>
    internal static (byte[] Json, byte[]? Bin) Split(byte[] file)
    {
        if (file.Length >= 12 && BitConverter.ToUInt32(file, 0) == 0x46546C67)
        {
            byte[]? json = null, bin = null;
            var o = 12;
            while (o + 8 <= file.Length)
            {
                var length = (int)BitConverter.ToUInt32(file, o);
                var type = BitConverter.ToUInt32(file, o + 4);
                if (o + 8 + length > file.Length) throw new InvalidDataException("The .glb file is cut short.");
                var chunk = file.AsSpan(o + 8, length).ToArray();
                if (type == 0x4E4F534A) json = chunk;
                else if (type == 0x004E4942) bin = chunk;
                o += 8 + length;
            }

            return (json ?? throw new InvalidDataException("The .glb file has no JSON."), bin);
        }

        var start = 0;
        while (start < file.Length && file[start] != '{') start++;
        if (start == file.Length) throw new InvalidDataException("This isn't a glTF file.");
        return (file, null);
    }

    /// <summary>Normals from the faces around each vertex from <paramref name="from"/> on, for objects without any.</summary>
    private static void SmoothNormals(ArmorMesh mesh, int from)
    {
        var sum = new (double X, double Y, double Z)[mesh.Vertices.Count - from];
        foreach (var t in mesh.Triangles)
        {
            if (t.A.Vertex < from) continue;
            var a = mesh.Vertices[t.A.Vertex];
            var b = mesh.Vertices[t.B.Vertex];
            var c = mesh.Vertices[t.C.Vertex];
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            var n = (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
            foreach (var i in new[] { t.A.Vertex, t.B.Vertex, t.C.Vertex })
            {
                var s = sum[i - from];
                sum[i - from] = (s.X + n.Item1, s.Y + n.Item2, s.Z + n.Item3);
            }
        }

        for (var i = 0; i < sum.Length; i++)
        {
            var (x, y, z) = sum[i];
            var len = Math.Sqrt(x * x + y * y + z * z);
            if (len == 0) continue;
            mesh.Vertices[from + i] = mesh.Vertices[from + i] with { NX = x / len, NY = y / len, NZ = z / len };
        }
    }

    // ───────────────────────────── matrices (column-major, as glTF) ─────────────────────────────

    internal static double[] Identity() => new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

    internal static double[] Local(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out var m)) return m.EnumerateArray().Select(x => x.GetDouble()).ToArray();
        double[] V(string name, double[] fallback) =>
            node.TryGetProperty(name, out var v) ? v.EnumerateArray().Select(x => x.GetDouble()).ToArray() : fallback;
        var t = V("translation", new double[] { 0, 0, 0 });
        var r = V("rotation", new double[] { 0, 0, 0, 1 });
        var s = V("scale", new double[] { 1, 1, 1 });
        double x = r[0], y = r[1], z = r[2], w = r[3];
        return new[]
        {
            (1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y + z * w) * s[0], 2 * (x * z - y * w) * s[0], 0,
            2 * (x * y - z * w) * s[1], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z + x * w) * s[1], 0,
            2 * (x * z + y * w) * s[2], 2 * (y * z - x * w) * s[2], (1 - 2 * (x * x + y * y)) * s[2], 0,
            t[0], t[1], t[2], 1
        };
    }

    internal static double[] Mul(double[] a, double[] b)
    {
        var r = new double[16];
        for (var col = 0; col < 4; col++)
        for (var row = 0; row < 4; row++)
        {
            double sum = 0;
            for (var k = 0; k < 4; k++) sum += a[k * 4 + row] * b[col * 4 + k];
            r[col * 4 + row] = sum;
        }

        return r;
    }

    private static double[] Scale(double[] m, double s) => m.Select(x => x * s).ToArray();
    private static double[] Add(double[] a, double[] b) => a.Select((x, i) => x + b[i]).ToArray();

    internal static double[] Transform(double[] m, double[] v, double w) => new[]
    {
        m[0] * v[0] + m[4] * v[1] + m[8] * v[2] + m[12] * w,
        m[1] * v[0] + m[5] * v[1] + m[9] * v[2] + m[13] * w,
        m[2] * v[0] + m[6] * v[1] + m[10] * v[2] + m[14] * w
    };

    /// <summary>A normal through <paramref name="m"/>'s inverse transpose, keeping its length when the transform keeps lengths.</summary>
    internal static double[] NormalTransform(double[] m, double[] n)
    {
        // cofactors of the 3×3 part (row by row) = det × inverse transpose
        double a = m[0], b = m[4], c = m[8], d = m[1], e = m[5], f = m[9], g = m[2], h = m[6], i = m[10];
        var co = new[]
        {
            e * i - f * h, -(d * i - f * g), d * h - e * g,
            -(b * i - c * h), a * i - c * g, -(a * h - b * g),
            b * f - c * e, -(a * f - c * d), a * e - b * d
        };
        var det = a * co[0] + b * co[1] + c * co[2];
        if (Math.Abs(det) < 1e-12) return n.Take(3).ToArray();
        var r = new[]
        {
            (co[0] * n[0] + co[1] * n[1] + co[2] * n[2]) / det,
            (co[3] * n[0] + co[4] * n[1] + co[5] * n[2]) / det,
            (co[6] * n[0] + co[7] * n[1] + co[8] * n[2]) / det
        };
        var inLen = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
        var outLen = Math.Sqrt(r[0] * r[0] + r[1] * r[1] + r[2] * r[2]);
        return outLen == 0 ? r : r.Select(x => x / outLen * inLen).ToArray();
    }
}
