// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/DiscImage.cs
//
// Just enough ISO 9660 for the map randomizer: find a file on the disc image (BG/DATA/CELLAR1.GOB),
// read it, and overwrite it where it lies in a copy of the image. A randomized level GOB has the
// same size as the stock one (only objects.ob changes, in place), so nothing else on the disc
// moves: no directory, path table or volume size is touched.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace WorldExplorer.Randomizer;

public sealed class DiscImage
{
    public const int Sector = 2048;

    public sealed record Entry(string Path, long Lba, long Size, bool IsDir);

    private readonly string _path;
    private readonly Entry _root;

    public DiscImage(string path)
    {
        _path = path;
        using var f = File.OpenRead(path);
        var pvd = ReadAt(f, 16L * Sector, Sector);
        if (pvd.Length < Sector || pvd[0] != 1 || Encoding.ASCII.GetString(pvd, 1, 5) != "CD001")
            throw new InvalidDataException("Not an ISO 9660 disc image: " + path);
        _root = Record(pvd, 156, "") ?? throw new InvalidDataException("No root folder on " + path);
    }

    private static Entry? Record(byte[] b, int o, string parent)
    {
        int len = b[o];
        if (len < 34) return null;
        var lba = BitConverter.ToUInt32(b, o + 2);
        var size = BitConverter.ToUInt32(b, o + 10);
        var dir = (b[o + 25] & 2) != 0;
        int nameLen = b[o + 32];
        var name = Encoding.ASCII.GetString(b, o + 33, nameLen);
        var semi = name.IndexOf(';');
        if (semi >= 0) name = name[..semi];
        if (name.EndsWith('.')) name = name[..^1];
        return new Entry(parent.Length == 0 ? name : parent + "/" + name, lba, size, dir);
    }

    private static byte[] ReadAt(Stream f, long position, int count)
    {
        var b = new byte[count];
        f.Position = position;
        var got = 0;
        while (got < count)
        {
            var n = f.Read(b, got, count - got);
            if (n == 0) break;
            got += n;
        }

        return got == count ? b : b.Take(got).ToArray();
    }

    /// <summary>The files and folders in a folder of the disc.</summary>
    public List<Entry> List(Entry dir)
    {
        using var f = File.OpenRead(_path);
        var buf = ReadAt(f, dir.Lba * Sector, (int)dir.Size);
        var output = new List<Entry>();
        var p = 0;
        while (p < buf.Length)
        {
            int len = buf[p];
            if (len == 0)
            {
                p = ((p / Sector) + 1) * Sector;       // records never cross a sector
                continue;
            }

            if (p + len > buf.Length) break;
            var nameLen = buf[p + 32];
            // skip "." and ".." (names 0 and 1)
            if (!(nameLen == 1 && buf[p + 33] <= 1) && Record(buf, p, dir.Path) is { } e) output.Add(e);
            p += len;
        }

        return output;
    }

    /// <summary>A file or folder by its path on the disc ("BG/DATA/CELLAR1.GOB"; any case); null if it isn't there.</summary>
    public Entry? Find(string path)
    {
        var e = _root;
        foreach (var part in path.Split('/', '\\').Where(s => s.Length > 0))
        {
            if (!e.IsDir) return null;
            e = List(e).FirstOrDefault(c => string.Equals(c.Path.Split('/')[^1], part, StringComparison.OrdinalIgnoreCase))!;
            if (e == null) return null;
        }

        return e;
    }

    /// <summary>A level's GOB on the disc: BG/DATA/NAME.GOB, or anywhere under BG.</summary>
    public Entry? FindGob(string level)
    {
        var name = level + ".GOB";
        if (Find("BG/DATA/" + name) is { IsDir: false } e) return e;
        var bg = Find("BG");
        if (bg == null) return null;
        var todo = new Queue<Entry>();
        todo.Enqueue(bg);
        while (todo.Count > 0)
        {
            foreach (var c in List(todo.Dequeue()))
            {
                if (c.IsDir) todo.Enqueue(c);
                else if (string.Equals(c.Path.Split('/')[^1], name, StringComparison.OrdinalIgnoreCase)) return c;
            }
        }

        return null;
    }

    public byte[] Read(Entry e)
    {
        using var f = File.OpenRead(_path);
        var b = ReadAt(f, e.Lba * Sector, (int)e.Size);
        if (b.Length != e.Size) throw new InvalidDataException($"{e.Path} runs past the end of the disc image");
        return b;
    }

    /// <summary>Copies a disc image (to a .part file first, so a cancelled copy leaves nothing half made).</summary>
    public static void Copy(string from, string to, Action<double>? progress = null, CancellationToken cancel = default)
    {
        var temp = to + ".part";
        try
        {
            using (var src = File.OpenRead(from))
            using (var dst = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[1 << 20];
                long done = 0, total = src.Length;
                int n;
                while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    dst.Write(buffer, 0, n);
                    done += n;
                    progress?.Invoke(total == 0 ? 1 : (double)done / total);
                }
            }

            File.Move(temp, to, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Overwrites files where they lie (each must keep its size), then reads them back.</summary>
    public void Replace(IEnumerable<(Entry Entry, byte[] Data)> files)
    {
        var list = files.ToList();
        foreach (var (e, data) in list)
            if (data.Length != e.Size)
                throw new InvalidDataException($"{e.Path}: the new file is {data.Length} bytes, the disc's is {e.Size}");
        FileStream stream;
        try
        {
            stream = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new IOException($"Can't write to {_path} ({ex.Message}). Close PCSX2 (the image must not be in use) and try again.");
        }

        using (stream)
        {
            foreach (var (e, data) in list)
            {
                stream.Position = e.Lba * Sector;
                stream.Write(data, 0, data.Length);
            }

            stream.Flush(true);
            foreach (var (e, data) in list)
                if (!ReadAt(stream, e.Lba * Sector, data.Length).AsSpan().SequenceEqual(data))
                    throw new IOException($"{e.Path} didn't read back as written on {_path}");
        }
    }
}
