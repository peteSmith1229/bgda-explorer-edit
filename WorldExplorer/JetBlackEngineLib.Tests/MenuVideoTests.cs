using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Video;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Menu Videos: the PAL menu loops are split between PMAINMNU.LMP and the stream files PWATER.SMG, PTRIO.SMG and
/// PEMPTY.SMG (<see cref="MenuVideoSet"/>, <see cref="StreamChunkTable"/>), fitted (<see cref="FrameFit"/>) and
/// encoded with ffmpeg (<see cref="MenuVideoBuilder"/>). The tests on game files need PMAINMNU.LMP and the three
/// .SMG files in Test_files; the encoding tests also need ffmpeg (on the PATH, or WORLDEXPLORER_FFMPEG).
/// </summary>
[TestFixture]
public class MenuVideoTests
{
    private static string RequireSet()
    {
        var folder = BgdaWorldCollisionTests.TestFiles();
        var archive = Path.Combine(folder, "PMAINMNU.LMP");
        if (!File.Exists(archive) || new[] { "PWATER.SMG", "PTRIO.SMG", "PEMPTY.SMG" }.Any(f => MenuVideoSet.FindFile(folder, f) == null))
            Assert.Ignore("PMAINMNU.LMP and PWATER.SMG, PTRIO.SMG, PEMPTY.SMG are not all in Test_files.");
        return archive;
    }

    private static Ffmpeg RequireFfmpeg()
    {
        var path = Ffmpeg.Locate(Environment.GetEnvironmentVariable("WORLDEXPLORER_FFMPEG"));
        if (path == null) Assert.Ignore("ffmpeg was not found.");
        return new Ffmpeg(path!);
    }

    // ── The stock files ──────────────────────────────────────────────────────

    [Test]
    public void StockSetHasTheKnownLayout()
    {
        var set = MenuVideoSet.Load(RequireSet());
        Assert.That(set.Definition, Is.SameAs(MenuVideoSetDefinition.Pal));
        Assert.That(set.Clip("water").PieceFrames, Is.EqualTo(new[] { 60, 60, 5 }));
        Assert.That(set.Clip("trio").PieceFrames, Is.EqualTo(new[] { 60, 60, 60, 60, 60 }));
        Assert.That(set.Clip("empty").PieceFrames, Is.EqualTo(new[] { 60, 60, 60, 60, 60 }));
        Assert.That(set.Clip("transup").TotalFrames, Is.EqualTo(18));
        Assert.That(set.Clip("transpick2").TotalFrames, Is.EqualTo(9));
        foreach (var clip in set.Clips)
        {
            Assert.That(clip.ArchiveClip.Length, Is.LessThanOrEqualTo(clip.Definition.ArchiveLimit), clip.Name);
            foreach (var piece in clip.PlayingOrder())
            {
                Assert.That(Mpeg2Stream.StartsWithSequenceHeader(piece), Is.True, clip.Name);
                Assert.That(Mpeg2Stream.EndsWithEndCode(piece), Is.True, clip.Name);
            }
        }

        var header = Mpeg2Stream.ReadSequenceHeader(set.Clip("trio").ArchiveClip)!.Value;
        Assert.That(header, Is.EqualTo(new Mpeg2Stream.SequenceHeader(640, 480, 2, 4, 8_000_000, 1_835_008)));
        Assert.That(Mpeg2Stream.PictureTypes(set.Clip("trio").Chunks[0])[..16], Is.EqualTo("IPBBPBBPBBPBBIBB"));
    }

    [Test]
    public void ChunkTablesRebuildByteForByte()
    {
        var set = MenuVideoSet.Load(RequireSet());
        foreach (var clip in set.Clips.Where(c => c.IsLoop))
        {
            var table = clip.Table!;
            var original = new LmpFile(EngineVersion.DarkAlliance, "PMAINMNU.LMP", File.ReadAllBytes(set.ArchivePath), 0,
                (int)new FileInfo(set.ArchivePath).Length).GetEntryBytes(clip.Definition.TableEntry!)!;
            Assert.That(table.WithSizes(table.Chunks.Select(c => c.Size).ToList()), Is.EqualTo(original), clip.Name);
            Assert.That(table.BuildStreamFile(clip.Chunks), Is.EqualTo(clip.StreamFileBytes!), clip.Name);
            for (var i = 0; i < table.Chunks.Count; i++)
            {
                Assert.That(table.Chunks[i].Offset % 2048, Is.EqualTo(0));
                Assert.That(table.Chunks[i].Size, Is.LessThanOrEqualTo(table.SlotSize(i)));
            }
        }
    }

