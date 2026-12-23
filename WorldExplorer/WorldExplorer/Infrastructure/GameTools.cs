using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldExplorer.Infrastructure;

/// <summary>
/// A game-specific tool. The ones that work on a whole file are listed in the Tools menu, the toolbar's Tools
/// drop-down and on the start page; the script tools are offered where a script is: its right-click menu in the
/// explorer and the Script view's buttons.
/// </summary>
public sealed class GameTool
{
    public GameTool(string id, string name, string summary, string description, string iconKey, bool needsScript,
        params GameOption[] games)
    {
        Id = id;
        Name = name;
        Summary = summary;
        Description = description;
        IconKey = iconKey;
        NeedsScript = needsScript;
        Games = games;
    }

    /// <summary>Passed as the parameter of <see cref="AppCommands.RunTool"/>.</summary>
    public string Id { get; }

    public string Name { get; }

    /// <summary>What it is for, in a line: shown with the name. <see cref="Description"/> is the whole of it.</summary>
    public string Summary { get; }

    public string Description { get; }
    public string IconKey { get; }

    /// <summary>
    /// The tool works on the script (.scr) selected in the explorer, so it isn't listed with the others (see
    /// <see cref="GameTools.For"/>).
    /// </summary>
    public bool NeedsScript { get; }

    public IReadOnlyList<GameOption> Games { get; }

}

/// <summary>Which tools exist for which game.</summary>
public static class GameTools
{
    public const string ExecutableTuning = "ExecutableTuning";
    public const string SaveGameEditor = "SaveGameEditor";
    public const string ScriptRewards = "ScriptRewards";
    public const string InsertReward = "InsertReward";
    public const string Da2ExecutableTuning = "Da2ExecutableTuning";
    public const string Da2BuildIso = "Da2BuildIso";
    public const string MenuVideos = "MenuVideos";
    public const string MapRandomizer = "MapRandomizer";
    public const string BuildArea = "BuildArea";

    // Reverse-engineered against Baldur's Gate: Dark Alliance (PAL SLES-506.72) and
    // Dark Alliance II (USA SLUS-206.75 v1.03, with its three-player mod). The order is the menu's.
    // The script tools work on both games' level scripts (Dark Alliance II's have the same format
    // and reward commands).
    public static IReadOnlyList<GameTool> All { get; } = new[]
    {
        new GameTool(ExecutableTuning, "Executable Tuning",
            "Change levelling, heroes, spells, items, shops and monsters, or add new ones.",
            "XP per level, starting stats, feats and spells, monster HP, three players and difficulty, " +
            "written to a copy of the game executable (SLES_506.72, or SLUS_200.35 for the US version).",
            "Icon.Tools", needsScript: false, GameOption.DarkAlliance),
        new GameTool(Da2ExecutableTuning, "Executable Tuning",
            "Change levelling, heroes, spells, items, loot and monsters.",
            "XP per level and kill XP, starting stats, feats and spells (with feat prices), items, shops and loot, " +
            "monster HP, three players and difficulty, placed creatures and levels, saved as the PCSX2 cheat file " +
            "of the game (SLUS-20675_B0859096.pnach) with the three-player mod.",
            "Icon.Tools", needsScript: false, GameOption.DarkAlliance2),
        new GameTool(SaveGameEditor, "Save Game Editor",
            "Change the characters and enemies in a saved game.",
            "Difficulty, character stats and enemy HP in a memory-card save export (.psu).",
            "Icon.Save", needsScript: false, GameOption.DarkAlliance),
        new GameTool(MenuVideos, "Menu Videos",
            "Put your own videos behind the main menu.",
            "New moving pictures behind the main menu and character select: bring in your own video or pictures for " +
            "each, fitted and encoded the way the game plays them (PMAINMNU.LMP and its .SMG stream files; uses ffmpeg).",
            "Icon.Play", needsScript: false, GameOption.DarkAlliance),
        new GameTool(MapRandomizer, "Map Randomizer",
            "Shuffle items, chests and monsters for a fresh game.",
            "New places for each level's quest items, chests and containers, urns and monster groups, from a seed, " +
            "with every story step still in its original order: writes randomized copies of the level GOBs " +
            "(and of the disc image) and a spoiler log.",
            "Icon.Refresh", needsScript: false, GameOption.DarkAlliance),
        new GameTool(BuildArea, "Build Area",
            "Make a new level, or add to one.",
            "New levels, and building on them: a level starts as a copy of another or as an empty floor, takes pieces " +
            "from any level, gets a way to and from another level, holes in its floor, and a floor repainted for its " +
            "furniture. Written to a work folder as NAME.GOB and NAME.TEX.",
            "Icon.View.Level", needsScript: false, GameOption.DarkAlliance),
        new GameTool(Da2BuildIso, "Build Three-Player ISO",
            "Make the disc image three-player games are played from.",
            "Make or update the [3P] copy of the disc image the three-player mod plays from: the multitap driver " +
            "and the Dark Alliance 1 files of the DA1 heroes and bosses added.",
            "Icon.Kind.Archive", needsScript: false, GameOption.DarkAlliance2),
        new GameTool(ScriptRewards, "Edit Script Rewards",
            "Change the gold, XP and items a level's script gives.",
            "Change the gold, XP and item rewards in a level script. Works on the .scr selected in the explorer.",
            "Icon.Kind.Script", needsScript: true, GameOption.DarkAlliance, GameOption.DarkAlliance2),
        new GameTool(InsertReward, "Insert Reward at Call Site",
            "Give a reward at a chosen moment in a level's script.",
            "Add gold, XP or item rewards just before a call in a level script. Works on the .scr selected " +
            "in the explorer.",
            "Icon.Add", needsScript: true, GameOption.DarkAlliance, GameOption.DarkAlliance2),
    };

    /// <summary>
    /// The tools listed for <paramref name="game"/> in the Tools menus and on the start page: not the script
    /// tools, which only work on the script selected (they are in its right-click menu and the Script view).
    /// </summary>
    public static IReadOnlyList<GameTool> For(GameOption game) =>
        All.Where(tool => tool.Games.Contains(game) && !tool.NeedsScript).ToList();

    public static bool IsAvailable(string toolId, GameOption game) =>
        All.Any(tool => tool.Id == toolId && tool.Games.Contains(game));

    public static GameTool? Find(string? toolId) =>
        All.FirstOrDefault(tool => string.Equals(tool.Id, toolId, StringComparison.Ordinal));
}
