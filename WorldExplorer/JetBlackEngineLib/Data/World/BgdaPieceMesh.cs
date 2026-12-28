using System.IO;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The triangles of a level piece's mesh, and the way to switch single triangles off without changing anything
/// else in the mesh.
/// </summary>
/// <remarks>
/// <para>
/// A piece's mesh is a 0x40-byte head and then chunks. A chunk starts on a 16-byte line at an <c>ITOP</c> and ends
/// after the <c>STCYCL</c> that follows its UVs; the <c>NOP</c>s after it belong to it. Each chunk is one long strip:
/// a table says which vertex goes at each place of the strip, and bit 15 of a table word says "no triangle ends
/// here" (the GS's ADC bit, which every stock strip uses where it restarts).
/// </para>
/// <para>
/// Setting that bit hides one triangle: same bytes otherwise, same sizes, so nothing else in the level moves. The
/// Tavern's upper floor has its stairwell cut this way. That the game honours the bit on a triangle a stock mesh
/// draws is what the first test of that level in the game shows.
/// </para>
/// </remarks>
public static class BgdaPieceMesh
{
    /// <summary>One triangle a mesh draws.</summary>
    public readonly struct Triangle
    {
        /// <summary>Its corners as the mesh has them: quarter units, before the piece's place and turn.</summary>
        public readonly short[] A, B, C;

        /// <summary>The corners' texture coordinates in sixteenths of a texel.</summary>
        public readonly (short U, short V) UvA, UvB, UvC;

        /// <summary>The corners' normals in 1/127, or null when the mesh has none for them.</summary>
        public readonly sbyte[]? NormalA, NormalB, NormalC;

        /// <summary>The byte of the mesh whose top bit hides this triangle, or -1 when it has no word of its own.</summary>
        public readonly int HideAt;

        public Triangle(short[] a, short[] b, short[] c, (short, short) uvA, (short, short) uvB, (short, short) uvC, int hideAt,
            sbyte[]? normalA = null, sbyte[]? normalB = null, sbyte[]? normalC = null)
        {
            NormalA = normalA;
            NormalB = normalB;
            NormalC = normalC;
            A = a;
            B = b;
            C = c;
            UvA = uvA;
            UvB = uvB;
            UvC = uvC;
            HideAt = hideAt;
        }
    }

    private sealed class Chunk
    {
        public int At;
        public readonly List<short[]> Vertices = new();
        public readonly List<sbyte[]> Normals = new();
        public readonly List<(int At, ushort A, ushort B, ushort C)> Places = new();
        public List<(int At, ushort Value)>? Extra;
        public readonly List<(short U, short V)> Uvs = new();
        public int Loop = -1;
        public int Registers;
    }

    /// <summary>Where the chunks start: the head is 0x40 bytes in every level piece, but its own byte says so.</summary>
    private static int ChunksStart(byte[] mesh)
    {
        if (mesh.Length < 0x40) throw new InvalidDataException("A piece's mesh is at least 64 bytes.");
        return (mesh[0x10] + 2) * 16;
    }

