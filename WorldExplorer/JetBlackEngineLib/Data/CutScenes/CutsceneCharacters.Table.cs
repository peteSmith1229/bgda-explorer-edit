// ═══════════════════════════════════════════════════════════════════════════════
// GENERATED FILE — do not edit by hand. Made by make_cutscene_characters.py (BGDA_patches/cutscene-preview-1/tools)
// from the stock SLES_506.72 (PAL, md5 34874fe1aaed80fe52ad3911a7f304aa).
//
// What the object factory FUN_00121648 makes of every class of character, in every level, and what its SetState(0) and (1) play, from
// running the game's own code. See CutsceneCharacters.cs.
// ═══════════════════════════════════════════════════════════════════════════════
namespace JetBlackEngineLib.Data.CutScenes;

public static partial class CutsceneCharacters
{
    private static readonly CutsceneCharacter[] Table =
        {
            new("Bartender", "bartend.lmp", "bartender.vif", "idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("ShopKeep", "bartley.lmp", "shopkeep1.vif", "idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Ethon", "ethon.lmp", "ethon.vif", "idle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Fayed", "fayed.lmp", "fayed.vif", "fayedidle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Garik", "garik.lmp", "garik.vif", "jherek_idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Bartley", "bartley.lmp", "shopkeep1.vif", "idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Drunk", "drunk.lmp", "drunk.vif", "lortfidget.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Lecher", "nebbish.lmp", "nebbish.vif", "nbsh_idle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Uncle", "uncle.lmp", "uncle.vif", "iamjuan.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("CaravanGuard", "cguard.lmp", "caravang.vif", "sitting.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Hoochie", "hoochie.lmp", "hoochie.vif", "hch_idle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Peyton", "bartend.lmp", "bartender.vif", "idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Branoch", "branoch.lmp", "branoch.vif", "branidle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Brogan", "brogan.lmp", "brogan.vif", "broganidle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Torrgeir", "torrgeir.lmp", "tor.vif", "torridle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Kolgrim", "kolgrim.lmp", "kolgrim.vif", "kol_idle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Thief1", "thief1.lmp", "thief_1.vif", "thv1_idle1.anm", "walk.anm", true, true, 120, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Thief2", "thief2.lmp", "thief_2.vif", "thv2_idle.anm", "walk.anm", true, true, 120, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Thief3", "thief3.lmp", "thv3.vif", "thv3_idle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("NPCGuard1", "watchmen.lmp", "watchman1.vif", "wm_idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("NPCGuard2", "watchmen.lmp", "watchman2.vif", "wm_idle1.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Sleyvas", "sleyvas.lmp", "sleyvas.vif", "sleyvas_idle1.anm", "walk.anm", true, true, 60, 42, 1.25, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Keledon", "keledon.lmp", "keledon.vif", "kldidle.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Guard", "watchmen.lmp", "watchman1.vif", "wm_idle1.anm", "walk.anm", true, true, 60, 20, 1, 0.8, 72, 0, 0.3, 0x1, "wm_idle1 walk wm_talk"),
            new("AmbientRat", "ratsmall.lmp", "rat_ambient_brown.vif", "rat_ambient_idleb.anm", "rat_ambient_run.anm", true, false, 70, 8, 1, 1.5, 72, 0, 0.1, 0x0, "rat_ambient_idlea rat_ambient_idleb rat_ambient_run rat_ambient_squished"),
            new("Beholder", "beholder.lmp", "xantamtalk.vif", "idle1.anm", null, false, false, 80, 50, 1.5, 0.5, 72, 16, 0.3, 0x0, "bite death fire disintigrate lightning hit idle1 lickeye talktest facetest tongelash yawn xntmidle"),
            new("BlackSteelGolem", "g_bsteel.lmp", "blksteel_golem.vif", "sleeping.anm", null, false, false, 100, 20, 1, 0.5, 72, 0, 0.3, 0x0, "attack1 attack2 death hitreaction shutdown sleeping startup walk walk2 walkattak1 walkattak2 walkattak3 idle1 idle2"),
            new("BrassGolem", "g_brass.lmp", "brassgolem.vif", "sleeping.anm", null, false, false, 80, 25, 1, 0.5, 72, 0, 0.1, 0x0, "attak1 death hitreaction idle1 idle2 poisonbreath sleeping wakeup walk idle1_to_idle2"),
            new("BronzeGolem", "g_bronze.lmp", "bronze.vif", "sleep.anm", null, false, false, 60, 25, 1, 0.5, 72, 0, 0.3, 0x0, "attak1 death hitreaction idle1 idle2 poisonbreath sleep awake walk"),
            new("BugBear", "bugbear.lmp", "bugbear.vif", "idle1a.anm", "walkslow.anm", true, false, 40, 18, 1, 0.7, 72, 0, 0.3, 0x26, "idle_1 idle_2 idle1a walkslow atack atack2 hit death death2 walkfast run bgbr16"),
            new("Bulette", "bulette.lmp", "bulette.vif", "bu_digout.anm", "bu_walkbitefast.anm", false, false, 140, 30, 0.45, 0.5, 72, 0.2, 0.3, 0x0, "bu_attack bu_death bu_digout bu_digunder bu_hit bu_idle bu_idle_a bu_roar bu_turn_left bu_turn_right bu_under bu_walk bu_walkbite bu_attack2 bu_walkbitefast bu_walkfastleft bu_walkfastright"),
            new("Cat", "cat.lmp", "cata.vif", "cat_idlea.anm", "cat_walk.anm", true, false, 20, 10, 1.91, 0.5, 72, 0, 0.5, 0x0, "cat_gallop cat_gallopleft cat_gallopright cat_idlea cat_idleb cat_sitidlea cat_sitidleb cat_sitidlec cat_walk cat_walkleft cat_walkright"),
            new("DisplacerBeast", "dbeast.lmp", "dbeast.vif", "idle_1a.anm", "run.anm", true, false, 180, 25, 0.6, 0.7, 72, 0, 0.3, 0x0, "attack1 attack2 attack3 death death2 hit idle_1 idle_1a idle_2 run turnleft turnright walk"),
            new("Dragon", "dragon.lmp", "dragona.vif", "idle1.anm", null, false, false, 500, 40, 1, 0.4, 72, 0, 0.1, 0x0, "atakclose awake blow_ice blow_ice_l blow_ice_r blow_ice_md dead death hit hover idle1 idle1toidle2 idle2 landing roar sleeping takeoff atakjump"),
            new("DrowFemale", "drow_f.lmp", "drowfemale.vif", "idle1.anm", "walk.anm", true, false, 60, 14, 1, 1, 72, 0, 0.3, 0xAA, "attack death magic run hitreaction idle1 idle1a idle2 walk"),
            new("DrowMale", "drow_m.lmp", "darkmale.vif", "idle1.anm", "walk.anm", true, false, 60, 14, 1, 1, 72, 0, 0.3, 0x12030, "attak1 crossbow_fire crossbow_idle1 crossbow_idle2 death deathxbow hitreact idle1 idle1a idle2 jog magic walk"),
            new("DrowRider", "drow_r.lmp", "darkrider.vif", "idle1.anm", "walk.anm", true, false, 120, 30, 1, 0.5, 72, 0, 0.3, 0x12022, "attack1 death hit idle1 idle2 rearup run run_attack walk walk_turnl walk_turnr"),
            new("Eldrith", "eldrith.lmp", "eldrith.vif", "idle1.anm", null, false, false, 110, 20, 1, 0.5, 72, 0, 0.3, 0x0, "atak1 atak2center atak2left atak2right atak3 attackseq attackseqb block hit removehelm reputhelm swordreturn transform eyesready idle1 idle2 idle3 idle_eyes idle_talk walk1 walk_2 kick shieldbash"),
            new("FireElemental", "fireele.lmp", "fire.vif", "fire_idle.anm", "fire_move.anm", true, false, 60, 20, 1, 0.8, 72, 0, 0.3, 0x0, "fire_attacka fire_death fire_hitreaction fire_idle fire_move fire_shoot"),
            new("FrostGiant", "fgiant.lmp", "frostg.vif", "idle1.anm", "walk.anm", true, false, 140, 40, 1, 0.9, 120, 0, 0.3, 0x0, "attack1 attack2 death hit idle1 idle2 roar stomp throw walk"),
            new("DeadDwarf", "kolgrim.lmp", "kolgrim.vif", "kol_talk.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, ""),
            new("Gargoyle", "gargoyle.lmp", "gargoyle.vif", "garg_idle1.anm", null, false, false, 150, 12, 1, 1.8, 72, 0, 0.3, 0x0, "garg_atak garg_awake garg_death garg_fly garg_hit garg_idle1 garg_idle2 garg_sit"),
            new("GasSpore", "spore.lmp", "spore.vif", "spore_bob.anm", null, false, false, 0, 15, 1, 0.4, 72, 0, 0.3, 0x0, "spore_bobidlea spore_bobidleb spore_bob spore_pop spore_silly"),
            new("GelCube", "cube.lmp", "gcube.vif", "gcube_idle.anm", "gcube_move.anm", true, false, 15, 44, 1, 0.4, 100, 0, 0.3, 0xC, "gcube_idle gcube_move gcube_attacka gcube_hitreaction gcube_death gcube_attackb gcube_attackc gcube_shoot gcubeprojectile_shot"),
            new("GiantRat", "ratgiant.lmp", "giant_rat_brown.vif", "giant_rat_idlea.anm", "giant_rat_run.anm", true, false, 135, 17.1, 0.95, 1.2, 72, 0, 0.3, 0x0, "giant_rat_idlea giant_rat_idleb giant_rat_run giant_rat_runleft giant_rat_runright giant_rat_death giant_rat_attack giant_rat_hitreaction giant_rat_walk giant_rat_walkleft giant_rat_walkright"),
            new("GhostMale", "gtman1.lmp", "man1.vif", "manidle_1.anm", "manwalk_1.anm", true, false, 50, 20, 1, 0.8, 72, 0, 0.3, 0x4200, "manidle_1 manwalk_1"),
            new("Gnoll", "gnoll.lmp", "gnoll.vif", "idle1.anm", "walk.anm", true, false, 100, 18, 1, 1.2, 72, 0, 0.3, 0x3C, "death hit hit2 run attack1 attack2 attack3 idle1 idle2 walk"),
            new("Karne", "karne.lmp", "karne.vif", "krn_idle1.anm", "krn_walk.anm", true, false, 60, 18, 1, 0.7, 72, 0, 0.3, 0x0, "krn_attack1 krn_attack2 krn_death krn_hit krn_idle1 krn_idle2 krn_lastthrow krn_run krn_sheeth krn_talk krn_unsheeth krn_walk krn_parry krn_smokebomb"),
            new("Kobold", "kobold.lmp", "kobold.vif", "kobold_idle2.anm", "kobold_walk.anm", true, false, 60, 12, 1, 1.4, 72, 0, 0.3, 0x641, "kobold_idle1 kobold_idle2 kobold_idle3 kobold_walk kobold_run kobold_atak kobold_atak2 kobold_atak3 kobold_hit kobold_death kobold_death2 kobold_death3 kobold_spearattack kobold_knkdown"),
            new("KoboldShaman", "kshaman.lmp", "kbshaman.vif", "idle1.anm", "walk.anm", true, false, 60, 12, 1, 1.4, 72, 0, 0.3, 0x2, "attak1 attak2 dead death hit idle1 idle2 run walk"),
            new("Lilivarra", "lilvarra.lmp", "lilivarra.vif", "lili_idle1.anm", "lili_walk.anm", true, false, 60, 14, 1, 0.5, 72, 0, 0.3, 0x1, "lili_attak1 lili_attak2 lili_attak3 lili_idle1 lili_idle2 lili_talk lili_walk lili_run lili_hit suicide"),
            new("Lizardman", "lizardm.lmp", "lizardman.vif", "liz_idle1.anm", "liz_walk.anm", true, false, 60, 15, 1, 0.8, 72, 0, 0.1, 0x1, "liz_dead1 liz_dead2 liz_death1 liz_death2 liz_idle1 liz_idle2 liz_ohw_attak liz_kick liz_ohw_hit liz_run liz_spear_hit liz_spearchuk liz_walk liz_firechuk liz_magic"),
            new("Minotaur", "minotaur.lmp", "minotaur.vif", "mino_idleb.anm", "mino_walk.anm", true, false, 65, 20, 1, 0.3, 72, 0, 0.3, 0x0, "mino_idlea mino_idleb mino_idlec mino_walk mino_charge mino_charge_attack mino_attacka mino_attackb mino_hitreaction mino_death mino_death2"),
            new("Ogre", "ogre.lmp", "ogre.vif", "idle_1.anm", "walk1.anm", true, false, 50, 20, 0.95, 0.5, 72, 0, 0.3, 0x2B0, "attack1 attack2 attack3 attack4 death death2 hit hit2 smellmeat walk walk1 walk2 idle_1 idle_2 runogre throw"),
            new("OnyxGolem", "g_onyx.lmp", "onyx.vif", "idle1.anm", null, false, false, 100, 25, 1, 0.5, 72, 0, 0.3, 0x0, "breath death hit attack1 attack2 idle1 idle2 inhale walk"),
            new("Sessth", "sessth.lmp", "sessth.vif", "sess_idle1.anm", "sess_walk.anm", true, false, 80, 25, 1, 0.5, 72, 0, 0.1, 0x0, "sess_attack1 sess_attack2 sess_dead sess_death sess_hit sess_idle1 sess_idle2 sess_run sess_walk"),
            new("Skeleton", "skeleton.lmp", "skeleton.vif", "skeleton_sw_idle.anm", "skeleton_sw_walk.anm", true, false, 40, 15, 1, 0.5, 72, 0, 0.3, 0x8, "skeleton_sw_idle skeleton_sw_walk skeleton_sw_jog skeleton_sw_attack skeleton_sw_attackb skeleton_sw_hitreaction skeleton_sw_cheer skeleton_sw_rise skeleton_b_attack skeleton_b_hitreaction skeleton_b_idle skeleton_b_jog skeleton_b_walk"),
            new("Slime", "slime.lmp", "slime.vif", "slime_idle.anm", "slime_move.anm", true, false, 80, 16.95, 0.847, 2, 100, 0, 0.3, 0x0, "slime_idle slime_move slime_attacka slime_hitreaction slime_death slime_attackb slimeprojectile_shot"),
            new("SmallSpider", "spider.lmp", "spider.vif", "idle_1.anm", "walk.anm", true, false, 50, 15, 0.5, 0.4, 72, 0, 0.3, 0x0, "idle_1 walk attack1 hit death run idle_2"),
            new("Spider", "spider.lmp", "spider.vif", "idle_1.anm", "walk.anm", true, false, 80, 48, 1, 0.7, 72, 0, 0.3, 0x0, "idle_1 walk attack1 hit death run idle_2"),
            new("SteelGolem", "g_steel.lmp", "steelgolem.vif", "sg_idle2.anm", null, false, false, 75, 40, 1, 0.5, 72, 0, 0.01, 0x0, "sg_atak1 sg_stomp sg_atak2 sg_death sg_hit sg_idle2 sg_walk"),
            new("TownDwarf", "dwarf_m.lmp", "dwarf_1.vif", "dwarf_1_idle1.anm", "dwarf_1_walk.anm", true, true, 30, 20, 1, 0.8, 72, 0, 0.1, 0x1, "dwarf_1_idle1 dwarf_1_idle2 dwarf_1_idle3_talk dwarf_1_idle4_listen dwarf_1_walk"),
            new("TownFemale1", "twoman1.lmp", "woman1.vif", "w1_idle1.anm", "w1_walk1slow.anm", true, true, 30, 20, 1, 0.8, 72, 0, 0.3, 0x6, "w1_idle1 w1_idle2 w1_walk1fast w1_walk1slow w1_walk2fast w1_walk2slow"),
            new("TownFemale2", "twoman2.lmp", "woman2.vif", "w2_idle1.anm", "w2_walk1.anm", true, true, 45, 20, 1, 0.8, 72, 0, 0.3, 0x0, "w2_idle1 w2_idle2 w2_walk1 w2_walk2"),
            new("TownMale1", "tman1.lmp", "man1.vif", "manidle_1.anm", "manwalk_1.anm", true, true, 60, 20, 1, 0.8, 72, 0, 0.3, 0x5, "manidle_1 manwalk_1"),
            new("Thief", "thief.lmp", "thief.vif", "idle1b.anm", "walk.anm", true, false, 70, 15, 1, 0.7, 72, 0, 0.3, 0x21C3, "idle1 idle1a idle1b idle2 attack1 attack2 tknife_idle1 tknife_idle2 tknife_attack walk run hit death"),
            new("Umberhulk", "uhulk.lmp", "hulk1.vif", "hulk_idle1.anm", "hulk_walk.anm", true, false, 60, 40, 0.8, 0.7, 72, 0, 0.1, 0x0, "hulk_attack1 hulk_attack2 hulk_attack3 hulk_dead hulk_death hulk_hit hulk_idle1 hulk_idle2 hulk_idle2a hulk_walk hulk_run"),
            new("Wolf", "wolf.lmp", "wolf_winter.vif", "wolf_idlea.anm", "wolf_walk.anm", true, false, 60, 20, 0.9, 0.8, 72, 0, 0.3, 0x0, "wolf_idlea wolf_idleb wolf_idlec wolf_lay wolf_sit wolf_walk wolf_run wolf_runleft wolf_runright wolf_attacka wolf_coneofcold wolf_hitreaction wolf_death"),
            new("Yeti", "yeti.lmp", "yeti.vif", "yeti_idlea.anm", "yeti_walk.anm", true, false, 60, 20, 1, 0.5, 96, 0, 0.3, 0x0, "yeti_idlea yeti_idleb yeti_idlec yeti_walk yeti_run yeti_attacka yeti_attackb yeti_throw yeti_hitreaction yeti_death yeti_death2"),
            new("Zombie", "zombie.lmp", "zombie.vif", "z_idle1a.anm", "z_walk2.anm", true, false, 45, 12, 1, 0.7, 72, 0, 0.3, 0x3, "z_idle1 z_idle1a z_idle2 z_walk1 z_walk2 z_walk3 z_walk4 z_run torsocrawl z_attack1 z_hitreact z_death1 z_death2 z_death3 z_death4 z_crawldeath swzomb_throw1 swzomb_throw2"),
        };

    /// <summary>The classes that are different in one level.</summary>
    private static readonly (string Level, CutsceneCharacter Character)[] InLevels =
        {
            ("crypt2", new("Thief3", "thief3.lmp", "thv3.vif", "thv3_dead.anm", "walk.anm", true, true, 60, 12, 1, 0.5, 72, 0, 0.1, 0x0, "")),
            ("icecave3", new("Dragon", "dragon.lmp", "dragona.vif", "idle1.anm", null, false, false, 500, 40, 0.8, 0.4, 72, 0, 0.1, 0x0, "atakclose awake blow_ice blow_ice_l blow_ice_r blow_ice_md dead death hit hover idle1 idle1toidle2 idle2 landing roar sleeping takeoff atakjump")),
            ("cuttown", new("Karne", "tkarne.lmp", "karne.vif", "krn_idle1.anm", "krn_walk.anm", true, false, 60, 18, 1, 0.7, 72, 0, 0.3, 0x0, "krn_attack1 krn_attack2 krn_death krn_hit krn_idle1 krn_idle2 krn_lastthrow krn_run krn_sheeth krn_talk krn_unsheeth krn_walk")),
        };
}
