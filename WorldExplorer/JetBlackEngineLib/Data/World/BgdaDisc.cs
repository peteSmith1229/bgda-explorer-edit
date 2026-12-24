// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/World/BgdaDisc.cs
//
// Which of Dark Alliance's PlayStation 2 versions a level belongs to, and what is different about that version's disc.
//
// The level files are nearly the same on the EU disc (SLES_506.72) and the US one (SLUS_200.35): of the 53 GOBs, 32 are the same byte for
// byte, and the rest differ in translated text, four level scripts, one level's objects, one sound and the shop's pictures. What a level is saved for
// matters in three places:
//   - the level script's source, which the EU game drops when it is called ntsc_... and the US game when it is called pal_... (ScriptSource);
//   - memory: the US game's heap, start-up archives and texture cache are other sizes (BgdaGameMemory), and so are some of the disc's archives;
//   - the script function getScaledTime, which the US game doesn't have (ScriptFunctions.IsIn).
// The level itself doesn't say which game it is for, so its folder does: the executable is two folders above BG\DATA on both discs.
// ═══════════════════════════════════════════════════════════════════════════════
using System.IO;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Scripting;

namespace JetBlackEngineLib.Data.World;

/// <summary>The EU and US discs of Dark Alliance: telling whose a level is, and the archives on each.</summary>
public static class BgdaDisc
{
    /// <summary>How many folders above the data the executable is looked for: BG and the disc's own.</summary>
    private const int FoldersUp = 2;

    /// <summary>The executable's name on a version's disc.</summary>
    public static string ExecutableName(BgdaVersion version) => version == BgdaVersion.Us ? "SLUS_200.35" : "SLES_506.72";

    /// <summary>"EU (PAL)" or "US (NTSC)".</summary>
    public static string VersionName(BgdaVersion version) => version == BgdaVersion.Us ? "US (NTSC)" : "EU (PAL)";

    /// <summary>
    /// The version of the game whose data <paramref name="folder"/> holds: the one whose executable is in it, or in the nearest of the two
    /// folders above. Null when there is none, or both are in the same folder.
    /// </summary>
    public static BgdaVersion? VersionOfFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        try
        {
            var dir = new DirectoryInfo(folder);
            for (var up = 0; up <= FoldersUp && dir != null; up++, dir = dir.Parent)
            {
                if (!dir.Exists) continue;
                bool eu = Has(dir, BgdaVersion.Eu), us = Has(dir, BgdaVersion.Us);
                if (eu != us) return us ? BgdaVersion.Us : BgdaVersion.Eu;
                if (eu) return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A folder that can't be looked into doesn't say.
        }

        return null;
    }

