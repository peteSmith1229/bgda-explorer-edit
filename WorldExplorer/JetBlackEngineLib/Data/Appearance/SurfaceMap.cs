// ═══════════════════════════════════════════════════════════════════════════════
// Where each texel of a character's texture sits on its body: the triangle that draws it, the mesh, and the point in the
// bind pose. Several triangles may draw one texel (mirrored limbs): the first one stands for it.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

public sealed class SurfaceMap
{
    public int Width { get; }
    public int Height { get; }

    /// <summary>Per texel: the triangle that draws it (<see cref="ArmorModel.GetTriangles"/> order), or -1.</summary>
    public int[] Triangle { get; }

    /// <summary>Per texel: x, y, z in the bind pose (units, z up), 0 where nothing is drawn.</summary>
    public float[] Position { get; }

    /// <summary>Per texel: its share of the surface in square units, 0 where nothing is drawn.</summary>
    public float[] Area { get; }

    /// <summary>Per texel: the piece of the texture it is in (triangles joined by a shared corner), or -1 where nothing is drawn.</summary>
    public int[] PieceOf { get; }

    /// <summary>Per triangle: the mesh it belongs to.</summary>
    public int[] MeshOfTriangle { get; }

    /// <summary>The meshes drawn with no options (bit n: mesh n), or all of them when the model draws none by default.</summary>
    public ulong ShownMeshes { get; }

    /// <summary>Whether a texel is on one of the meshes drawn with no options.</summary>
    public bool IsShown(int texel) => Triangle[texel] >= 0 && (ShownMeshes >> MeshOfTriangle[Triangle[texel]] & 1) != 0;

    /// <summary>The box of the meshes drawn by default (all of them when the model has no options).</summary>
    public (double X, double Y, double Z) Min { get; }

    public (double X, double Y, double Z) Max { get; }

    /// <summary>
    /// Whether the model stands like a person: taller than it is deep, with a bone of its own for what is at its top. Only
    /// then are the places told apart; the texels of anything else are all <see cref="BodyPlace.Body"/>.
    /// </summary>
    public bool Stands { get; }

    /// <summary>
    /// Per texel: the part of the body it is on. A piece of the texture is given the place most of it is in, so that a cloak
    /// stays one thing; only a piece that is both head and body is divided.
    /// </summary>
    public BodyPlace[] PlaceOf { get; }

