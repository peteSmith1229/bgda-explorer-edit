// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/LevelData.cs
//
// What the randomizer reads from a level GOB: the archive layout (GOB of LMPs), objects.ob,
// the .world's collision records and patches, and the level's arrival point. And the one
// thing it writes: objects.ob, patched where it lies (same size, so nothing else moves).
// A port of the Python prototypes' arch.py, obfile.py, world.py and rando.Level.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WorldExplorer.Randomizer;

/// <summary>Reading the game's archives: a GOB is a directory of LMPs, an LMP a directory of files.</summary>
public static class LevelArchive
{
    private static readonly Encoding Latin1 = Encoding.Latin1;

    internal static string CString(byte[] d, int offset, int max)
    {
        var end = offset;
        var limit = Math.Min(d.Length, offset + max);
        while (end < limit && d[end] != 0) end++;
        return Latin1.GetString(d, offset, end - offset);
    }

    /// <summary>The GOB's lumps: (name, offset, size), from its 0x28-byte entries in the first 0x800 bytes.</summary>
    public static List<(string Name, int Offset, int Size)> ReadGob(byte[] gob)
    {
        var lumps = new List<(string, int, int)>();
        for (var p = 0; p + 0x28 <= 0x800 && p + 0x28 <= gob.Length; p += 0x28)
        {
            var name = CString(gob, p, 32);
            if (name.Length == 0) break;
            lumps.Add((name, BinaryPrimitives.ReadInt32LittleEndian(gob.AsSpan(p + 32)),
                BinaryPrimitives.ReadInt32LittleEndian(gob.AsSpan(p + 36))));
        }

        return lumps;
    }

    /// <summary>An LMP's files: (name, offset in the LMP, size), from its 64-byte entries.</summary>
    public static List<(string Name, int Offset, int Size)> ReadLmp(byte[] data, int lumpOffset, int lumpSize)
    {
        var n = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(lumpOffset));
        if (n < 0 || 4 + (64L * n) > lumpSize) throw new FormatException("not an LMP");
        var files = new List<(string, int, int)>();
        for (var i = 0; i < n; i++)
        {
            var h = lumpOffset + 4 + (i * 64);
            var off = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(h + 56));
            var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(h + 60));
            if (off < 0 || size < 0 || (long)off + size > lumpSize) throw new FormatException("not an LMP");
            files.Add((CString(data, h, 56), off, size));
        }

        return files;
    }
}

/// <summary>One record of objects.ob.</summary>
public sealed class LevelObject
{
    public string Name { get; init; } = "";

    /// <summary>Facing: 65536 a turn, 0 faces +x.</summary>
    public int Facing { get; init; }

    /// <summary>Position in world units (the level editor shows them / 4), as stored (float32).</summary>
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }

    public List<string> Props { get; init; } = new();

    /// <summary>The properties as key → values ("k=v"; a key can repeat).</summary>
    public Dictionary<string, List<string>> P { get; init; } = new();

    public List<string> Get(string key) => P.TryGetValue(key, out var v) ? v : Empty;
    public string? First(string key) => P.TryGetValue(key, out var v) && v.Count > 0 ? v[0] : null;
    public bool Has(string key) => P.ContainsKey(key);

    private static readonly List<string> Empty = new();
}

