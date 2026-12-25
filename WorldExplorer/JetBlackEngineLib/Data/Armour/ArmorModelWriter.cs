// ═══════════════════════════════════════════════════════════════════════════════
// Writes an ArmorMesh as an ARMOR.YAK model the game draws: new shapes, any number of
// vertices and triangles (within the slot's buffer).
//
// The layout is the shipped files' (all 6,243 chunks of ARMOR.YAK measured):
//   header (0x80 bytes): the replaced piece's, with the mesh offsets (+0x28 start, +0x2C end of the
//     VIF data), bounding box (+0x30) and eight points (+0x40: vertices of the piece in whole units,
//     median 0.6 units from one in the shipped files) remade as ArmorModel.EditPositions moves them;
//     one mesh at 0x80; the file padded with zeros to 0x80.
//     (Eight shipped elf pieces have leftover data from another model before their mesh at 0x700;
//     nothing points at it.)
//   each chunk, 16-byte aligned (NOPs):
//     ITOP V
//     UNPACK V3-16  positions  → 0        (s16, 1/16 unit)            +TOPS
//     UNPACK V3-8   normals    → V        (s8, ×127)                  +TOPS
//     UNPACK V3-16U slot table → 2V       (V + 2 entries)             +TOPS
//     UNPACK V4-8U  weights    → 3V + 2   (W entries)                 +TOPS
//     UNPACK V4-16U copies     → 3V+2+W   (count, then pairs)         +TOPS
//     UNPACK V4-32U GIF tag(s) → 3V+2+W+E (1 for program 66, 2 for 68) +TOPS
//     MSCAL 66 | 68
//     STCYCL CL = registers, WL = 1; UNPACK V2-16U UVs → 0x81, one per output slot; STCYCL 1, 1
//   Inputs end by 0x80 (the output starts there). Program 66 (UV, RGBAQ, XYZF2: cloth): at most
//   41 vertices and 83 output slots; 68 (UV, NOP, RGBAQ, XYZF2: metal): 40 and 62.
//
// The output is a triangle strip of N slots (GIF NLOOP). Slot s is at address
// registers × s + (0 for 66, 1 for 68); bit 15 (ADC) means "draws no triangle". Entry 0 and
// 1 of the slot table are fixed; entry 2 + i is vertex i's: (where it goes | ADC, a copy's
// source, the copy's destination | ADC). A slot showing a vertex again is a copy of the slot
// it went to, made by a later vertex's entry (from a slot written at least one entry before,
// as the game's files always do) or by the copy list after it ((count, 0, 0, 0), then two
// copies per entry). A copy that isn't needed is slot 0 onto itself (slot 1 for slot 0's own
// vertex: program 68 stores an entry's copy after its vertex), as shipped.
//
// Weights, one entry or more per vertex in order: a run (bone × 4, 255, 0xFF, count ≤ 255)
// for consecutive vertices on one bone; two bones (b1 × 4, w1, b2 × 4, w2) adding to 255;
// three or four bones as two entries, the first adding to less than 255, the second
// (b3 × 4, w3, b4 × 4 | 0xFF, w4 | 0xFF). The list ends in a run of count 255 (the game's
// program reads one entry past the vertices; see EncodeChunk). +0x38 is the triangle count.
//
// Triangle j of the output strip is (s_j, s_j+1, s_j+2) when j is even and (s_j+1, s_j, s_j+2) when
// odd (as WorldExplorer reads it), so every strip goes where its triangles keep their winding.
//
// Re-writing all 236 shipped pieces gives exactly their triangles, 1.2% more bytes than the game's own
// (210,309 vertex entries against 205,835, 339,997 slots against 333,862), each in its buffer.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Armour;

public static class ArmorModelWriter
{
    private sealed record Program(int Number, int Registers, int Residue, int MaxVertices, int MaxSlots,
        (ulong Lo, ulong Hi)[] Tags, int CycleLength);

    private static readonly Program Program66 = new(66, 3, 0, 41, 83,
        new[] { (0x30AE400000008000UL, 0x413UL) }, 3);

    private static readonly Program Program68 = new(68, 4, 1, 40, 62,
        new[] { (0x40AE400000008000UL, 0x41F3UL), (0x41AE400000008000UL, 0x413FUL) }, 4);

    private const int InputEnd = 0x80;
    private const int UvAddress = 0x81;

    /// <summary>What a write made.</summary>
    public sealed record Result(byte[] Vif, int Chunks, int Vertices, int Slots, int Triangles);

