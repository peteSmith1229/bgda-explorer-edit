// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/World/BgdaArea.Doors.cs
//
// A piece of a level made into one that swings: a door, or anything else on a hinge (the bookcase in the physician's house of the Fellowship mod).
//
// How the game does it (SLES_506.72). A DoorSwing object takes the nearest free entry of the level's door list within 80 units (0x1467E8) and has that
// entry's collision record stand in the way (0x14E878). When it opens, the record goes off at once and the piece turns about its hinge (0x1AF510, 0x146B98):
// 116 degrees in the first second, a little further, and back to rest at 122. The way round goes by the piece's own axes: with the leaf lying along its
// -Y, as the game's own doors are made, it swings away from player 1; with the leaf along its +Y it swings towards him, whichever side he is on.
//
// So the mesh is written again about the hinge, and the element carries the turn that sets it back in its place.
// ═══════════════════════════════════════════════════════════════════════════════
using System.IO;

namespace JetBlackEngineLib.Data.World;

public sealed partial class BgdaArea
{
    /// <summary>How far, in degrees, the game turns a door before it comes to rest, and the furthest it goes on the way.</summary>
    public const double DoorRests = 122, DoorFurthest = 140;

    /// <summary>The furthest a <c>DoorSwing</c> object may be from the hinge of the piece it turns.</summary>
    public const double DoorSwingReach = 80;

    /// <summary>What <see cref="MakeDoor"/> did.</summary>
    public sealed class DoorReport
    {
        public BgdaWorldParts.Door Door = new();

        /// <summary>The hinge: the edge the piece turns on, at its foot.</summary>
        public (double X, double Y, double Z) Hinge;

        /// <summary>The way the shut leaf lies from its hinge, in degrees (0 is +X), to the nearest quarter turn.</summary>
        public int Leaf;

        /// <summary>From the hinge to the piece's furthest corner, seen from above.</summary>
        public double Reach;

        /// <summary>Cells of the level's collision that had the piece in them and are floor now, and cells the shut door closes.</summary>
        public int CellsCleared, CellsClosed;

        /// <summary>The object that turns it.</summary>
        public ObjectData Object = ObjectData.Empty;
    }

    /// <summary>The corners of a piece's box seen from above and the middles of its sides: where a hinge is likely to be.</summary>
    public static IReadOnlyList<(double X, double Y)> HingePlaces(BgdaWorldParts.Element element)
    {
        var b = element.Bounds;
        double mx = (b[0] + b[3]) / 2.0, my = (b[1] + b[4]) / 2.0;
        return new (double, double)[] { (b[0], b[1]), (b[3], b[1]), (b[0], b[4]), (b[3], b[4]), (mx, b[1]), (mx, b[4]), (b[0], my), (b[3], my) };
    }

    /// <summary>Why a piece can't be made into a door, or null.</summary>
    public string? DoorProblem(int element)
    {
        if (element < 0 || element >= World.Elements.Count) return $"The level has no piece {element}.";
        var e = World.Elements[element];
        if (World.Doors.Any(d => d.Pieces.Any(p => ReferenceEquals(p, e)))) return $"Piece {element} swings already: it needs only a DoorSwing object at its hinge.";
        if (e.Water != null) return $"Piece {element} is water.";
        if (e.Model != null || e.Mesh.Length == 0) return $"Piece {element} has no shape of its own in the level, so it can't be hung on a hinge.";
        return null;
    }

