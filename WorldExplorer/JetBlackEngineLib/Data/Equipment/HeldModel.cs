// ═══════════════════════════════════════════════════════════════════════════════
// Held equipment (EQUIPMNT.LMP, Dark Alliance): the weapons, shields and bows heroes hold, and the shop, ground and
// inventory models. They are the VIF models worn armour is (ArmorModel, ArmorModelWriter), with two things more:
//
//  - +0x13, the mount: which of the wielder's mounts (HeldMounts, in the hero's own body model) the model is held at:
//    0 right hand (one-handed weapons and swords), 1 two-handed grip (axes, hammers), 2 shield arm, 3 nocked arrow,
//    5 bow hand, 6 staff and polearm grip; -1 never held (pickups, rings, amulets, potions, gems, the quiver).
//    Every vertex is on bone 0: the game sends the mount's matrix as bone 0 (FUN_0013C920, MSCAL 26).
//  - +0x24, the effect points: in every weapon and bow, a packet at 0x60 lists the points (s16 x, y, z in 1/16 unit and
//    a size) where Flaming flames and Shock arcs appear (FUN_001930E0 picks them at random: FUN_0013FA58 the count,
//    FUN_0013F998 a point). A weapon whose model has none can't be Flaming or Shock: the game divides by the count.
//    The packet is never drawn; it sits between the header and the mesh, where ArmorModelWriter would put the mesh,
//    so HeldModel.Write writes the mesh after it.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Equipment;

/// <summary>A point where a weapon's flames and arcs appear: s16 x, y, z in 1/16 unit (the model's own space) and a size.</summary>
public readonly record struct EffectPoint(short X, short Y, short Z, short Size)
{
    public double UnitsX => X / 16.0;
    public double UnitsY => Y / 16.0;
    public double UnitsZ => Z / 16.0;

    /// <summary>The point at a position in units (rounded to 1/16 unit, as the game stores it).</summary>
    public static EffectPoint At(double x, double y, double z, double size)
    {
        static short S(double v) => (short)Math.Clamp(Math.Round(v * 16), short.MinValue, short.MaxValue);
        return new EffectPoint(S(x), S(y), S(z), (short)Math.Clamp(Math.Round(size), 1, short.MaxValue));
    }
}

public static class HeldModel
{
    /// <summary>+0x13 of a model that is never held.</summary>
    public const int NoMount = -1;

    /// <summary>The effect-point packet's place in the game's weapons: qword 6 (0x60).</summary>
    public const int PacketQword = 6;

    /// <summary>Points per UNPACK in the packet (FUN_0013F998 skips 16 bytes after each 45).</summary>
    public const int PointsPerBlock = 45;

    /// <summary>The mounts the game's models use, by number.</summary>
    public static string MountName(int mount) => mount switch
    {
        NoMount => "not held (a shop, ground and inventory model)",
        0 => "right hand (one-handed weapons and swords)",
        1 => "two-handed grip (axes and hammers)",
        2 => "shield arm",
        3 => "nocked arrow",
        5 => "bow hand",
        6 => "staff and polearm grip",
        _ => $"mount {mount}"
    };

    /// <summary>The model's mount (+0x13): <see cref="NoMount"/> for one never held.</summary>
    public static int Mount(byte[] vif) => (sbyte)vif[0x13];

    /// <summary>True when the model lists effect points (every weapon and bow of the game's).</summary>
    public static bool HasEffectPoints(byte[] vif) => vif.Length > 0x24 && vif[0x24] != 0;

