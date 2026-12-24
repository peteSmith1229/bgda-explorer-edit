using System.Globalization;
using System.Text;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;

namespace JetBlackEngineLib.Data.Scripting;

/// <summary>What a template field holds, which decides how it is checked and what it offers to pick from.</summary>
public enum ScriptTemplateFieldKind
{
    /// <summary>A script function's name.</summary>
    Function,

    /// <summary>An object's callName in the level.</summary>
    CallName,

    /// <summary>A story flag (or nothing, when the field is optional).</summary>
    Flag,

    /// <summary>A dialogue tree in the level's archive.</summary>
    DialogueFile,

    /// <summary>A text key of the level's text or GTEXT.</summary>
    TextKey,

    /// <summary>A level's name, as +level and newWorld take it.</summary>
    Level,

    /// <summary>An item, as givePlayerItem takes it ("ring+healthregeneration+3").</summary>
    Item,

    Number
}

/// <summary>One thing a template asks for.</summary>
public sealed record ScriptTemplateField(string Key, string Label, ScriptTemplateFieldKind Kind, string Default,
    string Help, bool Optional = false);

/// <summary>What a template may look at in the level it writes code for.</summary>
public sealed class ScriptTemplateContext
{
    /// <summary>True when the script (or the source already typed) has a function of that name.</summary>
    public Func<string, bool> HasFunction { get; init; } = _ => false;

    /// <summary>The source already typed: a template that needs the level's start adds to it rather than twice.</summary>
    public string Source { get; init; } = "";

    /// <summary>The level's objects as they will be saved, or null when they aren't at hand.</summary>
    public IReadOnlyList<ObjectData>? Objects { get; init; }

    /// <summary>The version of the game the level is for: a time is counted in its frames.</summary>
    public BgdaVersion Version { get; init; } = BgdaVersion.Eu;

    /// <summary>This many seconds in the game's frames, as getTimer counts them.</summary>
    public int Frames(int seconds) => seconds * BgdaGameMemory.Of(Version).FrameRate;
}

/// <summary>
/// What a template does to the level besides its code (<see cref="ScriptTemplate.LevelEdit"/>): objects to add, and
/// things to tell the person (a callName that names no object, a model that can't be talked to by itself).
/// </summary>
public sealed record ScriptTemplateLevelEdit(IReadOnlyList<ObjectData> ObjectsToAdd, IReadOnlyList<string> Notes)
{
    public static readonly ScriptTemplateLevelEdit None = new(Array.Empty<ObjectData>(), Array.Empty<string>());
}

/// <summary>
/// A ready-made piece of script code for a common quest job, filled in from a few fields: the code it writes is
/// ordinary source, to be read and changed like any other.
/// </summary>
public sealed class ScriptTemplate
{
    private readonly Func<IReadOnlyDictionary<string, string>, ScriptTemplateContext, string> _generate;
    private readonly Func<IReadOnlyDictionary<string, string>, string?>? _check;
    private readonly Func<IReadOnlyDictionary<string, string>, ScriptTemplateContext, ScriptTemplateLevelEdit>? _levelEdit;

    internal ScriptTemplate(string title, string description, IReadOnlyList<ScriptTemplateField> fields,
        Func<IReadOnlyDictionary<string, string>, ScriptTemplateContext, string> generate,
        Func<IReadOnlyDictionary<string, string>, string?>? check = null,
        Func<IReadOnlyDictionary<string, string>, ScriptTemplateContext, ScriptTemplateLevelEdit>? levelEdit = null)
    {
        Title = title;
        Description = description;
        Fields = fields;
        _generate = generate;
        _check = check;
        _levelEdit = levelEdit;
    }

    public string Title { get; }
    public string Description { get; }
    public IReadOnlyList<ScriptTemplateField> Fields { get; }

    /// <summary>The fields' defaults.</summary>
    public Dictionary<string, string> Defaults() => Fields.ToDictionary(f => f.Key, f => f.Default);

    /// <summary>Why the values can't be used (the first problem), or null.</summary>
    public string? Check(IReadOnlyDictionary<string, string> values) => Check(values, null);

