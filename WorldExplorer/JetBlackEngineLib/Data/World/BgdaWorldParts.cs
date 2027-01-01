using System.Buffers.Binary;
using System.IO;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// A Dark Alliance <c>.world</c> taken apart into its parts, and written again from them: the pieces it draws
/// (each with its mesh), the collision records and their height patches, the monsters' path grid, the light
/// bitmap, the automap and the table of texture chunks.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="WorldElementPatcher"/> and <see cref="BgdaWorldLayout"/> change a level in place and never move what
/// they don't change. This class is for building: a level that takes pieces from other levels, or starts from
/// nothing, is put together as parts and written whole. The layout written is the one of the first two areas made
/// this way (the dwarf house and the Tavern's upper floor), which the game loads.
/// </para>
/// <para>
/// A level's doors (header +0x50: the pieces a <c>DoorSwing</c> object turns, each with its hinge and its collision
/// record) are carried as <see cref="Doors"/>, by reference to their piece and record, so they stay right when
/// pieces or records are added or taken away.
/// </para>
/// <para>
/// Water (flag 0x80: a flat square the game ripples and draws itself) has no mesh, but a record of its own that
/// names the four squares beside it. It is carried as <see cref="Water"/>, by reference to those squares, for the same
/// reason: written as numbers, they would name the wrong pieces as soon as one was taken out.
/// </para>
/// </remarks>
public sealed class BgdaWorldParts
{
    public const int HeaderSize = 0xB0;

    /// <summary>An element with this flag is a model from another archive, named where its mesh would be.</summary>
    public const uint ModelFlag = 0x800;

    /// <summary>An element with this flag is a square of water: no mesh, but a <see cref="Water"/> record where it would be.</summary>
    public const uint WaterFlag = 0x80;
    public const int ElementSize = 0x38;
    public const int RecordSize = 0x1C;

    /// <summary>One piece the level draws.</summary>
    public sealed class Element
    {
        /// <summary>The mesh: a 0x40-byte head and its chunks, a multiple of 16 bytes.</summary>
        public byte[] Mesh = Array.Empty<byte>();

        /// <summary>Elements with the same key share one copy of the mesh in the file.</summary>
        public long MeshKey;

        /// <summary>
        /// For an element with flag 0x800: the model it stands for, which the game loads from the archive of that
        /// name when the level starts (the burnt forest's trees and tents). Such an element has no mesh or texture
        /// of its own.
        /// </summary>
        public string? Model;

        /// <summary>For an element with flag 0x80: the squares of water beside it and where it moves.</summary>
        public Water? Water;

        /// <summary>Min x, y, z and max x, y, z in world units.</summary>
        public float[] Bounds = new float[6];

        /// <summary>The piece's place in quarter units: a vertex is drawn at M (v + position) / 4.</summary>
        public short[] Position = new short[3];

        public uint Flags;
        public short Sin;

        /// <summary>The texture cell (x + y × 100 is not used here: the stored word) the piece's texture is in.</summary>
        public short TexCell;

        /// <summary>The texture's descriptor offset in its cell's chunk.</summary>
        public int TexNum;

        public Element Clone() => new()
        {
            Mesh = Mesh, MeshKey = MeshKey, Model = Model, Bounds = (float[])Bounds.Clone(), Position = (short[])Position.Clone(),
            Flags = Flags, Sin = Sin, TexCell = TexCell, TexNum = TexNum, Water = Water?.Clone(),
        };
    }

    /// <summary>
    /// A square of water's record: 0x90 bytes at the element's mesh address. +0x00 the numbers of the elements to the
    /// south, north, west and east (i16 each, -1 for none: ripples cross to them), +0x08 a word the game fills in with
    /// the square's state while it is on screen, +0x10 a bit for each of its 32 × 32 points. The square is drawn over
    /// the element's bounds, and its sides are the level's south, north, west and east, whatever the element's turn says
    /// (so in all 8,336 squares of the stock levels).
    /// </summary>
    public sealed class Water
    {
        public const int Size = 0x90;

        /// <summary>How many points a square has along each side.</summary>
        public const int Points = 32;

        public Element? South, North, West, East;

        /// <summary>
        /// Row by row from the south, west first, lowest bit first: 1 where the surface moves, 0 where it is held still
        /// (at a bank). All set for open water.
        /// </summary>
        public byte[] Moves = Enumerable.Repeat((byte)0xFF, Points * Points / 8).ToArray();

        public Water Clone() => new() { South = South, North = North, West = West, East = East, Moves = (byte[])Moves.Clone() };

        /// <summary>The mask of the same water turned a number of quarter turns anticlockwise, seen from above.</summary>
        public static byte[] Turned(byte[] moves, int quarterTurns)
        {
            var result = (byte[])moves.Clone();
            for (var turn = ((quarterTurns % 4) + 4) % 4; turn > 0; turn--)
            {
                var from = result;
                result = new byte[from.Length];
                for (var y = 0; y < Points; y++)
                for (var x = 0; x < Points; x++)
                {
                    // (x, y) goes to (-y, x)
                    if ((from[((y * Points) + x) >> 3] >> (x & 7) & 1) == 0) continue;
                    int tx = Points - 1 - y, ty = x;
                    result[((ty * Points) + tx) >> 3] |= (byte)(1 << (tx & 7));
                }
            }

            return result;
        }
    }

