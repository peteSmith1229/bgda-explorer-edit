// ═══════════════════════════════════════════════════════════════════════════════
// Recolours an ARMOR.YAK entry by its parts (the cuirass, its straps, its trim), for every character that wears it.
//
// An entry holds a model and a texture for each of four characters. Often they are one design: the dwarf's plate is the
// human's texture on another model, the elf's a smaller copy of it. Then its parts are found once, on the first character,
// and the others' texels take the part at the same point of the texture, so one choice of colour changes them all. A
// character whose texture is laid out or painted differently (most of the elf's leather) is a design of its own, with its
// own parts.
//
// The parts of a piece that are its wearer's own body (ArmorOwnParts: the elf's skin in her clothes) are in no part and keep
// their colours.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

/// <summary>One character's piece of an entry.</summary>
/// <param name="Character">0-3 (<see cref="ArmorYakInfo.Characters"/>).</param>
/// <param name="OwnTexels">Per texel: the wearer's own body, which is left alone (<see cref="ArmorOwnParts.Texels"/>), or null.</param>
public sealed record ArmorPiece(int Character, byte[] Vif, byte[] Tex, bool[]? OwnTexels = null);

/// <summary>The characters whose pieces of an entry show the same picture, and its parts.</summary>
public sealed class ArmorDesign
{
    /// <summary>One character's piece, with where its texels are in the first character's.</summary>
    private sealed class Wearer
    {
        public readonly int Character;
        public readonly byte[] Texture;
        public readonly bool[]? Own;
        public readonly SurfaceMap Surface;
        public readonly Lab[] Colours; // smoothed
        public AppearanceAreas Areas = null!;
        public AreaRecolour Recolour = null!;

        public Wearer(ArmorPiece piece)
        {
            if (AppearanceEditor.Problem(piece.Vif, piece.Tex) is { } problem) throw new ArgumentException(problem);
            Character = piece.Character;
            Texture = piece.Tex;
            var texture = new ArmorTexture(piece.Tex);
            Own = piece.OwnTexels != null && piece.OwnTexels.Any(o => o) ? piece.OwnTexels : null;
            Surface = new SurfaceMap(new ArmorModel(piece.Vif), texture.Width, texture.Height, worn: true, Own);
            Colours = AreaFinder.Smooth(Surface, texture);
        }

        public int Width => Surface.Width;
        public int Height => Surface.Height;

        /// <summary>The texel of <paramref name="other"/> at the same point of the texture.</summary>
        public int SamePoint(int texel, Wearer other)
        {
            var (x, y) = (texel % Width, texel / Width);
            return (int)((y + 0.5) * other.Height / Height) * other.Width + (int)((x + 0.5) * other.Width / Width);
        }
    }

    private readonly List<Wearer> _wearers;
    private readonly AreaFinder _finder;

    /// <summary>The characters that wear it; its parts are found on the first.</summary>
    public IReadOnlyList<int> Characters { get; }

    /// <summary>
    /// How many parts it starts with: fewer than a whole character may, as past these a piece's folds and shades are mostly
    /// told apart from its cloth.
    /// </summary>
    public int SuggestedParts => Math.Min(8, _finder.Suggested);

    private ArmorDesign(List<Wearer> wearers)
    {
        _wearers = wearers;
        Characters = wearers.Select(w => w.Character).ToList();
        _finder = new AreaFinder(wearers[0].Surface, new ArmorTexture(wearers[0].Texture));
        FindParts(SuggestedParts);
    }

    /// <summary>
    /// The designs of an entry's pieces, in the order of their first characters.
    /// </summary>
    /// <exception cref="ArgumentException">A piece can't be read (<see cref="AppearanceEditor.Problem"/>).</exception>
    public static IReadOnlyList<ArmorDesign> Find(IEnumerable<ArmorPiece> pieces)
    {
        var designs = new List<List<Wearer>>();
        foreach (var wearer in pieces.AsParallel().AsOrdered().Select(p => new Wearer(p)).ToList())
        {
            if (designs.FirstOrDefault(d => IsSame(d[0], wearer)) is { } design) design.Add(wearer);
            else designs.Add(new List<Wearer> { wearer });
        }

        return designs.AsParallel().AsOrdered().Select(d => new ArmorDesign(d)).ToList();
    }

