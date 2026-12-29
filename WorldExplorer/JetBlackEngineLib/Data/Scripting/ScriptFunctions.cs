using JetBlackEngineLib.Data.Executable;

namespace JetBlackEngineLib.Data.Scripting;

/// <summary>What a script call argument holds.</summary>
public enum ScriptValueKind
{
    /// <summary>A number pushed as an immediate value.</summary>
    Number,

    /// <summary>A string literal in the script's data segment (the pushed value is its offset).</summary>
    Text,

    /// <summary>Worked out while the script runs (a variable or register), so it has no fixed value.</summary>
    Computed
}

/// <summary>A parameter of an engine function that scripts call.</summary>
public sealed record ScriptParameter(string Name, ScriptValueKind Kind);

/// <summary>
/// An engine function scripts can call (a "native"): its parameters in call order, what it returns and what it does.
/// </summary>
/// <param name="IsChecked">
/// The parameters' meanings were worked out from the game's code and scripts. Unchecked functions still have the
/// right number of arguments (from the native's code), but their values are shown read-only in the Script view.
/// </param>
public sealed record ScriptNative(string Name, string Group, IReadOnlyList<ScriptParameter> Parameters,
    string Returns, string Summary, bool IsChecked = true)
{
    /// <summary>"startDialog(speaker, file, node)".</summary>
    public string Signature => $"{Name}({string.Join(", ", Parameters.Select(p => p.Name.Replace(' ', '_')))})";
}

/// <summary>
/// The engine functions Baldur's Gate: Dark Alliance scripts call (their "externals"), with the arguments each takes,
/// in call order: all 83 of the game's table (SLES_506.72 at 0x233888). Worked out from the game's scripts and the
/// natives' code; a native reads its arguments from an array, the first one first.
/// </summary>
public static class ScriptFunctions
{
    private const ScriptValueKind N = ScriptValueKind.Number;
    private const ScriptValueKind T = ScriptValueKind.Text;

    private const string Tasks = "Script and tasks";
    private const string Flags = "Story flags";
    private const string Talk = "Talking";
    private const string Quests = "Quests and messages";
    private const string Rewards = "Heroes and rewards";
    private const string Monsters = "Monsters";
    private const string Objects = "Objects and props";
    private const string Sound = "Sound and music";
    private const string Camera = "Camera and effects";
    private const string Game = "Game";

