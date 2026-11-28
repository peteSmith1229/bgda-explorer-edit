// ═══════════════════════════════════════════════════════════════════════════════
// Where a glTF file's copy of the character ("body: …" objects) lies against the game's own
// character, so armour modelled on it lands where it was modelled.
//
// The game always draws the character in the same place, and the armour is read from the file
// where it sits. If the whole character was moved, turned or scaled in the other tool (in
// Blender: its armature object not at 0, 0, 0, which moves everything parented to it and looks
// unchanged), the armour would come in moved by the same amount. The file's body points are
// matched to the game's body and hair (nearest points, ICP with a rotation, a uniform scale and a
// move, from the 24 square turns), and when they line up again the same transform puts the armour
// back. A copy that doesn't line up either way (posed, reshaped, another character) is reported.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace JetBlackEngineLib.Data.Armour;

public sealed class ArmorBodyCheck
{
    /// <summary>A point of the file's character counts as on the game's within this (units; positions are in 1/16 units).</summary>
    public const double Tolerance = 0.03;

    /// <summary>The share of the file's points that must be on the game's character to call it a match.</summary>
    public const double Enough = 0.9;

    private readonly double[] _rotation; // row-major 3×3: file → game
    private readonly double _scale;
    private readonly (double X, double Y, double Z) _move;

    private ArmorBodyCheck(int points, int onAsItIs, int onMovedBack, double[] rotation, double scale,
        (double X, double Y, double Z) move)
    {
        Points = points;
        OnAsItIs = onAsItIs;
        OnMovedBack = onMovedBack;
        _rotation = rotation;
        _scale = scale;
        _move = move;
    }

    /// <summary>Distinct points of the file's character.</summary>
    public int Points { get; }

    /// <summary>Of them, on the game's character where they are.</summary>
    public int OnAsItIs { get; }

    /// <summary>Of them, on the game's character after the best move back.</summary>
    public int OnMovedBack { get; }

    /// <summary>The file's character is where the game's is: nothing to put back.</summary>
    public bool LinesUp => OnAsItIs >= Enough * Points;

    /// <summary>The whole character was moved (turned, scaled) in the file, and the move back is known.</summary>
    public bool Moved => !LinesUp && OnMovedBack >= Enough * Points;

    /// <summary>Neither as it is nor moved back: posed, reshaped or not this character.</summary>
    public bool Unmatched => !LinesUp && !Moved;

    /// <summary>Where the file's character was put: Blender's location of its armature (game axes = Blender's).</summary>
    public (double X, double Y, double Z) Location
    {
        get
        {
            // file = Rᵀ (game - move) / scale, so the file's origin is at -Rᵀ move / scale
            var r = _rotation;
            var (x, y, z) = _move;
            return (-(r[0] * x + r[3] * y + r[6] * z) / _scale, -(r[1] * x + r[4] * y + r[7] * z) / _scale,
                -(r[2] * x + r[5] * y + r[8] * z) / _scale);
        }
    }

    /// <summary>How far the file's character was turned, in degrees.</summary>
    public double Turn => Math.Acos(Math.Clamp((_rotation[0] + _rotation[4] + _rotation[8] - 1) / 2, -1, 1)) * 180 / Math.PI;

    /// <summary>How much the file's character was scaled.</summary>
    public double Scale => 1 / _scale;

    /// <summary>A point of the file put where the game's character has it (unchanged unless <see cref="Moved"/>).</summary>
    public (double X, double Y, double Z) PutBack(double x, double y, double z)
    {
        if (!Moved) return (x, y, z);
        var p = Apply(_rotation, _scale, _move, (x, y, z));
        return (p.X, p.Y, p.Z);
    }

    /// <summary>A normal of the file turned as <see cref="PutBack"/> turns its point.</summary>
    public (double X, double Y, double Z) TurnBack(double x, double y, double z)
    {
        if (!Moved) return (x, y, z);
        var r = _rotation;
        return (r[0] * x + r[1] * y + r[2] * z, r[3] * x + r[4] * y + r[5] * z, r[6] * x + r[7] * y + r[8] * z);
    }