    /// <summary>
    /// Joins <paramref name="squares"/> to the water already beside them (or to each other): squares of one size at one
    /// height that share a whole side. A side that is joined already is left as it is. Returns how many sides were joined.
    /// </summary>
    public int JoinWater(IEnumerable<Element> squares)
    {
        var all = Elements.Where(e => e.Water != null).ToList();
        var joined = 0;
        foreach (var e in squares.Where(e => e.Water != null))
        {
            var side = e.Bounds[3] - e.Bounds[0];
            foreach (var other in all)
            {
                if (ReferenceEquals(other, e) || Math.Abs(other.Bounds[2] - e.Bounds[2]) > 0.3 || Math.Abs(other.Bounds[3] - other.Bounds[0] - side) > 0.6) continue;
                double dx = other.Bounds[0] - e.Bounds[0], dy = other.Bounds[1] - e.Bounds[1];
                bool Beside(double x, double y) => Math.Abs(dx - (x * side)) < 0.6 && Math.Abs(dy - (y * side)) < 0.6;
                Water a = e.Water!, b = other.Water!;
                if (Beside(0, -1) && a.South == null && b.North == null) (a.South, b.North) = (other, e);
                else if (Beside(0, 1) && a.North == null && b.South == null) (a.North, b.South) = (other, e);
                else if (Beside(-1, 0) && a.West == null && b.East == null) (a.West, b.East) = (other, e);
                else if (Beside(1, 0) && a.East == null && b.West == null) (a.East, b.West) = (other, e);
                else continue;
                joined++;
            }
        }

        return joined;
    }

    /// <summary>A grid of heights, 4 units a cell, that collision records lay over the level.</summary>
    public sealed class Patch
    {
        public int X0;
        public int Y0;
        public int Width;
        public int Height;

        /// <summary>Row by row from Y0: the height in the upper 12 bits, flags in the lower 4.</summary>
        public short[] Cells = Array.Empty<short>();

        /// <summary>The height that means "no floor here".</summary>
        public const int NoFloor = -2000;

        /// <summary>The lowest and highest real heights (32000 and -32000 when there are none).</summary>
        public (int Min, int Max) Range()
        {
            int min = 32000, max = -32000;
            var any = false;
            foreach (var cell in Cells)
            {
                var height = cell >> 4;
                if (height == NoFloor) continue;
                if (!any || height < min) min = height;
                if (!any || height > max) max = height;
                any = true;
            }

            return any ? (min, max) : (32000, -32000);
        }

        public Patch Clone() => new() { X0 = X0, Y0 = Y0, Width = Width, Height = Height, Cells = (short[])Cells.Clone() };

        internal void WriteTo(List<byte> output)
        {
            var (min, max) = Range();
            Put32(output, X0);
            Put32(output, Y0);
            Put32(output, Width);
            Put32(output, Height);
            Put16(output, (short)min);
            Put16(output, (short)max);
            foreach (var cell in Cells) Put16(output, cell);
        }
    }

    /// <summary>A collision record: a patch set down somewhere, turned.</summary>
    public sealed class Record
    {
        public short MinX, MinY, MaxX, MaxY;
        public Patch Patch = new();
        public ushort Flags;
        public short X, Y, Z;
        public short Cos = 32767;
        public short Sin;

        private const double Unit = 1.0 / 32767.0;

        /// <summary>A world offset from the record's place, in the patch's own axes.</summary>
        public (double X, double Y) Local(double dx, double dy)
        {
            double c = Cos * Unit, s = Sin * Unit;
            return (Flags & 1) != 0 ? ((dx * c) + (dy * s), (dx * s) - (dy * c)) : ((dx * c) + (dy * s), (-dx * s) + (dy * c));
        }

        /// <summary>The reverse of <see cref="Local"/>.</summary>
        public (double X, double Y) World(double lx, double ly)
        {
            double c = Cos * Unit, s = Sin * Unit;
            return (Flags & 1) != 0 ? ((lx * c) + (ly * s), (lx * s) - (ly * c)) : ((lx * c) - (ly * s), (lx * s) + (ly * c));
        }
    }

    /// <summary>
    /// A piece the level can turn about a hinge (a swinging door): header +0x50 counts them, +0x54 is their array of
    /// 24-byte entries {first element, how many, hinge x, y, z in quarter units, cos, sin, collision record, 0}.
    /// </summary>
    public sealed class Door
    {
        /// <summary>The door's pieces: consecutive elements of the level.</summary>
        public List<Element> Pieces = new();

        public short X, Y, Z;
        public short Cos = 32767;
        public short Sin;

        /// <summary>The collision record that turns with it.</summary>
        public Record? Record;
    }

    public const int DoorSize = 0x18;

    public List<Element> Elements = new();
    public List<Record> Records = new();
    public List<Door> Doors = new();

    /// <summary>The monsters' path grid: 24-unit cells from (PathX0, PathY0), a bit for each open neighbour.</summary>
    public int PathX0, PathY0, PathCols, PathRows;
    public ushort[] Path = Array.Empty<ushort>();

    /// <summary>The light bitmap: 12-unit cells from (LightX0, LightY0), sides multiples of 16, as the file's tiles.</summary>
    public int LightX0, LightY0, LightCols, LightRows;
    public byte[] Light = Array.Empty<byte>();

    /// <summary>The automap's <c>.tex</c>, or null.</summary>
    public byte[]? Automap;

    /// <summary>Texture cell → where its chunk is in the level's <c>.TEX</c>, and how long.</summary>
    public Dictionary<(int X, int Y), (int Offset, int Size)> Tex = new();

    /// <summary>How many 128 KB pieces the game sets aside for texture chunks (header +0x60).</summary>
    public int TexPieces;

    /// <summary>The side of a texture cell in world units (720 in every stock level).</summary>
    public float TexCellSize = 720f;

