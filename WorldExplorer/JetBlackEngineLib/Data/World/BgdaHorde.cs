using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Where to put a number of monsters in a Dark Alliance level (WorldExplorer's Add monsters, from the tool that placed
/// the monsters of Lortimer's quest): on floor the heroes can walk to (<see cref="BgdaCollisionReach"/>), away from
/// walls, in groups at the open places of the level (the cells farthest from any wall) or in cells picked on the
/// collision map, none near the heroes' start points, each a little above the floor and facing the nearest start.
/// </summary>
public static class BgdaHorde
{
    /// <summary>A monster's place: world x, y and z, and the way it faces in degrees (0 is +x, counter-clockwise).</summary>
    public readonly record struct Spot(float X, float Y, float Z, double Facing);

    /// <summary>What to place and where.</summary>
    public sealed class Request
    {
        /// <summary>How many monsters.</summary>
        public int Count { get; init; } = 6;

        /// <summary>Monsters to a group, when spreading them over the level.</summary>
        public int GroupSize { get; init; } = 4;

        /// <summary>Map cells to put them in, or null to spread them over the floor the heroes can reach.</summary>
        public IReadOnlyCollection<int>? Cells { get; init; }

        /// <summary>Places to keep away from (the heroes' start points), world x and y.</summary>
        public IReadOnlyList<(double X, double Y)> Avoid { get; init; } = Array.Empty<(double, double)>();

        /// <summary>How far (world units) to keep from <see cref="Avoid"/>.</summary>
        public double AvoidRadius { get; init; } = 280;

        /// <summary>World units between two monsters, at least.</summary>
        public double Spacing { get; init; } = 32;

        /// <summary>Cells (4 units) between a monster and the edge of the floor the heroes can stand on, at least.</summary>
        public int Clearance { get; init; } = 3;

        /// <summary>How high above the floor a monster is made (it drops onto it).</summary>
        public float Lift { get; init; } = 2;

        public int Seed { get; init; } = 1229;
    }

    /// <summary>The places found (fewer than asked for when there isn't room) and why any are missing.</summary>
    public sealed record Result(IReadOnlyList<Spot> Spots, int Groups, string? Shortfall);

    public static Result Place(BgdaCollisionReach reach, Request request)
    {
        var map = reach.Map;
        var count = Math.Max(0, request.Count);
        if (count == 0) return new Result(Array.Empty<Spot>(), 0, null);
        var rnd = new Random(request.Seed);
        var clearance = Clearance(reach);

        bool Allowed(int i, int minClearance)
        {
            if (clearance[i] < minClearance || !map.HasFloor(i)) return false;
            if (request.Avoid.Count == 0) return true;
            var (x, y) = map.CentreOf(i % map.Width, i / map.Width);
            return request.Avoid.All(a => Hypot(x - a.X, y - a.Y) >= request.AvoidRadius);
        }

        var spots = new List<Spot>();
        int groups;
        if (request.Cells != null)
        {
            // In the picked cells: anywhere in them, spaced out.
            var cells = request.Cells.Where(i => i >= 0 && i < clearance.Length).ToList();
            var candidates = cells.Where(i => Allowed(i, request.Clearance)).ToList();
            if (candidates.Count == 0) candidates = cells.Where(i => Allowed(i, 1)).ToList();
            Scatter(map, reach, candidates, count, request, rnd, spots);
            groups = spots.Count > 0 ? 1 : 0;
        }
        else
        {
            // Over the level: groups at its open places, the cells farthest from any wall, well apart.
            var wanted = (count + Math.Max(1, request.GroupSize) - 1) / Math.Max(1, request.GroupSize);
            var centres = Peaks(map, clearance, wanted, request, Allowed);
            groups = centres.Count;
            for (var g = 0; g < centres.Count; g++)
            {
                var size = count / centres.Count + (g < count % centres.Count ? 1 : 0);
                var (cx, cy) = map.CentreOf(centres[g] % map.Width, centres[g] / map.Width);
                var radius = 40 + 22 * size;
                var near = new List<int>();
                var (gx0, gy0) = map.CellAt(cx - radius, cy - radius);
                var (gx1, gy1) = map.CellAt(cx + radius, cy + radius);
                for (var gy = Math.Max(0, gy0); gy <= Math.Min(map.Height - 1, gy1); gy++)
                for (var gx = Math.Max(0, gx0); gx <= Math.Min(map.Width - 1, gx1); gx++)
                {
                    var i = map.IndexOf(gx, gy);
                    var (x, y) = map.CentreOf(gx, gy);
                    if (Hypot(x - cx, y - cy) <= radius && Allowed(i, request.Clearance)) near.Add(i);
                }

                Scatter(map, reach, near, size, request, rnd, spots);
            }
        }

        string? shortfall = null;
        if (spots.Count < count)
        {
            shortfall = reach.StartsUsed == 0
                ? "the level has no hero start point, so there's no floor known to be reachable"
                : request.Cells != null
                    ? "the picked cells don't have room for more on floor the heroes can reach, away from walls" +
                      (request.Avoid.Count > 0 ? " and start points" : "")
                    : "the level doesn't have room for more on floor the heroes can reach, away from walls" +
                      (request.Avoid.Count > 0 ? " and start points" : "");
        }

        return new Result(spots, groups, shortfall);
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> monsters at random among <paramref name="cells"/>, each at least
    /// <see cref="Request.Spacing"/> from every other (closer when there isn't room).
    /// </summary>
    private static void Scatter(BgdaCollisionMap map, BgdaCollisionReach reach, List<int> cells, int count,
        Request request, Random rnd, List<Spot> spots)
    {
        if (cells.Count == 0 || count <= 0) return;
        var placed = 0;
        foreach (var spacing in new[] { request.Spacing, request.Spacing * 0.75, Math.Max(16, request.Spacing / 2) })
        {
            for (var tries = 0; placed < count && tries < 40 * count + 200; tries++)
            {
                var i = cells[rnd.Next(cells.Count)];
                var (x, y) = map.CentreOf(i % map.Width, i / map.Width);
                if (spots.Any(s => Hypot(s.X - x, s.Y - y) < spacing)) continue;
                // The floor the game finds there (its own test, a 12-unit body), else the one the map stands it on.
                var stand = reach.Stand[i] != BgdaCollisionMap.Outside ? reach.Stand[i] : map.Heights[i];
                var floor = map.Collision.Floor(x, y, stand);
                if (floor < stand - 200) floor = stand;
                spots.Add(new Spot((float)x, (float)y, floor + request.Lift, Facing(x, y, request.Avoid, rnd)));
                placed++;
            }

            if (placed >= count) return;
        }
    }

    /// <summary>Towards the nearest of <paramref name="towards"/>, or any of the 16 ways when there is none.</summary>
    private static double Facing(double x, double y, IReadOnlyList<(double X, double Y)> towards, Random rnd)
    {
        if (towards.Count == 0) return rnd.Next(16) * 22.5;     // LevelObjects.FacingStep
        var (tx, ty) = towards.OrderBy(t => Hypot(t.X - x, t.Y - y)).First();
        var degrees = Math.Atan2(ty - y, tx - x) * 180 / Math.PI;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>
    /// Up to <paramref name="wanted"/> cells, the open places of the level: the reachable cells farthest from a wall,
    /// each well away from the others (the spacing shrinks until enough are found).
    /// </summary>
    private static List<int> Peaks(BgdaCollisionMap map, int[] clearance, int wanted, Request request,
        Func<int, int, bool> allowed)
    {
        // Highest clearance first (bucketed: a big level has millions of cells).
        var buckets = new SortedDictionary<int, List<int>>(Comparer<int>.Create((a, b) => b.CompareTo(a)));
        for (var i = 0; i < clearance.Length; i++)
        {
            if (clearance[i] < request.Clearance || !allowed(i, request.Clearance)) continue;
            if (!buckets.TryGetValue(clearance[i], out var list)) buckets[clearance[i]] = list = new List<int>();
            list.Add(i);
        }

        var order = buckets.Values.SelectMany(l => l);
        var found = new List<int>();
        foreach (var separation in new[] { 400.0, 280, 200, 140, 100, 70 })
        {
            found.Clear();
            foreach (var i in order)
            {
                var (x, y) = map.CentreOf(i % map.Width, i / map.Width);
                if (found.Any(f =>
                    {
                        var (fx, fy) = map.CentreOf(f % map.Width, f / map.Width);
                        return Hypot(fx - x, fy - y) < separation;
                    }))
                    continue;
                found.Add(i);
                if (found.Count == wanted) return found;
            }
        }

        return found;
    }

    /// <summary>
    /// For each cell the heroes can reach (and get back from), how many cells it is from the nearest cell they
    /// can't; 0 elsewhere.
    /// </summary>
    public static int[] Clearance(BgdaCollisionReach reach)
    {
        var map = reach.Map;
        int w = map.Width, h = map.Height;
        var dist = new int[w * h];
        var queue = new Queue<int>();
        bool Open(int i) => reach.State[i] == BgdaCollisionReach.Reachable;
        for (var i = 0; i < dist.Length; i++)
        {
            if (!Open(i)) continue;
            int x = i % w, y = i / w;
            if (x == 0 || y == 0 || x == w - 1 || y == h - 1 || !Open(i - 1) || !Open(i + 1) || !Open(i - w) ||
                !Open(i + w))
            {
                dist[i] = 1;
                queue.Enqueue(i);
            }
        }

        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            int x = i % w, y = i / w;
            foreach (var n in new[] { x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1 })
            {
                if (n < 0 || dist[n] != 0 || !Open(n)) continue;
                dist[n] = dist[i] + 1;
                queue.Enqueue(n);
            }
        }

        return dist;
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
}
