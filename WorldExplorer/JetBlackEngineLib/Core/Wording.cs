using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Core;

/// <summary>Puts things that are named in a sentence.</summary>
public static class Wording
{
    /// <summary>"a", "a and b", "a, b and c"; with more than <paramref name="most"/> of them, "a, b and 3 others".</summary>
    public static string List(IReadOnlyList<string> names, int most = int.MaxValue)
    {
        if (names.Count <= 1) return names.Count == 0 ? "" : names[0];
        if (names.Count > most) return string.Join(", ", names.Take(most)) + $" and {names.Count - most} {(names.Count - most == 1 ? "other" : "others")}";
        return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }
}
