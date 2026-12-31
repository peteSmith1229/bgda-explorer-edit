using System.Windows.Media.Media3D;
using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The water of an opened Dark Alliance level: which of its elements are squares of water, where each one lies, which
/// of them make one pool, and moving them. The Level view shows and edits water through this;
/// <see cref="BgdaWorldParts.Water"/> is the same water taken apart for Build Area.
///
/// <para>A square is an element with flag 0x80 and no mesh. It is a flat sheet, always square to the level's axes: the
/// game draws it over the element's bounds at the height of its position (FUN_0014a870), and the turn the element carries
/// means nothing to it. Its position is a place in the level's own axes (nearly always the middle of its bounds), so a
/// move is added to both as it is, where any other piece's position turns with the piece.</para>
/// </summary>
public static class BgdaWater
{
    /// <summary>The element is a square of water.</summary>
    public const int Flag = (int)BgdaWorldParts.WaterFlag;

    /// <summary>The square is a flat film: its surface doesn't rise and fall, and it takes the level's second tint and strength.</summary>
    public const int FilmFlag = 0x1000;

    /// <summary>The game doesn't draw the element.</summary>
    public const int HiddenFlag = 0x2000;

    /// <summary>The game's units are 4 to one of the Level view's.</summary>
    private const double Units = 4;

    /// <summary>A position in the file is in quarters of a game unit: 16 to one of the Level view's units.</summary>
    private const double Steps = 16;

    /// <summary>How far apart two heights and two sides may be for squares to be the same pool, in game units (as <see cref="BgdaWorldParts.JoinWater"/>).</summary>
    internal const double SameHeight = 0.3, SameSide = 0.6;

    /// <summary>
    /// Marks an element just read as water when it is a square of water. A piece without a mesh otherwise reads as one
    /// deleted in the editor; and a square has no mesh or texture of its own to refer to.
    /// </summary>
    public static void Mark(WorldElement element)
    {
        if ((element.RawFlags & Flag) == 0 || element.DataInfo is not { VifDataLength: 0 }) return;
        element.IsWater = true;
        element.IsDeleted = false;
        element.DataInfo = null;
    }

    /// <summary>True for a flat film (<see cref="FilmFlag"/>).</summary>
    public static bool IsFilm(WorldElement square) => (square.RawFlags & FilmFlag) != 0;

    /// <summary>
    /// The sheet of a square in the Level view's units, as the game draws it: flat, at the height of its position, and as deep
    /// as its bounds are wide.
    /// </summary>
    public static Rect3D Sheet(WorldElement square)
    {
        var b = square.BoundingBox;
        return new Rect3D(b.X / Units, b.Y / Units, square.Position.Z, b.SizeX / Units, b.SizeX / Units, 0);
    }

    /// <summary>The box around several squares, in the Level view's units (empty for none).</summary>
    public static Rect3D Box(IEnumerable<WorldElement> squares)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
        foreach (var square in squares)
        {
            var s = Sheet(square);
            (x0, y0, z0) = (Math.Min(x0, s.X), Math.Min(y0, s.Y), Math.Min(z0, s.Z));
            (x1, y1, z1) = (Math.Max(x1, s.X + s.SizeX), Math.Max(y1, s.Y + s.SizeY), Math.Max(z1, s.Z));
        }

