// ═══════════════════════════════════════════════════════════════════════════════
// Gives areas of a texture new colours.
//
// Every texel of a changed area moves from its place on the area's old gradient to the same place on the new one, so folds,
// creases and strands stay where they were. The picture then has to fit the texture's 256 colours (held equipment's: 16) again:
// areas share colours (a brown belt and brown hair), so changing one of them needs colours of its own. While there is room,
// the areas that aren't changed keep their colours exactly; otherwise the nearest colours are merged, those of the unchanged areas last.
// Transparency (which is also the game's shine) stays texel by texel; the size of the file never changes.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

/// <summary>A texture with its areas, ready to be recoloured as often as wanted.</summary>
internal sealed class AreaRecolour
{
    // texels nothing draws: Free ones may take any colour near their own; Loose ones the file doesn't even store
    private const int Free = -2, Loose = -1;

    private readonly byte[] _source;
    private readonly AreaPicture _picture;
    private readonly int _width, _height;
    private readonly byte[] _indices;
    private readonly byte[] _palette;
    private readonly Lab[] _colours;
    private readonly int[] _areaOf; // like AppearanceAreas.AreaOf, with the texels just outside a piece in its area (they show at its edges)
    private readonly Scale[] _scales;

    private readonly bool[] _exact; // the colours that must stay as they are

    /// <summary>
    /// An area's own gradient: the lightness of its ends and its colours there. Its middle is where its average lightness
    /// is, not halfway, so that a new middle colour is the one the area looks to have.
    /// </summary>
    private sealed record Scale(double Low, double High, Lab Dark, Lab Middle, Lab Light)
    {
        public double Place(double lightness) => lightness < Middle.L
            ? 0.5 * (lightness - Low) / (Middle.L - Low)
            : 0.5 + 0.5 * (lightness - Middle.L) / (High - Middle.L);
    }

    /// <param name="texture">The texture's bytes.</param>
    /// <param name="areaOf">Per texel its area (0 up), -1 where nothing is drawn; an area of <paramref name="count"/> or more is never changed.</param>
    /// <param name="fallback">Another texture with the same areas (the detailed one), whose gradients stand in for areas this one hardly has.</param>
    /// <param name="exact">
    /// Whether the colours of the areas that are never changed stay exactly as they are even when there are too many colours.
    /// </param>
    public AreaRecolour(byte[] texture, int[] areaOf, int count, AreaRecolour? fallback = null, bool exact = false)
    {
        _source = texture;
        _picture = AreaPicture.Of(texture);
        (_width, _height) = (_picture.Width, _picture.Height);
        if (areaOf.Length != _width * _height) throw new ArgumentException($"{areaOf.Length} areas for a {_width}x{_height} texture.");
        _indices = _picture.Indices;
        _palette = _picture.Palette;
        _colours = Enumerable.Range(0, _picture.Colours).Select(e => Lab.FromRgb(_palette[4 * e], _palette[4 * e + 1], _palette[4 * e + 2])).ToArray();
        _exact = new bool[_picture.Colours];

        var used = new long[count, _picture.Colours];
        for (var i = 0; i < areaOf.Length; i++)
        {
            if (areaOf[i] >= 0 && areaOf[i] < count) used[areaOf[i], _indices[i]]++;
            else if (exact && areaOf[i] >= count) _exact[_indices[i]] = true;
        }

        _scales = Enumerable.Range(0, count).Select(a =>
        {
            var row = Enumerable.Range(0, _picture.Colours).Select(e => used[a, e]).ToArray();
            return fallback != null && row.Sum() < 40 ? fallback._scales[a] : ScaleOf(row);
        }).ToArray();
        _areaOf = Widen(areaOf, _picture.Stored);
    }

    /// <summary>The colours of an area as they are now, dark to light.</summary>
    public AreaGradient GradientOf(int area)
    {
        var s = _scales[area];
        return new AreaGradient(s.Dark.ToRgb(), s.Middle.ToRgb(), s.Light.ToRgb());
    }

