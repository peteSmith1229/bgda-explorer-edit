using System.IO;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.World;

/// <summary>A piece lifted out of a level, on its own: its mesh, its turn and place, and its texture.</summary>
public sealed class BgdaPiece
{
    /// <summary>Where it came from, for the person: "thieves1 #162".</summary>
    public string From = "";

    public byte[] Mesh = Array.Empty<byte>();
    public string? Model;
    public uint Flags;
    public short Sin;
    public short[] Position = new short[3];
    public float[] Bounds = new float[6];

    /// <summary>Its number in the level it was lifted out of, or -1.</summary>
    public int Element = -1;

    /// <summary>Its texture, or null for a piece that stands for a model of another archive.</summary>
    public BgdaArea.AreaTexture? Texture;

    /// <summary>For a square of water: where its surface moves (<see cref="BgdaWorldParts.Water.Moves"/>).</summary>
    public byte[]? WaterMoves;

    /// <summary>True to give the piece a copy of the texture that is its alone (for a picture painted for its place).</summary>
    public bool OwnTexture;

    /// <summary>The picture to give that copy, or null.</summary>
    public byte[]? OwnPicture;
}

/// <summary>How a piece set down in a level stops the heroes.</summary>
public enum BgdaPieceCollision
{
    /// <summary>It doesn't: plates, candles, rugs.</summary>
    None,

    /// <summary>By its own shape, as high as it stands at each place.</summary>
    Shape,

    /// <summary>By the box round it: for things with thin legs a hero shouldn't squeeze between.</summary>
    Box,

    /// <summary>By what stops a hero there in the level it comes from: for whole rooms (<see cref="BgdaArea.BringGround"/>).</summary>
    OwnLevel,
}

/// <summary>
/// A Dark Alliance level opened for building: its <c>.world</c> as parts, its textures cell by cell, its objects
/// and its text. Pieces from other levels can be set down in it and holes cut in its pieces;
/// <see cref="Save"/> writes the level's GOB and TEX whole.
/// </summary>
/// <remarks>
/// The Level view changes a level in place and leaves what it doesn't touch where it is. This class writes the
/// level again from its parts (<see cref="BgdaWorldParts"/>), which is what taking pieces from other levels needs:
/// their meshes and textures have to go in. A texture cell nothing was added to keeps its chunk's bytes.
/// </remarks>
public sealed partial class BgdaArea
{
    /// <summary>A texture of the level: where its bits are, and the picture to give it when the level is saved.</summary>
    public sealed class AreaTexture
    {
        public BgdaWorldTex.Chunk Chunk = new();
        public BgdaWorldTex.Texture Texture = new();

        /// <summary>RGBA of the texture's picture (its size rounded up to whole 16-pixel blocks) to write in its place, or null.</summary>
        public byte[]? Picture;

        /// <summary>What it is a copy of ("tavern:49,50:0x80"): one copy of a texture is enough in a cell.</summary>
        public string Origin = "";

        /// <summary>The cell whose chunk it is in.</summary>
        public (int X, int Y) Cell;

        /// <summary>Its number in the chunk last written or read.</summary>
        public int Number;
    }

    private sealed class CellState
    {
        public List<AreaTexture> Textures = new();
        public byte[]? Original;
        public int OriginalAt = int.MaxValue;
        public bool Changed;
    }

    /// <summary>The level's name in lower case: "tavern2".</summary>
    public string Name { get; }

    public BgdaWorldParts World { get; private set; } = new();

    /// <summary>The level archive's files other than the <c>.world</c>.</summary>
    public List<(string Name, byte[] Data)> Files { get; } = new();

    /// <summary>The GOB's other archives, in the GOB's order; the level's own goes back where it was.</summary>
    public List<(string Name, byte[] Data)> Archives { get; } = new();

    /// <summary>The name of the <c>.world</c> in the level archive.</summary>
    public string WorldEntry { get; private set; } = "";

    /// <summary>Each piece's texture (none for a piece that stands for a model, or whose texture couldn't be found).</summary>
    public Dictionary<BgdaWorldParts.Element, AreaTexture> Textures { get; } = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<(int X, int Y), CellState> _cells = new();
    private readonly Dictionary<byte[], long> _meshKeys = new(ReferenceEqualityComparer.Instance);
    private readonly List<(double X0, double Y0, double X1, double Y1)> _pathChanged = new();
    private readonly List<(double X0, double Y0, double X1, double Y1)> _pathOpened = new();
    private int _levelArchiveAt;
    private List<ObjectData>? _objects;
    private short _objectFlags;
    private bool _objectsChanged;

    /// <summary>True when the path grid is to be made whole from the collision at the next save (a level made from nothing).</summary>
    public bool PathFromNothing { get; set; }

    private BgdaArea(string name) => Name = name.ToLowerInvariant();

    public const string ObjectsEntry = "objects.ob";

    // ── opening ──

    /// <summary>
    /// Opens a level from its two files. Throws <see cref="InvalidDataException"/> when they aren't a Dark Alliance
    /// level this class can carry.
    /// </summary>
    public static BgdaArea Open(string name, byte[] gob, byte[] tex)
    {
        var area = new BgdaArea(name);
        var gobFile = new GobFile(EngineVersion.DarkAlliance, area.Name + ".gob", gob);
        var levelKey = gobFile.Directory.Keys.FirstOrDefault(k => k.Equals(area.Name + ".lmp", StringComparison.OrdinalIgnoreCase))
                       ?? throw new InvalidDataException($"The GOB has no archive named {area.Name}.lmp, so it isn't the level \"{area.Name}\".");
        var at = 0;
        byte[]? world = null;
        foreach (var (key, lmp) in gobFile.Directory)
        {
            if (key != levelKey)
            {
                area.Archives.Add((key, lmp.GetRawData()));
                at++;
                continue;
            }

            area._levelArchiveAt = at;
            lmp.EnsureDirectory();
            foreach (var entry in lmp.EffectiveEntryNames())
            {
                var data = lmp.GetEntryBytes(entry) ?? Array.Empty<byte>();
                if (world == null && entry.EndsWith(".world", StringComparison.OrdinalIgnoreCase))
                {
                    world = data;
                    area.WorldEntry = entry;
                }
                else
                {
                    area.Files.Add((entry, data));
                }
            }
        }

        if (world == null) throw new InvalidDataException($"{levelKey} has no .world file.");
        area.World = BgdaWorldParts.Read(world);
        foreach (var (cell, (offset, size)) in area.World.Tex)
        {
            if (size <= 0) continue;
            if (offset < 0 || (long)offset + size > tex.Length) throw new InvalidDataException("The texture file is shorter than the level says.");
            var bytes = tex.AsSpan(offset, size).ToArray();
            var chunk = BgdaWorldTex.Parse(bytes);
            var state = new CellState { Original = bytes, OriginalAt = offset };
            foreach (var texture in chunk.Textures)
            {
                state.Textures.Add(new AreaTexture
                {
                    Chunk = chunk, Texture = texture, Cell = cell, Number = texture.Number,
                    Origin = $"{area.Name}:{cell.X},{cell.Y}:0x{texture.Number:X}",
                });
            }

            area._cells[cell] = state;
        }

        foreach (var element in area.World.Elements)
        {
            if (element.Model != null) continue;
            var cell = (element.TexCell % 100, element.TexCell / 100);
            if (area._cells.TryGetValue(cell, out var state) && state.Textures.FirstOrDefault(t => t.Number == element.TexNum) is { } found)
            {
                area.Textures[element] = found;
            }
        }

        return area;
    }

