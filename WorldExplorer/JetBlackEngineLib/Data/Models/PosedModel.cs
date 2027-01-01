// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Models/PosedModel.cs
//
// A Dark Alliance model that movements move: its triangles, made once, and where its points are in any pose. Each point goes with up to four bones;
// a bone takes a point from where the two rest to where the bone is now.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Models;

public sealed class PosedModel
{
    private readonly float[] _places, _normals;
    private readonly byte[] _bones;     // four to a point
    private readonly float[] _weights;  // the same

    /// <summary>Two to a point, from 0 to 1 across and down the texture (and on past them where it repeats).</summary>
    public float[] TextureAt { get; }

    /// <summary>Three points to a triangle, in the order <see cref="VifDecoder"/> gives them.</summary>
    public int[] Triangles { get; }

    public int Points => _places.Length / 3;

    private PosedModel(float[] places, float[] normals, byte[] bones, float[] weights, float[] textureAt, int[] triangles)
    {
        (_places, _normals, _bones, _weights, TextureAt, Triangles) = (places, normals, bones, weights, textureAt, triangles);
    }

    /// <summary>Reads the meshes of a model that <paramref name="meshes"/> has the bits of. Throws <see cref="ArgumentException"/> when it can't be read.</summary>
    public static PosedModel Read(byte[] vif, int textureWidth, int textureHeight, ulong meshes = ulong.MaxValue)
    {
        var model = new ArmorModel(vif);
        var (p, n, w, uvs) = (model.GetPositions(), model.GetNormals(), model.GetWeights(), model.GetUvs());
        var shown = new bool[model.Chunks.Count];
        for (var c = 0; c < shown.Length; c++) shown[c] = model.MeshOf(c) is var mesh && (mesh >= 64 || (meshes >> mesh & 1) != 0);

        var (places, normals, textureAt) = (new List<float>(), new List<float>(), new List<float>());
        var (bones, weights) = (new List<byte>(), new List<float>());
        var triangles = new List<int>();
        var made = new Dictionary<(int Point, double U, double V), int>();
        int Point(int point, int chunk, int slot)
        {
            var (u, v) = (uvs[chunk][2 * slot], uvs[chunk][2 * slot + 1]);
            if (made.TryGetValue((point, u, v), out var index)) return index;
            made[(point, u, v)] = index = places.Count / 3;
            for (var k = 0; k < 3; k++)
            {
                places.Add((float)p[3 * point + k]);
                normals.Add((float)n[3 * point + k]);
            }

            textureAt.Add((float)(u / Math.Max(1, textureWidth)));
            textureAt.Add((float)(v / Math.Max(1, textureHeight)));
            var total = 0;
            foreach (var (_, weight) in w[point]) total += weight;
            for (var k = 0; k < 4; k++)
            {
                var has = k < w[point].Length && total > 0;
                bones.Add(has ? (byte)w[point][k].Bone : (byte)0);
                weights.Add(has ? w[point][k].Weight / (float)total : k == 0 ? 1 : 0);
            }

            return index;
        }

        foreach (var t in model.GetTriangles())
        {
            if (!shown[t.Chunk]) continue;
            triangles.Add(Point(t.A, t.Chunk, t.SA));
            triangles.Add(Point(t.B, t.Chunk, t.SB));
            triangles.Add(Point(t.C, t.Chunk, t.SC));
        }

        return new PosedModel(places.ToArray(), normals.ToArray(), bones.ToArray(), weights.ToArray(), textureAt.ToArray(), triangles.ToArray());
    }

    /// <summary>
    /// Where the points are and which way they face, three numbers a point.
    /// </summary>
    /// <param name="world">Where each bone is (<see cref="AnimationLayers.World"/>), or null for the model as it is stored.</param>
    /// <param name="rest">Where each bone is in the model as it is stored (<see cref="BgdaAnimation.Rest"/>).</param>
    public (float[] Places, float[] Normals) Pose(IReadOnlyList<BgdaAnimation.Pose>? world, IReadOnlyList<BgdaAnimation.Place>? rest)
    {
        if (world == null || rest == null) return ((float[])_places.Clone(), (float[])_normals.Clone());
        var count = Math.Min(world.Count, rest.Count);

        // each bone as three rows of four: how it turns a point, and where it takes the one that rests at the middle
        var bones = new float[count * 12];
        for (var b = 0; b < count; b++)
        {
            var (x, y, z, w) = (world[b].Turn.X, world[b].Turn.Y, world[b].Turn.Z, world[b].Turn.W);
            double[] m =
            {
                1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w),
                2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w),
                2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)
            };
            var to = new[] { world[b].Place.X, world[b].Place.Y, world[b].Place.Z };
            for (var r = 0; r < 3; r++)
            {
                for (var c = 0; c < 3; c++) bones[12 * b + 4 * r + c] = (float)m[3 * r + c];
                bones[12 * b + 4 * r + 3] = (float)(to[r] - (m[3 * r] * rest[b].X + m[3 * r + 1] * rest[b].Y + m[3 * r + 2] * rest[b].Z));
            }
        }

        var places = new float[_places.Length];
        var normals = new float[_normals.Length];
        for (var i = 0; i < Points; i++)
        {
            var (px, py, pz) = (_places[3 * i], _places[3 * i + 1], _places[3 * i + 2]);
            var (nx, ny, nz) = (_normals[3 * i], _normals[3 * i + 1], _normals[3 * i + 2]);
            for (var k = 0; k < 4; k++)
            {
                var weight = _weights[4 * i + k];
                if (weight == 0) continue;
                var at = 12 * Math.Min(_bones[4 * i + k], count - 1);
                for (var r = 0; r < 3; r++, at += 4)
                {
                    places[3 * i + r] += weight * (bones[at] * px + bones[at + 1] * py + bones[at + 2] * pz + bones[at + 3]);
                    normals[3 * i + r] += weight * (bones[at] * nx + bones[at + 1] * ny + bones[at + 2] * nz);
                }
            }
        }

        return (places, normals);
    }
}
