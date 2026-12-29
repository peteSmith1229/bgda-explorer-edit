using System.Collections.Generic;
using System.Linq;

namespace WorldExplorer;

/// <summary>
/// Which of the things seen at one point of the Level view a Ctrl+click selects.
///
/// <para>A trigger's box can fill a hall, with the monsters it is for standing in it. So an object seen through one is
/// picked before it, and the box before the floor or wall behind it. Ctrl+click on the same place again picks the next
/// of them, so all can be reached.</para>
/// </summary>
internal static class PickOrder
{
    /// <param name="seen">What is seen there, the nearest first: any number of see-through things, then at most one that isn't.</param>
    /// <param name="selected">The index in <paramref name="seen"/> of what is selected now, or -1.</param>
    /// <param name="again">True when the last Ctrl+click was at the same place.</param>
    /// <returns>The index in <paramref name="seen"/> of what to select, or -1 when nothing is there.</returns>
    public static int Next(IReadOnlyList<(bool SeeThrough, bool IsObject)> seen, int selected, bool again)
    {
        if (seen.Count == 0) return -1;
        var order = Enumerable.Range(0, seen.Count).OrderBy(i => !seen[i].SeeThrough && seen[i].IsObject ? 0 : 1).ToList();
        var at = again ? order.IndexOf(selected) : -1;
        return order[(at + 1) % order.Count];
    }
}
