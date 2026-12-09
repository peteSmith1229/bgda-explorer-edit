using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Where the heroes can walk in a Dark Alliance level, worked out from its collision map
/// (<see cref="BgdaCollisionMap"/>), and the places they can get into but not out of.
///
/// <para>A hero stands on the highest floor under its body (a circle of 12 units, here the 5 × 5 cells round it),
/// can't stand where a blocking cell is under its body, and can move to the next cell when the floor there is less
/// than a step (12 units) above it; it can always drop down. Starting from the hero start points (Player1 objects),
/// every cell they can walk or drop to is <see cref="Reachable"/>. A reachable cell from which no start point and no
/// exit (a PushTrigger) can be reached again is <see cref="Stuck"/>: a pit or ledge the heroes can fall into but
/// not climb out of.</para>
///
/// <para>This is the game's own rule on a 4-unit grid, so a gap narrower than a hero or a slope with steps of
/// nearly 12 can come out a little differently in the game.</para>
/// </summary>
public sealed class BgdaCollisionReach
{
    /// <summary>No hero can stand here (no floor, a wall, a blocking cell under the body).</summary>
    public const byte NotStandable = 0;

    /// <summary>A hero could stand here, but can't get here from a start point.</summary>
    public const byte Unreached = 1;

    /// <summary>The heroes can get here and back.</summary>
    public const byte Reachable = 2;

    /// <summary>The heroes can get here but then can't reach a start point or an exit again.</summary>
    public const byte Stuck = 3;

    /// <summary>Cells round a body's centre whose floor it stands on (a 12-unit circle on the 4-unit grid).</summary>
    public const int BodyCells = 2;

    /// <summary>A group of touching stuck cells.</summary>
    public sealed record Area(int Cells, int MinX, int MinY, int MaxX, int MaxY, int SampleX, int SampleY, int Floor, int Rim)
    {
        /// <summary>Square world units.</summary>
        public int SquareUnits => Cells * PatchUnits * PatchUnits;
    }

    public BgdaCollisionMap Map { get; }

    /// <summary>One of <see cref="NotStandable"/>, <see cref="Unreached"/>, <see cref="Reachable"/>, <see cref="Stuck"/> per cell.</summary>
    public byte[] State { get; }

    /// <summary>The height a hero stands at in each cell (<see cref="BgdaCollisionMap.Outside"/> where it can't).</summary>
    public short[] Stand { get; }

    /// <summary>The stuck areas, largest first.</summary>
    public IReadOnlyList<Area> StuckAreas { get; }

    public int ReachableCells { get; }
    public int StuckCells { get; }

    /// <summary>The start points that were on (or next to) a cell a hero can stand on.</summary>
    public int StartsUsed { get; }

    private BgdaCollisionReach(BgdaCollisionMap map, byte[] state, short[] stand, List<Area> areas, int reachable,
        int stuck, int starts)
    {
        Map = map;
        State = state;
        Stand = stand;
        StuckAreas = areas;
        ReachableCells = reachable;
        StuckCells = stuck;
        StartsUsed = starts;
    }