    private Scale ScaleOf(long[] used)
    {
        var total = used.Sum();
        if (total == 0) return new Scale(0, 100, new Lab(0, 0, 0), new Lab(50, 0, 0), new Lab(100, 0, 0));
        var byLight = Enumerable.Range(0, used.Length).Where(e => used[e] > 0).OrderBy(e => _colours[e].L).ToList();
        double Quantile(double share)
        {
            var left = share * total;
            foreach (var e in byLight)
            {
                left -= used[e];
                if (left <= 0) return _colours[e].L;
            }

            return _colours[byLight[^1]].L;
        }

        double low = Quantile(0.04), high = Quantile(0.96);
        const double least = 14; // a flat area: its grain mustn't become a pattern of the gradient's ends
        if (high - low < least)
        {
            var middle = (low + high) / 2;
            (low, high) = (middle - least / 2, middle + least / 2);
        }

        Lab Around(double lightness)
        {
            // the average hue of the colours about as light, the nearest counting most
            double a = 0, b = 0, sum = 0;
            for (var reach = 0.18 * (high - low); sum <= 0; reach *= 2)
            {
                foreach (var e in byLight)
                {
                    var w = used[e] * Math.Max(0, 1 - Math.Abs(_colours[e].L - lightness) / reach);
                    a += w * _colours[e].A;
                    b += w * _colours[e].B;
                    sum += w;
                }
            }

            return new Lab(lightness, a / sum, b / sum);
        }

        // the average, with the few brightest and darkest texels no further than the ends
        var average = byLight.Sum(e => used[e] * Math.Clamp(_colours[e].L, low, high)) / total;
        average = Math.Clamp(average, low + 0.2 * (high - low), high - 0.2 * (high - low));
        return new Scale(low, high, Around(low), Around(average), Around(high));
    }

    /// <summary>Gives the undrawn texels next to a piece its area: the console blends a texel with its neighbours.</summary>
    private int[] Widen(int[] areaOf, bool[] stored)
    {
        var wide = areaOf.Select((a, i) => !stored[i] ? Loose : a >= 0 ? a : Free).ToArray();
        for (var pass = 0; pass < 2; pass++)
        {
            var before = (int[])wide.Clone();
            for (var y = 0; y < _height; y++)
            {
                for (var x = 0; x < _width; x++)
                {
                    var o = y * _width + x;
                    if (before[o] != Free) continue;
                    for (var k = 0; k < 8 && wide[o] == Free; k++)
                    {
                        var (dx, dy) = k switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), 3 => (0, -1), 4 => (1, 1), 5 => (-1, 1), 6 => (1, -1), _ => (-1, -1) };
                        if (x + dx < 0 || y + dy < 0 || x + dx >= _width || y + dy >= _height) continue;
                        var q = before[(y + dy) * _width + x + dx];
                        if (q >= 0) wide[o] = q;
                    }
                }
            }
        }

        return wide;
    }

    /// <summary>The texture with the changes made; its own bytes when there are none.</summary>
    public (byte[] Texture, RecolourReport Report) Apply(IReadOnlyDictionary<int, AreaChange> changes)
    {
        changes = changes.Where(c => c.Key >= 0 && c.Key < _scales.Length).ToDictionary(c => c.Key, c => c.Value);
        if (changes.Count == 0) return ((byte[])_source.Clone(), new RecolourReport(0, 0, 0));

        // the new colour of each (area, old colour) that is used
        var changedAreas = changes.Keys.Order().ToList();
        var rowOf = Enumerable.Repeat(0, _scales.Length).ToArray();
        for (var k = 0; k < changedAreas.Count; k++) rowOf[changedAreas[k]] = k + 1;
        int Row(int area) => area >= 0 && area < rowOf.Length ? rowOf[area] : 0; // 0: stays as it is
        var room = _picture.Colours;
        var used = new long[changedAreas.Count + 1, room];
        for (var i = 0; i < _indices.Length; i++)
        {
            if (_areaOf[i] >= 0) used[Row(_areaOf[i]), _indices[i]]++;
        }

        var ids = new Dictionary<uint, int>();
        var items = new List<ColourMerger.Item>();
        var itemOf = new int[changedAreas.Count + 1, room];
        long recoloured = 0;
        for (var row = 0; row <= changedAreas.Count; row++)
        {
            for (var e = 0; e < room; e++)
            {
                if (used[row, e] == 0) continue;
                var alpha = _palette[4 * e + 3];
                var (r, g, b) = row == 0
                    ? (_palette[4 * e], _palette[4 * e + 1], _palette[4 * e + 2])
                    : Moved(_scales[changedAreas[row - 1]], changes[changedAreas[row - 1]], _colours[e]);
                if (row > 0) recoloured += used[row, e];
                var key = (uint)(r | g << 8 | b << 16 | alpha << 24);
                if (!ids.TryGetValue(key, out var id))
                {
                    ids[key] = id = items.Count;
                    items.Add(new ColourMerger.Item(r, g, b, alpha));
                }

                items[id].Weight += used[row, e];
                items[id].Kept |= row == 0;
                items[id].Exact |= row == 0 && _exact[e];
                if (row == 0 && items[id].Entry < 0) items[id].Entry = e;
                itemOf[row, e] = id;
            }
        }

        var wanted = items.Count;
        var merger = new ColourMerger(items, _picture.AlphaWeight, _picture.KeptWeight);
        merger.Reduce(room);
        var (palette, slotOf) = merger.Palette(_palette);

        // what nothing draws: its own number if that colour is still there, else the nearest
        var nearest = new int[room];
        Array.Fill(nearest, -1);
        var indices = (byte[])_indices.Clone();
        for (var i = 0; i < indices.Length; i++)
        {
            if (_areaOf[i] == Loose) continue;
            int e = indices[i];
            if (_areaOf[i] != Free) indices[i] = (byte)slotOf[itemOf[Row(_areaOf[i]), e]];
            else
            {
                if (nearest[e] < 0) nearest[e] = merger.Nearest(palette, _palette.AsSpan(4 * e, 4), e);
                indices[i] = (byte)nearest[e];
            }
        }

        return (_picture.With(palette, indices), new RecolourReport(recoloured, Math.Max(0, wanted - room), merger.LargestShift(kept: true)));
    }

    private static (byte R, byte G, byte B) Moved(Scale scale, AreaChange change, Lab colour)
    {
        var at = scale.Place(colour.L);
        var was = AreaGradient.At(at, scale.Dark, scale.Middle, scale.Light);
        var now = change.Gradient.At(at);
        var turn = change.PatternTurn * Math.PI / 180;
        double k = change.Pattern * change.PatternVividness, a = k * (colour.A - was.A), b = k * (colour.B - was.B);
        return new Lab(now.L, now.A + a * Math.Cos(turn) - b * Math.Sin(turn), now.B + a * Math.Sin(turn) + b * Math.Cos(turn)).ToRgb();
    }
}

