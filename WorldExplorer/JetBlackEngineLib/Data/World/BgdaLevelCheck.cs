using JetBlackEngineLib.Core;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Scripting;

namespace JetBlackEngineLib.Data.World;

/// <summary>How much a <see cref="BgdaLevelIssue"/> matters.</summary>
public enum BgdaLevelIssueKind
{
    /// <summary>Something the game can't do (a missing function, file or archive).</summary>
    Problem,

    /// <summary>Something that is probably a mistake.</summary>
    Warning,

    /// <summary>Worth knowing.</summary>
    Note,
}

/// <summary>One finding of <see cref="BgdaLevelCheck"/>, with where in the level it is when it has a place.</summary>
public sealed record BgdaLevelIssue(BgdaLevelIssueKind Kind, string Topic, string Text, double? X = null, double? Y = null,
    double? Z = null)
{
    public bool HasPlace => X != null && Y != null;
}

/// <summary>What <see cref="BgdaLevelCheck.Run"/> looks at.</summary>
public sealed class BgdaLevelCheckInput
{
    /// <summary>The level's name (its archive's, e.g. "tavern").</summary>
    public string LevelName { get; init; } = "";

    /// <summary>The version of the game the level is for.</summary>
    public BgdaVersion Version { get; init; } = BgdaVersion.Eu;

    public IReadOnlyList<ObjectData> Objects { get; init; } = Array.Empty<ObjectData>();

    /// <summary>The level archive's entries as they will be saved.</summary>
    public IReadOnlyList<string> EntryNames { get; init; } = Array.Empty<string>();

    /// <summary>An entry's bytes, or null.</summary>
    public Func<string, byte[]?> Entry { get; init; } = _ => null;

    /// <summary>True when the level's text or GTEXT has a key; null when the text isn't at hand (keys aren't checked).</summary>
    public Func<string, bool>? TextExists { get; init; }

    /// <summary>
    /// The text of a key in a language (0 English ... 4 Spanish) as the level or GTEXT has it, to see whether prompts fit their line; null when the
    /// text isn't at hand (they aren't measured).
    /// </summary>
    public Func<string, int, string?>? Text { get; init; }

    /// <summary>The archives in the level's GOB.</summary>
    public IReadOnlyCollection<string> GobArchives { get; init; } = Array.Empty<string>();

    /// <summary>What is in an archive of the level's GOB, or null when the GOB doesn't have it.</summary>
    public Func<string, IReadOnlyCollection<string>?> GobArchiveEntries { get; init; } = _ => null;

    /// <summary>What is in an archive of the game's data folder (CAT.LMP), or null when it isn't there: archives aren't compared with the disc's.</summary>
    public Func<string, IReadOnlyCollection<string>?> DiscArchiveEntries { get; init; } = _ => null;

    /// <summary>The level names there are (the GOBs in the game's data folder); null: levels aren't checked.</summary>
    public IReadOnlyCollection<string>? Levels { get; init; }

    /// <summary>Every entry of every archive in the GOB (cutscenes are found in any of them); null: <see cref="EntryNames"/>.</summary>
    public IReadOnlyCollection<string>? GobEntryNames { get; init; }

    /// <summary>Where the heroes can go, for out-of-reach objects and pits; null to skip those.</summary>
    public BgdaCollisionReach? Reach { get; init; }

    /// <summary>
    /// The story flags the executable adds after the game's 115 (More story flags; empty when it adds none); null when there is no
    /// executable to say, and only the game's own are known.
    /// </summary>
    public IReadOnlyCollection<string>? AddedFlags { get; init; }
}

