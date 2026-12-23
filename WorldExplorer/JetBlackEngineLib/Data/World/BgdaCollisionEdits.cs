using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Changes to a Dark Alliance level's collision heights and block flags: patch cells given new values, kept by
/// collision record and the cell's column and row in that record's patch, so they follow the record wherever its
/// element is moved.
///
/// <para>Most patches are shared: every copy of a dungeon piece uses the same one (one patch in the stock levels is
/// used by 1,779 records). So when <see cref="Apply"/> changes a cell of a record whose patch other records use too,
/// that record gets its own copy of the patch, put at the end of the lump, and only that copy changes. A patch only
/// one record uses is changed where it is. Either way the patch's lowest and highest floor (+0x10, +0x12, which the
/// game's floor and movement tests read first) are worked out again.</para>
/// </summary>
public sealed class BgdaCollisionEdits
{
    /// <summary>The highest height a patch cell can hold (12 bits, signed).</summary>
    public const int MaxLocalHeight = 2047;

    /// <summary>The lowest real floor a patch cell can hold (-2000 means no floor).</summary>
    public const int MinLocalHeight = -1999;

    private readonly Dictionary<(int Record, int Col, int Row), short> _cells;
    private readonly Dictionary<int, int> _basePatch;
    private readonly Dictionary<int, ushort> _recordFlags;

    public BgdaCollisionEdits()
    {
        _cells = new Dictionary<(int, int, int), short>();
        _basePatch = new Dictionary<int, int>();
        _recordFlags = new Dictionary<int, ushort>();
    }

    private BgdaCollisionEdits(BgdaCollisionEdits other)
    {
        _cells = new Dictionary<(int, int, int), short>(other._cells);
        _basePatch = new Dictionary<int, int>(other._basePatch);
        _recordFlags = new Dictionary<int, ushort>(other._recordFlags);
    }

    /// <summary>A copy that later changes to either don't reach the other (for undo).</summary>
    public BgdaCollisionEdits Clone() => new(this);

    public bool Any => _cells.Count > 0 || _recordFlags.Count > 0;

    /// <summary>How many patch cells have been given a value.</summary>
    public int CellCount => _cells.Count;

    /// <summary>The records with edits.</summary>
    public IEnumerable<int> Records => _basePatch.Keys;

    /// <summary>
    /// Gives a record's patch cell a new value (height &lt;&lt; 4 | flags). <paramref name="basePatch"/> is the patch the
    /// record has before collision edits: edits only go back on a record with that patch, so they never land on
    /// another piece that took the record's number.
    /// </summary>
    public void SetCell(int record, int basePatch, int col, int row, short cell)
    {
        _cells[(record, col, row)] = cell;
        _basePatch[record] = basePatch;
    }

    /// <summary>Flags (such as <see cref="BgdaCollisionMap.FlagAlwaysTested"/>) to add to a record.</summary>
    public void AddRecordFlags(int record, int basePatch, ushort flags)
    {
        _recordFlags[record] = (ushort)(_recordFlags.GetValueOrDefault(record) | flags);
        _basePatch[record] = basePatch;
    }

    /// <summary>The value given to a record's patch cell, if any.</summary>
    public short? CellOf(int record, int col, int row) =>
        _cells.TryGetValue((record, col, row), out var v) ? v : null;

    /// <summary>A patch cell value: a height in the record's own terms (clamped) and 4 block flags.</summary>
    public static short MakeCell(int localHeight, int flags) =>
        (short)((Math.Clamp(localHeight, MinLocalHeight, MaxLocalHeight) << 4) | (flags & 0xF));

    /// <summary>What <see cref="Apply"/> did.</summary>
    public sealed class Report
    {
        public int CellsChanged { get; internal set; }
        public int RecordsChanged { get; internal set; }

        /// <summary>Records that were given their own copy of a shared patch.</summary>
        public int PatchesCopied { get; internal set; }

        /// <summary>Bytes added to the lump for those copies.</summary>
        public int BytesAdded { get; internal set; }