    /// <summary>
    /// Hangs a piece on a hinge at (<paramref name="hingeX"/>, <paramref name="hingeY"/>) and puts a <c>DoorSwing</c> object there. The piece stays
    /// where it is until the door opens. It opens away from player 1, or with <paramref name="towards"/> towards him. Its cells in the level's own
    /// collision become floor, and the door gets a record of its own that is there only while it is shut.
    /// </summary>
    /// <param name="properties">The object's settings, such as <c>key=@quest04</c>; with <c>callName=NAME</c> only a script opens it.</param>
    public DoorReport MakeDoor(int element, double hingeX, double hingeY, bool towards = false, IEnumerable<string>? properties = null)
    {
        if (DoorProblem(element) is { } problem) throw new InvalidOperationException(problem);
        var e = World.Elements[element];
        var drawn = BgdaPieceMesh.Triangles(e.Mesh);
        if (drawn.Count == 0) throw new InvalidOperationException($"Piece {element} draws nothing.");
        var b = e.Bounds;
        double aside = Math.Max(Math.Max(b[0] - hingeX, hingeX - b[3]), Math.Max(b[1] - hingeY, hingeY - b[4]));
        if (aside > 16) throw new InvalidOperationException($"The hinge is {aside:0} units from piece {element}: put it on the piece's edge.");

        // everything in quarter units from here, as the file has it
        int hx = (int)Math.Round(hingeX * 4), hy = (int)Math.Round(hingeY * 4);
        double foot = drawn.SelectMany(t => BgdaPieceMesh.Place(e, t)).Min(p => p.Z);
        var hz = (int)Math.Round(foot * 4);
        double toX = ((b[0] + b[3]) / 2.0) - hingeX, toY = ((b[1] + b[4]) / 2.0) - hingeY;
        if (Math.Max(Math.Abs(toX), Math.Abs(toY)) < 2) throw new InvalidOperationException("The hinge is in the middle of the piece: put it at one of its sides.");
        var leaf = Math.Abs(toX) >= Math.Abs(toY) ? (toX > 0 ? 0 : 2) : (toY > 0 ? 1 : 3);      // quarter turns from +X
        var turn = (leaf + (towards ? 3 : 1)) % 4;                                              // the leaf along the mesh's -Y, or its +Y
        var (cosine, sine) = turn switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
        var (px, py) = ((cosine * hx) + (sine * hy), (-sine * hx) + (cosine * hy));
        if (new[] { px, py, hz }.Any(v => v is < short.MinValue or > short.MaxValue)) throw new InvalidOperationException("That place is too far from the level's origin for a door (8,191 units at most).");
        var hung = Hang(e, element, drawn, hx, hy, hz, cosine, sine, out var reach);

        // the leaf's own record, about the hinge
        int rx = (int)Math.Round(hx / 4.0), ry = (int)Math.Round(hy / 4.0);
        var record = RecordOf(new[] { hung }, BgdaPieceCollision.Shape, out var closed)
                     ?? throw new InvalidOperationException($"Piece {element} is less than {LowestObstacle:0} units tall: nothing that low is a door.");
        (record.X, record.Y) = ((short)rx, (short)ry);
        record.MinX = (short)(record.MinX + rx - 16);
        record.MinY = (short)(record.MinY + ry - 16);
        record.MaxX = (short)(record.MaxX + rx + 16);
        record.MaxY = (short)(record.MaxY + ry + 16);

        var report = new DoorReport { Hinge = (hx / 4.0, hy / 4.0, hz / 4.0), Leaf = leaf * 90, Reach = reach, CellsClosed = closed, CellsCleared = ClearUnder(e) };
        var before = (float[])e.Bounds.Clone();
        (e.Mesh, e.MeshKey, e.Flags, e.Sin) = (hung.Mesh, hung.MeshKey, hung.Flags, hung.Sin);
        (e.Position[0], e.Position[1], e.Position[2]) = ((short)px, (short)py, (short)hz);
        // the game leaves a piece out by its box, so the box holds every place it swings through
        e.Bounds = new[] { (float)(hx / 4.0 - reach), (float)(hy / 4.0 - reach), before[2], (float)(hx / 4.0 + reach), (float)(hy / 4.0 + reach), before[5] };
        if (Textures.TryGetValue(e, out var texture) && texture.Cell != CellOf(e.Bounds)) Textures[e] = Bring(texture, CellOf(e.Bounds));
        World.Records.Add(record);
        _pathChanged.Add((before[0], before[1], before[3], before[4]));
        report.Door = new BgdaWorldParts.Door { Pieces = new List<BgdaWorldParts.Element> { e }, X = e.Position[0], Y = e.Position[1], Z = e.Position[2], Cos = (short)(cosine * 32767), Sin = e.Sin, Record = record };
        World.Doors.Add(report.Door);
        report.Object = new ObjectData("DoorSwing", 0, new[] { hx / 4f, hy / 4f, hz / 4f }, properties?.ToList() ?? new List<string>());
        Objects.Add(report.Object);
        ObjectsChanged();
        return report;
    }

