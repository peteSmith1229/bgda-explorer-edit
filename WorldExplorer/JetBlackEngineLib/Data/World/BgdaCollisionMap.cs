using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// A Dark Alliance level's collision seen from above: every collision record laid into one grid of 4-unit cells,
/// the highest floor winning, which is what the game's own floor and movement tests come to (a cell a step or more
/// above a body stops it, so overlapping records act as one height map).
///
/// <para>Cells hold world heights. A cell no record covers is <see cref="Outside"/>; one whose records all say "no
/// floor here" (patch height -2000) is <see cref="Hole"/>. A cell can also block bodies whatever its height, by the
/// low 2 bits of its patch cell: the first stops everyone (heroes move with mask 1: FUN_0010b7e8, FUN_00148c20), the
/// second monsters only (they move with mask 3: FUN_0011b7f0). Always when the record has flag 4, and otherwise only
/// below the record's highest point. Arrows, spells and lines of sight go by height alone, so water and railings that
/// block at a low height can be shot over.</para>
/// </summary>
public sealed class BgdaCollisionMap
{
    /// <summary>A cell no collision record covers.</summary>
    public const short Outside = short.MinValue;

    /// <summary>A cell whose records have no floor there.</summary>
    public const short Hole = short.MinValue + 1;

    /// <summary>A patch cell's height meaning "no floor in this record here".</summary>
    public const int NoFloor = -2000;

    /// <summary>The cell flag that stops everyone: heroes, monsters, pushed crates and falling loot.</summary>
    public const int BlockEveryone = 1;

    /// <summary>The cell flag that stops monsters and lets heroes through.</summary>
    public const int BlockMonsters = 2;

    /// <summary>Both: a cell with either stops monsters.</summary>
    public const int BlockFlags = BlockEveryone | BlockMonsters;

    /// <summary>Record flag: the movement test always looks at the record's cells (so its flags always block).</summary>
    public const ushort FlagAlwaysTested = 4;

    /// <summary><see cref="BlockedUpTo"/> of a cell that never blocks.</summary>
    public const short NeverBlocks = short.MinValue;

    /// <summary><see cref="BlockedUpTo"/> of a cell that blocks at any height.</summary>
    public const short AlwaysBlocks = short.MaxValue;

    /// <summary>The collision the map was made from.</summary>
    public BgdaWorldCollision Collision { get; }

    /// <summary>The record patches as they were before any collision edit (by record), for <see cref="Hit.BasePatch"/>.</summary>
    private readonly int[] _basePatches;

    /// <summary>World position of cell (0, 0)'s corner.</summary>
    public int OriginX { get; }

    public int OriginY { get; }

    /// <summary>Cells across (x) and down (y).</summary>
    public int Width { get; }

    public int Height { get; }

    /// <summary>The top floor's world height in each cell (row by row), or <see cref="Outside"/> / <see cref="Hole"/>.</summary>
    public short[] Heights { get; }

    /// <summary>The flags (low 4 bits) of the top floor's patch cell.</summary>
    public byte[] Flags { get; }

    /// <summary>The record whose floor is on top, or -1.</summary>
    public short[] Top { get; }

    /// <summary>The highest hero a cell's flags stop (<see cref="NeverBlocks"/> / <see cref="AlwaysBlocks"/>).</summary>
    public short[] BlockedUpTo { get; }

    /// <summary>The highest monster a cell's flags stop: never less than <see cref="BlockedUpTo"/>.</summary>
    public short[] MonstersBlockedUpTo { get; }

    /// <summary>How many records use each patch (by patch offset).</summary>
    public IReadOnlyDictionary<int, int> PatchUsers { get; }

    /// <summary>The records of the level's doors (world parts), which the game switches off while they are open.</summary>
    public IReadOnlySet<int> DoorRecords { get; }

    /// <summary>True when the doors' records were left out (every door open).</summary>
    public bool DoorsOpen { get; }

    /// <summary>The records left out as open doors.</summary>
    public IReadOnlySet<int> OpenRecords { get; }

