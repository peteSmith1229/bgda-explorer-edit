// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/StoryFlags.cs
//
// Dark Alliance remembers a story's progress in a fixed table of 115 flags in the executable (0x002ACBB0:
// {name, value} pairs, saved with the game). Scripts read and set them with getv and setv, dialogue with @flag
// and #flag, objects with key=@flag and exclamation=flag. A flag that isn't in the table can't be set, so a
// new quest has to use flags the game doesn't, or flags an executable adds.
//
// No shipped script, dialogue, object or executable code uses six of them. Lortimer's quest (the Abode of
// Shells) took four (cryptKey1, gotGariksMessage, mine1Clear, mine2Clear), so two are left.
//
// More story flags (Executable Tuning: Story Flags; BgdaExecutable.MoreFlags.cs) adds up to 20 with names of their own,
// kept in the save like the game's. They are only flags with the executable that has them, so every check here takes
// the names the executable adds as "added" (null or empty: the game's 115 only). The game finds a flag by its exact
// name (strcmp): Quest01 is not quest01.
//
// karneDead is in the table twice. Set and get reach the first; the save writes both, the second always 0, and loading
// sets them back by name in order, so the second sets the first back to 0: karneDead never survives a save and load.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Dialogue;

public static class StoryFlags
{
    /// <summary>The executable's flags, in table order (karneDead is in it twice; the game finds the first).</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        "PLAY_firstDrink", "PLAY_firstRecall", "SLEY_Toggle", "SLEY_MetOnce", "SLEY_KingDeadTalk", "SLEY_TalkAtTemple",
        "SLEY_Untangled", "SLEY_EnteredChelimb1", "SLEY_EnteredTemple", "SLEY_AgreeBog", "SLEY_LKBattleInit",
        "SLEY_KilledKing", "SLEY_TempleKey", "SLEY_ElBattleInit", "SLEY_EldrithDead", "SLEY_PhaseTwo", "KELD_Toggle",
        "KELD_FirstTalk", "KELD_ExitKey", "alythToggle", "ethonToggle", "jherekToggle", "knowIpswitch",
        "knowAboutMedallion", "haveMedallion", "medalQuestComplete", "HOO_KnowAboutKeisen", "HOO_QuestComplete",
        "NEB_Quest", "NEB_HaveBottle", "NEB_QuestComplete", "KAE_HaveSpice", "KAE_KnowAboutSpice", "KAE_QuestComplete",
        "altCryptEntrance", "altThievesEntrance", "altSewerEntrance", "bugbearCutScene", "cellarDoor", "sewerKey",
        "sewerKey2", "ratMission", "allRatsKilled", "allTutRatsKilled", "givenRatReward", "heardAboutBeholder",
        "ethonKidnapped", "ethonCellKey", "ethonRescued", "heardAboutKidnap", "alythGivesRewardForRescue",
        "ethonGivesReward", "orbDestroyed", "spokenToGarik", "gotGariksMessage", "acceptGarikMission",
        "refusedGarikMission", "karneBattleInit", "karneDead", "xantamBattleInit", "killedXantam", "enteredSewers",
        "enteredTemple", "cryptKey1", "talkedToFayed", "enteredTemple2", "fayedStiffUpperLip", "guildKey",
        "guildKeyActive", "cryptPallOpen", "cryptPallWasOpen", "karneCut1", "karneCut2", "ethonCellCut",
        "garikCutScene", "karneDead", "interplayRules", "BART_Toggle", "BART_PraiseForXantam", "BART_TheifComment",
        "BART_OrbComment", "mineCampVirgin", "mineDoorOpen", "seenMine1", "seenMine2", "mine1Clear", "mine2Clear",
        "mine3Clear", "TORR_GotBurneyeMission", "TORR_TowerWasLit", "TORR_GuyDefrosted", "TORR_GotMineKey",
        "TORR_GotGearMission", "TORR_GotGear1", "TORR_GotGear2", "TORR_GotGear3", "TORR_GearMissionComplete",
        "TORR_TookMineMission", "TORR_MinesClear", "TORR_AwardedForMines", "BRO_GotKeyAndHorn", "BRO_SawMe",
        "BRO_HeardAboutCiraxis", "KOL_SearchedForTorch", "KOL_SearchedForFlint", "KOL_OfferedFlask", "KOL_GotFlask",
        "KOL_GotTorch", "KOL_GotFlint", "KOL_Dead", "ciraxisDead", "talkedToIlivarra", "killedIlivarra",
        "iceSheetBroken", "bowEquipped"
    };

    /// <summary>The flags nothing in the shipped game uses.</summary>
    public static readonly IReadOnlyList<string> UnusedByGame = new[]
    {
        "gotGariksMessage", "cryptKey1", "BART_TheifComment", "mine1Clear", "mine2Clear", "mine3Clear"
    };

    /// <summary>The unused flags Lortimer's quest (the Abode of Shells) has taken.</summary>
    public static readonly IReadOnlyList<string> UsedByLortimersQuest = new[]
    {
        "cryptKey1", "gotGariksMessage", "mine1Clear", "mine2Clear"
    };

    /// <summary>The flag that never survives a save and load (it is in the table twice).</summary>
    public const string LostOnLoad = "karneDead";

    /// <summary>The flags free for a new quest.</summary>
    public static IEnumerable<string> Free => UnusedByGame.Except(UsedByLortimersQuest);

    public static bool IsFlag(string name) => All.Contains(name);

    /// <summary>True when <paramref name="name"/> is one of the game's flags or one of <paramref name="added"/> (exact names, as the game compares them).</summary>
    public static bool IsFlag(string name, IEnumerable<string>? added) => IsFlag(name) || added != null && added.Contains(name);

    /// <summary>True when <paramref name="name"/> isn't one of the game's flags but is one of <paramref name="added"/>.</summary>
    public static bool IsAdded(string name, IEnumerable<string>? added) => !IsFlag(name) && added != null && added.Contains(name);

    /// <summary>
    /// The flag <paramref name="name"/> differs from only in capitals (the game's or an added one), or null: the game compares
    /// names exactly, so "Quest01" is no flag when "quest01" is.
    /// </summary>
    public static string? SameButCapitals(string name, IEnumerable<string>? added = null) =>
        All.Concat(added ?? Array.Empty<string>())
            .FirstOrDefault(f => f != name && string.Equals(f, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Why <paramref name="name"/> is no flag, to follow "which": "isn't one of the game's 115 story flags (or the 20 the
    /// executable adds), so the game has nowhere to keep it.", with the flag it differs from only in capitals, or a word that no
    /// executable was at hand to say which flags it adds (<paramref name="added"/> null).
    /// </summary>
    public static string WhyNoFlag(string name, IReadOnlyCollection<string>? added)
    {
        var count = added?.Count(f => !IsFlag(f)) ?? 0;
        var text = $"isn't one of the game's {All.Count} story flags" + (count > 0 ? $" or the {count} the executable adds" : "") +
                   ", so the game has nowhere to keep it.";
        if (SameButCapitals(name, added) is { } other) return text + $" The game compares names exactly: did you mean {other}?";
        return added == null
            ? text + " (No executable was at hand to say which flags it adds: More story flags, Executable Tuning's Story Flags tab.)"
            : text;
    }

    /// <summary>A note for the flag's entry in a list, e.g. "free" or "Lortimer's quest", or "".</summary>
    public static string Note(string name) =>
        UsedByLortimersQuest.Contains(name) ? "Lortimer's quest" : UnusedByGame.Contains(name) ? "free"
        : name == LostOnLoad ? "lost on loading a save" : "";

    /// <summary><see cref="Note(string)"/>, and "added" for a flag of <paramref name="added"/> that isn't the game's.</summary>
    public static string Note(string name, IEnumerable<string>? added) => IsAdded(name, added) ? "added" : Note(name);

    /// <summary>The flags in list order: the free ones first, then the rest as the table has them, once each.</summary>
    public static IEnumerable<string> ForPicking() => Free.Concat(All.Where(f => !Free.Contains(f))).Distinct();

    /// <summary>
    /// The flags in list order with the ones the executable adds: those first (in their order), then the free ones, then the
    /// rest as the table has them, once each.
    /// </summary>
    public static IEnumerable<string> ForPicking(IEnumerable<string>? added) =>
        (added ?? Array.Empty<string>()).Where(f => !IsFlag(f)).Concat(ForPicking()).Distinct();
}