    private static List<Chunk> ReadChunks(byte[] mesh)
    {
        var chunks = new List<Chunk>();
        if (mesh.Length == 0) return chunks;      // a piece that stands for a model of another archive draws nothing itself
        Chunk? current = null;
        var afterDraw = false;
        var o = ChunksStart(mesh);
        while (o + 4 <= mesh.Length)
        {
            var immediate = BitConverter.ToUInt16(mesh, o);
            int count = mesh[o + 2], command = mesh[o + 3] & 0x7F;
            if (command == 4)
            {
                current = new Chunk { At = o };  // ITOP: a chunk starts
                chunks.Add(current);
                afterDraw = false;
                o += 4;
            }
            else if (command is 0 or 1 or 5 or 0x11) o += 4;
            else if (command == 0x14)
            {
                afterDraw = true;                // MSCAL: what follows are the chunk's UVs
                o += 4;
            }
            else if (command == 0x20) o += 8;
            else if (command == 0x50) o += 4 + (immediate * 16);
            else if ((command & 0x60) == 0x60)
            {
                int vn = (command >> 2) & 3, vl = command & 3;
                var unsigned = (immediate & 0x4000) != 0;
                o += 4;
                switch (vn, vl)
                {
                    case (1, 1):
                        Inside(mesh, o, count * 4);
                        if (afterDraw && current != null)
                        {
                            for (var i = 0; i < count; i++)
                            {
                                current.Uvs.Add((BitConverter.ToInt16(mesh, o + (i * 4)), BitConverter.ToInt16(mesh, o + (i * 4) + 2)));
                            }
                        }

                        o += count * 4;
                        break;
                    case (2, 1):
                        Inside(mesh, o, count * 6);
                        if (current != null)
                        {
                            for (var i = 0; i < count; i++)
                            {
                                var at = o + (i * 6);
                                if (!unsigned)
                                {
                                    current.Vertices.Add(new[]
                                    {
                                        BitConverter.ToInt16(mesh, at), BitConverter.ToInt16(mesh, at + 2), BitConverter.ToInt16(mesh, at + 4),
                                    });
                                }
                                else
                                {
                                    current.Places.Add((at, BitConverter.ToUInt16(mesh, at), BitConverter.ToUInt16(mesh, at + 2),
                                        BitConverter.ToUInt16(mesh, at + 4)));
                                }
                            }
                        }

                        o += ((count * 6) + 3) & ~3;
                        break;
                    case (2, 2):
                        Inside(mesh, o, count * 3);
                        if (!unsigned && !afterDraw && current != null)
                        {
                            for (var i = 0; i < count; i++) current.Normals.Add(new[] { (sbyte)mesh[o + (i * 3)], (sbyte)mesh[o + (i * 3) + 1], (sbyte)mesh[o + (i * 3) + 2] });
                        }

                        o += ((count * 3) + 3) & ~3;
                        break;
                    case (3, 0):
                        Inside(mesh, o, count * 16);
                        if (current != null && current.Loop < 0 && count >= 1)
                        {
                            var low = BitConverter.ToUInt64(mesh, o);
                            current.Loop = (int)(low & 0x7FFF);
                            var registers = (int)((low >> 60) & 15);
                            current.Registers = registers == 0 ? 16 : registers;
                        }

                        o += count * 16;
                        break;
                    case (3, 1):
                        Inside(mesh, o, count * 8);
                        if (current != null && current.Extra == null)
                        {
                            current.Extra = new List<(int, ushort)>(count * 4);
                            for (var i = 0; i < count * 4; i++) current.Extra.Add((o + (i * 2), BitConverter.ToUInt16(mesh, o + (i * 2))));
                        }

                        o += count * 8;
                        break;
                    case (3, 2):
                        o += count * 4;
                        break;
                    default:
                        throw new InvalidDataException($"The mesh has an unpack this reader doesn't know (vn {vn}, vl {vl}) at 0x{o - 4:X}.");
                }
            }
            else
            {
                throw new InvalidDataException($"The mesh has a command this reader doesn't know (0x{command:X2}) at 0x{o:X}.");
            }
        }

        return chunks;
    }

    private static void Inside(byte[] data, int at, int length)
    {
        if (at < 0 || at + length > data.Length) throw new InvalidDataException("The mesh runs past its end.");
    }

    /// <summary>
    /// Every triangle the mesh draws, chunk after chunk, in strip order. Triangles already switched off aren't listed.
    /// </summary>
    public static List<Triangle> Triangles(byte[] mesh) => Triangles(mesh, null);

