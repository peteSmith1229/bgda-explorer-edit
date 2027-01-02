using System.IO;

namespace JetBlackEngineLib.Data.World;

/// <summary>A level's pictures laid so that the game needs fewer of its 128 KB pieces of memory for them.</summary>
/// <remarks>
/// <para>
/// The game keeps the pictures of the 3 x 3 texture cells round a point in memory, in pieces of 128 KB, and sets aside as many
/// pieces as the fullest nine cells need (<see cref="BgdaWorldTex.PoolNeeded(IReadOnlyDictionary{ValueTuple{int,int},int})"/>).
/// Each cell's last piece is half empty on average.
/// </para>
/// <para>
/// That point is 600 units in front of the camera (FUN_00182238 sets it, FUN_00142A08 reads it), which is
/// <see cref="AheadOfHeroes"/> units or less beyond the heroes. So it is never further out than they can walk, and a picture
/// may lie in another cell's chunk if that cell is in memory whenever its own would be: at the level's edge, where nobody
/// comes from the far side, the next cell inwards always is.
/// </para>
/// </remarks>
public sealed partial class BgdaArea
{
    /// <summary>How far beyond the heroes the point can be, round which the game keeps the pictures: (600 - 430) x the cosine of the camera's lowest tilt, 54.9 degrees.</summary>
    public const double AheadOfHeroes = 98;

    /// <summary>What <see cref="LayCloser"/> found and did.</summary>
    public sealed class CloserReport
    {
        /// <summary>The 128 KB pieces the level needed, and needs now.</summary>
        public int PiecesBefore;
        public int PiecesAfter;

        /// <summary>The pictures that lie in another cell's chunk now, and the pieces of the level that show them.</summary>
        public int PicturesMoved;
        public int ShownBy;

        /// <summary>The cells the game's point can be in, from everywhere the heroes can walk to.</summary>
        public IReadOnlyCollection<(int X, int Y)> Around = Array.Empty<(int, int)>();
    }

    /// <summary>
    /// Moves pictures to cells further inwards until the fullest nine cells need fewer pieces of memory. Every piece of the
    /// level shows the same picture as before, to the bit, and has it whenever it had it before.
    /// Throws <see cref="InvalidDataException"/> when it isn't known where the heroes can walk.
    /// </summary>
    public CloserReport LayCloser()
    {
        if (_cells.Values.Any(c => c.Textures.Any(t => t.Picture != null))) throw new InvalidOperationException("Some pictures are new and haven't been written yet: save the level first.");
        var around = WhereTheHeroesLook();
        var used = Textures.Values.ToHashSet();
        var untold = World.Elements.Where(e => e.Model == null && e.Mesh.Length > 0 && !Textures.ContainsKey(e))
            .Select(e => (e.TexCell % 100, e.TexCell / 100)).ToHashSet();
        var plan = new CloserPlan(_cells.ToDictionary(c => c.Key, c => untold.Contains(c.Key) ? null : c.Value.Textures.Where(used.Contains).ToList()),
            _cells.ToDictionary(c => c.Key, c => c.Value.Original?.Length ?? 0x40), around);
        var report = new CloserReport { PiecesBefore = BgdaWorldTex.PoolNeeded(plan.Sizes), Around = around };
        var moves = plan.Find();
        report.PiecesAfter = report.PiecesBefore;
        if (moves.Count == 0) return report;

        foreach (var (from, to, pictures) in moves)
        foreach (var picture in pictures)
        {
            _cells[from].Textures.Remove(picture);
            _cells[to].Textures.Add(picture);
            _cells[from].Changed = _cells[to].Changed = true;
            picture.Cell = to;
        }

        var moved = moves.SelectMany(m => m.Pictures).ToHashSet();
        report.PicturesMoved = moved.Count;
        report.ShownBy = Textures.Count(t => moved.Contains(t.Value));
        report.PiecesAfter = BgdaWorldTex.PoolNeeded(plan.SizesAfter);
        return report;
    }