    /// <summary>
    /// Writes <paramref name="mesh"/> as a model with <paramref name="template"/>'s header (flags, alpha, hidden body
    /// parts unless <paramref name="hiddenBodyParts"/> is given, the two unknown fields) and drawing program. Throws
    /// <see cref="ArgumentException"/> for a mesh that can't be written (a vertex without weights, a bone past 63,
    /// a position past ±2047 units).
    /// </summary>
    public static Result Write(ArmorMesh mesh, byte[] template, ulong? hiddenBodyParts = null)
    {
        var templateModel = new ArmorModel(template);
        var made = Encode(mesh, templateModel.Chunks[0].Program);
        var end = 0x80 + made.Stream.Length;
        var vif = new byte[(end + 0x7F) & ~0x7F];
        template.AsSpan(0, 0x80).CopyTo(vif);
        made.Stream.CopyTo(vif, 0x80);
        if (hiddenBodyParts is { } mask) BitConverter.TryWriteBytes(vif.AsSpan(0, 8), mask);
        vif[0x12] = 1; // one mesh
        BitConverter.TryWriteBytes(vif.AsSpan(0x28, 4), 0x80);
        BitConverter.TryWriteBytes(vif.AsSpan(0x2C, 4), end);
        WriteBounds(vif, made.Vertices, templateModel);
        BitConverter.TryWriteBytes(vif.AsSpan(0x38, 4), made.Triangles); // the triangles (226 of 236 shipped pieces)
        return new Result(vif, made.Chunks, made.Vertices.Count, made.Slots, made.Triangles);
    }

    /// <summary>
    /// Writes a model of several meshes (a character's body, hair, hats…) again: <paramref name="meshes"/> has one for each of
    /// <paramref name="template"/>'s, null to keep that mesh's own bytes. Each is drawn with the program its mesh had. The header stays (the
    /// options that show and hide meshes among it) but for the places of the meshes and the box of each new one. Its sample points and the count
    /// beside each box aren't understood for a model of several meshes, and stay as they were: the game drew two models written this way (the
    /// detailed bar patron and townswoman of December 2026). Throws <see cref="ArgumentException"/> as <see cref="Write"/> does.
    /// </summary>
    public static Result WriteMeshes(IReadOnlyList<ArmorMesh?> meshes, byte[] template)
    {
        var old = new ArmorModel(template);
        var count = old.MeshCount;
        if (meshes.Count != count) throw new ArgumentException($"The model has {count} meshes, not {meshes.Count}.");
        var places = Enumerable.Range(0, count + 1).Select(k => BitConverter.ToInt32(template, 0x28 + 4 * k)).ToArray();
        var vif = new List<byte>(template[..places[0]]);
        var newPlaces = new int[count + 1];
        var total = new Result(Array.Empty<byte>(), 0, 0, 0, 0);
        var boxes = new List<(int At, byte[] Bytes)>();
        for (var k = 0; k < count; k++)
        {
            newPlaces[k] = vif.Count;
            if (meshes[k] is not { } mesh)
            {
                vif.AddRange(template[places[k]..places[k + 1]]);
                continue;
            }

            var chunk = Enumerable.Range(0, old.Chunks.Count).FirstOrDefault(c => old.MeshOf(c) == k, 0);
            var made = Encode(mesh, old.Chunks[chunk].Program);
            vif.AddRange(made.Stream);
            total = new Result(total.Vif, total.Chunks + made.Chunks, total.Vertices + made.Vertices.Count, total.Slots + made.Slots, total.Triangles + made.Triangles);
            boxes.Add((0x28 + 4 * (count + 1) + 10 * k, MeshBox(made, ArmorMesh.FromModel(old, k), template, 0x28 + 4 * (count + 1) + 10 * k)));
        }

        newPlaces[count] = vif.Count;
        while (vif.Count % 0x80 != 0) vif.Add(0);
        var bytes = vif.ToArray();
        for (var k = 0; k <= count; k++) BitConverter.TryWriteBytes(bytes.AsSpan(0x28 + 4 * k, 4), newPlaces[k]);
        foreach (var (at, box) in boxes) box.CopyTo(bytes, at);
        return total with { Vif = bytes };
    }

    /// <summary>A mesh's 10 bytes after the places: its box in whole units, as far outside it as the old one was, then two numbers that stay.</summary>
    private static byte[] MeshBox(Encoded made, ArmorMesh old, byte[] template, int at)
    {
        var box = template.AsSpan(at, 10).ToArray();
        for (var axis = 0; axis < 3; axis++)
        {
            double Of(ArmorMesh.Vertex v) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
            double New(Quantized v) => (axis == 0 ? v.X : axis == 1 ? v.Y : v.Z) / 16.0;
            var (low, high) = (0.0, 0.0);
            if (old.Vertices.Count > 0)
            {
                low = Math.Clamp(Math.Floor(old.Vertices.Min(Of)) - (sbyte)box[axis], 0, 2);
                high = Math.Clamp((sbyte)box[3 + axis] - Math.Ceiling(old.Vertices.Max(Of)), 0, 2);
            }

            box[axis] = (byte)(sbyte)Math.Clamp(Math.Floor(made.Vertices.Min(New)) - low, -128, 127);
            box[3 + axis] = (byte)(sbyte)Math.Clamp(Math.Ceiling(made.Vertices.Max(New)) + high, -128, 127);
        }

        return box;
    }

    /// <summary>A mesh as the game's VIF stream (whole 16-byte lines), and what is in it.</summary>
    private sealed record Encoded(byte[] Stream, int Chunks, List<Quantized> Vertices, int Slots, int Triangles);

