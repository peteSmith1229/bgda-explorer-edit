using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Makes the rest of a Dark Alliance <c>.world</c> follow its edited elements: each element's bounds, the
/// collision record of each piece that has one, the 160-unit cell lists the game finds records through, the
/// kd-tree it draws from, and what each square of water says of the ones beside it.
///
/// <para>Everything is worked out from the lump as it was decoded (<c>original</c>) and the element records as
/// they will be saved (<c>world</c>), so it doesn't matter how many edits came before. New data goes at the end of
/// the lump and the header is pointed at it; nothing already there moves.</para>
///
/// <para>Not followed yet: collision that is drawn into one patch for a whole level (the Tavern), the monsters'
/// path grid (+0x38), and doors (world parts).</para>
/// </summary>
public static class BgdaWorldLayout
{
    /// <summary>What <see cref="Apply"/> changed.</summary>
    public sealed class Report
    {
        /// <summary>Elements whose bounds were moved with them.</summary>
        public int BoundsMoved { get; internal set; }

        /// <summary>Collision records moved or turned with their elements.</summary>
        public int RecordsMoved { get; internal set; }

        /// <summary>Collision records made for copies of elements that have one.</summary>
        public int RecordsAdded { get; internal set; }

        /// <summary>Collision records switched off because their element was deleted.</summary>
        public int RecordsSwitchedOff { get; internal set; }

        /// <summary>Cell lists rewritten.</summary>
        public int ListsRewritten { get; internal set; }

        /// <summary>True when the kd-tree was rebuilt.</summary>
        public bool TreeRebuilt { get; internal set; }

        /// <summary>
        /// Nodes of a kd-tree that wasn't rebuilt whose mark for water below was put right: a level an earlier
        /// WorldExplorer saved has none (<see cref="BgdaWorldTree.MarkWater"/>).
        /// </summary>
        public int TreeNodesMarked { get; internal set; }

        /// <summary>Squares of water joined to one beside them, counted by the side they share.</summary>
        public int WaterJoined { get; internal set; }

        /// <summary>Squares of water made for copies, each with a record of its own.</summary>
        public int WaterAdded { get; internal set; }

        /// <summary>Elements in the level that are pieces with their own collision record.</summary>
        public int ElementsWithCollision { get; internal set; }

        public bool Changed => BoundsMoved + RecordsMoved + RecordsAdded + RecordsSwitchedOff + ListsRewritten +
                               TreeNodesMarked > 0 || TreeRebuilt;
    }

