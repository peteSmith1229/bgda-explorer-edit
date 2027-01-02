// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/AreaBuilderModel.cs
//
// Build Area (Dark Alliance): what each button of AreaBuilderWindow does, with no window in it
// so it can be tested. Levels are found by name as NAME.GOB and NAME.TEX, in the work folder
// first and then in the game's own folder, which is only ever read (unless it is the work
// folder too). Everything written goes to the work folder; a file that is overwritten there
// is first kept as NAME.GOB.bak / NAME.TEX.bak, once.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

/// <summary>What the person typed can't be done; the message says why.</summary>
public sealed class AreaBuilderException : Exception
{
    public AreaBuilderException(string message) : base(message)
    {
    }
}

/// <summary>One end of a way between two levels, as typed.</summary>
public sealed class AreaBuilderDoorFields
{
    public string TriggerX = "", TriggerY = "", ArriveX = "", ArriveY = "";
    public string Facing = "90";
    public string Icon = "north";
    public string PromptKey = "";
    public string[] Prompts = { "", "", "", "", "" };
}

/// <summary>A level found in the folders. One that is in both is the work folder's.</summary>
public sealed record AreaBuilderLevel(string Name, bool InWork, bool FromFile = false)
{
    /// <summary>What to say beside its name.</summary>
    public string Where => FromFile ? "a file" : InWork ? "yours" : "the game's";

    public override string ToString() => Name;
}

public sealed class AreaBuilderModel
{
    /// <summary>The game's own level files (BG\DATA): read, never written, unless it is the work folder too.</summary>
    public string GameFolder { get; set; } = "";

    /// <summary>Where the levels being built are, and where everything is written.</summary>
    public string WorkFolder { get; set; } = "";

    /// <summary>The full paths written so far, newest last.</summary>
    public List<string> Written { get; } = new();

    // ── finding and writing levels ──

    public static string CleanName(string level) => level.Trim().ToLowerInvariant();

    private static string? FileIn(string folder, string name)
    {
        if (folder.Length == 0 || !Directory.Exists(folder)) return null;
        var exact = Path.Combine(folder, name);
        if (File.Exists(exact)) return exact;
        return Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A level's two files: in the work folder if it is there, else in the game's. Null when neither has it.</summary>
    public (string Gob, string Tex)? Find(string level)
    {
        level = CleanName(level);
        if (level.Length == 0) return null;
        foreach (var folder in new[] { WorkFolder, GameFolder })
        {
            var gob = FileIn(folder, level.ToUpperInvariant() + ".GOB");
            var tex = FileIn(folder, level.ToUpperInvariant() + ".TEX");
            if (gob != null && tex != null) return (gob, tex);
        }

        return null;
    }

    /// <summary>Every level whose two files are in the work folder or the game's: the work folder's first, each by name.</summary>
    public List<AreaBuilderLevel> Levels()
    {
        var result = new List<AreaBuilderLevel>();
        foreach (var (folder, work) in new[] { (WorkFolder, true), (GameFolder, false) })
        {
            if (folder.Length == 0 || !Directory.Exists(folder)) continue;
            var files = Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)!.ToLowerInvariant()).ToHashSet();
            result.AddRange(files.Where(f => f.EndsWith(".gob", StringComparison.Ordinal) && files.Contains(f[..^4] + ".tex")).Select(f => f[..^4])
                .Where(n => result.All(r => r.Name != n)).OrderBy(n => n, StringComparer.Ordinal).Select(n => new AreaBuilderLevel(n, work)).ToList());
        }

