using JetBlackEngineLib.Data.DataContainers;

namespace JetBlackEngineLib.Data.World;

/// <summary>What a talk template's callName names in the level (<see cref="BgdaTalking.Find"/>).</summary>
public enum BgdaTalkTargetKind
{
    /// <summary>The level's objects weren't at hand, so nothing could be looked up.</summary>
    Unknown,

    /// <summary>No object has the callName.</summary>
    Missing,

    /// <summary>No object has the callName, but it's the name of a class objects in the level have.</summary>
    ClassName,

    /// <summary>An object has the callName in other capitals only (the game matches callNames exactly).</summary>
    OtherCapitals,

    /// <summary>A talking character: the heroes can talk to it by itself.</summary>
    Character,

    /// <summary>Anything else (a UserParamProp's model, a chest, a monster): it needs a PushTrigger to be talked to.</summary>
    Prop,
}

/// <summary>What <see cref="BgdaTalking.Find"/> found, and what to tell the person.</summary>
/// <param name="Object">The object with the callName (Character and Prop), or null.</param>
/// <param name="Advice">A sentence for the person, or "" when there is nothing to say.</param>
public sealed record BgdaTalkTarget(BgdaTalkTargetKind Kind, ObjectData? Object, string Advice);

/// <summary>
/// Who the heroes can talk to, and how to make a model they can't talk to talk all the same.
/// </summary>
/// <remarks>
/// From the PAL executable (SLES_506.72):
/// <list type="bullet">
/// <item>The talking characters' base constructor FUN_001EE858 (and the model-less <c>NPC</c>, FUN_001EF820) are the only
/// code that reads <c>dialogName</c>/<c>dialogNameu</c>; without either they clear the object's prompt flag (0x40). Their
/// prompt (FUN_001EF2A8) shows GTEXT <c>TalkTo</c> + the name; their use (FUN_001EF118) queues <c>dialogScript</c> as a
/// task (FUN_00189F28).</item>
/// <item>The object factory (FUN_00121648) builds 25 classes on those two (<see cref="TalkingClasses"/>).</item>
/// <item>Five bosses read <c>dialogScript</c> in their own poke handler (vtable +0x1C), so a trigger zone (<c>t=*name</c>)
/// starts their talk (<see cref="PokedTalkers"/>). Nothing else reads either property.</item>
/// <item>A <c>UserParamProp</c>'s use (FUN_0012B628) runs its <c>action=</c>s and then deletes the prop (the way
/// pickups vanish), so a prop can't carry its own talk prompt. A <c>PushTrigger</c> (FUN_00187588) runs its actions
/// and stays: one in front of the prop, with <c>message=</c> for the prompt and <c>action=</c> naming a script
/// function that runs <c>callScript("talk_script", 1)</c>, starts the talk as a character's use does. Tried in the
/// Tavern with a seated patron on 18 December 2026.</item>
/// </list>
/// </remarks>
public static class BgdaTalking
{
    /// <summary>The classes the heroes can talk to by themselves: built on the talking characters' base.</summary>
    public static readonly IReadOnlySet<string> TalkingClasses = new HashSet<string>(StringComparer.Ordinal)
    {
        "Bartender", "Bartley", "Branoch", "Brogan", "CaravanGuard", "DeadDwarf", "Drunk", "Ethon", "Fayed", "Garik",
        "Hoochie", "Keledon", "Kolgrim", "Lecher", "NPC", "NPCGuard1", "NPCGuard2", "Peyton", "ShopKeep", "Sleyvas",
        "Thief1", "Thief2", "Thief3", "Torrgeir", "Uncle",
    };

    /// <summary>Bosses whose <c>dialogScript</c> runs when something pokes them (a trigger zone's <c>t=*name</c>).</summary>
    public static readonly IReadOnlySet<string> PokedTalkers = new HashSet<string>(StringComparer.Ordinal)
    {
        "Beholder", "Eldrith", "Karne", "Lilivarra", "Sessth",
    };

    /// <summary>How far in front of a talking prop its PushTrigger goes, in world units.</summary>
    public const float TriggerDistance = 25f;

    /// <summary>The text key a talking prop's prompt uses unless told otherwise: GTEXT's "Talk to".</summary>
    public const string DefaultPromptKey = "TalkTo";

    /// <summary>True when the heroes can talk to an object of this class by itself.</summary>
    public static bool CanTalk(string className) => TalkingClasses.Contains(className);

    /// <summary>True when the game reads <c>dialogName</c>/<c>dialogNameu</c> for this class.</summary>
    public static bool ReadsDialogName(string className) => TalkingClasses.Contains(className);

    /// <summary>True when the game reads <c>dialogScript</c> for this class.</summary>
    public static bool ReadsDialogScript(string className) =>
        TalkingClasses.Contains(className) || PokedTalkers.Contains(className);