    // the cells the game's point can be in: those within its reach of everywhere the heroes can walk to, with the level's doors open
    private List<(int X, int Y)> WhereTheHeroesLook()
    {
        IEnumerable<(double X, double Y)> At(Func<ObjectData, bool> which) =>
            Objects.Where(o => o.Floats.Length >= 2 && which(o)).Select(o => ((double)o.Floats[0], (double)o.Floats[1])).ToList();
        var map = BgdaCollisionMap.Build(World.Write(), null, true, At(o => o.Name.Contains("Door", StringComparison.OrdinalIgnoreCase)))
                  ?? throw new InvalidDataException($"{Name} has no collision, so where the heroes can walk isn't known.");
        var reach = BgdaCollisionReach.Compute(map, At(o => o.Name == "Player1"), At(o => o.Name == "PushTrigger"));
        if (reach.StartsUsed == 0) throw new InvalidDataException($"{Name} has no hero start point (Player1) on its floor, so where the heroes can walk isn't known.");
        // The reach lets a body of five patches, 20 units, through, and heroes are 24 wide. So beside a wall they stand no nearer to it
        // than the patch's far edge, and away from walls the next patch counts as well: each patch stands for its edges further in.
        const double patch = BgdaWorldCollision.PatchUnits;
        var cells = new HashSet<(int X, int Y)>();
        int Cell(double v) => (int)Math.Floor(v / World.TexCellSize) + 50;
        for (var k = 0; k < reach.State.Length; k++)
        {
            if (reach.State[k] is not (BgdaCollisionReach.Reachable or BgdaCollisionReach.Stuck)) continue;
            var (x, y) = (map.OriginX + (k % map.Width * patch), map.OriginY + (k / map.Width * patch));
            for (int cx = Cell(x + patch - AheadOfHeroes), x1 = Cell(x + AheadOfHeroes); cx <= x1; cx++)
            for (int cy = Cell(y + patch - AheadOfHeroes), y1 = Cell(y + AheadOfHeroes); cy <= y1; cy++)
                cells.Add((cx, cy));
        }

        return cells.OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
    }

    /// <summary>Which pictures to move where. Sizes are those the chunks really come to.</summary>
    private sealed class CloserPlan
    {
        private const int Piece = 0x20000;
        private const int Width = 40;                        // how many sets of pictures are carried on at a time, and how large they get
        private const int Deep = 6;
        private const int Edge = 1200;                       // a chunk loses a little at each 128 KB line, which nothing may lie across

        private readonly Dictionary<(int X, int Y), List<AreaTexture>?> _at;
        private readonly List<(int X, int Y)> _views;          // where the game's point can be
        private readonly List<(int X, int Y)> _centres;        // and every cell: the game sets aside what any nine need
        private readonly Dictionary<AreaTexture, Parts> _parts = new();
        private readonly Dictionary<(int X, int Y), int> _extra = new();

        public Dictionary<(int X, int Y), int> Sizes { get; }
        public Dictionary<(int X, int Y), int> SizesAfter { get; private set; }

        // what a picture is made of: its palette block and its pixel blocks (either may be shared with others of its cell), and its list
        private sealed record Parts(Dictionary<(BgdaWorldTex.Chunk Chunk, bool Palette, int At), int> Blocks, int List);

        public CloserPlan(Dictionary<(int X, int Y), List<AreaTexture>?> at, Dictionary<(int X, int Y), int> sizes, List<(int X, int Y)> views)
        {
            _at = at;
            _views = views;
            _centres = views.Union(sizes.Keys).ToList();
            Sizes = SizesAfter = sizes;
        }

        private static bool Near((int X, int Y) a, (int X, int Y) b) => Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1;
        private static int Pieces(int size) => (size + Piece - 1) / Piece;