    /// <summary>
    /// Why the values can't be used (the first problem), or null; a flag field takes the game's flags and
    /// <paramref name="addedFlags"/>, the ones the executable adds (More story flags).
    /// </summary>
    public string? Check(IReadOnlyDictionary<string, string> values, IReadOnlyCollection<string>? addedFlags)
    {
        foreach (var field in Fields)
        {
            var value = values.TryGetValue(field.Key, out var v) ? v.Trim() : "";
            if (value.Length == 0)
            {
                if (field.Optional) continue;
                return $"{field.Label}: fill this in.";
            }

            var problem = field.Kind switch
            {
                ScriptTemplateFieldKind.Function => IsIdentifier(value) && value.Length <= ScriptImage.MaxNameLength
                    ? ScriptFunctions.Find(value) != null ? "that's an engine function's name." : null
                    : $"a function's name is letters, digits and _ (up to {ScriptImage.MaxNameLength}), not starting with a digit.",
                ScriptTemplateFieldKind.Flag => StoryFlags.IsFlag(value, addedFlags) ? null
                    : StoryFlags.SameButCapitals(value, addedFlags) is { } other ? $"the game compares names exactly: did you mean {other}?"
                    : addedFlags is { Count: > 0 } ? "pick one of the story flags (the game's or the executable's added ones)."
                    : "pick one of the game's story flags.",
                ScriptTemplateFieldKind.Number => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                    ? null
                    : "enter a whole number.",
                _ => value.Any(c => c < 0x20 || c > 0x7E || c == '"' || c == '\\') ? "use plain letters, digits and punctuation (no quotes)." : null
            };
            if (problem != null) return $"{field.Label}: {problem}";
        }

        return _check?.Invoke(WithDefaults(values));
    }

    /// <summary>The template's code for <paramref name="values"/> (check them first).</summary>
    public string Generate(IReadOnlyDictionary<string, string> values, ScriptTemplateContext? context = null) =>
        _generate(WithDefaults(values), context ?? new ScriptTemplateContext());

    /// <summary>
    /// What the template does to the level besides its code, for <paramref name="values"/> (check them first): the
    /// objects to add and the notes for the person. Nothing when the template only writes code.
    /// </summary>
    public ScriptTemplateLevelEdit LevelEdit(IReadOnlyDictionary<string, string> values, ScriptTemplateContext? context = null) =>
        _levelEdit?.Invoke(WithDefaults(values), context ?? new ScriptTemplateContext()) ?? ScriptTemplateLevelEdit.None;

    private Dictionary<string, string> WithDefaults(IReadOnlyDictionary<string, string> values)
    {
        var all = Defaults();
        foreach (var (key, value) in values) all[key] = value.Trim();
        return all;
    }

    private static bool IsIdentifier(string value) =>
        value.Length > 0 && (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && !ScriptParser.Keywords.Contains(value);
}

/// <summary>The quest templates the Code view offers.</summary>
public static class ScriptTemplates
{
    private const ScriptTemplateFieldKind Fn = ScriptTemplateFieldKind.Function;
    private const ScriptTemplateFieldKind Who = ScriptTemplateFieldKind.CallName;
    private const ScriptTemplateFieldKind Flag = ScriptTemplateFieldKind.Flag;
    private const ScriptTemplateFieldKind File = ScriptTemplateFieldKind.DialogueFile;
    private const ScriptTemplateFieldKind Key = ScriptTemplateFieldKind.TextKey;
    private const ScriptTemplateFieldKind Lvl = ScriptTemplateFieldKind.Level;
    private const ScriptTemplateFieldKind Item = ScriptTemplateFieldKind.Item;
    private const ScriptTemplateFieldKind Num = ScriptTemplateFieldKind.Number;

    public static readonly ScriptTemplate TalkingNpc = new(
        "Talking character",
        "A character the heroes can talk to: the camera turns to them, a dialogue tree runs, and the camera turns " +
        "back. Give the character dialogScript=<function>, callName and dialogName in the Level view. For a model " +
        "placed as a UserParamProp, use Talking prop: a prop can't be talked to by itself.",
        new ScriptTemplateField[]
        {
            new("function", "Function", Fn, "lortimer_script", "The name to give the character's dialogScript."),
            new("npc", "Character's callName", Who, "Lortimer", "The callName (and dialogName) of the character."),
            new("file", "Dialogue tree", File, "lortimer.dbin", "A .dbin in this level's archive."),
            new("node", "First line", Num, "0", "The node the talk starts at."),
            new("flag", "Once this flag is set…", Flag, "", "Optional: start at another node once a story flag is set.", Optional: true),
            new("flagNode", "…start at this line", Num, "1", "The node to start at when the flag is set."),
        },
        (v, _) =>
        {
            var c = new CodeWriter();
            c.Line(0, $"// Talking character: give {v["npc"]} dialogScript={v["function"]} (and callName={v["npc"]},");
            c.Line(0, $"// dialogName={v["npc"]}) in the Level view. While the talk lasts the game calls this every frame;");
            c.Line(0, "// getScriptState() is what it returned the frame before (-1 at first), and -1 ends the talk.");
            TalkScript(c, v);
            return c.End();
        },
        levelEdit: (v, context) =>
        {
            var found = BgdaTalking.Find(context.Objects, v["npc"], forProp: false);
            return found.Advice.Length == 0
                ? ScriptTemplateLevelEdit.None
                : new ScriptTemplateLevelEdit(Array.Empty<ObjectData>(), new[] { found.Advice });
        });

