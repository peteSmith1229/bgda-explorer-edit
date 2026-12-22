// ═══════════════════════════════════════════════════════════════════════════════
// Edits a character's look: finds the colour areas of its texture (AreaFinder), gives them new gradients (AreaRecolour), and
// does the same to the low copy the game draws from further away.
//
// The low model has another shape and another texture layout, so its texels are matched to the detailed ones by where they are:
// both models stand in the same pose on the same skeleton. Each low texel takes the area of the detailed texel that is nearest
// to it in place and colour together (a belt's texel must not take the shirt beside it).
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

public sealed class AppearanceEditor
{
    private readonly byte[] _texture;
    private readonly SurfaceMap _surface;
    private readonly AreaFinder _finder;
    private readonly byte[]? _lowTexture;
    private readonly SurfaceMap? _lowSurface;
    private readonly int[]? _matchOf; // per low texel: the detailed texel it is matched to, or -1
    private AreaRecolour _recolour = null!;
    private AreaRecolour? _lowRecolour;

    public int Width => _surface.Width;
    public int Height => _surface.Height;

    /// <summary>The areas now.</summary>
    public AppearanceAreas Areas { get; private set; } = null!;

    /// <summary>The low texture's areas, with the same numbers (one more for what has no match), or null.</summary>
    public AppearanceAreas? LowAreas { get; private set; }

    /// <summary>How many areas a character starts with.</summary>
    public int SuggestedAreas => _finder.Suggested;

    /// <summary>Whether there is a low copy to change too.</summary>
    public bool HasLow => _lowTexture != null;

    /// <summary>Why a character's model and texture can't be edited, or null.</summary>
    public static string? Problem(byte[] vif, byte[] tex) =>
        ArmorTexture.Problem(tex) is { } t ? $"The texture isn't a 256-colour one WorldExplorer can write: {t}"
        : ModelProblem(vif) is { } m ? $"The model can't be read: {m}" : null;

    private static string? ModelProblem(byte[] vif)
    {
        try
        {
            if (vif.Length < 0x30) return "it is too short.";
            return new ArmorModel(vif).GetTriangles().Count == 0 ? "it has no triangles." : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            return ex.Message;
        }
    }

    /// <param name="vif">The detailed model.</param>
    /// <param name="tex">Its texture.</param>
    /// <param name="lowVif">The low model, or null.</param>
    /// <param name="lowTex">The low texture, or null.</param>
    /// <exception cref="ArgumentException">A file can't be read (<see cref="Problem"/>).</exception>
    public AppearanceEditor(byte[] vif, byte[] tex, byte[]? lowVif = null, byte[]? lowTex = null)
    {
        if (Problem(vif, tex) is { } problem) throw new ArgumentException(problem);
        _texture = tex;
        var texture = new ArmorTexture(tex);
        _surface = new SurfaceMap(new ArmorModel(vif), texture.Width, texture.Height);
        _finder = new AreaFinder(_surface, texture);
        if (lowVif != null && lowTex != null && Problem(lowVif, lowTex) == null)
        {
            _lowTexture = lowTex;
            var low = new ArmorTexture(lowTex);
            _lowSurface = new SurfaceMap(new ArmorModel(lowVif), low.Width, low.Height);
            _matchOf = Match(_lowSurface, AreaFinder.Smooth(_lowSurface, low), _surface, _finder.Smoothed);
        }

        FindAreas(SuggestedAreas);
    }

    /// <summary>
    /// Finds the areas again, as many as <paramref name="count"/>. Returns, for each, the area of before that most of it was in.
    /// </summary>
    public IReadOnlyList<int> FindAreas(int count)
    {
        var before = Areas;
        Areas = _finder.Find(count);
        SetUp();
        if (before == null) return Enumerable.Range(0, Areas.Areas.Count).ToList();
        var shared = new int[Areas.Areas.Count, before.Areas.Count];
        for (var i = 0; i < Areas.AreaOf.Length; i++)
        {
            if (Areas.AreaOf[i] >= 0) shared[Areas.AreaOf[i], before.AreaOf[i]]++;
        }

        return Enumerable.Range(0, Areas.Areas.Count).Select(a =>
            Enumerable.Range(0, before.Areas.Count).OrderByDescending(b => shared[a, b]).First()).ToList();
    }

    private void SetUp()
    {
        _recolour = new AreaRecolour(_texture, Areas.AreaOf, Areas.Areas.Count);
        if (_lowTexture == null) return;
        var none = Areas.Areas.Count;
        var lowOf = _matchOf!.Select((m, i) => _lowSurface!.Triangle[i] < 0 ? -1 : m < 0 ? none : Areas.AreaOf[m]).ToArray();
        AreaFinder.Tidy(lowOf, none + 1, _lowSurface!);
        LowAreas = new AppearanceAreas(_lowSurface!.Width, _lowSurface.Height, lowOf, Areas.Areas);
        _lowRecolour = new AreaRecolour(_lowTexture, lowOf, none, _recolour);
    }