        private static int Size(IReadOnlyList<AreaTexture> pictures) =>
            pictures.Count == 0 ? 0x40 : BgdaWorldTex.Compose(pictures.Select(t => (t.Chunk, t.Texture)).ToList(), out _).Length;

        public List<((int X, int Y) From, (int X, int Y) To, List<AreaTexture> Pictures)> Find()
        {
            for (var turn = 0; turn < 8; turn++)
            {
                var moves = Choose();
                if (moves.Count == 0) return moves;
                var after = _at.ToDictionary(c => c.Key, c => c.Value?.ToList());
                foreach (var (from, to, pictures) in moves)
                {
                    after[from]!.RemoveAll(pictures.Contains);
                    after[to]!.AddRange(pictures);
                }

                SizesAfter = new Dictionary<(int X, int Y), int>(Sizes);
                foreach (var cell in moves.SelectMany(m => new[] { m.From, m.To }).Distinct()) SizesAfter[cell] = Size(after[cell]!);

                // The lines cost more than was reckoned here or there: ask for that much more, and choose again.
                var right = true;
                foreach (var (from, to, _) in moves)
                {
                    var over = SizesAfter[from] - ((Pieces(Sizes[from]) - 1) * Piece);
                    if (over > 0) _extra[from] = _extra.GetValueOrDefault(from) + over + 400;
                    else if (Pieces(SizesAfter[to]) > Pieces(Sizes[to])) _extra[from] = _extra.GetValueOrDefault(from) + 1500;
                    else continue;
                    right = false;
                }

                if (right) return moves;
            }

            SizesAfter = Sizes;
            return new List<((int X, int Y), (int X, int Y), List<AreaTexture>)>();
        }

        // the moves that leave the fullest nine cells with the fewest pieces, and of those the ones that move least
        private List<((int X, int Y) From, (int X, int Y) To, List<AreaTexture> Pictures)> Choose()
        {
            var sums = _centres.ToDictionary(v => v, v => Sizes.Where(s => Near(s.Key, v)).Sum(s => Pieces(s.Value)));
            var most = sums.Values.Max();
            var room = Sizes.ToDictionary(s => s.Key, s => (Pieces(s.Value) * Piece) - s.Value);
            var ways = new List<((int X, int Y) From, List<((int X, int Y) To, List<AreaTexture> Pictures, int Cost)> To)>();
            foreach (var (from, pictures) in _at.OrderBy(c => c.Key.Y).ThenBy(c => c.Key.X))
            {
                if (pictures == null || pictures.Count == 0 || !_centres.Any(v => Near(from, v) && sums[v] > most - 6)) continue;
                var inwards = _at.Where(c => c.Key != from && c.Value != null && _views.Where(v => Near(from, v)).All(v => Near(c.Key, v))).Select(c => c.Key)
                    .OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
                var over = Sizes[from] - ((Pieces(Sizes[from]) - 1) * Piece) + 300 + _extra.GetValueOrDefault(from);
                if (inwards.Count == 0 || over >= inwards.Max(c => room[c]) || Cheapest(pictures, over) is not { } set) continue;
                var to = inwards.Where(c => set.Cost + Edge <= room[c]).Select(c => (c, set.Pictures, set.Cost)).ToList();
                if (to.Count > 0) ways.Add((from, to));
            }

            var best = (Most: most, Cost: 0);
            var chosen = new List<((int X, int Y) From, (int X, int Y) To, List<AreaTexture> Pictures)>();
            var taken = new List<((int X, int Y) From, (int X, int Y) To, List<AreaTexture> Pictures)>();
            void Go(int i, int cost)
            {
                var now = _centres.Max(v => sums[v] - taken.Count(t => Near(t.From, v)));
                if ((now, cost).CompareTo(best) < 0)
                {
                    best = (now, cost);
                    chosen = taken.ToList();
                }

                if (i == ways.Count || _centres.Max(v => sums[v] - taken.Count(t => Near(t.From, v)) - ways.Skip(i).Count(w => Near(w.From, v))) > best.Most) return;
                var (from, to) = ways[i];
                if (taken.All(t => t.To != from))
                {
                    foreach (var (cell, pictures, c) in to)
                    {
                        if (c + Edge > room[cell] || taken.Any(t => t.From == cell)) continue;
                        room[cell] -= c + 300;
                        taken.Add((from, cell, pictures));
                        Go(i + 1, cost + c);
                        taken.RemoveAt(taken.Count - 1);
                        room[cell] += c + 300;
                    }
                }

                Go(i + 1, cost);
            }

            Go(0, 0);
            return chosen;
        }

