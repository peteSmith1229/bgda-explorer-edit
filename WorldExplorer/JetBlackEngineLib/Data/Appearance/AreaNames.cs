// What to call a character's colour areas (AreaFinder): guesses from where they are and what colour they have.
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Appearance;

internal static class AreaNames
{
    /// <summary>
    /// "Skin", "Hair or hat", "Dark blue (arms)", "Brown (upper body, legs)"; two areas that would have the same name are numbered.
    /// </summary>
    /// <param name="mean">Per area: its average colour.</param>
    /// <param name="places">Per area: how much of it is in each <see cref="BodyPlace"/>.</param>
    /// <param name="skin">The skin's area, or -1.</param>
    /// <param name="hair">The area that covers most of the scalp, or -1.</param>
    public static IReadOnlyList<string> Name(IReadOnlyList<Lab> mean, IReadOnlyList<double[]> places, int skin, int hair)
    {
        var names = mean.Select((c, k) =>
        {
            if (k == skin) return "Skin";
            if (k == hair) return "Hair or hat";
            var total = places[k].Sum();
            var where = Enumerable.Range(1, 5).Where(p => places[k][p] > 0.22 * total).OrderByDescending(p => places[k][p])
                .Select(p => PlaceName((BodyPlace)p)).ToList();
            return ColourName(c) + (where.Count is 0 or > 3 ? "" : $" ({string.Join(", ", where)})");
        }).ToList();
        foreach (var same in names.Select((n, k) => (n, k)).GroupBy(p => p.n).Where(g => g.Count() > 1).ToList())
        {
            var i = 0;
            foreach (var (name, k) in same) names[k] = name.Contains(" (") ? name.Replace(" (", $" {++i} (") : $"{name} {++i}";
        }

        return names;
    }

    private static string PlaceName(BodyPlace place) => place switch
    {
        BodyPlace.Head => "head",
        BodyPlace.Torso => "upper body",
        BodyPlace.Arms => "arms",
        BodyPlace.Legs => "legs",
        BodyPlace.Feet => "feet",
        _ => ""
    };

    /// <summary>An everyday name for a colour, such as "Dark brown" or "Teal".</summary>
    public static string ColourName(Lab c)
    {
        // how strong the hue looks, whatever the light on it
        var strength = c.Chroma * 68 / (c.L + 24);
        if (c.L < 7 || c.L < 11 && strength < 14) return "Black";
        if (strength < 7) return c.L < 25 ? "Dark grey" : c.L < 65 ? "Grey" : c.L < 85 ? "Pale grey" : "White";
        var hue = c.Hue switch
        {
            < 32 => c.L > 52 ? "pink" : strength > 34 ? "red" : "maroon",
            < 50 => strength > 52 ? "red" : c.L > 66 ? "peach" : strength < 14 ? "grey-brown" : "brown",
            < 78 => strength > 58 && c.L > 45 ? "orange" : c.L > 66 ? "tan" : strength < 14 ? "grey-brown" : "brown",
            < 105 => strength > 48 ? c.L > 70 ? "yellow" : "gold" : c.L > 66 ? "cream" : "olive",
            < 172 => strength < 12 ? "grey-green" : "green",
            < 225 => "teal",
            < 298 => strength < 12 ? "grey-blue" : "blue",
            < 335 => "purple",
            _ => c.L > 52 ? "pink" : "maroon"
        };
        return c.L < 25 ? "Dark " + hue : c.L > 78 && hue is not ("cream" or "tan" or "peach" or "yellow") ? "Pale " + hue
            : char.ToUpperInvariant(hue[0]) + hue[1..];
    }
}