    /// <param name="worn">
    /// The model is something worn: one that goes from the neck to the legs has its places told apart too, without a head.
    /// </param>
    /// <param name="leaveOut">Per texel: taken as drawn by nothing (the wearer's own skin in a piece of armour), or null.</param>
    public SurfaceMap(ArmorModel model, int width, int height, bool worn = false, bool[]? leaveOut = null)
    {
        Width = width;
        Height = height;
        Triangle = new int[width * height];
        Array.Fill(Triangle, -1);
        Position = new float[3 * width * height];
        Area = new float[width * height];

        var triangles = model.GetTriangles();
        var p = model.GetPositions();
        var uvs = model.GetUvs();
        var meshOfChunk = Enumerable.Range(0, model.Chunks.Count).Select(model.MeshOf).ToArray();
        MeshOfTriangle = triangles.Select(t => meshOfChunk[t.Chunk]).ToArray();

        var shown = VifMeshOptions.Read(model.Data)?.DefaultMeshes ?? ulong.MaxValue;
        if (!MeshOfTriangle.Any(m => (shown >> m & 1) != 0)) shown = ulong.MaxValue;
        ShownMeshes = shown;

        // the default meshes first, so that a texel shared with an option's mesh is placed on what is seen
        foreach (var i in Enumerable.Range(0, triangles.Count).OrderBy(i => (shown >> MeshOfTriangle[i] & 1) != 0 ? 0 : 1)) Draw(i);

        var pieces = Pieces(triangles, uvs);
        PieceOf = Triangle.Select(t => t < 0 ? -1 : pieces[t]).ToArray();

        void Draw(int i)
        {
            var t = triangles[i];
            var uv = uvs[t.Chunk];
            double ax = uv[2 * t.SA], ay = uv[2 * t.SA + 1], bx = uv[2 * t.SB], by = uv[2 * t.SB + 1], cx = uv[2 * t.SC], cy = uv[2 * t.SC + 1];
            var cross = Cross(p, t.A, t.B, t.C);
            var surface = Math.Sqrt(cross.X * cross.X + cross.Y * cross.Y + cross.Z * cross.Z) / 2;
            var texels = Math.Abs((bx - ax) * (cy - ay) - (cx - ax) * (by - ay)) / 2;
            var share = (float)(surface / Math.Max(texels, 1));

            void Mark(double u, double v, double wa, double wb, double wc)
            {
                var x = ((int)Math.Floor(u) % width + width) % width;
                var y = ((int)Math.Floor(v) % height + height) % height;
                var o = y * width + x;
                if (Triangle[o] >= 0) return;
                Triangle[o] = i;
                Area[o] = share;
                for (var k = 0; k < 3; k++) Position[3 * o + k] = (float)(wa * p[3 * t.A + k] + wb * p[3 * t.B + k] + wc * p[3 * t.C + k]);
            }

            var den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
            if (Math.Abs(den) > 1e-9)
            {
                int x0 = (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))), x1 = (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx)));
                int y0 = (int)Math.Floor(Math.Min(ay, Math.Min(by, cy))), y1 = (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy)));
                for (var y = y0; y <= y1; y++)
                {
                    for (var x = x0; x <= x1; x++)
                    {
                        double px = x + 0.5, py = y + 0.5;
                        var w0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den;
                        var w1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den;
                        if (w0 >= -1e-9 && w1 >= -1e-9 && 1 - w0 - w1 >= -1e-9) Mark(px, py, w0, w1, 1 - w0 - w1);
                    }
                }
            }

            // corners last: a triangle too thin to hold a texel's centre still draws them
            Mark(ax, ay, 1, 0, 0);
            Mark(bx, by, 0, 1, 0);
            Mark(cx, cy, 0, 0, 1);
        }

        var body = new List<int>();
        for (var i = 0; i < triangles.Count; i++)
        {
            if ((shown >> MeshOfTriangle[i] & 1) == 0) continue;
            body.Add(triangles[i].A);
            body.Add(triangles[i].B);
            body.Add(triangles[i].C);
        }

        var lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
        var hi = new[] { double.MinValue, double.MinValue, double.MinValue };
        foreach (var v in body)
        {
            for (var k = 0; k < 3; k++)
            {
                lo[k] = Math.Min(lo[k], p[3 * v + k]);
                hi[k] = Math.Max(hi[k], p[3 * v + k]);
            }
        }

        if (body.Count == 0) lo = hi = new double[3];
        Min = (lo[0], lo[1], lo[2]);
        Max = (hi[0], hi[1], hi[2]);
        var bones = FindBones(model, triangles, p, i => (shown >> MeshOfTriangle[i] & 1) != 0, worn ? 0.08 : 0);
        Stands = bones != null;
        PlaceOf = new BodyPlace[width * height];
        if (worn) bones ??= FindWornBones(model, triangles, p);
        if (bones != null) FillPlaces(bones, triangles);
        if (leaveOut == null) return;
        if (leaveOut.Length != Triangle.Length) throw new ArgumentException($"{leaveOut.Length} flags for a {width}x{height} texture.");
        for (var i = 0; i < Triangle.Length; i++)
        {
            if (leaveOut[i]) (Triangle[i], PieceOf[i], Area[i], PlaceOf[i]) = (-1, -1, 0, BodyPlace.Body);
        }
    }

    /// <summary>Per triangle: a number shared by the triangles it is joined to by corners at the same point of the texture.</summary>
    private static int[] Pieces(List<(int A, int B, int C, int Chunk, int SA, int SB, int SC)> triangles, List<double[]> uvs)
    {
        var parent = Enumerable.Range(0, triangles.Count).ToArray();
        int Root(int t)
        {
            while (parent[t] != t) t = parent[t] = parent[parent[t]];
            return t;
        }

        var first = new Dictionary<(double, double), int>();
        for (var i = 0; i < triangles.Count; i++)
        {
            var t = triangles[i];
            var uv = uvs[t.Chunk];
            foreach (var s in new[] { t.SA, t.SB, t.SC })
            {
                if (!first.TryAdd((uv[2 * s], uv[2 * s + 1]), i)) parent[Root(i)] = Root(first[(uv[2 * s], uv[2 * s + 1])]);
            }
        }

        return Enumerable.Range(0, triangles.Count).Select(Root).ToArray();
    }

    private static (double X, double Y, double Z) Cross(double[] p, int a, int b, int c)
    {
        double ux = p[3 * b] - p[3 * a], uy = p[3 * b + 1] - p[3 * a + 1], uz = p[3 * b + 2] - p[3 * a + 2];
        double vx = p[3 * c] - p[3 * a], vy = p[3 * c + 1] - p[3 * a + 1], vz = p[3 * c + 2] - p[3 * a + 2];
        return (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
    }

    /// <summary>Per vertex, the place of the bone that moves it most; null when the model doesn't stand like a person.</summary>
    /// <param name="leastHead">
    /// The least share of the surface a head has. The elf's clothes have her head on (12%); a robe's collar, on the same
    /// bones, isn't one (up to 5%).
    /// </param>
    private BodyPlace[]? FindBones(ArmorModel model, List<(int A, int B, int C, int Chunk, int SA, int SB, int SC)> triangles,
        double[] p, Func<int, bool> isShown, double leastHead)
    {
        double height = Max.Z - Min.Z, deep = Max.Y - Min.Y;
        if (height <= 0 || height < 1.2 * deep) return null;
        var bone = MainBones(model);
        var parts = BoneParts(bone, triangles, p, isShown);
        if (parts.Count < 2) return null; // a thing, all in one piece
        var top = Min.Z + 0.90 * height;
        var head = parts.OrderByDescending(b => b.Value.Where(v => v.Z > top).Sum(v => v.Area)).First();
        double Low(List<(double X, double Z, double Area)> part, double share)
        {
            var left = share * part.Sum(v => v.Area);
            foreach (var v in part.OrderBy(v => v.Z))
            {
                left -= v.Area;
                if (left <= 0) return v.Z;
            }

            return Min.Z;
        }

        var neck = Low(head.Value, 0.12);
        if (neck < Min.Z + 0.6 * height || Math.Abs(Middle(head.Value, v => v.X)) > 0.1 * height) return null;

        // the game's skeletons number the hips, legs, spine and head first, then an arm at a time (clavicle to fingers)
        var placeOfBone = parts.ToDictionary(b => b.Key, b =>
        {
            double x = Math.Abs(Middle(b.Value, v => v.X)) / height, at = (Middle(b.Value, v => v.Z) - Min.Z) / height;
            var isNeck = Min.Z + at * height > neck && x < 0.1;
            return b.Key == head.Key || isNeck ? BodyPlace.Head
                : b.Key > head.Key && x > 0.095 && at > 0.3 ? BodyPlace.Arms
                : at < 0.09 ? BodyPlace.Feet
                : at < 0.52 ? BodyPlace.Legs
                : BodyPlace.Torso;
        });
        var heads = parts.Where(b => placeOfBone[b.Key] == BodyPlace.Head).Sum(b => b.Value.Sum(v => v.Area));
        if (heads < leastHead * parts.Sum(b => b.Value.Sum(v => v.Area))) return null;
        return bone.Select(b => placeOfBone.GetValueOrDefault(b, BodyPlace.Torso)).ToArray();
    }

    /// <summary>Per vertex: the bone that moves it most.</summary>
    private static int[] MainBones(ArmorModel model) =>
        model.GetWeights().Select(w => w.Length == 0 ? 0 : w.OrderByDescending(x => x.Weight).First().Bone).ToArray();

    /// <summary>Each bone's surface: the points of the triangles it moves, with the area each stands for.</summary>
    private static Dictionary<int, List<(double X, double Z, double Area)>> BoneParts(int[] bone,
        List<(int A, int B, int C, int Chunk, int SA, int SB, int SC)> triangles, double[] p, Func<int, bool> isShown)
    {
        var parts = new Dictionary<int, List<(double X, double Z, double Area)>>();
        for (var i = 0; i < triangles.Count; i++)
        {
            if (!isShown(i)) continue;
            var t = triangles[i];
            var c = Cross(p, t.A, t.B, t.C);
            var area = Math.Sqrt(c.X * c.X + c.Y * c.Y + c.Z * c.Z) / 6;
            foreach (var v in new[] { t.A, t.B, t.C })
            {
                if (!parts.TryGetValue(bone[v], out var list)) parts[bone[v]] = list = new List<(double, double, double)>();
                list.Add((p[3 * v], p[3 * v + 2], area));
            }
        }

        return parts;
    }

    private static double Middle(List<(double X, double Z, double Area)> part, Func<(double X, double Z, double Area), double> of) =>
        part.Sum(v => of(v) * v.Area) / Math.Max(1e-9, part.Sum(v => v.Area));

    /// <summary>
    /// The same for a body armour, which stops at the neck: its height there is about 7/8 of its wearer's. Null for boots,
    /// gloves and helmets, which are one place anyway.
    /// </summary>
    private BodyPlace[]? FindWornBones(ArmorModel model, List<(int A, int B, int C, int Chunk, int SA, int SB, int SC)> triangles, double[] p)
    {
        const double least = 25; // units: the shortest body armour is 39 high, the highest boots 17
        if (Max.Z - Min.Z < least) return null;
        var height = Max.Z / 0.875; // the ground is at 0
        var bone = MainBones(model);
        var placeOfBone = BoneParts(bone, triangles, p, _ => true).ToDictionary(b => b.Key, b =>
        {
            double x = Math.Abs(Middle(b.Value, v => v.X)) / height, at = Middle(b.Value, v => v.Z) / height;
            return x > 0.095 && at > 0.6 ? BodyPlace.Arms : at < 0.09 ? BodyPlace.Feet : at < 0.52 ? BodyPlace.Legs : BodyPlace.Torso;
        });
        return bone.Select(b => placeOfBone.GetValueOrDefault(b, BodyPlace.Torso)).ToArray();
    }

    private void FillPlaces(BodyPlace[] placeOfVertex, List<(int A, int B, int C, int Chunk, int SA, int SB, int SC)> triangles)
    {
        // a texel's own place: that of most of its triangle's corners
        var ofTriangle = triangles.Select(t =>
        {
            var (a, b, c) = (placeOfVertex[t.A], placeOfVertex[t.B], placeOfVertex[t.C]);
            return b == c ? b : a;
        }).ToArray();
        var shares = new Dictionary<int, double[]>();
        for (var i = 0; i < Triangle.Length; i++)
        {
            if (Triangle[i] < 0) continue;
            if (!shares.TryGetValue(PieceOf[i], out var s)) shares[PieceOf[i]] = s = new double[6];
            s[(int)ofTriangle[Triangle[i]]] += Area[i] + 1e-6;
        }

        for (var i = 0; i < Triangle.Length; i++)
        {
            if (Triangle[i] < 0) continue;
            var s = shares[PieceOf[i]];
            var head = s[(int)BodyPlace.Head] / s.Sum();
            var own = ofTriangle[Triangle[i]];
            var body = (BodyPlace)Enumerable.Range(2, 4).OrderByDescending(k => s[k]).First();
            PlaceOf[i] = head > 0.75 ? BodyPlace.Head : head < 0.25 ? body : own == BodyPlace.Head ? own : body;
        }
    }
}
