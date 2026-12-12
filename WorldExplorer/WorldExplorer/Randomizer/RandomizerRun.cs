// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/RandomizerRun.cs
//
// Randomizes a run of levels from one seed (a port of the prototypes' rando_act.py): each level
// gets its own seed made from the run's seed and the level's name, so a level comes out the
// same whichever other levels are in the run. Each result is checked against the stock level
// (SeedChecker) before it's written; a level where nothing moves (a boss room) is left out.
// Town, the Tavern and the Mine Camp are hubs that change with the story: left alone.
// The levels are read from a disc image or a folder of the game's files (only read); the
// randomized GOBs and a spoiler log go to an output folder, and can also be written into a
// copy of the disc image.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace WorldExplorer.Randomizer;

public enum LevelOutcome
{
    Written,
    NothingToMove,
    Failed,
    Missing,
    Error
}

public sealed class LevelReport
{
    public string Level { get; init; } = "";
    public LevelOutcome Outcome { get; init; }
    public int Changed { get; init; }
    public string Detail { get; init; } = "";
    public string Md5 { get; init; } = "";
    public TimeSpan Time { get; init; }
    public List<string> Spoiler { get; init; } = new();

    /// <summary>Where the randomized GOB was written (Written only).</summary>
    public string OutputPath { get; set; } = "";
}

/// <summary>Where the stock levels are read from: a disc image (.iso) or a folder of the game's files.</summary>
public sealed class LevelSource
{
    private readonly DiscImage? _disc;
    private readonly string _folder = "";

    public string Path { get; }
    public bool IsDisc => _disc != null;

    public LevelSource(string path)
    {
        Path = path;
        if (File.Exists(path)) _disc = new DiscImage(path);
        else if (Directory.Exists(path)) _folder = path;
        else throw new FileNotFoundException("Not found: " + path);
    }

    /// <summary>The level's GOB (its file name, bytes, and the file it came from in a folder), or null when the source doesn't have it.</summary>
    public (string FileName, byte[] Data, string? File)? Read(string level)
    {
        if (_disc != null)
        {
            var e = _disc.FindGob(level);
            return e == null ? null : (e.Path.Split('/')[^1], _disc.Read(e), null);
        }

        var file = FindGob(_folder, level);
        return file == null ? null : (System.IO.Path.GetFileName(file), System.IO.File.ReadAllBytes(file), file);
    }

    /// <summary>The level's GOB in a folder of game files (the folder itself, or its BG\DATA or DATA).</summary>
    public static string? FindGob(string folder, string level)
    {
        foreach (var sub in new[] { "", System.IO.Path.Combine("BG", "DATA"), "DATA" })
        {
            var dir = System.IO.Path.Combine(folder, sub);
            if (!Directory.Exists(dir)) continue;
            var file = Directory.EnumerateFiles(dir).FirstOrDefault(f =>
                string.Equals(System.IO.Path.GetFileName(f), level + ".GOB", StringComparison.OrdinalIgnoreCase));
            if (file != null) return file;
        }

        return null;
    }
}

public static class RandomizerRun
{
    /// <summary>Each act's levels in the game's own order (the executable's act lists), less the hubs.</summary>
    public static readonly (string Act, string Title, string[] Levels)[] Acts =
    {
        ("Act 1", "Baldur's Gate", new[] { "CELLAR1", "SEWER1", "SEWER2", "CRYPT1", "CRYPT2", "THIEVES1", "THIEVES2", "THIEVES3", "BTHRONE" }),
        ("Act 2", "the mountains", new[]
        {
            "WINDWALK", "BURNEYE1", "BURNEYE2", "BURNEYE3", "BURNEYE4", "SIGTOWER", "SMLCAVE1", "SMLCAVE2", "SMLCAVE3", "SMLCAVE4",
            "MINE1", "MINE2", "MINE3", "SNOWPEAK", "BURNFRST", "ICECAVE1", "ICECAVE2", "ICECAVE3"
        }),
        ("Act 3", "the swamp", new[] { "CHAPEL", "SWAMP1", "SWAMP2", "CHELIMB1", "CHEKEEP1", "CHEKEEP2", "BOG1", "TEMPLE1", "GAUNTLET" }),
        ("Act 4", "the Onyx Tower", new[] { "TOWERB", "TOWER1", "TOWER2", "TOWER3", "TOWER4", "TOWERH", "TOWERT" })
    };

    /// <summary>Levels that change with the story; never randomized.</summary>
    public static readonly string[] Hubs = { "TOWN", "TAVERN", "MINECAMP" };

    /// <summary>Randomizes one level and checks it; the GOB is returned only when it passes.</summary>
    public static (LevelReport Report, byte[]? Gob) RunLevel(byte[] stock, string level, string seed)
    {
        var sw = Stopwatch.StartNew();
        var world = new LevelWorld(stock);
        var r = MapRandomizer.Randomize(stock, Rando.LevelSeed(seed, level), world);
        if (r.Changes.Count == 0)
            return (new LevelReport { Level = level, Outcome = LevelOutcome.NothingToMove, Detail = "nothing to move (left as it is)", Time = sw.Elapsed, Spoiler = r.Log }, null);
        var check = SeedChecker.Check(stock, r.Gob, world);
        var md5 = Convert.ToHexString(MD5.HashData(r.Gob)).ToLowerInvariant();
        if (!check.Passed)
            return (new LevelReport
            {
                Level = level, Outcome = LevelOutcome.Failed, Changed = r.Changes.Count, Md5 = md5, Time = sw.Elapsed,
                Detail = "left as it is: the check failed (" + string.Join("; ", check.Failures.Take(3)) + ")", Spoiler = r.Log
            }, null);
        return (new LevelReport
        {
            Level = level, Outcome = LevelOutcome.Written, Changed = r.Changes.Count, Md5 = md5, Time = sw.Elapsed,
            Detail = $"{r.Changes.Count} objects changed; played through: every step in its order", Spoiler = r.Log
        }, r.Gob);
    }

