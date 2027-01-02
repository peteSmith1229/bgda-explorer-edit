// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/World/BgdaPieceWriter.cs
//
// A level piece's mesh written from bare triangles, for a piece of one's own shape (BgdaPieceGltf).
//
// A piece is a head of 0x40 bytes and then chunks, each one long strip of at most 41 vertices and 83 strip places drawn by the VU program at 70:
//   positions (V3-16, quarter units), normals (V3-8), a table that says at which strip place each vertex goes, copies of vertices to further
//   places (one can ride on each table word, the rest are listed after it), the GIF tag, the call, and the strip's texture coordinates (V2-16, 1/16 texel).
//
// It is piecewriter.py, which made the ships, boats and landings of the shipping docks (played in the game, December 2026), and writes the same bytes
// (that one took equal strips in an order that went by the Python it ran on; this one always takes the first).
// ═══════════════════════════════════════════════════════════════════════════════
using System.IO;

namespace JetBlackEngineLib.Data.World;

public static class BgdaPieceWriter
{
    private const int Registers = 3, MaxVertices = 41, MaxPlaces = 83, Buffer = 0x80;
    /// <summary>
    /// <paramref name="head"/> (a one-layer piece's first 0x40 bytes) for a piece with these flags. The head tells the graphics chip
    /// what a picture's alpha does. In the game's levels a see-through piece (0x200) mixes with what lies behind it, one with parts cut
    /// out (0x400) leaves them out, and any other is darkened: with that, a see-through piece is black where nothing should be.
    /// A head of another kind (a glossy piece draws twice) stays as it is.
    /// </summary>
    public static byte[] HeadFor(ReadOnlySpan<byte> head, uint flags)
    {
        var result = head[..0x40].ToArray();
        if (result[0x28] != 0x42 || result[0x38] != 0x47 || (flags & 0x10) != 0) return result;       // ALPHA_1, TEST_1
        // 0x400 pieces come both ways in the game; a head that cuts out stays one.
        var cutsOut = (flags & 0x400) != 0 && BitConverter.ToUInt32(result, 0x30) == 0x582F5;
        BitConverter.GetBytes((flags & 0x200) != 0 || cutsOut ? 1UL : 2UL).CopyTo(result, 0x20);
        BitConverter.GetBytes(cutsOut ? 0x582F5UL : 0x587F4UL).CopyTo(result, 0x30);
        return result;
    }

    private static readonly byte[] Gif = BitConverter.GetBytes(0x30AE400000008000UL).Concat(BitConverter.GetBytes(0x413UL)).ToArray();

    /// <summary>A corner: its vertex, and its texture coordinates in sixteenths of a texel.</summary>
    public readonly record struct Corner(int Vertex, short U, short V);

    /// <summary>
    /// The mesh of <paramref name="triangles"/> (three corners each, the way round that faces out as the game's own are: anticlockwise). Positions are
    /// in quarter units, normals in 1/127. <paramref name="head"/> is the first 0x40 bytes of a piece of the game's. Triangles with two corners
    /// at one vertex draw nothing and are left out.
    /// </summary>
    public static byte[] Write(IReadOnlyList<short[]> positions, IReadOnlyList<sbyte[]> normals, IReadOnlyList<Corner[]> triangles, ReadOnlySpan<byte> head)
    {
        if (head.Length < 0x40) throw new ArgumentException("A piece's head is 0x40 bytes.", nameof(head));
        var ids = new Dictionary<Corner, int>();
        var corners = new List<Corner>();
        var kept = new List<int[]>();
        foreach (var triangle in triangles)
        {
            var t = new int[3];
            for (var k = 0; k < 3; k++)
            {
                if (!ids.TryGetValue(triangle[k], out t[k]))
                {
                    ids[triangle[k]] = t[k] = corners.Count;
                    corners.Add(triangle[k]);
                }
            }

            if (triangle[0].Vertex != triangle[1].Vertex && triangle[1].Vertex != triangle[2].Vertex && triangle[0].Vertex != triangle[2].Vertex) kept.Add(t);
        }

        if (kept.Count == 0) throw new InvalidDataException("There is no triangle to draw.");
        var byVertex = new Dictionary<int, SortedSet<int>>();
        for (var i = 0; i < kept.Count; i++)
        {
            foreach (var c in kept[i])
            {
                if (!byVertex.TryGetValue(corners[c].Vertex, out var list)) byVertex[corners[c].Vertex] = list = new SortedSet<int>();
                list.Add(i);
            }
        }

        var output = new List<byte>(head[..0x40].ToArray());
        var left = new SortedSet<int>(Enumerable.Range(0, kept.Count));
        while (left.Count > 0)
        {
            // a chunk grows from the first triangle left by whatever brings the fewest new vertices, for as long as it fits
            var current = new List<int> { left.Min };
            var inChunk = new HashSet<int>(current);
            var have = kept[current[0]].Select(c => corners[c].Vertex).ToHashSet();
            var best = Plan(current, kept, corners);
            while (true)
            {
                (int New, int Index)? next = null;
                foreach (var v in have)
                {
                    foreach (var i in byVertex[v])
                    {
                        if (inChunk.Contains(i) || !left.Contains(i)) continue;
                        var candidate = (kept[i].Select(c => corners[c].Vertex).Distinct().Count(x => !have.Contains(x)), i);
                        if (next == null || candidate.CompareTo(next.Value) < 0) next = candidate;
                    }
                }

                if (next == null)
                {
                    var other = left.FirstOrDefault(i => !inChunk.Contains(i), -1);
                    if (other < 0) break;
                    next = (3, other);
                }

                current.Add(next.Value.Index);
                var plan = Plan(current, kept, corners);
                if (!plan.Fits) break;
                inChunk.Add(next.Value.Index);
                foreach (var c in kept[next.Value.Index]) have.Add(corners[c].Vertex);
                best = plan;
            }

            Encode(output, best, corners, positions, normals);
            left.ExceptWith(inChunk);
        }

        return output.ToArray();
    }