    private static readonly ScriptNative[] Natives =
    {
        F("callScript", Tasks, "0", "Runs a script command now (asTask 0), or starts it as a task that runs every frame " +
                                    "until it returns -1 (asTask 1). The command is a function name or the dialogue-action " +
                                    "syntax: #flag, !#flag, =cutscene, +level, *object, !*object, a:b.",
            ("command", T), ("asTask", N)),
        F("print", Tasks, "0", "Prints text to the game's debug output; nothing shows in the retail game.", ("text", T)),
        F("sound", Sound, "0", "Plays a sound from an archive: sound(\"globsnd.lmp\", \"levelup.vag\").",
            ("archive", T), ("sound", T)),
        F("soundSequence", Sound, "0", "Plays a sound sequence: soundSequence(\"fx.lmp\", \"game_quest_complet.anm\") " +
                                       "is the quest-complete fanfare.",
            ("archive", T), ("sequence", T)),
        U("lightEffect", Camera, "0", "Starts a light effect at a position; the 12 values aren't worked out.",
            ("position", N), ("value 2", N), ("value 3", N), ("value 4", N), ("value 5", N), ("value 6", N),
            ("value 7", N), ("value 8", N), ("value 9", N), ("value 10", N), ("value 11", N), ("value 12", N)),
        F("newWorld", Game, "0", "Goes to another level at the start of the next frame, as the +level command does: " +
                                 "newWorld(\"shells1\").",
            ("level", T)),
        F("activateStore", Game, "0", "Opens the shop."),
        F("storeRunning", Game, "1 while the shop is open", "Is the shop open?"),
        F("getScriptState", Tasks, "the task's state", "A task's state: -1 on its first frame, then what the task " +
                                                       "returned the frame before."),
        F("checkNewState", Tasks, "1 or 0", "1 on the first frame of a task's state, 0 on the frames after."),
        F("getTimer", Tasks, "frames", "How many frames the task has run since setTimer (50 a second; 60 in the US game)."),
        F("setTimer", Tasks, "0", "Sets the task's frame counter.", ("frames", N)),
        F("getScaledTime", Tasks, "time × 0.8333", "Converts a 60-a-second count to 50 a second. Only the EU game has it: the " +
                                                         "US game runs at 60.", ("time", N)),
        F("setFarClip", Camera, "0", "Sets how far away the world is drawn.", ("distance", N)),
        F("startDialog", Talk, "0", "Starts a conversation at a node of a dialogue tree (.dbin). speaker is only the name " +
                                    "the box shows, usually the callName (\"???\" for somebody who hasn't said it yet). " +
                                    "The file must be in the level's archive: the game doesn't check.",
            ("speaker", T), ("dialog file", T), ("entry", N)),
        F("dialogRunning", Talk, "1 while talking", "Is a conversation open?"),
        F("acquireCamera", Talk, "0", "Takes the camera for a conversation or a scene."),
        F("releaseCamera", Talk, "0", "Gives the camera back to the game."),
        U("setCameraSpline", Camera, "0", "Moves the camera along a spline; the 10 values aren't worked out.",
            ("value 1", N), ("value 2", N), ("value 3", N), ("value 4", N), ("value 5", N), ("value 6", N),
            ("value 7", N), ("value 8", N), ("value 9", N), ("value 10", N)),
        U("setCameraSplineT", Camera, "0", "Sets up a camera spline (Sewer 1 uses it).",
            ("name", T), ("value 2", N), ("value 3", N), ("value 4", N), ("value 5", N)),
        U("moveCameraOnSpline", Camera, "1 at the end", "Moves the camera along the spline set up.",
            ("value 1", N), ("value 2", N)),
        F("setTalkTarget", Talk, "0", "Points the conversation camera at an object (its callName). Lortimer's talk " +
                                      "uses setTalkTarget(\"Lortimer\", 1200, 75, 52, 0, 0).",
            ("name", T), ("value 1", N), ("value 2", N), ("value 3", N), ("value 4", N), ("value 5", N)),
        F("moveTalkTarget", Talk, "1 once the turn is done", "Turns the conversation camera: moveTalkTarget(45, 0, 0) " +
                                                             "at the start of a talk, moveTalkTarget(-45, 0, 0) to turn back.",
            ("value 1", N), ("value 2", N), ("value 3", N)),
        F("loadMonsterSlot", Monsters, "0", "Puts the first object with that callName into one of the task's 50 slots.",
            ("slot", N), ("monster", T), ("value", N)),
        F("loadSlotMulti", Monsters, "how many", "Puts every object with that callName (the dead ones too) into the " +
                                                 "task's slots from slot on, and returns how many there are.",
            ("slot", N), ("monster", T)),
        F("countMonsters", Monsters, "how many", "How many of the task's slots are filled."),
        F("acquireMonster", Monsters, "0", "Does nothing in the retail game."),
        F("releaseMonster", Monsters, "0", "Does nothing in the retail game."),
        F("setMonsterTarget", Monsters, "0", "Gives the monster in a slot a point to go to.",
            ("slot", N), ("x", N), ("y", N), ("z", N)),
        F("moveMonsterToTarget", Monsters, "1 once there", "Moves the monster in a slot towards its target.",
            ("slot", N), ("speed", N)),
        F("playAnimation", Monsters, "0", "Plays one of the monster's animations.", ("slot", N), ("animation", N)),
        F("setMonsterState", Monsters, "0", "Sets the monster's state.", ("slot", N), ("state", N)),
        F("getMonsterState", Monsters, "the state", "The monster's state: 9 is dead for Lizardmen, Umber Hulks and " +
                                                    "Bulettes.",
            ("slot", N)),
        F("facePlayer", Monsters, "0", "Turns the monster in a slot to face the heroes.", ("slot", N)),
        F("deleteMonster", Monsters, "0", "Removes the monster in a slot.", ("slot", N)),
        F("hideMonster", Monsters, "0", "Hides the monster in a slot.", ("slot", N)),
        F("showMonster", Monsters, "0", "Shows the monster in a slot again.", ("slot", N)),
        F("hideObject", Objects, "0", "Hides the objects with that callName.", ("name", T)),
        F("showObject", Objects, "0", "Shows the objects with that callName.", ("name", T)),
        F("dialogWaitingAt", Talk, "1 or 0", "Is the conversation at that node?", ("node", N)),
        F("startPropAnim", Objects, "0", "Plays an animation on a prop: startPropAnim(\"mineDoor\", \"mndropen.anm\", " +
                                         "-1). The game uses modes -1 and 6.",
            ("prop", T), ("animation", T), ("mode", N)),
        F("stopPropAnim", Objects, "0", "Stops a prop's animation.", ("prop", T)),
        F("propAnimAtEnd", Objects, "1 at the end", "Has the prop's animation finished?", ("prop", T)),
        F("startNPCAnim", Objects, "0", "Plays an animation from an archive on a character: startNPCAnim(\"kolgrim\", " +
                                        "\"kolgrim.lmp\", \"koldeath.anm\", 6).",
            ("npc", T), ("archive", T), ("animation", T), ("mode", N)),
        F("NPCAnimAtEnd", Objects, "1 at the end", "Has the character's animation finished?", ("npc", T)),
        U("addExpandingPool", Objects, "0", "Grows a pool of water under a prop (Signal Tower's thawing dwarf).",
            ("prop", T), ("value", N), ("size", N)),
        F("playerHasItem", Rewards, "how many heroes", "How many heroes carry the item. The first argument isn't used.",
            ("player", N), ("item", T)),
        F("givePlayerItem", Rewards, "0", "Gives every hero the item (\"ring+healthregeneration+3\"); too heavy, and " +
                                          "it drops at the hero's feet.",
            ("item", T), ("flag", N)),
        F("givePlayerExp", Rewards, "0", "Gives every hero experience.", ("amount", N)),
        F("givePlayerGold", Rewards, "0", "Gives every hero gold.", ("amount", N)),
        F("playGotItemSound", Rewards, "0", "Plays the got-an-item sound."),
        F("setInfo", Quests, "0", "Shows a level text with a number in it for 3 seconds (\"RatsLeftMany\", count).",
            ("key", T), ("number", N)),
        F("addHelpMessage", Quests, "0", "Shows a message box: the title and message are text keys.",
            ("title", T), ("message", T)),
        F("addQuest", Quests, "0", "Adds a quest to the Quest Log: the title and description are text keys.",
            ("title", T), ("description", T)),
        F("removeQuest", Quests, "0", "Takes a quest out of the Quest Log.", ("title", T)),
        F("healPlayer", Rewards, "0", "Heals the heroes."),
        F("leaveGame", Game, "0", "Leaves the game."),
        F("endGame", Game, "0", "Ends the game (the credits)."),
        F("endGauntlet", Game, "0", "Ends the Gauntlet."),
        F("clearRecall", Game, "0", "Forgets the recall point."),
        F("startMusic", Sound, "0", "Starts the level's music."),
        F("saveGame", Game, "0", "Opens the save screen."),
        F("saveDone", Game, "1 once saved", "Has the save finished?"),
        F("getv", Flags, "the flag's value", "Reads a story flag.", ("variable", T)),
        F("getNumPlayers", Rewards, "how many", "How many heroes are playing."),
        F("setv", Flags, "0", "Sets a story flag. Story flags are saved with the game.", ("variable", T), ("value", N)),
        F("addv", Flags, "the new value", "Adds to a story flag.", ("variable", T), ("amount", N)),
        F("getRand", Game, "a random number", "A random number: getRand() % 3 is 0, 1 or 2."),
        F("activePlayerIsDwarf", Rewards, "1 or 0", "Is the hero who started the conversation the dwarf?"),
        F("activePlayerIsElf", Rewards, "1 or 0", "Is the hero who started the conversation the elf?"),
        F("gamePaused", Game, "1 or 0", "Is the game paused?"),
        F("levelLoading", Game, "1 or 0", "Is a level loading?"),
        F("setParticle", Camera, "0",
            "Says what a script's particles look like. There are three kinds, 0 to 2, and nothing to see of one before this has been called for it. " +
            "Colour (0 to 255 each, the fourth how solid) and size go from the first values to the second while a particle lives. " +
            "Life: 0 to 3, for 10, 25, 50 or 75 frames. Style and picture: 1 and 4 are the game's splinters of ice. " +
            "addParticleOnObject lets them fly.",
            ("kind", N), ("red", N), ("green", N), ("blue", N), ("solid", N), ("red at the end", N), ("green at the end", N),
            ("blue at the end", N), ("solid at the end", N), ("size", N), ("size at the end", N), ("fall (below 0: down)", N),
            ("life", N), ("style", N), ("picture", N)),
        F("addParticleOnObject", Camera, "0",
            "Lets one particle fly, of a kind setParticle has described: from so far off the object with that callName, so fast each way.",
            ("kind", N), ("object", T), ("x", N), ("y", N), ("z", N), ("speed along x", N), ("speed along y", N), ("speed along z", N)),
        F("setNoCollide", Objects, "0", "Turns an object's collision off (1) or on (0).", ("object", T), ("value", N)),
        F("shakeCamera", Camera, "0", "Shakes the camera.", ("amount", N)),
        F("deleteObjects", Objects, "0", "Removes the objects with that callName.", ("name", T)),
        F("hidePlayers", Camera, "0", "Hides (1) or shows (0) the heroes.", ("hide", N)),
        F("checkPlayerAlive", Rewards, "1 or 0", "Is a hero alive?"),
        F("setBestActivePlayer", Rewards, "0", "Picks the hero who leads the conversation."),
        U("decayPlayerLights", Camera, "0", "Dims or brightens the heroes' lights (Crypt 2).",
            ("rate", N), ("light", N), ("delta", N)),
        F("checkMonstersLeft", Monsters, "1 or 0", "Is any monster in the level still alive? (the Gauntlet's exit)"),
        F("forceMutexRelease", Tasks, "0", "Lets another script take the camera or conversation."),
    };