    /// <summary>
    /// Returns <paramref name="world"/> with bounds, collision records, cell lists and kd-tree brought into line
    /// with its element array.
    /// </summary>
    /// <param name="original">The lump the elements were decoded from.</param>
    /// <param name="world">
    /// The lump with its element array already written (<see cref="WorldElementPatcher.Patch"/> or
    /// <see cref="WorldElementPatcher.Rebuild"/>): slot i holds <paramref name="elements"/>[i].
    /// </param>
    /// <param name="elements">The level's elements, in slot order.</param>
    /// <param name="report">What was changed.</param>
    public static byte[] Apply(byte[] original, byte[] world, IReadOnlyList<WorldElement> elements, out Report report)
    {
        report = new Report();
        var collision = Read(original);
        int originalCount = Get32(original, 0x00), originalArray = Get32(original, 0x24);
        int count = Get32(world, 0x00), array = Get32(world, 0x24);
        if (collision == null || count != elements.Count || array <= 0 ||
            array + (long)count * ElementSize > world.Length || originalArray <= 0 ||
            originalArray + (long)originalCount * ElementSize > original.Length)
        {
            return world;
        }

        world = (byte[])world.Clone();
        var owners = PairRecordsWithElements(original);          // record → original element
        var recordOf = new Dictionary<int, int>();               // original element → record
        for (var r = 0; r < owners.Length; r++)
            if (owners[r] >= 0) recordOf[owners[r]] = r;
        report.ElementsWithCollision = recordOf.Count;

        var records = collision.Records.Select(r => r.Copy(r.Index)).ToList();
        var claimed = new bool[records.Count];
        var touched = new HashSet<int>();           // records to write: the rest keep their bytes
        var boundsChanged = false;
        var needRecord = new List<(Record Source, Move Move)>();

        // ── Elements: bounds, and the records of pieces still in their own slot ──────────────────
        for (var slot = 0; slot < count; slot++)
        {
            var element = elements[slot];
            var source = element.SourceIndex;
            if (source < 0 || source >= originalCount) continue;
            var before = new RawElement(original, originalArray + source * ElementSize);
            var after = new RawElement(world, array + slot * ElementSize);
            var move = new Move(before, after, element.IsWater);
            var isOriginal = element.OriginalIndex == source;

            if (!move.IsNothing)
            {
                WriteBounds(world, array + slot * ElementSize, before, move);
                report.BoundsMoved++;
                boundsChanged = true;
            }

            if (!recordOf.TryGetValue(source, out var recordIndex)) continue;       // not a piece with collision
            if (element.IsDeleted)
            {
                // Deleted in the editor: its record is left unclaimed, to be reused or switched off below. But a
                // stock element with no mesh also reads as deleted (flag 0x800: a model from another archive, such as
                // the burnt forest's trees): one that has a record keeps it.
                var stockMeshless = isOriginal && before.VifLength == 0 && !collision.Records[recordIndex].IsOff;
                if (stockMeshless) claimed[recordIndex] = true;
                continue;
            }

            if (isOriginal)
            {
                claimed[recordIndex] = true;
                if (move.IsNothing) continue;
                records[recordIndex] = move.Carry(collision.Records[recordIndex], recordIndex);
                report.RecordsMoved++;
                touched.Add(recordIndex);
            }
            else
            {
                needRecord.Add((collision.Records[recordIndex], move));
            }
        }

        // ── Records nobody owns any more are free for copies; the rest are switched off ──────────
        var free = new Queue<int>();
        for (var r = 0; r < records.Count; r++)
        {
            if (owners[r] >= 0 && !claimed[r]) free.Enqueue(r);
        }

        foreach (var (source, move) in needRecord)
        {
            if (free.Count > 0)
            {
                var r = free.Dequeue();
                records[r] = move.Carry(source, r);
                records[r].Flags = (ushort)(records[r].Flags & ~FlagOff);
                touched.Add(r);
            }
            else
            {
                if (records.Count >= short.MaxValue) break;       // a cell list holds record numbers as i16
                touched.Add(records.Count);
                records.Add(move.Carry(source, records.Count));
            }

            report.RecordsAdded++;
        }

        var dead = new HashSet<int>();
        while (free.Count > 0)
        {
            var r = free.Dequeue();
            dead.Add(r);
            if (records[r].IsOff) continue;
            records[r].Flags |= FlagOff;
            report.RecordsSwitchedOff++;
            touched.Add(r);
        }

        var grown = new List<byte>();           // everything new, to go after the lump as it stands
        var end = (world.Length + 15) & ~15;

        int Append(byte[] data, int align)
        {
            while ((end + grown.Count) % align != 0) grown.Add(0);
            var at = end + grown.Count;
            grown.AddRange(data);
            return at;
        }

        // ── The record array ─────────────────────────────────────────────────────────────────────
        var recordArray = Get32(world, 0x20);
        if (records.Count == collision.Records.Count)
        {
            foreach (var r in touched) records[r].Write(world, recordArray + r * RecordSize);
        }
        else
        {
            // More records than before: the array moves to the end, the old records keeping their numbers
            // (doors name theirs by number).
            var bytes = new byte[records.Count * RecordSize];
            Buffer.BlockCopy(world, recordArray, bytes, 0, collision.Records.Count * RecordSize);
            foreach (var r in touched) records[r].Write(bytes, r * RecordSize);
            Put32(world, 0x20, Append(bytes, 16));
            Put32(world, 0x1C, records.Count);
        }

        // ── The cell lists: a record is in every cell its bounds touch (the stock levels' own rule) ──
        var table = Get32(world, 0x18);
        var cells = collision.Cols * collision.Rows;
        var lists = new List<int>[cells];
        for (var c = 0; c < cells; c++) lists[c] = new List<int>();
        foreach (var r in records)
        {
            if (dead.Contains(r.Index)) continue;
            int cx0 = CellOf(r.MinX, collision.CellX0, collision.Cols, true), cx1 = CellOf(r.MaxX, collision.CellX0, collision.Cols, false);
            int cy0 = CellOf(r.MinY, collision.CellY0, collision.Rows, true), cy1 = CellOf(r.MaxY, collision.CellY0, collision.Rows, false);
            for (var cy = cy0; cy <= cy1; cy++)
            for (var cx = cx0; cx <= cx1; cx++)
                lists[cy * collision.Cols + cx].Add(r.Index);
        }

        for (var c = 0; c < cells; c++)
        {
            if (lists[c].SequenceEqual(collision.CellLists[c])) continue;
            var bytes = new byte[lists[c].Count * 2 + 2];
            for (var k = 0; k < lists[c].Count; k++) Put16(bytes, k * 2, (short)lists[c][k]);
            Put16(bytes, lists[c].Count * 2, -1);
            Put32(world, table + c * 4, Append(bytes, 2));
            report.ListsRewritten++;
        }

        // ── The kd-tree: rebuilt whenever an element came, went or moved ─────────────────────────
        var setChanged = count != originalCount;
        for (var slot = 0; slot < count && !setChanged; slot++)
        {
            var e = elements[slot];
            setChanged = e.OriginalIndex != slot || e.SourceIndex != slot ||
                         (e.IsDeleted && (e.IsWater || Get32(original, originalArray + slot * ElementSize + 8) != 0));
        }

        if (boundsChanged || setChanged)
        {
            // Everything goes in the tree but the slots the editor has deleted, which the game then never
            // visits: water too, which the game finds through this tree. A stock element with no mesh that isn't water
            // reads as deleted but stays: that is a model from another archive (flag 0x800).
            var stockTree = new HashSet<int>(BgdaWorldTree.Describe(original).Elements);
            var drawn = Enumerable.Range(0, count).Where(i =>
                !elements[i].IsDeleted || (!elements[i].IsWater && elements[i].OriginalIndex == i && elements[i].SourceIndex == i &&
                                           stockTree.Contains(i) &&
                                           Get32(original, originalArray + i * ElementSize + 8) == 0)).ToList();
            if (drawn.Count > 0 && drawn.Count <= ushort.MaxValue)
            {
                // The tree is built from the bounds just written, so do it on the lump with them in place.
                var tree = BgdaWorldTree.Build(world, drawn);
                Put32(world, 0x04, Append(tree, 16));
                report.TreeRebuilt = true;
            }
        }

        if (!report.TreeRebuilt) report.TreeNodesMarked = BgdaWorldTree.MarkWater(world);

        // ── Water: who is beside whom ────────────────────────────────────────────────────────────
        var water = BgdaWater.WriteRecords(original, world, elements, Append);
        (report.WaterJoined, report.WaterAdded) = (water.Joined, water.Added);

        if (grown.Count == 0) return world;
        var result = new byte[end + grown.Count];
        Buffer.BlockCopy(world, 0, result, 0, world.Length);
        grown.CopyTo(result, end);
        return result;
    }