    public static readonly ScriptTemplate TalkingProp = new(
        "Talking prop",
        "A model placed as a UserParamProp (a seated patron, say) that the heroes can talk to. A prop can't be talked " +
        "to by itself, so a PushTrigger in front of it shows the prompt, and using it starts the talk. Give the prop " +
        "a callName in the Level view first: adding the template also adds the PushTrigger, when the level has the prop.",
        new ScriptTemplateField[]
        {
            new("talk", "Talk function", Fn, "patron_talk", "The PushTrigger's action=: it starts the talk."),
            new("function", "Talk script", Fn, "patron_script", "The talk itself, run as a task (what dialogScript is for a character)."),
            new("npc", "Prop's callName", Who, "Patron", "The callName of the model the heroes talk to: the camera turns to it."),
            new("file", "Dialogue tree", File, "patron.dbin", "A .dbin in this level's archive."),
            new("node", "First line", Num, "0", "The node the talk starts at."),
            new("flag", "Once this flag is set…", Flag, "", "Optional: start at another node once a story flag is set.", Optional: true),
            new("flagNode", "…start at this line", Num, "1", "The node to start at when the flag is set."),
            new("prompt", "Prompt text", Key, BgdaTalking.DefaultPromptKey,
                "The text key the PushTrigger shows. GTEXT's TalkTo reads \"Talk to\"; for a name, add your own " +
                "key to GTEXT (TalkToPatron = \"Talk to Patron\")."),
        },
        (v, _) =>
        {
            var c = new CodeWriter();
            c.Line(0, $"// Talking prop: {v["npc"]} is a model the heroes can't talk to by itself, so a PushTrigger in front of");
            c.Line(0, $"// it (message={v["prompt"]} action={v["talk"]}) shows the prompt. Using it runs {v["talk"]}, which starts");
            c.Line(0, $"// the talk as a task, the way the game starts a character's dialogScript. The prop needs callName={v["npc"]}.");
            c.Line(0, $"int {v["talk"]}() {{");
            c.Line(1, $"callScript(\"{v["function"]}\", 1);");
            c.Line(1, "return 0;");
            c.Line(0, "}");
            c.Line(0, "");
            c.Line(0, "// The talk: while it lasts the game calls this every frame; getScriptState() is what it returned the");
            c.Line(0, "// frame before (-1 at first), and -1 ends the talk.");
            TalkScript(c, v);
            return c.End();
        },
        check: v => v["talk"] == v["function"] ? "Talk function: give it a name of its own, not the talk script's." : null,
        levelEdit: (v, context) =>
        {
            var trigger = $"message={v["prompt"]} action={v["talk"]}";
            var found = BgdaTalking.Find(context.Objects, v["npc"], forProp: true);
            switch (found.Kind)
            {
                case BgdaTalkTargetKind.Prop:
                    var existing = BgdaTalking.ExistingTrigger(context.Objects!, v["talk"]);
                    return existing != null
                        ? new ScriptTemplateLevelEdit(Array.Empty<ObjectData>(),
                            new[] { $"The level has its PushTrigger already ({BgdaLevelCheck.Describe(existing)})." })
                        : new ScriptTemplateLevelEdit(
                            new[] { BgdaTalking.TriggerFor(found.Object!, v["prompt"], v["talk"]) }, Array.Empty<string>());
                case BgdaTalkTargetKind.Character:
                    return new ScriptTemplateLevelEdit(Array.Empty<ObjectData>(), new[] { found.Advice });
                case BgdaTalkTargetKind.Unknown:
                    return new ScriptTemplateLevelEdit(Array.Empty<ObjectData>(),
                        new[] { $"In the Level view, add a PushTrigger in front of {v["npc"]} with {trigger}." });
                default:
                    return new ScriptTemplateLevelEdit(Array.Empty<ObjectData>(),
                        new[] { found.Advice + $" Then add a PushTrigger in front of it with {trigger} (or add this template again)." });
            }
        });