    private BgdaCollisionMap(BgdaWorldCollision collision, int[] basePatches, IReadOnlySet<int> doors,
        IReadOnlySet<int> open, int x0, int y0, int width, int height)
    {
        Collision = collision;
        DoorRecords = doors;
        OpenRecords = open;
        DoorsOpen = open.Count > 0;
        _basePatches = basePatches;
        OriginX = x0;
        OriginY = y0;
        Width = width;
        Height = height;
        Heights = new short[width * height];
        Flags = new byte[width * height];
        Top = new short[width * height];
        BlockedUpTo = new short[width * height];
        MonstersBlockedUpTo = new short[width * height];
        Array.Fill(Heights, Outside);
        Array.Fill(Top, (short)-1);
        Array.Fill(BlockedUpTo, NeverBlocks);
        Array.Fill(MonstersBlockedUpTo, NeverBlocks);
        PatchUsers = collision.Records.GroupBy(r => r.PatchOffset).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>
    /// Lays out a world's collision, or returns null when the lump has none. <paramref name="baseWorld"/> is the same
    /// level before its collision edits (where an edited record still has its own patch), when there are any. With
    /// <paramref name="openDoors"/> the doors' records are left out, as when every door is open: the world parts with
    /// one of <paramref name="doorObjects"/> (the door objects' positions) on them, or every world part when that is
    /// null. (A world part isn't always a door: Thieves 2 has 89 others.)
    /// </summary>
    public static BgdaCollisionMap? Build(byte[] world, byte[]? baseWorld = null, bool openDoors = false,
        IEnumerable<(double X, double Y)>? doorObjects = null)
    {
        var collision = Read(world);
        if (collision == null) return null;
        var doors = DoorRecordsOf(world);
        var open = new HashSet<int>();
        if (openDoors)
        {
            var at = doorObjects?.ToList();
            foreach (var d in doors)
            {
                if (d < 0 || d >= collision.Records.Count) continue;
                var r = collision.Records[d];
                if (at == null || at.Any(p => p.X >= r.MinX - 24 && p.X <= r.MaxX + 24 && p.Y >= r.MinY - 24 && p.Y <= r.MaxY + 24))
                    open.Add(d);
            }
        }

        var live = collision.Records.Where(r => !r.IsOff && !open.Contains(r.Index)).ToList();
        if (live.Count == 0) return null;

        var basePatches = collision.Records.Select(r => r.PatchOffset).ToArray();
        if (baseWorld != null && Read(baseWorld) is { } before)
        {
            for (var i = 0; i < basePatches.Length && i < before.Records.Count; i++)
                basePatches[i] = before.Records[i].PatchOffset;
        }

        int x0 = FloorTo(live.Min(r => r.MinX), PatchUnits), y0 = FloorTo(live.Min(r => r.MinY), PatchUnits);
        var width = (live.Max(r => r.MaxX) - x0) / PatchUnits + 1;
        var height = (live.Max(r => r.MaxY) - y0) / PatchUnits + 1;
        if ((long)width * height > 16_000_000) return null;

        var map = new BgdaCollisionMap(collision, basePatches, doors, open, x0, y0, width, height);
        foreach (var r in live) map.Lay(r);
        return map;
    }

    /// <summary>The collision records of a world's parts (+0x50 count, +0x54 array of 0x18 bytes, record at +0x12).</summary>
    public static HashSet<int> DoorRecordsOf(byte[] world)
    {
        var doors = new HashSet<int>();
        if (world.Length < 0x58) return doors;
        int parts = Get32(world, 0x50), array = Get32(world, 0x54);
        if (parts <= 0 || array <= 0 || array + (long)parts * 0x18 > world.Length) return doors;
        for (var k = 0; k < parts; k++) doors.Add(Get16(world, array + k * 0x18 + 0x12));
        return doors;
    }

    private void Lay(Record r)
    {
        var p = Collision.Patches[r.PatchOffset];
        var empty = p.Max == -32000;
        int gx0 = Math.Max(0, (r.MinX - OriginX) / PatchUnits), gx1 = Math.Min(Width - 1, (r.MaxX - OriginX) / PatchUnits);
        int gy0 = Math.Max(0, (r.MinY - OriginY) / PatchUnits), gy1 = Math.Min(Height - 1, (r.MaxY - OriginY) / PatchUnits);
        var always = (r.Flags & FlagAlwaysTested) != 0;
        var blocksUpTo = always ? AlwaysBlocks : (short)Math.Clamp(p.Max + r.Z - StepHeight, short.MinValue + 2, short.MaxValue - 1);
        for (var gy = gy0; gy <= gy1; gy++)
        for (var gx = gx0; gx <= gx1; gx++)
        {
            if (!PatchCell(r, p, gx, gy, out var col, out var row)) continue;
            var cell = p.Cells[row * p.Width + col];
            var i = gy * Width + gx;
            var h = cell >> 4;
            if ((cell & BlockFlags) != 0 && (always || !empty))
            {
                if (blocksUpTo > MonstersBlockedUpTo[i]) MonstersBlockedUpTo[i] = blocksUpTo;
                if ((cell & BlockEveryone) != 0 && blocksUpTo > BlockedUpTo[i]) BlockedUpTo[i] = blocksUpTo;
            }

            if (h == NoFloor)
            {
                if (Heights[i] != Outside) continue;
                Heights[i] = Hole;
                Top[i] = (short)r.Index;
                Flags[i] = (byte)(cell & 0xF);
                continue;
            }

            var world = (short)Math.Clamp(h + r.Z, Hole + 1, short.MaxValue);
            if (world <= Heights[i]) continue;
            Heights[i] = world;
            Top[i] = (short)r.Index;
            Flags[i] = (byte)(cell & 0xF);
        }
    }

    /// <summary>The patch cell of record <paramref name="r"/> under grid cell (gx, gy)'s centre, if it has one there.</summary>
    private bool PatchCell(Record r, Patch p, int gx, int gy, out int col, out int row)
    {
        var (lx, ly) = r.ToLocal(OriginX + gx * PatchUnits + 2.0 - r.X, OriginY + gy * PatchUnits + 2.0 - r.Y);
        col = (int)Math.Floor(lx * 0.25) - p.X0;
        row = (int)Math.Floor(ly * 0.25) - p.Y0;
        return col >= 0 && col < p.Width && row >= 0 && row < p.Height;
    }

    // ── Cells and positions ──────────────────────────────────────────────────────────────────────

    public int IndexOf(int gx, int gy) => gy * Width + gx;

    public bool Contains(int gx, int gy) => gx >= 0 && gy >= 0 && gx < Width && gy < Height;

    /// <summary>The cell a world position is in (it may be outside the map).</summary>
    public (int X, int Y) CellAt(double x, double y) =>
        ((int)Math.Floor((x - OriginX) / PatchUnits), (int)Math.Floor((y - OriginY) / PatchUnits));

    /// <summary>The world position of a cell's centre.</summary>
    public (double X, double Y) CentreOf(int gx, int gy) =>
        (OriginX + gx * PatchUnits + 2.0, OriginY + gy * PatchUnits + 2.0);

    /// <summary>True when a cell has a floor (not <see cref="Outside"/> or <see cref="Hole"/>).</summary>
    public bool HasFloor(int i) => Heights[i] > Hole;

    /// <summary>True when the cell's flags stop everyone standing on its floor, heroes included.</summary>
    public bool Blocks(int i) => Stops(BlockedUpTo[i], i);

    /// <summary>True when the cell's flags stop a monster standing on its floor and let a hero through.</summary>
    public bool BlocksMonstersOnly(int i) => Stops(MonstersBlockedUpTo[i], i) && !Blocks(i);

    private bool Stops(short upTo, int i) => upTo != NeverBlocks && (!HasFloor(i) || upTo >= Heights[i]);

    /// <summary>One record's patch cell under a map cell.</summary>
    public readonly record struct Hit(int Record, int Col, int Row, short Cell, int Z, int BasePatch, bool IsTop)
    {
        /// <summary>The cell's height in its record's patch (-2000: no floor).</summary>
        public int LocalHeight => Cell >> 4;

        public bool HasFloor => LocalHeight != NoFloor;

        /// <summary>The floor's world height.</summary>
        public int WorldHeight => LocalHeight + Z;
    }

    /// <summary>Every record (not switched off) with a patch cell under map cell (gx, gy).</summary>
    public List<Hit> HitsAt(int gx, int gy)
    {
        var hits = new List<Hit>();
        if (!Contains(gx, gy)) return hits;
        var (cx, cy) = CentreOf(gx, gy);
        var top = Top[IndexOf(gx, gy)];
        foreach (var r in Collision.Gather(cx - 1, cy - 1, cx + 1, cy + 1))
        {
            if (OpenRecords.Contains(r.Index)) continue;
            var p = Collision.Patches[r.PatchOffset];
            if (!PatchCell(r, p, gx, gy, out var col, out var row)) continue;
            var basePatch = r.Index < _basePatches.Length ? _basePatches[r.Index] : r.PatchOffset;
            hits.Add(new Hit(r.Index, col, row, p.Cells[row * p.Width + col], r.Z, basePatch, r.Index == top));
        }

        return hits;
    }

    /// <summary>How many records share the patch record <paramref name="record"/> had before collision edits.</summary>
    public int SharedBy(int record)
    {
        if (record < 0 || record >= _basePatches.Length) return 0;
        var basePatch = _basePatches[record];
        return _basePatches.Count(p => p == basePatch);
    }

    /// <summary>The level's typical floor heights (the 5th and 95th percentiles), for colouring a map.</summary>
    public (int Low, int High) TypicalHeights()
    {
        var counts = new SortedDictionary<int, int>();
        var total = 0;
        foreach (var h in Heights)
        {
            if (h <= Hole) continue;
            counts[h] = counts.GetValueOrDefault(h) + 1;
            total++;
        }

        if (total == 0) return (0, 1);
        int low = counts.Keys.First(), high = counts.Keys.Last(), seen = 0;
        var lowSet = false;
        foreach (var (h, n) in counts)
        {
            seen += n;
            if (!lowSet && seen >= total * 0.05)
            {
                low = h;
                lowSet = true;
            }

            if (seen >= total * 0.95)
            {
                high = h;
                break;
            }
        }

        return high > low ? (low, high) : (low, low + 1);
    }
}