/// <summary>What a recolouring did.</summary>
/// <param name="Texels">Texels given new colours.</param>
/// <param name="Merged">How many colours too many there were, so merged with a near one (0: every colour is as wanted).</param>
/// <param name="KeptShift">The most any colour of the areas that weren't changed moved, in steps of 255 (0: not at all).</param>
public sealed record RecolourReport(long Texels, int Merged, int KeptShift);

/// <summary>Brings a list of colours down to a number of them, merging the pair whose merging shows least each time.</summary>
internal sealed class ColourMerger
{
    public sealed class Item
    {
        public Item(byte r, byte g, byte b, byte a) => (R, G, B, A, First) = (r, g, b, a, (r, g, b));

        public double R, G, B;
        public readonly byte A;
        public readonly (byte R, byte G, byte B) First;
        public long Weight;

        /// <summary>Whether an area that isn't changed uses it.</summary>
        public bool Kept;

        /// <summary>Whether it must stay as it is: others may be merged into it, but don't move it.</summary>
        public bool Exact;

        /// <summary>The number it has in the texture's palette now, or -1 for a new colour.</summary>
        public int Entry = -1;

        internal double Mass;
        internal int Into = -1;
        internal int Near = -1;
        internal double Cost;
    }

    private readonly List<Item> _items;
    private readonly double _alphaWeight;

    /// <param name="alphaWeight">How much a step of transparency counts beside a step of colour (<see cref="AreaPicture.AlphaWeight"/>).</param>
    /// <param name="keptWeight">How much more the colours of the unchanged areas resist merging (<see cref="AreaPicture.KeptWeight"/>).</param>
    public ColourMerger(List<Item> items, double alphaWeight, double keptWeight)
    {
        _items = items;
        _alphaWeight = alphaWeight;
        foreach (var i in items) i.Mass = Math.Sqrt(i.Weight) * (i.Kept ? keptWeight : 1);
    }

    /// <summary>A step or two of the 128 levels of transparency can't be seen; more is only merged when nothing else is left.</summary>
    private double Alpha(long step) => _alphaWeight * (100 + 100 * step * step) + (_alphaWeight >= 1 && Math.Abs(step) > 4 ? 1_000_000 : 0);

    private double Cost(Item a, Item b)
    {
        if (a.Exact && b.Exact) return double.MaxValue;
        double r = a.R - b.R, g = a.G - b.G, bl = a.B - b.B;
        var d = 2 * r * r + 4 * g * g + 3 * bl * bl;
        if (a.A != b.A) d += Alpha(a.A - b.A);
        var mass = a.Exact ? b.Mass : b.Exact ? a.Mass : a.Mass * b.Mass / (a.Mass + b.Mass);
        return (d + 0.01) * mass;
    }