    /// <summary>The area's colours as they are in the file.</summary>
    public AreaGradient GradientOf(int area) => _recolour.GradientOf(area);

    /// <summary>The texture with some areas changed (their numbers in <see cref="Areas"/>).</summary>
    public (byte[] Texture, RecolourReport Report) Apply(IReadOnlyDictionary<int, AreaChange> changes) => _recolour.Apply(changes);

    /// <summary>The low copy's texture with the same changes, or null when there is none.</summary>
    public (byte[] Texture, RecolourReport Report)? ApplyToLow(IReadOnlyDictionary<int, AreaChange> changes) => _lowRecolour?.Apply(changes);

    /// <summary>
    /// The area at a point of the texture (0-1 across and down, as models give it), or of the low copy's texture; -1 when
    /// there is none.
    /// </summary>
    public int AreaAt(double u, double v, bool low = false)
    {
        if ((low ? LowAreas : Areas) is not { } areas) return -1;
        var (w, h) = (areas.Width, areas.Height);
        var x = ((int)Math.Floor(u * w) % w + w) % w;
        var y = ((int)Math.Floor(v * h) % h + h) % h;
        for (var reach = 0; reach < 3; reach++)
        {
            for (var yy = Math.Max(0, y - reach); yy <= Math.Min(h - 1, y + reach); yy++)
            {
                for (var xx = Math.Max(0, x - reach); xx <= Math.Min(w - 1, x + reach); xx++)
                {
                    if (areas.AreaOf[yy * w + xx] is var a and >= 0) return a < areas.Areas.Count ? a : -1;
                }
            }
        }

        return -1;
    }

    // ───────────────────────────── the low copy ─────────────────────────────

    /// <summary>How far (units) a low texel looks for its match, and how much a colour difference counts beside a distance.</summary>
    private const double Reach = 4.5, ColourPerUnit = 5, MostColour = 26;

    private static int[] Match(SurfaceMap low, Lab[] lowColours, SurfaceMap high, Lab[] highColours)
    {
        // some 40,000 texels of the detailed model, in boxes of its space
        const double box = 1.5;
        static (int, int, int) Box(SurfaceMap m, int i) =>
            ((int)Math.Floor(m.Position[3 * i] / box), (int)Math.Floor(m.Position[3 * i + 1] / box), (int)Math.Floor(m.Position[3 * i + 2] / box));
        static int Step(SurfaceMap m, int most) => Math.Max(1, (int)Math.Round(Math.Sqrt((double)m.Triangle.Count(t => t >= 0) / most)));
        var step = Step(high, 40_000);
        var boxes = new Dictionary<(int, int, int), List<int>>();
        for (var y = 0; y < high.Height; y += step)
        {
            for (var x = 0; x < high.Width; x += step)
            {
                var i = y * high.Width + x;
                if (high.Triangle[i] < 0) continue;
                if (!boxes.TryGetValue(Box(high, i), out var list)) boxes[Box(high, i)] = list = new List<int>();
                list.Add(i);
            }
        }

        // of a large low texture too, only every few; the texels between take the nearest one's match
        var match = new int[low.Triangle.Length];
        Array.Fill(match, -1);
        var lowStep = Step(low, 40_000);
        for (var y = 0; y < low.Height; y++)
        {
            for (var x = 0; x < low.Width; x++)
            {
                var i = y * low.Width + x;
                if (low.Triangle[i] < 0) continue;
                var from = y / lowStep * lowStep * low.Width + x / lowStep * lowStep;
                match[i] = from != i && low.PieceOf[from] == low.PieceOf[i] ? match[from] : One(i);
            }
        }

        return match;

        int One(int i)
        {
            var (bx, by, bz) = Box(low, i);
            var c = lowColours[i];
            var best = double.MaxValue;
            var found = -1;
            for (var ring = 0; ring <= 3; ring++)
            {
                // a match further out than this ring can only win by being nearer in colour
                if (ring > 1 && best < (ring - 1) * box * (ring - 1) * box) break;
                for (var dx = -ring; dx <= ring; dx++)
                for (var dy = -ring; dy <= ring; dy++)
                for (var dz = -ring; dz <= ring; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz))) != ring) continue;
                    if (!boxes.TryGetValue((bx + dx, by + dy, bz + dz), out var list)) continue;
                    foreach (var h in list)
                    {
                        double px = low.Position[3 * i] - high.Position[3 * h], py = low.Position[3 * i + 1] - high.Position[3 * h + 1],
                            pz = low.Position[3 * i + 2] - high.Position[3 * h + 2];
                        var d = px * px + py * py + pz * pz;
                        if (d >= best || d > Reach * Reach) continue;
                        var o = highColours[h];
                        double l = 0.5 * (c.L - o.L), a = c.A - o.A, b = c.B - o.B;
                        var colour = l * l + a * a + b * b;
                        if (colour > MostColour * MostColour) continue;
                        d += colour / (ColourPerUnit * ColourPerUnit);
                        if (d < best) (best, found) = (d, h);
                    }
                }
            }

            return found;
        }
    }
}