/// <summary>
/// Checks a Dark Alliance level for what would go wrong in the game: script functions, dialogue files, cutscenes,
/// levels, text keys, story flags and callNames that objects, dialogue trees and the level script name but the level
/// doesn't have; archives the game can't load, and ones in the GOB with less in them than their characters may need; more callNames than the game keeps; prompts too long for their line
/// (<see cref="BgdaPrompts"/>); deathScripts that run too often or never (<see cref="BgdaDeathScripts"/>); waiting monsters
/// that no cutscene wakes (<see cref="BgdaWaitingMonsters"/>); and, from the collision,
/// objects the heroes can't get to and pits they can't get out of.
/// </summary>
public static class BgdaLevelCheck
{
    /// <summary>The objects with a callName the game keeps in its table.</summary>
    public const int MaxCallNames = 64;

    /// <summary>Object properties whose value is a function of the level script (a:b names two).</summary>
    private static readonly string[] FunctionProperties = { "dialogScript", "deathScript" };

    /// <summary>The properties that make an object talk: read only for the classes <see cref="BgdaTalking"/> names.</summary>
    private static readonly string[] TalkProperties = { "dialogName", "dialogNameu", "dialogScript" };

    /// <summary>Object properties whose value is a command (DialogueAction syntax).</summary>
    private static readonly string[] CommandProperties = { "action", "key", "exclamationSc" };

    /// <summary>Script natives whose first argument (two for these) is a text key.</summary>
    private static readonly Dictionary<string, int> TextKeyNatives = new(StringComparer.Ordinal)
        { ["addQuest"] = 2, ["removeQuest"] = 1, ["addHelpMessage"] = 2, ["setInfo"] = 1 };

    private static readonly HashSet<string> FlagNatives = new(StringComparer.Ordinal) { "getv", "setv", "addv" };

    /// <summary>Script natives and the argument that names an object by its callName.</summary>
    private static readonly Dictionary<string, int> CallNameNatives = new(StringComparer.Ordinal)
        { ["startDialog"] = 0, ["setTalkTarget"] = 0, ["loadMonsterSlot"] = 1, ["loadSlotMulti"] = 1 };

    /// <summary>Classes whose place matters to the heroes: they talk to them, pick them up or use them.</summary>
    private static readonly HashSet<string> ReachClasses = new(StringComparer.Ordinal)
    {
        "ItemProp", "Gold", "SaveCrystal", "PushTrigger", "Chest", "Chest2", "Chest3", "IceChest", "OxChest",
    };

