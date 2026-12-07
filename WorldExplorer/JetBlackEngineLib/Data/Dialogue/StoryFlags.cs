// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/StoryFlags.cs
//
// Dark Alliance remembers a story's progress in a fixed table of 115 flags in the executable (0x002ACBB0:
// {name, value} pairs, saved with the game). Scripts read and set them with getv and setv, dialogue with @flag
// and #flag, objects with key=@flag and exclamation=flag. A flag that isn't in the table can't be set, so a
// new quest has to use flags the game doesn't.
//
// No shipped script, dialogue, object or executable code uses six of them. Lortimer's quest (the Abode of
// Shells) took four (cryptKey1, gotGariksMessage, mine1Clear, mine2Clear), so two are left.
// ═══════════════════════════════════════════════════════════════════════════════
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

    /// <summary>The flags free for a new quest.</summary>
    public static IEnumerable<string> Free => UnusedByGame.Except(UsedByLortimersQuest);

    public static bool IsFlag(string name) => All.Contains(name);

    /// <summary>A note for the flag's entry in a list, e.g. "free" or "Lortimer's quest", or "".</summary>
    public static string Note(string name) =>
        UsedByLortimersQuest.Contains(name) ? "Lortimer's quest" : UnusedByGame.Contains(name) ? "free" : "";

    /// <summary>The flags in list order: the free ones first, then the rest as the table has them, once each.</summary>
    public static IEnumerable<string> ForPicking() => Free.Concat(All.Where(f => !Free.Contains(f))).Distinct();
}