    /// <summary>
    /// Works out where the heroes can go from <paramref name="starts"/> (world x, y), counting <paramref name="exits"/>
    /// (and the starts) as ways out. Stuck areas smaller than <paramref name="smallest"/> cells are left out of
    /// <see cref="StuckAreas"/> (but still marked).
    /// </summary>
    public static BgdaCollisionReach Compute(BgdaCollisionMap map, IEnumerable<(double X, double Y)> starts,
        IEnumerable<(double X, double Y)> exits, int smallest = 6)
    {
        int w = map.Width, h = map.Height, n = w * h;
        var stand = StandHeights(map);
        var state = new byte[n];
        for (var i = 0; i < n; i++) state[i] = stand[i] == BgdaCollisionMap.Outside ? NotStandable : Unreached;

        // Forward: everywhere a hero can walk or drop to from a start.
        var forward = new bool[n];
        var queue = new Queue<int>();
        var startsUsed = 0;
        var startCells = new List<int>();
        foreach (var (x, y) in starts)
        {
            var c = Nearest(map, stand, x, y, 4);
            if (c < 0) continue;
            startsUsed++;
            startCells.Add(c);
            if (forward[c]) continue;
            forward[c] = true;
            queue.Enqueue(c);
        }

        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            int px = p % w, py = p / w;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int qx = px + dx, qy = py + dy;
                if (qx < 0 || qy < 0 || qx >= w || qy >= h) continue;
                var q = qy * w + qx;
                if (forward[q] || stand[q] == BgdaCollisionMap.Outside) continue;
                if (stand[q] - stand[p] >= StepHeight) continue;
                forward[q] = true;
                queue.Enqueue(q);
            }
        }

        // Backward: everywhere from which a start or an exit can be reached.
        var back = new bool[n];
        foreach (var c in startCells)
        {
            if (back[c]) continue;
            back[c] = true;
            queue.Enqueue(c);
        }

        foreach (var (x, y) in exits)
        {
            // An exit is a trigger the heroes walk into: any standable cell within its reach counts.
            var (cx, cy) = map.CellAt(x, y);
            for (var gy = cy - 6; gy <= cy + 6; gy++)
            for (var gx = cx - 6; gx <= cx + 6; gx++)
            {
                if (!map.Contains(gx, gy)) continue;
                var c = gy * w + gx;
                if (back[c] || stand[c] == BgdaCollisionMap.Outside) continue;
                back[c] = true;
                queue.Enqueue(c);
            }
        }

        while (queue.Count > 0)
        {
            var q = queue.Dequeue();
            int qx = q % w, qy = q / w;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int px = qx + dx, py = qy + dy;
                if (px < 0 || py < 0 || px >= w || py >= h) continue;
                var p = py * w + px;
                if (back[p] || stand[p] == BgdaCollisionMap.Outside) continue;
                if (stand[q] - stand[p] >= StepHeight) continue;     // p → q must be a move a hero can make
                back[p] = true;
                queue.Enqueue(p);
            }
        }

        int reachable = 0, stuck = 0;
        for (var i = 0; i < n; i++)
        {
            if (!forward[i]) continue;
            if (back[i])
            {
                state[i] = Reachable;
                reachable++;
            }
            else
            {
                state[i] = Stuck;
                stuck++;
            }
        }

        var areas = stuck == 0 ? new List<Area>() : StuckGroups(map, state, stand, smallest);
        return new BgdaCollisionReach(map, state, stand, areas, reachable, stuck, startsUsed);
    }

    /// <summary>
    /// The height a hero stands at in each cell: the highest floor under its body, or
    /// <see cref="BgdaCollisionMap.Outside"/> when there is no floor under it or a blocking cell is.
    /// </summary>
    public static short[] StandHeights(BgdaCollisionMap map)
    {
        int w = map.Width, h = map.Height, n = w * h, r = BodyCells;
        var heights = map.Heights;
        var row = new short[n];
        var blockRow = new short[n];
        for (var y = 0; y < h; y++)
        {
            var o = y * w;
            for (var x = 0; x < w; x++)
            {
                short best = BgdaCollisionMap.Outside, block = BgdaCollisionMap.NeverBlocks;
                for (int k = Math.Max(0, x - r), e = Math.Min(w - 1, x + r); k <= e; k++)
                {
                    var v = heights[o + k];
                    if (v > best) best = v;
                    var b = map.BlockedUpTo[o + k];
                    if (b > block) block = b;
                }

                row[o + x] = best;
                blockRow[o + x] = block;
            }
        }

        var stand = new short[n];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            short best = BgdaCollisionMap.Outside, block = BgdaCollisionMap.NeverBlocks;
            for (int k = Math.Max(0, y - r), e = Math.Min(h - 1, y + r); k <= e; k++)
            {
                var v = row[k * w + x];
                if (v > best) best = v;
                var b = blockRow[k * w + x];
                if (b > block) block = b;
            }

            // Hole and Outside are below every floor, so best is a floor only when one is under the body.
            stand[y * w + x] = best <= BgdaCollisionMap.Hole || block >= best ? BgdaCollisionMap.Outside : best;
        }

        return stand;
    }

    /// <summary>The cells of one of <see cref="StuckAreas"/>.</summary>
    public List<int> CellsOf(Area area)
    {
        var cells = new List<int>();
        int w = Map.Width, h = Map.Height;
        var start = area.SampleY * w + area.SampleX;
        if (State[start] != Stuck) return cells;
        var seen = new HashSet<int> { start };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            cells.Add(p);
            int px = p % w, py = p / w;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                int qx = px + dx, qy = py + dy;
                if (qx < 0 || qy < 0 || qx >= w || qy >= h) continue;
                var q = qy * w + qx;
                if (State[q] == Stuck && seen.Add(q)) queue.Enqueue(q);
            }
        }

        return cells;
    }

    /// <summary>
    /// <paramref name="cells"/> and every cell within <paramref name="by"/> cells of them: a stuck area grown by
    /// <see cref="BodyCells"/> takes in the low floor along its edges, which a hero's body hangs over.
    /// </summary>
    public static HashSet<int> Dilate(BgdaCollisionMap map, IEnumerable<int> cells, int by)
    {
        var result = new HashSet<int>();
        int w = map.Width, h = map.Height;
        foreach (var c in cells)
        {
            int cx = c % w, cy = c / w;
            for (var y = Math.Max(0, cy - by); y <= Math.Min(h - 1, cy + by); y++)
            for (var x = Math.Max(0, cx - by); x <= Math.Min(w - 1, cx + by); x++)
                result.Add(y * w + x);
        }

        return result;
    }

    /// <summary>The standable cell nearest a world position, within <paramref name="reach"/> cells, or -1.</summary>
    private static int Nearest(BgdaCollisionMap map, short[] stand, double x, double y, int reach)
    {
        var (cx, cy) = map.CellAt(x, y);
        var best = -1;
        var bestD = int.MaxValue;
        for (var gy = cy - reach; gy <= cy + reach; gy++)
        for (var gx = cx - reach; gx <= cx + reach; gx++)
        {
            if (!map.Contains(gx, gy)) continue;
            var i = map.IndexOf(gx, gy);
            if (stand[i] == BgdaCollisionMap.Outside) continue;
            var d = (gx - cx) * (gx - cx) + (gy - cy) * (gy - cy);
            if (d >= bestD) continue;
            bestD = d;
            best = i;
        }

        return best;
    }

    private static List<Area> StuckGroups(BgdaCollisionMap map, byte[] state, short[] stand, int smallest)
    {
        int w = map.Width, h = map.Height;
        var seen = new bool[state.Length];
        var areas = new List<Area>();
        var queue = new Queue<int>();
        for (var s = 0; s < state.Length; s++)
        {
            if (state[s] != Stuck || seen[s]) continue;
            seen[s] = true;
            queue.Enqueue(s);
            int count = 0, minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            var floors = new Dictionary<int, int>();
            var rims = new Dictionary<int, int>();
            var cells = new List<int>();
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                int px = p % w, py = p / w;
                count++;
                cells.Add(p);
                minX = Math.Min(minX, px);
                minY = Math.Min(minY, py);
                maxX = Math.Max(maxX, px);
                maxY = Math.Max(maxY, py);
                floors[stand[p]] = floors.GetValueOrDefault(stand[p]) + 1;
                for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    int qx = px + dx, qy = py + dy;
                    if (qx < 0 || qy < 0 || qx >= w || qy >= h) continue;
                    var q = qy * w + qx;
                    if (state[q] == Reachable) rims[stand[q]] = rims.GetValueOrDefault(stand[q]) + 1;
                    if (state[q] != Stuck || seen[q]) continue;
                    seen[q] = true;
                    queue.Enqueue(q);
                }
            }

            if (count < smallest) continue;
            var floor = floors.OrderByDescending(f => f.Value).ThenBy(f => f.Key).First().Key;
            var rim = rims.Count == 0 ? floor : rims.OrderByDescending(f => f.Value).ThenBy(f => f.Key).First().Key;
            // A cell of the area near its middle, for "show me".
            int mx = (minX + maxX) / 2, my = (minY + maxY) / 2, sample = s, best = int.MaxValue;
            foreach (var i in cells)
            {
                int x = i % w, y = i / w;
                var d = (x - mx) * (x - mx) + (y - my) * (y - my);
                if (d >= best) continue;
                best = d;
                sample = i;
            }

            areas.Add(new Area(count, minX, minY, maxX, maxY, sample % w, sample / w, floor, rim));
        }

        return areas.OrderByDescending(a => a.Cells).ToList();
    }
}
