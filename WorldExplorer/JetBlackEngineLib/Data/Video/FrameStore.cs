using System;
using System.IO;

namespace JetBlackEngineLib.Data.Video;

/// <summary>
/// The pictures of a video, as the game's MPEG-2 decoder sees them: 8-bit Y'CbCr 4:2:0 (video range, BT.601), one
/// after another in a temporary file that is deleted when the store is disposed. A 300-picture menu loop is about
/// 140 MB this way, so it is kept on disk rather than in memory.
/// </summary>
public sealed class FrameStore : IDisposable
{
    private readonly FileStream _file;
    private readonly object _lock = new();

    public FrameStore(int width, int height)
    {
        if (width <= 0 || height <= 0 || (width & 1) != 0 || (height & 1) != 0)
            throw new ArgumentException("A 4:2:0 picture has an even width and height.");
        Width = width;
        Height = height;
        var path = Path.Combine(Path.GetTempPath(), $"worldexplorer-frames-{Guid.NewGuid():N}.yuv");
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16,
            FileOptions.DeleteOnClose | FileOptions.RandomAccess);
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Bytes in one picture: Y plane, then Cb, then Cr at half size each way.</summary>
    public int FrameSize => Width * Height * 3 / 2;

    public int Count { get; private set; }

    /// <summary>Adds a picture at the end.</summary>
    public void Append(ReadOnlySpan<byte> yuv)
    {
        if (yuv.Length != FrameSize) throw new ArgumentException($"A picture is {FrameSize} bytes.", nameof(yuv));
        lock (_lock)
        {
            _file.Seek((long)Count * FrameSize, SeekOrigin.Begin);
            _file.Write(yuv);
            Count++;
        }
    }

    /// <summary>Picture <paramref name="index"/> into <paramref name="destination"/>.</summary>
    public void Read(int index, Span<byte> destination)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        lock (_lock)
        {
            _file.Seek((long)index * FrameSize, SeekOrigin.Begin);
            _file.ReadExactly(destination[..FrameSize]);
        }
    }

    public byte[] Read(int index)
    {
        var frame = new byte[FrameSize];
        Read(index, frame);
        return frame;
    }

    /// <summary>
    /// The picture at a position between two pictures: <paramref name="position"/> 4.25 is picture 4 with a quarter
    /// of picture 5 mixed in. With <paramref name="wrap"/> the picture after the last is the first (a loop).
    /// </summary>
    public void ReadAt(double position, bool wrap, Span<byte> destination, Span<byte> scratch)
    {
        if (Count == 0) throw new InvalidOperationException("The store holds no pictures.");
        var a = (int)Math.Floor(position);
        var w = position - a;
        a = wrap ? Mod(a, Count) : Math.Clamp(a, 0, Count - 1);
        Read(a, destination);
        if (w < 1e-3) return;
        var b = wrap ? (a + 1) % Count : Math.Min(a + 1, Count - 1);
        if (b == a) return;
        Read(b, scratch);
        var wb = (int)Math.Round(w * 256);
        var wa = 256 - wb;
        for (var i = 0; i < FrameSize; i++)
        {
            destination[i] = (byte)(((destination[i] * wa) + (scratch[i] * wb) + 128) >> 8);
        }
    }

    /// <summary>
    /// A small BGRA picture for showing on screen: every <paramref name="step"/>-th pixel each way (2: half size),
    /// converted from video-range BT.601.
    /// </summary>
    public static byte[] ToBgra(ReadOnlySpan<byte> yuv, int width, int height, int step, out int outWidth, out int outHeight)
    {
        if (step != 1 && step != 2 && step != 4) throw new ArgumentOutOfRangeException(nameof(step));
        outWidth = width / step;
        outHeight = height / step;
        var bgra = new byte[outWidth * outHeight * 4];
        var cw = width / 2;
        var uPlane = width * height;
        var vPlane = uPlane + (cw * (height / 2));
        for (var y = 0; y < outHeight; y++)
        {
            var sy = y * step;
            for (var x = 0; x < outWidth; x++)
            {
                var sx = x * step;
                var c = ((sy / 2) * cw) + (sx / 2);
                var yy = 1.164f * (yuv[(sy * width) + sx] - 16);
                var u = yuv[uPlane + c] - 128f;
                var v = yuv[vPlane + c] - 128f;
                var o = ((y * outWidth) + x) * 4;
                bgra[o] = Clamp(yy + (2.017f * u));
                bgra[o + 1] = Clamp(yy - (0.392f * u) - (0.813f * v));
                bgra[o + 2] = Clamp(yy + (1.596f * v));
                bgra[o + 3] = 255;
            }
        }

        return bgra;
    }

    public void Dispose() => _file.Dispose();

    private static int Mod(int a, int n) => ((a % n) + n) % n;

    private static byte Clamp(float v) => (byte)Math.Clamp((int)(v + 0.5f), 0, 255);
}
