using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Draws a level's automap from the floor the heroes can walk on: 0.12 pixels a unit, a border of 32 pixels, the middle of
/// the picture on the middle of the level's pieces (with 0, 0 always inside), which is how the game lays a map over a level.
/// The floor is light with a soft edge round it, as in the levels' own maps, and like theirs it goes under the furniture: only
/// what is taller than a hero and wider than a post, water and drops are left out.
/// </summary>
public static class BgdaAreaMap
{
    /// <summary>What stands on the floor and is no taller than this is furniture, not a wall (a hero is about 60).</summary>
    private const int Furniture = 64;

    /// <summary>How far into furniture the floor goes on, in cells: a bar and the space behind it.</summary>
    private const int UnderFurniture = 24;

    /// <summary>A gap in the floor of fewer cells than this isn't shown (32 x 32 units).</summary>
    private const int SmallestGap = 64;

    /// <summary>Pixels a unit.</summary>
    public const double Scale = 0.12;

    private static readonly byte[][] Palette =
    {
        new byte[] { 0, 0, 0, 0 }, new byte[] { 8, 8, 8, 4 }, new byte[] { 24, 24, 24, 10 }, new byte[] { 38, 38, 38, 14 },
        new byte[] { 62, 62, 62, 23 }, new byte[] { 94, 94, 94, 29 }, new byte[] { 120, 120, 120, 34 }, new byte[] { 140, 140, 140, 38 },
        new byte[] { 160, 160, 160, 36 }, new byte[] { 206, 206, 206, 39 }, new byte[] { 216, 216, 216, 33 }, new byte[] { 230, 230, 230, 59 },
        new byte[] { 244, 244, 244, 38 }, new byte[] { 246, 246, 246, 21 }, new byte[] { 254, 254, 254, 8 }, new byte[] { 254, 254, 254, 12 },
    };

    /// <summary>What <see cref="Redraw"/> did.</summary>
    public sealed record Report(int Width, int Height, int FloorCells);

    /// <summary>
    /// Draws the map of a level as it is now: every place the heroes can walk to from its start points (Player1), its doors
    /// open. Throws <see cref="InvalidDataException"/> when there is nowhere to start from, and <see cref="ArgumentException"/>
    /// when the level is too big for a map.
    /// </summary>
    public static Report Redraw(BgdaArea area)
    {
        IEnumerable<(double X, double Y)> At(Func<ObjectData, bool> which) =>
            area.Objects.Where(o => o.Floats.Length >= 2 && which(o)).Select(o => ((double)o.Floats[0], (double)o.Floats[1])).ToList();
        var map = BgdaCollisionMap.Build(area.World.Write(), null, true, At(o => o.Name.Contains("Door", StringComparison.OrdinalIgnoreCase)))
                  ?? throw new InvalidDataException($"{area.Name} has no collision, so there is no floor to draw.");
        var reach = BgdaCollisionReach.Compute(map, At(o => o.Name == "Player1"), At(o => o.Name == "PushTrigger"));
        if (reach.StartsUsed == 0) throw new InvalidDataException($"{area.Name} has no hero start point (Player1) on its floor, so what the heroes can walk on isn't known.");

        // where a hero's middle can be, and the body round it
        int w = map.Width, h = map.Height, body = BgdaCollisionReach.BodyCells;
        var floor = new bool[w * h];
        var ground = new short[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            if (reach.State[(y * w) + x] is not (BgdaCollisionReach.Reachable or BgdaCollisionReach.Stuck)) continue;
            for (var j = Math.Max(0, y - body); j <= Math.Min(h - 1, y + body); j++)
            for (var i = Math.Max(0, x - body); i <= Math.Min(w - 1, x + body); i++)
            {
                floor[(j * w) + i] = true;
                ground[(j * w) + i] = reach.Stand[(y * w) + x];
            }
        }

        var walked = floor.Count(f => f);
        var edge = Enumerable.Range(0, w * h).Where(k => floor[k]).ToList();
        for (var step = 0; step < UnderFurniture && edge.Count > 0; step++)
        {
            var next = new List<int>();
            foreach (var k in edge)
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int x = (k % w) + dx, y = (k / w) + dy, q = (y * w) + x;
                if (x < 0 || y < 0 || x >= w || y >= h || floor[q]) continue;
                if (map.Heights[q] is BgdaCollisionMap.Outside or BgdaCollisionMap.Hole || map.BlockedUpTo[q] != BgdaCollisionMap.NeverBlocks) continue;
                if (map.Heights[q] - ground[k] is < 0 or > Furniture) continue;
                floor[q] = true;
                ground[q] = ground[k];
                next.Add(q);
            }

            edge = next;
        }