    private long _nextKey = -1;

    /// <summary>A mesh key no element has yet.</summary>
    public long NewMeshKey() => _nextKey--;

    // ── water ──

    /// <summary>
    /// Turns the numbers of the squares beside each square of water into links. A record that names a piece that isn't
    /// water isn't a record at all: Build Area's first version (22 December 2026) wrote water pieces without theirs, so
    /// their address was the next mesh's. Such water is joined up again by where it lies, and moves everywhere.
    /// </summary>
    private void LinkWater(Dictionary<Element, short[]> beside)
    {
        var lost = new List<Element>();
        foreach (var (element, numbers) in beside)
        {
            if (numbers.Any(n => n < -1 || n >= Elements.Count || (n >= 0 && Elements[n].Water == null)))
            {
                element.Water = new Water();
                lost.Add(element);
                continue;
            }

            Element? At(int k) => numbers[k] < 0 ? null : Elements[numbers[k]];
            (element.Water!.South, element.Water.North, element.Water.West, element.Water.East) = (At(0), At(1), At(2), At(3));
        }

        if (lost.Count > 0) JoinWater(lost);
    }

    // ── reading ──

    /// <summary>The header's 26 words and what follows them, by name.</summary>
    public readonly record struct Header(int Elements, int Tree, int CellX0, int CellY0, int CellCols, int CellRows,
        int CellTable, int Records, int RecordsAt, int ElementsAt, int PathX0, int PathY0, int PathCols, int PathRows,
        int PathAt, int LightX0, int LightY0, int LightCols, int LightRows, int LightAt, int Parts, int PartsAt,
        int TexLow, int TexHigh, int TexPieces, int TexTable, float TexCellSize, int Automap)
    {
        public static Header Read(byte[] world)
        {
            if (world.Length < HeaderSize) throw new InvalidDataException("A .world is at least 176 bytes.");
            int I(int n) => BitConverter.ToInt32(world, n * 4);
            return new Header(I(0), I(1), I(2), I(3), I(4), I(5), I(6), I(7), I(8), I(9), I(10), I(11), I(12), I(13), I(14),
                I(15), I(16), I(17), I(18), I(19), I(20), I(21), I(22), I(23), I(24), I(25),
                BitConverter.ToSingle(world, 0x68), BitConverter.ToInt32(world, 0x6C));
        }
    }

    /// <summary>Takes a level's <c>.world</c> apart. Throws <see cref="InvalidDataException"/> on one that can't be carried.</summary>
    public static BgdaWorldParts Read(byte[] world)
    {
        var h = Header.Read(world);
        var parts = new BgdaWorldParts { TexPieces = h.TexPieces, TexCellSize = h.TexCellSize };
        Inside(world, h.ElementsAt, (long)h.Elements * ElementSize);
        var beside = new Dictionary<Element, short[]>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < h.Elements; i++)
        {
            var o = h.ElementsAt + (i * ElementSize);
            var at = BitConverter.ToInt32(world, o);
            var length = BitConverter.ToInt32(world, o + 8) * 16;
            Inside(world, at, length);
            string? model = null;
            if ((BitConverter.ToUInt32(world, o + 0x30) & ModelFlag) != 0)
            {
                var end = Array.IndexOf(world, (byte)0, at);
                if (end < 0 || end - at > 31) throw new InvalidDataException("A piece of this level names a model with no end to its name.");
                model = System.Text.Encoding.ASCII.GetString(world, at, end - at);
                length = 0;
            }

            var element = new Element
            {
                Mesh = world.AsSpan(at, length).ToArray(),

                // a piece that draws nothing has an address all the same, which may be a real mesh's: its key is apart
                MeshKey = length == 0 ? at + (1L << 40) : at,
                Model = model,
                TexNum = BitConverter.ToInt32(world, o + 0x24),
                TexCell = BitConverter.ToInt16(world, o + 0x28),
                Flags = BitConverter.ToUInt32(world, o + 0x30),
                Sin = BitConverter.ToInt16(world, o + 0x34),
            };
            for (var k = 0; k < 6; k++) element.Bounds[k] = BitConverter.ToSingle(world, o + 0xC + (k * 4));
            for (var k = 0; k < 3; k++) element.Position[k] = BitConverter.ToInt16(world, o + 0x2A + (k * 2));
            if ((element.Flags & WaterFlag) != 0 && model == null && length == 0)
            {
                Inside(world, at, Water.Size);
                element.Water = new Water { Moves = world.AsSpan(at + 0x10, Water.Points * Water.Points / 8).ToArray() };
                beside[element] = Enumerable.Range(0, 4).Select(k => BitConverter.ToInt16(world, at + (k * 2))).ToArray();
            }

            parts.Elements.Add(element);
        }

        parts.LinkWater(beside);

        // elements that share a mesh share the bytes too
        var meshes = new Dictionary<long, byte[]>();
        foreach (var element in parts.Elements)
        {
            if (meshes.TryGetValue(element.MeshKey, out var same) && same.Length == element.Mesh.Length) element.Mesh = same;
            else meshes[element.MeshKey] = element.Mesh;
        }