    [Test]
    public void ChunkTableRefusesAChunkTooBig()
    {
        var set = MenuVideoSet.Load(RequireSet());
        var table = set.Clip("water").Table!;
        var sizes = table.Chunks.Select(c => c.Size).ToList();
        sizes[0] = table.SlotSize(0) + 1;
        Assert.That(Throws(() => table.WithSizes(sizes)), Is.True);
    }

    // ── Fitting a clip to a loop ─────────────────────────────────────────────

    [TestCase(60, 300)]
    [TestCase(60, 125)]
    [TestCase(37, 300)]
    [TestCase(400, 125)]
    public void BackAndForthClosesTheLoopAndMovesGently(int source, int target)
    {
        var map = FrameFit.Map(source, target, FrameFitMode.BackAndForth, true);
        Assert.That(map.Length, Is.EqualTo(target));
        Assert.That(map[0], Is.EqualTo(0.0));
        Assert.That(map.Min(), Is.GreaterThan(-1e-9));
        Assert.That(map.Max(), Is.LessThanOrEqualTo(source - 1 + 1e-9));
        // The step from the last picture back to the first is no bigger than the biggest step anywhere else.
        var steps = map.Zip(map.Skip(1), (a, b) => Math.Abs(b - a)).ToList();
        Assert.That(Math.Abs(map[^1] - map[0]), Is.LessThanOrEqualTo(steps.Max() + 1e-9));
    }

    [Test]
    public void RepeatAndStretch()
    {
        Assert.That(FrameFit.Map(25, 125, FrameFitMode.Repeat, true).Take(27).ToArray(),
            Is.EqualTo(Enumerable.Range(0, 25).Concat(new[] { 0, 1 }).Select(i => (double)i).ToArray()));
        var stretched = FrameFit.Map(10, 18, FrameFitMode.Stretch, false);
        Assert.That(stretched[0], Is.EqualTo(0.0));
        Assert.That(stretched[^1], Is.EqualTo(9.0).Within(1e-9));
        var held = FrameFit.Map(5, 9, FrameFitMode.Repeat, false);
        Assert.That(held, Is.EqualTo(new double[] { 0, 1, 2, 3, 4, 4, 4, 4, 4 }));
        Assert.That(FrameFit.Map(1, 60, FrameFitMode.Stretch, true).All(p => p == 0), Is.True);
        Assert.That(FrameFit.Map(300, 300, FrameFitMode.BackAndForth, true)[299], Is.EqualTo(299.0));
    }

    [Test]
    public void FrameStoreMixesNeighbours()
    {
        using var store = new FrameStore(4, 2);
        store.Append(Enumerable.Repeat((byte)0, 12).ToArray());
        store.Append(Enumerable.Repeat((byte)200, 12).ToArray());
        var frame = new byte[12];
        var scratch = new byte[12];
        store.ReadAt(0.25, false, frame, scratch);
        Assert.That(frame[0], Is.EqualTo(50));
        store.ReadAt(1.5, true, frame, scratch); // half way from the last back to the first
        Assert.That(frame[5], Is.EqualTo(100));
        store.ReadAt(1.5, false, frame, scratch);
        Assert.That(frame[5], Is.EqualTo(200));
    }

    // ── Encoding (needs ffmpeg) ──────────────────────────────────────────────

    [Test]
    public void StockLoopDecodesInPlayingOrder()
    {
        var set = MenuVideoSet.Load(RequireSet());
        var ffmpeg = RequireFfmpeg();
        var clip = set.Clip("water");
        using var frames = ffmpeg.DecodeStreamsAsync(clip.PlayingOrder(), 640, 480).GetAwaiter().GetResult();
        Assert.That(frames.Count, Is.EqualTo(125));
    }