    public void Reduce(int most)
    {
        var left = _items.Count;
        if (left <= most) return;
        for (var i = 0; i < _items.Count; i++) FindNear(i);
        for (; left > most; left--)
        {
            var best = -1;
            for (var i = 0; i < _items.Count; i++)
            {
                if (_items[i].Into < 0 && _items[i].Near >= 0 && (best < 0 || _items[i].Cost < _items[best].Cost)) best = i;
            }

            var (a, b) = (_items[best], _items[_items[best].Near]);
            var other = _items[best].Near;
            if (b.Exact || !a.Exact && b.Mass > a.Mass) (a, b, best, other) = (b, a, other, best);
            var mass = a.Mass + b.Mass;
            if (!a.Exact)
            {
                a.R = (a.R * a.Mass + b.R * b.Mass) / mass;
                a.G = (a.G * a.Mass + b.G * b.Mass) / mass;
                a.B = (a.B * a.Mass + b.B * b.Mass) / mass;
            }

            a.Mass = mass;
            b.Into = best;
            FindNear(best);
            for (var i = 0; i < _items.Count; i++)
            {
                if (i == best || _items[i].Into >= 0) continue;
                if (_items[i].Near == best || _items[i].Near == other) FindNear(i);
                else if (Cost(_items[i], a) is var c && c < _items[i].Cost) (_items[i].Near, _items[i].Cost) = (best, c);
            }
        }
    }

    private void FindNear(int i)
    {
        var item = _items[i];
        (item.Near, item.Cost) = (-1, double.MaxValue);
        for (var k = 0; k < _items.Count; k++)
        {
            if (k == i || _items[k].Into >= 0) continue;
            var c = Cost(item, _items[k]);
            if (c < item.Cost) (item.Near, item.Cost) = (k, c);
        }
    }

    private int Root(int i)
    {
        while (_items[i].Into >= 0) i = _items[i].Into;
        return i;
    }

    private static byte Round(double c) => (byte)Math.Clamp(Math.Round(c), 0, 255);

    /// <summary>
    /// The palette, and each item's number in it. Colours that stay keep their numbers; numbers nothing uses keep the colour
    /// <paramref name="old"/> has there.
    /// </summary>
    public (byte[] Palette, int[] SlotOf) Palette(byte[] old)
    {
        var palette = (byte[])old.Clone();
        var slot = new int[_items.Count];
        Array.Fill(slot, -1);
        var taken = new bool[old.Length / 4];
        foreach (var i in Enumerable.Range(0, _items.Count).Where(i => _items[i].Into < 0 && _items[i].Entry >= 0))
        {
            slot[i] = _items[i].Entry;
            taken[slot[i]] = true;
        }

        var next = 0;
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i].Into >= 0) continue;
            if (slot[i] < 0)
            {
                while (taken[next]) next++;
                slot[i] = next;
                taken[next] = true;
            }

            var o = 4 * slot[i];
            (palette[o], palette[o + 1], palette[o + 2], palette[o + 3]) = (Round(_items[i].R), Round(_items[i].G), Round(_items[i].B), _items[i].A);
        }

        return (palette, Enumerable.Range(0, _items.Count).Select(i => slot[Root(i)]).ToArray());
    }

    /// <summary>The most a colour moved on any of red, green and blue.</summary>
    public int LargestShift(bool kept)
    {
        var most = 0;
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i].Kept != kept) continue;
            var to = _items[Root(i)];
            most = Math.Max(most, Math.Max(Math.Abs(Round(to.R) - _items[i].First.R),
                Math.Max(Math.Abs(Round(to.G) - _items[i].First.G), Math.Abs(Round(to.B) - _items[i].First.B))));
        }

        return most;
    }

    /// <summary>The palette's nearest colour to <paramref name="colour"/>, <paramref name="own"/> if that is it.</summary>
    public int Nearest(byte[] palette, ReadOnlySpan<byte> colour, int own)
    {
        var (best, cost) = (own, double.MaxValue);
        for (var e = 0; e < palette.Length / 4; e++)
        {
            long r = palette[4 * e] - colour[0], g = palette[4 * e + 1] - colour[1], b = palette[4 * e + 2] - colour[2], a = palette[4 * e + 3] - colour[3];
            var d = 2 * r * r + 4 * g * g + 3 * b * b + (a == 0 ? 0 : Alpha(a));
            if (d < cost || d == cost && e == own) (best, cost) = (e, d);
        }

        return best;
    }
}