        /// <summary>Records whose edits weren't applied (no longer there, switched off, or a different piece now).</summary>
        public int RecordsSkipped { get; internal set; }
    }

    /// <summary>
    /// The lump with these edits in it (a new array when anything is added; <paramref name="world"/> itself is changed
    /// in place otherwise, so pass a copy you don't need). Unchanged when the lump has no collision.
    /// </summary>
    public byte[] Apply(byte[] world, out Report report)
    {
        report = new Report();
        if (!Any) return world;
        var collision = Read(world);
        if (collision == null) return world;

        var users = collision.Records.GroupBy(r => r.PatchOffset).ToDictionary(g => g.Key, g => g.Count());
        var byRecord = new Dictionary<int, List<(int Col, int Row, short Value)>>();
        foreach (var ((rec, col, row), value) in _cells)
        {
            if (!byRecord.TryGetValue(rec, out var list)) byRecord[rec] = list = new List<(int, int, short)>();
            list.Add((col, row, value));
        }

        var recordArray = Get32(world, 0x20);
        var grown = new List<byte>();
        var end = (world.Length + 15) & ~15;

        foreach (var (record, basePatch) in _basePatch.OrderBy(k => k.Key))
        {
            if (record < 0 || record >= collision.Records.Count)
            {
                report.RecordsSkipped++;
                continue;
            }

            var r = collision.Records[record];
            if (r.PatchOffset != basePatch || r.IsOff)
            {
                report.RecordsSkipped++;
                continue;
            }

            var patch = collision.Patches[r.PatchOffset];
            var cells = (short[])patch.Cells.Clone();
            var changed = 0;
            foreach (var (col, row, value) in byRecord.GetValueOrDefault(record) ?? new List<(int, int, short)>())
            {
                if (col < 0 || row < 0 || col >= patch.Width || row >= patch.Height) continue;
                if (cells[row * patch.Width + col] == value) continue;
                cells[row * patch.Width + col] = value;
                changed++;
            }

            var addFlags = _recordFlags.GetValueOrDefault(record);
            var flagsChange = (r.Flags | addFlags) != r.Flags;
            if (changed == 0 && !flagsChange) continue;
            report.RecordsChanged++;
            report.CellsChanged += changed;

            if (flagsChange)
                Put16(world, recordArray + record * RecordSize + 0x10, (short)(r.Flags | addFlags));
            if (changed == 0) continue;

            var (min, max) = Range(cells);
            if (users[r.PatchOffset] <= 1)
            {
                // This record's own patch: change it where it is.
                Put16(world, patch.Offset + 0x10, min);
                Put16(world, patch.Offset + 0x12, max);
                Buffer.BlockCopy(cells, 0, world, patch.CellsOffset, cells.Length * 2);
                continue;
            }

            // A shared patch: this record gets a copy of its own.
            var bytes = new byte[0x14 + cells.Length * 2];
            Buffer.BlockCopy(world, patch.Offset, bytes, 0, 0x10);
            Put16(bytes, 0x10, min);
            Put16(bytes, 0x12, max);
            Buffer.BlockCopy(cells, 0, bytes, 0x14, cells.Length * 2);
            while ((end + grown.Count) % 16 != 0) grown.Add(0);
            var at = end + grown.Count;
            grown.AddRange(bytes);
            Put32(world, recordArray + record * RecordSize + 0x0C, at);
            report.PatchesCopied++;
        }

        if (grown.Count == 0) return world;
        var result = new byte[end + grown.Count];
        Buffer.BlockCopy(world, 0, result, 0, world.Length);
        grown.CopyTo(result, end);
        report.BytesAdded = result.Length - world.Length;
        return result;
    }

