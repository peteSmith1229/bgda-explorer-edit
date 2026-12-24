using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.Video;

/// <summary>One of the menu videos, as the game knows it.</summary>
/// <param name="Name">The clip's name: its archive entry is <c>Name.m2v</c>, a loop's chunk table <c>Name.bin</c>.</param>
/// <param name="Title">What it is, for a list.</param>
/// <param name="Description">Where it is seen.</param>
/// <param name="StreamFile">For a loop, the stream file with the rest of it (<c>PWATER.SMG</c>); null for a one-off clip.</param>
/// <param name="ArchiveLimit">The most bytes its clip in the archive may have: the size of the clip on the disc.</param>
public sealed record MenuClipDefinition(string Name, string Title, string Description, string? StreamFile, int ArchiveLimit)
{
    public bool IsLoop => StreamFile != null;
    public string ArchiveEntry => Name + ".m2v";
    public string? TableEntry => IsLoop ? Name + ".bin" : null;
}

/// <summary>A set of menu videos: one archive (<c>PMAINMNU.LMP</c>) and the stream files beside it.</summary>
public sealed record MenuVideoSetDefinition(string ArchiveName, string Description, int Width, int Height,
    Mpeg2EncodeSettings LoopSettings, Mpeg2EncodeSettings ShortSettings, IReadOnlyList<MenuClipDefinition> Clips,
    bool Tested)
{
    /// <summary>The PAL game's set (SLES-506.72): 640 x 480. The game plays clips made this way (PCSX2, Dec 2026).</summary>
    public static readonly MenuVideoSetDefinition Pal = new("PMAINMNU.LMP", "PAL (SLES-506.72)", 640, 480,
        new Mpeg2EncodeSettings(640, 480, "30000/1001", "4:3", 8_000_000, 1_835_008, 15, 9),
        new Mpeg2EncodeSettings(640, 480, "30000/1001", "4:3", 8_000_000, 1_835_008, 15, 9),
        MakeClips('P', new()
        {
            ["water"] = 2028249, ["transup"] = 610690, ["transdown"] = 607492, ["empty"] = 2031200, ["trio"] = 2031282,
            ["transin"] = 314506, ["transout"] = 308940, ["transpick1"] = 305460, ["transpick2"] = 304985,
        }), true);

    /// <summary>
    /// The US game's set (SLUS-200.35): 640 x 448, MAINMENU.LMP with WATER.SMG …. It is also on the PAL disc, whose game never loads it;
    /// it is made the same way, untested.
    /// </summary>
    public static readonly MenuVideoSetDefinition Ntsc = new("MAINMENU.LMP", "US (SLUS-200.35; also on the PAL disc, whose game doesn't use it), untested",
        640, 448,
        new Mpeg2EncodeSettings(640, 448, "30000/1001", "4:3", 8_000_000, 1_835_008, 15, 9),
        new Mpeg2EncodeSettings(640, 448, "30", "640:448", 5_437_200, 1_703_936, 18, 9),
        MakeClips(null, new()
        {
            ["water"] = 2027887, ["transup"] = 566252, ["transdown"] = 566252, ["empty"] = 2031051, ["trio"] = 1778272,
            ["transin"] = 249082, ["transout"] = 249081, ["transpick1"] = 249082, ["transpick2"] = 249082,
        }), false);

    public static IReadOnlyList<MenuVideoSetDefinition> All { get; } = new[] { Pal, Ntsc };

    /// <summary>The set a version of the game plays.</summary>
    public static MenuVideoSetDefinition Of(BgdaVersion version) => version == BgdaVersion.Us ? Ntsc : Pal;

    /// <summary>The set whose archive is called <paramref name="fileName"/>, or null.</summary>
    public static MenuVideoSetDefinition? ForArchive(string fileName) =>
        All.FirstOrDefault(d => string.Equals(d.ArchiveName, Path.GetFileName(fileName), StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<MenuClipDefinition> MakeClips(char? streamPrefix, Dictionary<string, int> limits)
    {
        string Stream(string name) => (streamPrefix?.ToString() ?? "") + name.ToUpperInvariant() + ".SMG";
        // In the order the menus use them. Where each is seen was worked out from the pictures and from playing.
        return new[]
        {
            new MenuClipDefinition("water", "Main menu",
                "Behind the main menu. Loops.", Stream("water"), limits["water"]),
            new MenuClipDefinition("transup", "Main menu to the scene",
                "The camera moves from the main menu's view to the scene.", null, limits["transup"]),
            new MenuClipDefinition("empty", "The scene without the heroes",
                "Behind the credits, and on the way to and from character select. Loops.", Stream("empty"), limits["empty"]),
            new MenuClipDefinition("transin", "The heroes appear",
                "A blur clearing onto the heroes.", null, limits["transin"]),
            new MenuClipDefinition("trio", "Character select",
                "The three heroes in the scene. Loops.", Stream("trio"), limits["trio"]),
            new MenuClipDefinition("transpick1", "Hero picked",
                "A bright flash settling back onto the heroes.", null, limits["transpick1"]),
            new MenuClipDefinition("transpick2", "Hero picked, going on",
                "A bright flash fading to black.", null, limits["transpick2"]),
            new MenuClipDefinition("transout", "The heroes leave",
                "A blur clearing onto the scene without them.", null, limits["transout"]),
            new MenuClipDefinition("transdown", "The scene to the main menu",
                "The camera moves from the scene back to the main menu's view.", null, limits["transdown"]),
        };
    }
}

/// <summary>A menu video as it is in the files: its clip in the archive and, for a loop, its chunks in the stream file.</summary>
public sealed class MenuClip
{
    internal MenuClip(MenuClipDefinition definition, byte[] archiveClip, StreamChunkTable? table, string? streamPath,
        byte[]? streamFile)
    {
        Definition = definition;
        ArchiveClip = archiveClip;
        Table = table;
        StreamPath = streamPath;
        StreamFileBytes = streamFile;
        ArchiveFrames = Mpeg2Stream.CountPictures(archiveClip);
        Chunks = table != null && streamFile != null ? table.ReadChunks(streamFile) : Array.Empty<byte[]>();
        ChunkFrames = Chunks.Select(c => Mpeg2Stream.CountPictures(c)).ToArray();
    }

    public MenuClipDefinition Definition { get; }
    public string Name => Definition.Name;
    public bool IsLoop => Definition.IsLoop;

    /// <summary>The clip in the archive: the game plays it first.</summary>
    public byte[] ArchiveClip { get; }

    public int ArchiveFrames { get; }

    /// <summary>For a loop, where its chunks are in the stream file.</summary>
    public StreamChunkTable? Table { get; }

    /// <summary>For a loop, the stream file's path.</summary>
    public string? StreamPath { get; }

    public byte[]? StreamFileBytes { get; }

    /// <summary>For a loop, the chunks of the stream file, played after the archive's clip.</summary>
    public IReadOnlyList<byte[]> Chunks { get; }

    public IReadOnlyList<int> ChunkFrames { get; }

    /// <summary>Pictures in all: the archive's clip and the chunks.</summary>
    public int TotalFrames => ArchiveFrames + ChunkFrames.Sum();

    /// <summary>The pieces in the order the game plays them: the archive's clip, then the chunks.</summary>
    public IEnumerable<byte[]> PlayingOrder() => new[] { ArchiveClip }.Concat(Chunks);

    /// <summary>Pictures in each piece, in playing order.</summary>
    public IReadOnlyList<int> PieceFrames => new[] { ArchiveFrames }.Concat(ChunkFrames).ToArray();

    /// <summary>The most bytes each piece may have, in playing order: the archive clip's size on the disc, then each
    /// chunk's room in the stream file.</summary>
    public IReadOnlyList<int> PieceLimits =>
        new[] { Definition.ArchiveLimit }.Concat(Enumerable.Range(0, Chunks.Count).Select(i => Table!.SlotSize(i))).ToArray();

    /// <summary>"125 pictures: 60 in PMAINMNU.LMP and 65 streamed from PWATER.SMG".</summary>
    public string Layout(string archiveName) => IsLoop
        ? $"{TotalFrames} pictures: {ArchiveFrames} in {archiveName}, then {ChunkFrames.Sum()} streamed from {Path.GetFileName(StreamPath)} ({string.Join(" + ", ChunkFrames)})"
        : $"{TotalFrames} pictures, in {archiveName}";
}

/// <summary>
/// The menu videos of one set, read from a folder (the game's <c>BG\DATA</c>, or a copy): the archive's clips and
/// chunk tables, and the stream files beside it.
///
/// <para>Each menu loop is in two parts. The game first plays the loop's clip held in the archive (60 pictures,
/// kept in memory), then streams the rest from the <c>.SMG</c> file in chunks of 60 pictures, then plays the
/// archive's clip again. So a loop is the archive's clip followed by the chunks, and new pictures for it are cut
/// the same way: the first 60 into the archive, the rest into the stream file at the chunks' places.</para>
/// </summary>
public sealed class MenuVideoSet
{
    private readonly byte[] _archiveBytes;

    private MenuVideoSet(MenuVideoSetDefinition definition, string archivePath, byte[] archiveBytes, IReadOnlyList<MenuClip> clips)
    {
        Definition = definition;
        ArchivePath = archivePath;
        _archiveBytes = archiveBytes;
        Clips = clips;
    }

    public MenuVideoSetDefinition Definition { get; }
    public string ArchivePath { get; }
    public string Folder => Path.GetDirectoryName(Path.GetFullPath(ArchivePath)) ?? ".";
    public IReadOnlyList<MenuClip> Clips { get; }

    public MenuClip Clip(string name) => Clips.First(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads a set; throws with what is missing if the files aren't all there.</summary>
    public static MenuVideoSet Load(string archivePath)
    {
        var definition = MenuVideoSetDefinition.ForArchive(archivePath)
                         ?? throw new InvalidDataException($"{Path.GetFileName(archivePath)} is not a menu video archive (PMAINMNU.LMP).");
        var bytes = File.ReadAllBytes(archivePath);
        var archive = OpenArchive(definition, bytes);
        var folder = Path.GetDirectoryName(Path.GetFullPath(archivePath)) ?? ".";
        var clips = new List<MenuClip>();
        foreach (var d in definition.Clips)
        {
            var clip = archive.GetEntryBytes(d.ArchiveEntry)
                       ?? throw new InvalidDataException($"{definition.ArchiveName} has no {d.ArchiveEntry}.");
            if (!Mpeg2Stream.StartsWithSequenceHeader(clip))
                throw new InvalidDataException($"{d.ArchiveEntry} in {definition.ArchiveName} is not an MPEG-2 video.");
            if (!d.IsLoop)
            {
                clips.Add(new MenuClip(d, clip, null, null, null));
                continue;
            }

            var tableBytes = archive.GetEntryBytes(d.TableEntry!)
                             ?? throw new InvalidDataException($"{definition.ArchiveName} has no {d.TableEntry}.");
            var table = StreamChunkTable.Parse(tableBytes);
            var streamPath = FindFile(folder, d.StreamFile!)
                             ?? throw new FileNotFoundException($"{d.StreamFile} is not beside {definition.ArchiveName} (in {folder}). " +
                                                                "The menu loops are partly streamed from it.");
            var stream = File.ReadAllBytes(streamPath);
            if (stream.Length != table.FileSize)
                throw new InvalidDataException($"{Path.GetFileName(streamPath)} is {stream.Length:N0} bytes; {d.TableEntry} says {table.FileSize:N0}.");
            clips.Add(new MenuClip(d, clip, table, streamPath, stream));
        }

        return new MenuVideoSet(definition, archivePath, bytes, clips);
    }

    /// <summary>The file called <paramref name="name"/> in <paramref name="folder"/>, whatever the case of its letters.</summary>
    public static string? FindFile(string folder, string name)
    {
        var exact = Path.Combine(folder, name);
        if (File.Exists(exact)) return exact;
        if (!Directory.Exists(folder)) return null;
        return Directory.EnumerateFiles(folder)
            .FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The new files: the archive with <paramref name="entries"/> replaced (packed as WorldExplorer saves an
    /// archive), and each stream file that changed. Keys are file names as found.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> BuildFiles(IReadOnlyDictionary<string, byte[]> entries,
        IReadOnlyDictionary<string, byte[]> streamFiles)
    {
        var archive = OpenArchive(Definition, _archiveBytes);
        foreach (var (name, data) in entries) archive.ReplaceEntry(name, data);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Path.GetFileName(ArchivePath)] = LmpWriter.Pack(archive)
        };
        foreach (var (name, data) in streamFiles) files[name] = data;
        return files;
    }

    private static LmpFile OpenArchive(MenuVideoSetDefinition definition, byte[] bytes)
    {
        var archive = new LmpFile(EngineVersion.DarkAlliance, definition.ArchiveName, bytes, 0, bytes.Length);
        archive.EnsureDirectory();
        return archive;
    }
}
