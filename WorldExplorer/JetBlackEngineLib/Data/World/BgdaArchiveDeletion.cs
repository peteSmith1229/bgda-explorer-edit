// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/World/BgdaArchiveDeletion.cs
//
// Whether an archive (.lmp) can be deleted from a Dark Alliance level's GOB, and
// what the level does without it. Worked out from the PAL SLES_506.72's loader
// (FUN_0013A500), its find-or-load (FUN_0013A3D0 -> disc FUN_0013A1D8) and level
// start (FUN_001826A0), and checked in PCSX2 against the disc directory the game
// keeps in memory (0x004484A0): ENV.LMP, WATERENV.LMP and DOME.LMP aren't on the
// disc; the GOB is the only place they come from.
// ═══════════════════════════════════════════════════════════════════════════════

using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.World;

/// <summary>How safe it is to delete an archive from a level's GOB.</summary>
public enum BgdaDeletionVerdict
{
    /// <summary>Nothing breaks: nothing needs it, or the game loads its copy from the disc instead.</summary>
    Safe,
    /// <summary>Allowed, but something changes or can't be ruled out: read the notes.</summary>
    Caution,
    /// <summary>The level would crash or not load: WorldExplorer won't delete it.</summary>
    Blocked
}

/// <summary>
/// What deleting one archive from a Dark Alliance GOB does to the level.
/// <para>
/// The GOB itself doesn't mind: the game's loader (FUN_0013A500) reads the directory sector and then
/// every archive it lists one after another, its length rounded up to 2,048 bytes; it never seeks to
/// the directory's offsets and there is no count to keep. A GOB written without the archive (as
/// <see cref="GobWriter"/> writes it) is read the same way.
/// </para>
/// <para>
/// What matters is what the level asks for. The game finds an archive by name (FUN_0013A3D0): first
/// among those already loaded (the GOB's), then on the disc by its upper-case name (FUN_0013A1D8).
/// When the disc has none, nothing is loaded and the caller uses the empty result, and the game
/// crashes. So an archive the level needs may go only when the disc has its own copy (which the game
/// then loads instead); one nothing needs may always go, and frees its memory. Three archives are
/// special: the level's own (objects, world, scripts; required, never on the disc), waterenv.lmp
/// (opened at every level start without a check; not on the disc) and dome.lmp (the sky; drawn
/// only when loaded with the GOB, never looked for on the disc).
/// </para>
/// </summary>
public sealed class BgdaArchiveDeletion
{
    private BgdaArchiveDeletion(string archive) => Archive = archive;

    /// <summary>The archive checked, as the GOB spells it.</summary>
    public string Archive { get; }

    public BgdaDeletionVerdict Verdict { get; private set; }

    /// <summary>One or two sentences: what deleting it does, or why it can't be deleted.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>More to know, worst first (memory, other files that name it, the copy the game loads instead).</summary>
    public List<string> Notes { get; } = new();

    /// <summary>What in the level needs it (as the level budget says), empty when nothing does.</summary>
    public IReadOnlyList<string> UsedBy { get; private set; } = Array.Empty<string>();

    /// <summary>Where the game gets it once it's gone from the GOB; null when nothing in the level needs it.</summary>
    public BgdaArchiveSource? LoadsFrom { get; private set; }

    /// <summary>Files elsewhere in the GOB that name it ("tavern.lmp › tavern.cut") and aren't accounted for.</summary>
    public IReadOnlyList<string> NamedIn { get; private set; } = Array.Empty<string>();

    /// <summary>Memory free after the level loads, with and without the archive in the GOB (0 when not worked out).</summary>
    public long FreeBeforeBytes { get; private set; }

    public long FreeAfterBytes { get; private set; }

    /// <summary>The memory verdict of the level without it.</summary>
    public BgdaBudgetStatus MemoryAfter { get; private set; }

    public bool CanDelete => Verdict != BgdaDeletionVerdict.Blocked;

    /// <summary>The GOB's own name for the archive every original level keeps for its water.</summary>
    public const string WaterEnvArchive = "waterenv.lmp";

    public const string EnvArchive = "env.lmp";

    public const string DomeArchive = "dome.lmp";