    /// <summary>
    /// Changes the floor or the block flags under some cells of <paramref name="map"/> (indices into its grid), which
    /// shows the level with these edits in. Returns how many of the cells it changed; a cell no collision record
    /// covers can't be changed.
    /// </summary>
    /// <param name="amount">Units to raise or lower by, or the world height to set or raise to.</param>
    public int Change(BgdaCollisionMap map, IEnumerable<int> cells, BgdaCollisionChange change, int amount)
    {
        var done = 0;
        foreach (var i in cells)
        {
            var hits = map.HitsAt(i % map.Width, i / map.Width);
            if (hits.Count == 0) continue;
            if (change is BgdaCollisionChange.Block or BgdaCollisionChange.Unblock)
            {
                if (Flag(hits, change == BgdaCollisionChange.Block)) done++;
                continue;
            }

            var floors = hits.Where(h => h.HasFloor).ToList();
            var top = floors.Count == 0
                ? (hits.Any(h => h.IsTop) ? hits.First(h => h.IsTop) : hits[0])
                : floors.OrderByDescending(h => h.WorldHeight).ThenByDescending(h => h.IsTop).First();
            var current = floors.Count == 0 ? (int?)null : top.WorldHeight;
            int target;
            switch (change)
            {
                case BgdaCollisionChange.Raise:
                    if (current == null) continue;
                    target = current.Value + amount;
                    break;
                case BgdaCollisionChange.Lower:
                    if (current == null) continue;
                    target = current.Value - amount;
                    break;
                case BgdaCollisionChange.RaiseTo:
                    if (current != null && current.Value >= amount) continue;
                    target = amount;
                    break;
                default:
                    target = amount;
                    break;
            }

            var any = false;
            foreach (var h in hits)
            {
                // The top floor goes to the target; any other floor above it comes down to it, or it would show.
                if (!h.Equals(top) && (!h.HasFloor || h.WorldHeight <= target)) continue;
                var cell = MakeCell(target - h.Z, h.Cell & 0xF);
                if (cell == h.Cell) continue;
                SetCell(h.Record, h.BasePatch, h.Col, h.Row, cell);
                any = true;
            }

            if (any) done++;
        }

        return done;
    }

    /// <summary>Sets the flag that stops everyone in one map cell, or clears every blocking flag of the cells under it.</summary>
    private bool Flag(List<BgdaCollisionMap.Hit> hits, bool block)
    {
        if (block)
        {
            // One record's cell is enough: the top one, which the record then always tests.
            var h = hits.FirstOrDefault(x => x.IsTop);
            if (!h.IsTop) h = hits[0];
            if ((h.Cell & BgdaCollisionMap.BlockEveryone) != 0) return false;       // one that stops monsters only is made to stop heroes too
            SetCell(h.Record, h.BasePatch, h.Col, h.Row, (short)(h.Cell | BgdaCollisionMap.BlockEveryone));
            AddRecordFlags(h.Record, h.BasePatch, BgdaCollisionMap.FlagAlwaysTested);
            return true;
        }

        var any = false;
        foreach (var h in hits)
        {
            if ((h.Cell & BgdaCollisionMap.BlockFlags) == 0) continue;
            SetCell(h.Record, h.BasePatch, h.Col, h.Row, (short)(h.Cell & ~BgdaCollisionMap.BlockFlags));
            any = true;
        }

        return any;
    }

    /// <summary>A patch's lowest and highest floor, leaving out "no floor" cells (32000, -32000 when it has none).</summary>
    public static (short Min, short Max) Range(short[] cells)
    {
        int min = 32000, max = -32000;
        foreach (var c in cells)
        {
            var h = c >> 4;
            if (h == BgdaCollisionMap.NoFloor) continue;
            if (h < min) min = h;
            if (h > max) max = h;
        }

        return ((short)min, (short)max);
    }
}

/// <summary>A change <see cref="BgdaCollisionEdits.Change"/> makes to the cells it is given.</summary>
public enum BgdaCollisionChange
{
    /// <summary>The floor goes up by an amount.</summary>
    Raise,

    /// <summary>The floor goes down by an amount.</summary>
    Lower,

    /// <summary>The floor is set to a height.</summary>
    SetTo,

    /// <summary>A floor lower than a height comes up to it (filling a pit); higher floors stay.</summary>
    RaiseTo,

    /// <summary>The cells stop the heroes and monsters whatever their height.</summary>
    Block,

    /// <summary>The cells no longer stop anyone by their flags (their height still can).</summary>
    Unblock,
}