    /// <summary>A level with nothing in it yet, to be filled and saved.</summary>
    public static BgdaArea Empty(string name, string worldEntry)
    {
        var area = new BgdaArea(name) { WorldEntry = worldEntry, PathFromNothing = true };
        area._objects = new List<ObjectData>();
        area._objectsChanged = true;
        return area;
    }

    // ── objects and text ──

    /// <summary>The level's objects. Call <see cref="ObjectsChanged"/> after changing the list or an object in it.</summary>
    public List<ObjectData> Objects
    {
        get
        {
            if (_objects != null) return _objects;
            var data = File(ObjectsEntry);
            if (data == null || data.Length < 8)
            {
                _objects = new List<ObjectData>();
            }
            else
            {
                _objects = ObDecoder.Decode(data, 0, data.Length);
                _objectFlags = BitConverter.ToInt16(data, 2);
            }

            return _objects;
        }
    }

    public void ObjectsChanged() => _objectsChanged = true;

    /// <summary>A file of the level archive, or null.</summary>
    public byte[]? File(string entry)
    {
        var i = Files.FindIndex(f => f.Name.Equals(entry, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? null : Files[i].Data;
    }

    /// <summary>Puts a file in the level archive, in place of one of the same name.</summary>
    public void SetFile(string entry, byte[] data)
    {
        var i = Files.FindIndex(f => f.Name.Equals(entry, StringComparison.OrdinalIgnoreCase));
        if (i < 0) Files.Add((entry, data));
        else Files[i] = (Files[i].Name, data);
    }

    /// <summary>
    /// Gives a text key its words in the level's own text files (English, French, German, Italian, Spanish), making
    /// the files when the level has none. A language given no text gets the English.
    /// </summary>
    public void SetText(string key, IReadOnlyList<string?> texts)
    {
        if (LevelTextCheck(key) is { } problem) throw new ArgumentException(problem, nameof(key));
        for (var language = 0; language < Dialogue.LevelText.Languages.Count; language++)
        {
            var entry = Name + Dialogue.LevelText.Languages[language].Suffix + ".uni";
            var text = (language < texts.Count ? texts[language] : null) ?? texts[0] ?? "";
            var existing = File(entry);
            var file = existing == null ? new UniTextFile(new List<(string Key, string Text)>()) : UniTextFile.Read(existing);
            file.Set(key, text);
            SetFile(entry, file.ToArray());
        }
    }

    private static string? LevelTextCheck(string key) => Dialogue.LevelText.CheckKey(key);

    // ── textures ──

    /// <summary>The texture cell a piece with these bounds belongs to: the one its middle stands in.</summary>
    public (int X, int Y) CellOf(float[] bounds)
    {
        var side = World.TexCellSize;
        return ((int)Math.Floor((bounds[0] + bounds[3]) / 2.0 / side) + 50, (int)Math.Floor((bounds[1] + bounds[4]) / 2.0 / side) + 50);
    }

    /// <summary>The level's textures of a cell, in the order its chunk has them.</summary>
    public IReadOnlyList<AreaTexture> CellTextures((int X, int Y) cell) =>
        _cells.TryGetValue(cell, out var state) ? state.Textures : Array.Empty<AreaTexture>();

    /// <summary>The cells that have a chunk.</summary>
    public IEnumerable<(int X, int Y)> Cells => _cells.Keys;

    /// <summary>Marks a texture's picture as changed, so its chunk is written again.</summary>
    public void Repaint(AreaTexture texture, byte[] rgba)
    {
        if (rgba.Length != texture.Texture.PictureWidth * texture.Texture.PictureHeight * 4)
        {
            throw new ArgumentException($"The picture must be {texture.Texture.PictureWidth} × {texture.Texture.PictureHeight} pixels.", nameof(rgba));
        }

        texture.Picture = rgba;
        _cells[texture.Cell].Changed = true;
    }

    /// <summary>
    /// A copy of a texture in a cell of this level, for a piece that stands there: the one already there when the
    /// cell has a copy of the same texture.
    /// </summary>
    public AreaTexture Bring(AreaTexture source, (int X, int Y) cell, bool ownCopy = false)
    {
        if (!_cells.TryGetValue(cell, out var state)) _cells[cell] = state = new CellState();
        if (!ownCopy && state.Textures.FirstOrDefault(t => t.Origin == source.Origin && t.Picture == source.Picture) is { } same) return same;
        var copy = new AreaTexture
        {
            Chunk = source.Chunk, Texture = source.Texture, Picture = source.Picture, Cell = cell,
            Origin = ownCopy ? $"{source.Origin}#{state.Textures.Count}" : source.Origin,
        };
        state.Textures.Add(copy);
        state.Changed = true;
        return copy;
    }

    private readonly Dictionary<string, AreaTexture> _tinted = new();

    /// <summary>
    /// A texture with its colours multiplied channel by channel: a piece painted for one level's light, made to sit
    /// in another's. The same texture and gains give the same result, so pieces that share a texture still share it.
    /// </summary>
    public AreaTexture Tinted(AreaTexture source, double red, double green, double blue)
    {
        if (Math.Abs(red - 1) < 0.005 && Math.Abs(green - 1) < 0.005 && Math.Abs(blue - 1) < 0.005) return source;
        var key = FormattableString.Invariant($"{source.Origin}~{red:0.00},{green:0.00},{blue:0.00}");
        if (_tinted.TryGetValue(key, out var done)) return done;
        var picture = source.Picture != null ? (byte[])source.Picture.Clone() : BgdaWorldTex.Picture(source.Chunk, source.Texture, out _);
        var gains = new[] { red, green, blue };
        for (var i = 0; i < picture.Length; i += 4)
        {
            for (var k = 0; k < 3; k++) picture[i + k] = (byte)Math.Max(0, Math.Min(255, Math.Round(picture[i + k] * gains[k])));
        }

        return _tinted[key] = new AreaTexture { Chunk = source.Chunk, Texture = source.Texture, Picture = picture, Origin = key, Cell = source.Cell };
    }

    /// <summary>
    /// The gains that take a piece from a level lit as <paramref name="from"/> to one lit as <paramref name="to"/>:
    /// the ratio of the two levels' light (ambient plus half the directional light), with green left as it is. The
    /// Thieves' Guild's furniture in the Tavern comes to 1.31, 1.00, 0.86.
    /// </summary>
    public static (double Red, double Green, double Blue) LightGains(IEnumerable<ObjectData> from, IEnumerable<ObjectData> to)
    {
        static double[]? Light(IEnumerable<ObjectData> objects)
        {
            var list = objects.ToList();
            var ambient = list.FirstOrDefault(o => o.Name == "Ambient_Light");
            var directional = list.FirstOrDefault(o => o.Name == "Directional_Light");
            if (ambient == null || directional == null) return null;
            return Enumerable.Range(0, 3).Select(k => ambient.Floats[k] + (0.5 * directional.Floats[k])).ToArray();
        }

        var a = Light(from);
        var b = Light(to);
        if (a == null || b == null || a.Any(v => v < 1) || b.Any(v => v < 1)) return (1, 1, 1);
        var ratio = Enumerable.Range(0, 3).Select(k => b[k] / a[k]).ToArray();
        double Clamp(double v) => Math.Max(0.5, Math.Min(2.0, v / ratio[1]));
        return (Clamp(ratio[0]), 1.0, Clamp(ratio[2]));
    }

    // ── pieces ──

    /// <summary>Lifts pieces out of this level (by element number), to be set down here or in another level.</summary>
    public List<BgdaPiece> Lift(IEnumerable<int> elements)
    {
        var result = new List<BgdaPiece>();
        foreach (var index in elements)
        {
            if (index < 0 || index >= World.Elements.Count) throw new ArgumentOutOfRangeException(nameof(elements), $"The level has no piece {index}.");
            var e = World.Elements[index];
            Textures.TryGetValue(e, out var texture);
            if (e.Model == null && e.Water == null && texture == null)
            {
                throw new InvalidDataException($"Piece {index} of {Name} has no texture this reader could find, so it can't be lifted.");
            }

            result.Add(new BgdaPiece
            {
                From = $"{Name} #{index}", Element = index, Mesh = e.Mesh, Model = e.Model, Flags = e.Flags, Sin = e.Sin,
                Position = (short[])e.Position.Clone(), Bounds = (float[])e.Bounds.Clone(), Texture = texture,
                WaterMoves = (byte[]?)e.Water?.Moves.Clone(),
            });
        }

        return result;
    }

    private static readonly (double A, double B, double C, double D)[] QuarterTurns = { (1, 0, 0, 1), (0, -1, 1, 0), (-1, 0, 0, -1), (0, 1, -1, 0) };

    private static (double A, double B, double C, double D) Multiply((double A, double B, double C, double D) m, (double A, double B, double C, double D) n) =>
        ((m.A * n.A) + (m.B * n.C), (m.A * n.B) + (m.B * n.D), (m.C * n.A) + (m.D * n.C), (m.C * n.B) + (m.D * n.D));

    /// <summary>Turns an element a number of quarter turns (anticlockwise seen from above) about the origin, then shifts it.</summary>
    public static void Move(BgdaWorldParts.Element element, int quarterTurns, double dx, double dy, double dz)
    {
        var turned = Multiply(QuarterTurns[((quarterTurns % 4) + 4) % 4], BgdaPieceMesh.Turn(element.Flags, element.Sin));
        if ((element.Flags & 1) != 0)
        {
            var code = -1;
            for (var r = 0; r < 8 && code < 0; r++)
            {
                var m = BgdaPieceMesh.Turn(1u | ((uint)r << 16), 0);
                if (m.A == Math.Round(turned.A) && m.B == Math.Round(turned.B) && m.C == Math.Round(turned.C) && m.D == Math.Round(turned.D)) code = r;
            }

            element.Flags = (element.Flags & ~0x70000u) | ((uint)code << 16);
        }
        else
        {
            double cosine = turned.A, sine = (element.Flags & 0x40) != 0 ? -turned.B : turned.C;
            var ci = (int)Math.Round(cosine * 32767);
            var si = (int)Math.Round(sine * 32767);
            element.Flags = (element.Flags & 0xFFFF) | ((uint)(ci & 0xFFFF) << 16);
            element.Sin = (short)Math.Max(-32767, Math.Min(32767, si));
        }

        var (a, b, c, d) = BgdaPieceMesh.Turn(element.Flags, element.Sin);
        var determinant = (a * d) - (b * c);
        double ix = ((d * dx) - (b * dy)) / determinant, iy = ((-c * dx) + (a * dy)) / determinant;
        var position = new[]
        {
            element.Position[0] + (int)Math.Round(4 * ix), element.Position[1] + (int)Math.Round(4 * iy), element.Position[2] + (int)Math.Round(4 * dz),
        };
        if (position.Any(v => v is < -32768 or > 32767))
        {
            throw new InvalidOperationException("That place is too far from the level's origin for a piece (8,191 units at most).");
        }

        for (var k = 0; k < 3; k++) element.Position[k] = (short)position[k];
    }

    /// <summary>What <see cref="Place"/> did.</summary>
    public sealed class PlaceReport
    {
        public List<BgdaWorldParts.Element> Elements = new();
        public int NewTextures;
        public int CollisionCells;

        /// <summary>For <see cref="BgdaPieceCollision.OwnLevel"/>: what came along.</summary>
        public GroundReport? Ground;
        public (int X, int Y)[] Cells = Array.Empty<(int, int)>();
    }

    /// <summary>
    /// Sets a group of pieces down as one: the middle of its bounds at (x, y), turned a number of quarter turns,
    /// its lowest point at height z (null: at the height it had). Their textures come along into the texture cells
    /// they now stand in, and a collision record is made for the group. <paramref name="from"/> is the level they were
    /// lifted out of, which <see cref="BgdaPieceCollision.OwnLevel"/> needs.
    /// </summary>
    public PlaceReport Place(IReadOnlyList<BgdaPiece> group, double x, double y, double? z, int quarterTurns, BgdaPieceCollision collision, BgdaArea? from = null)
    {
        if (group.Count == 0) throw new ArgumentException("There is nothing to set down.", nameof(group));
        double cx = (group.Min(p => p.Bounds[0]) + group.Max(p => p.Bounds[3])) / 2.0, cy = (group.Min(p => p.Bounds[1]) + group.Max(p => p.Bounds[4])) / 2.0;
        double foot = group.Min(p => p.Bounds[2]);
        var (ta, tb, tc, td) = QuarterTurns[((quarterTurns % 4) + 4) % 4];
        double dx = x - ((ta * cx) + (tb * cy)), dy = y - ((tc * cx) + (td * cy)), dz = z == null ? 0.0 : z.Value - foot;

        var report = new PlaceReport();
        var texturesBefore = _cells.Values.Sum(c => c.Textures.Count);
        var cells = new HashSet<(int, int)>();
        foreach (var piece in group)
        {
            var element = new BgdaWorldParts.Element
            {
                Mesh = piece.Mesh, Model = piece.Model, Flags = piece.Flags, Sin = piece.Sin, Position = (short[])piece.Position.Clone(),
            };
            if (piece.WaterMoves != null)
            {
                SetWaterDown(element, piece, quarterTurns, dx, dy, dz);
                World.Elements.Add(element);
                report.Elements.Add(element);
                continue;
            }

            if (!_meshKeys.TryGetValue(piece.Mesh, out var key)) _meshKeys[piece.Mesh] = key = World.NewMeshKey();
            element.MeshKey = key;
            Move(element, quarterTurns, dx, dy, dz);
            element.Bounds = BgdaPieceMesh.Bounds(element) ?? MovedBox(piece.Bounds, quarterTurns, dx, dy, dz);
            if (piece.Texture != null)
            {
                var cell = CellOf(element.Bounds);
                var brought = Bring(piece.Texture, cell, piece.OwnTexture);
                if (piece.OwnTexture && piece.OwnPicture != null) Repaint(brought, piece.OwnPicture);
                Textures[element] = brought;
                cells.Add(cell);
            }

            World.Elements.Add(element);
            report.Elements.Add(element);
        }

        report.NewTextures = _cells.Values.Sum(c => c.Textures.Count) - texturesBefore;
        report.Cells = cells.ToArray();
        World.JoinWater(report.Elements);
        var solid = report.Elements.Where(e => e.Water == null).ToList();       // water has no shape to walk into
        if (collision == BgdaPieceCollision.OwnLevel)
        {
            if (from == null || group.Any(p => p.Element < 0 || p.Element >= from.World.Elements.Count)) throw new ArgumentException("The level the pieces come from is needed for its collision.", nameof(from));
            report.Ground = BringGround(from, group.Select(p => p.Element).ToList(), quarterTurns, dx, dy, dz);
            report.CollisionCells = report.Ground.Cells;
        }
        else if (collision != BgdaPieceCollision.None && solid.Count > 0) report.CollisionCells = AddCollision(solid, collision);
        return report;
    }

    /// <summary>
    /// A square of water in its new place. The game draws it from its bounds and its position's height, square to the
    /// level's axes: the turn stock squares carry means nothing to it (FUN_0014a870). So a turn here goes into the
    /// mask, and the element's own is left as it was.
    /// </summary>
    private void SetWaterDown(BgdaWorldParts.Element element, BgdaPiece piece, int quarterTurns, double dx, double dy, double dz)
    {
        element.MeshKey = World.NewMeshKey();
        element.Water = new BgdaWorldParts.Water { Moves = BgdaWorldParts.Water.Turned(piece.WaterMoves!, quarterTurns) };
        element.Bounds = MovedBox(piece.Bounds, quarterTurns, dx, dy, dz);
        var b = element.Bounds;
        var middle = new[] { (b[0] + b[3]) * 2.0, (b[1] + b[4]) * 2.0, (piece.Position[2] / 4.0 + dz) * 4.0 };     // quarter units
        if (middle.Any(v => v is < -32768 or > 32767))
        {
            throw new InvalidOperationException("That place is too far from the level's origin for a piece (8,191 units at most).");
        }

        for (var k = 0; k < 3; k++) element.Position[k] = (short)Math.Round(middle[k]);
    }

    private static float[] MovedBox(float[] b, int quarterTurns, double dx, double dy, double dz)
    {
        var (a, bb, c, d) = QuarterTurns[((quarterTurns % 4) + 4) % 4];
        var xs = new[] { (a * b[0]) + (bb * b[1]), (a * b[3]) + (bb * b[4]), (a * b[0]) + (bb * b[4]), (a * b[3]) + (bb * b[1]) };
        var ys = new[] { (c * b[0]) + (d * b[1]), (c * b[3]) + (d * b[4]), (c * b[0]) + (d * b[4]), (c * b[3]) + (d * b[1]) };
        return new[]
        {
            (float)(xs.Min() + dx), (float)(ys.Min() + dy), (float)(b[2] + dz), (float)(xs.Max() + dx), (float)(ys.Max() + dy), (float)(b[5] + dz),
        };
    }

    /// <summary>Things lower than this above a group's foot don't stop a hero: plates, rugs, the foot of a candlestick.</summary>
    public const double LowestObstacle = 5.0;

    /// <summary>
    /// Makes one collision record for a group of the level's pieces: a height patch of 4-unit cells over the group,
    /// as high at each cell as the group stands there, and no floor where it doesn't. Returns how many cells stop a hero.
    /// </summary>
    public int AddCollision(IReadOnlyList<BgdaWorldParts.Element> group, BgdaPieceCollision kind)
    {
        if (RecordOf(group, kind, out var solid) is not { } record) return 0;
        World.Records.Add(record);
        _pathChanged.Add((group.Min(e => e.Bounds[0]), group.Min(e => e.Bounds[1]), group.Max(e => e.Bounds[3]), group.Max(e => e.Bounds[4])));
        return solid;
    }

    // the collision record of a group, not yet in the level; null when the group stops nobody
    private static BgdaWorldParts.Record? RecordOf(IReadOnlyList<BgdaWorldParts.Element> group, BgdaPieceCollision kind, out int solid)
    {
        double minX = group.Min(e => e.Bounds[0]), minY = group.Min(e => e.Bounds[1]), maxX = group.Max(e => e.Bounds[3]), maxY = group.Max(e => e.Bounds[4]);
        double foot = group.Min(e => e.Bounds[2]), top = group.Max(e => e.Bounds[5]);
        int x0 = (int)Math.Floor(minX / 4.0) - 1, y0 = (int)Math.Floor(minY / 4.0) - 1;
        int width = (int)Math.Ceiling(maxX / 4.0) + 1 - x0 + 1, height = (int)Math.Ceiling(maxY / 4.0) + 1 - y0 + 1;
        var heights = new double[width * height];
        Array.Fill(heights, double.NegativeInfinity);
        if (kind == BgdaPieceCollision.Box)
        {
            for (var j = 0; j < height; j++)
            for (var i = 0; i < width; i++)
            {
                double px = (x0 + i) * 4.0, py = (y0 + j) * 4.0;
                if (px >= minX - 2 && px <= maxX + 2 && py >= minY - 2 && py <= maxY + 2) heights[(j * width) + i] = top;
            }
        }
        else
        {
            foreach (var element in group)
            {
                foreach (var triangle in BgdaPieceMesh.Triangles(element.Mesh))
                {
                    var p = BgdaPieceMesh.Place(element, triangle);
                    var high = Math.Max(p[0].Z, Math.Max(p[1].Z, p[2].Z));
                    int i0 = Math.Max(0, (int)Math.Floor((Math.Min(p[0].X, Math.Min(p[1].X, p[2].X)) - 2) / 4.0) - x0);
                    int i1 = Math.Min(width - 1, (int)Math.Ceiling((Math.Max(p[0].X, Math.Max(p[1].X, p[2].X)) + 2) / 4.0) - x0);
                    int j0 = Math.Max(0, (int)Math.Floor((Math.Min(p[0].Y, Math.Min(p[1].Y, p[2].Y)) - 2) / 4.0) - y0);
                    int j1 = Math.Min(height - 1, (int)Math.Ceiling((Math.Max(p[0].Y, Math.Max(p[1].Y, p[2].Y)) + 2) / 4.0) - y0);
                    for (var j = j0; j <= j1; j++)
                    for (var i = i0; i <= i1; i++)
                    {
                        if (heights[(j * width) + i] >= high) continue;
                        if (Near(p, (x0 + i) * 4.0, (y0 + j) * 4.0, 2.0)) heights[(j * width) + i] = high;
                    }
                }
            }
        }

        var cells = new short[width * height];
        solid = 0;
        for (var k = 0; k < cells.Length; k++)
        {
            if (heights[k] - foot >= LowestObstacle)
            {
                cells[k] = (short)((int)Math.Ceiling(heights[k]) << 4);
                solid++;
            }
            else
            {
                cells[k] = BgdaWorldParts.Patch.NoFloor << 4;
            }
        }

        if (solid == 0) return null;
        return new BgdaWorldParts.Record
        {
            MinX = (short)(x0 * 4), MinY = (short)(y0 * 4), MaxX = (short)((x0 + width - 1) * 4), MaxY = (short)((y0 + height - 1) * 4),
            Patch = new BgdaWorldParts.Patch { X0 = x0, Y0 = y0, Width = width, Height = height, Cells = cells },
        };
    }

    // true when (x, y) is within a distance of the triangle seen from above
    private static bool Near((double X, double Y, double Z)[] t, double x, double y, double distance)
    {
        var inside = true;
        var sign = 0;
        for (var k = 0; k < 3; k++)
        {
            var (ax, ay, _) = t[k];
            var (bx, by, _) = t[(k + 1) % 3];
            var cross = ((bx - ax) * (y - ay)) - ((by - ay) * (x - ax));
            if (cross != 0)
            {
                var s = cross > 0 ? 1 : -1;
                if (sign == 0) sign = s;
                else if (s != sign) inside = false;
            }

            // distance to the edge
            double ex = bx - ax, ey = by - ay, length = (ex * ex) + (ey * ey);
            var along = length <= 0 ? 0 : Math.Max(0, Math.Min(1, (((x - ax) * ex) + ((y - ay) * ey)) / length));
            double qx = ax + (along * ex) - x, qy = ay + (along * ey) - y;
            if ((qx * qx) + (qy * qy) <= distance * distance) return true;
        }

        return inside && sign != 0;
    }

    // ── taking pieces out ──

    /// <summary>
    /// Takes pieces out of the level (by element number), with any door they are and its collision record. With
    /// <paramref name="clearCollision"/>, the collision cells under each piece that are as high as it stood become
    /// floor at its foot. Returns how many cells that was.
    /// </summary>
    public int Remove(IEnumerable<int> elements, bool clearCollision)
    {
        var gone = elements.Distinct().Select(i => i >= 0 && i < World.Elements.Count
            ? World.Elements[i] : throw new ArgumentOutOfRangeException(nameof(elements), $"The level has no piece {i}.")).ToList();
        var cleared = 0;
        foreach (var e in gone)
        {
            foreach (var door in World.Doors.Where(d => d.Pieces.Any(p => ReferenceEquals(p, e))).ToList())
            {
                World.Doors.Remove(door);
                if (door.Record != null && !World.Doors.Any(d => ReferenceEquals(d.Record, door.Record))) World.Records.Remove(door.Record);
            }

            if (clearCollision && e.Mesh.Length > 0) cleared += ClearUnder(e);
            Textures.Remove(e);
        }

        World.Elements.RemoveAll(e => gone.Any(g => ReferenceEquals(g, e)));
        return cleared;
    }

    private int ClearUnder(BgdaWorldParts.Element e)
    {
        double foot = e.Bounds[2], top = e.Bounds[5];
        if (top - foot < 1) return 0;
        var triangles = BgdaPieceMesh.Triangles(e.Mesh).Select(t => BgdaPieceMesh.Place(e, t)).ToList();
        var cleared = 0;
        var users = World.Records.GroupBy(r => r.Patch, ReferenceEqualityComparer.Instance).ToDictionary(g => g.Key!, g => g.Count(), ReferenceEqualityComparer.Instance);
        foreach (var record in World.Records)
        {
            if ((record.Flags & 2) != 0 || record.MaxX < e.Bounds[0] - 4 || record.MinX > e.Bounds[3] + 4 || record.MaxY < e.Bounds[1] - 4 || record.MinY > e.Bounds[4] + 4) continue;
            var patch = record.Patch;
            short[]? cells = null;
            for (var j = 0; j < patch.Height; j++)
            for (var i = 0; i < patch.Width; i++)
            {
                var cell = patch.Cells[(j * patch.Width) + i];
                double h = (cell >> 4) + record.Z;
                if (cell >> 4 == BgdaWorldParts.Patch.NoFloor || h < foot + 1 || h > top + 2) continue;
                var (wx, wy) = record.World((patch.X0 + i) * 4.0, (patch.Y0 + j) * 4.0);
                wx += record.X;
                wy += record.Y;
                if (wx < e.Bounds[0] - 4 || wx > e.Bounds[3] + 4 || wy < e.Bounds[1] - 4 || wy > e.Bounds[4] + 4) continue;
                if (!triangles.Any(t => Near(t, wx, wy, 4.0))) continue;
                cells ??= (short[])patch.Cells.Clone();
                cells[(j * patch.Width) + i] = (short)(((int)Math.Round(foot) - record.Z) << 4);
                cleared++;
            }

            if (cells == null) continue;
            if (users[patch] > 1)
            {
                var own = patch.Clone();
                own.Cells = cells;
                record.Patch = own;
                users[patch]--;
            }
            else
            {
                patch.Cells = cells;
            }
        }

        if (cleared > 0) _pathOpened.Add((e.Bounds[0], e.Bounds[1], e.Bounds[3], e.Bounds[4]));
        return cleared;
    }

    // ── holes ──

    /// <summary>What <see cref="CutHole"/> did.</summary>
    public sealed class HoleReport
    {
        public int Triangles;
        public int Pieces;
        public int CellsClosed;

        /// <summary>
        /// Small pieces added at the end of the level's list, because the mesh that was cut is used in other places too:
        /// the strips the hole touches became pieces of their own.
        /// </summary>
        public int PiecesAdded;

        /// <summary>How many places use a mesh that was divided like that, the cut ones included.</summary>
        public int PlacesDivided;

        /// <summary>What the level's meshes take more than before, in bytes.</summary>
        public int MeshBytes;
    }

    /// <summary>
    /// Cuts a hole: every triangle with all three corners inside the box is switched off, and the collision cells
    /// inside the box are closed to walking. A mesh that other places use as well stays whole there: the cut piece
    /// gets a copy, or, where copies would take a lot of the level's memory (the Town has a stretch of wall of 80 KB
    /// in twelve places), only the strips the hole touches become pieces of their own.
    /// </summary>
    /// <param name="elements">The pieces to cut, or null for every piece the box touches.</param>
    public HoleReport CutHole(double x0, double y0, double x1, double y1, double z0, double z1, IEnumerable<int>? elements = null,
        bool closeCollision = true)
    {
        if (x1 < x0) (x0, x1) = (x1, x0);
        if (y1 < y0) (y0, y1) = (y1, y0);
        if (z1 < z0) (z0, z1) = (z1, z0);
        var report = new HoleReport();
        foreach (var cut in Inside(x0, y0, x1, y1, z0, z1, elements).ToList().GroupBy(c => c.Element.MeshKey).ToList())
        {
            var places = World.Elements.Where(e => e.MeshKey == cut.Key && e.Mesh.Length > 0).ToList();
            report.Triangles += cut.Sum(c => c.Count);
            report.Pieces += cut.Count();
            if (Divide(cut.ToDictionary(c => (object)c.Element, c => c.Hidden, ReferenceEqualityComparer.Instance), places, report)) continue;
            report.MeshBytes += places[0].Mesh.Length * (cut.Count() - (cut.Count() == places.Count ? 1 : 0));
            foreach (var (e, hidden, _) in cut)
            {
                e.Mesh = BgdaPieceMesh.Hide(e.Mesh, hidden);
                e.MeshKey = World.NewMeshKey();
            }
        }

        if (closeCollision) report.CellsClosed = CloseCells(x0, y0, x1, y1, z0, z1);
        return report;
    }

    // A mesh several places use, cut in some of them: the strips a hole touches are taken out of it, and every place gets
    // a second piece with them, whole or with the hole. False when that wouldn't save much over a copy for each cut piece.
    private bool Divide(Dictionary<object, bool[]> cut, List<BgdaWorldParts.Element> places, HoleReport report)
    {
        const int worthIt = 4096;
        var mesh = places[0].Mesh;
        if (places.Count < 2 || places.Any(e => !e.Mesh.AsSpan().SequenceEqual(mesh) || World.Doors.Any(d => d.Pieces.Any(p => ReferenceEquals(p, e))))) return false;
        var chunks = BgdaPieceMesh.Chunks(mesh);
        if (chunks.Any(c => c.Start % 16 != 0)) return false;
        var first = new int[chunks.Count];
        for (var c = 1; c < chunks.Count; c++) first[c] = first[c - 1] + chunks[c - 1].Triangles;
        int Hidden(bool[] hidden, int c) => hidden.Skip(first[c]).Take(chunks[c].Triangles).Count(h => h);
        var touched = Enumerable.Range(0, chunks.Count).Where(c => cut.Values.Any(h => Hidden(h, c) > 0)).ToHashSet();
        if (touched.Count == chunks.Count) return false;

        var rest = BgdaPieceMesh.Keep(mesh, c => !touched.Contains(c));
        var strips = cut.Count < places.Count ? BgdaPieceMesh.Keep(mesh, touched.Contains) : Array.Empty<byte>();
        // a strip the hole takes all of isn't needed there
        var own = cut.ToDictionary(p => p.Key, p => BgdaPieceMesh.Keep(BgdaPieceMesh.Hide(mesh, p.Value),
            c => touched.Contains(c) && Hidden(p.Value, c) < chunks[c].Triangles), ReferenceEqualityComparer.Instance);
        var copies = mesh.Length * (cut.Count - (cut.Count == places.Count ? 1 : 0));
        var divided = rest.Length + strips.Length + own.Values.Sum(m => m.Length) + (places.Count * BgdaWorldParts.ElementSize) - mesh.Length;
        if (copies - divided < worthIt) return false;

        long restKey = World.NewMeshKey(), stripsKey = World.NewMeshKey();
        foreach (var e in places)
        {
            var piece = e.Clone();
            (piece.Mesh, piece.MeshKey) = own.TryGetValue(e, out var holed) ? (holed, World.NewMeshKey()) : (strips, stripsKey);
            (e.Mesh, e.MeshKey) = (rest, restKey);
            if (BgdaPieceMesh.Chunks(piece.Mesh).Count == 0) continue;      // the hole takes every strip it touches here
            World.Elements.Add(piece);
            report.PiecesAdded++;
            if (Textures.TryGetValue(e, out var texture)) Textures[piece] = texture;
        }

        report.PlacesDivided += places.Count;
        report.MeshBytes += divided;
        return true;
    }

    /// <summary>The corners of every triangle <see cref="CutHole"/> would switch off, three to a triangle; nothing is changed.</summary>
    public List<(double X, double Y, double Z)> HoleTriangles(double x0, double y0, double x1, double y1, double z0, double z1, IEnumerable<int>? elements = null)
    {
        if (x1 < x0) (x0, x1) = (x1, x0);
        if (y1 < y0) (y0, y1) = (y1, y0);
        if (z1 < z0) (z0, z1) = (z1, z0);
        var corners = new List<(double X, double Y, double Z)>();
        foreach (var (e, hidden, _) in Inside(x0, y0, x1, y1, z0, z1, elements))
        {
            var triangles = BgdaPieceMesh.Triangles(e.Mesh);
            for (var t = 0; t < triangles.Count; t++)
            {
                if (hidden[t]) corners.AddRange(BgdaPieceMesh.Place(e, triangles[t]));
            }
        }

        return corners;
    }

    /// <summary>
    /// A box grown to hold every triangle between its heights that it covers a part of: a hole then takes all that was
    /// drawn over, instead of leaving the triangles that stick out of the box.
    /// </summary>
    public (double X0, double Y0, double X1, double Y1) FitHole(double x0, double y0, double x1, double y1, double z0, double z1)
    {
        if (x1 < x0) (x0, x1) = (x1, x0);
        if (y1 < y0) (y0, y1) = (y1, y0);
        if (z1 < z0) (z0, z1) = (z1, z0);
        const double touch = 0.5;   // sharing an edge with the box isn't being covered by it
        var fit = (X0: x0, Y0: y0, X1: x1, Y1: y1);
        foreach (var e in World.Elements)
        {
            if (e.Mesh.Length == 0 || e.Bounds[3] < x0 || e.Bounds[0] > x1 || e.Bounds[4] < y0 || e.Bounds[1] > y1 || e.Bounds[5] < z0 || e.Bounds[2] > z1) continue;
            foreach (var triangle in BgdaPieceMesh.Triangles(e.Mesh))
            {
                var p = BgdaPieceMesh.Place(e, triangle);
                if (p.Any(q => q.Z < z0 || q.Z > z1)) continue;
                double ax = p.Min(q => q.X), ay = p.Min(q => q.Y), bx = p.Max(q => q.X), by = p.Max(q => q.Y);
                if (bx <= x0 + touch || ax >= x1 - touch || by <= y0 + touch || ay >= y1 - touch) continue;
                fit = (Math.Min(fit.X0, ax), Math.Min(fit.Y0, ay), Math.Max(fit.X1, bx), Math.Max(fit.Y1, by));
            }
        }

        return fit;
    }

    // the pieces with triangles wholly inside a box, and which those are
    private IEnumerable<(BgdaWorldParts.Element Element, bool[] Hidden, int Count)> Inside(double x0, double y0, double x1, double y1, double z0, double z1,
        IEnumerable<int>? elements)
    {
        const double slack = 0.01;
        var chosen = elements?.ToHashSet();
        for (var index = 0; index < World.Elements.Count; index++)
        {
            var e = World.Elements[index];
            if (chosen != null && !chosen.Contains(index)) continue;
            if (e.Mesh.Length == 0 || e.Bounds[3] < x0 || e.Bounds[0] > x1 || e.Bounds[4] < y0 || e.Bounds[1] > y1 || e.Bounds[5] < z0 || e.Bounds[2] > z1) continue;
            var triangles = BgdaPieceMesh.Triangles(e.Mesh);
            var hidden = new bool[triangles.Count];
            var count = 0;
            for (var t = 0; t < triangles.Count; t++)
            {
                if (triangles[t].HideAt < 0) continue;
                var all = true;
                foreach (var (px, py, pz) in BgdaPieceMesh.Place(e, triangles[t]))
                {
                    if (px < x0 - slack || px > x1 + slack || py < y0 - slack || py > y1 + slack || pz < z0 - slack || pz > z1 + slack)
                    {
                        all = false;
                        break;
                    }
                }

                hidden[t] = all;
                if (all) count++;
            }

            if (count > 0) yield return (e, hidden, count);
        }
    }

    /// <summary>
    /// The pieces that stand on the given ones and belong with them: the bedding on a bed frame, the books on a shelf.
    /// They are no wider than what they stand on and lie within its box, seen from above, and don't start below its foot.
    /// The building holds nothing in this sense: a stretch of wall or floor would bring all the furniture near it.
    /// </summary>
    public List<int> StandingOn(IReadOnlyCollection<int> pieces)
    {
        const double slack = 6;
        var result = new List<int>();
        var furniture = pieces.Where(p =>
        {
            var o = World.Elements[p].Bounds;
            double side = Math.Max(o[3] - o[0], o[4] - o[1]), height = o[5] - o[2];
            return side <= 180 && !(side > 100 && height > 100);   // the Tavern's rooms are cut into blocks 120 to 250 wide and 119 high
        }).ToList();
        for (var index = 0; index < World.Elements.Count; index++)
        {
            if (pieces.Contains(index)) continue;
            var b = World.Elements[index].Bounds;
            foreach (var other in furniture)
            {
                var o = World.Elements[other].Bounds;
                if (b[0] < o[0] - slack || b[3] > o[3] + slack || b[1] < o[1] - slack || b[4] > o[4] + slack) continue;
                if (b[2] < o[2] + 0.5 || b[2] > o[5] + slack) continue;
                result.Add(index);
                break;
            }
        }

        return result;
    }

    /// <summary>Closes to walking every collision cell inside the box. A patch other records share gets a copy first.</summary>
    public int CloseCells(double x0, double y0, double x1, double y1, double z0, double z1)
    {
        var closed = 0;
        var users = World.Records.GroupBy(r => r.Patch, ReferenceEqualityComparer.Instance).ToDictionary(g => g.Key!, g => g.Count(), ReferenceEqualityComparer.Instance);
        foreach (var record in World.Records)
        {
            if ((record.Flags & 2) != 0 || record.MaxX < x0 || record.MinX > x1 || record.MaxY < y0 || record.MinY > y1) continue;
            var patch = record.Patch;
            short[]? cells = null;
            for (var j = 0; j < patch.Height; j++)
            for (var i = 0; i < patch.Width; i++)
            {
                var cell = patch.Cells[(j * patch.Width) + i];
                if ((cell & 1) != 0 || cell >> 4 == BgdaWorldParts.Patch.NoFloor) continue;
                var (wx, wy) = record.World((patch.X0 + i) * 4.0, (patch.Y0 + j) * 4.0);
                wx += record.X;
                wy += record.Y;
                double h = (cell >> 4) + record.Z;
                if (wx < x0 || wx > x1 || wy < y0 || wy > y1 || h < z0 - 0.5 || h > z1 + 0.5) continue;
                cells ??= (short[])patch.Cells.Clone();
                cells[(j * patch.Width) + i] = (short)(cell | 1);
                closed++;
            }

            if (cells == null) continue;
            if (users[patch] > 1)
            {
                var own = patch.Clone();
                own.Cells = cells;
                record.Patch = own;
                users[patch]--;
            }
            else
            {
                patch.Cells = cells;
            }
        }

        if (closed > 0) _pathChanged.Add((x0, y0, x1, y1));
        return closed;
    }

    // ── saving ──

    /// <summary>What <see cref="Save"/> wrote.</summary>
    public sealed class SaveReport
    {
        public int Pieces;
        public int Meshes;
        public int Textures;
        public int ChunksWritten;
        public int TexturesPainted;
        public int TexturesDropped;
        public int TexturePieces;
        public int PathCellsChanged;
        public int WorldBytes;
    }

    /// <summary>The level's two files as they now are.</summary>
    public (byte[] Gob, byte[] Tex) Save(out SaveReport report)
    {
        report = new SaveReport { Pieces = World.Elements.Count, Meshes = World.Elements.Where(e => e.Model == null).Select(e => e.MeshKey).Distinct().Count() };

        // every cell of the 2 × 2 window round the origin has a chunk, as the two levels built first have
        if (PathFromNothing)
        {
            foreach (var cell in new[] { (49, 49), (50, 49), (49, 50), (50, 50) })
            {
                if (!_cells.ContainsKey(cell)) _cells[cell] = new CellState { Changed = true };
            }
        }

        if (_cells.Count == 0) throw new InvalidOperationException("The level has no textures.");

        // Once the level has been built on, textures no piece uses any more are left out: each chunk is held in
        // memory whole while the heroes are near its cell. A cell with a piece whose texture couldn't be told is kept as it is.
        if (_cells.Values.Any(c => c.Changed))
        {
            var used = new HashSet<AreaTexture>(Textures.Values);
            var untold = World.Elements.Where(e => e.Model == null && e.Mesh.Length > 0 && !Textures.ContainsKey(e))
                .Select(e => (e.TexCell % 100, e.TexCell / 100)).ToHashSet();
            foreach (var (cell, state) in _cells)
            {
                if (untold.Contains(cell)) continue;
                var dropped = state.Textures.RemoveAll(t => !used.Contains(t));
                if (dropped == 0) continue;
                state.Changed = true;
                report.TexturesDropped += dropped;
            }
        }

        var chunks = new Dictionary<(int X, int Y), byte[]>();
        foreach (var (cell, state) in _cells)
        {
            byte[] chunk;
            if (!state.Changed && state.Original != null)
            {
                chunk = state.Original;
            }
            else if (state.Textures.Count == 0)
            {
                chunk = new byte[0x40];
            }
            else
            {
                chunk = BgdaWorldTex.Compose(state.Textures.Select(t => (t.Chunk, t.Texture)).ToList(), out var numbers);
                for (var i = 0; i < numbers.Length; i++) state.Textures[i].Number = numbers[i];
                foreach (var texture in state.Textures.Where(t => t.Picture != null))
                {
                    chunk = BgdaWorldTex.Replace(chunk, texture.Number, texture.Picture!, out _);
                    report.TexturesPainted++;
                }

                if (BgdaWorldTex.Verify(chunk) is { } problem) throw new InvalidOperationException($"The texture chunk of cell {cell.X}, {cell.Y} didn't come out right: {problem}");
                report.ChunksWritten++;
            }

            chunks[cell] = chunk;
            report.Textures += state.Textures.Count;
        }

        // chunks the level had stay in the order its file had them; new ones follow, row by row
        var tex = BgdaWorldTex.WriteFile(chunks, out var table,
            _cells.OrderBy(c => c.Value.OriginalAt).ThenBy(c => c.Key.Y).ThenBy(c => c.Key.X).Select(c => c.Key));
        World.Tex = table;
        World.TexPieces = BgdaWorldTex.PoolNeeded(chunks.ToDictionary(c => c.Key, c => c.Value.Length));
        report.TexturePieces = World.TexPieces;
        foreach (var (element, texture) in Textures)
        {
            element.TexCell = (short)((texture.Cell.Y * 100) + texture.Cell.X);
            element.TexNum = texture.Number;
        }

        report.PathCellsChanged = UpdatePath();
        var world = World.Write();
        report.WorldBytes = world.Length;

        if (_objectsChanged && _objects != null) SetFile(ObjectsEntry, ObEncoder.Encode(_objects, _objectFlags));
        var files = Files.Append((Name: WorldEntry, Data: world)).ToDictionary(f => f.Name, f => f.Data, StringComparer.OrdinalIgnoreCase);
        var ordered = LmpFile.InGameOrder(files.Keys).Select(n => (n, files[n])).ToList();
        var level = LmpWriter.PackEntries(EngineVersion.DarkAlliance, ordered);

        var archives = new List<KeyValuePair<string, LmpFile>>();
        void Add(string name, byte[] data) => archives.Add(new KeyValuePair<string, LmpFile>(name, new LmpFile(EngineVersion.DarkAlliance, name, data, 0, data.Length)));
        for (var i = 0; i < Archives.Count; i++)
        {
            if (i == _levelArchiveAt) Add(Name + ".lmp", level);
            Add(Archives[i].Name, Archives[i].Data);
        }

        if (_levelArchiveAt >= Archives.Count) Add(Name + ".lmp", level);
        return (GobWriter.PackEntries(EngineVersion.DarkAlliance, archives), tex);
    }

    /// <summary>Puts the level's own archive after the others in the GOB (as the levels built first have it).</summary>
    public void LevelArchiveLast() => _levelArchiveAt = int.MaxValue;

    // A stock level's path grid is the game's makers' own and opener than ours: where the collision changed, a
    // cell keeps only the ways both grids have open; everywhere else it stays as it was.
    private int UpdatePath()
    {
        if (PathFromNothing)
        {
            if (World.Records.Count == 0) throw new InvalidOperationException("The level has no collision.");
            int px0 = (int)Math.Floor(World.Records.Min(r => r.MinX) / 24.0), px1 = (int)Math.Ceiling(World.Records.Max(r => r.MaxX) / 24.0);
            int py0 = (int)Math.Floor(World.Records.Min(r => r.MinY) / 24.0), py1 = (int)Math.Ceiling(World.Records.Max(r => r.MaxY) / 24.0);
            World.BuildPath(px0, py0, px1 - px0 + 1, py1 - py0 + 1);
            _pathChanged.Clear();
            return World.Path.Length;
        }

        if ((_pathChanged.Count == 0 && _pathOpened.Count == 0) || World.Path.Length == 0) return 0;
        var before = (ushort[])World.Path.Clone();
        var ours = World.MakePath(World.PathX0, World.PathY0, World.PathCols, World.PathRows);
        bool Touches(List<(double X0, double Y0, double X1, double Y1)> regions, int i, int j)
        {
            // a cell's place, the way to its neighbours and a body's radius round both
            double cx0 = ((World.PathX0 + i) * 24) - 36, cy0 = ((World.PathY0 + j) * 24) - 36, cx1 = cx0 + 72, cy1 = cy0 + 72;
            return regions.Any(r => r.X0 <= cx1 && r.X1 >= cx0 && r.Y0 <= cy1 && r.Y1 >= cy0);
        }

        var touched = new bool[World.Path.Length];
        for (var j = 0; j < World.PathRows; j++)
        for (var i = 0; i < World.PathCols; i++)
        {
            var k = (j * World.PathCols) + i;
            if (Touches(_pathOpened, i, j))
            {
                World.Path[k] = ours[k];             // where a piece was taken out, the ways our own rule finds
                touched[k] = true;
            }

            if (Touches(_pathChanged, i, j))
            {
                World.Path[k] &= ours[k];            // where something was put in, only the ways both grids have
                touched[k] = true;
            }
        }

        // a way is open only when it is open from both ends
        for (var j = 0; j < World.PathRows; j++)
        for (var i = 0; i < World.PathCols; i++)
        {
            var k = (j * World.PathCols) + i;
            for (var bit = 0; bit < 8; bit++)
            {
                if ((World.Path[k] & (1 << bit)) == 0) continue;
                var (dx, dy) = PathNeighbours[bit];
                int ni = i + dx, nj = j + dy;
                if (ni < 0 || nj < 0 || ni >= World.PathCols || nj >= World.PathRows) continue;
                var n = (nj * World.PathCols) + ni;
                if ((World.Path[n] & (1 << ((bit + 4) % 8))) == 0 && (touched[k] || touched[n])) World.Path[k] &= (ushort)~(1 << bit);
            }
        }

        _pathChanged.Clear();
        _pathOpened.Clear();
        var changed = 0;
        for (var k = 0; k < before.Length; k++)
        {
            if (before[k] != World.Path[k]) changed++;
        }

        return changed;
    }

    private static readonly (int X, int Y)[] PathNeighbours = { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };
}