    /// <summary>
    /// Checks deleting <paramref name="archive"/> from <paramref name="gob"/> as it would be saved
    /// (pending edits included). <paramref name="folder"/> is where to look for the copy the game
    /// would load instead (the folder the GOB was opened from; the original disc's list is used
    /// when it isn't there). <paramref name="version"/> is the version of the game the level is for (null: what
    /// <see cref="BgdaDisc"/> finds).
    /// </summary>
    public static BgdaArchiveDeletion Check(GobFile gob, string archive, string? folder = null, BgdaVersion? version = null)
    {
        var key = gob.Directory.Keys.FirstOrDefault(k => k.Equals(archive, StringComparison.OrdinalIgnoreCase)) ?? archive;
        var d = new BgdaArchiveDeletion(key);

        if (gob.CheckDeleteArchive(key) is { } problem)
            return d.Block(problem);

        var level = Path.GetFileNameWithoutExtension(gob.Name).ToLowerInvariant();
        BgdaLevelBudget before;
        try
        {
            before = BgdaLevelBudget.Analyze(gob, folder, version: version);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IndexOutOfRangeException)
        {
            return d.Block($"The level couldn't be read ({ex.Message}), so WorldExplorer can't tell what needs {key}.");
        }

        if (key.Equals(level + ".lmp", StringComparison.OrdinalIgnoreCase) ||
            key.Equals(before.LevelArchive, StringComparison.OrdinalIgnoreCase))
        {
            return d.Block($"{key} is the level itself: its objects, world, scripts and text. The game loads it " +
                           "when the level starts and the game disc has no copy, so the level couldn't load.");
        }

        if (key.Equals(WaterEnvArchive, StringComparison.OrdinalIgnoreCase))
        {
            return d.Block($"The game opens {WaterEnvArchive} every time a level starts and uses it without checking " +
                           "that it loaded. The game disc has no copy, so without this one the level would crash. " +
                           "Every original GOB has it.");
        }

        var after = BgdaLevelBudget.Analyze(gob, folder, without: key, version: before.Version);
        d.FreeBeforeBytes = before.FreeAfterLoadBytes;
        d.FreeAfterBytes = after.FreeAfterLoadBytes;
        d.MemoryAfter = after.MemoryStatus;

        var use = after.Archives.FirstOrDefault(a => a.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        var inGob = before.Archives.FirstOrDefault(a => a.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        d.UsedBy = use?.UsedBy.ToList() ?? new List<string>();
        d.LoadsFrom = use?.Source;
        d.NamedIn = NamesElsewhere(gob, key, before.LevelArchive, d.UsedBy);

        if (use is { Source: BgdaArchiveSource.Missing })
        {
            return d.Block($"{Users(d.UsedBy)} need{(d.UsedBy.Count == 1 ? "s" : "")} {key}, and the game disc has no copy" +
                           (string.IsNullOrEmpty(folder) ? "" : " (nor is there one next to the GOB)") +
                           ": without this one the game would have nothing to load and would crash." +
                           (use.FoundInGob != null ? $" {use.FoundInGob} has a copy, which the game doesn't look in." : ""));
        }

        // ---- the copy the game loads instead, when it's next to the GOB: has it what the level asks for? ----
        if (use is { Source: BgdaArchiveSource.DiscFileFound } && FindInFolder(folder, key) is { } discPath &&
            ReadNames(discPath) is { } discNames)
        {
            var wanted = PropFiles(gob, before.LevelArchive, key);
            var lacking = wanted.Where(w => !discNames.Contains(w.File)).ToList();
            if (lacking.Count > 0)
            {
                return d.Block($"The {key.ToUpperInvariant()} next to the GOB, which the game would load instead, has no " +
                               string.Join(", ", lacking.Select(l => l.File).Distinct()) + ", which " +
                               string.Join(", ", lacking.Select(l => l.Property).Distinct()) +
                               " in the level's objects ask for: the game would find nothing and crash. Put the " +
                               "files in that copy (and on the disc you build) first.");
            }

            var gobNames = gob.Directory[key].EffectiveEntryNames();
            var missing = gobNames.Where(n => !discNames.Contains(n)).ToList();
            if (missing.Count > 0)
            {
                d.Verdict = BgdaDeletionVerdict.Caution;
                d.Notes.Add($"The copy next to the GOB lacks {missing.Count} file{(missing.Count == 1 ? "" : "s")} this GOB's " +
                            $"copy has ({string.Join(", ", missing.Take(6))}{(missing.Count > 6 ? ", …" : "")}). No " +
                            "object names them, but a script or cutscene might.");
            }
        }

        // ---- allowed: what happens ----
        if (key.Equals(DomeArchive, StringComparison.OrdinalIgnoreCase))
        {
            d.Verdict = BgdaDeletionVerdict.Caution;
            d.Summary = $"{DomeArchive} is the level's sky dome. The game draws it only when the GOB has it (it never " +
                        "looks for one on the disc), so the level will have no sky.";
        }
        else if (key.Equals(EnvArchive, StringComparison.OrdinalIgnoreCase))
        {
            d.Verdict = BgdaDeletionVerdict.Caution;
            d.Summary = $"Every original GOB has {EnvArchive}. Nothing in the game's code asks for it by name, so " +
                        "deleting it should do no harm, but it frees almost nothing: keeping it is the safe choice.";
        }
        else if (use != null)
        {
            d.Summary = $"{Users(d.UsedBy)} use{(d.UsedBy.Count == 1 ? "s" : "")} {key}, so once it's gone from the GOB " +
                        $"the game loads {key.ToUpperInvariant()} from the game disc instead, when the level starts.";
            d.Notes.Add(use.Source == BgdaArchiveSource.DiscFileFound
                ? $"The copy next to the GOB is {Size(use.FileBytes)}" +
                  (inGob != null ? $"; this GOB's is {Size(inGob.FileBytes)}. " : ". ") +
                  "Put the same file on the disc you build, or the game loads whatever copy the disc has."
                : $"The original game disc's copy is {Size(use.FileBytes)}. If you've changed the one on your disc, put " +
                  "it next to the GOB to have its size counted.");
        }
        else
        {
            d.Summary = $"Nothing in the level uses {key} (no object, lump= property or world element needs it), so " +
                        "deleting it only frees its memory.";
        }

        if (d.NamedIn.Count > 0)
        {
            d.Verdict = BgdaDeletionVerdict.Caution;
            var onDisc = use != null || DiscHas(key, folder, before.Version);
            d.Notes.Insert(0, $"{string.Join(", ", d.NamedIn)} also name{(d.NamedIn.Count == 1 ? "s" : "")} {key}, and " +
                              "WorldExplorer can't tell what for. If one of them loads it (a cutscene or a script), " +
                              (onDisc ? "the game loads the disc's copy then."
                                  : "the game will crash then, because the game disc has no copy."));
        }

        // memory: short or tighter than any original level once the disc's copy takes this one's place
        var worse = d.FreeAfterBytes < d.FreeBeforeBytes - 16 * 1024;
        if (worse && (d.FreeAfterBytes < 0 || d.MemoryAfter == BgdaBudgetStatus.Over))
        {
            if (d.Verdict == BgdaDeletionVerdict.Safe) d.Verdict = BgdaDeletionVerdict.Caution;
            d.Notes.Insert(0, MemoryNote(d));
        }
        else
        {
            d.Notes.Add(MemoryNote(d));
        }

        return d;
    }

    private BgdaArchiveDeletion Block(string why)
    {
        Verdict = BgdaDeletionVerdict.Blocked;
        Summary = why;
        return this;
    }

    private static string MemoryNote(BgdaArchiveDeletion d)
    {
        var change = d.FreeAfterBytes - d.FreeBeforeBytes;
        var free = d.FreeAfterBytes < 0
            ? $"by the level budget's estimate it would be {Size(-d.FreeAfterBytes)} short, so the level probably couldn't load"
            : $"{Size(d.FreeAfterBytes)} free after the level loads";
        var verdict = d.FreeAfterBytes < 0 ? "" : d.MemoryAfter switch
        {
            BgdaBudgetStatus.Over => ", less than any original level: it may run out while playing",
            BgdaBudgetStatus.Tight => ", which is tight",
            _ => ""
        };
        return Math.Abs(change) < 16 * 1024
            ? $"Memory: about the same ({free}{verdict})."
            : change > 0
                ? $"Memory: frees about {Size(change)} ({free}{verdict})."
                : $"Memory: the copy the game loads instead is bigger, so the level uses about {Size(-change)} more " +
                  $"({free}{verdict}).";
    }

    /// <summary>"UserParamProp (lump=tman2.lmp)" and "2 others" style list of users.</summary>
    private static string Users(IReadOnlyList<string> users) =>
        users.Count == 0 ? "Nothing" : users.Count <= 3 ? string.Join(", ", users) : $"{string.Join(", ", users.Take(3))} and {users.Count - 3} more";

    private static string Size(long bytes) =>
        bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024.0):0.##} MB"
        : bytes >= 1024 ? $"{bytes / 1024.0:0.#} KB"
        : $"{bytes:N0} bytes";

    /// <summary>The path of <paramref name="archive"/> in <paramref name="folder"/> (name matched without regard to case), or null.</summary>
    private static string? FindInFolder(string? folder, string archive)
    {
        if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return null;
        try
        {
            return System.IO.Directory.EnumerateFiles(folder, archive, new EnumerationOptions
            {
                MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = false
            }).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The file names in the archive at <paramref name="path"/> (exact case, as the game compares them), or null.</summary>
    private static HashSet<string>? ReadNames(string path)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            var lmp = new LmpFile(EngineVersion.DarkAlliance, Path.GetFileName(path), data, 0, data.Length);
            lmp.ReadDirectory();
            return new HashSet<string>(lmp.Directory.Keys, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// The files the level's objects name from <paramref name="archive"/> by property: model=, texture= and anim= of each
    /// object whose lump= is it (UserParamProp), with "model=x.vif" style labels.
    /// </summary>
    private static List<(string File, string Property)> PropFiles(GobFile gob, string? levelArchive, string archive)
    {
        var result = new List<(string, string)>();
        if (levelArchive == null || !gob.Directory.TryGetValue(levelArchive, out var level)) return result;
        var ob = BgdaLevelBudget.ReadEntry(level, "objects.ob");
        if (ob == null) return result;
        List<ObjectData> objects;
        try
        {
            objects = ObDecoder.Decode(ob, 0, ob.Length);
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return result;
        }

        foreach (var o in objects)
        {
            if (!o.Properties.Any(p => p.Equals("lump=" + archive, StringComparison.OrdinalIgnoreCase))) continue;
            foreach (var p in o.Properties)
            {
                var eq = p.IndexOf('=');
                if (eq <= 0) continue;
                var key = p[..eq];
                if (key is "model" or "texture" or "anim") result.Add((p[(eq + 1)..], p));
            }
        }

        return result;
    }

    /// <summary>True when the game disc (the original's list, or a file next to the GOB) has <paramref name="archive"/>.</summary>
    private static bool DiscHas(string archive, string? folder, BgdaVersion version)
    {
        if (BgdaDisc.Archives(version).ContainsKey(archive)) return true;
        if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return false;
        try
        {
            return System.IO.Directory.EnumerateFiles(folder, archive, new EnumerationOptions
            {
                MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = false
            }).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Files in the GOB's other archives whose bytes name <paramref name="archive"/> (case ignored, not as the
    /// tail of a longer name: "gtman1.lmp" doesn't name "tman1.lmp"), leaving out the level's objects.ob when
    /// its objects already account for it.
    /// </summary>
    internal static IReadOnlyList<string> NamesElsewhere(GobFile gob, string archive, string? levelArchive,
        IReadOnlyList<string> usedBy)
    {
        var pattern = Encoding.ASCII.GetBytes(archive.ToLowerInvariant());
        var objectsAccounted = usedBy.Any(u => !u.StartsWith("world", StringComparison.Ordinal));
        var found = new List<string>();
        foreach (var (name, lmp) in gob.Directory)
        {
            if (name.Equals(archive, StringComparison.OrdinalIgnoreCase)) continue;
            lmp.EnsureDirectory();
            var isLevel = name.Equals(levelArchive, StringComparison.OrdinalIgnoreCase);
            foreach (var e in BgdaLevelBudget.EffectiveEntries(lmp))
            {
                if (isLevel && objectsAccounted && e.Name.Equals("objects.ob", StringComparison.OrdinalIgnoreCase)) continue;
                ReadOnlySpan<byte> data;
                if (e.Offset >= 0)
                {
                    if ((long)e.Offset + e.Length > lmp.FileData.Length) continue;
                    data = lmp.FileData.AsSpan(e.Offset, e.Length);
                }
                else
                {
                    data = BgdaLevelBudget.ReadEntry(lmp, e.Name);
                }

                if (Mentions(data, pattern)) found.Add($"{name} › {e.Name}");
            }
        }

        return found;
    }

    /// <summary>True when <paramref name="data"/> holds <paramref name="lower"/> (lower-case ASCII), case ignored, not preceded by a name character.</summary>
    internal static bool Mentions(ReadOnlySpan<byte> data, byte[] lower)
    {
        if (lower.Length == 0) return false;
        var first = lower[0];
        var firstUpper = Upper(first);
        var i = 0;
        while (i + lower.Length <= data.Length)
        {
            var rest = data[i..];
            var k = first == firstUpper ? rest.IndexOf(first) : rest.IndexOfAny(first, firstUpper);
            if (k < 0) return false;
            i += k;
            if (i + lower.Length > data.Length) return false;
            if ((i == 0 || !IsNameChar(data[i - 1])) && MatchesAt(data, i, lower)) return true;
            i++;
        }

        return false;
    }

    private static bool MatchesAt(ReadOnlySpan<byte> data, int at, byte[] lower)
    {
        for (var j = 0; j < lower.Length; j++)
        {
            var c = data[at + j];
            if (c != lower[j] && c != Upper(lower[j])) return false;
        }

        return true;
    }

    private static byte Upper(byte c) => c is >= (byte)'a' and <= (byte)'z' ? (byte)(c - 32) : c;

    private static bool IsNameChar(byte c) =>
        c is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9' or (byte)'_';
}