    [Test]
    public void NewLoopAndClipAreWrittenAsTheGameWantsThem()
    {
        var archive = RequireSet();
        var ffmpeg = RequireFfmpeg();
        var set = MenuVideoSet.Load(archive);
        var outFolder = Path.Combine(Path.GetTempPath(), "menuvideo-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            // A 50-picture loop of a moving pattern for the main menu, and 5 pictures for the tilt.
            using var loop = Pattern(50, 640, 480);
            using var tilt = Pattern(5, 640, 480);
            var sources = new Dictionary<string, MenuClipSource>
            {
                ["water"] = new(loop, FrameFitMode.BackAndForth, "pattern"),
                ["transup"] = new(tilt, FrameFitMode.Stretch, "pattern"),
            };
            var build = MenuVideoBuilder.BuildAsync(set, sources, ffmpeg).GetAwaiter().GetResult();
            var written = MenuVideoBuilder.Write(set, build, outFolder);
            Assert.That(written.Count, Is.EqualTo(2)); // PMAINMNU.LMP and PWATER.SMG

            // The trio and empty loops are not in the new folder: read them from the stock one.
            foreach (var f in new[] { "PTRIO.SMG", "PEMPTY.SMG" })
                File.Copy(MenuVideoSet.FindFile(set.Folder, f)!, Path.Combine(outFolder, f));
            var again = MenuVideoSet.Load(Path.Combine(outFolder, "PMAINMNU.LMP"));
            foreach (var clip in again.Clips)
            {
                var stock = set.Clip(clip.Name);
                Assert.That(clip.PieceFrames, Is.EqualTo(stock.PieceFrames), clip.Name);
                Assert.That(clip.ArchiveClip.Length, Is.LessThanOrEqualTo(clip.Definition.ArchiveLimit), clip.Name);
                if (clip.IsLoop)
                {
                    Assert.That(clip.StreamFileBytes!.Length, Is.EqualTo(stock.StreamFileBytes!.Length), clip.Name);
                    Assert.That(clip.Table!.Chunks.Select(c => c.Offset), Is.EqualTo(stock.Table!.Chunks.Select(c => c.Offset)), clip.Name);
                }

                var same = clip.ArchiveClip.AsSpan().SequenceEqual(stock.ArchiveClip);
                Assert.That(same, Is.EqualTo(clip.Name is not ("water" or "transup")), clip.Name);
                var header = Mpeg2Stream.ReadSequenceHeader(clip.ArchiveClip)!.Value;
                Assert.That((header.Width, header.Height, header.AspectCode, header.FrameRateCode),
                    Is.EqualTo((640, 480, 2, 4)), clip.Name);
                foreach (var (piece, stockPiece) in clip.PlayingOrder().Zip(stock.PlayingOrder()))
                {
                    Assert.That(Mpeg2Stream.EndsWithEndCode(piece), Is.True, clip.Name);
                    Assert.That(Mpeg2Stream.PictureTypes(piece), Is.EqualTo(Mpeg2Stream.PictureTypes(stockPiece)), clip.Name);
                }
            }

            // Picture for picture as fitted: the loop decoded in playing order matches the pattern it was made from.
            using var decoded = ffmpeg.DecodeStreamsAsync(again.Clip("water").PlayingOrder(), 640, 480).GetAwaiter().GetResult();
            var positions = MenuVideoBuilder.Positions(again.Clip("water"), sources["water"]);
            var want = new byte[loop.FrameSize];
            var scratch = new byte[loop.FrameSize];
            for (var i = 0; i < decoded.Count; i += 17)
            {
                loop.ReadAt(positions[i], true, want, scratch);
                var got = decoded.Read(i);
                var error = 0.0;
                for (var k = 0; k < 640 * 480; k++) error += Math.Abs(got[k] - want[k]);
                Assert.That(error / (640 * 480), Is.LessThan(3.0), $"picture {i}");
            }
        }
        finally
        {
            if (Directory.Exists(outFolder)) Directory.Delete(outFolder, true);
        }
    }

    [Test]
    public void NumberedPicturesAreReadAsOneRun()
    {
        var folder = Path.Combine(Path.GetTempPath(), "menuvideo-seq-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var n in new[] { 7, 8, 9, 10, 11 }) File.WriteAllBytes(Path.Combine(folder, $"water_{n:000}.png"), Array.Empty<byte>());
            var args = Ffmpeg.InputArguments(Path.Combine(folder, "water_009.png"));
            Assert.That(args.SkipWhile(a => a != "-start_number").Skip(1).First(), Is.EqualTo("7"));
            Assert.That(args.Last(), Is.EqualTo(Path.Combine(folder, "water_%03d.png")));
            Assert.That(Ffmpeg.InputArguments(Path.Combine(folder, "movie.mov")), Is.EqualTo(new[] { "-i", Path.Combine(folder, "movie.mov") }));
            Assert.That(Ffmpeg.PicturePattern(Path.Combine(folder, "trio.png")), Is.EqualTo(Path.Combine(folder, "trio_%03d.png")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>A soft pattern that drifts a little each picture (and back at the end, so it loops).</summary>
    private static FrameStore Pattern(int count, int width, int height)
    {
        var store = new FrameStore(width, height);
        var frame = new byte[store.FrameSize];
        for (var f = 0; f < count; f++)
        {
            var phase = 2 * Math.PI * f / count;
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                frame[(y * width) + x] = (byte)(110 + (60 * Math.Sin((x / 40.0) + phase) * Math.Cos(y / 55.0)));
            for (var i = width * height; i < frame.Length; i++) frame[i] = (byte)(128 + (i % 7));
            store.Append(frame);
        }

        return store;
    }

    private static bool Throws(Action a)
    {
        try
        {
            a();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