        return result;
    }

    /// <summary>Why a new level can't have this name, or null when it can.</summary>
    public string? NameProblem(string name)
    {
        name = CleanName(name);
        if (BgdaNewArea.CheckName(name) is { } problem) return problem;
        return Find(name) == null ? null : $"There is a level named {name} already.";
    }

    /// <summary>A level's two files, to look at.</summary>
    public (string Name, byte[] Gob, byte[] Tex) Load(string level) => Read(level, "the level");

    // ── undo ──

    private sealed record Step(string What, List<(string Path, byte[]? Before, byte[] After)> Files);

    private readonly List<Step> _steps = new();
    private Step? _step;

    /// <summary>What <see cref="Undo"/> would undo, or null when there is nothing.</summary>
    public string? UndoName => _steps.Count == 0 ? null : _steps[^1].What;

    /// <summary>Does one step: the files it writes can be put back by <see cref="Undo"/>.</summary>
    public string Do(string what, Func<string> step)
    {
        _step = new Step(what, new List<(string, byte[]?, byte[])>());
        try
        {
            return step();
        }
        finally
        {
            if (_step.Files.Count > 0) _steps.Add(_step);
            _step = null;
        }
    }

    /// <summary>
    /// Puts the files of the last step back as they were, and takes away the ones it made. A file that something else
    /// has changed since is left alone, and nothing is undone.
    /// </summary>
    public string Undo()
    {
        if (_steps.Count == 0) throw new AreaBuilderException("There is nothing to undo.");
        var step = _steps[^1];
        foreach (var (path, _, after) in step.Files)
        {
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(after))
            {
                throw new AreaBuilderException($"{Path.GetFileName(path)} was changed by something else since, so this step can't be undone.");
            }
        }

        var text = new StringBuilder();
        text.AppendLine($"Undone: {step.What}.");
        foreach (var (path, before, _) in Enumerable.Reverse(step.Files))
        {
            if (before == null)
            {
                File.Delete(path);
                Written.Remove(path);
            }
            else File.WriteAllBytes(path, before);
            text.AppendLine(before == null ? $"  taken away: {path}" : $"  as it was: {path}");
        }

        _steps.RemoveAt(_steps.Count - 1);
        return text.ToString();
    }

    private (string Name, byte[] Gob, byte[] Tex) Read(string level, string what)
    {
        var name = CleanName(level);
        if (name.Length == 0) throw new AreaBuilderException($"Name {what}.");
        if (_pieceFiles.TryGetValue(name, out var file)) return (name, file.Gob, file.Tex);
        var found = Find(name) ?? throw new AreaBuilderException(
            $"{name.ToUpperInvariant()}.GOB and {name.ToUpperInvariant()}.TEX aren't in the work folder or the game folder.");
        return (name, File.ReadAllBytes(found.Gob), File.ReadAllBytes(found.Tex));
    }

    private BgdaArea Open(string level, string what)
    {
        var (name, gob, tex) = Read(level, what);
        try
        {
            return BgdaArea.Open(name, gob, tex);
        }
        catch (InvalidDataException ex)
        {
            throw new AreaBuilderException($"{name}: {ex.Message}");
        }
    }

    private void Write(string level, byte[]? gob, byte[]? tex, StringBuilder text)
    {
        if (WorkFolder.Length == 0) throw new AreaBuilderException("Choose the work folder: the folder the levels being built are written to.");
        Directory.CreateDirectory(WorkFolder);
        foreach (var (data, extension) in new[] { (gob, ".GOB"), (tex, ".TEX") })
        {
            if (data == null) continue;
            var path = FileIn(WorkFolder, level.ToUpperInvariant() + extension) ?? Path.Combine(WorkFolder, level.ToUpperInvariant() + extension);
            byte[]? before = null;
            if (File.Exists(path))
            {
                before = File.ReadAllBytes(path);
                if (before.AsSpan().SequenceEqual(data)) continue;
                if (!File.Exists(path + ".bak"))
                {
                    File.Copy(path, path + ".bak");
                    text.AppendLine($"  kept the file as it was: {Path.GetFileName(path)}.bak");
                }
            }

            File.WriteAllBytes(path, data);
            _step?.Files.Add((path, before, data));
            Written.Remove(path);
            Written.Add(path);
            text.AppendLine($"  written: {path} ({data.Length:N0} bytes)");
        }
    }

    private void Save(BgdaArea area, StringBuilder text)
    {
        var (gob, tex) = area.Save(out var saved);
        text.AppendLine($"  {area.Name}: {saved.Pieces:N0} pieces, {saved.Textures:N0} textures in {saved.TexturePieces} pieces of texture memory" +
                        (saved.TexturesPainted > 0 ? $", {saved.TexturesPainted} pictures painted" : "") +
                        (saved.TexturesDropped > 0 ? $", {saved.TexturesDropped} unused textures left out" : "") +
                        (saved.PathCellsChanged > 0 ? $", {saved.PathCellsChanged} path cells changed" : ""));
        Write(area.Name, gob, tex, text);
    }

    // ── what was typed ──

    private static double Number(string text, string what)
    {
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new AreaBuilderException($"{what} isn't a number: \"{text.Trim()}\".");
        }

        return value;
    }

    private static int Whole(string text, string what, int low, int high)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < low || value > high)
        {
            throw new AreaBuilderException($"{what} must be a whole number from {low} to {high}: \"{text.Trim()}\".");
        }

        return value;
    }

    /// <summary>Piece numbers as typed: "10, 11 16-18" is 10, 11, 16, 17, 18.</summary>
    public static List<int> Pieces(string text, bool mayBeEmpty = false)
    {
        var result = new List<int>();
        foreach (var part in text.Split(new[] { ',', ' ', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var range = part.Split('-');
            if (range.Length is 1 or 2 && range.All(r => int.TryParse(r, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                int first = int.Parse(range[0], CultureInfo.InvariantCulture), last = int.Parse(range[^1], CultureInfo.InvariantCulture);
                if (last < first || last - first > 5000) throw new AreaBuilderException($"\"{part}\" isn't a range of piece numbers.");
                for (var i = first; i <= last; i++)
                {
                    if (!result.Contains(i)) result.Add(i);
                }

                continue;
            }

            throw new AreaBuilderException($"\"{part}\" isn't a piece number. Give the numbers the Level view shows, as in 10, 11 or 16-18.");
        }

        if (result.Count == 0 && !mayBeEmpty) throw new AreaBuilderException("Give the numbers of the pieces, as the Level view shows them.");
        return result;
    }

    private static void CheckPieces(BgdaArea area, IEnumerable<int> pieces)
    {
        foreach (var i in pieces)
        {
            if (i >= area.World.Elements.Count) throw new AreaBuilderException($"{area.Name} has pieces 0 to {area.World.Elements.Count - 1}; there is no piece {i}.");
        }
    }

    /// <summary>Piece numbers as they are typed: 10, 11, 12, 16 is "10-12, 16".</summary>
    public static string PieceText(IEnumerable<int> pieces)
    {
        var sorted = pieces.Distinct().OrderBy(i => i).ToList();
        var parts = new List<string>();
        for (var i = 0; i < sorted.Count;)
        {
            var j = i;
            while (j + 1 < sorted.Count && sorted[j + 1] == sorted[j] + 1) j++;
            parts.Add(j == i ? $"{sorted[i]}" : j == i + 1 ? $"{sorted[i]}, {sorted[j]}" : $"{sorted[i]}-{sorted[j]}");
            i = j + 1;
        }

        return string.Join(", ", parts);
    }

    private static string Notes(IEnumerable<string> notes) => string.Concat(notes.Select(n => "  " + n + Environment.NewLine));

    // ── new areas ──

    private string NewName(string name)
    {
        name = CleanName(name);
        if (BgdaNewArea.CheckName(name) is { } problem) throw new AreaBuilderException(problem);
        if (Find(name) is { } there)
        {
            throw new AreaBuilderException($"There is a level named {name} already ({there.Gob}). Pick another name, or move that level's files away first.");
        }

        return name;
    }

    /// <summary>A new level that is another under a new name.</summary>
    public string NewCopy(string name, string from, bool everything)
    {
        name = NewName(name);
        var source = Read(from, "the level to copy");
        var text = new StringBuilder();
        try
        {
            var (gob, tex) = BgdaNewArea.Copy(source.Name, source.Gob, source.Tex, name, everything, out var report);
            text.AppendLine($"New area {name}: {(everything ? "everything of" : "the building of")} {source.Name}, {report.Pieces:N0} pieces, {report.Objects} objects" +
                            (report.ObjectsLeftOut > 0 ? $" ({report.ObjectsLeftOut} left behind)" : "") + ".");
            text.AppendLine($"  archives: {string.Join(", ", report.Archives)}" + (report.ArchivesLeftOut.Count > 0 ? $"; left behind: {string.Join(", ", report.ArchivesLeftOut)}" : ""));
            text.Append(Notes(report.Notes));
            Write(name, gob, tex, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    /// <summary>A new level that is a bare floor of one piece of another level, laid again and again.</summary>
    public string NewEmpty(string name, string floorLevel, string floorPiece, string columns, string rows)
    {
        name = NewName(name);
        var source = Open(floorLevel, "the level the floor piece comes from");
        var piece = Whole(floorPiece, "The floor piece", 0, 32767);
        CheckPieces(source, new[] { piece });
        var text = new StringBuilder();
        try
        {
            var (gob, tex) = BgdaNewArea.Empty(name, Whole(columns, "The floor's width in pieces", 1, 64), Whole(rows, "The floor's depth in pieces", 1, 64), source, piece, out var report);
            text.AppendLine($"New area {name}: an empty floor, {report.Pieces} pieces, {report.Objects} objects (where the heroes arrive, and {source.Name}'s lights).");
            text.Append(Notes(report.Notes));
            Write(name, gob, tex, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    /// <summary>What <see cref="NewEmpty"/> would write, without writing it: to look at first.</summary>
    public (byte[] Gob, byte[] Tex) PreviewEmpty(string name, string floorLevel, int piece, int columns, int rows)
    {
        var source = Open(floorLevel, "the level the floor piece comes from");
        CheckPieces(source, new[] { piece });
        try
        {
            return BgdaNewArea.Empty(name, columns, rows, source, piece, out _);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }
    }

    /// <summary>The level's plain floor pieces, the most evenly lit first: a patch of light on a piece shows as a pattern.</summary>
    public static List<BgdaNewArea.FloorPiece> FloorPieces(BgdaArea level) => BgdaNewArea.FloorPieces(level);

    // ── pieces to Blender and from it ──

    /// <summary>
    /// The pieces of the files read (<see cref="ImportPieces"/>), each file as a small level of its own that is only in memory: pieces are looked at, picked
    /// and set down from it as from any level.
    /// </summary>
    private readonly Dictionary<string, (string Path, byte[] Gob, byte[] Tex)> _pieceFiles = new();

    /// <summary>The names pieces from files go by, to list after the levels.</summary>
    public List<AreaBuilderLevel> PieceFiles() => _pieceFiles.Keys.Select(n => new AreaBuilderLevel(n, false, true)).ToList();

    /// <summary>The levels a new piece's picture may take its size from, beside the one being built: they have the big ones and many small.</summary>
    private static readonly string[] SizeLevels = { "tavern", "town", "thieves1", "cellar1", "thieves2", "swamp2" };

    /// <summary>Pieces of a level as a glTF file (.glb) for Blender.</summary>
    public byte[] ExportPieces(string level, string pieces)
    {
        var area = Open(level, "the level the pieces are in");
        var numbers = Pieces(pieces);
        CheckPieces(area, numbers);
        try
        {
            return BgdaPieceGltf.Export(area.Lift(numbers));
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            throw new AreaBuilderException(ex.Message);
        }
    }

    /// <summary>
    /// Reads pieces from a glTF file. They are then a "level" of their own to pick from, under <paramref name="name"/>; reading the same file again
    /// replaces them. <paramref name="decode"/> turns a picture file's bytes into its pixels. Returns what to say about them.
    /// </summary>
    public string ImportPieces(string path, string level, Func<byte[], BgdaPieceGltf.Image> decode, out string name)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        byte[]? Neighbour(string relative)
        {
            var p = Path.GetFullPath(Path.Combine(folder, relative));
            return File.Exists(p) ? File.ReadAllBytes(p) : null;
        }

        var opened = new Dictionary<string, BgdaArea?>();
        BgdaArea? Area(string wanted)
        {
            wanted = CleanName(wanted);
            if (opened.TryGetValue(wanted, out var area)) return area;
            return opened[wanted] = wanted.Length > 0 && (Find(wanted) != null || _pieceFiles.ContainsKey(wanted)) ? Open(wanted, "a level") : null;
        }

        name = _pieceFiles.FirstOrDefault(f => f.Value.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).Key ?? NewFileName(path);
        try
        {
            var sizes = BgdaPieceGltf.Sizes(new[] { level }.Concat(SizeLevels).Distinct().Select(Area).OfType<BgdaArea>().SelectMany(a => a.Textures.Values).Distinct());
            var head = opened.Values.OfType<BgdaArea>().SelectMany(a => a.World.Elements).FirstOrDefault(e => e.Mesh.Length >= 0x40)?.Mesh
                       ?? throw new AreaBuilderException("Choose the folder of the game's levels first: a new piece takes some settings from theirs.");
            var from = new HashSet<string>();
            BgdaPiece? Piece(string wanted, int number)
            {
                if (Area(wanted) is not { } area || number >= area.World.Elements.Count || !area.Textures.ContainsKey(area.World.Elements[number])) return null;
                from.Add(area.Name);
                return area.Lift(new[] { number })[0];
            }

            var read = BgdaPieceGltf.Import(File.ReadAllBytes(path), Piece, sizes, head, decode, Neighbour);
            var made = BgdaArea.Empty(name, name + ".world");
            made.PathFromNothing = false;   // nobody walks in it, but a level must have some collision
            made.World.Records.Add(new BgdaWorldParts.Record { MaxX = 4, MaxY = 4, Patch = new BgdaWorldParts.Patch { Width = 2, Height = 2, Cells = Enumerable.Repeat((short)(BgdaWorldParts.Patch.NoFloor << 4), 4).ToArray() } });
            // pieces that kept a level's textures are painted for its light, so they can be matched to another's; ones with pictures of their own aren't
            if (from.Count == 1 && read.Pieces.All(p => p.Texture?.Picture == null))
            {
                made.Objects.AddRange(opened[from.First()]!.Objects.Where(o => o.Name is "Ambient_Light" or "Directional_Light"));
                made.ObjectsChanged();
            }

            made.Place(read.Pieces, 0, 0, null, 0, BgdaPieceCollision.None);
            var (gob, tex) = made.Save(out _);
            _pieceFiles[name] = (path, gob, tex);
            var text = new StringBuilder();
            text.AppendLine($"Read from {Path.GetFileName(path)}: {read.Pieces.Count} piece{(read.Pieces.Count == 1 ? "" : "s")}, {read.Triangles:N0} triangles, {read.MeshBytes:N0} bytes of shapes. Listed as \"{name}\".");
            foreach (var note in read.Notes) text.AppendLine("  " + note);
            return text.ToString();
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or
                                       KeyNotFoundException or IndexOutOfRangeException or System.Text.Json.JsonException)
        {
            throw new AreaBuilderException($"{Path.GetFileName(path)}: {ex.Message}");
        }
    }

    /// <summary>All of a level's piece numbers, as they are typed.</summary>
    public string EveryPiece(string level) => PieceText(Enumerable.Range(0, Open(level, "the level").World.Elements.Count));

    /// <summary>A name for a file's pieces that no level or other file has.</summary>
    private string NewFileName(string path)
    {
        var clean = new string(Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9').Take(12).ToArray());
        if (clean.Length == 0 || char.IsAsciiDigit(clean[0])) clean = "file" + clean;
        for (var n = 1;; n++)
        {
            var name = n == 1 ? clean : clean + n;
            if (Find(name) == null && !_pieceFiles.ContainsKey(name)) return name;
        }
    }

    // ── pieces ──

    private static string Many(int count, string one) => $"{count:N0} {one}{(count == 1 ? "" : "s")}";

    /// <summary>Sets pieces of another level down in the level being built, as one group.</summary>
    public string SetDown(string level, string fromLevel, string pieces, string x, string y, string z, int quarterTurns, BgdaPieceCollision collision, bool tint)
    {
        var area = Open(level, "the level being built");
        var from = CleanName(fromLevel) == area.Name ? area : Open(fromLevel, "the level the pieces come from");
        var numbers = Pieces(pieces);
        CheckPieces(from, numbers);
        double px = Number(x, "x"), py = Number(y, "y");
        double? pz = z.Trim().Length == 0 ? null : Number(z, "The height");
        var text = new StringBuilder();
        try
        {
            var group = from.Lift(numbers);
            var gains = (Red: 1.0, Green: 1.0, Blue: 1.0);
            if (tint && !ReferenceEquals(from, area))
            {
                gains = BgdaArea.LightGains(from.Objects, area.Objects);
                foreach (var piece in group.Where(p => p.Texture != null)) piece.Texture = area.Tinted(piece.Texture!, gains.Red, gains.Green, gains.Blue);
            }

            var report = area.Place(group, px, py, pz, quarterTurns, collision, from);
            var b = report.Elements.Select(e => e.Bounds).ToList();
            text.AppendLine($"Set down in {area.Name}: {from.Name} {string.Join(", ", numbers.Select(n => "#" + n))} as pieces " +
                            $"{area.World.Elements.Count - report.Elements.Count} to {area.World.Elements.Count - 1}.");
            text.AppendLine(FormattableString.Invariant(
                $"  it stands from {b.Min(v => v[0]):0.#}, {b.Min(v => v[1]):0.#} to {b.Max(v => v[3]):0.#}, {b.Max(v => v[4]):0.#}, {b.Min(v => v[2]):0.#} to {b.Max(v => v[5]):0.#} high"));
            text.AppendLine($"  {report.NewTextures} textures brought, " +
                            (report.Ground is { } ground ? $"and the ground as it is in {from.Name}: {Many(ground.Records, "record")}, {Many(ground.Cells, "collision cell")}" : $"{report.CollisionCells} collision cells stop a hero") +
                            (gains != (1.0, 1.0, 1.0) ? FormattableString.Invariant($", colours × {gains.Red:0.00}, {gains.Green:0.00}, {gains.Blue:0.00} for this level's light") : ""));
            if (report.Ground is { } left)
            {
                if (left.Cells == 0) text.AppendLine($"  {from.Name} has no ground of its own there: choose \"its shape\" for them instead.");
                if (left.OfOthers > 0) text.AppendLine($"  {Many(left.OfOthers, "record")} left behind, of pieces you didn't pick");
                if (left.OfDoors > 0) text.AppendLine($"  {Many(left.OfDoors, "record")} left behind, of doors: Swinging Door makes a door's own");
            }
            else if (collision != BgdaPieceCollision.None && report.CollisionCells == 0) text.AppendLine("  nothing of it is high enough to stop a hero (5 units).");
            Save(area, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    /// <summary>Takes pieces out of the level being built.</summary>
    public string TakeOut(string level, string pieces, bool clearCollision)
    {
        var area = Open(level, "the level being built");
        var numbers = Pieces(pieces);
        CheckPieces(area, numbers);
        var text = new StringBuilder();
        var doors = area.World.Doors.Count;
        var cleared = area.Remove(numbers, clearCollision);
        text.AppendLine($"Taken out of {area.Name}: {numbers.Count} pieces ({string.Join(", ", numbers.Take(30))}{(numbers.Count > 30 ? ", …" : "")}).");
        text.AppendLine($"  {cleared} collision cells under them are floor again" + (doors > area.World.Doors.Count ? $"; {doors - area.World.Doors.Count} doors went with them" : "") +
                        ". The pieces after them now have lower numbers.");
        if (doors > area.World.Doors.Count) text.AppendLine("  Take the doors' DoorSwing objects out in the Level view too.");
        try
        {
            Save(area, text);
        }
        catch (InvalidOperationException ex)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    // ── holes ──

    public string CutHole(string level, string x0, string y0, string x1, string y1, string z0, string z1, string pieces, bool closeCollision)
    {
        var area = Open(level, "the level being built");
        var numbers = Pieces(pieces, true);
        CheckPieces(area, numbers);
        var text = new StringBuilder();
        var report = area.CutHole(Number(x0, "The first x"), Number(y0, "The first y"), Number(x1, "The second x"), Number(y1, "The second y"),
            Number(z0, "The lower height"), Number(z1, "The upper height"), numbers.Count == 0 ? null : numbers, closeCollision);
        text.AppendLine($"Hole in {area.Name}: {report.Triangles} triangles switched off in {report.Pieces} pieces, {report.CellsClosed} collision cells closed to walking.");
        if (report.PlacesDivided > 0)
        {
            text.AppendLine($"  The level uses the same mesh in {report.PlacesDivided} places. The strips the hole touches are pieces of their own now ({report.PiecesAdded} more, at the end of the list), so the other places stay whole and it takes {report.MeshBytes / 1024.0:0.#} KB of the level's memory instead of a full copy for each piece that is cut.");
        }
        else if (report.MeshBytes > 0)
        {
            text.AppendLine($"  Other places use the same mesh, so each piece that is cut has a copy of its own now: {report.MeshBytes / 1024.0:0.#} KB more of the level's memory.");
        }

        if (report.Triangles == 0)
        {
            text.AppendLine("  No triangle lies wholly inside that box, so nothing was cut. A triangle is only switched off when all three of its corners are inside.");
            if (report.CellsClosed == 0) return text.ToString();
        }

        try
        {
            Save(area, text);
        }
        catch (InvalidOperationException ex)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    // ── a piece that swings ──

    /// <summary>
    /// Hangs a piece of the level being built on a hinge, with the DoorSwing object that turns it. With a
    /// <paramref name="scriptName"/> only a script opens it. <paramref name="sound"/>: empty for the game's wooden door, "jail" for a barred one, "none".
    /// </summary>
    public string MakeDoor(string level, string piece, string x, string y, bool towards, string? scriptName, string sound)
    {
        var area = Open(level, "the level being built");
        var numbers = Pieces(piece);
        CheckPieces(area, numbers);
        if (numbers.Count != 1) throw new AreaBuilderException("Pick one piece: each door has a hinge of its own.");
        double hingeX = Number(x, "The hinge's x"), hingeY = Number(y, "The hinge's y");
        var properties = new List<string>();
        if (scriptName != null) properties.Add("callName=" + NameForScript(area, scriptName, "the door"));

        if (sound.Length > 0) properties.Add("sound=" + sound);
        var text = new StringBuilder();
        try
        {
            var report = area.MakeDoor(numbers[0], hingeX, hingeY, towards, properties);
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"Piece {numbers[0]} of {area.Name} swings now, on a hinge at {report.Hinge.X:0.##}, {report.Hinge.Y:0.##}. It reaches {report.Reach:0} units and opens {(towards ? "towards" : "away from")} player 1."));
            text.AppendLine($"  Shut, it stops heroes in {report.CellsClosed} collision cells; {report.CellsCleared} cells of the level's own collision under it are floor now.");
            text.AppendLine($"  DoorSwing object added{(properties.Count > 0 ? " with " + string.Join(", ", properties) : "")}.");
            text.AppendLine(scriptName != null
                ? $"  Heroes can't open it. This opens it from the level's script: callScript(\"*{scriptName.Trim()}\", 0);"
                : "  Heroes open it as any door of the game. For a lock, give the object key=@FLAG in the Level view.");
            if (area.Objects.Where(o => o.Name == "DoorSwing" && !ReferenceEquals(o, report.Object) && o.Floats.Length > 1)
                .Any(o => Math.Abs(o.Floats[0] - report.Hinge.X) < BgdaArea.DoorSwingReach && Math.Abs(o.Floats[1] - report.Hinge.Y) < BgdaArea.DoorSwingReach))
            {
                text.AppendLine("  Another DoorSwing stands within 80 units. Each takes the nearest door, so check in the game that each turns its own.");
            }

            Save(area, text);
        }
        catch (InvalidOperationException ex)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    /// <summary>A callName that is fit for the game and new in the level.</summary>
    private static string NameForScript(BgdaArea area, string scriptName, string what)
    {
        var name = scriptName.Trim();
        if (name.Length is 0 or > 31 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            throw new AreaBuilderException($"Give {what} a name for the script: letters, digits and _, 31 at most.");
        }

        if (area.Objects.Any(o => string.Equals(o.GetProperty("callName"), name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AreaBuilderException($"{area.Name} already has something called \"{name}\". Choose another name.");
        }

        return name;
    }

    /// <summary>
    /// Lets the level's script take the pieces away while the game runs, all of them in one frame. With <paramref name="ground"/> heroes can walk where they stood
    /// from then on.
    /// </summary>
    public string MakeVanish(string level, string pieces, string scriptName, bool ground)
    {
        var area = Open(level, "the level being built");
        var numbers = Pieces(pieces);
        CheckPieces(area, numbers);
        if (numbers.Count == 0) throw new AreaBuilderException("Pick the pieces first.");
        var name = NameForScript(area, scriptName, "them");
        var text = new StringBuilder();
        try
        {
            var report = area.MakeVanish(numbers, name, ground);
            text.AppendLine($"The level's script can take {numbers.Count} {(numbers.Count == 1 ? "piece" : "pieces")} of {area.Name} away now: callScript(\"*{name}\", 0);");
            text.AppendLine($"  They have moved to the end of the level's list: {report.Pieces[0]}{(report.Pieces.Count > 1 ? $" to {report.Pieces[^1]}" : "")}. The pieces after them now have lower numbers.");
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"  DoorSwing object \"{name}\" added at {report.Hinge.X:0}, {report.Hinge.Y:0}, far outside the level: they are doors on a hinge there. Leave it where it is. One frame after the call they are {report.FirstFrame:0} units away."));
            text.AppendLine(ground
                ? $"  Heroes can walk where they stood once they are gone ({report.CellsOpened} collision cells)."
                : "  What stops heroes there stays as it is.");
            text.AppendLine("  A level that isn't kept in the saved game has them back on the next visit, so let its start function call it again.");
            Save(area, text);
        }
        catch (InvalidOperationException ex)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    // ── the way between two levels ──

    private (byte[] Gob, string Text) DoorEnd(string level, byte[] gob, string other, AreaBuilderDoorFields fields)
    {
        var end = new BgdaDoorEnd
        {
            TriggerX = (float)Number(fields.TriggerX, $"{level}: the trigger's x"), TriggerY = (float)Number(fields.TriggerY, $"{level}: the trigger's y"),
            ArriveX = (float)Number(fields.ArriveX, $"{level}: the arrival's x"), ArriveY = (float)Number(fields.ArriveY, $"{level}: the arrival's y"),
            Icon = fields.Icon.Trim().ToLowerInvariant(), PromptKey = fields.PromptKey.Trim(),
        };
        var facing = Number(fields.Facing, $"{level}: the way the heroes face");
        end.ArriveFacing = unchecked((short)(int)Math.Round(facing / 360.0 * 65536.0));
        for (var i = 0; i < 5; i++) end.Prompts[i] = i < fields.Prompts.Length && fields.Prompts[i].Trim().Length > 0 ? fields.Prompts[i].Trim() : null;
        if (end.Prompts[0] == null) throw new AreaBuilderException($"{level}: give the prompt's English text.");

        // heights from the level's own collision, looking from where its heroes start
        var start = BgdaAreaDoor.Objects(gob, level).FirstOrDefault(o => o.Name == "Player1");
        var near = (start?.Floats[2] ?? 0) + 20.0;
        var parts = BgdaAreaDoor.Parts(gob, level);
        double Height(double px, double py, string what)
        {
            var best = new[] { near, near + 100, near - 100, near + 300, near - 300 }.Select(h => parts.Floor(px, py, h)).FirstOrDefault(f => f > -1000, -1e9);
            if (best < -1000) throw new AreaBuilderException(FormattableString.Invariant($"{level}: there is no floor at {px:0.#}, {py:0.#} for {what}."));
            return best;
        }

        end.ArriveZ = (float)Height(end.ArriveX, end.ArriveY, "the heroes to arrive on");
        var stand = parts.Floor(end.TriggerX, end.TriggerY, end.ArriveZ + 20);
        end.TriggerZ = stand > -1000 ? (float)stand : end.ArriveZ;
        var reach = Math.Sqrt(((end.TriggerX - end.ArriveX) * (end.TriggerX - end.ArriveX)) + ((end.TriggerY - end.ArriveY) * (end.TriggerY - end.ArriveY)));
        var result = BgdaAreaDoor.Add(gob, level, other, end, out var report);
        var text = new StringBuilder();
        text.AppendLine($"  {level}: {report.Trigger}");
        text.AppendLine($"  {level}: {report.Arrival}");
        if (reach < 30) text.AppendLine($"  {level}: the heroes arrive {reach:0} units from the trigger, inside its reach (48): the prompt shows as soon as they arrive.");
        text.Append(Notes(report.Notes.Select(n => $"{level}: {n}")));
        return (result, text.ToString());
    }

    /// <summary>Joins two levels: a trigger, an arrival point and the prompt's text in each.</summary>
    public string Join(string levelA, AreaBuilderDoorFields a, string levelB, AreaBuilderDoorFields b)
    {
        var first = Read(levelA, "the first level");
        var second = Read(levelB, "the second level");
        if (first.Name == second.Name) throw new AreaBuilderException("A way needs two levels.");
        var text = new StringBuilder();
        text.AppendLine($"Way between {first.Name} and {second.Name}:");
        try
        {
            var (gobA, textA) = DoorEnd(first.Name, first.Gob, second.Name, a);
            var (gobB, textB) = DoorEnd(second.Name, second.Gob, first.Name, b);
            text.Append(textA).Append(textB);
            Write(first.Name, gobA, null, text);
            Write(second.Name, gobB, null, text);

            // a level in the game's folder was changed as a copy in the work folder: its textures go with it
            foreach (var (name, tex) in new[] { (first.Name, first.Tex), (second.Name, second.Tex) })
            {
                if (FileIn(WorkFolder, name.ToUpperInvariant() + ".TEX") == null) Write(name, null, tex, text);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    // ── the automap ──

    /// <summary>Draws the level's automap again from the floor the heroes can walk on now.</summary>
    public string RedrawMap(string level)
    {
        var area = Open(level, "the level being built");
        var text = new StringBuilder();
        try
        {
            var r = BgdaAreaMap.Redraw(area);
            text.AppendLine($"The map of {area.Name}: {r.Width} x {r.Height} pixels, {r.FloorCells:N0} cells of floor the heroes can walk to.");
            Save(area, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    // ── the pictures ──

    /// <summary>Leaves out the parts of the level's pictures that no piece shows, so that the game has less to unpack.</summary>
    public string LeaveOutUnseen(string level)
    {
        var area = Open(level, "the level being built");
        var text = new StringBuilder();
        try
        {
            var r = area.LeaveOutUnseen();
            // the first line is what the window says when it is done
            text.AppendLine(r.LeftOut == 0
                ? $"The pictures of {area.Name} have nothing to leave out. Every block shows on some piece; nothing was written."
                : FormattableString.Invariant($"Left out {r.LeftOut:N0} blocks ({100.0 * r.LeftOut / r.Blocks:0} %) of {r.Trimmed:N0} of {area.Name}'s pictures, which no piece shows."));
            text.AppendLine(FormattableString.Invariant($"  The level has {r.Pictures:N0} pictures, of {r.Blocks:N0} blocks of 16 x 16 pixels."));
            if (r.Kept > 0) text.AppendLine(FormattableString.Invariant($"  {r.Kept:N0} are kept whole, as they repeat across a piece."));
            if (r.LeftOut > 0) Save(area, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    /// <summary>Lays the level's pictures closer together, so that the game needs less memory for them.</summary>
    public string LayCloser(string level)
    {
        var area = Open(level, "the level being built");
        var text = new StringBuilder();
        try
        {
            var r = area.LayCloser();
            if (r.PicturesMoved == 0)
            {
                text.AppendLine($"The pictures of {area.Name} need {r.PiecesBefore:N0} pieces of 128 KB, and can't be laid any closer; nothing was written.");
                return text.ToString();
            }

            text.AppendLine($"The pictures of {area.Name} needed {r.PiecesBefore:N0} pieces of 128 KB and need {r.PiecesAfter:N0} now: {(r.PiecesBefore - r.PiecesAfter) * 128:N0} KB of memory more for the level.");
            text.AppendLine($"  {r.PicturesMoved:N0} pictures, which {r.ShownBy:N0} pieces show, are kept with those of the next cell inwards. What can be seen is the same.");
            text.AppendLine("  Worked out for play, from everywhere the heroes can walk. If a conversation or a cutscene here looks out over the level's edge, look at it in the game.");
            Save(area, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }

    // ── the floor ──

    public string RepaintFloor(string level, string floorFrom, bool paintOut, bool paintIn, bool newFloor, string period)
    {
        var area = Open(level, "the level being built");
        var source = Open(floorFrom, "the level the floor came from");
        if (source.Name == area.Name) throw new AreaBuilderException("Name the level this one's floor came from: the level it is a copy of, or the one its floor piece was taken from.");
        var options = new BgdaFloorPaint.Options { PaintOut = paintOut, PaintIn = paintIn, NewFloor = newFloor };
        if (period.Trim().Length > 0) options.Period = Number(period, "The floor pattern's repeat");
        var text = new StringBuilder();
        try
        {
            var r = BgdaFloorPaint.Run(area, source, options);
            text.AppendLine(FormattableString.Invariant($"Floor of {area.Name} (height {r.FloorZ:0.##}), from {source.Name}: {r.FloorPieces} floor pieces, {r.Texels:N0} texels."));
            text.AppendLine(FormattableString.Invariant(
                $"  out: {r.PiecesGone} pieces of {source.Name} are gone; {r.Cleaned:N0} texels of their shadows repainted ({r.Copied:N0} from clean floor, {r.Brightened:N0} brightened)"));
            if (r.PeriodX > 0 || r.PeriodY > 0)
            {
                text.AppendLine(FormattableString.Invariant($"  the floor's pattern repeats every {r.PeriodX:0.#} units across (match {r.MatchX:0.00}) and {r.PeriodY:0.#} down (match {r.MatchY:0.00})"));
            }

            text.AppendLine(FormattableString.Invariant($"  in: {r.PiecesNew} pieces are new; {r.Shaded:N0} texels shaded along the light ({r.Light.X:0.00}, {r.Light.Y:0.00} a unit of height)"));
            if (r.TilesAdded > 0) text.AppendLine($"  new floor: {r.TilesAdded} tiles laid where {source.Name} had no floor under a piece that is gone");
            text.AppendLine($"  {r.TexturesPainted} floor pictures changed" + (r.TexturesMadeOwn > 0 ? $", {r.TexturesMadeOwn} of them for pieces that shared a texture and now have their own" : ""));
            text.Append(Notes(r.Notes));
            if (r.TexturesPainted == 0 && r.TilesAdded == 0)
            {
                text.AppendLine("  The floor is already as this arrangement needs it; nothing was written.");
                return text.ToString();
            }

            Save(area, text);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new AreaBuilderException(ex.Message);
        }

        return text.ToString();
    }
}