        // gaps too small to see: posts, a candle on a table
        var seen = (bool[])floor.Clone();
        for (var start = 0; start < seen.Length; start++)
        {
            if (seen[start]) continue;
            seen[start] = true;
            var gap = new List<int> { start };
            var open = false;
            for (var at = 0; at < gap.Count; at++)
            {
                int x = gap[at] % w, y = gap[at] / w;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) open = true;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int i = x + dx, j = y + dy, q = (j * w) + i;
                    if (i < 0 || j < 0 || i >= w || j >= h || seen[q]) continue;
                    seen[q] = true;
                    gap.Add(q);
                }
            }

            if (open || gap.Count >= SmallestGap) continue;
            foreach (var q in gap) floor[q] = true;
        }

        var bounds = area.World.Elements.Select(e => e.Bounds).ToList();
        if (bounds.Count == 0) throw new InvalidDataException($"{area.Name} has no pieces.");
        var (tex, width, height) = Picture(bounds.Min(b => b[0]), bounds.Min(b => b[1]), bounds.Max(b => b[3]), bounds.Max(b => b[4]), (x, y) =>
        {
            var (i, j) = map.CellAt(x, y);
            return i >= 0 && j >= 0 && i < w && j < h && floor[(j * w) + i];
        });
        area.World.Automap = tex;
        return new Report(width, height, walked);
    }

    /// <summary>The map of a level whose pieces lie between two corners, light wherever <paramref name="solid"/> says there is floor.</summary>
    internal static (byte[] Tex, int Width, int Height) Picture(double x0, double y0, double x1, double y1, Func<double, double, bool> solid)
    {
        double minX = Math.Min(0, x0), maxX = Math.Max(0, x1), minY = Math.Min(0, y0), maxY = Math.Max(0, y1);
        double mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
        int width = (int)(((maxX - minX) * Scale) + 0.5) + 65, height = (int)(((maxY - minY) * Scale) + 0.5) + 65;
        if (width > BgdaAutomapTex.MaxSide || height > BgdaAutomapTex.MaxSide)
        {
            throw new ArgumentException($"The level is {maxX - minX:0} x {maxY - minY:0} units: too big for a map, which has room for {(BgdaAutomapTex.MaxSide - 65) / Scale:0} each way.");
        }

        var floor = new bool[width * height];
        for (var r = 0; r < height; r++)
        for (var q = 0; q < width; q++)
        {
            floor[(r * width) + q] = solid(mx + ((q + 0.5 - (width / 2)) / Scale), my + ((r + 0.5 - (height - (height / 2))) / Scale));
        }

        bool[] Grow(bool[] m)
        {
            var g = new bool[m.Length];
            for (var r = 0; r < height; r++)
            for (var q = 0; q < width; q++)
            {
                if (!m[(r * width) + q]) continue;
                for (var rr = Math.Max(0, r - 1); rr <= Math.Min(height - 1, r + 1); rr++)
                for (var qq = Math.Max(0, q - 1); qq <= Math.Min(width - 1, q + 1); qq++) g[(rr * width) + qq] = true;
            }

            return g;
        }

        // outside: four rings, darker outwards; inside: three, lighter inwards
        var index = new byte[width * height];
        var now = floor;
        foreach (var colour in new byte[] { 8, 5, 3, 1 })
        {
            var next = Grow(now);
            for (var k = 0; k < index.Length; k++)
            {
                if (next[k] && !now[k]) index[k] = colour;
            }

            now = next;
        }

        for (var k = 0; k < index.Length; k++)
        {
            if (floor[k]) index[k] = 14;
        }

        var inside = floor;
        foreach (var colour in new byte[] { 10, 13, 15 })
        {
            var outside = Grow(inside.Select(v => !v).ToArray());
            for (var k = 0; k < index.Length; k++)
            {
                if (inside[k] && outside[k]) index[k] = colour;
            }

            inside = outside.Select(v => !v).ToArray();
        }

        return (BgdaAutomapTex.Encode(index, width, height, Palette), width, height);
    }
}
