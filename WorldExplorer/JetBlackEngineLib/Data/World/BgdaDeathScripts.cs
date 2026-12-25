using JetBlackEngineLib.Data.Dialogue;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// When the game runs a monster's <c>deathScript=</c> (its method at +0x9C, FUN_0010E070, on the EU executable; found with the docks quest, 24 December 2026).
/// <list type="bullet">
/// <item>Most classes call it once, from the routine that puts them in a state, as they begin to die.</item>
/// <item>A Thief calls it from his thinking (0x001CCEDC in FUN_001CC2E8), on every frame until his fall is over: over a hundred times. A count that each
/// thief took one off went from 85 to below 0 with the first one. No level of the game gives a Thief a deathScript, so it never shows there.</item>
/// <item>A Lizardman and a Bulette never call it.</item>
/// <item>A monster that lies dead in a level whose state is kept calls it again each time the level is entered (FUN_0011DA48).</item>
/// </list>
/// A script can't ask which monster called it, so a function several thieves share can't tell a second call for one from the first for the next.
/// </summary>
public static class BgdaDeathScripts
{
    public const string Property = "deathScript";

    /// <summary>The class that runs it on every frame of the fall.</summary>
    public const string EveryFrame = "Thief";

    /// <summary>The classes that never run it.</summary>
    public static readonly IReadOnlySet<string> Never = new HashSet<string>(StringComparer.Ordinal) { "Lizardman", "Bulette" };

    /// <summary>The parts of a deathScript that do harm when they run many times: all but setting and clearing a flag.</summary>
    private static List<DialogueAction> NotForRepeating(string value) =>
        value.Split(':').Select(DialogueAction.Parse).Where(a => a.Kind is not (DialogueActionKind.None or DialogueActionKind.SetFlag or DialogueActionKind.ClearFlag)).ToList();

    private static string? ValueOf(IReadOnlyList<string> properties) =>
        properties.Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith(Property + "=", StringComparison.Ordinal))?[(Property.Length + 1)..] is { Length: > 0 } value ? value : null;

    /// <summary>What the game makes of a monster's deathScript, for the object editor; null for an object without one or that isn't a monster.</summary>
    /// <returns>A line about it, and what is wrong with it (null when nothing is).</returns>
    public static (string Note, string? Problem)? Describe(string className, IReadOnlyList<string> properties)
    {
        if (ValueOf(properties) is not { } value || BgdaObjectClasses.Find(className)?.Kind != BgdaObjectKind.Monster) return null;
        if (Never.Contains(className))
            return ($"The game never runs the deathScript of a {className}.",
                "It does nothing here. To know when it is dead, give it a callName and use the Code view's Kill counter template.");
        const string again = " If the level's state is kept, it runs again whenever the heroes come back to the level with the body in it.";
        if (className != EveryFrame) return ("deathScript runs once, as it begins to die." + again, null);
        var harmful = NotForRepeating(value);
        const string every = "A Thief's deathScript runs on every frame of his fall, over a hundred times (every other monster's runs once).";
        return harmful.Count == 0
            ? (every + " Setting or clearing a flag that way does no harm.", null)
            : (every + again, "What it runs must do its work the first time only: a function of his own that remembers it has run. A script can't ask who called it, so " +
                              "one that several thieves share can't count them. The Code view's Kill counter template counts them by callName instead.");
    }

    /// <summary>What the level check says about the deathScripts of a level's objects.</summary>
    public static IEnumerable<BgdaLevelIssue> Check(IReadOnlyList<ObjectData> objects)
    {
        foreach (var o in objects.Where(o => Never.Contains(o.Name) && o.GetProperty(Property) is { Length: > 0 }))
        {
            var (x, y, z) = PlaceOf(o);
            yield return new BgdaLevelIssue(BgdaLevelIssueKind.Warning, "Script",
                $"{BgdaLevelCheck.Describe(o)} has {Property}={o.GetProperty(Property)}, but the game never runs the deathScript of a {o.Name}. Count it with the Kill counter template instead.",
                x, y, z);
        }

        var thieves = objects.Where(o => o.Name == EveryFrame && o.GetProperty(Property) is { Length: > 0 })
            .SelectMany(o => NotForRepeating(o.GetProperty(Property)!).Select(a => a.Text).Distinct().Select(text => (Object: o, Text: text)))
            .GroupBy(t => t.Text, StringComparer.Ordinal).ToList();
        const string every = "A thief runs his deathScript on every frame of his fall, over a hundred times";
        foreach (var shared in thieves.Where(g => g.Count() > 1))
        {
            var (x, y, z) = PlaceOf(shared.First().Object);
            yield return new BgdaLevelIssue(BgdaLevelIssueKind.Warning, "Script",
                $"{shared.Count()} thieves have {Property}={shared.Key}. {every}, and a script can't ask who called it, so \"{shared.Key}\" can't count them. Give each a " +
                "function of his own that does its work the first time only, or use the Kill counter template.", x, y, z);
        }

        var own = thieves.Where(g => g.Count() == 1).ToList();
        if (own.Count == 0) yield break;
        var first = PlaceOf(own[0].First().Object);
        yield return new BgdaLevelIssue(BgdaLevelIssueKind.Note, "Script",
            $"{(own.Count == 1 ? $"One thief has {Property}={own[0].Key}" : $"{own.Count} thieves have a {Property} of their own ({string.Join(", ", own.Take(3).Select(g => g.Key))}{(own.Count > 3 ? "..." : "")})")}. " +
            $"{every}, so {(own.Count == 1 ? "it" : "each")} must do its work the first time only.", first.X, first.Y, first.Z);
    }

    private static (double? X, double? Y, double? Z) PlaceOf(ObjectData o) => o.Floats.Length >= 3 ? (o.Floats[0], o.Floats[1], o.Floats[2]) : (null, null, null);
}