    private sealed record ChunkPlan(bool Fits, List<(int Corner, bool Hidden)> Places, List<int> Vertices, Dictionary<int, int> Direct,
        Dictionary<int, (int From, int To)> Riding, List<(int From, int To)> Listed);

    /// <summary>Long strips, the longest of the first 24 triangles left at each step.</summary>
    private static List<List<int>> Strips(List<int> chunk, List<int[]> kept)
    {
        var tris = chunk.Select(i => kept[i]).ToList();
        var edges = new Dictionary<(int, int), List<int>>();
        for (var i = 0; i < tris.Count; i++)
        {
            for (var k = 0; k < 3; k++)
            {
                var edge = (tris[i][k], tris[i][(k + 1) % 3]);
                if (!edges.TryGetValue(edge, out var list)) edges[edge] = list = new List<int>();
                list.Add(i);
            }
        }

        var left = new SortedSet<int>(Enumerable.Range(0, tris.Count));
        (List<int> Strip, HashSet<int> Used) Run(int i, int turn)
        {
            var t = tris[i];
            var strip = new List<int> { t[turn], t[(turn + 1) % 3], t[(turn + 2) % 3] };
            var used = new HashSet<int> { i };
            for (var j = 1;; j++)
            {
                var edge = (j & 1) != 0 ? (strip[^1], strip[^2]) : (strip[^2], strip[^1]);
                var next = edges.TryGetValue(edge, out var list) ? list.FirstOrDefault(k => left.Contains(k) && !used.Contains(k), -1) : -1;
                if (next < 0) return (strip, used);
                var rest = tris[next].Where(v => v != edge.Item1 && v != edge.Item2).ToList();
                if (rest.Count != 1) return (strip, used);
                strip.Add(rest[0]);
                used.Add(next);
            }
        }

        var result = new List<List<int>>();
        while (left.Count > 0)
        {
            (List<int> Strip, HashSet<int> Used)? best = null;
            foreach (var i in left.Take(24))
            {
                for (var turn = 0; turn < 3; turn++)
                {
                    var run = Run(i, turn);
                    if (best == null || run.Used.Count > best.Value.Used.Count) best = run;
                }
            }

            result.Add(best!.Value.Strip);
            left.ExceptWith(best.Value.Used);
        }

        return result;
    }