    private static readonly Dictionary<string, ScriptNative> ByName =
        Natives.ToDictionary(n => n.Name, StringComparer.Ordinal);

    /// <summary>
    /// The one native the US game (SLUS_200.35) doesn't have: it runs 60 frames a second, so its scripts have no times to convert. Its table
    /// at 0x232788 is the EU one's without it. A script that calls a native the game lacks crashes it: the interpreter jumps to the function's
    /// address without looking (0x1031A8), and that is 0.
    /// </summary>
    public const string ScaledTime = "getScaledTime";

    /// <summary>True when this version of the game has the native called <paramref name="name"/>.</summary>
    public static bool IsIn(string name, BgdaVersion version) =>
        ByName.ContainsKey(name) && (version != BgdaVersion.Us || name != ScaledTime);

    /// <summary>What to say about a call of <see cref="ScaledTime"/> in a level for the US game.</summary>
    public const string NoScaledTime =
        "The US game has no getScaledTime (it runs 60 frames a second, so its times need no converting) and crashes when a script calls it.";

    /// <summary>All 83 natives, in the game's table order.</summary>
    public static IReadOnlyList<ScriptNative> All => Natives;

    /// <summary>The native called <paramref name="name"/> (exactly: names are case-sensitive), or null.</summary>
    public static ScriptNative? Find(string name) => ByName.TryGetValue(name, out var native) ? native : null;

    /// <summary>
    /// The parameters of <paramref name="name"/>, or null when their meanings aren't known (the Script view then
    /// shows its calls read-only).
    /// </summary>
    public static IReadOnlyList<ScriptParameter>? ParametersOf(string name) =>
        ByName.TryGetValue(name, out var native) && native.IsChecked ? native.Parameters : null;

    private static ScriptNative F(string name, string group, string returns, string summary,
        params (string Name, ScriptValueKind Kind)[] parameters) =>
        new(name, group, P(parameters), returns, summary);

    private static ScriptNative U(string name, string group, string returns, string summary,
        params (string Name, ScriptValueKind Kind)[] parameters) =>
        new(name, group, P(parameters), returns, summary, IsChecked: false);

    private static ScriptParameter[] P(params (string Name, ScriptValueKind Kind)[] parameters) =>
        parameters.Select(p => new ScriptParameter(p.Name, p.Kind)).ToArray();
}