    /// <summary>
    /// The cell column or row a coordinate falls in, kept inside the table: the game clamps its own searches the
    /// same way, so a record beyond the table is found through the nearest edge cell. A lower bound exactly on a
    /// cell's edge also belongs to the cell before it, as in the stock levels.
    /// </summary>
    private static int CellOf(int value, int origin, int size, bool low)
    {
        var cell = (int)Math.Floor(value / (double)CellUnits) - origin;
        if (low && value % CellUnits == 0) cell--;
        return Math.Clamp(cell, 0, size - 1);
    }

    private static void WriteBounds(byte[] world, int offset, in RawElement before, in Move move)
    {
        var (minX, minY, maxX, maxY) = move.Box(before.MinX, before.MinY, before.MaxX, before.MaxY);
        PutFloat(world, offset + 0x0C, (float)minX);
        PutFloat(world, offset + 0x10, (float)minY);
        PutFloat(world, offset + 0x14, (float)(before.MinZ + move.Dz));
        PutFloat(world, offset + 0x18, (float)maxX);
        PutFloat(world, offset + 0x1C, (float)maxY);
        PutFloat(world, offset + 0x20, (float)(before.MaxZ + move.Dz));
    }

    /// <summary>
    /// How the world changes when an element goes from one placing to another. An element's vertex v is drawn at
    /// M·(v + position ÷ 4) in world units, so a world point w moves to Q·w + T with Q = M′·M⁻¹ and
    /// T = M′·(position′ − position) ÷ 4. A square of water isn't turned: its position is a place in the level.
    /// </summary>
    private readonly struct Move
    {
        private readonly Matrix2 _turn;
        private readonly bool _turned;
        public readonly double Tx, Ty, Dz;

        public Move(in RawElement before, in RawElement after, bool water)
        {
            _turned = !water && !before.SameTurn(after);
            var now = water ? Matrix2.Identity : after.Matrix();
            _turn = _turned ? now * before.Matrix().Inverse() : Matrix2.Identity;
            (Tx, Ty) = now.Apply((after.PosX - before.PosX) / 4.0, (after.PosY - before.PosY) / 4.0);
            Dz = (after.PosZ - before.PosZ) / 4.0;
        }

        public bool IsNothing => !_turned && Tx == 0 && Ty == 0 && Dz == 0;

        public (double X, double Y) Point(double x, double y)
        {
            var (qx, qy) = _turn.Apply(x, y);
            return (qx + Tx, qy + Ty);
        }

        /// <summary>The box round a moved box.</summary>
        public (double MinX, double MinY, double MaxX, double MaxY) Box(double minX, double minY, double maxX, double maxY)
        {
            if (!_turned) return (minX + Tx, minY + Ty, maxX + Tx, maxY + Ty);
            var a = Point(minX, minY);
            var b = Point(minX, maxY);
            var c = Point(maxX, minY);
            var d = Point(maxX, maxY);
            return (Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)), Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)),
                Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)), Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)));
        }

        /// <summary>A record moved and turned the same way, numbered <paramref name="index"/>.</summary>
        public Record Carry(Record source, int index)
        {
            var record = source.Copy(index);
            var (x, y) = Point(source.X, source.Y);
            record.X = Short(Math.Round(x));
            record.Y = Short(Math.Round(y));
            record.Z = Short(source.Z + Math.Round(Dz));
            if (!_turned)
            {
                // Slid, not turned: its bounds slide by exactly as much as its origin did.
                int dx = record.X - source.X, dy = record.Y - source.Y;
                record.MinX = Short(source.MinX + dx);
                record.MaxX = Short(source.MaxX + dx);
                record.MinY = Short(source.MinY + dy);
                record.MaxY = Short(source.MaxY + dy);
                return record;
            }

            // The patch's own turn: a rotation [c −s; s c], or mirrored [c s; s −c]. Either way c and s are the
            // first column.
            double c = source.Cos / 32767.0, s = source.Sin / 32767.0;
            var own = source.IsMirrored ? new Matrix2(c, s, s, -c) : new Matrix2(c, -s, s, c);
            var turned = _turn * own;
            record.Cos = Short(Math.Round(turned.A * 32767.0));
            record.Sin = Short(Math.Round(turned.C * 32767.0));
            record.Flags = (ushort)(turned.Det < 0 ? record.Flags | FlagMirrored : record.Flags & ~FlagMirrored);

            var (minX, minY, maxX, maxY) = Box(source.MinX, source.MinY, source.MaxX, source.MaxY);
            record.MinX = Short(FloorTo(minX, PatchUnits));
            record.MinY = Short(FloorTo(minY, PatchUnits));
            record.MaxX = Short(CeilTo(maxX, PatchUnits));
            record.MaxY = Short(CeilTo(maxY, PatchUnits));
            return record;
        }

        private static short Short(double value) => (short)Math.Clamp(value, short.MinValue, short.MaxValue);
    }
}