    /// <summary>
    /// The point <paramref name="distance"/> units in front of an object, as the game reckons front: a facing of
    /// 0 looks along +x and 16384 (a quarter of 65536) along +y; the stock Tavern's seated characters face -16384.
    /// </summary>
    public static (float X, float Y) InFront(ObjectData o, float distance)
    {
        var angle = o.I6 * (Math.PI * 2 / 65536);
        return ((float)(o.Floats[0] + Math.Cos(angle) * distance), (float)(o.Floats[1] + Math.Sin(angle) * distance));
    }

    /// <summary>
    /// The PushTrigger that lets the heroes talk to <paramref name="prop"/>: <see cref="TriggerDistance"/> in front of it,
    /// at its height, showing <paramref name="promptKey"/> and running <paramref name="talkFunction"/> when used.
    /// </summary>
    public static ObjectData TriggerFor(ObjectData prop, string promptKey, string talkFunction)
    {
        var (x, y) = InFront(prop, TriggerDistance);
        var z = prop.Floats.Length > 2 ? prop.Floats[2] : 0f;
        return new ObjectData("PushTrigger", prop.I6, new[] { x, y, z },
            new List<string> { $"message={promptKey}", $"action={talkFunction}" });
    }

    /// <summary>A PushTrigger of the level that already runs <paramref name="talkFunction"/>, or null.</summary>
    public static ObjectData? ExistingTrigger(IEnumerable<ObjectData> objects, string talkFunction) =>
        objects.FirstOrDefault(o => o.Name == "PushTrigger" &&
                                    o.Properties.Any(p => p == $"action={talkFunction}"));

    /// <summary>What <paramref name="callName"/> names among the level's objects (null: they aren't at hand).</summary>
    /// <param name="forProp">The question comes from the Talking prop template (else the Talking character one).</param>
    public static BgdaTalkTarget Find(IReadOnlyList<ObjectData>? objects, string callName, bool forProp)
    {
        if (objects == null) return new BgdaTalkTarget(BgdaTalkTargetKind.Unknown, null, "");

        var named = objects.FirstOrDefault(o => o.GetProperty("callName") == callName);
        if (named == null)
        {
            var other = objects.FirstOrDefault(o =>
                string.Equals(o.GetProperty("callName"), callName, StringComparison.OrdinalIgnoreCase));
            if (other != null)
            {
                return new BgdaTalkTarget(BgdaTalkTargetKind.OtherCapitals, other,
                    $"No object has callName={callName}, but {BgdaLevelCheck.Describe(other)} has callName=" +
                    $"{other.GetProperty("callName")}: the game matches callNames exactly, capitals too.");
            }

            if (objects.Any(o => o.Name == callName) || (BgdaObjectClasses.Find(callName) ?? BgdaAddedClasses.Find(callName)) != null)
            {
                return new BgdaTalkTarget(BgdaTalkTargetKind.ClassName, null,
                    $"No object has callName={callName}: {callName} is a class. A callName is the name in an " +
                    $"object's callName= property (callName=Patron, say): give the {(forProp ? "prop" : "character")} " +
                    "one in the Level view and use that here.");
            }

            return new BgdaTalkTarget(BgdaTalkTargetKind.Missing, null,
                $"No object in this level has callName={callName} yet: give it to the " +
                $"{(forProp ? "prop" : "character")} in the Level view.");
        }

        if (CanTalk(named.Name))
        {
            return new BgdaTalkTarget(BgdaTalkTargetKind.Character, named, forProp
                ? $"{BgdaLevelCheck.Describe(named)} is a character the heroes can talk to by itself: the Talking " +
                  $"character template is enough (give it dialogName={callName} and dialogScript=<the talk script>)."
                : "");
        }

        return new BgdaTalkTarget(BgdaTalkTargetKind.Prop, named, forProp
            ? ""
            : $"{BgdaLevelCheck.Describe(named)} is a {named.Name}, which the heroes can't talk to by itself (only " +
              "characters read dialogName and dialogScript): use the Talking prop template instead.");
    }
}

/// <summary>A level archive's objects (objects.ob), read and added to as they will be saved.</summary>
public static class BgdaLevelObjects
{
    public const string EntryName = "objects.ob";

    /// <summary>The archive's objects as they will be saved (pending edits included), or null when it has none.</summary>
    public static List<ObjectData>? Read(LmpFile archive)
    {
        var bytes = archive.GetEntryBytes(EntryName);
        return bytes == null || bytes.Length < 8 ? null : ObDecoder.Decode(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Adds <paramref name="objects"/> at the end of the archive's objects.ob (a pending edit, saved with the GOB).
    /// False when the archive has no objects.ob.
    /// </summary>
    public static bool Append(LmpFile archive, IReadOnlyList<ObjectData> objects)
    {
        var bytes = archive.GetEntryBytes(EntryName);
        if (bytes == null || bytes.Length < 8) return false;
        var all = ObDecoder.Decode(bytes, 0, bytes.Length);
        all.AddRange(objects);
        // The i16 at +2 is kept as it is: the decoder skips it and the editor never changes it.
        archive.ReplaceEntry(EntryName, ObEncoder.Encode(all, BitConverter.ToInt16(bytes, 2)));
        return true;
    }
}
