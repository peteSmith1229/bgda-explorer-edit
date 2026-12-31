using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.Scripting;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Monsters placed with <c>wait=</c> (or <c>hide=</c>), and what wakes them (the EU executable; found with two bugbears Pete added to SEWER1 that never
/// fought, and did once they were in bugbear.cut's cast, 29 December 2026).
/// <list type="bullet">
/// <item>The creature constructor (FUN_0010D2F0) keeps C's atoi of <c>wait=</c> in a byte (+0x172), or 3 when atoi of <c>hide=</c> isn't 0. While the
/// byte isn't 0 the creature looks for no one to fight (FUN_001182C0) and pays no heed to being hit (FUN_00129540). An ordinary monster's poke does
/// nothing; Sessth, Karne, Eldrith, Lilivarra and the Beholder clear the byte when poked (<see cref="BgdaTalking.PokedTalkers"/>).</item>
/// <item>A cutscene, as it starts (FUN_00158848), takes an object for each member of its cast not made for it: of those not already taken, the
/// nearest whose x and y are within <see cref="CastReach"/> units of the member's place. In sewer1 only, an object that isn't a creature must also be
/// of the member's class (its name without leading digits); creatures go by place alone. A creature taken gets 1 in the byte.</item>
/// <item>Every other creature whose byte is 0 gets 2 for the cutscene (FUN_0011D9A0); with the cutscene's flag 8, every creature whose byte isn't 1
/// gets 2 (0x00157CA8).</item>
/// <item>When it ends (FUN_001581F0) the members taken get 0, and then every creature with 2 gets 0 (0x001292E8, or 0x00157CE8 with flag 8).</item>
/// <item>A conversation does the same without a cast: startDialog (FUN_001880A0) gives 2 to every creature whose byte is 0, and as its last box closes
/// (0x001888EC) every creature with 2 gets 0. Seen in THIEVES2 as Karne talked: a giant rat without <c>wait=</c> had 2 (31 December 2026).</item>
/// </list>
/// So <c>wait=1</c> wakes only by being in a cutscene's cast at its place; <c>wait=2</c> wakes at the end of any cutscene or conversation; anything
/// else, and <c>hide=</c>, by being in a cast or at the end of a cutscene with flag 8. In the game's own levels each waiting monster is woken one of these ways,
/// but for the five bosses that are poked and a Thief in CSEWER1 that nothing wakes. Only the level archive's cutscenes are looked at, and whether
/// anything plays them isn't, nor whether anything starts the conversations of a level script that has some.
/// </summary>
public static class BgdaWaitingMonsters
{
    /// <summary>How near, in x and y, an object must be to a cast member's place for the cutscene to take it (the game wants it strictly nearer).</summary>
    public const float CastReach = 12f;

    /// <summary>The level whose cutscenes take an object that isn't a creature only when it is of the cast member's class.</summary>
    public const string ClassCastLevel = "sewer1";

    /// <summary>A cutscene's header flag that holds every creature but those with 1 in the byte for the scene, and wakes them after it.</summary>
    public const int HoldAllFlag = 8;

    /// <summary>How far off the nearest cast member is still named, when none takes the monster.</summary>
    private const float NearbyCast = 300f;

    /// <summary>What a creature keeps in its waiting byte for its properties: 0 when it doesn't wait.</summary>
    public static int Wait(ObjectData o)
    {
        if (IsHidden(o)) return 3;
        return o.GetProperty("wait") is { } wait ? unchecked((sbyte)LevelObjects.Atoi(wait)) : 0;
    }

    private static bool IsHidden(ObjectData o) => o.GetProperty("hide") is { } hide && LevelObjects.Atoi(hide) != 0;

    /// <summary>A class the base creature constructor makes: monsters, harmless animals and characters.</summary>
    public static bool IsCreature(string className) =>
        BgdaObjectClasses.Find(className)?.Kind is BgdaObjectKind.Monster or BgdaObjectKind.Ambient or BgdaObjectKind.Npc;

    /// <summary>An object the game makes and puts in the world, where a cutscene can take it.</summary>
    private static bool InWorld(ObjectData o) =>
        o.Floats.Length >= 3 && (BgdaObjectClasses.Find(o.Name) ?? BgdaAddedClasses.Find(o.Name))?.Kind is { } kind && kind is not (BgdaObjectKind.PlayerStart or BgdaObjectKind.Light);

    /// <summary>
    /// The level object each cast member takes when the cutscene starts, in cast order: null for a member that takes none, or is made for the cutscene.
    /// </summary>
    public static IReadOnlyList<ObjectData?> Takes(EditableCutscene cutscene, IReadOnlyList<ObjectData> objects, string levelName)
    {
        var byClass = string.Equals(levelName, ClassCastLevel, StringComparison.OrdinalIgnoreCase);
        var taken = new HashSet<ObjectData>(ReferenceEqualityComparer.Instance);
        var result = new List<ObjectData?>();
        foreach (var member in cutscene.Cast)
        {
            ObjectData? best = null;
            if (!member.IsCreated)
            {
                var nearest = CastReach;
                foreach (var o in objects)
                {
                    if (!InWorld(o) || taken.Contains(o)) continue;
                    if (byClass && !IsCreature(o.Name) && o.Name.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') != member.Name) continue;
                    var distance = Distance(o, member);
                    if (!(distance < nearest)) continue;
                    nearest = distance;
                    best = o;
                }

                if (best != null) taken.Add(best);
            }

            result.Add(best);
        }

        return result;
    }

    private static float Distance(ObjectData o, CutsceneActor member)
    {
        var dx = member.X - o.Floats[0];
        var dy = member.Y - o.Floats[1];
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Whether the level script starts any conversation: the end of one wakes <c>wait=2</c>.</summary>
    private static bool HasConversation(BgdaLevelCheckInput input) =>
        input.Entry("script.scr") is { Length: > 0 } bytes && ScriptImage.TryRead(bytes, out var script, out _) &&
        script!.Externals.Contains("startDialog");

    /// <summary>Waiting monsters nothing in the level wakes: a warning for each (a note for <c>hide=</c>, which the game's own CSEWER1 has).</summary>
    public static IEnumerable<BgdaLevelIssue> Check(BgdaLevelCheckInput input)
    {
        var waiting = input.Objects.Where(o => o.Floats.Length >= 3 && BgdaObjectClasses.Find(o.Name)?.Kind == BgdaObjectKind.Monster &&
                                               !BgdaTalking.PokedTalkers.Contains(o.Name) && Wait(o) != 0).ToList();
        if (waiting.Count == 0) yield break;

        var cutscenes = new List<(string Name, EditableCutscene Cutscene, IReadOnlyList<ObjectData?> Takes)>();
        foreach (var entry in input.EntryNames.Where(n => n.EndsWith(".cut", StringComparison.OrdinalIgnoreCase)))
        {
            if (input.Entry(entry) is not { Length: > 0 } bytes || !EditableCutscene.TryLoad(bytes, out var cutscene, out _)) continue;
            cutscenes.Add((entry, cutscene, Takes(cutscene, input.Objects, input.LevelName)));
        }

        var conversation = HasConversation(input);
        foreach (var o in waiting)
        {
            var wait = Wait(o);
            if (wait == 2 && (conversation || cutscenes.Count > 0)) continue;
            if (cutscenes.Any(c => (wait != 1 && (c.Cutscene.Flags & HoldAllFlag) != 0) || c.Takes.Any(t => ReferenceEquals(t, o)))) continue;

            var hidden = IsHidden(o);
            var key = hidden ? "hide" : "wait";
            var name = BgdaLevelCheck.Describe(o);
            string text;
            if (cutscenes.Count == 0)
            {
                text = wait == 2
                    ? $"{name} has wait=2, but the level has no cutscene or conversation whose end would wake it, so it never fights. Take wait= off."
                    : $"{name} has {key}={o.GetProperty(key)}, but the level has no cutscene to wake it, so it never fights. " +
                      (conversation && !hidden
                          ? "Make it wait=2, which wakes at the end of the first conversation, or take wait= off."
                          : $"Take {key}= off.");
            }
            else
            {
                text = $"{name} has {key}={o.GetProperty(key)}, but no cutscene's cast takes it (a member within {CastReach:0} units of it), so nothing " +
                       $"wakes it and it never fights.{Nearest(o, cutscenes)} Add it to a cutscene's cast at its place (Cutscene view: copy a cast " +
                       $"row, then set the copy's X, Y and Z to {o.Floats[0]:0}, {o.Floats[1]:0}, {o.Floats[2]:0}), " +
                       (hidden ? "or take hide= off." : "make it wait=2 (it then wakes at the end of any cutscene or conversation), or take wait= off.");
            }

            yield return new BgdaLevelIssue(hidden ? BgdaLevelIssueKind.Note : BgdaLevelIssueKind.Warning, "Cutscenes", text,
                o.Floats[0], o.Floats[1], o.Floats[2]);
        }
    }

    /// <summary>" The nearest cast member is …", for the one nearest the monster, when one is near.</summary>
    private static string Nearest(ObjectData o, List<(string Name, EditableCutscene Cutscene, IReadOnlyList<ObjectData?> Takes)> cutscenes)
    {
        var members = cutscenes.SelectMany(c => c.Cutscene.Cast.Where(m => !m.IsCreated).Select(m => (c.Name, Member: m, Took: c.Takes[m.Index]))).ToList();
        if (members.Count == 0) return "";
        var (cut, member, took) = members.MinBy(m => Distance(o, m.Member));
        var distance = Distance(o, member);
        var at = $"{cut}'s {member.Name} at {member.X:0}, {member.Y:0}";
        if (distance < CastReach && took != null)
            return $" {at} is {distance:0} units from it, but takes {BgdaLevelCheck.Describe(took)}, which is nearer.";
        return distance <= NearbyCast ? $" The nearest cast member is {at}, {distance:0} units away." : "";
    }
}