    /// <summary>The model's effect points, or null when it has none.</summary>
    public static IReadOnlyList<EffectPoint>? ReadEffectPoints(byte[] vif)
    {
        if (!HasEffectPoints(vif)) return null;
        var b = vif[0x24] * 16;
        if (b + 0x20 > vif.Length) throw new ArgumentException("The model's effect-point packet lies past its end.");
        var n = BitConverter.ToInt32(vif, b + 4);
        if (n < 0 || b + 0x20 + 8 * n + 16 * (n / PointsPerBlock) > vif.Length)
            throw new ArgumentException($"The model lists {n} effect points, more than it holds.");
        var points = new EffectPoint[n];
        for (var i = 0; i < n; i++)
        {
            var o = Offset(b, i);
            points[i] = new EffectPoint(BitConverter.ToInt16(vif, o), BitConverter.ToInt16(vif, o + 2),
                BitConverter.ToInt16(vif, o + 4), BitConverter.ToInt16(vif, o + 6));
        }

        return points;
    }

    private static int Offset(int packet, int i) => packet + 0x20 + 8 * i + 16 * (i / PointsPerBlock);

    /// <summary>
    /// The effect-point packet as the game's files have it, from 0x60 to the mesh's 0x80-aligned start: the packet's
    /// qwords and the count, FLUSHA, then per block of up to 45 points UNPACK V4-16 (to 0x200 and 0x300 in turn), the
    /// block's count and its points, MSCAL 48 after each block, and FLUSHA. All 47 of the game's rebuild exactly.
    /// </summary>
    public static byte[] EffectPointPacket(IReadOnlyList<EffectPoint> points)
    {
        if (points.Count == 0)
            throw new ArgumentException("A weapon needs at least one effect point: the game divides by their number.");
        var body = new List<byte>();
        void U32(uint v) => body.AddRange(BitConverter.GetBytes(v));
        void S16(short v) => body.AddRange(BitConverter.GetBytes(v));
        for (int k = 0, i = 0; i < points.Count; k++, i += PointsPerBlock)
        {
            var n = Math.Min(PointsPerBlock, points.Count - i);
            if (k > 0) U32(0x14000030); // MSCAL 48
            U32(0x6D000000u | (uint)((n + 1) << 16) | (uint)(0x200 + 0x100 * (k % 2))); // UNPACK V4-16
            S16((short)n);
            S16(0);
            S16(0);
            S16(0);
            for (var j = 0; j < n; j++)
            {
                var p = points[i + j];
                S16(p.X);
                S16(p.Y);
                S16(p.Z);
                S16(p.Size);
            }
        }

        U32(0x14000030); // MSCAL 48
        U32(0x13000000); // FLUSHA
        var packet = new List<byte>();
        packet.AddRange(BitConverter.GetBytes((uint)((4 + body.Count + 15) / 16)));
        packet.AddRange(BitConverter.GetBytes((uint)points.Count));
        packet.AddRange(new byte[8]);
        packet.AddRange(BitConverter.GetBytes(0x13000000u)); // FLUSHA
        packet.AddRange(body);
        var start = PacketQword * 16;
        var meshStart = (start + packet.Count + 0x7F) & ~0x7F;
        while (start + packet.Count < meshStart) packet.Add(0);
        return packet.ToArray();
    }

    /// <summary>The geometry of a held model, every vertex on bone 0 (as the game's are).</summary>
    public static ArmorMesh Mesh(byte[] vif) => Rigid(ArmorMesh.FromModel(new ArmorModel(vif)));

    /// <summary>A copy of <paramref name="mesh"/> with every vertex on bone 0 alone.</summary>
    public static ArmorMesh Rigid(ArmorMesh mesh)
    {
        var rigid = new ArmorMesh();
        foreach (var v in mesh.Vertices) rigid.Vertices.Add(v with { Weights = new[] { (0, 255) } });
        rigid.Triangles.AddRange(mesh.Triangles);
        return rigid;
    }