    /// <summary>
    /// Randomizes the levels into the output folder (GOBs and one spoiler log); the source is only read. progress gets
    /// each level's report as it finishes.
    /// </summary>
    public static List<LevelReport> Run(LevelSource source, string outputFolder, string seed, IEnumerable<string> levels,
        Action<string>? status = null, Action<LevelReport>? progress = null, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(outputFolder);
        var reports = new List<LevelReport>();
        foreach (var level in levels)
        {
            cancel.ThrowIfCancellationRequested();
            LevelReport rep;
            try
            {
                status?.Invoke($"{level}: reading it and playing it through…");
                var src = source.Read(level);
                if (src == null)
                {
                    rep = new LevelReport { Level = level, Outcome = LevelOutcome.Missing, Detail = $"{level}.GOB not found" };
                }
                else
                {
                    var (r, gob) = RunLevel(src.Value.Data, level, seed);
                    if (gob != null)
                    {
                        var dst = Path.Combine(outputFolder, src.Value.FileName);
                        if (src.Value.File != null && string.Equals(Path.GetFullPath(dst), Path.GetFullPath(src.Value.File), StringComparison.OrdinalIgnoreCase))
                            throw new IOException("the output folder is the game's own folder: pick another, so the stock files stay as they are");
                        File.WriteAllBytes(dst, gob);
                        r.OutputPath = dst;
                    }

                    rep = r;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                rep = new LevelReport { Level = level, Outcome = LevelOutcome.Error, Detail = "left as it is: " + ex.Message };
            }

            reports.Add(rep);
            progress?.Invoke(rep);
        }

        WriteSpoiler(SpoilerPath(outputFolder, seed), seed, source.Path, reports);
        return reports;
    }

    public static string SpoilerPath(string outputFolder, string seed) => Path.Combine(outputFolder, $"spoiler seed {SafeName(seed)}.txt");

    /// <summary>The seed as part of a file name (letters, digits, spaces, - and _ only).</summary>
    public static string SafeName(string seed)
    {
        var s = new string(seed.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '_').ToArray());
        return s.Length == 0 ? "seed" : s.Length > 40 ? s[..40] : s;
    }

    private static void WriteSpoiler(string path, string seed, string source, List<LevelReport> reports)
    {
        using var w = new StreamWriter(path);
        w.WriteLine($"Map randomizer: seed \"{seed}\", from {source}, made by WorldExplorer on {DateTime.Now:yyyy-MM-dd HH:mm}");
        w.WriteLine("SPOILERS below: where every quest item, chest, urn and monster group went.");
        w.WriteLine();
        foreach (var r in reports)
            w.WriteLine($"{r.Level,-9} {r.Detail}" + (r.Outcome == LevelOutcome.Written ? $" (md5 {r.Md5})" : ""));
        foreach (var r in reports.Where(r => r.Outcome == LevelOutcome.Written))
        {
            w.WriteLine();
            w.WriteLine(new string('=', 100));
            w.WriteLine($"{r.Level} (level seed {Rando.LevelSeed(seed, r.Level)})");
            w.WriteLine(new string('=', 100));
            foreach (var line in r.Spoiler) w.WriteLine(line);
        }
    }

    /// <summary>
    /// A copy of the disc image with the written levels in it: each randomized GOB overwrites the stock one where it lies
    /// (same size), so nothing else on the disc moves. The source image is only read.
    /// </summary>
    public static void MakeDisc(string sourceIso, string targetIso, IEnumerable<LevelReport> reports, Action<string>? status = null,
        CancellationToken cancel = default)
    {
        if (string.Equals(Path.GetFullPath(sourceIso), Path.GetFullPath(targetIso), StringComparison.OrdinalIgnoreCase))
            throw new IOException("The randomized disc image must not be the original: pick another name.");
        var written = reports.Where(r => r.Outcome == LevelOutcome.Written && File.Exists(r.OutputPath)).ToList();
        var src = new DiscImage(sourceIso);
        var files = new List<(DiscImage.Entry, string)>();
        foreach (var r in written)
        {
            var e = src.FindGob(r.Level) ?? throw new IOException($"{r.Level}.GOB is not on {sourceIso}");
            if (new FileInfo(r.OutputPath).Length != e.Size) throw new IOException($"{r.Level}.GOB: not the same size as the disc's (randomized from other files?)");
            files.Add((e, r.OutputPath));
        }

        var last = -1;
        DiscImage.Copy(sourceIso, targetIso, f =>
        {
            var pct = (int)(f * 100);
            if (pct / 10 == last / 10) return;
            last = pct;
            status?.Invoke($"Copying the disc image… {pct}%");
        }, cancel);
        status?.Invoke($"Writing {files.Count} levels into the copy…");
        new DiscImage(targetIso).Replace(files.Select(t => (t.Item1, File.ReadAllBytes(t.Item2))));
    }
}
