// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/World/BgdaPieceGltf.cs
//
// Level pieces to Blender and back, and pieces of one's own from Blender, as glTF.
//
// Out: each piece is an object at its place in the group (the middle of the group's floor plan at 0, its foot at height 0; one unit is one of the level's),
// with its picture as the game shows it. Its material is named after the piece, "tavern #42".
//
// In: every object with a mesh becomes a piece, one for each of its materials.
//   • A material still named after a piece of the level it came from ("tavern #42", "tavern #42.001") keeps that piece's own texture bit for bit, and its flags:
//     the way to cut a piece, leave part of it out, or bend it. Unless its picture isn't that piece's (it was painted over, or the level's pieces have
//     other numbers by now): then it is treated as any other.
//   • Any other material brings its picture (base colour) along. A level's texture can only have a size the levels have, so the picture is fitted to the
//     smallest of those that holds it (or the biggest there is). What the picture shows is what the game shows; paint light and shadow into it.
//     See-through parts of it make a see-through piece.
// The mesh is written anew (BgdaPieceWriter). BgdaArea.Place then sets the pieces down as it does another level's.
// ═══════════════════════════════════════════════════════════════════════════════
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using JetBlackEngineLib.Data.Armour;

namespace JetBlackEngineLib.Data.World;

/// <summary>What reading pieces from a glTF file gave.</summary>
public sealed class BgdaPieceImport
{
    public List<BgdaPiece> Pieces { get; } = new();

    /// <summary>What was read, piece by piece, and what was left out.</summary>
    public List<string> Notes { get; } = new();

    public int Triangles { get; internal set; }

    /// <summary>The bytes the pieces' meshes add to the level.</summary>
    public int MeshBytes => Pieces.Sum(p => p.Mesh.Length);
}

public static class BgdaPieceGltf
{
    /// <summary>A picture as R, G, B, A.</summary>
    public sealed record Image(byte[] Rgba, int Width, int Height);

    private const uint SeeThrough = 0x200, Model = 0x800, Water = 0x80;

    // ───────────────────────────── out ─────────────────────────────

    /// <summary>Why a piece can't go out, or null.</summary>
    public static string? Problem(BgdaPiece piece) =>
        piece.WaterMoves != null ? "is water, which has no shape" : piece.Mesh.Length == 0 ? "stands for a model of another archive" :
        piece.Texture == null ? "has no texture" : null;

