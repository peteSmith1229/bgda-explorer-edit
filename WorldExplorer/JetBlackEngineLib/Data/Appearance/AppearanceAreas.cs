// ═══════════════════════════════════════════════════════════════════════════════
// The colour areas of a character: its hair, its skin, its shirt, its trousers… found from its texture and model.
//
// Nothing in the files names them. They are found in three steps:
//   1. Each texel is placed on the body (SurfaceMap) and its colour averaged with its near neighbours of the same piece of
//      the texture, so weave, stubble and stitching don't count as colours of their own.
//   2. Texels of much the same colour and place are gathered, and the gatherings merged two at a time, always the pair whose
//      merging loses least (Ward's method), so asking for more areas only ever splits one of those there are. Lightness counts
//      for a third of what hue does, so the light and shadow of one cloth stay together; the head is kept apart from the rest.
//   3. Specks are given to what surrounds them.
// Bare skin is one area wherever it is, by the colour of the face, and so is hair. The names are guesses from place and
// colour ("Skin", "Hair or hat", "Dark blue (arms)"): the window shows what each one covers.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

/// <summary>A part of the body; <see cref="Body"/> when the model isn't one that stands like a person.</summary>
public enum BodyPlace { Body, Head, Torso, Arms, Legs, Feet }

/// <summary>One colour area.</summary>
/// <param name="Name">"Skin", "Hair or hat", "Dark blue (arms)": a guess, unique in its character.</param>
/// <param name="Texels">Texels of the texture in it.</param>
/// <param name="Share">Its share of the character's surface, 0-1.</param>
/// <param name="Colour">Its average colour.</param>
/// <param name="IsSkin">Whether it looks like the character's skin (its face's colour).</param>
/// <param name="IsHair">Whether it looks like the character's hair.</param>
public sealed record AppearanceArea(string Name, int Texels, double Share, (byte R, byte G, byte B) Colour, BodyPlace Place,
    bool IsSkin, bool IsHair)
{
    internal Lab EvenedColour => AreaFinder.Evened(Lab.FromRgb(Colour.R, Colour.G, Colour.B));

    /// <summary>How different the areas' colours look, whatever the light on them.</summary>
    internal double ColourDistance(AppearanceArea other) => AreaFinder.Apart(EvenedColour, other.EvenedColour);

    /// <summary>Whether the areas have about the same colour, as the parts of one cloth that other things divide do.</summary>
    public bool LooksLike(AppearanceArea other) => IsSkin == other.IsSkin && IsHair == other.IsHair && ColourDistance(other) < 12;
}