    /// <summary>
    /// The piece as it is drawn, written again about a hinge at (<paramref name="hx"/>, <paramref name="hy"/>, <paramref name="hz"/>), in quarter
    /// units: its mesh is relative to the hinge and turned back by the quarter turn that the element carries.
    /// </summary>
    /// <param name="reach">From the hinge to the piece's furthest corner, seen from above.</param>
    private BgdaWorldParts.Element Hang(BgdaWorldParts.Element e, int element, List<BgdaPieceMesh.Triangle> drawn, int hx, int hy, int hz, int cosine, int sine, out double reach)
    {
        (int X, int Y) Back(int x, int y) => ((cosine * x) + (sine * y), (-sine * x) + (cosine * y));      // from the level's axes to the mesh's
        var place = BgdaPieceMesh.Turn(e.Flags, e.Sin);
        var mirrored = (place.A * place.D) - (place.B * place.C) < 0;
        var ids = new Dictionary<(int, int, int, int, int, int), int>();
        var points = new List<short[]>();
        var directions = new List<sbyte[]>();
        var triangles = new List<BgdaPieceWriter.Corner[]>();
        var furthest = 0.0;

        BgdaPieceWriter.Corner Corner(short[] at, sbyte[]? normal, (short U, short V) uv)
        {
            var w = BgdaPieceMesh.Place(e, at);
            furthest = Math.Max(furthest, Math.Sqrt(Math.Pow(w.X - (hx / 4.0), 2) + Math.Pow(w.Y - (hy / 4.0), 2)));
            var (x, y) = Back((int)Math.Round(w.X * 4) - hx, (int)Math.Round(w.Y * 4) - hy);
            var z = (int)Math.Round(w.Z * 4) - hz;
            double nx = normal?[0] ?? 0, ny = normal?[1] ?? 0;
            var (dx, dy) = Back((int)Math.Round((place.A * nx) + (place.B * ny)), (int)Math.Round((place.C * nx) + (place.D * ny)));
            var key = (x, y, z, Math.Clamp(dx, -127, 127), Math.Clamp(dy, -127, 127), (int)(normal?[2] ?? 127));
            if (!ids.TryGetValue(key, out var id))
            {
                if (new[] { x, y, z }.Any(v => v is < short.MinValue or > short.MaxValue)) throw new InvalidOperationException($"Piece {element} is too big for a door.");
                ids[key] = id = points.Count;
                points.Add(new[] { (short)x, (short)y, (short)z });
                directions.Add(new[] { (sbyte)key.Item4, (sbyte)key.Item5, (sbyte)key.Item6 });
            }

            return new BgdaPieceWriter.Corner(id, uv.U, uv.V);
        }

        foreach (var t in drawn)
        {
            var (p, q, s) = (Corner(t.A, t.NormalA, t.UvA), Corner(t.B, t.NormalB, t.UvB), Corner(t.C, t.NormalC, t.UvC));
            triangles.Add(mirrored ? new[] { p, s, q } : new[] { p, q, s });
        }

        var hung = new BgdaWorldParts.Element
        {
            Mesh = BgdaPieceWriter.Write(points, directions, triangles, e.Mesh), MeshKey = World.NewMeshKey(),
            Flags = (e.Flags & 0xFFFF & ~0x41u) | 0x22u | ((uint)((cosine * 32767) & 0xFFFF) << 16), Sin = (short)(sine * 32767),
        };
        hung.Position[2] = (short)hz;
        hung.Bounds = BgdaPieceMesh.Bounds(hung)!;
        reach = furthest;
        return hung;
    }

    // ── pieces that are gone at a stroke ──

    /// <summary>What <see cref="MakeVanish"/> did.</summary>
    public sealed class VanishReport
    {
        public BgdaWorldParts.Door Door = new();

        /// <summary>The hinge, far outside the level, where the object stands.</summary>
        public (double X, double Y, double Z) Hinge;

        /// <summary>The pieces' numbers from now on: a door's pieces lie one after the other in the level's list, so these have moved to its end.</summary>
        public IReadOnlyList<int> Pieces = Array.Empty<int>();

        /// <summary>How far the nearest of them has gone after one frame.</summary>
        public double FirstFrame;

        /// <summary>Cells of the level's collision that are floor once the pieces are gone.</summary>
        public int CellsOpened;

        /// <summary>The object that takes them away.</summary>
        public ObjectData Object = ObjectData.Empty;
    }

    /// <summary>How far a piece's hinge is from it when it is to be gone at a stroke, and how far the game turns a door in its first frame, in degrees.</summary>
    private const double VanishHinge = 7000, FirstTurn = 3.3;