/// <summary>objects.ob: header (i16 count, i16 flags, i32 string table), records, strings.</summary>
public static class ObjectsFile
{
    public static List<LevelObject> Read(byte[] d)
    {
        var count = BinaryPrimitives.ReadInt16LittleEndian(d);
        var soff = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4));
        string S(int o)
        {
            var at = soff + o;
            var end = Array.IndexOf(d, (byte)0, at);
            if (end < 0) throw new FormatException("objects.ob string runs off the end");
            return Encoding.Latin1.GetString(d, at, end - at);
        }

        var objs = new List<LevelObject>(count);
        var p = 8;
        for (var i = 0; i < count; i++)
        {
            var no = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
            var size = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(p + 4));
            var facing = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(p + 6));
            var x = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(p + 8));
            var y = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(p + 12));
            var z = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(p + 16));
            var props = new List<string>();
            var q = p + 20;
            while (q < p + size)
            {
                var v = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(q));
                q += 4;
                if (v == 0) break;
                props.Add(S(v));
            }

            var dict = new Dictionary<string, List<string>>();
            foreach (var prop in props)
            {
                var eq = prop.IndexOf('=');
                var k = eq < 0 ? prop : prop[..eq];
                var val = eq < 0 ? "" : prop[(eq + 1)..];
                if (!dict.TryGetValue(k, out var list)) dict[k] = list = new List<string>();
                list.Add(val);
            }

            objs.Add(new LevelObject { Name = S(no), Facing = facing, X = x, Y = y, Z = z, Props = props, P = dict });
            p += size;
        }

        if (p != soff) throw new FormatException("objects.ob records don't end at the string table");
        return objs;
    }

    public static List<int> RecordOffsets(byte[] d)
    {
        var count = BinaryPrimitives.ReadInt16LittleEndian(d);
        var offs = new List<int>(count);
        var p = 8;
        for (var i = 0; i < count; i++)
        {
            offs.Add(p);
            p += BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(p + 4));
        }

        return offs;
    }

    /// <summary>The offset of an existing NUL-terminated string in the string table (whole strings only).</summary>
    public static int? StringOffset(byte[] d, string text)
    {
        var soff = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4));
        var raw = Encoding.Latin1.GetBytes(text + "\0");
        var i = d.AsSpan(soff).IndexOf(raw);
        if (i < 0) return null;
        i += soff;
        while (i > soff && d[i - 1] != 0)
        {
            var next = d.AsSpan(i + 1).IndexOf(raw);
            if (next < 0) return null;
            i += 1 + next;
        }

        return i - soff;
    }

    /// <summary>objects.ob with some records' class, facing and position changed (same size: nothing moves).</summary>
    public static byte[] Patch(byte[] d, IReadOnlyDictionary<int, ObjectChange> changes)
    {
        var output = (byte[])d.Clone();
        var offs = RecordOffsets(d);
        foreach (var (i, c) in changes)
        {
            var p = offs[i];
            if (c.Name != null)
            {
                var so = StringOffset(d, c.Name) ?? throw new InvalidOperationException($"no string '{c.Name}' in objects.ob");
                BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(p), so);
            }

            if (c.Facing is { } f) BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(p + 6), (short)f);
            if (c.Pos is { } pos)
            {
                BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(p + 8), (float)pos.X);
                BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(p + 12), (float)pos.Y);
                BinaryPrimitives.WriteSingleLittleEndian(output.AsSpan(p + 16), (float)pos.Z);
            }
        }

        return output;
    }
}

/// <summary>A change to one object: a new class, facing and/or position (each optional).</summary>
public sealed class ObjectChange
{
    public string? Name { get; set; }
    public int? Facing { get; set; }
    public (double X, double Y, double Z)? Pos { get; set; }
}

/// <summary>One collision record of a .world (0x1C bytes).</summary>
public sealed class CollisionRecord
{
    public int Index;
    public int MinX, MinY, MaxX, MaxY;
    public int Patch;
    public int Flags;
    public int X, Y, Z;
    public int Cos, Sin;
}

/// <summary>A height patch: cells of (height &lt;&lt; 4 | flags), relative to its record's z.</summary>
public sealed class CollisionPatch
{
    public int X0, Y0, W, H;
    public short[] Cells = Array.Empty<short>();
}

/// <summary>A .world's collision (BgdaWorldCollision): records and their patches.</summary>
public sealed class Collision
{
    public readonly List<CollisionRecord> Records = new();
    public readonly Dictionary<int, CollisionPatch> Patches = new();

    public Collision(byte[] w)
    {
        var count = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(0x08 + (5 * 4)));
        var recs = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(0x08 + (6 * 4)));
        for (var i = 0; i < count; i++)
        {
            var o = recs + (i * 0x1C);
            short G16(int a) => BinaryPrimitives.ReadInt16LittleEndian(w.AsSpan(a));
            var r = new CollisionRecord
            {
                Index = i,
                MinX = G16(o), MinY = G16(o + 2), MaxX = G16(o + 4), MaxY = G16(o + 6),
                Patch = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(o + 0xC)),
                Flags = BinaryPrimitives.ReadUInt16LittleEndian(w.AsSpan(o + 0x10)),
                X = G16(o + 0x12), Y = G16(o + 0x14), Z = G16(o + 0x16), Cos = G16(o + 0x18), Sin = G16(o + 0x1A)
            };
            Records.Add(r);
            if (Patches.ContainsKey(r.Patch)) continue;
            var po = r.Patch;
            var p = new CollisionPatch
            {
                X0 = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(po)),
                Y0 = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(po + 4)),
                W = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(po + 8)),
                H = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(po + 12))
            };
            p.Cells = new short[p.W * p.H];
            for (var c = 0; c < p.Cells.Length; c++) p.Cells[c] = G16(po + 0x14 + (2 * c));
            Patches[po] = p;
        }
    }
}