/// <summary>The areas of one texture, with the area of every texel.</summary>
/// <param name="AreaOf">Per texel: the area it is in, or -1 where nothing is drawn.</param>
public sealed record AppearanceAreas(int Width, int Height, int[] AreaOf, IReadOnlyList<AppearanceArea> Areas)
{
    /// <summary>
    /// The area at a point of the texture (0-1 across and down, as models give it), or a texel or two from it; -1 when
    /// there is none.
    /// </summary>
    public int AreaAt(double u, double v)
    {
        var x = ((int)Math.Floor(u * Width) % Width + Width) % Width;
        var y = ((int)Math.Floor(v * Height) % Height + Height) % Height;
        for (var reach = 0; reach < 3; reach++)
        {
            for (var yy = Math.Max(0, y - reach); yy <= Math.Min(Height - 1, y + reach); yy++)
            {
                for (var xx = Math.Max(0, x - reach); xx <= Math.Min(Width - 1, x + reach); xx++)
                {
                    if (AreaOf[yy * Width + xx] is var a and >= 0) return a < Areas.Count ? a : -1;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// For each area, the one of <paramref name="before"/> (the same texture's) that most of it was in; -1 when it was in none.
    /// </summary>
    public IReadOnlyList<int> MostlyIn(AppearanceAreas before)
    {
        var shared = new int[Areas.Count, before.Areas.Count];
        for (var i = 0; i < AreaOf.Length; i++)
        {
            if (AreaOf[i] >= 0 && before.AreaOf[i] >= 0) shared[AreaOf[i], before.AreaOf[i]]++;
        }

        return Enumerable.Range(0, Areas.Count).Select(a => Enumerable.Range(0, before.Areas.Count)
            .Where(b => shared[a, b] > 0).OrderByDescending(b => shared[a, b]).DefaultIfEmpty(-1).First()).ToList();
    }
}

/// <summary>Finds the areas of a texture on its model once, and gives them in as many or as few as asked.</summary>
public sealed class AreaFinder
{
    public const int Fewest = 1, Most = 24;

    // How much each thing counts, next to a step of a texel's own hue. The colour of the whole piece of the texture counts too,
    // so that asking for more areas takes a hat from the hair before it takes the hair's shadows.
    private const double PieceWeight = 0.45;

    /// <summary>What lightness counts; less in a texture of 16 colours, where a blade's shades are far apart.</summary>
    private readonly double _lightnessWeight;
    private const double HeadWeight = 3;
    private const int Dimensions = 10;

    private readonly SurfaceMap _surface;
    private readonly bool _isPlain;
    private readonly Lab[] _smooth;
    private readonly int[] _binOf;
    private readonly int _bins;
    private readonly List<(int A, int B, double Cost)> _merges;
    private readonly double[] _binWeight;
    private readonly Lab[] _binColour;
    private readonly List<double> _scalp = new(), _onHead = new(); // per bin: how much of it is on the top or back of the head; on the head
    private readonly double _total;
    private readonly HeadBox _head;
    private readonly Lab? _face;

    /// <summary>How many areas tell the character's materials apart without splitting them, as far as can be guessed.</summary>
    public int Suggested { get; }

    /// <summary>Per drawn texel: its colour averaged over its near neighbours.</summary>
    internal Lab[] Smoothed => _smooth;

    internal AreaFinder(SurfaceMap surface, AreaPicture texture)
    {
        if (texture.Width != surface.Width || texture.Height != surface.Height) throw new ArgumentException("The surface is another texture's.");
        _surface = surface;
        _isPlain = texture.IsPlain;
        _lightnessWeight = _isPlain ? 0.08 : 0.30;
        var (w, h) = (surface.Width, surface.Height);
        _smooth = Smooth(surface, texture);
        var pieces = PieceColours();

        // gather texels of about the same colour in the same place
        var bins = new Dictionary<(int, int, int, int, BodyPlace, bool), int>();
        var sums = new List<double[]>();
        _binOf = new int[w * h];
        Array.Fill(_binOf, -1);
        _head = new HeadBox(surface);
        _face = FaceColour(_head);
        var skinBin = -1;
        for (var i = 0; i < w * h; i++)
        {
            if (surface.Triangle[i] < 0) continue;
            var c = Evened(_smooth[i]);
            var piece = pieces[surface.PieceOf[i]];
            var place = surface.PlaceOf[i];
            var scalp = place == BodyPlace.Head && _head.IsScalp(i);
            int bin;
            if (_face is { } face && !scalp && FromFace(c, face) < 0.7 * SkinReach && FromFace(piece.Colour, face) < SkinReach)
            {
                // plainly skin: gathered at once, so that a hand can't be taken for its cuff
                if (skinBin < 0)
                {
                    skinBin = sums.Count;
                    sums.Add(new double[Dimensions + 1]);
                    _scalp.Add(0);
                    _onHead.Add(0);
                }

                bin = skinBin;
            }
            else
            {
                var key = ((int)Math.Floor(c.L / 8), (int)Math.Floor(c.A / 4), (int)Math.Floor(c.B / 4), piece.Number, place, scalp);
                if (!bins.TryGetValue(key, out bin))
                {
                    bins[key] = bin = sums.Count;
                    sums.Add(new double[Dimensions + 1]);
                    _scalp.Add(0);
                    _onHead.Add(0);
                }
            }

            // the head counts for more than its size, as it does to whoever looks at it
            _binOf[i] = bin;
            var weight = (surface.Area[i] + 1e-6) * (place == BodyPlace.Head ? HeadWeight : 1);
            if (scalp) _scalp[bin] += weight;
            if (place == BodyPlace.Head) _onHead[bin] += weight;
            var s = sums[bin];
            s[0] += weight * _lightnessWeight * c.L;
            s[1] += weight * c.A;
            s[2] += weight * c.B;
            s[3] += weight * PieceWeight * _lightnessWeight * piece.Colour.L;
            s[4] += weight * PieceWeight * piece.Colour.A;
            s[5] += weight * PieceWeight * piece.Colour.B;
            for (var k = 0; k < 4; k++) s[6 + k] += weight * Apart(place, k);
            s[Dimensions] += weight;
        }

        _bins = sums.Count;
        _total = sums.Sum(s => s[Dimensions]);
        _binWeight = sums.Select(s => s[Dimensions]).ToArray();
        _binColour = sums.Select(s => new Lab(s[0] / _lightnessWeight / s[Dimensions], s[1] / s[Dimensions], s[2] / s[Dimensions])).ToArray();
        _merges = Ward(sums);
        Suggested = Math.Clamp(1 + _merges.Count(m => m.Cost > SplitWorth * Math.Pow(_total, SizeCounts)), Math.Min(2, Math.Max(1, _bins)), 12);
    }

    /// <summary>The cost that makes a split worth offering, for a character of size 1.</summary>
    private const double SplitWorth = 3.4;

    /// <summary>How much an area's size counts in a merge's cost: 1 would split a cloak's folds before it told a belt from a coat.</summary>
    private const double SizeCounts = 0.75;

    /// <summary>The places' distances from each other: the head far from the rest, the others near.</summary>
    private static double Apart(BodyPlace place, int axis) => (place, axis) switch
    {
        (BodyPlace.Head, 0) => 32,
        (BodyPlace.Arms, 1) => 3,
        (BodyPlace.Legs, 2) => 3,
        (BodyPlace.Feet, 2) => 3,
        (BodyPlace.Feet, 3) => 9,
        _ => 0
    };

    /// <summary>
    /// The colour with its shading evened out: light and shadow on one cloth scale L + 16, a and b together, so the hue axes
    /// are taken as they would be at middle lightness (less so for near-black colours, whose hue is mostly noise).
    /// </summary>
    internal static Lab Evened(Lab c)
    {
        var k = 68 / (c.L + 24);
        return new Lab(c.L, c.A * k, c.B * k);
    }

    /// <summary>How different two evened colours are, light and shadow counting half.</summary>
    internal static double Apart(Lab a, Lab b)
    {
        double l = 0.5 * (a.L - b.L), x = a.A - b.A, y = a.B - b.B;
        return Math.Sqrt(l * l + x * x + y * y);
    }

    /// <summary>Per piece of the texture: its average colour (evened), and a number shared by the pieces of about that colour.</summary>
    private Dictionary<int, (Lab Colour, int Number)> PieceColours()
    {
        var sums = new Dictionary<int, double[]>();
        for (var i = 0; i < _smooth.Length; i++)
        {
            if (_surface.Triangle[i] < 0) continue;
            if (!sums.TryGetValue(_surface.PieceOf[i], out var s)) sums[_surface.PieceOf[i]] = s = new double[4];
            var c = Evened(_smooth[i]);
            var weight = _surface.Area[i] + 1e-6;
            s[0] += weight * c.L;
            s[1] += weight * c.A;
            s[2] += weight * c.B;
            s[3] += weight;
        }

        var numbers = new Dictionary<(int, int, int), int>();
        var pieces = new Dictionary<int, (Lab, int)>();
        foreach (var (piece, s) in sums)
        {
            var c = new Lab(s[0] / s[3], s[1] / s[3], s[2] / s[3]);
            var key = ((int)Math.Floor(c.L / 10), (int)Math.Floor(c.A / 6), (int)Math.Floor(c.B / 6));
            if (!numbers.TryGetValue(key, out var number)) numbers[key] = number = numbers.Count;
            pieces[piece] = (c, number);
        }

        return pieces;
    }

    /// <summary>Each drawn texel's colour averaged over its neighbourhood, never across a gap in the texture.</summary>
    internal static Lab[] Smooth(SurfaceMap surface, AreaPicture texture)
    {
        var (w, h) = (surface.Width, surface.Height);
        var palette = texture.Palette;
        var colours = Enumerable.Range(0, texture.Colours).Select(e => Lab.FromRgb(palette[4 * e], palette[4 * e + 1], palette[4 * e + 2])).ToArray();
        var indices = texture.Indices;
        var radius = texture.IsPlain ? 0 : w * h > 120_000 ? 3 : w * h > 30_000 ? 2 : 1;
        var smooth = new Lab[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var o = y * w + x;
                if (surface.Triangle[o] < 0) continue;
                double l = 0, a = 0, b = 0;
                var n = 0;
                var own = surface.PieceOf[o];
                for (var yy = Math.Max(0, y - radius); yy <= Math.Min(h - 1, y + radius); yy++)
                {
                    for (var xx = Math.Max(0, x - radius); xx <= Math.Min(w - 1, x + radius); xx++)
                    {
                        var q = yy * w + xx;
                        if (surface.PieceOf[q] != own) continue;
                        var c = colours[indices[q]];
                        l += c.L;
                        a += c.A;
                        b += c.B;
                        n++;
                    }
                }

                smooth[o] = new Lab(l / n, a / n, b / n);
            }
        }

        return smooth;
    }

    /// <summary>
    /// Ward's method by nearest-neighbour chains: every merge of two gatherings (named by one of their bins), cheapest first.
    /// </summary>
    private static List<(int A, int B, double Cost)> Ward(List<double[]> sums)
    {
        var n = sums.Count;
        var weight = sums.Select(s => s[Dimensions]).ToArray();
        var mean = sums.Select(s => Enumerable.Range(0, Dimensions).Select(k => s[k] / s[Dimensions]).ToArray()).ToArray();
        var alive = Enumerable.Repeat(true, n).ToArray();
        var merges = new List<(int, int, double)>();
        var chain = new List<int>();
        var worst = new double[n];

        double Cost(int a, int b)
        {
            double d = 0;
            for (var k = 0; k < Dimensions; k++)
            {
                var step = mean[a][k] - mean[b][k];
                d += step * step;
            }

            return d * Math.Pow(weight[a] * weight[b] / (weight[a] + weight[b]), SizeCounts);
        }

        for (var left = n; left > 1;)
        {
            if (chain.Count == 0) chain.Add(Array.IndexOf(alive, true));
            var top = chain[^1];
            var previous = chain.Count > 1 ? chain[^2] : -1;
            var best = previous;
            var cost = previous >= 0 ? Cost(top, previous) : double.MaxValue;
            for (var i = 0; i < n; i++)
            {
                if (!alive[i] || i == top) continue;
                var c = Cost(top, i);
                if (c < cost) (best, cost) = (i, c);
            }

            if (best != previous)
            {
                chain.Add(best);
                continue;
            }

            chain.RemoveRange(chain.Count - 2, 2);
            var sum = weight[top] + weight[best];
            for (var k = 0; k < Dimensions; k++) mean[best][k] = (mean[best][k] * weight[best] + mean[top][k] * weight[top]) / sum;
            weight[best] = sum;
            alive[top] = false;
            cost = Math.Max(cost, Math.Max(worst[top], worst[best])); // never cheaper than what it is made of
            worst[best] = cost;
            merges.Add((best, top, cost));
            left--;
        }

        return merges.Select((m, i) => (m, i)).OrderBy(p => p.m.Item3).ThenBy(p => p.i).Select(p => p.m).ToList();
    }

    /// <summary>
    /// The colour of the face (evened): the middle of the front of the head, between the chin and the brow. Null when the
    /// model doesn't stand like a person.
    /// </summary>
    private Lab? FaceColour(HeadBox head)
    {
        var face = Enumerable.Range(0, _smooth.Length).Where(i => _surface.PlaceOf[i] == BodyPlace.Head && _surface.IsShown(i) && head.IsFace(i))
            .Select(i => Evened(_smooth[i])).ToList();
        if (face.Count < 4) return null;
        double Median(Func<Lab, double> of) => face.Select(of).Order().ElementAt(face.Count / 2);
        return new Lab(Median(c => c.L), Median(c => c.A), Median(c => c.B));
    }

    /// <summary>The box around the head as drawn by default, and which of its texels are the face and which the scalp.</summary>
    private sealed class HeadBox
    {
        private readonly SurfaceMap _surface;
        private readonly (double Low, double High)[]? _range;

        public HeadBox(SurfaceMap surface)
        {
            _surface = surface;
            if (!surface.Stands) return;
            var head = Enumerable.Range(0, surface.Triangle.Length).Where(i => surface.PlaceOf[i] == BodyPlace.Head && surface.IsShown(i)).ToList();
            if (head.Count == 0) return;
            _range = Enumerable.Range(0, 3).Select(axis =>
            {
                var sorted = head.Select(i => (double)surface.Position[3 * i + axis]).Order().ToList();
                return (sorted[sorted.Count / 50], sorted[^(sorted.Count / 50 + 1)]);
            }).ToArray();
        }

        private double At(int texel, int axis) =>
            (_surface.Position[3 * texel + axis] - _range![axis].Low) / Math.Max(1e-6, _range[axis].High - _range[axis].Low);

        /// <summary>The front of the head from the chin to the brow (characters look along -y).</summary>
        public bool IsFace(int texel) => _range != null && At(texel, 1) < 0.35 && Math.Abs(At(texel, 0) - 0.5) < 0.24 && At(texel, 2) is > 0.25 and < 0.62;

        /// <summary>The top and the back of the head.</summary>
        public bool IsScalp(int texel) => _range != null && (At(texel, 2) > 0.8 || At(texel, 1) > 0.55);
    }

    /// <summary>How far an area's colour may be from the face's and still be skin.</summary>
    private const double SkinReach = 10;

    /// <param name="colour">The area's colour, evened.</param>
    /// <param name="scalp">How much of it is on the top or back of the head, 0-1.</param>
    private static bool IsSkin(Lab colour, Lab face, double scalp)
    {
        var from = FromFace(colour, face);
        if (scalp < 0.6) return from < SkinReach;

        // up there, fair hair is nearly as near: it is yellower than the face, a bald head as near or only paler
        return from < 7 || from < 12 && colour.L > face.L && colour.B < face.B + 2;
    }

    private static double FromFace(Lab c, Lab face)
    {
        double l = (c.L < face.L ? 0.6 : 0.25) * (c.L - face.L), a = c.A - face.A, b = c.B - face.B;
        return Math.Sqrt(l * l + a * a + b * b);
    }

    /// <summary>The areas, at most <paramref name="count"/> of them (fewer when the texture has fewer colours).</summary>
    public AppearanceAreas Find(int count)
    {
        count = Math.Clamp(count, Fewest, Most);

        // the face, hands and other bare skin become one area, and so does hair, so more splits are needed to give as many as asked
        var parent = Array.Empty<int>();
        int Root(int b)
        {
            while (parent[b] != b) b = parent[b] = parent[parent[b]];
            return b;
        }

        for (var cut = count; ; cut++)
        {
            parent = Enumerable.Range(0, _bins).ToArray();
            for (var i = 0; i < _merges.Count - (cut - 1); i++) parent[Root(_merges[i].B)] = Root(_merges[i].A);
            var roots = JoinSkinAndHair(Root, parent);
            if (roots >= count || cut >= _bins || cut >= 3 * Most) break;
        }

        var number = new Dictionary<int, int>();
        var areaOf = new int[_binOf.Length];
        for (var i = 0; i < areaOf.Length; i++)
        {
            if (_binOf[i] < 0)
            {
                areaOf[i] = -1;
                continue;
            }

            var root = Root(_binOf[i]);
            if (!number.TryGetValue(root, out var a)) number[root] = a = number.Count;
            areaOf[i] = a;
        }

        if (!_isPlain) Tidy(areaOf, number.Count, _surface);
        return Describe(areaOf, number.Count);
    }

    /// <summary>How far (in the evened colours) other gatherings of the head may be from the hair's and still be hair.</summary>
    private const double HairReach = 8;

    /// <summary>
    /// Makes one of the gatherings that have the face's colour, and one of those on the head that have the colour of what
    /// covers the scalp (locks, brows, a beard as fair or dark). Returns how many gatherings there are then.
    /// </summary>
    private int JoinSkinAndHair(Func<int, int> root, int[] parent)
    {
        var sums = new Dictionary<int, double[]>();
        for (var b = 0; b < _bins; b++)
        {
            if (!sums.TryGetValue(root(b), out var s)) sums[root(b)] = s = new double[6];
            s[0] += _binWeight[b] * _binColour[b].L;
            s[1] += _binWeight[b] * _binColour[b].A;
            s[2] += _binWeight[b] * _binColour[b].B;
            s[3] += _binWeight[b];
            s[4] += _scalp[b];
            s[5] += _onHead[b];
        }

        if (_face is not { } face) return sums.Count;
        var gathered = sums.Select(s => (Root: s.Key, Colour: new Lab(s.Value[0] / s.Value[3], s.Value[1] / s.Value[3], s.Value[2] / s.Value[3]),
            Scalp: s.Value[4], OnHead: s.Value[5] / s.Value[3], Weight: s.Value[3])).ToList();
        var skin = gathered.Where(g => IsSkin(g.Colour, face, g.Scalp / g.Weight)).ToList();
        foreach (var g in skin.Skip(1)) parent[g.Root] = skin[0].Root;
        var joined = Math.Max(0, skin.Count - 1);

        var rest = gathered.Except(skin).Where(g => g.OnHead > 0.8).ToList();
        if (rest.Count == 0) return sums.Count - joined;
        var hair = rest.MaxBy(g => g.Scalp);
        foreach (var g in rest)
        {
            double l = 0.3 * (g.Colour.L - hair.Colour.L), a = g.Colour.A - hair.Colour.A, b = g.Colour.B - hair.Colour.B;
            if (g.Root == hair.Root || l * l + a * a + b * b > HairReach * HairReach) continue;
            parent[g.Root] = hair.Root;
            joined++;
        }

        return sums.Count - joined;
    }

    /// <summary>Gives specks to the area around them, twice, then small patches to the neighbour they touch most.</summary>
    internal static void Tidy(int[] areaOf, int areas, SurfaceMap surface)
    {
        var (w, h) = (surface.Width, surface.Height);
        var radius = w * h > 120_000 ? 2 : 1;
        var votes = new int[areas];
        for (var pass = 0; pass < 2; pass++)
        {
            var before = (int[])areaOf.Clone();
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var o = y * w + x;
                    if (before[o] < 0) continue;
                    Array.Clear(votes);
                    for (var yy = Math.Max(0, y - radius); yy <= Math.Min(h - 1, y + radius); yy++)
                    {
                        for (var xx = Math.Max(0, x - radius); xx <= Math.Min(w - 1, x + radius); xx++)
                        {
                            var q = yy * w + xx;
                            if (before[q] >= 0 && surface.PieceOf[q] == surface.PieceOf[o]) votes[before[q]]++;
                        }
                    }

                    var best = before[o];
                    for (var a = 0; a < areas; a++)
                    {
                        if (votes[a] > votes[best]) best = a;
                    }

                    areaOf[o] = best;
                }
            }
        }

        var small = Math.Max(4, w * h / 8000);
        var seen = new bool[areaOf.Length];
        var stack = new Stack<int>();
        for (var start = 0; start < areaOf.Length; start++)
        {
            if (seen[start] || areaOf[start] < 0) continue;
            var patch = new List<int>();
            var around = new Dictionary<int, int>();
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                var o = stack.Pop();
                patch.Add(o);
                var (x, y) = (o % w, o / w);
                Visit(x > 0, o - 1);
                Visit(x < w - 1, o + 1);
                Visit(y > 0, o - w);
                Visit(y < h - 1, o + w);

                void Visit(bool inside, int q)
                {
                    if (!inside || areaOf[q] < 0 || surface.PieceOf[q] != surface.PieceOf[o]) return;
                    if (areaOf[q] != areaOf[start]) around[areaOf[q]] = around.GetValueOrDefault(areaOf[q]) + 1;
                    else if (!seen[q])
                    {
                        seen[q] = true;
                        stack.Push(q);
                    }
                }
            }

            if (patch.Count > small || around.Count == 0) continue;
            var to = around.OrderByDescending(p => p.Value).ThenBy(p => p.Key).First().Key;
            foreach (var o in patch) areaOf[o] = to;
        }
    }