    private static Encoded Encode(ArmorMesh mesh, int drawingProgram)
    {
        var program = drawingProgram switch
        {
            66 => Program66,
            68 => Program68,
            var other => throw new ArgumentException($"The template's drawing program {other} isn't one of 66 or 68.")
        };

        // vertices as the game stores them; identical ones become one
        var vertices = new List<Quantized>();
        var vertexIndex = new Dictionary<string, int>();
        var map = new int[mesh.Vertices.Count];
        for (var i = 0; i < mesh.Vertices.Count; i++)
        {
            var q = Quantize(mesh.Vertices[i], i);
            if (!vertexIndex.TryGetValue(q.Key, out var v))
            {
                v = vertices.Count;
                vertexIndex[q.Key] = v;
                vertices.Add(q);
            }

            map[i] = v;
        }

        // corners: a vertex with its texture coordinates (a strip shares a corner only when both match)
        var corners = new List<(int Vertex, short U, short V)>();
        var cornerIndex = new Dictionary<(int, short, short), int>();
        int CornerOf(ArmorMesh.Corner c)
        {
            if (c.Vertex < 0 || c.Vertex >= map.Length) throw new ArgumentException($"A triangle uses vertex {c.Vertex}, which isn't there.");
            var key = (map[c.Vertex], ToShort(c.U * 16, "A texture coordinate"), ToShort(c.V * 16, "A texture coordinate"));
            if (!cornerIndex.TryGetValue(key, out var id))
            {
                id = corners.Count;
                cornerIndex[key] = id;
                corners.Add(key);
            }

            return id;
        }

        var triangles = new List<(int A, int B, int C)>();
        foreach (var t in mesh.Triangles)
        {
            var (a, b, c) = (CornerOf(t.A), CornerOf(t.B), CornerOf(t.C));
            if (corners[a].Vertex == corners[b].Vertex || corners[b].Vertex == corners[c].Vertex ||
                corners[a].Vertex == corners[c].Vertex) continue; // draws nothing
            triangles.Add((a, b, c));
        }

        if (triangles.Count == 0) throw new ArgumentException("The mesh has no triangles to draw.");

        var chunks = Pack(triangles, corners, vertices, program);

        // the VIF stream
        var stream = new List<byte>();
        foreach (var chunk in chunks) EncodeChunk(stream, chunk, corners, vertices, program);
        while (stream.Count % 16 != 0) stream.Add(0);
        return new Encoded(stream.ToArray(), chunks.Count, vertices, chunks.Sum(c => c.Slots.Count), triangles.Count);
    }

    // ───────────────────────────── vertices ─────────────────────────────

    private sealed record Quantized(short X, short Y, short Z, sbyte NX, sbyte NY, sbyte NZ, (int Bone, int Weight)[] Weights)
    {
        public string Key => $"{X},{Y},{Z},{NX},{NY},{NZ}|{WeightKey}";
        public string WeightKey => string.Join(";", Weights.Select(w => $"{w.Bone}:{w.Weight}"));
        public bool SingleBone => Weights.Length == 1;

        /// <summary>Weight entries this vertex takes when not in a run.</summary>
        public int Entries => Weights.Length <= 2 ? 1 : 2;
    }

    private static Quantized Quantize(ArmorMesh.Vertex v, int index)
    {
        // The game stores a normal as the unit normal × 128 (rounded, 127 at most): 98% of the 205,835 shipped normals
        // are exactly that (11% for × 127). A normal read back from a model (whole bytes / 127) is kept byte for byte;
        // any other, and any exactly unit length (an axis from glTF: (0, -1, 0) is -128 in the game's way), is scaled the
        // game's way (a unit normal from glTF gets the game's own bytes 98% of the time, one step off otherwise).
        var len = Math.Sqrt(v.NX * v.NX + v.NY * v.NY + v.NZ * v.NZ);
        static bool Whole(double x) => Math.Abs(x * 127 - Math.Round(x * 127)) < 1e-6;
        var fromModel = Whole(v.NX) && Whole(v.NY) && Whole(v.NZ) && Math.Abs(len - 1) > 1e-9;
        if (len == 0 || double.IsNaN(len)) len = 1;
        sbyte N(double x) => (sbyte)Math.Clamp(Math.Round(fromModel ? x * 127.0 : x / len * 128.0), -128, 127);
        return new Quantized(ToShort(v.X * 16, "A position"), ToShort(v.Y * 16, "A position"), ToShort(v.Z * 16, "A position"),
            N(v.NX), N(v.NY), N(v.NZ), NormalisedWeights(v.Weights, index));
    }

    /// <summary>Up to four influences, heaviest first, adding up to exactly 255.</summary>
    public static (int Bone, int Weight)[] NormalisedWeights((int Bone, int Weight)[] weights, int vertex = -1)
    {
        var merged = weights.Where(w => w.Weight > 0).GroupBy(w => w.Bone)
            .Select(g => (Bone: g.Key, Weight: (double)g.Sum(w => w.Weight))).OrderByDescending(w => w.Weight)
            .ThenBy(w => w.Bone).Take(4).ToList();
        if (merged.Count == 0) throw new ArgumentException($"Vertex {vertex} has no bone weights.");
        foreach (var (bone, _) in merged)
        {
            if (bone is < 0 or > 63) throw new ArgumentException($"Vertex {vertex} uses bone {bone}; bones are 0 to 63.");
        }

        var total = merged.Sum(w => w.Weight);
        var scaled = merged.Select(w => (w.Bone, Weight: (int)Math.Round(w.Weight * 255 / total))).Where(w => w.Weight > 0)
            .ToList();
        if (scaled.Count == 0) scaled.Add((merged[0].Bone, 255));
        var diff = 255 - scaled.Sum(w => w.Weight);
        scaled[0] = (scaled[0].Bone, scaled[0].Weight + diff);
        return scaled.OrderByDescending(w => w.Weight).ThenBy(w => w.Bone).ToArray();
    }