    private static ChunkPlan Plan(List<int> chunk, List<int[]> kept, List<Corner> corners)
    {
        // the strips one after another; a strip must start at an even place, so one of odd length is followed by a repeat
        var places = new List<(int Corner, bool Hidden)>();
        foreach (var strip in Strips(chunk, kept).OrderBy(s => s.Count % 2))
        {
            if (places.Count % 2 != 0) places.Add((strip[0], true));
            for (var i = 0; i < strip.Count; i++) places.Add((strip[i], i < 2));
        }

        var uses = new Dictionary<int, int>();
        foreach (var (c, _) in places) uses[corners[c].Vertex] = uses.GetValueOrDefault(corners[c].Vertex) + 1;
        var vertices = uses.Keys.OrderByDescending(v => uses[v]).ThenBy(v => v).ToList();
        var number = vertices.Select((v, i) => (v, i)).ToDictionary(p => p.v, p => p.i);
        var direct = new Dictionary<int, int>();
        var copies = new List<(int From, int To)>();
        for (var s = 0; s < places.Count; s++)
        {
            var v = corners[places[s].Corner].Vertex;
            if (!direct.TryAdd(v, s)) copies.Add((number[v], s));
        }

        // a copy can ride on the table word of any vertex after the one it copies
        copies.Sort();
        var waiting = new Queue<(int From, int To)>();
        var riding = new Dictionary<int, (int From, int To)>();
        var n = 0;
        for (var i = 1; i < vertices.Count; i++)
        {
            while (n < copies.Count && copies[n].From < i) waiting.Enqueue(copies[n++]);
            if (waiting.Count > 0) riding[i] = waiting.Dequeue();
        }

        var listed = waiting.Concat(copies.Skip(n)).ToList();
        var fits = vertices.Count <= MaxVertices && places.Count <= MaxPlaces && (3 * vertices.Count) + 2 + 1 + ((listed.Count + 1) / 2) + 1 <= Buffer;
        return new ChunkPlan(fits, places, vertices, direct, riding, listed);
    }

    private static void Encode(List<byte> output, ChunkPlan plan, List<Corner> corners, IReadOnlyList<short[]> positions, IReadOnlyList<sbyte[]> normals)
    {
        var count = plan.Vertices.Count;
        void U16(int value) => output.AddRange(BitConverter.GetBytes((ushort)value));
        void Command(int immediate, int number, int command)
        {
            U16(immediate);
            output.Add((byte)number);
            output.Add((byte)command);
        }

        void Pad(int to)
        {
            while (output.Count % to != 0) output.Add(0);
        }

        int At(int place) => Registers * place;
        int Flagged(int place) => At(place) | (plan.Places[place].Hidden ? 0x8000 : 0);

        Command(count, 0, 4);
        Command(1, 0, 5);
        Command(0x8000, count, 0x69);
        foreach (var v in plan.Vertices) foreach (var x in positions[v]) U16((ushort)x);
        Pad(4);
        Command(0, 0, 5);
        Command(0x8000 | count, count, 0x6A);
        foreach (var v in plan.Vertices) foreach (var x in normals[v]) output.Add((byte)x);
        Pad(4);

        Command(0xC000 | (2 * count), count + 2, 0x69);
        for (var i = 0; i < 2; i++)
        {
            U16(At(1));
            U16(0);
            U16(At(1));
        }

        for (var i = 0; i < count; i++)
        {
            var place = plan.Direct[plan.Vertices[i]];
            U16(Flagged(place));
            if (plan.Riding.TryGetValue(i, out var copy))
            {
                U16(At(plan.Direct[plan.Vertices[copy.From]]));
                U16(Flagged(copy.To));
            }
            else
            {
                var idle = At(place == 0 ? 1 : 0);
                U16(idle);
                U16(idle);
            }
        }

        Pad(4);
        var at = (3 * count) + 2;
        var lines = 1 + ((plan.Listed.Count + 1) / 2);
        Command(0xC000 | at, lines, 0x6D);
        U16((plan.Listed.Count + 1) / 2);
        for (var k = 0; k < 3; k++) U16(0);
        for (var i = 0; i < plan.Listed.Count; i += 2)
        {
            for (var k = 0; k < 2; k++)
            {
                var (from, to) = plan.Listed[Math.Min(i + k, plan.Listed.Count - 1)];
                U16(At(plan.Direct[plan.Vertices[from]]));
                U16(Flagged(to));
            }
        }

        at += lines;
        Command(0xC000 | at, 1, 0x6C);
        U16(0x8000 | plan.Places.Count);
        output.AddRange(Gif.Skip(2));
        Command(70, 0, 0x14);
        Command(0x0103, 0, 1);
        Command(0xC081, plan.Places.Count, 0x65);
        foreach (var (c, _) in plan.Places)
        {
            U16((ushort)corners[c].U);
            U16((ushort)corners[c].V);
        }

        Command(0x0101, 0, 1);
        Pad(16);
    }
}