    /// <summary>
    /// Writes a held model: <paramref name="mesh"/> through <see cref="ArmorModelWriter"/> on the template's header (flags,
    /// glow, mount and the rest), every vertex on bone 0, and with <paramref name="points"/> the effect-point packet at
    /// 0x60, the mesh after it. With no points the model has none (+0x24 = 0, the mesh at 0x80), as shields and pickups.
    /// </summary>
    public static ArmorModelWriter.Result Write(ArmorMesh mesh, byte[] template, IReadOnlyList<EffectPoint>? points)
    {
        var written = ArmorModelWriter.Write(Rigid(mesh), template);
        var r = written.Vif;
        if (points == null)
        {
            r[0x24] = 0;
            Array.Clear(r, PacketQword * 16, 0x80 - PacketQword * 16);
            return written;
        }

        var packet = EffectPointPacket(points);
        var meshEnd = BitConverter.ToInt32(r, 0x2C);
        var stream = r.AsSpan(0x80, meshEnd - 0x80);
        var start = PacketQword * 16 + packet.Length;
        var end = start + stream.Length;
        var o = new byte[(end + 0x7F) & ~0x7F];
        r.AsSpan(0, PacketQword * 16).CopyTo(o);
        packet.CopyTo(o, PacketQword * 16);
        stream.CopyTo(o.AsSpan(start));
        o[0x24] = PacketQword;
        BitConverter.TryWriteBytes(o.AsSpan(0x28, 4), start);
        BitConverter.TryWriteBytes(o.AsSpan(0x2C, 4), end);
        return written with { Vif = o };
    }

    /// <summary>
    /// The model with these effect points: in place when it has as many already, else written again with
    /// <see cref="Write"/> (same triangles; the packet's length changes).
    /// </summary>
    public static byte[] WithEffectPoints(byte[] vif, IReadOnlyList<EffectPoint> points)
    {
        if (ReadEffectPoints(vif) is { } old && old.Count == points.Count)
        {
            var copy = (byte[])vif.Clone();
            var b = vif[0x24] * 16;
            for (var i = 0; i < points.Count; i++)
            {
                var o = Offset(b, i);
                BitConverter.TryWriteBytes(copy.AsSpan(o, 2), points[i].X);
                BitConverter.TryWriteBytes(copy.AsSpan(o + 2, 2), points[i].Y);
                BitConverter.TryWriteBytes(copy.AsSpan(o + 4, 2), points[i].Z);
                BitConverter.TryWriteBytes(copy.AsSpan(o + 6, 2), points[i].Size);
            }

            return copy;
        }

        return Write(ArmorMesh.FromModel(new ArmorModel(vif)), vif, points).Vif;
    }

    /// <summary>Points moved as the model's vertices were (<paramref name="move"/>, in units), their sizes times <paramref name="sizeScale"/>.</summary>
    public static List<EffectPoint> Moved(IEnumerable<EffectPoint> points, Func<(double X, double Y, double Z), (double X, double Y, double Z)> move,
        double sizeScale = 1)
    {
        return points.Select(p =>
        {
            var (x, y, z) = move((p.UnitsX, p.UnitsY, p.UnitsZ));
            return EffectPoint.At(x, y, z, p.Size * sizeScale);
        }).ToList();
    }

    /// <summary>
    /// Points fitted to a new shape: each keeps its place within the model's box (per axis, from
    /// <paramref name="before"/>'s box to <paramref name="after"/>'s), and its size grows with the box. The same shape
    /// gives the same points back.
    /// </summary>
    public static List<EffectPoint> Fitted(IEnumerable<EffectPoint> points, ArmorMesh before, ArmorMesh after)
    {
        var (lo0, hi0) = Box(before);
        var (lo1, hi1) = Box(after);
        var scale = new double[3];
        for (var a = 0; a < 3; a++)
        {
            var span0 = hi0[a] - lo0[a];
            scale[a] = span0 > 1e-6 ? (hi1[a] - lo1[a]) / span0 : 1;
        }

        double Map(double v, int a) => lo1[a] + (v - lo0[a]) * scale[a];
        var sizeScale = Math.Pow(Math.Max(1e-6, scale[0] * scale[1] * scale[2]), 1 / 3.0);
        if (Math.Abs(sizeScale - 1) < 1e-9) sizeScale = 1;
        return Moved(points, p => (Map(p.X, 0), Map(p.Y, 1), Map(p.Z, 2)), sizeScale);
    }