/// <summary>A level GOB as the randomizer sees it (rando.Level).</summary>
public sealed class Level
{
    /// <summary>The order levels are first reached in (the executable's act lists at 0x002B0178, Acts 1-4).</summary>
    public static readonly string[] Story =
    {
        "town", "tavern", "cellar1", "sewer1", "sewer2", "crypt1", "crypt2", "thieves1", "thieves2", "thieves3",
        "bthrone", "windwalk", "minecamp", "burneye1", "burneye2", "burneye3", "burneye4", "sigtower", "smlcave1",
        "smlcave2", "smlcave3", "smlcave4", "mine1", "mine2", "mine3", "snowpeak", "burnfrst", "icecave1",
        "icecave2", "icecave3", "chapel", "swamp1", "swamp2", "chelimb1", "chekeep1", "chekeep2", "bog1", "temple1",
        "gauntlet", "towerb", "tower1", "tower2", "tower3", "tower4", "towerh", "towert"
    };

    public byte[] Gob { get; }

    /// <summary>The lump holding objects.ob (e.g. "sewer2.lmp").</summary>
    public string Lump { get; } = "";

    /// <summary>The level lump's files, by name (a later duplicate wins, as a Python dict).</summary>
    public Dictionary<string, byte[]> Files { get; } = new();

    /// <summary>The level lump's file names in archive order.</summary>
    public List<string> FileOrder { get; } = new();

    public byte[] Ob { get; }
    public List<LevelObject> Objs { get; }
    public List<int> PartRecs { get; } = new();
    public Collision Col { get; }
    public List<LevelObject> Starts { get; }
    public LevelObject Arrival { get; }

    public Level(byte[] gob)
    {
        Gob = gob;
        foreach (var (name, off, size) in LevelArchive.ReadGob(gob))
        {
            List<(string Name, int Offset, int Size)> files;
            try
            {
                files = LevelArchive.ReadLmp(gob, off, size);
            }
            catch (Exception)
            {
                continue;
            }

            if (files.All(f => f.Name != "objects.ob")) continue;
            Lump = name;
            foreach (var f in files)
            {
                var body = gob.AsSpan(off + f.Offset, f.Size).ToArray();
                if (!Files.ContainsKey(f.Name)) FileOrder.Add(f.Name);
                Files[f.Name] = body;
            }

            break;
        }

        if (Lump.Length == 0) throw new FormatException("no level lump (objects.ob) in this GOB");
        Ob = Files["objects.ob"];
        Objs = ObjectsFile.Read(Ob);
        var wname = FileOrder.First(f => f.EndsWith(".world", StringComparison.Ordinal));
        var w = Files[wname];
        var n = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(0x50));
        var pa = BinaryPrimitives.ReadInt32LittleEndian(w.AsSpan(0x54));
        for (var k = 0; k < n; k++) PartRecs.Add(BinaryPrimitives.ReadInt16LittleEndian(w.AsSpan(pa + (k * 0x18) + 0x12)));
        Col = new Collision(w);
        Starts = Objs.Where(o => o.Name == "Player1").ToList();
        Arrival = Starts.FirstOrDefault(o => o.Props.Contains("default=1")) ?? Starts[0];
        // the story's way in: the arrival from the latest level before this one in the act lists (Sewer 2's
        // default arrival is from Crypt 1, but the heroes first come down from Sewer 1)
        var me = Lump.Length > 4 ? Lump[..^4] : Lump;
        var at = Array.IndexOf(Story, me);
        if (at >= 0)
        {
            for (var b = at - 1; b >= 0; b--)
            {
                var a = Starts.FirstOrDefault(o => o.Props.Contains("from=" + Story[b]));
                if (a == null) continue;
                Arrival = a;
                break;
            }
        }
    }

    /// <summary>The GOB with one file of the level lump overwritten where it lies (same size only).</summary>
    public static byte[] PatchInPlace(byte[] gob, string lumpName, string fileName, byte[] body)
    {
        foreach (var (name, off, size) in LevelArchive.ReadGob(gob))
        {
            if (name != lumpName) continue;
            foreach (var f in LevelArchive.ReadLmp(gob, off, size))
            {
                if (f.Name != fileName) continue;
                if (f.Size != body.Length) throw new InvalidOperationException("objects.ob must keep its size");
                var output = (byte[])gob.Clone();
                body.CopyTo(output, off + f.Offset);
                return output;
            }
        }

        throw new KeyNotFoundException($"{lumpName}/{fileName}");
    }
}
