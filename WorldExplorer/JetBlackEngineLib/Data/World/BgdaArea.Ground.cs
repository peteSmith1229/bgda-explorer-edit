namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The collision pieces have in the level they come from, brought along with them: floors with their steps, walls and
/// heaps as high as the game has them, and what stops everyone or monsters only. For whole rooms; a table by itself is
/// better off with its shape.
/// </summary>
public sealed partial class BgdaArea
{
    /// <summary>What <see cref="BringGround"/> did.</summary>
    public sealed class GroundReport
    {
        /// <summary>The collision records made, and their cells that have a floor or stop somebody.</summary>
        public int Records;
        public int Cells;

        /// <summary>Records left out: they are those of pieces that weren't picked, or of doors.</summary>
        public int OfOthers;
        public int OfDoors;
    }

    // a record is a piece's own when their boxes, seen from above, share at least this much of the ground they cover together
    private const double OwnRecord = 0.5;

    /// <summary>
    /// Copies the collision that pieces (<paramref name="elements"/>) of the level <paramref name="from"/> have there,
    /// turned a number of quarter turns about the origin and shifted, as <see cref="Move"/> does with the pieces
    /// themselves. A record bigger than the pieces is cut to the ground they cover. Doors' records stay behind: a door
    /// that swings gets its own from <see cref="MakeDoor"/>.
    /// </summary>
    public GroundReport BringGround(BgdaArea from, IReadOnlyCollection<int> elements, int quarterTurns, double dx, double dy, double dz)
    {
        var report = new GroundReport();
        var all = from.World.Elements;
        var picked = elements.ToHashSet();
        var boxes = picked.Select(i => all[i]).Where(e => e.Water == null).Select(e => e.Bounds).ToList();
        if (boxes.Count == 0) return report;
        double x0 = boxes.Min(b => b[0]), y0 = boxes.Min(b => b[1]), x1 = boxes.Max(b => b[3]), y1 = boxes.Max(b => b[4]);
        var others = Enumerable.Range(0, all.Count).Where(i => !picked.Contains(i) && all[i].Water == null && Meets(all[i].Bounds, x0, y0, x1, y1)).Select(i => all[i].Bounds).ToList();
        var doors = from.World.Doors.Where(d => d.Record != null).Select(d => d.Record!).ToHashSet(ReferenceEqualityComparer.Instance);
        var (ta, tb, tc, td) = QuarterTurns[((quarterTurns % 4) + 4) % 4];
        int sx = (int)Math.Round(dx), sy = (int)Math.Round(dy), sz = (int)Math.Round(dz);
        var made = new List<BgdaWorldParts.Record>();
        foreach (var r in from.World.Records)
        {
            if ((r.Flags & 2) != 0 || r.MaxX <= x0 || r.MinX >= x1 || r.MaxY <= y0 || r.MinY >= y1) continue;
            if (doors.Contains(r))
            {
                report.OfDoors++;
                continue;
            }

            if (others.Count > 0 && others.Max(b => Shared(b, r)) is var theirs && theirs >= OwnRecord && theirs > boxes.Max(b => Shared(b, r)))
            {
                report.OfOthers++;
                continue;
            }

            var patch = Cut(r, boxes, out var cells);
            if (cells == 0) continue;
            var cosine = (short)Math.Clamp((int)Math.Round((ta * r.Cos) + (tb * r.Sin)), -32767, 32767);
            var sine = (short)Math.Clamp((int)Math.Round((tc * r.Cos) + (td * r.Sin)), -32767, 32767);
            var copy = new BgdaWorldParts.Record
            {
                Patch = patch, Flags = r.Flags, Cos = cosine, Sin = sine, X = Fits((ta * r.X) + (tb * r.Y) + sx), Y = Fits((tc * r.X) + (td * r.Y) + sy), Z = Fits(r.Z + sz),
            };
            double ax = (ta * r.MinX) + (tb * r.MinY), ay = (tc * r.MinX) + (td * r.MinY), bx = (ta * r.MaxX) + (tb * r.MaxY), by = (tc * r.MaxX) + (td * r.MaxY);
            copy.MinX = Fits(Math.Min(ax, bx) + sx);
            copy.MinY = Fits(Math.Min(ay, by) + sy);
            copy.MaxX = Fits(Math.Max(ax, bx) + sx);
            copy.MaxY = Fits(Math.Max(ay, by) + sy);
            made.Add(copy);
            report.Cells += cells;
        }

        // only when all of them fit, so that a refusal leaves the level as it was
        World.Records.AddRange(made);
        foreach (var r in made) _pathChanged.Add((r.MinX, r.MinY, r.MaxX, r.MaxY));
        report.Records = made.Count;
        return report;
    }

    private static short Fits(double value) => value is >= short.MinValue and <= short.MaxValue
        ? (short)Math.Round(value)
        : throw new InvalidOperationException("That place is too far from the level's origin for a piece (8,191 units at most).");

    private static bool Meets(float[] b, double x0, double y0, double x1, double y1) => b[0] < x1 && b[3] > x0 && b[1] < y1 && b[4] > y0;

    // how much of the ground a piece and a record cover together they share, 0 to 1
    private static double Shared(float[] b, BgdaWorldParts.Record r)
    {
        double w = Math.Min(b[3], r.MaxX) - Math.Max(b[0], r.MinX), h = Math.Min(b[4], r.MaxY) - Math.Max(b[1], r.MinY);
        if (w <= 0 || h <= 0) return 0;
        double both = w * h, piece = (double)(b[3] - b[0]) * (b[4] - b[1]), record = (double)(r.MaxX - r.MinX) * (r.MaxY - r.MinY);
        return both / Math.Max(1, piece + record - both);
    }

    // the record's patch with nothing outside the boxes; the very same patch when all of it is inside. cells: those with a floor or a flag
    private static BgdaWorldParts.Patch Cut(BgdaWorldParts.Record r, List<float[]> boxes, out int cells)
    {
        const short Nothing = BgdaWorldParts.Patch.NoFloor << 4;
        var p = r.Patch;
        var kept = new short[p.Cells.Length];
        var whole = true;
        cells = 0;
        for (var j = 0; j < p.Height; j++)
        for (var i = 0; i < p.Width; i++)
        {
            var k = (j * p.Width) + i;
            kept[k] = p.Cells[k];
            if (kept[k] == Nothing) continue;
            var (wx, wy) = r.World(((p.X0 + i) * 4.0) + 2.0, ((p.Y0 + j) * 4.0) + 2.0);
            double x = wx + r.X, y = wy + r.Y;
            if (boxes.Any(b => x >= b[0] - 2 && x <= b[3] + 2 && y >= b[1] - 2 && y <= b[4] + 2))
            {
                cells++;
                continue;
            }

            kept[k] = Nothing;
            whole = false;
        }

        return whole ? p : new BgdaWorldParts.Patch { X0 = p.X0, Y0 = p.Y0, Width = p.Width, Height = p.Height, Cells = kept };
    }
}