        var patches = new Dictionary<int, Patch>();
        Inside(world, h.RecordsAt, (long)h.Records * RecordSize);
        for (var i = 0; i < h.Records; i++)
        {
            var o = h.RecordsAt + (i * RecordSize);
            var patchAt = BitConverter.ToInt32(world, o + 0xC);
            if (!patches.TryGetValue(patchAt, out var patch))
            {
                Inside(world, patchAt, 0x14);
                patch = new Patch
                {
                    X0 = BitConverter.ToInt32(world, patchAt), Y0 = BitConverter.ToInt32(world, patchAt + 4),
                    Width = BitConverter.ToInt32(world, patchAt + 8), Height = BitConverter.ToInt32(world, patchAt + 12),
                };
                if (patch.Width < 0 || patch.Height < 0 || (long)patch.Width * patch.Height > 4_000_000)
                {
                    throw new InvalidDataException("A collision patch has an unlikely size.");
                }

                Inside(world, patchAt + 0x14, (long)patch.Width * patch.Height * 2);
                patch.Cells = new short[patch.Width * patch.Height];
                Buffer.BlockCopy(world, patchAt + 0x14, patch.Cells, 0, patch.Cells.Length * 2);
                patches[patchAt] = patch;
            }

            parts.Records.Add(new Record
            {
                MinX = BitConverter.ToInt16(world, o), MinY = BitConverter.ToInt16(world, o + 2),
                MaxX = BitConverter.ToInt16(world, o + 4), MaxY = BitConverter.ToInt16(world, o + 6),
                Patch = patch, Flags = BitConverter.ToUInt16(world, o + 0x10),
                X = BitConverter.ToInt16(world, o + 0x12), Y = BitConverter.ToInt16(world, o + 0x14),
                Z = BitConverter.ToInt16(world, o + 0x16), Cos = BitConverter.ToInt16(world, o + 0x18),
                Sin = BitConverter.ToInt16(world, o + 0x1A),
            });
        }

        if (h.Parts < 0 || h.Parts > 4096) throw new InvalidDataException("The .world's door count is unlikely.");
        Inside(world, h.PartsAt, (long)h.Parts * DoorSize);
        for (var i = 0; i < h.Parts; i++)
        {
            var o = h.PartsAt + (i * DoorSize);
            int first = BitConverter.ToInt32(world, o), count = BitConverter.ToInt32(world, o + 4);
            int record = BitConverter.ToUInt16(world, o + 0x12);
            if (first < 0 || count < 1 || first + count > parts.Elements.Count)
            {
                throw new InvalidDataException("A door of this level names pieces the level doesn't have.");
            }

            parts.Doors.Add(new Door
            {
                Pieces = parts.Elements.GetRange(first, count),
                X = BitConverter.ToInt16(world, o + 8), Y = BitConverter.ToInt16(world, o + 0xA), Z = BitConverter.ToInt16(world, o + 0xC),
                Cos = BitConverter.ToInt16(world, o + 0xE), Sin = BitConverter.ToInt16(world, o + 0x10),
                Record = record < parts.Records.Count ? parts.Records[record] : null,
            });
        }

        parts.PathX0 = h.PathX0;
        parts.PathY0 = h.PathY0;
        parts.PathCols = h.PathCols;
        parts.PathRows = h.PathRows;
        Inside(world, h.PathAt, (long)h.PathCols * h.PathRows * 2);
        parts.Path = new ushort[h.PathCols * h.PathRows];
        Buffer.BlockCopy(world, h.PathAt, parts.Path, 0, parts.Path.Length * 2);

        parts.LightX0 = h.LightX0;
        parts.LightY0 = h.LightY0;
        parts.LightCols = h.LightCols;
        parts.LightRows = h.LightRows;
        var lightBytes = (h.LightCols >> 4) * (h.LightRows >> 4) * 0x20;
        Inside(world, h.LightAt, lightBytes);
        parts.Light = world.AsSpan(h.LightAt, lightBytes).ToArray();

        if (h.Automap != 0)
        {
            Inside(world, h.Automap, 0x80);
            var length = BgdaAutomapTex.LengthAt(world, h.Automap);
            Inside(world, h.Automap, length);
            parts.Automap = BgdaAutomapTex.For(world.AsSpan(h.Automap, length).ToArray(), 0);
        }

        foreach (var (x, y, at) in BgdaWorldTex.TableCells(h.TexLow, h.TexHigh, h.TexTable, world.Length))
        {
            int offset = BitConverter.ToInt32(world, at), size = BitConverter.ToInt32(world, at + 4);
            var within = x >= h.TexLow % 100 && x <= h.TexHigh % 100;   // the cells between, with or without a chunk; past them only those with one
            if (within || size > 0) parts.Tex[(x, y)] = (offset, size);
        }

