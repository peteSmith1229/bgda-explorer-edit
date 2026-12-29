namespace JetBlackEngineLib.Data.World;

// The parts of a picture its pieces show. The game unpacks a level's pictures while it plays, 16 x 16 pixels at a time,
// in what is left of each frame (FUN_00142010 in the PAL build); a piece is drawn only once all of its picture is
// unpacked, and all of them together have 5 MB. So the original leaves out every block no piece shows: 829 of Crypt 1's
// 1,208 pictures have some missing.
public static partial class BgdaWorldTex
{
    /// <summary>
    /// The 16-pixel blocks of a picture that these triangles touch, with room for the smoothing round each. Null when
    /// some of them reach outside the picture (it repeats): then any part of it can show.
    /// </summary>
    public static HashSet<(int X, int Y)>? ShownBlocks(IEnumerable<BgdaPieceMesh.Triangle> triangles, int width, int height, double room = 1.5)
    {
        const double Beyond = 2;
        var shown = new HashSet<(int X, int Y)>();
        int across = (width + 15) / 16, down = (height + 15) / 16;
        foreach (var t in triangles)
        {
            var u = new[] { t.UvA.U / 16.0, t.UvB.U / 16.0, t.UvC.U / 16.0 };
            var v = new[] { t.UvA.V / 16.0, t.UvB.V / 16.0, t.UvC.V / 16.0 };
            if (u.Min() < -Beyond || v.Min() < -Beyond || u.Max() > width + Beyond || v.Max() > height + Beyond) return null;
            int x0 = Math.Max(0, (int)Math.Floor((u.Min() - room) / 16)), x1 = Math.Min(across - 1, (int)Math.Floor((u.Max() + room) / 16));
            int y0 = Math.Max(0, (int)Math.Floor((v.Min() - room) / 16)), y1 = Math.Min(down - 1, (int)Math.Floor((v.Max() + room) / 16));
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                if (!shown.Contains((x, y)) && Touches(u, v, (x * 16) - room, (y * 16) - room, (x * 16) + 16 + room, (y * 16) + 16 + room)) shown.Add((x, y));
            }
        }

        return shown;
    }

    // whether a triangle and a box meet: no side of the triangle has the whole box beyond it (their bounds are known to meet)
    private static bool Touches(double[] u, double[] v, double x0, double y0, double x1, double y1)
    {
        for (var i = 0; i < 3; i++)
        {
            int j = (i + 1) % 3, k = (i + 2) % 3;
            double a = v[j] - v[i], b = u[i] - u[j], inside = (a * (u[k] - u[i])) + (b * (v[k] - v[i]));
            if (inside == 0) continue;
            if (inside < 0) (a, b) = (-a, -b);
            if ((a * ((a > 0 ? x1 : x0) - u[i])) + (b * ((b > 0 ? y1 : y0) - v[i])) < 0) return false;
        }

        return true;
    }

    /// <summary>A texture with only these of its blocks, listed as few rectangles; the same one when it has no others.</summary>
    public static Texture Keep(Texture texture, IReadOnlySet<(int X, int Y)> blocks)
    {
        var at = new Dictionary<(int, int), int>();
        foreach (var block in texture.Blocks) at.TryAdd((block.X, block.Y), block.At);
        var left = at.Keys.Where(k => blocks.Contains(k)).ToHashSet();
        if (left.Count == at.Count || left.Count == 0) return texture;
        var result = new Texture { Number = texture.Number, Width = texture.Width, Height = texture.Height, PaletteAt = texture.PaletteAt };
        foreach (var (x, y) in left.OrderBy(k => k.Item2).ThenBy(k => k.Item1).ToList())
        {
            if (!left.Contains((x, y))) continue;
            int x1 = x, y1 = y;
            while (left.Contains((x1 + 1, y))) x1++;
            while (Enumerable.Range(x, x1 - x + 1).All(i => left.Contains((i, y1 + 1)))) y1++;
            result.Rects.Add((x, y, x1, y1));
            for (var j = y; j <= y1; j++)
            for (var i = x; i <= x1; i++)
            {
                left.Remove((i, j));
                result.Blocks.Add(new Block { X = i, Y = j, At = at[(i, j)] });
            }
        }

        return result;
    }
}