    /// <summary>
    /// A mesh's chunks: where each starts and ends, and how many of the triangles <see cref="Triangles(byte[])"/> lists
    /// are its own. A chunk depends on nothing before it, so a mesh with some of them left out is still a mesh.
    /// </summary>
    public static List<(int Start, int End, int Triangles)> Chunks(byte[] mesh)
    {
        var first = new List<(int At, int Triangle)>();
        var all = Triangles(mesh, first).Count;
        return first.Select((c, i) => (c.At, i + 1 < first.Count ? first[i + 1].At : mesh.Length,
            (i + 1 < first.Count ? first[i + 1].Triangle : all) - c.Triangle)).ToList();
    }

    /// <summary>The mesh with only the chunks <paramref name="wanted"/> picks (their numbers in <see cref="Chunks"/>).</summary>
    public static byte[] Keep(byte[] mesh, Func<int, bool> wanted)
    {
        var chunks = Chunks(mesh);
        if (chunks.Any(c => c.Start % 16 != 0)) throw new InvalidDataException("A chunk of this mesh doesn't start on a 16-byte line.");
        var kept = new List<byte>(mesh.Length);
        kept.AddRange(mesh.AsSpan(0, ChunksStart(mesh)).ToArray());
        for (var i = 0; i < chunks.Count; i++)
        {
            if (wanted(i)) kept.AddRange(mesh.AsSpan(chunks[i].Start, chunks[i].End - chunks[i].Start).ToArray());
        }

        while (kept.Count % 16 != 0) kept.Add(0);
        return kept.ToArray();
    }

    // first: is given each chunk's start and the number of triangles before it
    private static List<Triangle> Triangles(byte[] mesh, List<(int At, int Triangle)>? first)
    {
        var result = new List<Triangle>();
        foreach (var chunk in ReadChunks(mesh))
        {
            first?.Add((chunk.At, result.Count));
            if (chunk.Loop < 0) continue;
            int loop = chunk.Loop, registers = chunk.Registers, vertices = chunk.Vertices.Count;
            var strip = new int[loop];
            var source = new int[loop];
            Array.Fill(source, -1);
            for (var i = 2; i < chunk.Places.Count; i++)
            {
                var v = i - 2;
                var (at, a, b, c) = chunk.Places[i];
                int i2 = (b & 0x1FF) / registers, i3 = (c & 0x1FF) / registers;
                if (i3 < loop && i2 < loop)
                {
                    strip[i3] = strip[i2] & 0x1FF;
                    source[i3] = at + 4;
                    if ((c & 0x8000) != 0) strip[i3] |= 0x8000;
                }

                var i1 = (a & 0x1FF) / registers;
                if (v < vertices && i1 < loop)
                {
                    strip[i1] = (a & 0x8000) != 0 ? v | 0x8000 : v;
                    source[i1] = at;
                }
            }

            if (chunk.Extra is { Count: > 0 } extra)
            {
                int n = extra[0].Value;
                for (var k = 0; k < n; k++)
                {
                    var x = (k * 4) + 4;
                    foreach (var q in new[] { x, x + 2 })
                    {
                        if (q + 1 >= extra.Count) break;
                        int from = (extra[q].Value & 0x1FF) / registers, to = (extra[q + 1].Value & 0x1FF) / registers;
                        if (from >= loop || to >= loop) continue;
                        strip[to] = (extra[q + 1].Value & 0x8000) | (strip[from] & 0x1FF);
                        source[to] = extra[q + 1].At;
                    }
                }
            }

            var odd = false;
            for (var i = 2; i < loop; i++, odd = !odd)
            {
                int a = strip[i - 2] & 0xFF, b = strip[i - 1] & 0xFF, c = strip[i] & 0xFF;
                int ua = i - 2, ub = i - 1;
                if (odd)
                {
                    (a, b) = (b, a);
                    (ua, ub) = (ub, ua);
                }

                if ((strip[i] & 0x8000) != 0 || Math.Max(a, Math.Max(b, c)) >= vertices || i >= chunk.Uvs.Count) continue;
                sbyte[]? Normal(int v) => v < chunk.Normals.Count ? chunk.Normals[v] : null;
                result.Add(new Triangle(chunk.Vertices[a], chunk.Vertices[b], chunk.Vertices[c], chunk.Uvs[ua], chunk.Uvs[ub],
                    chunk.Uvs[i], source[i] < 0 ? -1 : source[i] + 1, Normal(a), Normal(b), Normal(c)));
            }
        }

        return result;
    }