    public static List<BgdaLevelIssue> Run(BgdaLevelCheckInput input)
    {
        var issues = new List<BgdaLevelIssue>();
        var added = input.AddedFlags;
        var lostOnLoad = new List<string>();
        var levels = input.Levels == null ? null : new HashSet<string>(input.Levels, StringComparer.OrdinalIgnoreCase);
        var entries = new HashSet<string>(input.EntryNames, StringComparer.OrdinalIgnoreCase);
        var gobEntries = new HashSet<string>(input.GobEntryNames ?? input.EntryNames, StringComparer.OrdinalIgnoreCase);
        var callNames = new HashSet<string>(input.Objects.Select(o => o.GetProperty("callName")).OfType<string>(),
            StringComparer.OrdinalIgnoreCase);
        // A conversation's speaker is found by callName or by the name it shows.
        var speakers = new HashSet<string>(callNames.Concat(input.Objects
            .SelectMany(o => new[] { o.GetProperty("dialogName"), o.GetProperty("dialogNameu") }).OfType<string>()),
            StringComparer.OrdinalIgnoreCase);

        // The level script's functions (none when it is empty).
        var functions = new HashSet<string>(StringComparer.Ordinal);
        EditableScript? script = null;
        var scr = input.EntryNames.FirstOrDefault(n => n.EndsWith(".scr", StringComparison.OrdinalIgnoreCase));
        if (scr != null && input.Entry(scr) is { Length: > 0 } scrBytes)
        {
            if (EditableScript.TryLoad(scrBytes, out var loaded, out var error))
            {
                script = loaded;
                foreach (var f in loaded.Functions) functions.Add(f);
            }
            else
            {
                issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Problem, "Script", $"{scr} can't be read: {error}"));
            }
        }

        string ScriptName() => scr ?? "the level script";

        // What only the other version of the game has, or drops: a level brought over from its disc.
        if (script != null && BgdaDisc.ScriptProblem(script, input.Version) is { } foreign)
            issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Problem, "Script", foreign));

        foreach (var entry in input.EntryNames)
        {
            if (ScriptSource.VersionOf(entry) is not { } made || made == input.Version) continue;
            issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Note, "Script",
                $"{entry}, the source of the level's compiled code, has the name for the {(made == BgdaVersion.Us ? "US" : "EU")} game, so the " +
                $"{(input.Version == BgdaVersion.Us ? "US" : "EU")} game keeps it in memory. Compiling the code again renames it."));
        }

        // A command, as the game's evaluator reads it (objects' action=, key=, exclamationSc=; replies; callScript).
        void Command(string text, string where, (double X, double Y, double Z)? at, bool condition, bool inDialogue = false)
        {
            foreach (var part in text.Split(':'))
            {
                var action = DialogueAction.Parse(part);
                switch (action.Kind)
                {
                    case DialogueActionKind.Function when !functions.Contains(action.Name):
                        // In a conversation the line may only be reached in another level that shares the tree.
                        Add(inDialogue ? BgdaLevelIssueKind.Warning : BgdaLevelIssueKind.Problem, "Script",
                            $"{where} runs \"{action.Name}\", but {ScriptName()} has no function of that name" +
                            (condition ? ", so the condition is never true" : ", so it does nothing") +
                            (inDialogue ? " if the conversation gets there in this level." : "."), at);
                        break;
                    case DialogueActionKind.SetFlag or DialogueActionKind.ClearFlag or DialogueActionKind.FlagIsSet
                        or DialogueActionKind.FlagIsClear when !StoryFlags.IsFlag(action.Name, added):
                        Add(BgdaLevelIssueKind.Warning, "Flags",
                            $"{where} uses the flag \"{action.Name}\", which {StoryFlags.WhyNoFlag(action.Name, added)}", at);
                        break;
                    case DialogueActionKind.FlagIsSet or DialogueActionKind.FlagIsClear when action.Name == StoryFlags.LostOnLoad:
                        LostOnLoad(where);
                        break;
                    case DialogueActionKind.ChangeLevel when levels != null && !levels.Contains(action.Name):
                        Add(BgdaLevelIssueKind.Problem, "Levels", $"{where} goes to the level \"{action.Name}\", which the game doesn't have.", at);
                        break;
                    case DialogueActionKind.Cutscene when !gobEntries.Contains(action.Name + ".cut"):
                        Add(BgdaLevelIssueKind.Problem, "Cutscenes",
                            $"{where} plays the cutscene \"{action.Name}\", but the GOB has no {action.Name}.cut.", at);
                        break;
                    case DialogueActionKind.SwitchOn or DialogueActionKind.SwitchOff when !callNames.Contains(action.Name):
                        Add(BgdaLevelIssueKind.Warning, "Objects",
                            $"{where} switches the objects called \"{action.Name}\" {(action.Kind == DialogueActionKind.SwitchOn ? "on" : "off")}, but no object has callName={action.Name}.", at);
                        break;
                    case DialogueActionKind.Message:
                        Key(action.Name, $"{where}'s message title", at);
                        Key(action.Message, $"{where}'s message", at);
                        break;
                }
            }
        }

        void Key(string key, string where, (double X, double Y, double Z)? at)
        {
            if (input.TextExists == null || key.Length == 0 || key == "autolink" || input.TextExists(key)) return;
            Add(BgdaLevelIssueKind.Warning, "Text",
                $"{where} is the text \"{key}\", which isn't in the level's text or GTEXT, so the game shows NF:{key}.", at);
        }

        void Add(BgdaLevelIssueKind kind, string topic, string text, (double X, double Y, double Z)? at) =>
            issues.Add(new BgdaLevelIssue(kind, topic, text, at?.X, at?.Y, at?.Z));

        // A place that reads karneDead: one note for all of them, at the end.
        void LostOnLoad(string where)
        {
            if (!lostOnLoad.Contains(where)) lostOnLoad.Add(where);
        }

        // ── Objects ─────────────────────────────────────────────────────────────────────────────────
        var starts = 0;
        foreach (var o in input.Objects)
        {
            if (o.Floats.Length < 3) continue;
            var name = Describe(o);
            (double, double, double)? at = (o.Floats[0], o.Floats[1], o.Floats[2]);
            if (!IsLevelLight(o.Name) && !LevelObjects.IsPlace(o.Floats[0], o.Floats[1], o.Floats[2]))
            {
                at = null;
                Add(BgdaLevelIssueKind.Warning, "Objects", FormattableString.Invariant(
                    $"{name} stands far outside the level, at {o.Floats[0]:G3}, {o.Floats[1]:G3}, {o.Floats[2]:G3}: its position is probably damaged. ") +
                    "The Level view has a note that selects it.", at);
            }

            if (o.Name == "Player1")
            {
                starts++;
                if (o.GetProperty("from") is { Length: > 0 } from && levels != null && !levels.Contains(from))
                    Add(BgdaLevelIssueKind.Warning, "Levels", $"{name} is for coming from \"{from}\", which the game doesn't have.", at);
            }

            var cls = BgdaObjectClasses.Find(o.Name) ?? BgdaAddedClasses.Find(o.Name);
            if (cls == null && !IsLevelLight(o.Name) && !StockNames.Contains(o.Name))
            {
                Add(BgdaLevelIssueKind.Warning, "Objects",
                    $"{name}: the game makes nothing of the class \"{o.Name}\" (class names are exact, capitals too).", at);
            }

            // dialogScript=a:b (and deathScript) run commands: functions, and =cutscene and the like.
            foreach (var property in FunctionProperties.Concat(CommandProperties))
            {
                if (o.GetProperty(property) is { Length: > 0 } value)
                    Command(value, $"{name}'s {property}=", at, property is "key" or "exclamationSc");
            }

            // Only the talking characters read dialogName and dialogScript (and a few bosses dialogScript, when poked).
            var talkProperties = TalkProperties.Where(p => o.GetProperty(p) != null).ToList();
            if (cls != null && talkProperties.Count > 0 && !BgdaTalking.ReadsDialogScript(o.Name))
            {
                Add(BgdaLevelIssueKind.Warning, "Objects",
                    $"{name} has {string.Join(" and ", talkProperties.Select(p => p + "="))}, but the heroes can't talk to a " +
                    $"{o.Name}: only characters read {(talkProperties.Count == 1 ? "it" : "them")}, so the game ignores " +
                    $"{(talkProperties.Count == 1 ? "it" : "them")}. To talk to a model, give it a callName and add the " +
                    "Code view's Talking prop template, which puts a PushTrigger in front of it.", at);
            }

            if (o.GetProperty("exclamation") is { Length: > 0 } exclamation && !StoryFlags.IsFlag(exclamation, added))
                Add(BgdaLevelIssueKind.Warning, "Flags",
                    $"{name} has exclamation={exclamation}, which {StoryFlags.WhyNoFlag(exclamation, added)}", at);

            if (o.GetProperty("target") is { Length: > 0 } target && !speakers.Contains(target))
                Add(BgdaLevelIssueKind.Warning, "Objects", $"{name} points at \"{target}\", but no object has callName={target}.", at);

            // Archives the object's model (or a lump= property) comes from.
            var archives = new List<string>();
            if (cls?.Archive != null) archives.Add(cls.Archive);
            if (cls?.ExtraArchive != null) archives.Add(cls.ExtraArchive);
            if (cls?.ArchiveProperty != null && o.GetProperty(cls.ArchiveProperty) is { Length: > 0 } lump) archives.Add(lump);
            foreach (var archive in archives)
            {
                if (input.GobArchives.Any(a => a.Equals(archive, StringComparison.OrdinalIgnoreCase)) ||
                    BgdaDisc.Archives(input.Version).ContainsKey(archive))
                    continue;
                Add(BgdaLevelIssueKind.Problem, "Archives",
                    $"{name} needs {archive}, which isn't in the GOB or on the game disc, so the game can't load it.", at);
            }
        }

        issues.AddRange(IncompleteArchives(input));
        issues.AddRange(BgdaDeathScripts.Check(input.Objects));
        issues.AddRange(BgdaWaitingMonsters.Check(input));

        // Prompts too long for their line: a warning in English, a note when only other languages are (as in the game's own text).
        if (input.Text != null)
        {
            var measured = new HashSet<(string, string)>();
            foreach (var o in input.Objects.Where(o => o.Name != "Player1" && o.Floats.Length >= 3))
            {
                foreach (var (property, button) in BgdaPrompts.Properties)
                {
                    if (o.GetProperty(property) is not { Length: > 0 } key || !measured.Add((property, key))) continue;
                    var prompts = BgdaPrompts.TooLong(key, button, input.Version, input.Text);
                    if (prompts.Count == 0) continue;
                    Add(prompts[0].Language == 0 ? BgdaLevelIssueKind.Warning : BgdaLevelIssueKind.Note, "Text",
                        $"{Describe(o)}'s {property}= is the text \"{key}\", which is {BgdaPrompts.Describe(prompts, button, input.Version)}",
                        (o.Floats[0], o.Floats[1], o.Floats[2]));
                }
            }
        }

        if (starts == 0)
            issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Problem, "Objects",
                "The level has no Player1 object, so the heroes have nowhere to start."));

        var named = input.Objects.Count(o => o.GetProperty("callName") != null);
        if (named > MaxCallNames)
            issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Problem, "Objects",
                $"{named} objects have a callName, more than the {MaxCallNames} the game keeps: the ones after the " +
                $"{MaxCallNames}th can't be found by name (by scripts, dialogue or a kill counter)."));

        // ── Dialogue trees: the ones the level script starts, from the lines it starts them at ─────────
        var started = script == null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(DialogueStarts.TreesStarted(script), StringComparer.OrdinalIgnoreCase);
        foreach (var file in input.EntryNames.Where(n => n.EndsWith(".dbin", StringComparison.OrdinalIgnoreCase)))
        {
            if (!started.Contains(file))
            {
                issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Note, "Dialogue",
                    $"{file} isn't started by {ScriptName()} (no startDialog names it), so this level never shows it."));
                continue;
            }

            DialogueTree tree;
            try
            {
                tree = DialogueTree.Read(input.Entry(file) ?? Array.Empty<byte>());
            }
            catch (Exception ex) when (ex is System.IO.InvalidDataException or ArgumentException or IndexOutOfRangeException)
            {
                issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Problem, "Dialogue", $"{file} can't be read: {ex.Message}"));
                continue;
            }

            var startNodes = DialogueStarts.Find(script!, file);
            var nodes = startNodes.Any(st => st.Node == null)
                ? Enumerable.Range(0, tree.Nodes.Count).ToHashSet()
                : tree.Reachable(startNodes.Select(st => st.Node!.Value));
            foreach (var n in nodes.OrderBy(n => n))
            {
                var node = tree.Nodes[n];
                Key(node.TextKey, $"{file} line {n}", null);
                for (var r = 0; r < node.Replies.Count; r++)
                {
                    var reply = node.Replies[r];
                    var where = $"{file} line {n}, reply {r + 1}";
                    Key(reply.TextKey, where, null);
                    if (reply.Condition.Length > 0) Command(reply.Condition, $"{where}'s condition", null, true, true);
                    if (reply.Action.Length > 0) Command(reply.Action, $"{where}'s action", null, false, true);
                }
            }
        }

        // ── The level script's calls ────────────────────────────────────────────────────────────────
        if (script != null)
        {
            foreach (var call in script.Calls)
            {
                string? Text(int i) => i < call.Arguments.Count && call.Arguments[i].Kind == ScriptValueKind.Text
                    ? call.Arguments[i].Text : null;
                var where = $"{call.Function}'s {call.Name}";
                if (TextKeyNatives.TryGetValue(call.Name, out var keys))
                {
                    for (var i = 0; i < keys; i++)
                    {
                        if (Text(i) is { } key) Key(key, where, null);
                    }
                }

                if (FlagNatives.Contains(call.Name) && Text(0) is { } flag && !StoryFlags.IsFlag(flag, added))
                    Add(BgdaLevelIssueKind.Warning, "Flags", $"{where} uses the flag \"{flag}\", which {StoryFlags.WhyNoFlag(flag, added)}", null);
                else if (call.Name == "getv" && Text(0) == StoryFlags.LostOnLoad)
                    LostOnLoad(where);
                if (call.Name == "startDialog" && Text(1) is { } dbin && !entries.Contains(dbin))
                    Add(BgdaLevelIssueKind.Problem, "Dialogue",
                        $"{where} starts {dbin}, which isn't in the level's archive (the game doesn't check: it would crash).", null);
                if (call.Name == "newWorld" && Text(0) is { } level && levels != null && !levels.Contains(level))
                    Add(BgdaLevelIssueKind.Problem, "Levels", $"{where} goes to the level \"{level}\", which the game doesn't have.", null);
                if (call.Name == "callScript" && Text(0) is { } command) Command(command, where, null, false);
                if (CallNameNatives.TryGetValue(call.Name, out var arg) && Text(arg) is { } who && !speakers.Contains(who))
                {
                    // startDialog looks for nobody: its first argument is only the name drawn in the box. One that isn't
                    // anybody's is most likely misspelt, but "???" (somebody who hasn't said his name yet) is meant.
                    if (call.Name != "startDialog")
                        Add(BgdaLevelIssueKind.Warning, "Objects", $"{where} looks for \"{who}\", but no object has callName={who}.", null);
                    else if (who.Any(char.IsLetter))
                    {
                        Add(BgdaLevelIssueKind.Warning, "Objects",
                            $"{where} shows the name \"{who}\" in the box, but no object has callName={who}. " +
                            "Is it misspelt? If it's meant, the game shows it as it is.", null);
                    }
                }
            }
        }

        // ── Where the heroes can go ─────────────────────────────────────────────────────────────────
        if (input.Reach is { StartsUsed: > 0 } reach)
        {
            var map = reach.Map;
            foreach (var area in reach.StuckAreas)
            {
                var (x, y) = map.CentreOf(area.SampleX, area.SampleY);
                var w = (area.MaxX - area.MinX + 1) * PatchUnitsOf;
                var h = (area.MaxY - area.MinY + 1) * PatchUnitsOf;
                issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Warning, "Collision",
                    $"The heroes can fall into a place {w} × {h} units at {x:0}, {y:0} (floor {area.Floor}, {area.Rim} round it) " +
                    "and not get out: no start point or PushTrigger can be reached from there.", x, y, area.Floor));
            }

            foreach (var o in input.Objects)
            {
                if (o.Floats.Length < 3 || !LevelObjects.IsPlace(o.Floats[0], o.Floats[1], o.Floats[2])) continue;
                var cls = BgdaObjectClasses.Find(o.Name);
                var matters = ReachClasses.Contains(o.Name) || cls?.Kind == BgdaObjectKind.Npc ||
                              o.GetProperty("dialogScript") != null;
                if (!matters) continue;
                var where = Nearby(reach, o.Floats[0], o.Floats[1], 6);
                if (where == BgdaCollisionReach.Reachable) continue;
                issues.Add(new BgdaLevelIssue(
                    where == BgdaCollisionReach.Stuck ? BgdaLevelIssueKind.Warning : BgdaLevelIssueKind.Note, "Collision",
                    where == BgdaCollisionReach.Stuck
                        ? $"{Describe(o)} is in a place the heroes can't get out of."
                        : $"{Describe(o)} is out of the heroes' reach (with every door open).",
                    o.Floats[0], o.Floats[1], o.Floats[2]));
            }
        }

        // ── What is heard by itself ─────────────────────────────────────────────────────────────────
        if (input.EntryNames.FirstOrDefault(n => n.Equals(AmbientSounds.FileName, StringComparison.OrdinalIgnoreCase)) is { } ambient && input.Entry(ambient) is { Length: > 0 } ambientBytes)
        {
            var groups = AmbientSounds.Read(ambientBytes);
            foreach (var group in AmbientSounds.HeardOnce(groups))
            {
                issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Warning, "Sounds",
                    $"{AmbientSounds.NameOf(group)} in {ambient} has a single clip, so it is heard once and never again in the level: a group needs two."));
            }

            VoiceList? voices = null;
            try
            {
                if (input.Entry(VoiceList.Languages[0].Entry) is { } list) voices = VoiceList.Read(list);
            }
            catch (System.IO.InvalidDataException)
            {
                // a list that can't be read says nothing about the clips
            }

            foreach (var group in voices == null ? Array.Empty<AmbientGroup>() : groups)
            {
                var gone = group.Clips.Where(c => voices!.Find(c) == null).Distinct().ToList();
                if (gone.Count == 0) continue;
                issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Warning, "Sounds",
                    $"{AmbientSounds.NameOf(group)} in {ambient} names {Wording.List(gone, 4)}, which {(gone.Count == 1 ? "isn't" : "aren't")} in the level's voice list, " +
                    $"so nothing is heard when the game picks {(gone.Count == 1 ? "it" : "one of them")}."));
            }
        }

        if (lostOnLoad.Count > 0)
        {
            var places = lostOnLoad.Count == 1 ? lostOnLoad[0]
                : string.Join(", ", lostOnLoad.Take(lostOnLoad.Count - 1)) + " and " + lostOnLoad[^1];
            issues.Add(new BgdaLevelIssue(BgdaLevelIssueKind.Note, "Flags",
                $"{places} read{(lostOnLoad.Count == 1 ? "s" : "")} the flag {StoryFlags.LostOnLoad}, which never survives a save and load: the " +
                "game's table has it twice, and loading sets the second back over the first, so after a load it reads as not set."));
        }

        return issues.OrderBy(i => i.Kind).ThenBy(i => i.Topic, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Creatures and characters whose own archive in the GOB has fewer animations than the disc's. Their class plays them by name and doesn't check: the
    /// first time it plays one that isn't there the game goes round for ever (a wandering Cat, put in a Tavern whose cat.lmp had only the five
    /// idles of its sitting ones, December 2026). No level of the game's own has such an archive. A model placed from an archive (UserParamProp) is no reason:
    /// it plays only what it names, and what it names has to be there.
    /// </summary>
    private static IEnumerable<BgdaLevelIssue> IncompleteArchives(BgdaLevelCheckInput input)
    {
        var entries = new Dictionary<string, IReadOnlyCollection<string>?>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyCollection<string>? InGob(string archive) => entries.TryGetValue(archive, out var e) ? e : entries[archive] = input.GobArchiveEntries(archive);

        foreach (var group in input.Objects.Where(o => o.Floats.Length >= 3).GroupBy(o => o.Name))
        {
            var cls = BgdaObjectClasses.Find(group.Key);
            if (cls?.Archive == null || cls.Kind is not (BgdaObjectKind.Npc or BgdaObjectKind.Monster or BgdaObjectKind.Ambient) ||
                InGob(cls.Archive) is not { } have || input.DiscArchiveEntries(cls.Archive) is not { } disc) continue;
            var missing = disc.Where(n => n.EndsWith(".anm", StringComparison.OrdinalIgnoreCase) && !have.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            if (missing.Count == 0) continue;
            var stands = cls.Kind == BgdaObjectKind.Npc;
            var first = group.First();
            yield return new BgdaLevelIssue(stands ? BgdaLevelIssueKind.Note : BgdaLevelIssueKind.Warning, "Archives",
                $"{Describe(first)}{(group.Count() > 1 ? $" and {group.Count() - 1} more" : "")}: {cls.Archive} in this GOB has {have.Count} files, without " +
                $"{(missing.Count == 1 ? "an animation" : $"{missing.Count} animations")} the game's own {cls.Archive.ToUpperInvariant()} has " +
                $"({string.Join(", ", missing.Take(4))}{(missing.Count > 4 ? "…" : "")}). The game stops for good the first time a {group.Key} plays one that isn't " +
                (stands ? "there, though one who only stands and talks may never do so." : "there: put the game's whole archive in the GOB."),
                first.Floats[0], first.Floats[1], first.Floats[2]);
        }

        // what a model placed from an archive names
        foreach (var o in input.Objects.Where(o => o.Name == LevelObjects.ModelPropClass && o.Floats.Length >= 3))
        {
            if (o.GetProperty("lump") is not { Length: > 0 } lump || (InGob(lump) ?? input.DiscArchiveEntries(lump)) is not { } have) continue;
            var gone = new[] { "model", "texture", "anim" }.Select(o.GetProperty).Where(n => n is { Length: > 0 } && n.Contains('.') &&
                !have.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            if (gone.Count == 0) continue;
            yield return new BgdaLevelIssue(BgdaLevelIssueKind.Problem, "Archives",
                $"{Describe(o)} uses {string.Join(" and ", gone)}, which {(gone.Count == 1 ? "isn't" : "aren't")} in {lump}.",
                o.Floats[0], o.Floats[1], o.Floats[2]);
        }
    }

    private const int PatchUnitsOf = BgdaWorldCollision.PatchUnits;

    /// <summary>The best state the heroes have within <paramref name="cells"/> cells of a point: Reachable, else Stuck, else Unreached.</summary>
    private static byte Nearby(BgdaCollisionReach reach, double x, double y, int cells)
    {
        var map = reach.Map;
        var (cx, cy) = map.CellAt(x, y);
        var best = BgdaCollisionReach.Unreached;
        for (var gy = cy - cells; gy <= cy + cells; gy++)
        for (var gx = cx - cells; gx <= cx + cells; gx++)
        {
            if (!map.Contains(gx, gy)) continue;
            var s = reach.State[map.IndexOf(gx, gy)];
            if (s == BgdaCollisionReach.Reachable) return s;
            if (s == BgdaCollisionReach.Stuck) best = s;
        }

        return best;
    }

    /// <summary>"Drunk (Lortimer) at 15, 316".</summary>
    public static string Describe(ObjectData o)
    {
        var call = o.GetProperty("callName");
        var at = o.Floats.Length >= 2 && LevelObjects.IsPlace(o.Floats[0], o.Floats[1], 0) ? $" at {o.Floats[0]:0}, {o.Floats[1]:0}" : "";
        return call != null ? $"{o.Name} ({call}){at}" : $"{o.Name}{at}";
    }

    /// <summary>Names stock levels have that the object factory makes nothing of (not typing mistakes).</summary>
    private static readonly HashSet<string> StockNames = new(StringComparer.Ordinal) { "Zap" };

    /// <summary>The level-lighting entries objects.ob holds beside the real objects.</summary>
    private static bool IsLevelLight(string name) =>
        name.EndsWith("_Light", StringComparison.Ordinal) || name.EndsWith("_LightD", StringComparison.Ordinal) ||
        name.EndsWith("_Light2", StringComparison.Ordinal) || name.EndsWith("_LightD2", StringComparison.Ordinal);
}