        return x1 < x0 ? Rect3D.Empty : new Rect3D(x0, y0, z0, x1 - x0, y1 - y0, z1 - z0);
    }

    /// <summary>
    /// The pool <paramref name="square"/> is part of: the water at its height that can be reached from it across
    /// touching sides. A film and rippling water aren't one pool. In the order of <paramref name="level"/>.
    /// </summary>
    public static List<WorldElement> Pool(IEnumerable<WorldElement> level, WorldElement square)
    {
        var film = IsFilm(square);
        var height = square.Position.Z;
        var all = level.Where(e => e.IsWater && !e.IsDeleted && IsFilm(e) == film && Math.Abs(e.Position.Z - height) * Units <= SameHeight).ToList();
        var pool = new HashSet<WorldElement>(ReferenceEqualityComparer.Instance) { square };
        var left = all.Where(e => !ReferenceEquals(e, square)).Select(e => (Element: e, Sheet: Sheet(e))).ToList();
        var next = new Queue<Rect3D>();
        next.Enqueue(Sheet(square));
        while (next.Count > 0 && left.Count > 0)
        {
            var from = next.Dequeue();
            left.RemoveAll(other =>
            {
                if (!Touch(from, other.Sheet)) return false;
                pool.Add(other.Element);
                next.Enqueue(other.Sheet);
                return true;
            });
        }

        return all.Where(pool.Contains).ToList();
    }

    /// <summary>Whether two sheets share part of a side, or overlap; meeting at a corner isn't enough.</summary>
    private static bool Touch(in Rect3D a, in Rect3D b)
    {
        const double near = SameSide / Units;
        var x = Math.Min(a.X + a.SizeX, b.X + b.SizeX) - Math.Max(a.X, b.X);      // how much they share along each axis
        var y = Math.Min(a.Y + a.SizeY, b.Y + b.SizeY) - Math.Max(a.Y, b.Y);
        return x >= -near && y >= -near && (x > near || y > near);
    }

    /// <summary>
    /// The nearest move to <paramref name="move"/> (in the Level view's units) that the file can hold for all of
    /// <paramref name="squares"/>: whole sixteenths, so that every square of a pool moves by exactly the same, and no
    /// square further out than a position can say (8,191 of the game's units).
    /// </summary>
    public static Vector3D Step(IReadOnlyCollection<WorldElement> squares, Vector3D move)
    {
        if (squares.Count == 0) return new Vector3D(0, 0, 0);
        return new Vector3D(
            Axis(move.X, squares.Min(s => s.Position.X), squares.Max(s => s.Position.X)),
            Axis(move.Y, squares.Min(s => s.Position.Y), squares.Max(s => s.Position.Y)),
            Axis(move.Z, squares.Min(s => s.Position.Z), squares.Max(s => s.Position.Z)));

        static double Axis(double by, double least, double most)
        {
            double low = short.MinValue - Math.Round(least * Steps), high = short.MaxValue - Math.Round(most * Steps);
            return double.IsNaN(by) || low > high ? 0 : Math.Clamp(Math.Round(by * Steps), low, high) / Steps;
        }
    }

    /// <summary>Moves a square by <paramref name="step"/> (from <see cref="Step"/>).</summary>
    public static void Move(WorldElement square, Vector3D step) => Place(square, square.Position, square.BoundingBox, step);

    /// <summary>Puts a square <paramref name="step"/> away from where <paramref name="position"/> and <paramref name="bounds"/> have it (a drag goes from where it began).</summary>
    public static void Place(WorldElement square, Vector3D position, Rect3D bounds, Vector3D step)
    {
        square.Position = new Vector3D(position.X + step.X, position.Y + step.Y, position.Z + step.Z);
        square.BoundingBox = new Rect3D(bounds.X + (step.X * Units), bounds.Y + (step.Y * Units), bounds.Z + (step.Z * Units),
            bounds.SizeX, bounds.SizeY, bounds.SizeZ);
    }

    /// <summary>
    /// Where a copy of <paramref name="squares"/> goes beside them: straight on to the east, west, north or south,
    /// the first of these where the level has no water at that height yet (east when all have). A square's copy put there
    /// is joined to it, so copying makes a pool larger.
    /// </summary>
    public static Vector3D Beside(IReadOnlyList<WorldElement> level, IReadOnlyCollection<WorldElement> squares)
    {
        var box = Box(squares);
        if (box.IsEmpty) return new Vector3D(0, 0, 0);
        var sheets = level.Where(e => e.IsWater && !e.IsDeleted).Select(Sheet).ToList();
        const double inside = SameSide / Units;
        var steps = new[] { new Vector3D(box.SizeX, 0, 0), new Vector3D(-box.SizeX, 0, 0), new Vector3D(0, box.SizeY, 0), new Vector3D(0, -box.SizeY, 0) }
            .Select(v => Step(squares, v)).ToList();
        foreach (var step in steps)
        {
            double x = box.X + step.X, y = box.Y + step.Y;
            if (step.X == 0 && step.Y == 0) continue;
            if (!sheets.Any(s => Math.Abs(s.Z - box.Z) * Units <= SameHeight && s.X < x + box.SizeX - inside && s.X + s.SizeX > x + inside &&
                                 s.Y < y + box.SizeY - inside && s.Y + s.SizeY > y + inside)) return step;
        }

        return steps[0];
    }

    /// <summary>What lies under some water, from the level's collision (<see cref="Depth"/>).</summary>
    /// <param name="Floor">How much of the water has a floor below its surface to stand on (0 to 1).</param>
    /// <param name="Deepest">How far below the surface that floor goes, in game units (0 when there is none).</param>
    public readonly record struct Ground(double Floor, double Deepest);

    /// <summary>
    /// How deep the water is where someone can stand in it: the collision's floor under each 4 by 4 units of it that is
    /// below the surface and not blocked.
    /// </summary>
    /// <param name="map">The level's collision, seen from above.</param>
    /// <param name="sheets">The water's squares (<see cref="Sheet"/>): not the elements, as this is worked out beside the editor.</param>
    public static Ground Depth(BgdaCollisionMap map, IEnumerable<Rect3D> sheets)
    {
        int all = 0, floor = 0;
        var deepest = 0.0;
        foreach (var sheet in sheets)
        {
            double x0 = sheet.X * Units, y0 = sheet.Y * Units, side = sheet.SizeX * Units, height = sheet.Z * Units;
            for (var y = y0 + 2; y < y0 + side; y += 4)
            for (var x = x0 + 2; x < x0 + side; x += 4)
            {
                all++;
                var (gx, gy) = map.CellAt(x, y);
                if (!map.Contains(gx, gy)) continue;
                var i = map.IndexOf(gx, gy);
                if (!map.HasFloor(i) || map.Blocks(i) || map.Heights[i] >= height) continue;
                floor++;
                deepest = Math.Max(deepest, height - map.Heights[i]);
            }
        }

        return new Ground(all == 0 ? 0 : (double)floor / all, deepest);
    }

    // ── Saving ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>What <see cref="WriteRecords"/> did.</summary>
    internal readonly record struct Written(int Joined, int Added);

    /// <summary>A square as it is saved: its slot, how far it went from where the file had it, and who is beside it.</summary>
    private sealed class Square
    {
        public int Slot, Source;
        public bool Changed;                // moved, new, or without a record: may have come to lie beside others
        public short[] Beside = { -1, -1, -1, -1 };     // south, north, west, east: slots
        public short[]? Was;                // what its record in the file says; null for a copy, or without one
        public int Record;                  // where that is
        public (int X, int Y, int Z) Moved; // in quarter units
        public double X, Y, Z, Side;
    }

    /// <summary>
    /// Brings the squares' records (0x90 bytes at an element's mesh address: the squares to the south, north, west and
    /// east, a word of the game's and where the surface moves; <see cref="BgdaWorldParts.Water"/>) into line with where the
    /// squares lie now. Squares that moved alike stay joined; one that left its neighbours, or whose neighbour was
    /// deleted, is parted from them; and one that came to lie beside others of its size and height is joined to them. A
    /// copy gets a record of its own. Writes nothing when no water changed.
    /// </summary>
    /// <param name="original">The lump the elements were decoded from.</param>
    /// <param name="world">The lump being saved, its elements and their bounds written.</param>
    /// <param name="elements">The level's elements, in slot order.</param>
    /// <param name="append">Puts bytes after the lump, aligned, and returns their offset.</param>
    internal static Written WriteRecords(byte[] original, byte[] world, IReadOnlyList<WorldElement> elements, Func<byte[], int, int> append)
    {
        int originalCount = Get32(original, 0x00), originalArray = Get32(original, 0x24), array = Get32(world, 0x24);
        var squares = new List<Square>();
        var numbered = new Dictionary<int, Square>();       // by the number the file had it under
        var edited = false;
        for (var slot = 0; slot < elements.Count; slot++)
        {
            var element = elements[slot];
            if (!element.IsWater) continue;
            if (element.IsDeleted)
            {
                edited = true;
                continue;
            }

            int source = element.SourceIndex, now = array + (slot * ElementSize), was = originalArray + (source * ElementSize);
            if (source < 0 || source >= originalCount) continue;
            var square = new Square
            {
                Slot = slot, Source = source,
                X = BitConverter.ToSingle(world, now + 0x0C), Y = BitConverter.ToSingle(world, now + 0x10),
                Z = Get16(world, now + 0x2E) / 4.0, Side = BitConverter.ToSingle(world, now + 0x18) - BitConverter.ToSingle(world, now + 0x0C),
                Moved = (Get16(world, now + 0x2A) - Get16(original, was + 0x2A), Get16(world, now + 0x2C) - Get16(original, was + 0x2C),
                    Get16(world, now + 0x2E) - Get16(original, was + 0x2E)),
            };
            if (element.OriginalIndex == source)
            {
                numbered[source] = square;
                square.Record = Get32(original, was);
                square.Was = ReadBeside(original, square.Record, originalCount, originalArray);     // Build Area's first version wrote none: it gets one
            }

            var moved = square.Moved != (0, 0, 0);
            edited |= moved || element.OriginalIndex != source;
            square.Changed = moved || square.Was == null;
            squares.Add(square);
        }

        if (!edited) return default;

        // What still holds of what the file says: the two are both there, and as far apart as they were.
        int joined = 0, added = 0;
        foreach (var square in squares)
        {
            for (var side = 0; side < 4; side++)
            {
                if (square.Was == null || square.Was[side] < 0) continue;
                if (numbered.TryGetValue(square.Was[side], out var other) && other.Moved == square.Moved && other.Slot <= short.MaxValue)
                    square.Beside[side] = (short)other.Slot;
            }
        }

        foreach (var square in squares)
        {
            if (!square.Changed || square.Slot > short.MaxValue || square.Beside.All(n => n >= 0)) continue;
            foreach (var other in squares)
            {
                if (ReferenceEquals(other, square) || Math.Abs(other.Z - square.Z) > SameHeight || Math.Abs(other.Side - square.Side) > SameSide ||
                    other.Slot > short.MaxValue) continue;
                double dx = other.X - square.X, dy = other.Y - square.Y;
                bool At(double x, double y) => Math.Abs(dx - (x * square.Side)) < SameSide && Math.Abs(dy - (y * square.Side)) < SameSide;
                var side = At(0, -1) ? 0 : At(0, 1) ? 1 : At(-1, 0) ? 2 : At(1, 0) ? 3 : -1;
                if (side < 0 || square.Beside[side] >= 0 || other.Beside[side ^ 1] >= 0) continue;
                square.Beside[side] = (short)other.Slot;
                other.Beside[side ^ 1] = (short)square.Slot;
                joined++;
            }
        }

        foreach (var square in squares)
        {
            if (square.Was != null)
            {
                if (square.Beside.SequenceEqual(square.Was)) continue;
                for (var side = 0; side < 4; side++) Put16(world, square.Record + (side * 2), square.Beside[side]);
                continue;
            }

            var record = new byte[BgdaWorldParts.Water.Size];
            for (var side = 0; side < 4; side++) Put16(record, side * 2, square.Beside[side]);
            var from = Get32(original, originalArray + (square.Source * ElementSize));
            if (ReadBeside(original, from, originalCount, originalArray) != null) Buffer.BlockCopy(original, from + 0x10, record, 0x10, record.Length - 0x10);
            else Array.Fill(record, (byte)0xFF, 0x10, record.Length - 0x10);
            Put32(world, array + (square.Slot * ElementSize), append(record, 16));
            added++;
        }

        return new Written(joined, added);
    }

    /// <summary>The four numbers of the record at <paramref name="at"/>, or null when it isn't one: it runs past the file, or names something that isn't water.</summary>
    private static short[]? ReadBeside(byte[] world, int at, int count, int array)
    {
        if (at <= 0 || at + BgdaWorldParts.Water.Size > world.Length) return null;
        var beside = new short[4];
        for (var side = 0; side < 4; side++)
        {
            var n = beside[side] = Get16(world, at + (side * 2));
            if (n == -1) continue;
            if (n < 0 || n >= count) return null;
            var o = array + (n * ElementSize);
            if ((Get32(world, o + 0x30) & Flag) == 0 || Get32(world, o + 8) != 0) return null;
        }

        return beside;
    }
}
