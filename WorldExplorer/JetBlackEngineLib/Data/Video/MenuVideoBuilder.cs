using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace JetBlackEngineLib.Data.Video;

/// <summary>New pictures for one menu video, and how to fit them to its length.</summary>
public sealed record MenuClipSource(FrameStore Frames, FrameFitMode Fit, string Label);

/// <summary>What <see cref="MenuVideoBuilder.BuildAsync"/> made: new archive entries and stream files, and a report.</summary>
public sealed class MenuVideoBuild
{
    /// <summary>Archive entry name → new bytes (clips and chunk tables).</summary>
    public Dictionary<string, byte[]> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Stream file name (as found) → new bytes.</summary>
    public Dictionary<string, byte[]> StreamFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One line per piece encoded.</summary>
    public List<string> Report { get; } = new();
}

/// <summary>
/// Encodes new pictures as menu videos the game plays: each clip in the archive and each chunk of a stream file
/// a complete MPEG-2 sequence with the disc's settings, no larger than the room it has, the stream files keeping
/// their size and their chunks' places, and only the sizes in the chunk tables changed.
/// </summary>
public static class MenuVideoBuilder
{
    /// <summary>The positions in the source for every picture of <paramref name="clip"/>, in playing order.</summary>
    public static double[] Positions(MenuClip clip, MenuClipSource source) =>
        FrameFit.Map(source.Frames.Count, clip.TotalFrames, source.Fit, clip.IsLoop);

    public static async Task<MenuVideoBuild> BuildAsync(MenuVideoSet set, IReadOnlyDictionary<string, MenuClipSource> sources,
        Ffmpeg ffmpeg, IProgress<VideoProgress>? progress = null, CancellationToken cancel = default)
    {
        var build = new MenuVideoBuild();
        var jobs = sources.Select(s => (Clip: set.Clip(s.Key), Source: s.Value)).ToList();
        var pieces = jobs.Sum(j => j.Clip.PieceFrames.Count);
        var done = 0;
        foreach (var (clip, source) in jobs)
        {
            var settings = clip.IsLoop ? set.Definition.LoopSettings : set.Definition.ShortSettings;
            if (source.Frames.Width != settings.Width || source.Frames.Height != settings.Height)
                throw new ArgumentException($"The pictures for '{clip.Definition.Title}' are {source.Frames.Width} x {source.Frames.Height}, not {settings.Width} x {settings.Height}.");

            var positions = Positions(clip, source);
            var counts = clip.PieceFrames;
            var limits = clip.PieceLimits;
            var encoded = new List<byte[]>();
            var at = 0;
            for (var p = 0; p < counts.Count; p++)
            {
                var label = p == 0
                    ? $"{clip.Definition.Title}: {clip.Definition.ArchiveEntry}"
                    : $"{clip.Definition.Title}: {Path.GetFileName(clip.StreamPath)} part {p} of {counts.Count - 1}";
                progress?.Report(new VideoProgress(label, (double)done / pieces));
                var slice = positions.Skip(at).Take(counts[p]).ToArray();
                var (stream, quality) = await ffmpeg.EncodeAsync(source.Frames, slice, clip.IsLoop, settings, limits[p], cancel);
                var pictures = Mpeg2Stream.CountPictures(stream);
                if (pictures != counts[p])
                    throw new InvalidOperationException($"{label}: ffmpeg made {pictures} pictures instead of {counts[p]}.");
                encoded.Add(stream);
                build.Report.Add($"{label}: {counts[p]} pictures, {stream.Length:N0} of {limits[p]:N0} bytes, {quality}");
                at += counts[p];
                done++;
            }

            build.Entries[clip.Definition.ArchiveEntry] = encoded[0];
            if (clip.IsLoop)
            {
                var chunks = encoded.Skip(1).ToList();
                build.Entries[clip.Definition.TableEntry!] = clip.Table!.WithSizes(chunks.Select(c => c.Length).ToList());
                build.StreamFiles[Path.GetFileName(clip.StreamPath!)] = clip.Table.BuildStreamFile(chunks);
            }
        }

        progress?.Report(new VideoProgress("Done", 1));
        return build;
    }

    /// <summary>
    /// Writes the archive and the stream files that changed into <paramref name="folder"/> (each written whole to
    /// a temporary name first, then put in place). Returns the paths written.
    /// </summary>
    public static IReadOnlyList<string> Write(MenuVideoSet set, MenuVideoBuild build, string folder)
    {
        Directory.CreateDirectory(folder);
        var files = set.BuildFiles(build.Entries, build.StreamFiles);
        var written = new List<string>();
        foreach (var (name, data) in files)
        {
            var path = MenuVideoSet.FindFile(folder, name) ?? Path.Combine(folder, name);
            var temp = path + ".writing";
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, true);
            written.Add(path);
        }

        return written;
    }
}