    // ───────────────────────────── one design or two ─────────────────────────────

    /// <summary>How alike two pieces' textures are, at the points both draw.</summary>
    /// <param name="Overlap">The points both draw, of those either does (0-1).</param>
    /// <param name="Difference">How far apart their colours are on average (Lab units).</param>
    /// <param name="Correlation">How far light and dark go together, -1 to 1: the same picture in other colours has it high.</param>
    internal readonly record struct Likeness(double Overlap, double Difference, double Correlation)
    {
        /// <summary>
        /// One design: the same layout with the same picture, in its own colours or others; or the very same picture of
        /// which each draws another part (a pair of gloves, both halves alike).
        /// </summary>
        public bool IsSame => Overlap > 0.9 ? Difference < 5 || Correlation > 0.75 : Overlap > 0.4 && Difference < 2;
    }

    private static bool IsSame(Wearer a, Wearer b) => Compare(a, b).IsSame;

    private static Likeness Compare(Wearer a, Wearer b)
    {
        int both = 0, bOnly = 0;
        double far = 0, sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
        for (var i = 0; i < b.Surface.Triangle.Length; i++)
        {
            if (b.Surface.Triangle[i] < 0) continue;
            var o = b.SamePoint(i, a);
            if (a.Surface.Triangle[o] < 0)
            {
                bOnly++;
                continue;
            }

            both++;
            var (x, y) = (a.Colours[o], b.Colours[i]);
            far += Math.Sqrt((x.L - y.L) * (x.L - y.L) + (x.A - y.A) * (x.A - y.A) + (x.B - y.B) * (x.B - y.B));
            sa += x.L;
            sb += y.L;
            saa += x.L * x.L;
            sbb += y.L * y.L;
            sab += x.L * y.L;
        }

        if (both == 0) return new Likeness(0, double.MaxValue, 0);
        // what a draws and b doesn't, in b's texels
        var aOnly = a.Surface.Triangle.Count(t => t >= 0) * ((double)b.Width * b.Height / (a.Width * a.Height)) - both;
        double n = both, va = saa / n - sa / n * (sa / n), vb = sbb / n - sb / n * (sb / n), cov = sab / n - sa / n * (sb / n);
        return new Likeness(both / (both + bOnly + Math.Max(0, aOnly)), far / n, cov / Math.Sqrt(Math.Max(1e-9, va * vb)));
    }

    /// <summary>How alike two characters' pieces are.</summary>
    internal static Likeness Compare(ArmorPiece a, ArmorPiece b) => Compare(new Wearer(a), new Wearer(b));

    // ───────────────────────────── the parts ─────────────────────────────

    /// <summary>
    /// Finds the parts again, as many as <paramref name="count"/>. Returns, for each, the part of before that most of it was in.
    /// </summary>
    public IReadOnlyList<int> FindParts(int count)
    {
        var first = _wearers[0];
        var before = first.Areas;
        first.Areas = _finder.Find(count);
        first.Recolour = RecolourOf(first, null);
        foreach (var other in _wearers.Skip(1))
        {
            other.Areas = AreasOn(other, first);
            other.Recolour = RecolourOf(other, first.Recolour);
        }

        return before == null ? Enumerable.Range(0, first.Areas.Areas.Count).ToList() : first.Areas.MostlyIn(before);
    }

    /// <summary>The wearer's own body is an area past the last, whose colours stay exactly as they are: it meets the skin beside it.</summary>
    private static AreaRecolour RecolourOf(Wearer wearer, AreaRecolour? fallback)
    {
        var count = wearer.Areas.Areas.Count;
        var areaOf = wearer.Own == null ? wearer.Areas.AreaOf
            : wearer.Areas.AreaOf.Select((a, i) => wearer.Own[i] ? count : a).ToArray();
        return new AreaRecolour(wearer.Texture, areaOf, count, fallback, exact: true);
    }

