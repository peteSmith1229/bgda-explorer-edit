// ═══════════════════════════════════════════════════════════════════════════════
// Where a hero holds things: the mount table in each hero's own body model (HUMAN.LMP man.vif, ELF.LMP elf.vif,
// DWARF.LMP dwarf.vif, DRIZZ.LMP drizzt.vif), right after its header at +(byte +0x22) × 16. Each 0x34-byte entry is
// {s32 bone, rows X, Y, Z and a translation (f32 × 12)} in the bind pose's model space: a held model's vertex p sits at
// p.x·X + p.y·Y + p.z·Z + T in the bind pose, and the bone's skinning moves it from there (FUN_0013C920, FUN_0013FDC0).
//   0 right hand · 1 left hand (two-handed axes and hammers) · 2 left forearm (shields) · 3 nocked arrow · 4 unused ·
//   5 left hand (bows) · 6 staffs and polearms (the right hand for Vahn and Kromlech, the left for Adrianna) ·
//   7-9 the human's and dwarf's head and two more, which no model of the game's uses.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Equipment;

/// <summary>One mount: the bone it follows and where on the bind-pose body a held model's own space sits.</summary>
public sealed record HeldMount(int Bone, double[] Rows)
{
    /// <summary>A point of the held model's own space in the bind pose.</summary>
    public (double X, double Y, double Z) Place(double x, double y, double z) =>
        (x * Rows[0] + y * Rows[3] + z * Rows[6] + Rows[9],
            x * Rows[1] + y * Rows[4] + z * Rows[7] + Rows[10],
            x * Rows[2] + y * Rows[5] + z * Rows[8] + Rows[11]);

    /// <summary>A direction (a normal) of the held model's own space in the bind pose, kept unit length.</summary>
    public (double X, double Y, double Z) Turn(double x, double y, double z)
    {
        // the inverse transpose of the rows, so a mount that isn't a pure turn still gives normals at right angles
        var inv = Inverse3();
        double nx = x * inv[0] + y * inv[1] + z * inv[2], ny = x * inv[3] + y * inv[4] + z * inv[5], nz = x * inv[6] + y * inv[7] + z * inv[8];
        return Unit(nx, ny, nz);
    }

    /// <summary>A bind-pose point back in the held model's own space.</summary>
    public (double X, double Y, double Z) Unplace(double x, double y, double z)
    {
        var inv = Inverse3();
        double dx = x - Rows[9], dy = y - Rows[10], dz = z - Rows[11];
        return (dx * inv[0] + dy * inv[3] + dz * inv[6], dx * inv[1] + dy * inv[4] + dz * inv[7], dx * inv[2] + dy * inv[5] + dz * inv[8]);
    }

    /// <summary>A bind-pose direction back in the held model's own space, kept unit length.</summary>
    public (double X, double Y, double Z) Unturn(double x, double y, double z)
    {
        // normals go back by the transpose of the rows
        double nx = x * Rows[0] + y * Rows[1] + z * Rows[2], ny = x * Rows[3] + y * Rows[4] + z * Rows[5], nz = x * Rows[6] + y * Rows[7] + z * Rows[8];
        return Unit(nx, ny, nz);
    }

    private static (double X, double Y, double Z) Unit(double x, double y, double z)
    {
        var l = Math.Sqrt(x * x + y * y + z * z);
        return l < 1e-12 ? (0, 0, 1) : (x / l, y / l, z / l);
    }

    /// <summary>The inverse of the 3 × 3 rows (row-major, the same row-vector convention).</summary>
    private double[] Inverse3()
    {
        double a = Rows[0], b = Rows[1], c = Rows[2], d = Rows[3], e = Rows[4], f = Rows[5], g = Rows[6], h = Rows[7], i = Rows[8];
        var det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-12) throw new InvalidOperationException("The mount's matrix can't be undone.");
        return new[]
        {
            (e * i - f * h) / det, (c * h - b * i) / det, (b * f - c * e) / det,
            (f * g - d * i) / det, (a * i - c * g) / det, (c * d - a * f) / det,
            (d * h - e * g) / det, (b * g - a * h) / det, (a * e - b * d) / det
        };
    }
}

public static class HeldMounts
{
    /// <summary>The mounts the table holds in the game's body models (0-9).</summary>
    public const int Count = 10;

    /// <summary>
    /// The mounts of a hero's own body model (<see cref="Count"/>; null where the entry is empty or not a sensible
    /// turn, as mount 4 and the elf's 7-9).
    /// </summary>
    public static HeldMount?[] FromBody(byte[] bodyVif)
    {
        var mounts = new HeldMount?[Count];
        if (bodyVif.Length < 0x30) return mounts;
        var start = bodyVif[0x22] * 16;
        var meshStart = BitConverter.ToInt32(bodyVif, 0x28);
        for (var m = 0; m < Count; m++)
        {
            var o = start + 0x34 * m;
            if (o + 0x34 > bodyVif.Length || meshStart > 0 && o + 0x34 > meshStart) break;
            var bone = BitConverter.ToInt32(bodyVif, o);
            var rows = new double[12];
            for (var k = 0; k < 12; k++) rows[k] = BitConverter.ToSingle(bodyVif, o + 4 + 4 * k);
            if (bone is < 0 or > 63 || !IsTurn(rows)) continue;
            mounts[m] = new HeldMount(bone, rows);
        }

        return mounts;
    }

    /// <summary>True when the first three rows are unit length (within a few percent) and nearly at right angles.</summary>
    private static bool IsTurn(double[] r)
    {
        for (var a = 0; a < 3; a++)
        {
            var len = Math.Sqrt(r[3 * a] * r[3 * a] + r[3 * a + 1] * r[3 * a + 1] + r[3 * a + 2] * r[3 * a + 2]);
            if (Math.Abs(len - 1) > 0.05) return false;
            for (var b = a + 1; b < 3; b++)
            {
                var dot = r[3 * a] * r[3 * b] + r[3 * a + 1] * r[3 * b + 1] + r[3 * a + 2] * r[3 * b + 2];
                if (Math.Abs(dot) > 0.05) return false;
            }
        }

        return true;
    }

    /// <summary>The hero's name for a character class: 0 Vahn (human), 1 Adrianna (elf), 2 Kromlech (dwarf).</summary>
    public static string HeroName(int child) => child switch
    {
        0 => "Vahn",
        1 => "Adrianna",
        2 => "Kromlech",
        3 => "Drizzt",
        _ => $"class {child}"
    };

    /// <summary>The heroes a held model is shown with: Vahn, Adrianna and Kromlech (character classes 0-2).</summary>
    public static IReadOnlyList<int> Heroes { get; } = new[] { 0, 1, 2 };
}