    // ───────────────────────────── names ─────────────────────────────

    /// <summary>
    /// Areas found on another texture (<paramref name="found"/>), as this one shows them: the same numbers, with the names,
    /// colours and shares they have here.
    /// </summary>
    internal static AppearanceAreas Describe(int[] areaOf, IReadOnlyList<AppearanceArea> found, SurfaceMap surface, Lab[] smooth)
    {
        var count = found.Count;
        var texels = new int[count];
        var sums = Enumerable.Range(0, count).Select(_ => new double[4]).ToArray();
        var places = Enumerable.Range(0, count).Select(_ => new double[6]).ToArray();
        for (var i = 0; i < areaOf.Length; i++)
        {
            if (areaOf[i] is not (var a and >= 0)) continue;
            var weight = surface.Area[i] + 1e-6;
            texels[a]++;
            sums[a][0] += weight * smooth[i].L;
            sums[a][1] += weight * smooth[i].A;
            sums[a][2] += weight * smooth[i].B;
            sums[a][3] += weight;
            places[a][(int)surface.PlaceOf[i]] += weight;
        }

        var mean = Enumerable.Range(0, count).Select(a => texels[a] == 0
            ? Lab.FromRgb(found[a].Colour.R, found[a].Colour.G, found[a].Colour.B)
            : new Lab(sums[a][0] / sums[a][3], sums[a][1] / sums[a][3], sums[a][2] / sums[a][3])).ToList();
        int First(Func<AppearanceArea, bool> of) => Enumerable.Range(0, count).Where(a => of(found[a])).DefaultIfEmpty(-1).First();
        var names = AreaNames.Name(mean, places, First(a => a.IsSkin), First(a => a.IsHair));
        var total = Math.Max(1e-9, sums.Sum(s => s[3]));
        return new AppearanceAreas(surface.Width, surface.Height, areaOf, Enumerable.Range(0, count).Select(a =>
            new AppearanceArea(names[a], texels[a], sums[a][3] / total, mean[a].ToRgb(), (BodyPlace)Array.IndexOf(places[a], places[a].Max()),
                found[a].IsSkin, found[a].IsHair)).ToList());
    }