    /// <summary>The smallest and largest x, y, z of the mesh's vertices.</summary>
    public static (double[] Min, double[] Max) Box(ArmorMesh mesh)
    {
        var lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
        var hi = new[] { double.MinValue, double.MinValue, double.MinValue };
        foreach (var v in mesh.Vertices)
        {
            var p = new[] { v.X, v.Y, v.Z };
            for (var a = 0; a < 3; a++)
            {
                lo[a] = Math.Min(lo[a], p[a]);
                hi[a] = Math.Max(hi[a], p[a]);
            }
        }

        return mesh.Vertices.Count == 0 ? (new double[3], new double[3]) : (lo, hi);
    }

    /// <summary>
    /// Scales the model in place: x by <paramref name="width"/>, y (along the blade) by <paramref name="length"/>, z by
    /// <paramref name="thickness"/>. With <paramref name="from"/> &gt; its lowest y, only what lies beyond y =
    /// <paramref name="from"/> changes, scaled from there (a longer or broader blade on the same grip). Normals, the
    /// header's box and sample points, and the effect points follow. The layout stays the game's.
    /// </summary>
    public static byte[] Reshaped(byte[] vif, double width, double length, double thickness, double from = double.NegativeInfinity)
    {
        if (width <= 0 || length <= 0 || thickness <= 0) throw new ArgumentException("Scales must be above zero.");
        (double X, double Y, double Z) Move((double X, double Y, double Z) p) =>
            p.Y <= from ? p : (p.X * width, double.IsNegativeInfinity(from) ? p.Y * length : from + (p.Y - from) * length, p.Z * thickness);

        var model = new ArmorModel((byte[])vif.Clone());
        var positions = model.GetPositions();
        for (var i = 0; i < positions.Length; i += 3)
        {
            var (x, y, z) = Move((positions[i], positions[i + 1], positions[i + 2]));
            if (Math.Abs(x) > 2047 || Math.Abs(y) > 2047 || Math.Abs(z) > 2047)
                throw new ArgumentException("That would put part of the model further than the game can store (2,047 units).");
            positions[i] = x;
            positions[i + 1] = y;
            positions[i + 2] = z;
        }

        model.EditPositions(positions, recalculateAllNormals: true);
        var result = model.Data;
        if (ReadEffectPoints(vif) is { } points)
        {
            var size = Math.Pow(width * length * thickness, 1 / 3.0);
            result = WithEffectPoints(result, points.Select(p =>
            {
                if (p.UnitsY <= from) return p;
                var (x, y, z) = Move((p.UnitsX, p.UnitsY, p.UnitsZ));
                return EffectPoint.At(x, y, z, p.Size * size);
            }).ToList());
        }

        return result;
    }

    /// <summary>
    /// What's wrong with a held model for the game, or null: the armour checks (<see cref="ArmorModel.Problem"/>), and
    /// a weapon's effect points (there, and inside what the model holds).
    /// </summary>
    public static string? Problem(byte[] vif)
    {
        if (ArmorModel.Problem(vif) is { } problem) return problem;
        try
        {
            if (ReadEffectPoints(vif) is { Count: 0 }) return "The model's effect-point list is empty (Flaming or Shock would crash the game).";
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }

        return null;
    }

    /// <summary>A line about the model for the explorer's Details: its mount and effect points.</summary>
    public static string Describe(byte[] vif)
    {
        var mount = Mount(vif);
        string points;
        try
        {
            points = ReadEffectPoints(vif) is { } p
                ? $"{p.Count} effect points (where Flaming flames and Shock arcs appear)"
                : mount == NoMount || mount == 2 || mount == 3
                    ? "no effect points"
                    : "no effect points: an item showing it can't be Flaming or Shock (the game would crash)";
        }
        catch (ArgumentException ex)
        {
            points = ex.Message;
        }

        return mount == NoMount ? $"Not held: a shop, ground and inventory model; {points}." : $"Held at the {MountName(mount)}; {points}.";
    }
}