    /// <summary>
    /// Makes pieces that are gone in a single frame when the level's script says so (<c>callScript("*NAME", 0)</c>): glass that breaks, a wall that falls. The game
    /// has nothing for that, but it has doors: hung on a hinge 7,000 units away, a piece is 400 units off after one frame and never comes back into the picture.
    /// What is to be left behind has to be there from the start, inside the pieces, or be a prop the script shows. A level that isn't kept in the saved game has them
    /// back on the next visit, so its script has to take them away again as the heroes come in.
    /// </summary>
    /// <param name="ground">What stops heroes there goes with the pieces. Without it the ground stays as it is.</param>
    public VanishReport MakeVanish(IReadOnlyList<int> elements, string callName, bool ground)
    {
        if (elements.Count == 0) throw new InvalidOperationException("Pick the pieces that are to vanish.");
        foreach (var number in elements)
        {
            if (DoorProblem(number) is { } problem) throw new InvalidOperationException(problem);
        }

        var pieces = elements.Distinct().Select(n => World.Elements[n]).ToList();
        var drawn = pieces.Select(e => BgdaPieceMesh.Triangles(e.Mesh)).ToList();
        if (drawn.FindIndex(d => d.Count == 0) is >= 0 and var empty) throw new InvalidOperationException($"Piece {elements[empty]} draws nothing.");
        double x0 = pieces.Min(e => e.Bounds[0]), x1 = pieces.Max(e => e.Bounds[3]), y0 = pieces.Min(e => e.Bounds[1]), y1 = pieces.Max(e => e.Bounds[4]);
        const double most = short.MaxValue / 4.0;

        // on the side where the level's middle is, so that neither the hinge nor the way to it is too far for the file's numbers
        var hingeX = Math.Round((x0 + x1) / 2.0 > 0 ? x1 - VanishHinge : x0 + VanishHinge);
        var hingeY = Math.Round((y0 + y1) / 2.0);
        if (Math.Abs(hingeX) > most || Math.Max(Math.Abs(x0 - hingeX), Math.Abs(x1 - hingeX)) > most)
        {
            throw new InvalidOperationException("These pieces lie too far apart to vanish together. Take fewer at a time.");
        }

        int hx = (int)hingeX * 4, hy = (int)hingeY * 4;
        double foot = drawn.SelectMany((d, i) => d.SelectMany(t => BgdaPieceMesh.Place(pieces[i], t))).Min(p => p.Z);
        var hz = (int)Math.Round(foot * 4);
        var hung = pieces.Select((e, i) => Hang(e, elements[i], drawn[i], hx, hy, hz, 1, 0, out _)).ToList();
        var report = new VanishReport { Hinge = (hingeX, hingeY, hz / 4.0) };

        BgdaWorldParts.Record record;
        if (ground)
        {
            record = RecordOf(hung, BgdaPieceCollision.Shape, out _) ?? throw new InvalidOperationException($"These pieces are less than {LowestObstacle:0} units tall: they stop nobody, so leave the ground as it is.");
            foreach (var e in pieces) report.CellsOpened += ClearUnder(e);
            (record.X, record.Y) = ((short)hingeX, (short)hingeY);
            (record.MinX, record.MinY) = ((short)(record.MinX + hingeX - 16), (short)(record.MinY + hingeY - 16));
            (record.MaxX, record.MaxY) = ((short)(record.MaxX + hingeX + 16), (short)(record.MaxY + hingeY + 16));
        }
        else
        {
            record = Nothing((pieces[0].Bounds[0] + pieces[0].Bounds[3]) / 2.0, (pieces[0].Bounds[1] + pieces[0].Bounds[4]) / 2.0);
        }

        for (var i = 0; i < pieces.Count; i++)
        {
            var e = pieces[i];
            (e.Mesh, e.MeshKey, e.Flags, e.Sin) = (hung[i].Mesh, hung[i].MeshKey, hung[i].Flags, hung[i].Sin);
            (e.Position[0], e.Position[1], e.Position[2]) = ((short)hx, (short)hy, (short)hz);
            World.Elements.Remove(e);
            World.Elements.Add(e);
            if (ground) _pathChanged.Add((e.Bounds[0], e.Bounds[1], e.Bounds[3], e.Bounds[4]));
        }

        World.Records.Add(record);
        report.Door = new BgdaWorldParts.Door { Pieces = pieces, X = (short)hx, Y = (short)hy, Z = (short)hz, Cos = short.MaxValue, Sin = 0, Record = record };
        World.Doors.Add(report.Door);
        report.Pieces = Enumerable.Range(World.Elements.Count - pieces.Count, pieces.Count).ToList();
        report.FirstFrame = Math.Min(Math.Abs(hingeX - x0), Math.Abs(hingeX - x1)) * Math.Sin(FirstTurn * Math.PI / 180.0);
        report.Object = new ObjectData("DoorSwing", 0, new[] { hx / 4f, hy / 4f, hz / 4f }, new List<string> { "callName=" + callName, "sound=none" });
        Objects.Add(report.Object);
        ObjectsChanged();
        return report;
    }

    /// <summary>A record that changes nothing: the game puts out a door's record as it opens, so each has to have one. Its one cell has no floor.</summary>
    private static BgdaWorldParts.Record Nothing(double x, double y)
    {
        short cx = (short)Math.Floor(x), cy = (short)Math.Floor(y);
        return new BgdaWorldParts.Record
        {
            MinX = (short)(cx - 16), MinY = (short)(cy - 16), MaxX = (short)(cx + 16), MaxY = (short)(cy + 16), X = cx, Y = cy,
            Patch = new BgdaWorldParts.Patch { Width = 1, Height = 1, Cells = new[] { (short)(BgdaWorldParts.Patch.NoFloor << 4) } }
        };
    }
}