    private AppearanceAreas Describe(int[] areaOf, int count)
    {
        var weight = new double[count];
        var scalp = new double[count];
        var seenScalp = new double[count]; // of the meshes drawn by default: a bald head may have hair as an option
        var texels = new int[count];
        var sum = new (double L, double A, double B)[count];
        var places = Enumerable.Range(0, count).Select(_ => new double[6]).ToArray();
        for (var i = 0; i < areaOf.Length; i++)
        {
            var a = areaOf[i];
            if (a < 0) continue;
            double s = _surface.Area[i] + 1e-6;
            weight[a] += s;
            texels[a]++;
            sum[a] = (sum[a].L + s * _smooth[i].L, sum[a].A + s * _smooth[i].A, sum[a].B + s * _smooth[i].B);
            places[a][(int)_surface.PlaceOf[i]] += s;
            if (_surface.PlaceOf[i] != BodyPlace.Head || !_head.IsScalp(i)) continue;
            scalp[a] += s;
            if (_surface.IsShown(i)) seenScalp[a] += s;
        }

        // largest first
        var order = Enumerable.Range(0, count).Where(a => texels[a] > 0).OrderByDescending(a => weight[a]).ToList();
        var renumber = new int[count];
        for (var k = 0; k < order.Count; k++) renumber[order[k]] = k;
        for (var i = 0; i < areaOf.Length; i++)
        {
            if (areaOf[i] >= 0) areaOf[i] = renumber[areaOf[i]];
        }

        var mean = order.Select(a => new Lab(sum[a].L / weight[a], sum[a].A / weight[a], sum[a].B / weight[a])).ToList();
        var skin = -1;
        var hair = -1;
        for (var k = 0; k < order.Count; k++)
        {
            var isSkin = _face is { } face && IsSkin(Evened(mean[k]), face, scalp[order[k]] / weight[order[k]]);
            if (isSkin && (skin < 0 || weight[order[k]] > weight[order[skin]])) skin = k;
            if (!isSkin && scalp[order[k]] > 0.3 * weight[order[k]] &&
                (hair < 0 || (seenScalp[order[k]], scalp[order[k]]).CompareTo((seenScalp[order[hair]], scalp[order[hair]])) > 0)) hair = k;
        }

        var names = AreaNames.Name(mean, order.Select(a => places[a]).ToList(), skin, hair);
        var total = weight.Sum();
        var areas = order.Select((a, k) => new AppearanceArea(names[k], texels[a], weight[a] / total, mean[k].ToRgb(),
            (BodyPlace)Array.IndexOf(places[a], places[a].Max()), k == skin, k == hair)).ToList();
        return new AppearanceAreas(_surface.Width, _surface.Height, areaOf, areas);
    }
}
