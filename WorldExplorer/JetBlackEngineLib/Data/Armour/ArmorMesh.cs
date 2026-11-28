// ═══════════════════════════════════════════════════════════════════════════════
// An ARMOR.YAK model as plain geometry: vertices (position in model space and bind pose,
// normal, bone weights) and triangles whose corners carry their own texture coordinates.
// It's what ArmorModelWriter turns into the game's VIF model, and what an existing model
// gives back (FromModel), so a shape made anywhere (OBJ, glTF, Blender) can be written.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Armour;

public sealed class ArmorMesh
{
    /// <summary>
    /// A vertex: position in units (x left-right, y front-back, z up), normal, and up to four (bone, weight)
    /// influences whose weights add up to 255.
    /// </summary>
    public sealed record Vertex(double X, double Y, double Z, double NX, double NY, double NZ, (int Bone, int Weight)[] Weights);

    /// <summary>A triangle corner: a vertex and its texture coordinates in texels.</summary>
    public readonly record struct Corner(int Vertex, double U, double V);

    /// <summary>A triangle, its corners in the order WorldExplorer draws them (<see cref="ArmorModel.GetTriangles"/>).</summary>
    public readonly record struct Triangle(Corner A, Corner B, Corner C);

    public List<Vertex> Vertices { get; } = new();
    public List<Triangle> Triangles { get; } = new();

    /// <summary>
    /// The geometry of an existing model: one vertex per distinct (position, normal, weights) — the copies of a point the
    /// chunks repeat become one — and every triangle it draws, with its corners' texture coordinates.
    /// </summary>
    public static ArmorMesh FromModel(ArmorModel model)
    {
        var mesh = new ArmorMesh();
        var p = model.GetPositions();
        var n = model.GetNormals();
        var w = model.GetWeights();
        var uvs = model.GetUvs();
        var index = new Dictionary<string, int>();
        var map = new int[model.VertexCount];
        for (var i = 0; i < map.Length; i++)
        {
            var key = string.Join(",", Enumerable.Range(0, 3).Select(a => Math.Round(p[3 * i + a] * 16))) + "|" +
                      string.Join(",", Enumerable.Range(0, 3).Select(a => Math.Round(n[3 * i + a] * 127))) + "|" +
                      string.Join(";", w[i].Select(x => $"{x.Bone}:{x.Weight}"));
            if (!index.TryGetValue(key, out var v))
            {
                v = mesh.Vertices.Count;
                index[key] = v;
                mesh.Vertices.Add(new Vertex(p[3 * i], p[3 * i + 1], p[3 * i + 2], n[3 * i], n[3 * i + 1], n[3 * i + 2], w[i]));
            }

            map[i] = v;
        }

        foreach (var t in model.GetTriangles())
        {
            Corner C(int vertex, int slot) => new(map[vertex], uvs[t.Chunk][2 * slot], uvs[t.Chunk][2 * slot + 1]);
            mesh.Triangles.Add(new Triangle(C(t.A, t.SA), C(t.B, t.SB), C(t.C, t.SC)));
        }

        return mesh;
    }

    /// <summary>
    /// The triangles as comparable keys, each turned to start at its smallest corner (so the winding counts but not
    /// where it starts): positions in 1/16 units, normals in 1/127, weights and texture coordinates in 1/16 texel.
    /// Two meshes that draw the same thing give the same sorted list.
    /// </summary>
    public List<string> TriangleKeys()
    {
        string Key(Corner c)
        {
            var v = Vertices[c.Vertex];
            return $"{Math.Round(v.X * 16)},{Math.Round(v.Y * 16)},{Math.Round(v.Z * 16)}/" +
                   $"{Math.Round(v.NX * 127)},{Math.Round(v.NY * 127)},{Math.Round(v.NZ * 127)}/" +
                   string.Join(";", v.Weights.OrderBy(x => x.Bone).Select(x => $"{x.Bone}:{x.Weight}")) +
                   $"/{Math.Round(c.U * 16)},{Math.Round(c.V * 16)}";
        }

        var keys = new List<string>();
        foreach (var t in Triangles)
        {
            var k = new[] { Key(t.A), Key(t.B), Key(t.C) };
            if (k[0] == k[1] || k[1] == k[2] || k[0] == k[2]) continue; // draws nothing
            var first = Enumerable.Range(0, 3).OrderBy(i => k[i], StringComparer.Ordinal).First();
            keys.Add($"{k[first]} | {k[(first + 1) % 3]} | {k[(first + 2) % 3]}");
        }

        keys.Sort(StringComparer.Ordinal);
        return keys;
    }
}