    /// <summary>
    /// A copy of the mesh that doesn't draw the triangles <paramref name="hidden"/> picks (one flag for each triangle
    /// <see cref="Triangles"/> lists, in its order). Only the strip words' top bits differ.
    /// </summary>
    public static byte[] Hide(byte[] mesh, IReadOnlyList<bool> hidden)
    {
        var triangles = Triangles(mesh);
        if (hidden.Count != triangles.Count)
        {
            throw new ArgumentException($"The mesh draws {triangles.Count} triangles; {hidden.Count} flags were given.", nameof(hidden));
        }

        var result = (byte[])mesh.Clone();
        for (var i = 0; i < triangles.Count; i++)
        {
            if (!hidden[i]) continue;
            if (triangles[i].HideAt < 0) throw new InvalidDataException("A triangle of this mesh has no strip word of its own, so it can't be hidden.");
            result[triangles[i].HideAt] |= 0x80;
        }

        return result;
    }

    // ── a piece's place and turn ──

    /// <summary>
    /// The 2 × 2 turn of an element: x' = A x + B y, y' = C x + D y. One of eight coded turns (flag bit 0, a code in
    /// bits 16-18), or a free turn (cos in the flags' high half, sin beside it; flag 0x40 flips it).
    /// </summary>
    public static (double A, double B, double C, double D) Turn(uint flags, short sin)
    {
        if ((flags & 1) != 0)
        {
            var r = (int)((flags >> 16) & 7);
            double a = 1, b = 0, c = 0, d = 1;
            if ((r & 4) != 0) (a, b, c, d) = (0, 1, 1, 0);
            if ((r & 2) != 0) (a, b) = (-a, -b);
            if ((r & 1) != 0) (c, d) = (-c, -d);
            if (r is 1 or 2) (a, b, c, d) = (-a, -b, -c, -d);
            return (a, b, c, d);
        }

        var cosine = (short)(flags >> 16) / 32767.0;
        var sine = sin / 32767.0;
        return (flags & 0x40) != 0 ? (cosine, -sine, -sine, -cosine) : (cosine, -sine, sine, cosine);
    }

    /// <summary>The world position of a mesh corner of an element: M (v + position) / 4.</summary>
    public static (double X, double Y, double Z) Place(BgdaWorldParts.Element element, short[] corner)
    {
        var (a, b, c, d) = Turn(element.Flags, element.Sin);
        double x = (corner[0] + element.Position[0]) / 4.0, y = (corner[1] + element.Position[1]) / 4.0;
        return ((a * x) + (b * y), (c * x) + (d * y), (corner[2] + element.Position[2]) / 4.0);
    }

    /// <summary>A triangle's three corners in the world, for an element with this mesh.</summary>
    public static (double X, double Y, double Z)[] Place(BgdaWorldParts.Element element, Triangle triangle) =>
        new[] { Place(element, triangle.A), Place(element, triangle.B), Place(element, triangle.C) };

    /// <summary>The bounds of what the element draws (min x, y, z, max x, y, z), or null when it draws nothing.</summary>
    public static float[]? Bounds(BgdaWorldParts.Element element)
    {
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        var any = false;
        foreach (var triangle in Triangles(element.Mesh))
        {
            foreach (var (x, y, z) in Place(element, triangle))
            {
                any = true;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                minZ = Math.Min(minZ, z);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
                maxZ = Math.Max(maxZ, z);
            }
        }

        return any ? new[] { (float)minX, (float)minY, (float)minZ, (float)maxX, (float)maxY, (float)maxZ } : null;
    }
}
