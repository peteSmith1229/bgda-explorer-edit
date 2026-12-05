using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace JetBlackEngineLib.Data.Video;

/// <summary>
/// How a menu clip is encoded so the game plays it: the values of the clips on the disc. ffmpeg's MPEG-2 encoder
/// writes all of them except one: the PAL clips are flagged interlaced with frame-only coding, which ffmpeg can't
/// write, so the new clips are progressive with the ordinary coefficient scan (the game plays them: tested in
/// PCSX2, Dec 2026).
/// </summary>
/// <param name="FrameRate">As ffmpeg takes it ("30000/1001").</param>
/// <param name="Aspect">As ffmpeg takes it ("4:3").</param>
/// <param name="BitRate">Peak bits a second.</param>
/// <param name="VbvBits">The decoder buffer, in bits.</param>
/// <param name="Gop">Pictures from one I picture to the next.</param>
/// <param name="DcPrecision">Bits of the DC coefficient of intra blocks.</param>
public sealed record Mpeg2EncodeSettings(int Width, int Height, string FrameRate, string Aspect, int BitRate, int VbvBits,
    int Gop, int DcPrecision);

/// <summary>A step of a long ffmpeg job, for a progress bar.</summary>
public readonly record struct VideoProgress(string Step, double Fraction);