    /// <summary>
    /// The talk itself, for v["function"]: the camera turns to v["npc"], v["file"] runs from v["node"] (or
    /// v["flagNode"] once v["flag"] is set), and the camera turns back.
    /// </summary>
    private static void TalkScript(CodeWriter c, IReadOnlyDictionary<string, string> v)
    {
        c.Line(0, $"int {v["function"]}() {{");
        c.Line(1, "switch (getScriptState()) {");
        c.Line(2, "case -1:                                // face the character");
        c.Line(3, $"loadMonsterSlot(0, \"{v["npc"]}\", 1);");
        c.Line(3, $"setTalkTarget(\"{v["npc"]}\", 1200, 75, 52, 0, 0);");
        c.Line(3, "return 0;");
        c.Line(2, "case 0:                                 // turn the camera to them");
        c.Line(3, "if (checkNewState()) acquireCamera();");
        c.Line(3, "if (moveTalkTarget(45, 0, 0)) return 1;");
        c.Line(3, "return 0;");
        c.Line(2, "case 1:                                 // talk");
        c.Line(3, "if (checkNewState()) {");
        if (v["flag"].Length > 0)
        {
            c.Line(4, $"if (getv(\"{v["flag"]}\")) startDialog(\"{v["npc"]}\", \"{v["file"]}\", {v["flagNode"]});");
            c.Line(4, $"else startDialog(\"{v["npc"]}\", \"{v["file"]}\", {v["node"]});");
        }
        else
        {
            c.Line(4, $"startDialog(\"{v["npc"]}\", \"{v["file"]}\", {v["node"]});");
        }

        c.Line(3, "}");
        c.Line(3, "if (dialogRunning()) return 1;");
        c.Line(3, "return 2;");
        c.Line(2, "case 2:                                 // turn back and finish");
        c.Line(3, "if (moveTalkTarget(-45, 0, 0)) {");
        c.Line(4, "releaseCamera();");
        c.Line(4, "return -1;");
        c.Line(3, "}");
        c.Line(3, "return 2;");
        c.Line(1, "}");
        c.Line(1, "return -1;");
        c.Line(0, "}");
    }

