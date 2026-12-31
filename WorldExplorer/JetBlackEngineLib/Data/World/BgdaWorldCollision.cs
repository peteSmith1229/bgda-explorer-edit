namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The collision of a Dark Alliance <c>.world</c>, as the game reads it (PAL SLES_506.72; see
/// Knowledge_Base/world-collision.md).
///
/// <para>A level has <b>collision records</b> (header +0x20, count at +0x1C, 0x1C bytes each). Each places one
/// <b>height patch</b> in the world: a grid of 4-unit cells, each a floor height (12 bits) and 4 block flags. A
/// body is stopped by a cell 12 or more units above it (FUN_00148c20), so a table is cells of height 29 and a wall
/// cells of height 118 or more. The 160-unit cell table at +0x18 lists, for each cell, the records whose bounds
/// touch it (FUN_00147178): these are <b>record</b> indices, not element indices.</para>
///
/// <para>Units: everything here is in the game's world units. The level editor's scene, and
/// <see cref="WorldElement.Position"/>, are in units of 4 of them.</para>
/// </summary>
public sealed class BgdaWorldCollision
{
    public const int RecordSize = 0x1C;
    public const int ElementSize = 0x38;

    /// <summary>World units to one cell of the +0x18 table.</summary>
    public const int CellUnits = 160;

    /// <summary>World units to one height-patch cell.</summary>
    public const int PatchUnits = 4;

    /// <summary>How far above a body a cell must be to stop it.</summary>
    public const int StepHeight = 12;

    /// <summary>Record flag: the patch is mirrored.</summary>
    public const ushort FlagMirrored = 1;

    /// <summary>Record flag: switched off. The game sets it on an open door's record and skips such records.</summary>
    public const ushort FlagOff = 2;

    private const double Unit = 1.0 / 32767.0;

    /// <summary>One collision record.</summary>
    public sealed class Record
    {
        public int Index { get; init; }
        public short MinX { get; set; }
        public short MinY { get; set; }
        public short MaxX { get; set; }
        public short MaxY { get; set; }

        /// <summary>Offset of the height patch in the lump.</summary>
        public int PatchOffset { get; set; }

        public ushort Flags { get; set; }
        public short X { get; set; }
        public short Y { get; set; }
        public short Z { get; set; }
        public short Cos { get; set; }
        public short Sin { get; set; }

        public bool IsMirrored => (Flags & FlagMirrored) != 0;
        public bool IsOff => (Flags & FlagOff) != 0;

        public Record Copy(int index) => new()
        {
            Index = index, MinX = MinX, MinY = MinY, MaxX = MaxX, MaxY = MaxY, PatchOffset = PatchOffset,
            Flags = Flags, X = X, Y = Y, Z = Z, Cos = Cos, Sin = Sin,
        };

        /// <summary>A world offset from the record's origin, in the patch's own axes (as the game turns it).</summary>
        public (double X, double Y) ToLocal(double dx, double dy)
        {
            double c = Cos * Unit, s = Sin * Unit;
            return IsMirrored ? (dx * c + dy * s, dx * s - dy * c) : (dx * c + dy * s, -dx * s + dy * c);
        }

        internal void Write(byte[] world, int offset)
        {
            Put16(world, offset + 0x00, MinX);
            Put16(world, offset + 0x02, MinY);
            Put16(world, offset + 0x04, MaxX);
            Put16(world, offset + 0x06, MaxY);
            Put32(world, offset + 0x08, 0);                 // the visit stamp: run-time only
            Put32(world, offset + 0x0C, PatchOffset);
            Put16(world, offset + 0x10, (short)Flags);
            Put16(world, offset + 0x12, X);
            Put16(world, offset + 0x14, Y);
            Put16(world, offset + 0x16, Z);
            Put16(world, offset + 0x18, Cos);
            Put16(world, offset + 0x1A, Sin);
        }
    }

    /// <summary>One height patch: <see cref="Width"/> × <see cref="Height"/> cells of 4 units.</summary>
    public sealed class Patch
    {
        public int Offset { get; init; }

        /// <summary>The patch-local cell of <see cref="Cells"/>[0].</summary>
        public int X0 { get; init; }
        public int Y0 { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public short Min { get; init; }
        public short Max { get; init; }

        /// <summary>Row by row. Height = cell &gt;&gt; 4 (signed); the low 4 bits are block flags.</summary>
        public short[] Cells { get; init; } = Array.Empty<short>();

        /// <summary>Offset in the lump of <see cref="Cells"/>[0].</summary>
        public int CellsOffset => Offset + 0x14;

        public int HeightAt(int col, int row) => Cells[row * Width + col] >> 4;
        public int FlagsAt(int col, int row) => Cells[row * Width + col] & 0xF;
    }

    public IReadOnlyList<Record> Records { get; }
    public IReadOnlyDictionary<int, Patch> Patches { get; }

    /// <summary>The +0x18 table's origin, in cells of <see cref="CellUnits"/>.</summary>
    public int CellX0 { get; }
    public int CellY0 { get; }
    public int Cols { get; }
    public int Rows { get; }

    /// <summary>The record indices of each cell, row by row.</summary>
    public IReadOnlyList<IReadOnlyList<int>> CellLists { get; }

    private BgdaWorldCollision(List<Record> records, Dictionary<int, Patch> patches, int x0, int y0, int cols,
        int rows, List<IReadOnlyList<int>> lists)
    {
        Records = records;
        Patches = patches;
        CellX0 = x0;
        CellY0 = y0;
        Cols = cols;
        Rows = rows;
        CellLists = lists;
    }

    /// <summary>Reads a world's collision, or returns null when the lump isn't shaped like one.</summary>
    public static BgdaWorldCollision? Read(byte[] world)
    {
        if (world.Length < 0x70) return null;
        int x0 = Get32(world, 0x08), y0 = Get32(world, 0x0C), cols = Get32(world, 0x10), rows = Get32(world, 0x14);
        int table = Get32(world, 0x18), count = Get32(world, 0x1C), recs = Get32(world, 0x20);
        long cells = (long)cols * rows;
        if (cols <= 0 || rows <= 0 || cells > 100000 || count < 0 || count > short.MaxValue) return null;
        if (table <= 0 || table + cells * 4 > world.Length) return null;
        if (recs <= 0 || recs + (long)count * RecordSize > world.Length) return null;

        var records = new List<Record>(count);
        var patches = new Dictionary<int, Patch>();
        for (var i = 0; i < count; i++)
        {
            var o = recs + i * RecordSize;
            var record = new Record
            {
                Index = i,
                MinX = Get16(world, o), MinY = Get16(world, o + 2), MaxX = Get16(world, o + 4),
                MaxY = Get16(world, o + 6),
                PatchOffset = Get32(world, o + 0x0C),
                Flags = (ushort)Get16(world, o + 0x10),
                X = Get16(world, o + 0x12), Y = Get16(world, o + 0x14), Z = Get16(world, o + 0x16),
                Cos = Get16(world, o + 0x18), Sin = Get16(world, o + 0x1A),
            };
            records.Add(record);
            if (patches.ContainsKey(record.PatchOffset)) continue;
            var patch = ReadPatch(world, record.PatchOffset);
            if (patch == null) return null;
            patches[record.PatchOffset] = patch;
        }

        var lists = new List<IReadOnlyList<int>>((int)cells);
        for (var c = 0; c < cells; c++)
        {
            var list = ReadList(world, Get32(world, table + c * 4));
            if (list == null) return null;
            lists.Add(list);
        }

        return new BgdaWorldCollision(records, patches, x0, y0, cols, rows, lists);
    }

    private static Patch? ReadPatch(byte[] world, int offset)
    {
        if (offset <= 0 || offset + 0x14 > world.Length) return null;
        int width = Get32(world, offset + 8), height = Get32(world, offset + 12);
        if (width <= 0 || height <= 0 || (long)width * height > 4_000_000) return null;
        if (offset + 0x14 + (long)width * height * 2 > world.Length) return null;
        var cells = new short[width * height];
        Buffer.BlockCopy(world, offset + 0x14, cells, 0, cells.Length * 2);
        return new Patch
        {
            Offset = offset, X0 = Get32(world, offset), Y0 = Get32(world, offset + 4), Width = width,
            Height = height, Min = Get16(world, offset + 0x10), Max = Get16(world, offset + 0x12), Cells = cells,
        };
    }

    internal static List<int>? ReadList(byte[] world, int offset)
    {
        if (offset <= 0) return null;
        var list = new List<int>();
        for (var p = offset; ; p += 2)
        {
            if (p + 2 > world.Length) return null;
            var v = Get16(world, p);
            if (v == -1) return list;
            list.Add(v);
        }
    }

    // ── The game's own queries ───────────────────────────────────────────────────────────────────

    /// <summary>FUN_00147178: the records, not switched off, whose bounds touch a rectangle.</summary>
    public List<Record> Gather(double minX, double minY, double maxX, double maxY)
    {
        var found = new List<Record>();
        var seen = new HashSet<int>();
        int cy0 = Math.Max(0, (int)Math.Floor(minY / CellUnits) - CellY0);
        int cy1 = Math.Min(Rows - 1, (int)Math.Floor(maxY / CellUnits) - CellY0);
        int cx0 = Math.Max(0, (int)Math.Floor(minX / CellUnits) - CellX0);
        int cx1 = Math.Min(Cols - 1, (int)Math.Floor(maxX / CellUnits) - CellX0);
        for (var cy = cy0; cy <= cy1; cy++)
        for (var cx = cx0; cx <= cx1; cx++)
        {
            foreach (var i in CellLists[cy * Cols + cx])
            {
                if (i < 0 || i >= Records.Count) continue;
                var r = Records[i];
                if (r.IsOff || !(r.MinX <= maxX && r.MinY <= maxY && minX <= r.MaxX && minY <= r.MaxY)) continue;
                if (seen.Add(i)) found.Add(r);
            }
        }

        return found;
    }

    /// <summary>
    /// FUN_00147410: the highest floor within <paramref name="radius"/> of a point that is no more than a step
    /// above <paramref name="z"/>, or -1000000 when there is none.
    /// </summary>
    public int Floor(double x, double y, double z, double radius = 12.0)
    {
        var best = -1000000;
        var rr = radius * 0.25;
        var n = (int)Math.Ceiling(rr);
        foreach (var r in Gather(x - radius, y - radius, x + radius, y + radius))
        {
            var p = Patches[r.PatchOffset];
            if (!(best < p.Max + r.Z && p.Min + r.Z <= z + StepHeight)) continue;
            var (lx, ly) = r.ToLocal(x - r.X, y - r.Y);
            lx *= 0.25;
            ly *= 0.25;
            int fx = (int)Math.Floor(lx), fy = (int)Math.Floor(ly);
            var done = false;
            for (var iy = fy - n; iy <= fy + n + 1 && !done; iy++)
            {
                var row = iy - p.Y0;
                if (row < 0 || row >= p.Height) continue;
                for (var ix = fx - n; ix <= fx + n + 1; ix++)
                {
                    var col = ix - p.X0;
                    if (col < 0 || col >= p.Width) continue;
                    var h = p.HeightAt(col, row) + r.Z;
                    if (!(best < h && h <= z + StepHeight)) continue;
                    if (!((ix - lx) * (ix - lx) + (iy - ly) * (iy - ly) < rr * rr)) continue;
                    best = h;
                    if (p.Max + r.Z <= h)
                    {
                        done = true;
                        break;
                    }
                }
            }
        }

        return best;
    }

    /// <summary>
    /// FUN_00148c20: the fraction of a move (<paramref name="dx"/>, <paramref name="dy"/>) a body of
    /// <paramref name="radius"/> at height <paramref name="z"/> can make before a cell stops it; 1 when nothing
    /// does. A cell stops it when it is a step or more above the body, or when its flags meet
    /// <paramref name="mask"/> (heroes, pushed crates and falling loot move with 1, monsters with 3).
    /// </summary>
    public double Sweep(double x, double y, double z, double dx, double dy, double radius = 12.0, int mask = 3)
    {
        var length = Math.Sqrt(dx * dx + dy * dy) * 0.25;
        if (length <= 0) return 1.0;
        double ux = dx * 0.25 / length, uy = dy * 0.25 / length;
        var rr = radius * 0.25;
        var n = (int)Math.Ceiling(rr);
        var zf = (int)Math.Floor(z);
        var best = length;
        foreach (var r in Gather(Math.Min(x, x + dx) - radius, Math.Min(y, y + dy) - radius,
                     Math.Max(x, x + dx) + radius, Math.Max(y, y + dy) + radius))
        {
            var p = Patches[r.PatchOffset];
            if ((r.Flags & 4) == 0 && zf + StepHeight > p.Max + r.Z) continue;
            var (lx, ly) = r.ToLocal(x - r.X, y - r.Y);
            lx *= 0.25;
            ly *= 0.25;
            var (ax, ay) = r.ToLocal(ux, uy);
            int sx = (int)Math.Floor(lx), sy = (int)Math.Floor(ly);
            int ex = (int)Math.Floor(lx + ax * length), ey = (int)Math.Floor(ly + ay * length);
            for (var iy = Math.Min(sy, ey) - n; iy <= Math.Max(sy, ey) + n + 1; iy++)
            {
                var row = iy - p.Y0;
                if (row < 0 || row >= p.Height) continue;
                for (var ix = Math.Min(sx, ex) - n; ix <= Math.Max(sx, ex) + n + 1; ix++)
                {
                    var col = ix - p.X0;
                    if (col < 0 || col >= p.Width) continue;
                    var cell = p.Cells[row * p.Width + col];
                    var h = (cell & mask) != 0 ? 32000 : (cell >> 4) + r.Z;
                    if (zf + StepHeight > h) continue;
                    var across = (ix - lx) * ay - (iy - ly) * ax;
                    if (Math.Abs(across) > rr + 0.001) continue;
                    var along = (ix - lx) * ax + (iy - ly) * ay;
                    if (along < 0 || z + StepHeight > h) continue;
                    var reach = along - Math.Sqrt(Math.Max(0.0, rr * rr - across * across));
                    if (reach < best) best = reach;
                }
            }
        }

        return best >= length ? 1.0 : Math.Max(0.0, best / length);
    }

    /// <summary>
    /// Every record laid into one grid of 4-unit cells, the highest patch winning: what the level's collision
    /// looks like from above. A cell no patch covers has height <see cref="int.MinValue"/>.
    /// </summary>
    public (int[,] Heights, byte[,] Flags, int OriginX, int OriginY) HeightMap()
    {
        if (Records.Count == 0) return (new int[0, 0], new byte[0, 0], 0, 0);
        int x0 = FloorTo(Records.Min(r => r.MinX), PatchUnits), y0 = FloorTo(Records.Min(r => r.MinY), PatchUnits);
        var width = (Records.Max(r => r.MaxX) - x0) / PatchUnits + 1;
        var height = (Records.Max(r => r.MaxY) - y0) / PatchUnits + 1;
        var heights = new int[height, width];
        var flags = new byte[height, width];
        for (var gy = 0; gy < height; gy++)
        for (var gx = 0; gx < width; gx++)
            heights[gy, gx] = int.MinValue;

        foreach (var r in Records)
        {
            var p = Patches[r.PatchOffset];
            int gx0 = Math.Max(0, (r.MinX - x0) / PatchUnits), gx1 = Math.Min(width - 1, (r.MaxX - x0) / PatchUnits);
            int gy0 = Math.Max(0, (r.MinY - y0) / PatchUnits), gy1 = Math.Min(height - 1, (r.MaxY - y0) / PatchUnits);
            for (var gy = gy0; gy <= gy1; gy++)
            for (var gx = gx0; gx <= gx1; gx++)
            {
                var (lx, ly) = r.ToLocal(x0 + gx * PatchUnits + 2.0 - r.X, y0 + gy * PatchUnits + 2.0 - r.Y);
                int col = (int)Math.Floor(lx * 0.25) - p.X0, row = (int)Math.Floor(ly * 0.25) - p.Y0;
                if (col < 0 || col >= p.Width || row < 0 || row >= p.Height) continue;
                var h = p.HeightAt(col, row) + r.Z;
                if (h <= heights[gy, gx]) continue;
                heights[gy, gx] = h;
                flags[gy, gx] = (byte)p.FlagsAt(col, row);
            }
        }

        return (heights, flags, x0, y0);
    }

    // ── Which element owns which record ──────────────────────────────────────────────────────────

    /// <summary>The fields of an element record (0x38 bytes) that place it.</summary>
    internal readonly struct RawElement
    {
        public readonly float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        public readonly int VifOffset, VifLength;
        public readonly short PosX, PosY, PosZ;
        public readonly int Flags;
        public readonly short Sin;

        public RawElement(byte[] world, int offset)
        {
            VifOffset = Get32(world, offset);
            VifLength = Get32(world, offset + 8);
            MinX = BitConverter.ToSingle(world, offset + 0x0C);
            MinY = BitConverter.ToSingle(world, offset + 0x10);
            MinZ = BitConverter.ToSingle(world, offset + 0x14);
            MaxX = BitConverter.ToSingle(world, offset + 0x18);
            MaxY = BitConverter.ToSingle(world, offset + 0x1C);
            MaxZ = BitConverter.ToSingle(world, offset + 0x20);
            PosX = Get16(world, offset + 0x2A);
            PosY = Get16(world, offset + 0x2C);
            PosZ = Get16(world, offset + 0x2E);
            Flags = Get32(world, offset + 0x30);
            Sin = Get16(world, offset + 0x34);
        }

        /// <summary>True when both are turned the same way (the same rotation fields).</summary>
        public bool SameTurn(in RawElement other)
        {
            if (((Flags ^ other.Flags) & 0x41) != 0) return false;
            if ((Flags & 1) != 0) return (((Flags ^ other.Flags) >> 16) & 7) == 0;
            return (Flags >> 16) == (other.Flags >> 16) && Sin == other.Sin;
        }

        /// <summary>
        /// The element's turn as a matrix on column vectors: world = M · (vertex + position). This is the level
        /// view's own matrix (SceneTransforms.BuildElementTransform), checked against the game's collision
        /// records: for every model, record turn = M · (one fixed matrix) in three stock levels.
        /// </summary>
        public Matrix2 Matrix()
        {
            double m11 = 1, m12 = 0, m21 = 0, m22 = 1;      // WPF names: x' = x·m11 + y·m21, y' = x·m12 + y·m22
            if ((Flags & 1) != 0)
            {
                var f = (Flags >> 16) & 7;
                if ((f & 4) != 0)
                {
                    m11 = 0;
                    m21 = 1;
                    m12 = 1;
                    m22 = 0;
                }

                if ((f & 2) != 0)
                {
                    m11 = -m11;
                    m21 = -m21;
                }

                if ((f & 1) != 0)
                {
                    m12 = -m12;
                    m22 = -m22;
                }

                if (f == 2 || f == 1)
                {
                    m11 = -m11;
                    m12 = -m12;
                    m21 = -m21;
                    m22 = -m22;
                }
            }
            else
            {
                double c = (short)(Flags >> 16) * Unit, s = Sin * Unit;
                m11 = c;
                m21 = -s;
                m12 = s;
                m22 = c;
                if ((Flags & 0x40) != 0)
                {
                    m12 = -m12;
                    m22 = -m22;
                }
            }

            return new Matrix2(m11, m21, m12, m22);
        }
    }

    /// <summary>A 2 × 2 matrix on column vectors: (x, y) → (A·x + B·y, C·x + D·y).</summary>
    internal readonly struct Matrix2
    {
        public readonly double A, B, C, D;

        public Matrix2(double a, double b, double c, double d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }

        public static readonly Matrix2 Identity = new(1, 0, 0, 1);
        public double Det => A * D - B * C;
        public (double X, double Y) Apply(double x, double y) => (A * x + B * y, C * x + D * y);

        public Matrix2 Inverse()
        {
            var d = Det;
            return new Matrix2(D / d, -B / d, -C / d, A / d);
        }

        public static Matrix2 operator *(Matrix2 l, Matrix2 r) =>
            new(l.A * r.A + l.B * r.C, l.A * r.B + l.B * r.D, l.C * r.A + l.D * r.C, l.C * r.B + l.D * r.D);
    }

    /// <summary>How close (world units) a record's bounds and an element's must be to belong together.</summary>
    internal const double PairTolerance = 12.0;

    /// <summary>
    /// For each record, the element it belongs to, or -1. A record's bounds are its element's, padded by a few
    /// units, so the closest element within <see cref="PairTolerance"/> on all four sides is its owner. Doors'
    /// records (the world parts') and their elements are left out: the game moves those itself. So is water, which has
    /// no collision: the record under a square is that of the floor it covers, often exactly as large.
    /// </summary>
    public static int[] PairRecordsWithElements(byte[] world)
    {
        var collision = Read(world);
        if (collision == null) return Array.Empty<int>();
        int count = Get32(world, 0x00), array = Get32(world, 0x24);
        var owners = new int[collision.Records.Count];
        Array.Fill(owners, -1);
        if (count <= 0 || array <= 0 || array + (long)count * ElementSize > world.Length) return owners;

        var partRecords = new HashSet<int>();
        var partElements = new HashSet<int>();
        int parts = Get32(world, 0x50), partArray = Get32(world, 0x54);
        if (parts > 0 && partArray > 0 && partArray + (long)parts * 0x18 <= world.Length)
        {
            for (var k = 0; k < parts; k++)
            {
                var o = partArray + k * 0x18;
                partRecords.Add(Get16(world, o + 0x12));
                int first = Get32(world, o), n = Get16(world, o + 4);
                for (var e = first; e < first + n; e++) partElements.Add(e);
            }
        }

        var elements = new RawElement[count];
        for (var i = 0; i < count; i++) elements[i] = new RawElement(world, array + i * ElementSize);
        var used = new bool[count];
        for (var i = 0; i < count; i++) used[i] = elements[i].VifLength == 0 && (elements[i].Flags & BgdaWater.Flag) != 0;
        foreach (var r in collision.Records)
        {
            if (partRecords.Contains(r.Index)) continue;
            var best = -1;
            var bestGap = PairTolerance;
            for (var i = 0; i < count; i++)
            {
                if (used[i] || partElements.Contains(i)) continue;
                ref readonly var e = ref elements[i];
                var gap = Math.Max(Math.Max(Math.Abs(r.MinX - e.MinX), Math.Abs(r.MinY - e.MinY)),
                    Math.Max(Math.Abs(r.MaxX - e.MaxX), Math.Abs(r.MaxY - e.MaxY)));
                if (gap > bestGap) continue;
                bestGap = gap;
                best = i;
            }

            if (best < 0) continue;
            used[best] = true;
            owners[r.Index] = best;
        }

        return owners;
    }

    // ── Bytes ────────────────────────────────────────────────────────────────────────────────────

    internal static int FloorTo(double value, int step) => (int)Math.Floor(value / step) * step;
    internal static int CeilTo(double value, int step) => (int)Math.Ceiling(value / step) * step;
    internal static short Get16(byte[] b, int o) => BitConverter.ToInt16(b, o);
    internal static int Get32(byte[] b, int o) => BitConverter.ToInt32(b, o);

    internal static void Put16(byte[] b, int o, short v)
    {
        b[o] = (byte)v;
        b[o + 1] = (byte)(v >> 8);
    }

    internal static void Put32(byte[] b, int o, int v)
    {
        b[o] = (byte)v;
        b[o + 1] = (byte)(v >> 8);
        b[o + 2] = (byte)(v >> 16);
        b[o + 3] = (byte)(v >> 24);
    }

    internal static void PutFloat(byte[] b, int o, float v) => Put32(b, o, BitConverter.SingleToInt32Bits(v));
}
