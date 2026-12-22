using System.IO;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Makes a new level's two files (<c>NAME.GOB</c> and <c>NAME.TEX</c>): as a copy of a level there is, or as an
/// empty floor to fill with pieces from other levels.
/// </summary>
/// <remarks>
/// <para>
/// The game finds a level by name alone: <c>name.gob</c> and <c>name.tex</c> in <c>BG/DATA</c>, the archive
/// <c>name.lmp</c> in the GOB, and the first <c>.world</c> in it. <c>waterenv.lmp</c> must be in the GOB. Both new
/// files must also be in the disc image's folder listing, or the game stops when the level is entered.
/// </para>
/// <para>
/// A level takes its settings (peaceful, act, camera) from the first row of the level table whose name is part of
/// its own name, so "tavern2" behaves as the Tavern does. A name that matches no row gets the default row; the
/// Executable editor's New Areas tab gives a level a row of its own.
/// </para>
/// </remarks>
public static class BgdaNewArea
{
    /// <summary>Why <paramref name="name"/> can't be a level's name, or null when it can.</summary>
    public static string? CheckName(string name)
    {
        if (name.Length == 0) return "Give the level a name.";
        if (name.Length > 8) return "A level's name can be up to 8 characters: its files are NAME.GOB and NAME.TEX on the disc.";
        if (!name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return "Use lower-case letters, digits and _ only.";
        if (name[0] is >= '0' and <= '9') return "Start the name with a letter.";
        return null;
    }

    /// <summary>What a shell keeps of the level it is a copy of.</summary>
    public static bool BelongsToTheBuilding(ObjectData o) =>
        o.Name.Contains("Light", StringComparison.Ordinal) || o.Name is "Torch" or "DoorSwing" or "DoorSecret" or "Blocker";

    /// <summary>The name a built level's <c>.world</c> has in its archive. The game takes the first <c>.world</c>, whatever its name.</summary>
    public const string ShellWorldEntry = "zone.world";

    public sealed class Report
    {
        public string Name = "";
        public int Pieces;
        public List<string> Archives = new();
        public List<string> ArchivesLeftOut = new();
        public List<string> Files = new();
        public int Objects;
        public int ObjectsLeftOut;
        public List<string> Notes = new();
    }

    private static (GobFile Gob, string Key, LmpFile Level) OpenLevel(string name, byte[] gob)
    {
        var gobFile = new GobFile(EngineVersion.DarkAlliance, name + ".gob", gob);
        var key = gobFile.Directory.Keys.FirstOrDefault(k => k.Equals(name + ".lmp", StringComparison.OrdinalIgnoreCase))
                  ?? throw new InvalidDataException($"The GOB has no archive named {name}.lmp, so it isn't the level \"{name}\".");
        var lmp = gobFile.Directory[key];
        lmp.EnsureDirectory();
        return (gobFile, key, lmp);
    }

    private static byte[] PackGob(IEnumerable<(string Name, byte[] Data)> archives)
    {
        var list = archives.Select(a => new KeyValuePair<string, LmpFile>(a.Name, new LmpFile(EngineVersion.DarkAlliance, a.Name, a.Data, 0, a.Data.Length))).ToList();
        return GobWriter.PackEntries(EngineVersion.DarkAlliance, list);
    }

    private static byte[] PackLevel(IEnumerable<(string Name, byte[] Data)> files)
    {
        var byName = files.ToDictionary(f => f.Name, f => f.Data, StringComparer.OrdinalIgnoreCase);
        return LmpWriter.PackEntries(EngineVersion.DarkAlliance, LmpFile.InGameOrder(byName.Keys).Select(n => (n, byName[n])).ToList());
    }

    /// <summary>
    /// A new level that is another under a new name. With <paramref name="everything"/> false it is the building
    /// alone: the level's pieces, collision and textures, its lights, torches, doors and blockers, and one place
    /// for the heroes to arrive; no characters, monsters, treasure, script or text. With it true everything comes
    /// along, and the level's own text files take the new name.
    /// </summary>
    public static (byte[] Gob, byte[] Tex) Copy(string sourceName, byte[] sourceGob, byte[] sourceTex, string newName, bool everything, out Report report)
    {
        sourceName = sourceName.ToLowerInvariant();
        if (CheckName(newName) is { } problem) throw new ArgumentException(problem, nameof(newName));
        if (newName == sourceName) throw new ArgumentException("The new level needs a name of its own.", nameof(newName));
        var (gob, levelKey, level) = OpenLevel(sourceName, sourceGob);
        report = new Report { Name = newName };

        var worldName = level.EffectiveEntryNames().FirstOrDefault(n => n.EndsWith(".world", StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException($"{levelKey} has no .world file.");
        var world = level.GetEntryBytes(worldName)!;
        var parts = BgdaWorldParts.Read(world);             // also the check that it is a level this code understands
        report.Pieces = parts.Elements.Count;
        var objectsData = level.GetEntryBytes(BgdaArea.ObjectsEntry) ?? throw new InvalidDataException($"{levelKey} has no objects.ob.");
        var objects = ObDecoder.Decode(objectsData, 0, objectsData.Length);
        var flags = objectsData.Length >= 4 ? BitConverter.ToInt16(objectsData, 2) : (short)0;

        var files = new List<(string Name, byte[] Data)>();
        if (everything)
        {
            foreach (var entry in level.EffectiveEntryNames())
            {
                var name = entry;
                if (entry.EndsWith(".uni", StringComparison.OrdinalIgnoreCase) &&
                    LevelText.Split(entry).Stem.Equals(sourceName, StringComparison.OrdinalIgnoreCase))
                {
                    name = newName + entry[sourceName.Length..];
                }

                files.Add((name, level.GetEntryBytes(entry) ?? Array.Empty<byte>()));
            }

            report.Objects = objects.Count;
            report.Notes.Add("Everything came along: its characters, monsters, script and talk are the other level's own, and its story flags are shared with it.");
        }
        else
        {
            var kept = objects.Where(BelongsToTheBuilding)
                .Select(o => new ObjectData(o.Name, o.I6, (float[])o.Floats.Clone(), o.Name.StartsWith("Door", StringComparison.Ordinal) ? new List<string>() : new List<string>(o.Properties)))
                .ToList();
            var start = objects.FirstOrDefault(o => o.Name == "Player1" && o.Properties.Contains("default=1")) ?? objects.FirstOrDefault(o => o.Name == "Player1");
            if (start == null)
            {
                report.Notes.Add("The level had no Player1: one stands at 0, 0. Move it to open floor in the Level view.");
                start = new ObjectData("Player1", 16384, new float[3], new List<string>());
            }

            kept.Insert(0, new ObjectData("Player1", start.I6, (float[])start.Floats.Clone(), new List<string> { "default=1" }));
            report.Objects = kept.Count;
            report.ObjectsLeftOut = objects.Count - (kept.Count - 1);
            // the level's empty script sorts before its .world, as in the stock levels that have an empty one (SHELLS1, TEST)
            files.Add((ShellWorldEntry, world));
            files.Add(("dialog.bin", new byte[68]));
            files.Add(("script.scr", Array.Empty<byte>()));
            files.Add((BgdaArea.ObjectsEntry, ObEncoder.Encode(kept, flags)));
        }

        report.Files = files.Select(f => f.Name).ToList();
        var models = parts.Elements.Where(e => e.Model != null).Select(e => e.Model! + ".lmp").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var archives = new List<(string Name, byte[] Data)>();
        foreach (var (key, lmp) in gob.Directory)
        {
            if (key == levelKey)
            {
                archives.Add((newName + ".lmp", PackLevel(files)));
            }
            else if (everything || key.ToLowerInvariant() is BgdaArchiveDeletion.EnvArchive or BgdaArchiveDeletion.WaterEnvArchive or BgdaArchiveDeletion.DomeArchive ||
                     models.Contains(key))
            {
                archives.Add((key, lmp.GetRawData()));
            }
            else
            {
                report.ArchivesLeftOut.Add(key);
            }
        }

        report.Archives = archives.Select(a => a.Name).ToList();
        if (!archives.Any(a => a.Name.Equals(BgdaArchiveDeletion.WaterEnvArchive, StringComparison.OrdinalIgnoreCase)))
        {
            report.Notes.Add("The level has no waterenv.lmp, which the game uses at every level start without checking.");
        }

        report.Notes.Add($"Add {newName.ToUpperInvariant()}.GOB and {newName.ToUpperInvariant()}.TEX to the disc image's folder listing, or the game stops when the level is entered.");
        return (PackGob(archives), (byte[])sourceTex.Clone());
    }

    /// <summary>A piece of a level that would do as the floor of an empty one.</summary>
    /// <param name="Element">Its number in the level.</param>
    /// <param name="Side">Its side in world units.</param>
    /// <param name="Unevenness">How much its painted light varies across it (0: perfectly even). Lower repeats better.</param>
    public sealed record FloorPiece(int Element, double Side, double Unevenness);

    /// <summary>
    /// The level's plain square floor pieces (nothing but flat floor, 32 to 256 units a side), the most evenly lit
    /// first: a piece with a patch of window light on it shows as a pattern when it is laid again and again.
    /// </summary>
    public static List<FloorPiece> FloorPieces(BgdaArea source)
    {
        var result = new List<FloorPiece>();
        var seen = new HashSet<(long, int, int)>();
        for (var index = 0; index < source.World.Elements.Count; index++)
        {
            var e = source.World.Elements[index];
            if (e.Mesh.Length == 0 || !source.Textures.TryGetValue(e, out var texture)) continue;
            double w = e.Bounds[3] - e.Bounds[0], d = e.Bounds[4] - e.Bounds[1];
            if (Math.Abs(w - d) > 0.5 || w < 31 || w > 257 || e.Bounds[5] - e.Bounds[2] > 0.01) continue;
            if (!seen.Add((e.MeshKey, texture.Cell.X + (texture.Cell.Y * 100), texture.Number))) continue;
            double covered = 0;
            foreach (var t in BgdaPieceMesh.Triangles(e.Mesh))
            {
                var p = BgdaPieceMesh.Place(e, t);
                covered += 0.5 * Math.Abs(((p[1].X - p[0].X) * (p[2].Y - p[0].Y)) - ((p[1].Y - p[0].Y) * (p[2].X - p[0].X)));
            }

            if (Math.Abs(covered - (w * d)) > 0.02 * w * d) continue;

            // the light across it: the spread of its brightness over an 4 x 4 grid of patches
            var picture = BgdaWorldTex.Picture(texture.Chunk, texture.Texture, out var has);
            int pw = texture.Texture.PictureWidth, ph = texture.Texture.PictureHeight;
            var sums = new double[16];
            var counts = new int[16];
            for (var y = 0; y < texture.Texture.Height; y++)
            for (var x = 0; x < texture.Texture.Width; x++)
            {
                var i = (y * pw) + x;
                if (i >= has.Length || !has[i]) continue;
                var patch = (Math.Min(3, y * 4 / texture.Texture.Height) * 4) + Math.Min(3, x * 4 / texture.Texture.Width);
                sums[patch] += picture[i * 4] + picture[(i * 4) + 1] + picture[(i * 4) + 2];
                counts[patch]++;
            }

            var means = Enumerable.Range(0, 16).Where(k => counts[k] > 0).Select(k => sums[k] / counts[k]).ToList();
            if (means.Count < 8 || means.Average() < 1) continue;
            var mean = means.Average();
            var spread = Math.Sqrt(means.Sum(m => (m - mean) * (m - mean)) / means.Count) / mean;
            result.Add(new FloorPiece(index, Math.Round(w), Math.Round(spread, 3)));
        }

        return result.OrderBy(f => f.Unevenness).ThenBy(f => f.Element).ToList();
    }

    /// <summary>The widest an empty level can be, in world units: its automap is at most 256 pixels.</summary>
    public const int MaxFloor = 1536;

    /// <summary>
    /// A new level that is a bare floor: <paramref name="columns"/> × <paramref name="rows"/> copies of a floor
    /// piece of <paramref name="source"/> laid round the origin, walkable to its edge and closed beyond it, lit by
    /// the source level's lights. Pieces from other levels are then set down on it.
    /// </summary>
    public static (byte[] Gob, byte[] Tex) Empty(string newName, int columns, int rows, BgdaArea source, int floorPiece, out Report report)
    {
        if (CheckName(newName) is { } problem) throw new ArgumentException(problem, nameof(newName));
        if (columns < 1 || rows < 1) throw new ArgumentException("The floor needs at least one piece each way.");
        var tile = source.Lift(new[] { floorPiece });
        if (tile[0].Model != null) throw new ArgumentException("That piece stands for a model of another archive; pick a piece of the level's own floor.");
        double width = Math.Round(tile[0].Bounds[3] - tile[0].Bounds[0]), depth = Math.Round(tile[0].Bounds[4] - tile[0].Bounds[1]);
        double thickness = tile[0].Bounds[5] - tile[0].Bounds[2];
        if (width < 8 || depth < 8) throw new ArgumentException("That piece is too small to be a floor.");
        if (thickness > 24) throw new ArgumentException($"That piece is {thickness:0} units high: it isn't a floor.");
        if (columns * width > MaxFloor || rows * depth > MaxFloor)
        {
            throw new ArgumentException($"The floor would be {columns * width:0} × {rows * depth:0} units; an empty level can be up to {MaxFloor} each way.");
        }

        report = new Report { Name = newName };
        var area = BgdaArea.Empty(newName, ShellWorldEntry);
        double x0 = -columns * width / 2.0, y0 = -rows * depth / 2.0;
        for (var j = 0; j < rows; j++)
        for (var i = 0; i < columns; i++)
        {
            area.Place(tile, x0 + ((i + 0.5) * width), y0 + ((j + 0.5) * depth), -thickness, 0, BgdaPieceCollision.None);
        }

        double x1 = -x0, y1 = -y0;

        // one height patch: floor to 8 units from the edge, and a closed ring beyond it so nobody walks off
        const int ring = 3;
        int cx0 = (int)Math.Floor(x0 / 4.0) - ring, cy0 = (int)Math.Floor(y0 / 4.0) - ring;
        int cw = (int)Math.Ceiling(x1 / 4.0) + ring - cx0 + 1, ch = (int)Math.Ceiling(y1 / 4.0) + ring - cy0 + 1;
        var cells = new short[cw * ch];
        for (var j = 0; j < ch; j++)
        for (var i = 0; i < cw; i++)
        {
            double x = (cx0 + i) * 4.0, y = (cy0 + j) * 4.0;
            var inside = x >= x0 + 8 && x <= x1 - 8 && y >= y0 + 8 && y <= y1 - 8;
            cells[(j * cw) + i] = inside ? (short)0 : (short)((118 << 4) | 1);
        }

        area.World.Records.Add(new BgdaWorldParts.Record
        {
            MinX = (short)(cx0 * 4), MinY = (short)(cy0 * 4), MaxX = (short)((cx0 + cw - 1) * 4), MaxY = (short)((cy0 + ch - 1) * 4), Flags = 4,
            Patch = new BgdaWorldParts.Patch { X0 = cx0, Y0 = cy0, Width = cw, Height = ch, Cells = cells },
        });

        // every 12-unit cell lit, over the floor and a little more
        int lx0 = (int)Math.Floor((x0 - 24) / 12.0), ly0 = (int)Math.Floor((y0 - 24) / 12.0);
        area.World.NewLight(lx0, ly0, (int)Math.Ceiling((x1 + 24) / 12.0) - lx0, (int)Math.Ceiling((y1 + 24) / 12.0) - ly0, true);
        area.World.Automap = Automap(x0, y0, x1, y1);

        area.Objects.Add(new ObjectData("Player1", 16384, new[] { 0f, 0f, 0f }, new List<string> { "default=1" }));
        foreach (var light in source.Objects.Where(o => o.Name.Contains("Light", StringComparison.Ordinal)))
        {
            area.Objects.Add(new ObjectData(light.Name, light.I6, (float[])light.Floats.Clone(), new List<string>(light.Properties)));
        }

        area.ObjectsChanged();
        report.Objects = area.Objects.Count;
        if (report.Objects == 1) report.Notes.Add($"{source.Name} has no light objects: the new level will be dark until it gets some.");
        area.SetFile("dialog.bin", new byte[68]);
        area.SetFile("script.scr", Array.Empty<byte>());
        foreach (var name in new[] { BgdaArchiveDeletion.EnvArchive, BgdaArchiveDeletion.WaterEnvArchive })
        {
            var i = source.Archives.FindIndex(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) area.Archives.Add(source.Archives[i]);
            else report.Notes.Add($"{source.Name} has no {name} to take along{(name == BgdaArchiveDeletion.WaterEnvArchive ? ", which the game uses at every level start without checking" : "")}.");
        }

        area.LevelArchiveLast();
        var result = area.Save(out var saved);
        report.Pieces = saved.Pieces;
        report.Archives = area.Archives.Select(a => a.Name).Append(newName + ".lmp").ToList();
        report.Files = area.Files.Select(f => f.Name).Append(area.WorldEntry).ToList();
        report.Notes.Add($"The floor is {columns * width:0} × {rows * depth:0} units round 0, 0, of {columns * rows} copies of {source.Name} #{floorPiece}.");
        report.Notes.Add($"Add {newName.ToUpperInvariant()}.GOB and {newName.ToUpperInvariant()}.TEX to the disc image's folder listing, or the game stops when the level is entered.");
        return result;
    }

    // ── the automap of a plain rectangle, as the first built level has it: 0.12 pixels a unit, a 32-pixel border ──

    private static readonly byte[][] AutomapPalette =
    {
        new byte[] { 0, 0, 0, 0 }, new byte[] { 8, 8, 8, 4 }, new byte[] { 24, 24, 24, 10 }, new byte[] { 38, 38, 38, 14 },
        new byte[] { 62, 62, 62, 23 }, new byte[] { 94, 94, 94, 29 }, new byte[] { 120, 120, 120, 34 }, new byte[] { 140, 140, 140, 38 },
        new byte[] { 160, 160, 160, 36 }, new byte[] { 206, 206, 206, 39 }, new byte[] { 216, 216, 216, 33 }, new byte[] { 230, 230, 230, 59 },
        new byte[] { 244, 244, 244, 38 }, new byte[] { 246, 246, 246, 21 }, new byte[] { 254, 254, 254, 8 }, new byte[] { 254, 254, 254, 12 },
    };

    private static byte[] Automap(double x0, double y0, double x1, double y1)
    {
        double minX = Math.Min(0, x0), maxX = Math.Max(0, x1), minY = Math.Min(0, y0), maxY = Math.Max(0, y1);
        double mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
        int width = (int)(((maxX - minX) * 0.12) + 0.5) + 65, height = (int)(((maxY - minY) * 0.12) + 0.5) + 65;
        var solid = new bool[width * height];
        for (var r = 0; r < height; r++)
        for (var q = 0; q < width; q++)
        {
            double x = mx + ((q + 0.5 - (width / 2)) / 0.12), y = my + ((r + 0.5 - (height - (height / 2))) / 0.12);
            solid[(r * width) + q] = x >= x0 - 2 && x <= x1 + 2 && y >= y0 + 2 && y <= y1 + 2;
        }

        bool[] Grow(bool[] m)
        {
            var g = new bool[m.Length];
            for (var r = 0; r < height; r++)
            for (var q = 0; q < width; q++)
            {
                var any = false;
                for (var dr = -1; dr <= 1 && !any; dr++)
                for (var dq = -1; dq <= 1 && !any; dq++)
                {
                    int rr = r + dr, qq = q + dq;
                    if (rr >= 0 && rr < height && qq >= 0 && qq < width && m[(rr * width) + qq]) any = true;
                }

                g[(r * width) + q] = any;
            }

            return g;
        }

        var index = new byte[width * height];
        var ringNow = (bool[])solid.Clone();
        foreach (var colour in new byte[] { 8, 5, 3, 1 })
        {
            var next = Grow(ringNow);
            for (var k = 0; k < index.Length; k++)
            {
                if (next[k] && !ringNow[k]) index[k] = colour;
            }

            ringNow = next;
        }

        for (var k = 0; k < index.Length; k++)
        {
            if (solid[k]) index[k] = 14;
        }

        var inside = (bool[])solid.Clone();
        foreach (var colour in new byte[] { 10, 13, 15 })
        {
            var outside = Grow(inside.Select(v => !v).ToArray());
            for (var k = 0; k < index.Length; k++)
            {
                if (inside[k] && outside[k]) index[k] = colour;
            }

            inside = outside.Select(v => !v).ToArray();
        }

        return AutomapTex(index, width, height);
    }

    // 16 colours, 4 bits a pixel, in the .tex form the stock levels carry at +0x6C
    private static byte[] AutomapTex(byte[] index, int width, int height)
    {
        int tw = Math.Max(6, (int)Math.Ceiling(Math.Log2(width))), th = Math.Max(6, (int)Math.Ceiling(Math.Log2(height)));
        var log = Math.Max(tw, th);
        var side = 1 << log;
        if (side is not (64 or 128 or 256)) throw new InvalidOperationException("The level is too big for an automap of a size the stock levels have.");
        var tbw = side / 64;
        var packed = new List<byte>((index.Length / 2) + 16);
        for (var k = 0; k < index.Length; k += 2) packed.Add((byte)(index[k] | ((k + 1 < index.Length ? index[k + 1] : 0) << 4)));
        while (packed.Count % 16 != 0) packed.Add(0);
        var quads = packed.Count / 16;
        var gsBlocks = (side == 64 ? 0x08 : side == 128 ? 0x20 : 0x80) + 5;
        var tex0 = (uint)(tbw | (0x14 << 6) | (log << 12) | (log << 16) | (1 << 20));

        var body = new List<byte>();
        void Quad(ulong low, ulong high)
        {
            body.AddRange(BitConverter.GetBytes(low));
            body.AddRange(BitConverter.GetBytes(high));
        }

        void Tag(int loop, int flag, int registers = 1, ulong which = 0xE) =>
            Quad((ulong)loop | 0x8000 | ((ulong)flag << 58) | ((ulong)(registers & 15) << 60), which);

        Tag(4, 0);
        Quad(1UL << 48, 0x50);
        Quad(0, 0x51);
        Quad(8 | (2UL << 32), 0x52);
        Quad(0, 0x53);
        Tag(4, 2, 0, 0);
        foreach (var colour in AutomapPalette) body.AddRange(colour);
        Tag(3, 0);
        Quad(((ulong)tbw << 48) | (0x14UL << 56), 0x50);
        Quad((ulong)width | ((ulong)height << 32), 0x52);
        Quad(0, 0x53);
        Tag(quads, 2, 0, 0);
        body.AddRange(packed);

        var result = new byte[0x80 + body.Count];
        BitConverter.GetBytes((ushort)width).CopyTo(result, 0);
        BitConverter.GetBytes((ushort)height).CopyTo(result, 2);
        BitConverter.GetBytes((ushort)gsBlocks).CopyTo(result, 4);
        BitConverter.GetBytes((ushort)(body.Count / 16)).CopyTo(result, 6);
        BitConverter.GetBytes((ushort)0x2450).CopyTo(result, 8);
        BitConverter.GetBytes(tex0).CopyTo(result, 12);
        BitConverter.GetBytes(0x80).CopyTo(result, 16);
        body.CopyTo(result, 0x80);
        return result;
    }
}