    /// <summary>One or two sentences for the import's summary.</summary>
    public string Describe()
    {
        static string N(double v) => (Math.Abs(v) < 0.005 ? 0 : v).ToString("0.##", CultureInfo.InvariantCulture);
        if (LinesUp) return "The character in the file lines up with the game's.";
        if (Unmatched)
        {
            return $"Warning: the character in the file doesn't line up with the game's ({Percent(Math.Max(OnAsItIs, OnMovedBack))} " +
                   "of its points are on it, even moved back). If it was posed or reshaped, the armour may not sit on " +
                   "the character in the game as it does in the file.";
        }

        var how = new List<string>();
        var keys = new List<string>();
        var (x, y, z) = Location;
        if (Math.Sqrt(x * x + y * y + z * z) >= 0.005)
        {
            how.Add($"moved to ({N(x)}, {N(y)}, {N(z)})");
            keys.Add("Alt+G");
        }

        if (Turn >= 0.05)
        {
            how.Add($"turned {Turn.ToString("0.#", CultureInfo.InvariantCulture)}°");
            keys.Add("Alt+R");
        }

        if (Math.Abs(Scale - 1) >= 0.0005)
        {
            how.Add($"scaled ×{Scale.ToString("0.###", CultureInfo.InvariantCulture)}");
            keys.Add("Alt+S");
        }

        if (how.Count == 0) how.Add("moved very slightly"); // a fit within the rounding of the numbers shown
        static string List(IReadOnlyList<string> items) =>
            items.Count <= 1 ? string.Concat(items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
        var clear = keys.Count > 0 ? $" ({List(keys)} on the armature {(keys.Count == 1 ? "resets" : "reset")} that)" : "";
        return $"The character in the file had been {List(how)}: its armature object in Blender isn't where the export " +
               $"put it{clear}. The armour was moved back with it, so it sits on the game's character as it did in the file.";
    }

    private string Percent(int count) =>
        (Points == 0 ? 0 : (double)count / Points).ToString("0%", CultureInfo.InvariantCulture);

    // ───────────────────────────── matching ─────────────────────────────

    /// <summary>
    /// Compares <paramref name="file"/> (the points of the file's character, in game axes) with the
    /// <paramref name="character"/> the game draws (its body and hair).
    /// </summary>
    public static ArmorBodyCheck Compare(IEnumerable<(double X, double Y, double Z)> file, IEnumerable<ArmorMesh> character)
    {
        var points = Distinct(file);
        var game = Distinct(character.SelectMany(m => m.Vertices.Select(v => (v.X, v.Y, v.Z))));
        var identity = new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
        if (points.Length == 0 || game.Length == 0) return new ArmorBodyCheck(points.Length, 0, 0, identity, 1, (0, 0, 0));

        var tree = new PointTree(game);
        var asItIs = On(points, tree, identity, 1, (0, 0, 0));
        if (asItIs >= Enough * points.Length) return new ArmorBodyCheck(points.Length, asItIs, asItIs, identity, 1, (0, 0, 0));

        var fileCentre = Centre(points);
        var gameCentre = Centre(game);
        ArmorBodyCheck Fitted((double[] Rotation, double Scale, (double X, double Y, double Z) Move) start)
        {
            var fitted = Icp(points, tree, start, 100);
            var (rotation, scale, move) = Snapped(points, tree, fitted.Rotation, fitted.Scale, fitted.Move);
            return new ArmorBodyCheck(points.Length, asItIs, On(points, tree, rotation, scale, move), rotation, scale, move);
        }

        // the usual case: moved (perhaps turned a little, or scaled) with its centre elsewhere
        var plain = Fitted((identity, 1, (gameCentre.X - fileCentre.X, gameCentre.Y - fileCentre.Y, gameCentre.Z - fileCentre.Z)));
        if (plain.Moved) return plain;

        // from each square turn (lying down, facing back, …) with the centres together, a few rounds on a sample of the
        // points, then the best one in full
        var step = Math.Max(1, points.Length / 600);
        var sample = points.Where((_, i) => i % step == 0).ToArray();
        var best = (Rotation: identity, Scale: 1.0, Move: (0.0, 0.0, 0.0), Error: double.MaxValue);
        foreach (var turn in SquareTurns())
        {
            var c = Apply(turn, 1, (0, 0, 0), fileCentre);
            var (r, s, m, error) = Icp(sample, tree, (turn, 1.0, (gameCentre.X - c.X, gameCentre.Y - c.Y, gameCentre.Z - c.Z)), 8);
            if (error < best.Error) best = (r, s, m, error);
        }

        var turned = Fitted((best.Rotation, best.Scale, best.Move));
        return turned.OnMovedBack > plain.OnMovedBack ? turned : plain;
    }

    /// <summary>A turn under 0.01° or a scale within 0.01% is taken as none, the move then fitted again.</summary>
    private static (double[] Rotation, double Scale, (double X, double Y, double Z) Move) Snapped(
        (double X, double Y, double Z)[] points, PointTree tree, double[] rotation, double scale, (double X, double Y, double Z) move)
    {
        var turn = Math.Acos(Math.Clamp((rotation[0] + rotation[4] + rotation[8] - 1) / 2, -1, 1)) * 180 / Math.PI;
        var keepTurn = turn >= 0.01;
        var keepScale = Math.Abs(scale - 1) >= 1e-4;
        if (keepTurn && keepScale) return (rotation, scale, move);
        var r = keepTurn ? rotation : new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
        var s = keepScale ? scale : 1;

        // the move: the mean offset of the points that are on the game's character
        double x = 0, y = 0, z = 0;
        var n = 0;
        foreach (var p in points)
        {
            var q = Apply(rotation, scale, move, p);
            var g = tree.Nearest(q, out var d2);
            if (d2 > Tolerance * Tolerance) continue;
            var t = Apply(r, s, (0, 0, 0), p);
            x += g.X - t.X;
            y += g.Y - t.Y;
            z += g.Z - t.Z;
            n++;
        }

        return n == 0 ? (rotation, scale, move) : (r, s, (x / n, y / n, z / n));
    }

    /// <summary>Points within <see cref="Tolerance"/> of the game's character after the transform.</summary>
    private static int On((double X, double Y, double Z)[] points, PointTree tree, double[] rotation, double scale,
        (double X, double Y, double Z) move)
    {
        var count = 0;
        foreach (var p in points)
        {
            tree.Nearest(Apply(rotation, scale, move, p), out var d2);
            if (d2 <= Tolerance * Tolerance) count++;
        }

        return count;
    }

    /// <summary>
    /// Iterative closest points: pair each point with the nearest of the game's, keep the closest 80% (edits and parts
    /// the game hides don't pull), fit a rotation, scale and move (Horn's quaternions), again.
    /// </summary>
    private static (double[] Rotation, double Scale, (double X, double Y, double Z) Move, double Error) Icp(
        (double X, double Y, double Z)[] points, PointTree tree,
        (double[] Rotation, double Scale, (double X, double Y, double Z) Move) start, int rounds)
    {
        var (rotation, scale, move) = start;
        var error = double.MaxValue;
        var pairs = new (double D2, (double X, double Y, double Z) From, (double X, double Y, double Z) To)[points.Length];
        for (var round = 0; round < rounds; round++)
        {
            for (var i = 0; i < points.Length; i++)
            {
                var g = tree.Nearest(Apply(rotation, scale, move, points[i]), out var d2);
                pairs[i] = (d2, points[i], g);
            }

            System.Array.Sort(pairs, (a, b) => a.D2.CompareTo(b.D2));
            var kept = Math.Max(3, (int)(pairs.Length * 0.8));
            var newError = 0.0;
            for (var i = 0; i < kept; i++) newError += pairs[i].D2;
            newError /= kept;
            var (r, s, m) = Fit(pairs.Take(kept).Select(p => (p.From, p.To)).ToList());
            var settled = Math.Abs(error - newError) < 1e-12;
            (rotation, scale, move, error) = (r, s, m, newError);
            if (settled) break;
        }

        // the error of the last fit
        var final = points.Select(p => { tree.Nearest(Apply(rotation, scale, move, p), out var d2); return d2; })
            .OrderBy(d => d).Take(Math.Max(3, (int)(points.Length * 0.8))).Average();
        return (rotation, scale, move, final);
    }

    /// <summary>The rotation, uniform scale and move taking the From points nearest their To points (Horn, 1987).</summary>
    private static (double[] Rotation, double Scale, (double X, double Y, double Z) Move) Fit(
        IReadOnlyList<((double X, double Y, double Z) From, (double X, double Y, double Z) To)> pairs)
    {
        var a = Centre(pairs.Select(p => p.From));
        var b = Centre(pairs.Select(p => p.To));
        double sxx = 0, sxy = 0, sxz = 0, syx = 0, syy = 0, syz = 0, szx = 0, szy = 0, szz = 0, aa = 0;
        foreach (var (from, to) in pairs)
        {
            double fx = from.X - a.X, fy = from.Y - a.Y, fz = from.Z - a.Z;
            double tx = to.X - b.X, ty = to.Y - b.Y, tz = to.Z - b.Z;
            sxx += fx * tx; sxy += fx * ty; sxz += fx * tz;
            syx += fy * tx; syy += fy * ty; syz += fy * tz;
            szx += fz * tx; szy += fz * ty; szz += fz * tz;
            aa += fx * fx + fy * fy + fz * fz;
        }

        var n = new[,]
        {
            { sxx + syy + szz, syz - szy, szx - sxz, sxy - syx },
            { syz - szy, sxx - syy - szz, sxy + syx, szx + sxz },
            { szx - sxz, sxy + syx, -sxx + syy - szz, syz + szy },
            { sxy - syx, szx + sxz, syz + szy, -sxx - syy + szz }
        };
        var (q0, qx, qy, qz) = LargestEigenvector(n);
        var r = new[]
        {
            q0 * q0 + qx * qx - qy * qy - qz * qz, 2 * (qx * qy - q0 * qz), 2 * (qx * qz + q0 * qy),
            2 * (qy * qx + q0 * qz), q0 * q0 - qx * qx + qy * qy - qz * qz, 2 * (qy * qz - q0 * qx),
            2 * (qz * qx - q0 * qy), 2 * (qz * qy + q0 * qx), q0 * q0 - qx * qx - qy * qy + qz * qz
        };

        // scale: how far the turned From points reach along the To points
        double along = 0;
        foreach (var (from, to) in pairs)
        {
            var f = Apply(r, 1, (0, 0, 0), (from.X - a.X, from.Y - a.Y, from.Z - a.Z));
            along += f.X * (to.X - b.X) + f.Y * (to.Y - b.Y) + f.Z * (to.Z - b.Z);
        }

        var s = aa > 0 && along > 0 ? along / aa : 1;
        var ra = Apply(r, s, (0, 0, 0), a);
        return (r, s, (b.X - ra.X, b.Y - ra.Y, b.Z - ra.Z));
    }

    /// <summary>The unit eigenvector of a symmetric 4×4 matrix with the largest eigenvalue (Jacobi rotations).</summary>
    private static (double, double, double, double) LargestEigenvector(double[,] m)
    {
        var a = (double[,])m.Clone();
        var v = new double[4, 4];
        for (var i = 0; i < 4; i++) v[i, i] = 1;
        for (var sweep = 0; sweep < 50; sweep++)
        {
            double off = 0;
            for (var p = 0; p < 4; p++)
            for (var q = p + 1; q < 4; q++)
                off += a[p, q] * a[p, q];
            if (off < 1e-30) break;
            for (var p = 0; p < 4; p++)
            {
                for (var q = p + 1; q < 4; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300) continue;
                    var theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    var t = Math.Sign(theta == 0 ? 1 : theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    var c = 1 / Math.Sqrt(t * t + 1);
                    var s = t * c;
                    for (var k = 0; k < 4; k++)
                    {
                        var akp = a[k, p];
                        var akq = a[k, q];
                        a[k, p] = c * akp - s * akq;
                        a[k, q] = s * akp + c * akq;
                    }

                    for (var k = 0; k < 4; k++)
                    {
                        var apk = a[p, k];
                        var aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk;
                        a[q, k] = s * apk + c * aqk;
                    }

                    for (var k = 0; k < 4; k++)
                    {
                        var vkp = v[k, p];
                        var vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq;
                        v[k, q] = s * vkp + c * vkq;
                    }
                }
            }
        }

        var best = 0;
        for (var i = 1; i < 4; i++)
        {
            if (a[i, i] > a[best, best]) best = i;
        }

        var len = Math.Sqrt(v[0, best] * v[0, best] + v[1, best] * v[1, best] + v[2, best] * v[2, best] + v[3, best] * v[3, best]);
        return (v[0, best] / len, v[1, best] / len, v[2, best] / len, v[3, best] / len);
    }

    /// <summary>The 24 turns that take the axes onto the axes (a character lying down, facing back, …).</summary>
    private static IEnumerable<double[]> SquareTurns()
    {
        var orders = new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
        foreach (var order in orders)
        {
            for (var signs = 0; signs < 8; signs++)
            {
                var r = new double[9];
                for (var row = 0; row < 3; row++) r[row * 3 + order[row]] = (signs >> row & 1) == 0 ? 1 : -1;
                var det = r[0] * (r[4] * r[8] - r[5] * r[7]) - r[1] * (r[3] * r[8] - r[5] * r[6]) + r[2] * (r[3] * r[7] - r[4] * r[6]);
                if (det > 0) yield return r;
            }
        }
    }

    private static (double X, double Y, double Z) Apply(double[] r, double s, (double X, double Y, double Z) move,
        (double X, double Y, double Z) p) =>
        (s * (r[0] * p.X + r[1] * p.Y + r[2] * p.Z) + move.X,
            s * (r[3] * p.X + r[4] * p.Y + r[5] * p.Z) + move.Y,
            s * (r[6] * p.X + r[7] * p.Y + r[8] * p.Z) + move.Z);

    private static (double X, double Y, double Z) Centre(IEnumerable<(double X, double Y, double Z)> points)
    {
        double x = 0, y = 0, z = 0;
        var n = 0;
        foreach (var p in points)
        {
            x += p.X;
            y += p.Y;
            z += p.Z;
            n++;
        }

        return n == 0 ? (0, 0, 0) : (x / n, y / n, z / n);
    }

    /// <summary>Points with repeats (one per corner, per object) taken once.</summary>
    private static (double X, double Y, double Z)[] Distinct(IEnumerable<(double X, double Y, double Z)> points)
    {
        var seen = new HashSet<(long, long, long)>();
        var result = new List<(double X, double Y, double Z)>();
        foreach (var p in points)
        {
            if (seen.Add(((long)Math.Round(p.X * 1000), (long)Math.Round(p.Y * 1000), (long)Math.Round(p.Z * 1000)))) result.Add(p);
        }

        return result.ToArray();
    }

    /// <summary>Nearest-point lookups (a k-d tree in an array, split at the median).</summary>
    private sealed class PointTree
    {
        private readonly (double X, double Y, double Z)[] _p;

        public PointTree((double X, double Y, double Z)[] points)
        {
            _p = ((double X, double Y, double Z)[])points.Clone();
            Build(0, _p.Length, 0);
        }

        private static double Axis((double X, double Y, double Z) p, int axis) => axis == 0 ? p.X : axis == 1 ? p.Y : p.Z;

        private void Build(int from, int to, int axis)
        {
            if (to - from <= 1) return;
            System.Array.Sort(_p, from, to - from, Comparer<(double X, double Y, double Z)>.Create((a, b) => Axis(a, axis).CompareTo(Axis(b, axis))));
            var mid = (from + to) / 2;
            Build(from, mid, (axis + 1) % 3);
            Build(mid + 1, to, (axis + 1) % 3);
        }

        public (double X, double Y, double Z) Nearest((double X, double Y, double Z) q, out double distance2)
        {
            var best = _p[0];
            var bestD = double.MaxValue;
            Search(0, _p.Length, 0, q, ref best, ref bestD);
            distance2 = bestD;
            return best;
        }

        private void Search(int from, int to, int axis, (double X, double Y, double Z) q, ref (double X, double Y, double Z) best,
            ref double bestD)
        {
            if (from >= to) return;
            var mid = (from + to) / 2;
            var p = _p[mid];
            var d = (p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z);
            if (d < bestD)
            {
                bestD = d;
                best = p;
            }

            var diff = Axis(q, axis) - Axis(p, axis);
            var next = (axis + 1) % 3;
            if (diff < 0)
            {
                Search(from, mid, next, q, ref best, ref bestD);
                if (diff * diff < bestD) Search(mid + 1, to, next, q, ref best, ref bestD);
            }
            else
            {
                Search(mid + 1, to, next, q, ref best, ref bestD);
                if (diff * diff < bestD) Search(from, mid, next, q, ref best, ref bestD);
            }
        }
    }
}