    /// <summary>The first character's parts on another's texture, named and measured by its own colours and shape.</summary>
    private static AppearanceAreas AreasOn(Wearer other, Wearer first)
    {
        var (areas, count) = (first.Areas, first.Areas.Areas.Count);
        var surface = other.Surface;
        var mean = areas.Areas.Select(a => a.EvenedColour).ToList();
        var areaOf = new int[surface.Triangle.Length];
        var guessed = false;
        for (var i = 0; i < areaOf.Length; i++)
        {
            areaOf[i] = -1;
            if (surface.Triangle[i] < 0) continue;
            areaOf[i] = NearestTo(other.SamePoint(i, first));
            if (areaOf[i] >= 0 || count == 0) continue;

            // drawn on this character only: the part whose colour is nearest
            var c = AreaFinder.Evened(other.Colours[i]);
            areaOf[i] = Enumerable.Range(0, count).MinBy(k => AreaFinder.Apart(c, mean[k]));
            guessed = true;
        }

        if (guessed) AreaFinder.Tidy(areaOf, count, surface);
        return AreaFinder.Describe(areaOf, areas.Areas, surface, other.Colours);

        int NearestTo(int texel)
        {
            var (x, y) = (texel % first.Width, texel / first.Width);
            for (var reach = 0; reach < 3; reach++)
            {
                for (var yy = Math.Max(0, y - reach); yy <= Math.Min(first.Height - 1, y + reach); yy++)
                {
                    for (var xx = Math.Max(0, x - reach); xx <= Math.Min(first.Width - 1, x + reach); xx++)
                    {
                        if (areas.AreaOf[yy * first.Width + xx] is var a and >= 0) return a;
                    }
                }
            }

            return -1;
        }
    }

    private Wearer Of(int character) => _wearers.FirstOrDefault(w => w.Character == character)
        ?? throw new ArgumentException($"Character {character} doesn't wear this design.");

    /// <summary>
    /// The parts as <paramref name="character"/> wears them: the same numbers for every character, but each with its own
    /// colours, names and shares (0 texels: this character hasn't that part).
    /// </summary>
    public AppearanceAreas PartsOf(int character) => Of(character).Areas;

    /// <summary>A part's colours as they are in the character's texture.</summary>
    public AreaGradient GradientOf(int character, int part) => Of(character).Recolour.GradientOf(part);

    // ───────────────────────────── recolouring ─────────────────────────────

    /// <summary>
    /// A character's texture with some parts changed (their numbers in <see cref="PartsOf"/>). An edit may come from any of
    /// the design's characters: a colour that was picked is the same on all, hue, vividness and brightness move each one's own.
    /// </summary>
    public (byte[] Texture, RecolourReport Report) Apply(int character, IReadOnlyDictionary<int, AreaEdit> edits)
    {
        var recolour = Of(character).Recolour;
        return recolour.Apply(edits.Where(e => e.Value.Changes).ToDictionary(e => e.Key, e => e.Value.On(recolour.GradientOf(e.Key)).ToChange()));
    }

    /// <summary>
    /// Another design's edits as a start for this one's: each part here gets what the part there with the nearest colour got,
    /// and what was done to a part there that none is nearest to goes to the part here that is nearest to it. Skin and hair
    /// only follow skin and hair.
    /// </summary>
    public IReadOnlyDictionary<int, AreaEdit> Matching(ArmorDesign other, IReadOnlyDictionary<int, AreaEdit> edits)
    {
        var matched = new Dictionary<int, AreaEdit>();
        var (mine, theirs) = (_wearers[0].Areas.Areas, other._wearers[0].Areas.Areas);
        var done = new HashSet<int>();
        for (var k = 0; k < mine.Count; k++)
        {
            if (Nearest(mine[k], theirs) is { } t && Give(k, t)) done.Add(t);
        }

        foreach (var t in edits.Keys.Except(done).Where(t => t < theirs.Count).ToList())
        {
            if (Nearest(theirs[t], mine) is { } k && !matched.ContainsKey(k)) Give(k, t);
        }

        return matched;

        bool Give(int k, int t)
        {
            if (!edits.TryGetValue(t, out var edit) || !edit.Changes) return false;
            matched[k] = edit.On(_wearers[0].Recolour.GradientOf(k));
            return true;
        }

        static int? Nearest(AppearanceArea part, IReadOnlyList<AppearanceArea> among)
        {
            var like = Enumerable.Range(0, among.Count).Where(i => among[i].IsSkin == part.IsSkin && among[i].IsHair == part.IsHair).ToList();
            return like.Count == 0 ? null : like.MinBy(i => part.ColourDistance(among[i]));
        }
    }
}