    private static short ToShort(double value, string what)
    {
        var r = Math.Round(value);
        if (r is < short.MinValue or > short.MaxValue || double.IsNaN(r))
        {
            throw new ArgumentException($"{what} is out of range ({value / 16:0.#}; at most ±2047).");
        }

        return (short)r;
    }

    // ───────────────────────────── strips ─────────────────────────────

    /// <summary>A strip: its corners, and the parity it draws with (0: its first triangle is (p0, p1, p2); 1: (p1, p0, p2)).</summary>
    private sealed record Strip(List<int> Corners, int Parity)
    {
        public int Triangles => Corners.Count - 2;
    }

    /// <summary>
    /// Greedy strips over a chunk's triangles (corners as ids): each time the longest strip left, grown both
    /// ways from any triangle (ties: the triangle with the fewest neighbours left). Triangle j of a strip of
    /// parity p is (s_j, s_j+1, s_j+2) when j + p is even and (s_j+1, s_j, s_j+2) when odd.
    /// </summary>
    private static List<Strip> Stripify(List<(int A, int B, int C)> triangles)
    {
        var count = triangles.Count;
        var byEdge = new Dictionary<(int, int), List<int>>();
        var neighbours = new List<int>[count];
        for (var t = 0; t < count; t++)
        {
            neighbours[t] = new List<int>();
            var (a, b, c) = triangles[t];
            foreach (var edge in new[] { (a, b), (b, c), (c, a) })
            {
                if (!byEdge.TryGetValue(edge, out var list)) byEdge[edge] = list = new List<int>();
                list.Add(t);
            }
        }

        for (var t = 0; t < count; t++)
        {
            var (a, b, c) = triangles[t];
            foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) })
            {
                foreach (var dir in new[] { (x, y), (y, x) })
                {
                    if (!byEdge.TryGetValue(dir, out var list)) continue;
                    foreach (var other in list)
                    {
                        if (other != t && !neighbours[t].Contains(other)) neighbours[t].Add(other);
                    }
                }
            }
        }

        var used = new bool[count];
        var stamp = new int[count];
        var generation = 0;

        // the triangle free for this strip with the directed edge from → to, and its third corner
        (int Triangle, int Third) Next(int from, int to)
        {
            if (!byEdge.TryGetValue((from, to), out var list)) return (-1, -1);
            foreach (var t in list)
            {
                if (used[t] || stamp[t] == generation) continue;
                var (a, b, c) = triangles[t];
                var third = (a, b, c) switch
                {
                    _ when a == from && b == to => c,
                    _ when b == from && c == to => a,
                    _ => b
                };
                return (t, third);
            }

            return (-1, -1);
        }

        (Strip Strip, List<int> Used) Grow(int seed, int p0, int p1, int p2)
        {
            generation++;
            stamp[seed] = generation;
            var corners = new List<int> { p0, p1, p2 };
            var taken = new List<int> { seed };
            for (var j = 1; ; j++)
            {
                var m = corners.Count - 1;
                var (t, q) = j % 2 == 0 ? Next(corners[m - 1], corners[m]) : Next(corners[m], corners[m - 1]);
                if (t < 0) break;
                stamp[t] = generation;
                taken.Add(t);
                corners.Add(q);
            }

            // backwards: a corner in front flips the parity, so the order of the old triangles stays the same
            var front = new List<int>();
            var parity = 0;
            while (true)
            {
                var (f0, f1) = front.Count switch
                {
                    0 => (corners[0], corners[1]),
                    1 => (front[0], corners[0]),
                    _ => (front[^1], front[^2])
                };
                var (t, x) = parity == 1 ? Next(f0, f1) : Next(f1, f0);
                if (t < 0) break;
                stamp[t] = generation;
                taken.Add(t);
                front.Add(x);
                parity = 1 - parity;
            }

            front.Reverse();
            front.AddRange(corners);
            return (new Strip(front, parity), taken);
        }

        var strips = new List<Strip>();
        for (var left = count; left > 0;)
        {
            (Strip Strip, List<int> Used)? best = null;
            var bestNeighbours = int.MaxValue;
            for (var t = 0; t < count; t++)
            {
                if (used[t]) continue;
                var free = neighbours[t].Count(n => !used[n]);
                var (a, b, c) = triangles[t];
                foreach (var (x, y, z) in new[] { (a, b, c), (b, c, a), (c, a, b) })
                {
                    var grown = Grow(t, x, y, z);
                    if (best is { } current && (grown.Used.Count < current.Used.Count ||
                                                grown.Used.Count == current.Used.Count && free >= bestNeighbours)) continue;
                    best = grown;
                    bestNeighbours = free;
                }
            }

            foreach (var t in best!.Value.Used) used[t] = true;
            left -= best.Value.Used.Count;
            strips.Add(best.Value.Strip);
        }

        return strips;
    }

    // ───────────────────────────── chunks ─────────────────────────────

    private sealed class Chunk
    {
        /// <summary>Output slots: corner id and ADC (draws no triangle).</summary>
        public readonly List<(int Corner, bool Adc)> Slots = new();

        public int VertexCount;
        public int WeightEntries;
        public int CopyEntries;
        public List<int> Order = new(); // the chunk's vertices in entry order
        public List<(int SourceVertexIndex, int Slot)> Copies = new();
        public int[] DirectSlot = Array.Empty<int>();
    }

    /// <summary>
    /// The strips one after another, every triangle keeping its winding: a strip with an even number of
    /// triangles draws the same from either end and needs a slot of its parity (those of parity 0 go first,
    /// then those of parity 1 after a strip with an odd number, or one padding slot); one with an odd number
    /// goes anywhere, reversed on a slot of the other parity.
    /// </summary>
    private static void Layout(Chunk chunk, List<Strip> strips)
    {
        void Put(IEnumerable<int> corners)
        {
            var i = 0;
            foreach (var corner in corners) chunk.Slots.Add((corner, i++ < 2));
        }

        void PutOdd(Strip strip) =>
            Put(chunk.Slots.Count % 2 == strip.Parity ? strip.Corners : Enumerable.Reverse(strip.Corners));

        var odd = new Queue<Strip>(strips.Where(x => x.Triangles % 2 == 1));
        foreach (var strip in strips.Where(x => x.Triangles % 2 == 0 && x.Parity == 0)) Put(strip.Corners);
        var flipped = strips.Where(x => x.Triangles % 2 == 0 && x.Parity == 1).ToList();
        if (flipped.Count > 0)
        {
            if (odd.Count > 0) PutOdd(odd.Dequeue());
            else chunk.Slots.Add((flipped[0].Corners[0], true)); // padding
            foreach (var strip in flipped) Put(strip.Corners);
        }

        while (odd.Count > 0) PutOdd(odd.Dequeue());
    }

    /// <summary>Lays out a chunk's vertices, copies and weights; false if it breaks a limit.</summary>
    private static bool Plan(Chunk chunk, List<(int Vertex, short U, short V)> corners, List<Quantized> vertices, Program program)
    {
        var inChunk = chunk.Slots.Select(s => corners[s.Corner].Vertex).Distinct().ToList();
        chunk.VertexCount = inChunk.Count;
        if (chunk.VertexCount > program.MaxVertices || chunk.Slots.Count > program.MaxSlots) return false;

        // vertex order: vertices on two to four bones, then one-bone vertices grouped by bone (runs, the last of
        // which the game needs: below); within each, the ones copied most first, so their copies can ride on later
        // entries
        var copiesOf = chunk.Slots.GroupBy(s => corners[s.Corner].Vertex).ToDictionary(g => g.Key, g => g.Count() - 1);
        chunk.Order = inChunk.OrderBy(v => vertices[v].SingleBone ? 1 : 0)
            .ThenBy(v => vertices[v].SingleBone ? vertices[v].Weights[0].Bone : 0)
            .ThenByDescending(v => copiesOf[v]).ThenBy(v => v).ToList();
        var position = new Dictionary<int, int>();
        for (var i = 0; i < chunk.Order.Count; i++) position[chunk.Order[i]] = i;

        // weights
        var entries = 0;
        for (var i = 0; i < chunk.Order.Count;)
        {
            var q = vertices[chunk.Order[i]];
            if (!q.SingleBone)
            {
                entries += q.Entries;
                i++;
                continue;
            }

            var run = 1;
            while (i + run < chunk.Order.Count && run < 255 && vertices[chunk.Order[i + run]].SingleBone &&
                   vertices[chunk.Order[i + run]].Weights[0].Bone == q.Weights[0].Bone) run++;
            entries++;
            i += run;
        }

        // the game's program reads one weight entry more than the vertices use (below): a spare run when no run ends
        // the list
        if (!vertices[chunk.Order[^1]].SingleBone) entries++;
        chunk.WeightEntries = entries;

        // each vertex goes to its first slot; its other slots are copies
        chunk.DirectSlot = new int[chunk.Order.Count];
        Array.Fill(chunk.DirectSlot, -1);
        chunk.Copies = new List<(int, int)>();
        for (var s = 0; s < chunk.Slots.Count; s++)
        {
            var v = position[corners[chunk.Slots[s].Corner].Vertex];
            if (chunk.DirectSlot[v] < 0) chunk.DirectSlot[v] = s;
            else chunk.Copies.Add((v, s));
        }

        // copies that ride on entries: entry i can copy from a vertex before it
        var pending = chunk.Copies.OrderBy(c => c.SourceVertexIndex).ToList();
        var riding = 0;
        var next = 0;
        var available = 0;
        for (var i = 1; i < chunk.Order.Count; i++)
        {
            while (next < pending.Count && pending[next].SourceVertexIndex < i)
            {
                next++;
                available++;
            }

            if (available > 0)
            {
                available--;
                riding++;
            }
        }

        var listed = chunk.Copies.Count - riding;
        chunk.CopyEntries = 1 + (listed + 1) / 2;
        var end = 3 * chunk.VertexCount + 2 + chunk.WeightEntries + chunk.CopyEntries + program.Tags.Length;
        return end <= InputEnd;
    }

    /// <summary>
    /// Chunks as compact patches of the surface: each grows from a triangle beside the last chunk (the one with
    /// the fewest triangles left around it), taking next the triangle that needs the fewest new vertices (then
    /// shares the most edges with the patch, then pulls in the most), until a limit stops it.
    /// </summary>
    private static List<Chunk> Pack(List<(int A, int B, int C)> triangles, List<(int Vertex, short U, short V)> corners,
        List<Quantized> vertices, Program program)
    {
        var count = triangles.Count;
        var tv = triangles.Select(t => new[] { corners[t.A].Vertex, corners[t.B].Vertex, corners[t.C].Vertex }).ToArray();
        var byVertex = new List<int>[vertices.Count];
        for (var i = 0; i < vertices.Count; i++) byVertex[i] = new List<int>();
        for (var t = 0; t < count; t++)
        {
            foreach (var v in tv[t]) byVertex[v].Add(t);
        }

        var remainingAt = byVertex.Select(l => l.Count).ToArray();
        var done = new bool[count];
        var chunks = new List<Chunk>();
        var previous = new HashSet<int>();
        var scan = 0;

        (int A, int B)[] Edges(int t)
        {
            var (a, b, c) = triangles[t];
            static (int, int) E(int x, int y) => x < y ? (x, y) : (y, x);
            return new[] { E(a, b), E(b, c), E(c, a) };
        }

        Chunk? Build(List<int> members)
        {
            var chunk = new Chunk();
            Layout(chunk, Stripify(members.Select(m => triangles[m]).ToList()));
            return Plan(chunk, corners, vertices, program) ? chunk : null;
        }

        for (var left = count; left > 0;)
        {
            var seed = -1;
            var fewest = int.MaxValue;
            foreach (var v in previous)
            {
                foreach (var t in byVertex[v])
                {
                    if (done[t]) continue;
                    var around = remainingAt[tv[t][0]] + remainingAt[tv[t][1]] + remainingAt[tv[t][2]];
                    if (around > fewest || around == fewest && t > seed) continue;
                    fewest = around;
                    seed = t;
                }
            }

            if (seed < 0)
            {
                while (done[scan]) scan++;
                seed = scan;
            }

            var members = new List<int> { seed };
            var inChunk = new HashSet<int> { seed };
            var vset = new HashSet<int>(tv[seed]);
            var edges = new HashSet<(int, int)>(Edges(seed));
            var bones = new HashSet<int>();
            var multi = 0;
            void AddWeights(int v)
            {
                if (vertices[v].SingleBone) bones.Add(vertices[v].Weights[0].Bone);
                else multi += vertices[v].Entries;
            }

            foreach (var v in vset) AddWeights(v);
            var candidates = new HashSet<int>();
            void Touch(int v)
            {
                foreach (var t in byVertex[v])
                {
                    if (!done[t] && !inChunk.Contains(t)) candidates.Add(t);
                }
            }

            foreach (var v in vset) Touch(v);
            var refused = new HashSet<int>();

            // what a triangle adds to the chunk's inputs: 3 per new vertex, and its weight entries
            int Cost(int t, out List<int> fresh)
            {
                fresh = new List<int>();
                var cost = 0;
                List<int>? newBones = null;
                foreach (var v in tv[t])
                {
                    if (vset.Contains(v) || fresh.Contains(v)) continue;
                    fresh.Add(v);
                    cost += 3;
                    var q = vertices[v];
                    if (!q.SingleBone) cost += q.Entries;
                    else if (!bones.Contains(q.Weights[0].Bone) && newBones?.Contains(q.Weights[0].Bone) != true)
                    {
                        cost++;
                        (newBones ??= new List<int>()).Add(q.Weights[0].Bone);
                    }
                }

                return cost;
            }

            var inputs = 3 * vset.Count + 2 + bones.Count + multi + 1 + program.Tags.Length;
            while (true)
            {
                var best = -1;
                (int Cost, int Shared, int Pull) bestScore = (int.MaxValue, 0, 0);
                List<int>? bestFresh = null;
                foreach (var t in candidates)
                {
                    if (refused.Contains(t)) continue;
                    var cost = Cost(t, out var fresh);
                    if (cost > bestScore.Cost) continue;
                    var pull = 0;
                    foreach (var v in fresh)
                    {
                        foreach (var other in byVertex[v])
                        {
                            if (candidates.Contains(other)) pull++;
                        }
                    }

                    var shared = Edges(t).Count(edges.Contains);
                    var better = cost < bestScore.Cost ||
                                 shared > bestScore.Shared ||
                                 shared == bestScore.Shared && (pull > bestScore.Pull || pull == bestScore.Pull && t < best);
                    if (!better) continue;
                    best = t;
                    bestScore = (cost, shared, pull);
                    bestFresh = fresh;
                }

                if (best < 0)
                {
                    // the patch is closed off: carry on from a new place if there's room
                    var next = -1;
                    for (var t = scan; t < count; t++)
                    {
                        if (done[t] || inChunk.Contains(t) || refused.Contains(t)) continue;
                        next = t;
                        break;
                    }

                    if (next < 0) break;
                    candidates.Add(next);
                    if (Cost(next, out _) + inputs > InputEnd)
                    {
                        refused.Add(next);
                        break;
                    }

                    continue;
                }

                // what the chunk needs at least with it: vertices, inputs (no copy list), slots (one strip)
                if (vset.Count + bestFresh!.Count > program.MaxVertices || inputs + bestScore.Cost > InputEnd ||
                    members.Count + 3 > program.MaxSlots)
                {
                    refused.Add(best);
                    continue;
                }

                inputs += bestScore.Cost;
                members.Add(best);
                inChunk.Add(best);
                candidates.Remove(best);
                foreach (var e in Edges(best)) edges.Add(e);
                foreach (var v in bestFresh)
                {
                    vset.Add(v);
                    AddWeights(v);
                    Touch(v);
                }
            }

            // the strips and copies decide the rest: give back the last triangles until it fits
            var chunk = Build(members);
            while (chunk == null)
            {
                if (members.Count == 1) throw new ArgumentException("A triangle needs more than a chunk can hold.");
                members.RemoveAt(members.Count - 1);
                chunk = Build(members);
            }

            chunks.Add(chunk);
            previous = new HashSet<int>();
            foreach (var t in members)
            {
                done[t] = true;
                left--;
                foreach (var v in tv[t])
                {
                    remainingAt[v]--;
                    previous.Add(v);
                }
            }
        }

        return chunks;
    }

    // ───────────────────────────── encoding ─────────────────────────────

    private static void EncodeChunk(List<byte> o, Chunk chunk, List<(int Vertex, short U, short V)> corners,
        List<Quantized> vertices, Program program)
    {
        Plan(chunk, corners, vertices, program);
        var v = chunk.VertexCount;
        int Address(int slot) => program.Registers * slot + program.Residue;
        int Flagged(int slot) => Address(slot) | (chunk.Slots[slot].Adc ? 0x8000 : 0);
        var self = Address(0);

        // which entry carries which copy
        var riding = new (int Source, int Destination)?[v];
        var pending = chunk.Copies.OrderBy(c => c.SourceVertexIndex).ToList();
        var queue = new Queue<(int, int)>();
        var next = 0;
        for (var i = 1; i < v; i++)
        {
            while (next < pending.Count && pending[next].SourceVertexIndex < i) queue.Enqueue(pending[next++]);
            if (queue.Count > 0) riding[i] = queue.Dequeue();
        }

        var listed = queue.Concat(pending.Skip(next)).ToList();

        void Code(int imm, int num, int cmd)
        {
            o.Add((byte)imm);
            o.Add((byte)(imm >> 8));
            o.Add((byte)num);
            o.Add((byte)cmd);
        }

        void Pad4()
        {
            while (o.Count % 4 != 0) o.Add(0);
        }

        void Short(int value)
        {
            o.Add((byte)value);
            o.Add((byte)(value >> 8));
        }

        Code(v, 0, 0x04); // ITOP

        Code(0x8000, v, 0x69); // positions
        foreach (var q in chunk.Order.Select(x => vertices[x]))
        {
            Short(q.X);
            Short(q.Y);
            Short(q.Z);
        }

        Pad4();
        Code(0x8000 | v, v, 0x6A); // normals
        foreach (var q in chunk.Order.Select(x => vertices[x]))
        {
            o.Add((byte)q.NX);
            o.Add((byte)q.NY);
            o.Add((byte)q.NZ);
        }

        Pad4();
        Code(0xC000 | 2 * v, v + 2, 0x69); // slot table
        for (var h = 0; h < 2; h++)
        {
            Short(Address(1));
            Short(0);
            Short(Address(1));
        }

        for (var i = 0; i < v; i++)
        {
            Short(Flagged(chunk.DirectSlot[i]));
            if (riding[i] is var (source, destination))
            {
                Short(Address(chunk.DirectSlot[source]));
                Short(Flagged(destination));
            }
            else
            {
                // no copy: a slot onto itself, never the entry's own slot. Program 68 stores the copy after the
                // vertex in the same pass, so a copy onto the vertex's own slot puts back what was there before
                // (stale data from an earlier chunk). The game's files use slot 1 for slot 0's vertex.
                var pad = Address(chunk.DirectSlot[i] == 0 ? 1 : 0);
                Short(pad);
                Short(pad);
            }
        }

        Pad4();
        var weights = new List<byte>();
        for (var i = 0; i < v;)
        {
            var q = vertices[chunk.Order[i]];
            if (q.SingleBone)
            {
                var run = 1;
                while (i + run < v && run < 255 && vertices[chunk.Order[i + run]].SingleBone &&
                       vertices[chunk.Order[i + run]].Weights[0].Bone == q.Weights[0].Bone) run++;
                weights.AddRange(new[] { (byte)(q.Weights[0].Bone * 4), (byte)255, (byte)0xFF, (byte)run });
                i += run;
                continue;
            }

            var w = q.Weights;
            weights.AddRange(new[] { (byte)(w[0].Bone * 4), (byte)w[0].Weight, (byte)(w[1].Bone * 4), (byte)w[1].Weight });
            if (w.Length >= 3)
            {
                weights.AddRange(w.Length == 4
                    ? new[] { (byte)(w[2].Bone * 4), (byte)w[2].Weight, (byte)(w[3].Bone * 4), (byte)w[3].Weight }
                    : new[] { (byte)(w[2].Bone * 4), (byte)w[2].Weight, (byte)0xFF, (byte)0xFF });
            }

            i++;
        }

        // The game's program (VU1 801-938 for 66) reads weight entries one ahead and runs two passes past the last
        // vertex, the first of which always starts the next weight entry; after its loop it takes the copy count from
        // the last entry read. So the list must end in a run longer than the vertices left (count 255, as all 6,243
        // shipped chunks do): the last run's count becomes 255, or a spare run follows. Without it the copy-list header
        // is read as weights and the copy count and GIF tag come from the wrong place (garbage over VU memory).
        if (vertices[chunk.Order[^1]].SingleBone) weights[^1] = 255;
        else weights.AddRange(new[] { (byte)(vertices[chunk.Order[^1]].Weights[0].Bone * 4), (byte)255, (byte)0xFF, (byte)255 });

        Code(0xC000 | (3 * v + 2), weights.Count / 4, 0x6E);
        o.AddRange(weights);

        var copyBase = 3 * v + 2 + weights.Count / 4;
        var pairs = (listed.Count + 1) / 2;
        Code(0xC000 | copyBase, 1 + pairs, 0x6D); // copies after the entries
        Short(pairs);
        Short(0);
        Short(0);
        Short(0);
        for (var k = 0; k < pairs * 2; k++)
        {
            if (k < listed.Count)
            {
                Short(Address(chunk.DirectSlot[listed[k].Item1]));
                Short(Flagged(listed[k].Item2));
            }
            else
            {
                Short(self);
                Short(self);
            }
        }

        Code(0xC000 | (copyBase + 1 + pairs), program.Tags.Length, 0x6C); // GIF tag(s)
        foreach (var (lo, hi) in program.Tags)
        {
            o.AddRange(BitConverter.GetBytes(lo | (uint)chunk.Slots.Count));
            o.AddRange(BitConverter.GetBytes(hi));
        }

        Code(program.Number, 0, 0x14); // MSCAL
        Code(0x100 | program.CycleLength, 0, 0x01); // STCYCL
        Code(0xC000 | UvAddress, chunk.Slots.Count, 0x65); // UVs, one per output slot
        foreach (var (corner, _) in chunk.Slots)
        {
            Short((ushort)corners[corner].U);
            Short((ushort)corners[corner].V);
        }

        Code(0x101, 0, 0x01); // STCYCL 1, 1
        while (o.Count % 16 != 0) Code(0, 0, 0x00); // NOP
    }

    // ───────────────────────────── header ─────────────────────────────

    /// <summary>
    /// Bounding box (+0x30): floor/ceil of the vertices with the margin the replaced piece had kept (as
    /// <see cref="ArmorModel.EditPositions"/> does). The eight points (+0x40): each the new vertex nearest the
    /// replaced piece's point, in whole units (the point stays as it was when a vertex is within 1.5 units).
    /// </summary>
    private static void WriteBounds(byte[] vif, List<Quantized> vertices, ArmorModel template)
    {
        var points = vertices.Select(q => (X: q.X / 16.0, Y: q.Y / 16.0, Z: q.Z / 16.0)).Distinct().ToList();
        var old = template.GetPositions();
        static sbyte S(double x) => (sbyte)Math.Clamp(x, -128, 127);
        for (var axis = 0; axis < 3; axis++)
        {
            var a = axis;
            double Of((double X, double Y, double Z) p) => a == 0 ? p.X : a == 1 ? p.Y : p.Z;
            var oldMin = Enumerable.Range(0, old.Length / 3).Min(i => old[3 * i + a]);
            var oldMax = Enumerable.Range(0, old.Length / 3).Max(i => old[3 * i + a]);
            var marginLo = Math.Max(0, Math.Floor(oldMin) - (sbyte)template.Data[0x30 + a]);
            var marginHi = Math.Max(0, (sbyte)template.Data[0x33 + a] - Math.Ceiling(oldMax));
            vif[0x30 + a] = (byte)S(Math.Floor(points.Min(Of)) - marginLo);
            vif[0x33 + a] = (byte)S(Math.Ceiling(points.Max(Of)) + marginHi);
        }

        for (var k = 0; k < 8; k++)
        {
            var o = 0x40 + 3 * k;
            var was = (X: (double)(sbyte)template.Data[o], Y: (double)(sbyte)template.Data[o + 1], Z: (double)(sbyte)template.Data[o + 2]);
            var near = points.MinBy(p => (p.X - was.X) * (p.X - was.X) + (p.Y - was.Y) * (p.Y - was.Y) + (p.Z - was.Z) * (p.Z - was.Z));
            var d2 = (near.X - was.X) * (near.X - was.X) + (near.Y - was.Y) * (near.Y - was.Y) + (near.Z - was.Z) * (near.Z - was.Z);
            if (d2 <= 1.5 * 1.5) near = was;
            vif[o] = (byte)S(Math.Round(near.X));
            vif[o + 1] = (byte)S(Math.Round(near.Y));
            vif[o + 2] = (byte)S(Math.Round(near.Z));
        }
    }
}