    public static readonly ScriptTemplate KillCounter = new(
        "Kill counter",
        "Counts the monsters with a callName that are still alive, every frame, shows how many are left, and sets a " +
        "flag when they're all dead. Works for every kind of monster (deathScript doesn't run for Lizardmen or " +
        "Bulettes). Give each monster callName=<name>; a level has room for 64 callNames.",
        new ScriptTemplateField[]
        {
            new("function", "Function", Fn, "killCounter", "The counting task's name."),
            new("mob", "Monsters' callName", Who, "shellmob", "Every monster to count has this callName."),
            new("flag", "Flag to set when all are dead", Flag, "mine1Clear", "A story flag; if it's set already, nothing is counted."),
            new("leftKey", "\"N left\" text", Key, "ShellsLeftMany", "Optional: a level text with %d where the number goes (setInfo).", Optional: true),
            new("doneTitle", "Done: message title", Key, "ShellsDoneTitle", "Optional text key.", Optional: true),
            new("doneBody", "Done: message", Key, "ShellsDoneInfo", "Optional text key.", Optional: true),
            new("stragglers", "Safety net: done with this many left", Num, "2",
                "If this many or fewer are left and none dies for 3 minutes, they count as fled (one that falls out " +
                "of the level can't be reached). 0: no safety net.", Optional: true),
        },
        (v, context) =>
        {
            var fn = v["function"];
            var stragglers = int.TryParse(v["stragglers"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
            var c = new CodeWriter();
            c.Line(0, $"// Kill counter: every monster to count has callName={v["mob"]}. The game keeps dead monsters in its");
            c.Line(0, "// callName table, so loadSlotMulti finds them all, and getMonsterState is 9 for a dead one.");
            c.Line(0, $"int {fn}Shown = 1000;                 // the count last shown");
            c.Line(0, "");
            c.Line(0, $"int {fn}() {{");
            c.Line(1, $"if (getv(\"{v["flag"]}\")) return -1;      // done before: stop");
            c.Line(1, $"int n = loadSlotMulti(0, \"{v["mob"]}\");");
            c.Line(1, "int alive = 0;");
            c.Line(1, "for (int i = 0; i < n; i++)");
            c.Line(2, "if (getMonsterState(i) != 9) alive++;");
            if (stragglers > 0)
            {
                c.Line(1, $"if (alive != {fn}Shown) setTimer(0);     // a kill: start the 3 minutes again");
                c.Line(1, $"if (alive <= {stragglers} && getTimer() > {context.Frames(180)}) alive = 0;   // none killed for 3 minutes: fled");
            }

            c.Line(1, "if (alive == 0) {");
            c.Line(2, $"setv(\"{v["flag"]}\", 1);");
            c.Line(2, "soundSequence(\"fx.lmp\", \"game_quest_complet.anm\");");
            if (v["doneTitle"].Length > 0 && v["doneBody"].Length > 0)
            {
                c.Line(2, $"addHelpMessage(\"{v["doneTitle"]}\", \"{v["doneBody"]}\");");
            }

            c.Line(2, "return -1;                          // ends the task");
            c.Line(1, "}");
            if (v["leftKey"].Length > 0)
            {
                c.Line(1, "// Show the count when it changes: at 10 or fewer, and at every 5.");
                c.Line(1, $"if (alive != {fn}Shown && (alive <= 10 || alive % 5 == 0)) setInfo(\"{v["leftKey"]}\", alive);");
            }

            c.Line(1, $"{fn}Shown = alive;");
            c.Line(1, "return 0;                               // again next frame");
            c.Line(0, "}");
            c.Line(0, "");
            c.Text(StartHook(fn, context));
            return c.End();
        });

    public static readonly ScriptTemplate LevelChange = new(
        "Go to a level",
        "A function that takes the heroes to another level, optionally only once a story flag is set. Use its name as " +
        "a dialogue reply's action (Dialogue view) or as a trigger's key.",
        new ScriptTemplateField[]
        {
            new("function", "Function", Fn, "goToShells", "The name to use in an action or key."),
            new("level", "Level", Lvl, "shells1", "The level's name, as in +level."),
            new("flag", "Only when this flag is set", Flag, "", "Optional.", Optional: true),
            new("lockedTitle", "Otherwise: message title", Key, "", "Optional text key.", Optional: true),
            new("lockedBody", "Otherwise: message", Key, "", "Optional text key.", Optional: true),
        },
        (v, _) =>
        {
            var code = new StringBuilder();
            code.Append($"// Go to {v["level"]}: use {v["function"]} as a dialogue reply's action or a trigger's key.\n");
            code.Append($"int {v["function"]}() {{\n");
            if (v["flag"].Length > 0)
            {
                code.Append($"    if (!getv(\"{v["flag"]}\")) {{\n");
                if (v["lockedTitle"].Length > 0 && v["lockedBody"].Length > 0)
                {
                    code.Append($"        addHelpMessage(\"{v["lockedTitle"]}\", \"{v["lockedBody"]}\");\n");
                }

                code.Append("        return 0;\n    }\n");
            }

            code.Append($"    newWorld(\"{v["level"]}\");\n    return 1;\n}}\n\n");
            return code.ToString();
        });

    public static readonly ScriptTemplate Reward = new(
        "Reward",
        "Gives the heroes an item, experience and gold once, with the quest-complete fanfare and a message, and " +
        "takes the quest out of the Quest Log. Use its name as a dialogue reply's action.",
        new ScriptTemplateField[]
        {
            new("function", "Function", Fn, "giveReward", "The name to use in an action."),
            new("flag", "Flag set once given", Flag, "mine2Clear", "Stops the reward being given twice."),
            new("item", "Item", Item, "ring+healthregeneration+3", "Optional: as the game names items.", Optional: true),
            new("exp", "Experience", Num, "3000", "Optional.", Optional: true),
            new("gold", "Gold", Num, "2500", "Optional.", Optional: true),
            new("quest", "Quest title to remove", Key, "", "Optional: the quest's title key.", Optional: true),
            new("title", "Message title", Key, "Reward", "Optional text key.", Optional: true),
            new("body", "Message", Key, "", "Optional text key.", Optional: true),
        },
        (v, _) =>
        {
            var code = new StringBuilder();
            code.Append($"// Reward, once: use {v["function"]} as a dialogue reply's action.\n");
            code.Append($"int {v["function"]}() {{\n");
            code.Append($"    if (getv(\"{v["flag"]}\")) return 0;       // given already\n");
            code.Append($"    setv(\"{v["flag"]}\", 1);\n");
            if (v["quest"].Length > 0) code.Append($"    removeQuest(\"{v["quest"]}\");\n");
            code.Append("    soundSequence(\"fx.lmp\", \"game_quest_complet.anm\");\n");
            if (v["item"].Length > 0) code.Append($"    givePlayerItem(\"{v["item"]}\", 0);\n");
            if (v["exp"].Length > 0 && v["exp"] != "0") code.Append($"    givePlayerExp({v["exp"]});\n");
            if (v["gold"].Length > 0 && v["gold"] != "0") code.Append($"    givePlayerGold({v["gold"]});\n");
            if (v["title"].Length > 0 && v["body"].Length > 0)
            {
                code.Append($"    addHelpMessage(\"{v["title"]}\", \"{v["body"]}\");\n");
            }

            code.Append("    return 1;\n}\n\n");
            return code.ToString();
        });

    public static readonly ScriptTemplate QuestLog = new(
        "Quest Log entry",
        "Adds a quest to the Quest Log once, and sets a flag to remember it was given. Use its name as a dialogue " +
        "reply's action; the Reward template takes the quest out again.",
        new ScriptTemplateField[]
        {
            new("function", "Function", Fn, "startQuest", "The name to use in an action."),
            new("flag", "Flag set once given", Flag, "gotGariksMessage", "Remembers the quest was given (and is saved)."),
            new("title", "Quest title", Key, "ShellsQuestTitle", "Text key of the title."),
            new("body", "Quest description", Key, "ShellsQuestBody", "Text key of the description."),
        },
        (v, _) => $$"""
            // Quest Log entry: use {{v["function"]}} as a dialogue reply's action.
            int {{v["function"]}}() {
                if (getv("{{v["flag"]}}")) return 0;       // given already
                setv("{{v["flag"]}}", 1);
                addQuest("{{v["title"]}}", "{{v["body"]}}");
                return 1;
            }


            """);

    /// <summary>The templates, in the order the Code view lists them.</summary>
    public static IReadOnlyList<ScriptTemplate> All { get; } =
        new[] { TalkingNpc, TalkingProp, QuestLog, KillCounter, Reward, LevelChange };

    /// <summary>
    /// Starts a task when the level starts: the game queues the level's start function as a task once the level is
    /// up. A level without one gets one; a level with one has it replaced by one that starts the task once, then
    /// runs the game's own.
    /// </summary>
    private static string StartHook(string task, ScriptTemplateContext context)
    {
        var start = $"callScript(\"{task}\", 1);";
        if (ScriptCompilerSourceHasFunction(context.Source, "start"))
        {
            return $"// Start the counter from your start function: {start}\n\n";
        }

        if (context.HasFunction("start"))
        {
            return $$"""
                // The level's start (queued as a task once the level is up): start the counter once, then run the
                // game's own start.
                int {{task}}Started;

                replace int start() {
                    if (!{{task}}Started) {
                        {{task}}Started = 1;
                        {{start}}
                    }
                    return original();
                }

                """;
        }

        return $$"""
            // The level's start (queued as a task once the level is up): start the counter.
            int start() {
                {{start}}
                return -1;
            }

            """;
    }

    /// <summary>Writes code a line at a time, four spaces per indent.</summary>
    private sealed class CodeWriter
    {
        private readonly StringBuilder _text = new();

        public void Line(int indent, string text) => _text.Append(' ', text.Length == 0 ? 0 : 4 * indent).Append(text).Append('\n');

        public void Text(string text) => _text.Append(text);

        public string End() => _text.Append('\n').ToString();
    }

    /// <summary>True when the source defines (or replaces) a function of that name.</summary>
    private static bool ScriptCompilerSourceHasFunction(string source, string name)
    {
        try
        {
            return ScriptParser.Parse(source).Functions.Any(f => f.Name == name);
        }
        catch (ScriptSyntaxException)
        {
            return source.Contains($" {name}(", StringComparison.Ordinal);
        }
    }
}