/// <summary>
/// Runs ffmpeg (which the user installs; WorldExplorer doesn't ship it): reads any video or numbered pictures into
/// a <see cref="FrameStore"/>, encodes pictures as a menu clip, and writes pictures out as PNGs or a video.
/// </summary>
public sealed class Ffmpeg
{
    private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".tga", ".webp", ".exr" };

    public Ffmpeg(string path) => ExecutablePath = path;

    public string ExecutablePath { get; }

    /// <summary>
    /// Where ffmpeg is: <paramref name="configured"/> if it exists, else the first found on the PATH, next to
    /// WorldExplorer, or where the usual Windows installers put it (Scoop, WinGet, Chocolatey, C:\ffmpeg).
    /// </summary>
    public static string? Locate(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        var names = OperatingSystem.IsWindows() ? new[] { "ffmpeg.exe" } : new[] { "ffmpeg" };
        var folders = new List<string>();
        folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        folders.Add(AppContext.BaseDirectory);
        folders.Add(Path.Combine(AppContext.BaseDirectory, "ffmpeg", "bin"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (home.Length > 0) folders.Add(Path.Combine(home, "scoop", "shims"));
        if (local.Length > 0) folders.Add(Path.Combine(local, "Microsoft", "WinGet", "Links"));
        folders.Add(@"C:\ProgramData\chocolatey\bin");
        folders.Add(@"C:\ffmpeg\bin");
        folders.Add(@"C:\Program Files\ffmpeg\bin");
        foreach (var folder in folders)
        {
            foreach (var name in names)
            {
                try
                {
                    var candidate = Path.Combine(folder.Trim('"'), name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException)
                {
                    // A malformed PATH entry.
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Checks that this ffmpeg runs and has the MPEG-2 encoder. Returns its version line, or throws with what is
    /// wrong.
    /// </summary>
    public async Task<string> ProbeAsync(CancellationToken cancel = default)
    {
        var (exit, output, error) = await RunCapturingAsync(new[] { "-hide_banner", "-encoders" }, cancel);
        if (exit != 0) throw new InvalidOperationException("ffmpeg didn't run: " + Last(error));
        if (!Regex.IsMatch(output, @"\bmpeg2video\b"))
            throw new InvalidOperationException("This ffmpeg has no MPEG-2 video encoder (mpeg2video).");
        var (_, version, _) = await RunCapturingAsync(new[] { "-hide_banner", "-version" }, cancel);
        return version.Split('\n').FirstOrDefault()?.Trim() ?? "ffmpeg";
    }

    /// <summary>
    /// The arguments that read <paramref name="path"/>: a video, a single picture (one frame), or, for a picture
    /// whose name ends in a number with others numbered like it beside it, the whole numbered run.
    /// </summary>
    public static IReadOnlyList<string> InputArguments(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (!ImageExtensions.Contains(ext)) return new[] { "-i", path };

        var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        var name = Path.GetFileNameWithoutExtension(path);
        var m = Regex.Match(name, @"^(.*?)(\d+)$");
        if (!m.Success) return new[] { "-i", path };

        var prefix = m.Groups[1].Value;
        var digits = m.Groups[2].Value;
        var numbers = new List<(int Number, int Length)>();
        foreach (var file in Directory.EnumerateFiles(folder, prefix + "*" + Path.GetExtension(path)))
        {
            var other = Path.GetFileNameWithoutExtension(file);
            if (!other.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = other[prefix.Length..];
            if (rest.Length == 0 || !rest.All(char.IsAsciiDigit) || rest.Length > 9) continue;
            numbers.Add((int.Parse(rest, CultureInfo.InvariantCulture), rest.Length));
        }

        if (numbers.Count < 2) return new[] { "-i", path };

        // The run of numbers this picture is in.
        var set = numbers.Select(n => n.Number).ToHashSet();
        var start = int.Parse(digits, CultureInfo.InvariantCulture);
        while (start > 0 && set.Contains(start - 1)) start--;
        var padded = digits.Length > 1 && numbers.All(n => n.Length == digits.Length);
        var pattern = prefix.Replace("%", "%%") + (padded ? $"%0{digits.Length}d" : "%d") + Path.GetExtension(path);
        return new[] { "-framerate", "25", "-start_number", start.ToString(CultureInfo.InvariantCulture), "-i", Path.Combine(folder, pattern) };
    }

    /// <summary>
    /// Reads every picture of <paramref name="inputPath"/> (see <see cref="InputArguments"/>), scaled and cropped to
    /// fill <paramref name="width"/> x <paramref name="height"/>. Each picture of the source becomes one picture,
    /// whatever its frame rate. Transparency is dropped.
    /// </summary>
    public async Task<FrameStore> DecodeAsync(string inputPath, int width, int height, IProgress<int>? pictures = null,
        CancellationToken cancel = default)
    {
        var filter = $"scale={width}:{height}:force_original_aspect_ratio=increase:flags=lanczos," +
                     $"crop={width}:{height}," +
                     $"scale={width}:{height}:out_range=tv:out_color_matrix=bt601,format=yuv420p";
        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-nostdin" };
        args.AddRange(InputArguments(inputPath));
        args.AddRange(new[] { "-an", "-sn", "-vf", filter });
        return await DecodeWithAsync(args, width, height, pictures, cancel);
    }

    /// <summary>Reads the pictures of MPEG-2 streams (a clip and its chunks), one after another, as they are.</summary>
    public async Task<FrameStore> DecodeStreamsAsync(IEnumerable<byte[]> streams, int width, int height,
        IProgress<int>? pictures = null, CancellationToken cancel = default)
    {
        var store = new FrameStore(width, height);
        try
        {
            foreach (var stream in streams)
            {
                var temp = Path.Combine(Path.GetTempPath(), $"worldexplorer-clip-{Guid.NewGuid():N}.m2v");
                await File.WriteAllBytesAsync(temp, stream, cancel);
                try
                {
                    var args = new List<string> { "-hide_banner", "-loglevel", "error", "-nostdin", "-f", "mpegvideo", "-i", temp };
                    using var part = await DecodeWithAsync(args, width, height, null, cancel);
                    var frame = new byte[store.FrameSize];
                    for (var i = 0; i < part.Count; i++)
                    {
                        part.Read(i, frame);
                        store.Append(frame);
                        pictures?.Report(store.Count);
                    }
                }
                finally
                {
                    TryDelete(temp);
                }
            }

            return store;
        }
        catch
        {
            store.Dispose();
            throw;
        }
    }

    private async Task<FrameStore> DecodeWithAsync(List<string> inputArgs, int width, int height, IProgress<int>? pictures,
        CancellationToken cancel)
    {
        foreach (var passthrough in new[] { new[] { "-fps_mode", "passthrough" }, new[] { "-vsync", "passthrough" } })
        {
            var store = new FrameStore(width, height);
            var args = new List<string>(inputArgs);
            args.AddRange(passthrough);
            args.AddRange(new[] { "-f", "rawvideo", "-pix_fmt", "yuv420p", "-" });
            var (exit, error) = await RunAsync(args, null, async output =>
            {
                var frame = new byte[store.FrameSize];
                while (true)
                {
                    var read = await output.ReadAtLeastAsync(frame, frame.Length, false, cancel);
                    if (read < frame.Length) break;
                    store.Append(frame);
                    pictures?.Report(store.Count);
                }
            }, cancel);
            if (exit == 0 && store.Count > 0) return store;
            store.Dispose();
            if (error.Contains("fps_mode", StringComparison.OrdinalIgnoreCase)) continue; // an older ffmpeg
            throw new InvalidOperationException(exit == 0 ? "ffmpeg found no pictures in it." : "ffmpeg couldn't read it: " + Last(error));
        }

        throw new InvalidOperationException("ffmpeg couldn't read it.");
    }

    /// <summary>
    /// Encodes the pictures at <paramref name="positions"/> of <paramref name="frames"/> as one MPEG-2 sequence
    /// with <paramref name="settings"/>, closed with an end code, no larger than <paramref name="maxBytes"/>: the
    /// full bit rate first, then lower ones, then coarser fixed quantisers, until it fits.
    /// </summary>
    public async Task<(byte[] Stream, string Quality)> EncodeAsync(FrameStore frames, IReadOnlyList<double> positions, bool wrap,
        Mpeg2EncodeSettings settings, int maxBytes, CancellationToken cancel = default)
    {
        if (frames.Width != settings.Width || frames.Height != settings.Height)
            throw new ArgumentException($"The pictures are {frames.Width} x {frames.Height}; the clip is {settings.Width} x {settings.Height}.");
        var temp = Path.Combine(Path.GetTempPath(), $"worldexplorer-encode-{Guid.NewGuid():N}.m2v");
        try
        {
            var tries = new List<(string[] Rate, string Quality)>();
            foreach (var share in new[] { 1.0, 0.9625, 0.925, 0.875, 0.8125, 0.75, 0.6875, 0.625, 0.5625, 0.5 })
            {
                var bits = (int)(settings.BitRate * share);
                tries.Add((new[] { "-b:v", bits.ToString(CultureInfo.InvariantCulture) }, $"{bits / 1000:N0} kb/s"));
            }

            for (var q = 2; q <= 28; q++)
            {
                tries.Add((new[] { "-q:v", q.ToString(CultureInfo.InvariantCulture), "-b:v", settings.BitRate.ToString(CultureInfo.InvariantCulture) },
                    $"fixed quantiser {q}"));
            }

            foreach (var (rate, quality) in tries)
            {
                var stream = await EncodeOnceAsync(frames, positions, wrap, settings, rate, temp, cancel);
                if (stream.Length <= maxBytes) return (stream, quality);
            }

            throw new InvalidOperationException($"The clip doesn't fit in {maxBytes:N0} bytes even at the lowest quality.");
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private async Task<byte[]> EncodeOnceAsync(FrameStore frames, IReadOnlyList<double> positions, bool wrap,
        Mpeg2EncodeSettings s, string[] rate, string output, CancellationToken cancel)
    {
        var inv = CultureInfo.InvariantCulture;
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-y",
            "-f", "rawvideo", "-pix_fmt", "yuv420p", "-s", $"{s.Width}x{s.Height}", "-framerate", s.FrameRate, "-i", "-",
            "-c:v", "mpeg2video", "-aspect", s.Aspect, "-r", s.FrameRate
        };
        args.AddRange(rate);
        args.AddRange(new[]
        {
            "-maxrate", s.BitRate.ToString(inv), "-bufsize", s.VbvBits.ToString(inv),
            "-g", s.Gop.ToString(inv), "-bf", "2", "-sc_threshold", "1000000000",
            "-intra_vlc", "1", "-non_linear_quant", "1", "-dc", s.DcPrecision.ToString(inv),
            "-qmin", "1", "-qmax", "28", "-profile:v", "4", "-level:v", "8",
            "-f", "mpeg2video", output
        });

        var (exit, error) = await RunAsync(args, async input => await WritePicturesAsync(frames, positions, wrap, input, cancel),
            null, cancel);
        if (exit != 0) throw new InvalidOperationException("ffmpeg couldn't encode the clip: " + Last(error));
        return Mpeg2Stream.WithEndCode(await File.ReadAllBytesAsync(output, cancel));
    }

    /// <summary>What a picture is written out as.</summary>
    public enum ExportKind
    {
        /// <summary>Numbered PNGs (name_000.png, name_001.png …): best for editing.</summary>
        Pictures,

        /// <summary>An H.264 .mp4 to watch.</summary>
        Mp4,

        /// <summary>A ProRes 422 HQ .mov for video editors.</summary>
        ProRes,
    }

    /// <summary>Writes the pictures at <paramref name="positions"/> out. For PNGs, <paramref name="path"/> names the
    /// first one; its number (or _000) is counted up.</summary>
    public async Task ExportAsync(FrameStore frames, IReadOnlyList<double> positions, bool wrap, string path, ExportKind kind,
        string frameRate, CancellationToken cancel = default)
    {
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-y",
            "-f", "rawvideo", "-pix_fmt", "yuv420p", "-s", $"{frames.Width}x{frames.Height}", "-framerate", frameRate,
            "-color_range", "tv", "-colorspace", "bt470bg", "-i", "-"
        };
        switch (kind)
        {
            case ExportKind.Pictures:
                args.AddRange(new[] { "-start_number", "0", PicturePattern(path) });
                break;
            case ExportKind.Mp4:
                args.AddRange(new[] { "-c:v", "libx264", "-crf", "14", "-preset", "slow", "-pix_fmt", "yuv420p", "-movflags", "+faststart", path });
                break;
            case ExportKind.ProRes:
                args.AddRange(new[] { "-c:v", "prores_ks", "-profile:v", "3", "-pix_fmt", "yuv422p10le", path });
                break;
        }

        var (exit, error) = await RunAsync(args, async input => await WritePicturesAsync(frames, positions, wrap, input, cancel),
            null, cancel);
        if (exit != 0) throw new InvalidOperationException("ffmpeg couldn't write it: " + Last(error));
    }

    /// <summary>The ffmpeg pattern for numbered PNGs named like <paramref name="path"/> (water.png → water_%03d.png).</summary>
    public static string PicturePattern(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        var name = Path.GetFileNameWithoutExtension(path);
        var m = Regex.Match(name, @"^(.*?)(\d+)$");
        var stem = m.Success ? m.Groups[1].Value : name + "_";
        var width = m.Success ? Math.Max(3, m.Groups[2].Value.Length) : 3;
        return Path.Combine(folder, stem.Replace("%", "%%") + $"%0{width}d.png");
    }

    private static async Task WritePicturesAsync(FrameStore frames, IReadOnlyList<double> positions, bool wrap, Stream input,
        CancellationToken cancel)
    {
        var frame = new byte[frames.FrameSize];
        var scratch = new byte[frames.FrameSize];
        foreach (var p in positions)
        {
            cancel.ThrowIfCancellationRequested();
            frames.ReadAt(p, wrap, frame, scratch);
            await input.WriteAsync(frame, cancel);
        }
    }

    private async Task<(int Exit, string Output, string Error)> RunCapturingAsync(IEnumerable<string> args, CancellationToken cancel)
    {
        var text = "";
        var (exit, error) = await RunAsync(args, null, async output =>
        {
            using var reader = new StreamReader(output);
            text = await reader.ReadToEndAsync(cancel);
        }, cancel);
        return (exit, text, error);
    }

    /// <summary>Runs ffmpeg, feeding its input and reading its output at the same time; returns its exit code and errors.</summary>
    private async Task<(int Exit, string Error)> RunAsync(IEnumerable<string> args, Func<Stream, Task>? writeInput,
        Func<Stream, Task>? readOutput, CancellationToken cancel)
    {
        var info = new ProcessStartInfo(ExecutablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = writeInput != null,
            RedirectStandardOutput = readOutput != null,
            RedirectStandardError = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);

        using var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            throw new InvalidOperationException($"ffmpeg couldn't be started ({ExecutablePath}): {ex.Message}", ex);
        }

        using var kill = cancel.Register(() =>
        {
            try
            {
                if (!process.HasExited) process.Kill(true);
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }
        });

        var errorTask = process.StandardError.ReadToEndAsync();
        var outputTask = readOutput != null ? Task.Run(() => readOutput(process.StandardOutput.BaseStream)) : Task.CompletedTask;
        Exception? inputFailure = null;
        if (writeInput != null)
        {
            try
            {
                await writeInput(process.StandardInput.BaseStream);
            }
            catch (IOException ex)
            {
                // ffmpeg stopped reading (it failed): its error says why.
                inputFailure = ex;
            }
            finally
            {
                try
                {
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                }
            }
        }

        try
        {
            await outputTask;
        }
        catch (IOException)
        {
        }

        await process.WaitForExitAsync(cancel);
        var error = await errorTask;
        cancel.ThrowIfCancellationRequested();
        if (inputFailure != null && process.ExitCode == 0) throw inputFailure;
        return (process.ExitCode, error);
    }

    private static string Last(string error)
    {
        var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "(no message)" : string.Join(" ", lines.TakeLast(2));
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