    /// <summary>The pieces as a .glb. Those with a <see cref="Problem"/> are left out; throws when none is left.</summary>
    public static byte[] Export(IReadOnlyList<BgdaPiece> group)
    {
        var pieces = group.Where(p => Problem(p) == null).ToList();
        if (pieces.Count == 0) throw new InvalidDataException("None of these pieces has a shape to export: " + string.Join(", ", group.Select(p => $"{p.From} {Problem(p)}")) + ".");
        var origin = Origin(group);
        var bin = new List<byte>();
        JsonArray views = new(), accessors = new(), meshes = new(), nodes = new(), materials = new(), textures = new(), images = new(), scene = new();

        int View(byte[] data)
        {
            while (bin.Count % 4 != 0) bin.Add(0);
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Count, ["byteLength"] = data.Length });
            bin.AddRange(data);
            return views.Count - 1;
        }

        int Floats(List<float> values, int width, bool bounds)
        {
            var a = new JsonObject
            {
                ["bufferView"] = View(values.SelectMany(BitConverter.GetBytes).ToArray()), ["componentType"] = 5126, ["count"] = values.Count / width, ["type"] = $"VEC{width}"
            };
            if (bounds)
            {
                a["min"] = new JsonArray(Enumerable.Range(0, width).Select(k => (JsonNode)values.Where((_, i) => i % width == k).Min()).ToArray());
                a["max"] = new JsonArray(Enumerable.Range(0, width).Select(k => (JsonNode)values.Where((_, i) => i % width == k).Max()).ToArray());
            }

            accessors.Add(a);
            return accessors.Count - 1;
        }

        foreach (var piece in pieces)
        {
            var element = new BgdaWorldParts.Element { Mesh = piece.Mesh, Flags = piece.Flags, Sin = piece.Sin, Position = piece.Position };
            var (a, b, c, d) = BgdaPieceMesh.Turn(piece.Flags, piece.Sin);
            double width = piece.Texture!.Texture.Width * 16.0, height = piece.Texture.Texture.Height * 16.0;
            List<float> positions = new(), normals = new(), uvs = new();
            foreach (var t in BgdaPieceMesh.Triangles(piece.Mesh))
            {
                foreach (var (corner, uv, normal) in new[] { (t.A, t.UvA, t.NormalA), (t.B, t.UvB, t.NormalB), (t.C, t.UvC, t.NormalC) })
                {
                    var (x, y, z) = BgdaPieceMesh.Place(element, corner);
                    var p = ArmorGltf.ToGltf(x - origin.X, y - origin.Y, z - origin.Z);
                    positions.AddRange(new[] { (float)p.X, (float)p.Y, (float)p.Z });
                    double nx = normal?[0] ?? 0, ny = normal?[1] ?? 0, nz = normal?[2] ?? 127;
                    var n = ArmorGltf.ToGltf((a * nx) + (b * ny), (c * nx) + (d * ny), nz);
                    var length = Math.Sqrt((n.X * n.X) + (n.Y * n.Y) + (n.Z * n.Z));
                    if (length == 0) (n, length) = ((0, 1, 0), 1);
                    normals.AddRange(new[] { (float)(n.X / length), (float)(n.Y / length), (float)(n.Z / length) });
                    uvs.AddRange(new[] { (float)(uv.U / width), (float)(uv.V / height) });
                }
            }

            if (positions.Count == 0) continue;
            var picture = Shown(piece);
            images.Add(new JsonObject { ["name"] = piece.From, ["mimeType"] = "image/png", ["bufferView"] = View(ArmorPng.Encode(picture.Rgba, picture.Width, picture.Height)) });
            textures.Add(new JsonObject { ["source"] = images.Count - 1 });
            var material = new JsonObject
            {
                ["name"] = piece.From, ["doubleSided"] = true,
                ["pbrMetallicRoughness"] = new JsonObject
                {
                    ["baseColorTexture"] = new JsonObject { ["index"] = textures.Count - 1 }, ["metallicFactor"] = 0, ["roughnessFactor"] = 1
                }
            };
            if ((piece.Flags & 0x600) != 0) material["alphaMode"] = "BLEND";
            materials.Add(material);
            meshes.Add(new JsonObject
            {
                ["name"] = piece.From,
                ["primitives"] = new JsonArray(new JsonObject
                {
                    ["attributes"] = new JsonObject { ["POSITION"] = Floats(positions, 3, true), ["NORMAL"] = Floats(normals, 3, false), ["TEXCOORD_0"] = Floats(uvs, 2, false) },
                    ["material"] = materials.Count - 1
                })
            });
            nodes.Add(new JsonObject { ["name"] = piece.From, ["mesh"] = meshes.Count - 1 });
            scene.Add(nodes.Count - 1);
        }

        if (nodes.Count == 0) throw new InvalidDataException("These pieces draw nothing.");
        while (bin.Count % 4 != 0) bin.Add(0);
        var root = new JsonObject
        {
            ["asset"] = new JsonObject
            {
                ["version"] = "2.0", ["generator"] = "WorldExplorer",
                ["extras"] = new JsonObject { ["note"] = "A material that keeps its name keeps the game's own texture; one with another name brings its picture along." }
            },
            ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = scene }), ["nodes"] = nodes, ["meshes"] = meshes, ["materials"] = materials,
            ["textures"] = textures, ["images"] = images, ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Count })
        };
        var json = Encoding.UTF8.GetBytes(root.ToJsonString()).ToList();
        while (json.Count % 4 != 0) json.Add((byte)' ');
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(0x46546C67u);
        writer.Write(2u);
        writer.Write((uint)(12 + 8 + json.Count + 8 + bin.Count));
        writer.Write((uint)json.Count);
        writer.Write(0x4E4F534Au);
        writer.Write(json.ToArray());
        writer.Write((uint)bin.Count);
        writer.Write(0x004E4942u);
        writer.Write(bin.ToArray());
        return output.ToArray();
    }

    /// <summary>The middle of the group's floor plan and its foot, on whole quarters of a unit: corners are kept in those, and stay exactly where they are.</summary>
    private static (double X, double Y, double Z) Origin(IReadOnlyList<BgdaPiece> group)
    {
        static double Whole(double v) => Math.Round(v * 4) / 4;
        return (Whole((group.Min(p => p.Bounds[0]) + group.Max(p => p.Bounds[3])) / 2.0), Whole((group.Min(p => p.Bounds[1]) + group.Max(p => p.Bounds[4])) / 2.0),
            Whole(group.Min(p => p.Bounds[2])));
    }

    /// <summary>Whether a picture is a piece's own, as it went out. Colours nobody sees (where it is clear) don't count.</summary>
    private static bool SamePicture(Image image, BgdaPiece piece)
    {
        var own = Shown(piece);
        if (own.Width != image.Width || own.Height != image.Height) return false;
        long difference = 0, seen = 0;
        for (var i = 0; i < own.Rgba.Length; i += 4)
        {
            difference += Math.Abs(own.Rgba[i + 3] - image.Rgba[i + 3]);
            seen++;
            if (own.Rgba[i + 3] < 128) continue;
            for (var k = 0; k < 3; k++) difference += Math.Abs(own.Rgba[i + k] - image.Rgba[i + k]);
            seen += 3;
        }

        return difference * 2 <= seen;    // half a step on average: rounding, not painting
    }

    /// <summary>A piece's picture as the game shows it, of the texture's own size.</summary>
    private static Image Shown(BgdaPiece piece)
    {
        var texture = piece.Texture!;
        var stored = piece.OwnPicture ?? texture.Picture ?? BgdaWorldTex.Picture(texture.Chunk, texture.Texture, out _);
        var look = (piece.Flags & 0x10) != 0 ? (piece.Flags & 0x400) != 0 ? WorldTextureLook.GlossyCutout : WorldTextureLook.Glossy
            : (piece.Flags & 0x400) != 0 ? WorldTextureLook.Cutout : (piece.Flags & SeeThrough) != 0 ? WorldTextureLook.Blended : WorldTextureLook.Shaded;
        int width = texture.Texture.Width, height = texture.Texture.Height, stride = texture.Texture.PictureWidth;
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            int from = ((y * stride) + x) * 4, to = ((y * width) + x) * 4;
            var argb = BgdaWorldLight.Argb(stored[from], stored[from + 1], stored[from + 2], stored[from + 3], look, false);
            rgba[to] = (byte)(argb >> 16);
            rgba[to + 1] = (byte)(argb >> 8);
            rgba[to + 2] = (byte)argb;
            rgba[to + 3] = (byte)(argb >> 24);
        }

        return new Image(rgba, width, height);
    }

    // ───────────────────────────── in ─────────────────────────────

    /// <summary>The name of a piece a material may be called after: "tavern #42", with Blender's ".001" or not.</summary>
    private static readonly Regex PieceName = new(@"^\s*([A-Za-z0-9_]+) #(\d+)(?:\.\d{3})?\s*$");

    /// <summary>
    /// Reads pieces from a .glb or .gltf, ready for <see cref="BgdaArea.Place"/>.
    /// </summary>
    /// <param name="find">A piece by its level's name and number, for materials that keep a texture; null when it isn't at hand.</param>
    /// <param name="sizes">Textures whose size a picture can be given (<see cref="Sizes"/>).</param>
    /// <param name="head">The mesh of any piece of the game's, for the head every mesh begins with.</param>
    /// <param name="decode">Turns a PNG or JPEG file's bytes into its picture.</param>
    /// <param name="external">Loads a .gltf's other files by name.</param>
    public static BgdaPieceImport Import(byte[] file, Func<string, int, BgdaPiece?> find, IReadOnlyList<BgdaArea.AreaTexture> sizes, byte[] head,
        Func<byte[], Image> decode, Func<string, byte[]?>? external = null)
    {
        var (json, glb) = ArmorGltf.Split(file);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        JsonElement[] List(string name) => root.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().ToArray() : Array.Empty<JsonElement>();
        byte[] Uri(string uri, string what) => uri.StartsWith("data:", StringComparison.Ordinal)
            ? Convert.FromBase64String(uri[(uri.IndexOf(',') + 1)..])
            : external?.Invoke(System.Uri.UnescapeDataString(uri)) ?? throw new InvalidDataException($"The {what} is in \"{uri}\", which isn't next to the file.");
        var buffers = List("buffers").Select(b => b.TryGetProperty("uri", out var uri) ? Uri(uri.GetString() ?? "", "file's data")
            : glb ?? throw new InvalidDataException("The file has no data.")).ToArray();
        var views = List("bufferViews");
        var accessors = List("accessors");
        var nodes = List("nodes");
        var meshes = List("meshes");
        var materials = List("materials");
        var textures = List("textures");
        var images = List("images");
        static int Int(JsonElement e, string name, int otherwise = 0) => e.TryGetProperty(name, out var v) ? v.GetInt32() : otherwise;

        double[][] Accessor(int index)
        {
            var a = accessors[index];
            if (a.TryGetProperty("sparse", out _)) throw new InvalidDataException("Sparse accessors aren't supported.");
            var count = a.GetProperty("count").GetInt32();
            var width = a.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, var t => throw new InvalidDataException($"Accessor type {t} isn't supported.") };
            var type = a.GetProperty("componentType").GetInt32();
            var normalized = a.TryGetProperty("normalized", out var nz) && nz.GetBoolean();
            var size = type switch { 5120 or 5121 => 1, 5122 or 5123 => 2, _ => 4 };
            var result = Enumerable.Range(0, count).Select(_ => new double[width]).ToArray();
            if (!a.TryGetProperty("bufferView", out var bv)) return result;
            var view = views[bv.GetInt32()];
            var data = buffers[Int(view, "buffer")];
            int start = Int(view, "byteOffset") + Int(a, "byteOffset"), stride = Int(view, "byteStride", size * width);
            for (var i = 0; i < count; i++)
            for (var k = 0; k < width; k++)
            {
                var o = start + (i * stride) + (k * size);
                result[i][k] = type switch
                {
                    5120 => normalized ? Math.Max((sbyte)data[o] / 127.0, -1) : (sbyte)data[o],
                    5121 => normalized ? data[o] / 255.0 : data[o],
                    5122 => normalized ? Math.Max(BitConverter.ToInt16(data, o) / 32767.0, -1) : BitConverter.ToInt16(data, o),
                    5123 => normalized ? BitConverter.ToUInt16(data, o) / 65535.0 : BitConverter.ToUInt16(data, o),
                    5125 => BitConverter.ToUInt32(data, o),
                    _ => BitConverter.ToSingle(data, o)
                };
            }

            return result;
        }

        var parent = new int[nodes.Length];
        Array.Fill(parent, -1);
        for (var i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].TryGetProperty("children", out var children)) foreach (var c in children.EnumerateArray()) parent[c.GetInt32()] = i;
        }

        double[] World(int i) => parent[i] < 0 ? ArmorGltf.Local(nodes[i]) : ArmorGltf.Mul(World(parent[i]), ArmorGltf.Local(nodes[i]));

        var result = new BgdaPieceImport();
        var pictures = new Dictionary<int, (BgdaArea.AreaTexture Texture, uint Flags, string Note)>();
        for (var n = 0; n < nodes.Length; n++)
        {
            if (!nodes[n].TryGetProperty("mesh", out var meshIndex)) continue;
            var mesh = meshes[meshIndex.GetInt32()];
            var name = (nodes[n].TryGetProperty("name", out var nn) ? nn.GetString() : null) ?? (mesh.TryGetProperty("name", out var mn) ? mn.GetString() : null) ?? $"object {n}";
            var world = World(n);
            foreach (var group in mesh.GetProperty("primitives").EnumerateArray().GroupBy(p => Int(p, "material", -1)))
            {
                var material = group.Key < 0 ? "" : (materials[group.Key].TryGetProperty("name", out var x) ? x.GetString() ?? "" : "");
                BgdaArea.AreaTexture texture;
                uint flags;
                string note;
                var drawnAs = head;
                if (PieceName.Match(material) is { Success: true } match && int.TryParse(match.Groups[2].Value, out var number) &&
                    find(match.Groups[1].Value.ToLowerInvariant(), number) is { Texture: { } own } piece && (Picture(group.Key) is not { } inFile || SamePicture(inFile, piece)))
                {
                    // its turn is in the shape now; of its flags the look stays
                    (texture, flags, note) = (own, (piece.Flags & 0xFFBE) | 1, $"the texture of {piece.From}");
                    if ((piece.Flags & 0x10) == 0 && piece.Mesh.Length >= 0x40) drawnAs = piece.Mesh;       // what its alpha does stays too
                }
                else
                {
                    if (!pictures.TryGetValue(group.Key, out var picture))
                    {
                        if (Picture(group.Key) is not { } image)
                        {
                            result.Notes.Add($"{name}: left out. Its material{(material.Length > 0 ? $" “{material}”" : "")} has no picture (an image as its Base Color), and isn't named after a piece.");
                            continue;
                        }

                        pictures[group.Key] = picture = Fitted(image, sizes, $"own:{material}:{group.Key}:{Convert.ToHexString(System.Security.Cryptography.MD5.HashData(image.Rgba))}");
                    }

                    (texture, flags, note) = picture;
                }

                if (Piece(name, group.ToList(), world, texture, flags, drawnAs, Accessor) is not { } made)
                {
                    result.Notes.Add($"{name}: left out, as it has no triangles.");
                    continue;
                }

                result.Pieces.Add(made.Piece);
                result.Triangles += made.Triangles;
                result.Notes.Add($"{name}: {made.Triangles:N0} triangles, {note}.");
            }
        }

        int left = 0, all = 0;
        foreach (var (texture, _, _) in pictures.Values)
        {
            // the pieces of one picture share it, so what any of them shows stays
            var triangles = result.Pieces.Where(p => p.Texture == texture).SelectMany(p => BgdaPieceMesh.Triangles(p.Mesh)).ToList();
            all += texture.Texture.Blocks.Count;
            if (triangles.Count == 0 || BgdaWorldTex.ShownBlocks(triangles, texture.Texture.Width, texture.Texture.Height) is not { } shown) continue;
            var kept = BgdaWorldTex.Keep(texture.Texture, shown);
            if (kept == texture.Texture) continue;
            left += texture.Texture.Blocks.Count - kept.Blocks.Count;
            texture.Texture = kept;
            texture.Origin += ":" + string.Join(",", kept.Rects.Select(r => $"{r.X0}.{r.Y0}.{r.X1}.{r.Y1}"));
        }

        if (left > 0) result.Notes.Add(FormattableString.Invariant($"{100.0 * left / all:0} % of the pictures' area shows on no piece and is left out, as in the game's own levels: it unpacks everything it is given while you play."));
        if (result.Pieces.Count == 0) throw new InvalidDataException("The file has no piece to bring in." + (result.Notes.Count > 0 ? "\n" + string.Join("\n", result.Notes) : ""));
        return result;

        Image? Picture(int material)
        {
            if (material < 0 || !materials[material].TryGetProperty("pbrMetallicRoughness", out var pbr) || !pbr.TryGetProperty("baseColorTexture", out var bct)) return null;
            var texture = textures[bct.GetProperty("index").GetInt32()];
            if (!texture.TryGetProperty("source", out var source)) return null;
            var image = images[source.GetInt32()];
            if (image.TryGetProperty("uri", out var uri)) return decode(Uri(uri.GetString() ?? "", "picture"));
            var view = views[image.GetProperty("bufferView").GetInt32()];
            return decode(buffers[Int(view, "buffer")].AsSpan(Int(view, "byteOffset"), Int(view, "byteLength")).ToArray());
        }
    }

    private static (BgdaPiece Piece, int Triangles)? Piece(string name, List<JsonElement> primitives, double[] world, BgdaArea.AreaTexture texture, uint flags, byte[] head,
        Func<int, double[][]> accessor)
    {
        var corners = new List<((double X, double Y, double Z) P, (double X, double Y, double Z)? N, double U, double V)>();
        foreach (var primitive in primitives)
        {
            if (primitive.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4) throw new InvalidDataException($"{name} isn't made of triangles.");
            var attributes = primitive.GetProperty("attributes");
            if (!attributes.TryGetProperty("POSITION", out var pa)) continue;
            var positions = accessor(pa.GetInt32());
            var normals = attributes.TryGetProperty("NORMAL", out var na) ? accessor(na.GetInt32()) : null;
            var uvs = attributes.TryGetProperty("TEXCOORD_0", out var ta) ? accessor(ta.GetInt32())
                : throw new InvalidDataException($"{name} has no UVs: unwrap it on its picture first.");
            var indices = primitive.TryGetProperty("indices", out var ia) ? accessor(ia.GetInt32()).Select(v => (int)v[0]).ToArray() : Enumerable.Range(0, positions.Length).ToArray();
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    var j = indices[i + k];
                    var p = ArmorGltf.Transform(world, positions[j], 1);
                    (double, double, double)? normal = null;
                    if (normals != null)
                    {
                        var m = ArmorGltf.NormalTransform(world, normals[j]);
                        normal = ArmorGltf.FromGltf(m[0], m[1], m[2]);
                    }

                    corners.Add((ArmorGltf.FromGltf(p[0], p[1], p[2]), normal, uvs[j][0], uvs[j][1]));
                }
            }
        }

        if (corners.Count == 0) return null;
        // the piece's own middle, so its corners fit 16 bits wherever it stands
        static int Quarter(double v) => (int)Math.Round(v * 4);
        var middle = new[]
        {
            Quarter((corners.Min(c => c.P.X) + corners.Max(c => c.P.X)) / 2), Quarter((corners.Min(c => c.P.Y) + corners.Max(c => c.P.Y)) / 2), Quarter(corners.Min(c => c.P.Z))
        };
        var ids = new Dictionary<(int, int, int, int, int, int), int>();
        var points = new List<short[]>();
        var directions = new List<sbyte[]>();
        var triangles = new List<BgdaPieceWriter.Corner[]>();
        for (var i = 0; i < corners.Count; i += 3)
        {
            // a triangle without normals faces the way it is wound
            var (a, b, c) = (corners[i].P, corners[i + 1].P, corners[i + 2].P);
            var face = ((b.Y - a.Y) * (c.Z - a.Z) - (b.Z - a.Z) * (c.Y - a.Y), (b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z), (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            var triangle = new BgdaPieceWriter.Corner[3];
            for (var k = 0; k < 3; k++)
            {
                var corner = corners[i + k];
                var (nx, ny, nz) = corner.N ?? face;
                var length = Math.Sqrt((nx * nx) + (ny * ny) + (nz * nz));
                if (length <= 0 || double.IsNaN(length)) (nx, ny, nz, length) = (0, 0, 1, 1);
                int N(double v) => (int)Math.Round(v / length * 127);
                var key = (Quarter(corner.P.X) - middle[0], Quarter(corner.P.Y) - middle[1], Quarter(corner.P.Z) - middle[2], N(nx), N(ny), N(nz));
                if (Math.Max(Math.Abs(key.Item1), Math.Max(Math.Abs(key.Item2), Math.Abs(key.Item3))) > short.MaxValue)
                    throw new InvalidDataException($"{name} is too big for a piece (16,383 units at most). One unit in Blender is one of the level's; a hero is about 60 tall.");
                if (!ids.TryGetValue(key, out var id))
                {
                    ids[key] = id = points.Count;
                    points.Add(new[] { (short)key.Item1, (short)key.Item2, (short)key.Item3 });
                    directions.Add(new[] { (sbyte)key.Item4, (sbyte)key.Item5, (sbyte)key.Item6 });
                }

                double u = Math.Round(corner.U * texture.Texture.Width * 16), v = Math.Round(corner.V * texture.Texture.Height * 16);
                if (Math.Abs(u) > short.MaxValue || Math.Abs(v) > short.MaxValue) throw new InvalidDataException($"{name}'s UVs repeat its picture too often.");
                triangle[k] = new BgdaPieceWriter.Corner(id, (short)u, (short)v);
            }

            triangles.Add(triangle);
        }

        triangles.RemoveAll(t => t[0].Vertex == t[1].Vertex || t[1].Vertex == t[2].Vertex || t[0].Vertex == t[2].Vertex);
        if (triangles.Count == 0) return null;
        if (middle.Any(v => v is < short.MinValue or > short.MaxValue)) throw new InvalidDataException($"{name} is too far from the middle of the file (8,191 units at most).");
        var piece = new BgdaPiece
        {
            From = name, Mesh = BgdaPieceWriter.Write(points, directions, triangles, BgdaPieceWriter.HeadFor(head, flags)), Flags = flags, Texture = texture,
            Position = middle.Select(v => (short)v).ToArray()
        };
        piece.Bounds = BgdaPieceMesh.Bounds(new BgdaWorldParts.Element { Mesh = piece.Mesh, Flags = piece.Flags, Position = piece.Position })
                       ?? throw new InvalidDataException($"{name} draws nothing.");
        return (piece, triangles.Count);
    }

    // ───────────────────────────── pictures ─────────────────────────────

    /// <summary>One texture of each size a level has that is whole (no part of its picture left out), smallest first.</summary>
    public static List<BgdaArea.AreaTexture> Sizes(IEnumerable<BgdaArea.AreaTexture> textures) => textures
        .Where(t => t.Texture.Blocks.Select(b => (b.X, b.Y)).Distinct().Count() == t.Texture.PictureWidth / 16 * (t.Texture.PictureHeight / 16))
        .GroupBy(t => (t.Texture.Width, t.Texture.Height)).Select(g => g.First()).OrderBy(t => t.Texture.Width * t.Texture.Height).ToList();

    private static (BgdaArea.AreaTexture Texture, uint Flags, string Note) Fitted(Image image, IReadOnlyList<BgdaArea.AreaTexture> sizes, string origin)
    {
        if (sizes.Count == 0) throw new InvalidDataException("The levels at hand have no texture whose size a new picture can take.");
        var size = sizes.FirstOrDefault(t => t.Texture.Width == image.Width && t.Texture.Height == image.Height)
                   ?? sizes.FirstOrDefault(t => t.Texture.Width >= image.Width && t.Texture.Height >= image.Height)
                   ?? sizes[^1];
        int width = size.Texture.Width, height = size.Texture.Height, stride = size.Texture.PictureWidth, rows = size.Texture.PictureHeight;
        var pixels = Scale(image, width, height);
        var seeThrough = false;
        for (var i = 3; i < pixels.Length && !seeThrough; i += 4) seeThrough = pixels[i] < 250;

        // stored at half brightness (the game doubles it); the alpha of a plain piece is its darkness, 0 in the light, and a see-through one's how little there is of it
        var stored = new byte[stride * rows * 4];
        for (var y = 0; y < rows; y++)
        for (var x = 0; x < stride; x++)
        {
            int from = ((Math.Min(y, height - 1) * width) + Math.Min(x, width - 1)) * 4, to = ((y * stride) + x) * 4;
            for (var k = 0; k < 3; k++) stored[to + k] = (byte)((pixels[from + k] + 1) / 2);
            stored[to + 3] = seeThrough ? (byte)Math.Round((255 - pixels[from + 3]) * 128 / 255.0) : (byte)0;
        }

        var made = new BgdaArea.AreaTexture { Chunk = size.Chunk, Texture = size.Texture, Picture = stored, Origin = origin };
        return (made, seeThrough ? 1 | SeeThrough : 1, (width, height) == (image.Width, image.Height)
            ? $"its own picture, {width} x {height}" : $"its own picture ({image.Width} x {image.Height}), made {width} x {height}: a level's texture can only have a size the levels have");
    }

    /// <summary>A picture at another size: each new pixel the mean of what it covers, or between the four nearest where it grows.</summary>
    private static byte[] Scale(Image image, int width, int height)
    {
        if (image.Width == width && image.Height == height) return image.Rgba;
        var result = new byte[width * height * 4];
        static IEnumerable<(int At, double Weight)> Covers(int i, int to, int from)
        {
            var step = (double)from / to;
            if (step <= 1)
            {
                var centre = Math.Max(0, Math.Min(from - 1, ((i + 0.5) * step) - 0.5));
                var low = (int)centre;
                yield return (low, 1 - (centre - low));
                if (low + 1 < from) yield return (low + 1, centre - low);
                yield break;
            }

            double start = i * step, end = start + step;
            for (var k = (int)start; k < end && k < from; k++) yield return (k, Math.Min(end, k + 1) - Math.Max(start, k));
        }

        var columns = Enumerable.Range(0, width).Select(x => Covers(x, width, image.Width).ToArray()).ToArray();
        for (var y = 0; y < height; y++)
        {
            var covered = Covers(y, height, image.Height).ToArray();
            for (var x = 0; x < width; x++)
            {
                double total = 0;
                var sum = new double[4];
                foreach (var (row, a) in covered)
                foreach (var (column, b) in columns[x])
                {
                    total += a * b;
                    for (var k = 0; k < 4; k++) sum[k] += a * b * image.Rgba[(((row * image.Width) + column) * 4) + k];
                }

                for (var k = 0; k < 4; k++) result[(((y * width) + x) * 4) + k] = (byte)Math.Round(sum[k] / total);
            }
        }

        return result;
    }
}