        return parts;
    }

    private static void Inside(byte[] data, long at, long length)
    {
        if (at < 0 || length < 0 || at + length > data.Length) throw new InvalidDataException("The .world points outside itself.");
    }

    // ── the light bitmap ──

    /// <summary>True when the 12-unit cell (column, row) of the light bitmap is lit.</summary>
    public bool IsLit(int column, int row)
    {
        var bit = LightBit(column, row);
        return bit >= 0 && (Light[bit >> 3] & (1 << (bit & 7))) != 0;
    }

    public void SetLit(int column, int row, bool lit)
    {
        var bit = LightBit(column, row);
        if (bit < 0) return;
        if (lit) Light[bit >> 3] |= (byte)(1 << (bit & 7));
        else Light[bit >> 3] &= (byte)~(1 << (bit & 7));
    }

    // 16 × 16-cell tiles of 0x20 bytes, tile (x >> 4) + (y >> 4) × (cols >> 4); in a tile, bit (x & 15) + (y & 15) × 16
    private int LightBit(int column, int row)
    {
        if (column < 0 || row < 0 || column >= LightCols || row >= LightRows) return -1;
        var tile = (column >> 4) + ((row >> 4) * (LightCols >> 4));
        return (tile * 256) + (column & 15) + ((row & 15) * 16);
    }

    /// <summary>A light bitmap of this many cells (rounded up to whole tiles), every cell lit or dark.</summary>
    public void NewLight(int x0, int y0, int columns, int rows, bool lit)
    {
        LightX0 = x0;
        LightY0 = y0;
        LightCols = (columns + 15) & ~15;
        LightRows = (rows + 15) & ~15;
        Light = new byte[(LightCols >> 4) * (LightRows >> 4) * 0x20];
        if (lit) Array.Fill(Light, (byte)0xFF);
    }

    // ── writing ──

    private static void Put16(List<byte> output, short value)
    {
        output.Add((byte)value);
        output.Add((byte)(value >> 8));
    }

    private static void Put32(List<byte> output, int value)
    {
        output.Add((byte)value);
        output.Add((byte)(value >> 8));
        output.Add((byte)(value >> 16));
        output.Add((byte)(value >> 24));
    }

    private static void Align(List<byte> output, int to)
    {
        while (output.Count % to != 0) output.Add(0);
    }

    private static int FloorDiv(int a, int b) => (int)Math.Floor((double)a / b);

    /// <summary>The 160-unit cells the collision table covers: the records' bounds and one empty row and column more.</summary>
    public (int X0, int Y0, int Cols, int Rows) CellWindow()
    {
        if (Records.Count == 0) throw new InvalidOperationException("A level needs at least one collision record.");
        var cx0 = Records.Min(r => FloorDiv(r.MinX, 160));
        var cx1 = Records.Max(r => FloorDiv(r.MaxX, 160));
        var cy0 = Records.Min(r => FloorDiv(r.MinY, 160));
        var cy1 = Records.Max(r => FloorDiv(r.MaxY, 160));
        return (cx0, cy0, cx1 - cx0 + 2, cy1 - cy0 + 2);
    }

    /// <summary>The level's bytes. Throws <see cref="InvalidOperationException"/> when a part is missing or doesn't fit.</summary>
    public byte[] Write()
    {
        if (Tex.Count == 0) throw new InvalidOperationException("A level needs at least one texture chunk.");
        if (Path.Length != PathCols * PathRows) throw new InvalidOperationException("The path grid isn't the size it says.");
        if ((LightCols & 15) != 0 || (LightRows & 15) != 0 || Light.Length != (LightCols >> 4) * (LightRows >> 4) * 0x20)
        {
            throw new InvalidOperationException("The light bitmap's sides must be multiples of 16 cells.");
        }

        if (Elements.Count > 0x7FFF) throw new InvalidOperationException("A level can't have more than 32,767 pieces.");

        var output = new List<byte>(1 << 20);
        output.AddRange(new byte[HeaderSize]);

        var pathAt = output.Count;
        foreach (var cell in Path) Put16(output, (short)cell);
        Align(output, 0x40);
        var lightAt = output.Count;
        output.AddRange(Light);
        Align(output, 0x40);
        var automapAt = 0;
        if (Automap is { Length: > 0 })
        {
            automapAt = output.Count;
            output.AddRange(BgdaAutomapTex.For(Automap, automapAt));
            Align(output, 0x40);
        }

        // height patches (each once), collision records, cell lists and their table
        var patchAt = new Dictionary<Patch, int>(ReferenceEqualityComparer.Instance);
        foreach (var record in Records)
        {
            if (patchAt.ContainsKey(record.Patch)) continue;
            if (record.Patch.Cells.Length != record.Patch.Width * record.Patch.Height)
            {
                throw new InvalidOperationException("A collision patch isn't the size it says.");
            }

            Align(output, 4);
            patchAt[record.Patch] = output.Count;
            record.Patch.WriteTo(output);
        }

        Align(output, 0x40);
        var recordsAt = output.Count;
        foreach (var r in Records)
        {
            Put16(output, r.MinX);
            Put16(output, r.MinY);
            Put16(output, r.MaxX);
            Put16(output, r.MaxY);
            Put32(output, 0);
            Put32(output, patchAt[r.Patch]);
            Put16(output, (short)r.Flags);
            Put16(output, r.X);
            Put16(output, r.Y);
            Put16(output, r.Z);
            Put16(output, r.Cos);
            Put16(output, r.Sin);
        }

        var (cx0, cy0, cellCols, cellRows) = CellWindow();
        var listAt = new List<int>(cellCols * cellRows);
        for (var cy = 0; cy < cellRows; cy++)
        for (var cx = 0; cx < cellCols; cx++)
        {
            int lowX = (cx0 + cx) * 160, lowY = (cy0 + cy) * 160;
            listAt.Add(output.Count);

            // a record is in every cell its bounds touch, edges included, in rising order
            for (var i = 0; i < Records.Count; i++)
            {
                var r = Records[i];
                if (r.MinX <= lowX + 160 && r.MaxX >= lowX && r.MinY <= lowY + 160 && r.MaxY >= lowY) Put16(output, (short)i);
            }

            Put16(output, -1);
        }

        Align(output, 4);
        var cellTable = output.Count;
        foreach (var at in listAt) Put32(output, at);
        Align(output, 4);

        var treeAt = output.Count;
        foreach (var word in Tree(Elements.Select(e => e.Bounds).ToList(), Elements.Select(e => (e.Flags & WaterFlag) != 0).ToList())) Put16(output, (short)word);
        Align(output, 0x40);

        var elementsAt = output.Count;
        output.AddRange(new byte[ElementSize * Elements.Count]);
        var partsAt = output.Count;
        if (Doors.Count > 0)
        {
            Align(output, 0x10);
            partsAt = output.Count;
            foreach (var door in Doors)
            {
                var first = door.Pieces.Count == 0 ? -1 : Elements.FindIndex(e => ReferenceEquals(e, door.Pieces[0]));
                for (var k = 0; first >= 0 && k < door.Pieces.Count; k++)
                {
                    if (first + k >= Elements.Count || !ReferenceEquals(Elements[first + k], door.Pieces[k])) first = -1;
                }

                var record = door.Record == null ? -1 : Records.FindIndex(x => ReferenceEquals(x, door.Record));
                if (first < 0 || record < 0)
                {
                    throw new InvalidOperationException("A door's pieces or its collision record are no longer in the level: take the door out too.");
                }

                Put32(output, first);
                Put32(output, door.Pieces.Count);
                Put16(output, door.X);
                Put16(output, door.Y);
                Put16(output, door.Z);
                Put16(output, door.Cos);
                Put16(output, door.Sin);
                Put16(output, (short)record);
                Put32(output, 0);
            }
        }
        else
        {
            Align(output, 0x80);
            if (output.Count == partsAt) output.AddRange(new byte[0x80]);     // an empty array has an address of its own all the same
        }

        // the names of the models the level's own pieces stand for, each once
        var nameAt = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in Elements.Where(e => e.Model != null).Select(e => e.Model!).Distinct(StringComparer.Ordinal))
        {
            if (name.Length is 0 or > 31) throw new InvalidOperationException($"The model name \"{name}\" doesn't fit.");
            Align(output, 0x10);
            nameAt[name] = output.Count;
            var raw = new byte[32];
            System.Text.Encoding.ASCII.GetBytes(name, 0, name.Length, raw, 0);
            output.AddRange(raw);
        }

        // each square of water has a record of its own, with the numbers its neighbours have now
        var numberOf = new Dictionary<Element, short>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < Elements.Count; i++) numberOf[Elements[i]] = (short)i;
        var waterAt = new Dictionary<Element, int>(ReferenceEqualityComparer.Instance);
        foreach (var e in Elements)
        {
            if (e.Water == null)
            {
                if ((e.Flags & WaterFlag) != 0) throw new InvalidOperationException("A square of water has no record.");
                continue;
            }

            if (e.Mesh.Length > 0 || e.Model != null) throw new InvalidOperationException("Water can't have a mesh or a model.");
            if (e.Water.Moves.Length != Water.Points * Water.Points / 8) throw new InvalidOperationException("A square of water's mask is 128 bytes.");
            Align(output, 0x10);
            waterAt[e] = output.Count;
            foreach (var other in new[] { e.Water.South, e.Water.North, e.Water.West, e.Water.East })
            {
                Put16(output, other != null && numberOf.TryGetValue(other, out var number) ? number : (short)-1);
            }

            Put32(output, 0);
            Put32(output, 0);
            output.AddRange(e.Water.Moves);
        }

        var meshAt = new Dictionary<long, int>();
        var records = new byte[ElementSize * Elements.Count];
        for (var i = 0; i < Elements.Count; i++)
        {
            var e = Elements[i];
            if (e.Mesh.Length % 16 != 0) throw new InvalidOperationException("A mesh must be a multiple of 16 bytes.");
            int at;
            if (e.Model != null)
            {
                at = nameAt[e.Model];
            }
            else if (e.Water != null)
            {
                at = waterAt[e];
            }
            else if (!meshAt.TryGetValue(e.MeshKey, out at))
            {
                Align(output, 0x80);
                at = output.Count;
                meshAt[e.MeshKey] = at;
                output.AddRange(e.Mesh);
            }

            var span = records.AsSpan(i * ElementSize, ElementSize);
            BinaryPrimitives.WriteInt32LittleEndian(span, at);
            BinaryPrimitives.WriteInt32LittleEndian(span[8..], e.Model != null ? 0 : e.Mesh.Length / 16);
            for (var k = 0; k < 6; k++) BinaryPrimitives.WriteSingleLittleEndian(span[(0xC + (k * 4))..], e.Bounds[k]);
            BinaryPrimitives.WriteInt32LittleEndian(span[0x24..], e.TexNum);
            BinaryPrimitives.WriteInt16LittleEndian(span[0x28..], e.TexCell);
            for (var k = 0; k < 3; k++) BinaryPrimitives.WriteInt16LittleEndian(span[(0x2A + (k * 2))..], e.Position[k]);
            BinaryPrimitives.WriteUInt32LittleEndian(span[0x30..], e.Flags);
            BinaryPrimitives.WriteInt16LittleEndian(span[0x34..], e.Sin);
        }

        Align(output, 0x40);

        // the texture cell table
        int x1 = Tex.Keys.Min(c => c.X), y1 = Tex.Keys.Min(c => c.Y), x2 = Tex.Keys.Max(c => c.X), y2 = Tex.Keys.Max(c => c.Y);
        var texTable = output.Count;
        output.AddRange(new byte[((((y2 - y1) * 100) + (x2 - x1)) + 1) * 8]);

        var result = output.ToArray();
        Buffer.BlockCopy(records, 0, result, elementsAt, records.Length);
        foreach (var ((x, y), (offset, size)) in Tex)
        {
            var at = texTable + ((((y - y1) * 100) + x - x1) * 8);
            BitConverter.GetBytes(offset).CopyTo(result, at);
            BitConverter.GetBytes(size).CopyTo(result, at + 4);
        }

        var header = new[]
        {
            Elements.Count, treeAt, cx0, cy0, cellCols, cellRows, cellTable, Records.Count, recordsAt, elementsAt,
            PathX0, PathY0, PathCols, PathRows, pathAt, LightX0, LightY0, LightCols, LightRows, lightAt,
            Doors.Count, partsAt, (y1 * 100) + x1, (y2 * 100) + x2, TexPieces, texTable,
        };
        for (var i = 0; i < header.Length; i++) BitConverter.GetBytes(header[i]).CopyTo(result, i * 4);
        BitConverter.GetBytes(TexCellSize).CopyTo(result, 0x68);
        BitConverter.GetBytes(automapAt).CopyTo(result, 0x6C);
        return result;
    }

    /// <summary>
    /// The kd-tree's words over element bounds: median splits on the wider axis, leaves of up to eight, and a root
    /// that is a node whenever there is more than one piece (as in every stock level). A node with water below it says
    /// so (<see cref="BgdaWorldTree.WaterBelow"/>), or that water would never ripple.
    /// </summary>
    /// <param name="bounds">Each element's bounds.</param>
    /// <param name="water">Which of the elements are water.</param>
    /// <param name="leaf">The most elements in a leaf that could still be split.</param>
    /// <param name="depthMax">The deepest the tree goes.</param>
    public static List<ushort> Tree(IReadOnlyList<float[]> bounds, IReadOnlyList<bool> water, int leaf = 8, int depthMax = 12)
    {
        var words = new List<ushort>();
        double Centre(int i, int axis) => ((double)bounds[i][axis] + bounds[i][axis + 3]) / 2.0;
        static ushort Clamp(double v) => (ushort)(int)Math.Max(-32768, Math.Min(32767, v));

        void Emit(List<int> items, int depth)
        {
            var axis = 0;
            var split = (items.Count > leaf || (depth == 1 && items.Count > 1)) && depth < depthMax;
            if (split)
            {
                var sx = items.Max(i => Centre(i, 0)) - items.Min(i => Centre(i, 0));
                var sy = items.Max(i => Centre(i, 1)) - items.Min(i => Centre(i, 1));
                axis = sy > sx ? 1 : 0;
                if (Math.Max(sx, sy) <= 0) split = false;
                else items = items.OrderBy(i => Centre(i, axis)).ThenBy(i => i).ToList();
            }

            if (!split)
            {
                words.Add((ushort)items.Count);
                foreach (var i in items.OrderBy(i => i)) words.Add((ushort)i);
                return;
            }

            var half = items.Count / 2;
            var first = items.GetRange(0, half);
            var second = items.GetRange(half, items.Count - half);
            words.Add((ushort)(0x8000 | axis | (items.Any(i => water[i]) ? BgdaWorldTree.WaterBelow : 0)));
            words.Add(Clamp(Math.Ceiling(first.Max(i => (double)bounds[i][axis + 3]) / 4.0)));
            words.Add(Clamp(Math.Floor(second.Min(i => (double)bounds[i][axis]) / 4.0)));
            words.Add(Clamp(Math.Floor(items.Min(i => (double)bounds[i][2]) / 4.0)));
            words.Add(Clamp(Math.Ceiling(items.Max(i => (double)bounds[i][5]) / 4.0)));
            var jump = words.Count;
            words.Add(0);
            Emit(first, depth + 1);
            words[jump] = (ushort)(words.Count - jump);
            Emit(second, depth + 1);
        }

        Emit(Enumerable.Range(0, bounds.Count).ToList(), 1);
        return words;
    }

    // ── collision, as the game uses it (FUN_00147178 gather, FUN_00147410 floor, FUN_00148C20 sweep) ──

    /// <summary>A hero climbs a step of up to this many units.</summary>
    public const int Step = 12;

    /// <summary>What <see cref="Floor"/> returns where there is no floor.</summary>
    public const double NoFloorHere = -1000000;

    // a patch's range is asked for at every step of a walk; while the path grid is made it is worked out once
    private Dictionary<Patch, (int Min, int Max)>? _ranges;

    private (int Min, int Max) RangeOf(Patch patch)
    {
        if (_ranges == null) return patch.Range();
        if (!_ranges.TryGetValue(patch, out var range)) _ranges[patch] = range = patch.Range();
        return range;
    }

    private IEnumerable<Record> Gather(double minX, double minY, double maxX, double maxY) =>
        Records.Where(r => (r.Flags & 2) == 0 && r.MinX <= maxX && r.MinY <= maxY && minX <= r.MaxX && minY <= r.MaxY);

    /// <summary>The floor under a body of this radius at (x, y) that it can reach from height z.</summary>
    public double Floor(double x, double y, double z, double radius = 12.0)
    {
        double best = NoFloorHere;
        var rr = radius * 0.25;
        var n = (int)Math.Ceiling(rr);
        foreach (var r in Gather(x - radius, y - radius, x + radius, y + radius))
        {
            var p = r.Patch;
            var (pMin, pMax) = RangeOf(p);
            if (!(best < pMax + r.Z && pMin + r.Z <= z + Step)) continue;
            var (lx, ly) = r.Local(x - r.X, y - r.Y);
            lx *= 0.25;
            ly *= 0.25;
            int fx = (int)Math.Floor(lx), fy = (int)Math.Floor(ly);
            var done = false;
            for (var iy = fy - n; iy < fy + n + 2 && !done; iy++)
            {
                var row = iy - p.Y0;
                if (row < 0 || row >= p.Height) continue;
                for (var ix = fx - n; ix < fx + n + 2; ix++)
                {
                    var col = ix - p.X0;
                    if (col < 0 || col >= p.Width) continue;
                    double h = (p.Cells[(row * p.Width) + col] >> 4) + r.Z;
                    if (!(best < h && h <= z + Step)) continue;
                    if (!((((ix - lx) * (ix - lx)) + ((iy - ly) * (iy - ly))) < rr * rr)) continue;
                    best = h;
                    if (pMax + r.Z <= h)
                    {
                        done = true;
                        break;
                    }
                }
            }
        }

        return best;
    }

    /// <summary>How much of a move (dx, dy) a body can make before something stops it: 1 for all of it.</summary>
    public double Sweep(double x, double y, double z, double dx, double dy, double radius = 12.0, int mask = 3)
    {
        var length = Math.Sqrt((dx * dx) + (dy * dy)) * 0.25;
        if (length <= 0) return 1.0;
        double ux = dx * 0.25 / length, uy = dy * 0.25 / length;
        var rr = radius * 0.25;
        var n = (int)Math.Ceiling(rr);
        var zf = Math.Floor(z);
        var best = length;
        foreach (var r in Gather(Math.Min(x, x + dx) - radius, Math.Min(y, y + dy) - radius, Math.Max(x, x + dx) + radius,
                     Math.Max(y, y + dy) + radius))
        {
            var p = r.Patch;
            if ((r.Flags & 4) == 0 && zf + Step > RangeOf(p).Max + r.Z) continue;
            var (lx, ly) = r.Local(x - r.X, y - r.Y);
            lx *= 0.25;
            ly *= 0.25;
            var (ax, ay) = r.Local(ux, uy);
            int sx = (int)Math.Floor(lx), sy = (int)Math.Floor(ly);
            int ex = (int)Math.Floor(lx + (ax * length)), ey = (int)Math.Floor(ly + (ay * length));
            for (var iy = Math.Min(sy, ey) - n; iy < Math.Max(sy, ey) + n + 2; iy++)
            {
                var row = iy - p.Y0;
                if (row < 0 || row >= p.Height) continue;
                for (var ix = Math.Min(sx, ex) - n; ix < Math.Max(sx, ex) + n + 2; ix++)
                {
                    var col = ix - p.X0;
                    if (col < 0 || col >= p.Width) continue;
                    int cell = p.Cells[(row * p.Width) + col];
                    double h = (cell & mask) != 0 ? 32000 : (cell >> 4) + r.Z;
                    if (zf + Step > h) continue;
                    var across = ((ix - lx) * ay) - ((iy - ly) * ax);
                    if (Math.Abs(across) > rr + 0.001) continue;
                    var along = ((ix - lx) * ax) + ((iy - ly) * ay);
                    if (along < 0 || z + Step > h) continue;
                    var reach = along - Math.Sqrt(Math.Max(0.0, (rr * rr) - (across * across)));
                    if (reach < best) best = reach;
                }
            }
        }

        return best >= length ? 1.0 : Math.Max(0.0, best / length);
    }

    private static readonly (int X, int Y)[] Neighbours = { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };

    /// <summary>
    /// Makes the monsters' path grid from the collision, over the window given: a 24-unit cell's bit for a neighbour
    /// is set when a body standing at the cell's place has a floor there, the neighbour has one within a step, and the
    /// move between them is clear both ways. A cell's place is its number times 24, and not the middle of a square from
    /// there: the game rounds a monster's place to it (FUN_001486A8) and sends him to it (FUN_00147E88).
    /// </summary>
    public void BuildPath(int x0, int y0, int columns, int rows, double radius = 12.0, double floorZ = 20.0)
    {
        Path = MakePath(x0, y0, columns, rows, radius, floorZ);
        PathX0 = x0;
        PathY0 = y0;
        PathCols = columns;
        PathRows = rows;
    }

    /// <summary>The grid <see cref="BuildPath"/> would make, without changing the level's own.</summary>
    public ushort[] MakePath(int x0, int y0, int columns, int rows, double radius = 12.0, double floorZ = 20.0)
    {
        var floors = new double?[columns * rows];
        var known = new bool[columns * rows];
        double? FloorOf(int i, int j)
        {
            var k = (j * columns) + i;
            if (!known[k])
            {
                var f = Floor((x0 + i) * 24, (y0 + j) * 24, floorZ, radius);
                floors[k] = f < -1000 ? null : f;
                known[k] = true;
            }

            return floors[k];
        }

        var grid = new ushort[columns * rows];
        _ranges = new Dictionary<Patch, (int Min, int Max)>(ReferenceEqualityComparer.Instance);
        for (var j = 0; j < rows; j++)
        for (var i = 0; i < columns; i++)
        {
            var f = FloorOf(i, j);
            if (f == null) continue;
            double x = (x0 + i) * 24, y = (y0 + j) * 24;
            var value = 0;
            for (var k = 0; k < 8; k++)
            {
                var (dx, dy) = Neighbours[k];
                int ni = i + dx, nj = j + dy;
                if (ni < 0 || ni >= columns || nj < 0 || nj >= rows) continue;
                var nf = FloorOf(ni, nj);
                if (nf == null || Math.Abs(nf.Value - f.Value) >= Step) continue;
                if (Sweep(x, y, f.Value, dx * 24, dy * 24, radius) < 1.0) continue;
                if (Sweep(x + (dx * 24), y + (dy * 24), nf.Value, -dx * 24, -dy * 24, radius) < 1.0) continue;
                value |= 1 << k;
            }

            grid[(j * columns) + i] = (ushort)value;
        }

        _ranges = null;
        return grid;
    }
}