        private Parts Of(AreaTexture picture)
        {
            if (_parts.TryGetValue(picture, out var parts)) return parts;
            var (chunk, t) = (picture.Chunk, picture.Texture);
            var blocks = new Dictionary<(BgdaWorldTex.Chunk, bool, int), int> { [(chunk, true, t.PaletteAt)] = (BgdaWorldTex.PaletteBlockLength(chunk.Data, t.PaletteAt) + 15) & ~15 };
            foreach (var (at, length) in BgdaWorldTex.BlockLengths(chunk, t)) blocks[(chunk, false, at)] = length;
            return _parts[picture] = new Parts(blocks, 0x48 + (4 * (t.Rects.Count + t.Blocks.Count)));
        }

        // the set of a cell's pictures that costs least where it goes, of those whose going takes `over` bytes off the cell: what others still use stays there
        private (List<AreaTexture> Pictures, int Cost)? Cheapest(List<AreaTexture> pictures, int over)
        {
            var parts = pictures.Select(Of).ToList();
            var uses = new Dictionary<(BgdaWorldTex.Chunk, bool, int), int>();
            foreach (var key in parts.SelectMany(p => p.Blocks.Keys)) uses[key] = uses.GetValueOrDefault(key) + 1;
            (int Gain, int Cost) Worth(int[] set)
            {
                var count = new Dictionary<(BgdaWorldTex.Chunk, bool, int), (int Uses, int Length)>();
                foreach (var i in set)
                foreach (var (key, length) in parts[i].Blocks)
                    count[key] = (count.TryGetValue(key, out var c) ? c.Uses + 1 : 1, length);
                var lists = set.Sum(i => parts[i].List);
                return (lists + count.Where(c => c.Value.Uses == uses[c.Key]).Sum(c => c.Value.Length), lists + count.Values.Sum(c => c.Length));
            }

            (int[] Set, int Gain, int Cost)? best = null;
            void Look(int[] set, (int Gain, int Cost) worth)
            {
                if (worth.Gain >= over && (best == null || worth.Cost < best.Value.Cost)) best = (set, worth.Gain, worth.Cost);
            }

            var beam = Enumerable.Range(0, pictures.Count).Select(i => new[] { i }).Select(s => (Set: s, Worth: Worth(s))).ToList();
            foreach (var (set, worth) in beam) Look(set, worth);
            beam = beam.OrderBy(s => s.Worth.Cost - s.Worth.Gain).ThenBy(s => s.Set[0]).Take(Width).ToList();
            for (var size = 2; size <= Deep && beam.Count > 0; size++)
            {
                var next = new Dictionary<string, int[]>();
                foreach (var (set, _) in beam)
                foreach (var i in Enumerable.Range(0, pictures.Count).Except(set))
                {
                    var larger = set.Append(i).OrderBy(k => k).ToArray();
                    next.TryAdd(string.Join(',', larger), larger);
                }

                beam = next.Values.Select(s => (Set: s, Worth: Worth(s))).ToList();
                foreach (var (set, worth) in beam) Look(set, worth);
                beam = beam.OrderBy(s => s.Worth.Cost - Math.Min(s.Worth.Gain, over)).ThenBy(s => s.Worth.Cost).Take(Width).ToList();
            }

            return best is { } b ? (b.Set.Select(i => pictures[i]).ToList(), b.Cost) : null;
        }
    }
}