    private static bool Has(DirectoryInfo folder, BgdaVersion version) => folder.EnumerateFiles(ExecutableName(version),
        new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = false }).Any();

    /// <summary>
    /// The version a level's own files are for, when they show it: the shop's pictures (pal_back.tex and ntsc_back.tex on the EU disc, plain
    /// back.tex on the US one), or the name of a script source kept in it. Null when they don't, as most levels' don't.
    /// </summary>
    public static BgdaVersion? VersionOfContents(IEnumerable<LmpFile> archives)
    {
        BgdaVersion? source = null;
        foreach (var archive in archives)
        {
            if (archive.Name.Equals("shop.lmp", StringComparison.OrdinalIgnoreCase))
            {
                if (archive.FindDirectoryName("pal_back.tex") != null) return BgdaVersion.Eu;
                if (archive.FindDirectoryName("back.tex") != null) return BgdaVersion.Us;
            }

            foreach (var entry in archive.EffectiveEntryNames())
                source ??= ScriptSource.VersionOf(entry);
        }

        return source;
    }

    /// <summary>
    /// The version of the game a level is for: what its folder says, else what its files say, else the EU version, which WorldExplorer was
    /// made for.
    /// </summary>
    public static BgdaVersion VersionOf(IEnumerable<LmpFile> archives, string? folder) =>
        VersionOfFolder(folder) ?? VersionOfContents(archives) ?? BgdaVersion.Eu;

    /// <summary>The version of the game a level's GOB is for.</summary>
    public static BgdaVersion VersionOf(GobFile gob, string? folder) => VersionOf(gob.Directory.Values, folder);

    /// <summary>
    /// The version of the engine file at <paramref name="path"/>, whatever it is called and whatever has been changed in it, from the name it
    /// gives its saves; null when it is neither.
    /// </summary>
    public static BgdaVersion? VersionOfExecutable(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            foreach (var (at, name, version) in new[]
                     {
                         (0x31D740 - UsVersion.VaToFile, "BESLES-50672", BgdaVersion.Eu),
                         (0x31C5B0 - UsVersion.VaToFile, "BASLUS-20035", BgdaVersion.Us)
                     })
            {
                var bytes = new byte[name.Length];
                if (file.Length < at + bytes.Length) continue;
                file.Position = at;
                file.ReadExactly(bytes);
                if (System.Text.Encoding.ASCII.GetString(bytes) == name) return version;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Not a file that can be read.
        }

        return null;
    }

    /// <summary>
    /// What is wrong with running a level script on this version of the game, or null: a script of the EU disc that calls the function the US
    /// game lacks (BURNFRST, MINECAMP, SIGTOWER and TOWERT have one).
    /// </summary>
    public static string? ScriptProblem(EditableScript script, BgdaVersion version) =>
        version == BgdaVersion.Us && script.Calls.Any(c => c.Name == ScriptFunctions.ScaledTime)
            ? $"The level script is the EU game's. {ScriptFunctions.NoScaledTime} Use the one from the US disc's copy of this level."
            : null;

    /// <summary>The same, for the level script in a level's archive.</summary>
    public static string? ScriptProblem(LmpFile level, BgdaVersion version)
    {
        if (version != BgdaVersion.Us) return null;
        var name = level.EffectiveEntryNames().FirstOrDefault(n => n.EndsWith(".scr", StringComparison.OrdinalIgnoreCase));
        return name != null && level.GetEntryBytes(name) is { Length: > 0 } bytes && EditableScript.TryLoad(bytes, out var script, out _)
            ? ScriptProblem(script, version)
            : null;
    }

    /// <summary>
    /// The separate archives on a version's disc (name -> file size). An object whose archive isn't in the level's GOB makes the game load it
    /// from there when the level starts.
    /// </summary>
    public static IReadOnlyDictionary<string, int> Archives(BgdaVersion version) =>
        version == BgdaVersion.Us ? UsArchives : BgdaObjectClasses.DiscArchives;

    /// <summary>The US disc's archives, from its files: the EU disc's, but for these.</summary>
    private static readonly IReadOnlyDictionary<string, int> UsArchives = MakeUsArchives();

    private static IReadOnlyDictionary<string, int> MakeUsArchives()
    {
        var archives = new Dictionary<string, int>(BgdaObjectClasses.DiscArchives, StringComparer.OrdinalIgnoreCase)
        {
            ["frontend.lmp"] = 643216, ["gtext.lmp"] = 267264, ["g_bronze.lmp"] = 593000, ["pmainmnu.lmp"] = 8545796,
            ["shop.lmp"] = 207136, ["drizzt.lmp"] = 971735
        };
        // The heroes in other languages and the PAL notice. The US game's Drizzt is drizzt.lmp.
        foreach (var hero in new[] { "human", "dwarf", "elf", "drizz" })
        foreach (var language in new[] { "fr", "ge", "it", "sp" })
            archives.Remove($"{hero}_{language}.lmp");
        archives.Remove("drizz.lmp");
        archives.Remove("plegal.lmp");
        return archives;
    }
}

/// <summary>What a version of the game has in its heap before a level loads, headers included (<see cref="BgdaLevelBudget.PerBlockBytes"/>).</summary>
/// <param name="HeapBytes">The heap, block headers included.</param>
/// <param name="StartupArchivesBytes">The ten archives loaded when the game starts.</param>
/// <param name="TextureCacheBytes">The texture cache.</param>
/// <param name="HeroArchivesBytes">The heroes' archives, the most <paramref name="Players"/> players load.</param>
/// <param name="Players">How many can play.</param>
/// <param name="FrameRate">Frames a second.</param>
public sealed record BgdaGameMemory(BgdaVersion Version, long HeapBytes, long StartupArchivesBytes, long TextureCacheBytes,
    long HeroArchivesBytes, int Players, int FrameRate)
{
    public long FixedBytes => StartupArchivesBytes + TextureCacheBytes + HeroArchivesBytes;

    /// <summary>The EU game with the three-player patch.</summary>
    public static readonly BgdaGameMemory Eu = new(BgdaVersion.Eu, BgdaLevelBudget.HeapBytes, BgdaLevelBudget.StartupArchivesBytes,
        BgdaLevelBudget.TextureCacheBytes, BgdaLevelBudget.HeroArchivesBytes, 3, 50);

    /// <summary>
    /// The US game, which has no three-player patch: read from it in PCSX2 (24 December 2026) with one hero in the Tavern. The heap is
    /// 0x0064D160-0x01FEE89C. Start-up: globsnd (its stub) 544, fx 300,336, mouth 88,908, gtext 58,496, inventry 740,128, icons 115,040,
    /// hud 255,840, equipmnt 1,076,992, mapicons 22,272 and loading 99,136. The two biggest heroes are elf.lmp, 828,112, and human.lmp, 553,944.
    /// </summary>
    public static readonly BgdaGameMemory Us = new(BgdaVersion.Us, 26_875_708, 2_757_692 + 10 * BgdaLevelBudget.PerBlockBytes,
        5_243_328 + BgdaLevelBudget.PerBlockBytes, 828_112 + 553_944 + 2 * BgdaLevelBudget.PerBlockBytes, 2, 60);

    public static BgdaGameMemory Of(BgdaVersion version) => version == BgdaVersion.Us ? Us : Eu;
}
