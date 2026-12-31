// ═══════════════════════════════════════════════════════════════════════════════
// The object classes of BgdaObjectClasses.cs sorted into groups for people placing objects (Add Object…), with a
// line on what each is. Taken from what the game does with them:
//   - the object factory FUN_00121648: which classes share a constructor or a vtable (the barrels, crates, pots,
//     jars and urns are all the 116-byte container with an *_explode model; the metal crates are PushPhysicsProps
//     with mtlcrate.lmp's model, vtable 0x00306300);
//   - the stock levels (BgdaObjectUsage.cs): who the characters are (callName=, dialogScript=), what properties the
//     game's own objects carry, and where.
// Classes no level uses say so; their purpose is only what their name and archive say.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.World;

/// <summary>What an object class is for, as Add Object… groups them.</summary>
public enum BgdaObjectGroup
{
    Characters,
    Bosses,
    Monsters,
    Animals,
    Containers,
    ItemsAndGold,
    LightsAndFire,
    DoorsAndSwitches,
    Traps,
    SaveAndPortals,
    Scenery,
    LevelLogic
}

/// <summary>The groups of <see cref="BgdaObjectGroup"/>: names, what they hold, and each class's group and description.</summary>
public static class BgdaObjectGroups
{
    /// <summary>The groups in the order they're listed.</summary>
    public static IReadOnlyList<BgdaObjectGroup> All { get; } = Enum.GetValues<BgdaObjectGroup>();

    /// <summary>The group's name, as a list shows it.</summary>
    public static string Name(BgdaObjectGroup group) => group switch
    {
        BgdaObjectGroup.Characters => "Characters",
        BgdaObjectGroup.Bosses => "Bosses",
        BgdaObjectGroup.Monsters => "Monsters",
        BgdaObjectGroup.Animals => "Animals",
        BgdaObjectGroup.Containers => "Containers",
        BgdaObjectGroup.ItemsAndGold => "Items and gold",
        BgdaObjectGroup.LightsAndFire => "Lights and fire",
        BgdaObjectGroup.DoorsAndSwitches => "Doors, switches and puzzles",
        BgdaObjectGroup.Traps => "Traps",
        BgdaObjectGroup.SaveAndPortals => "Save crystals and portals",
        BgdaObjectGroup.Scenery => "Scenery and effects",
        _ => "Level logic (unseen)"
    };

    /// <summary>What the group holds, in a sentence.</summary>
    public static string Summary(BgdaObjectGroup group) => group switch
    {
        BgdaObjectGroup.Characters => "Townsfolk and story characters: some talk (dialogScript=), some only stand or walk about.",
        BgdaObjectGroup.Bosses => "The story's bosses, with their cutscenes and boss bars.",
        BgdaObjectGroup.Monsters => "Creatures that fight the heroes.",
        BgdaObjectGroup.Animals => "Harmless rats and cats.",
        BgdaObjectGroup.Containers => "Chests to open, and barrels, crates, pots, jars and urns to smash.",
        BgdaObjectGroup.ItemsAndGold => "Things lying on the ground for the heroes to pick up.",
        BgdaObjectGroup.LightsAndFire => "Torches, fires, lamps and candles, and the lights every level has on its characters.",
        BgdaObjectGroup.DoorsAndSwitches => "Doors, levers, pressure plates, force fields and the pieces of the game's puzzles.",
        BgdaObjectGroup.Traps => "Things that shoot at the heroes or drop them.",
        BgdaObjectGroup.SaveAndPortals => "Where the heroes save, and portals.",
        BgdaObjectGroup.Scenery => "Trees, bushes, flags, walls and other things to look at, and steam and water spouts.",
        _ => "Unseen objects that run the level: where the heroes start, triggers, counters, timers and blockers."
    };

    /// <summary>The group of a class (an unknown name: Level logic).</summary>
    public static BgdaObjectGroup Of(string className) =>
        Info.TryGetValue(className, out var info) ? info.Group : BgdaObjectGroup.LevelLogic;

    /// <summary>What the class is, in a line ("" for an unknown name).</summary>
    public static string Description(string className) =>
        Info.TryGetValue(className, out var info) ? info.Description : "";

    /// <summary>
    /// How the game's levels use the class, in a sentence or two: how many there are and where, and the properties they carry
    /// (BgdaObjectUsage.cs); for a class no level uses, that it has none.
    /// </summary>
    public static string UsageText(string className)
    {
        if (!BgdaObjectUsage.ByClass.TryGetValue(className, out var use)) return "None of the game's levels has one.";
        var levels = use.Levels.Count <= 4
            ? string.Join(", ", use.Levels)
            : string.Join(", ", use.Levels.Take(3)) + $" and {use.Levels.Count - 3} more";
        var text = use.Objects == 1
            ? $"The game's levels have one ({levels})."
            : $"The game's levels have {use.Objects:N0}, in {(use.Levels.Count == 1 ? "one level" : $"{use.Levels.Count} levels")} ({levels}).";
        if (use.Properties.Count > 0) text += " Their properties: " + string.Join(", ", use.Properties) + ".";
        return text;
    }

    /// <summary>Every class of <see cref="BgdaObjectClasses.All"/> and <see cref="BgdaAddedClasses.All"/> with its group and description.</summary>
    private static readonly Dictionary<string, (BgdaObjectGroup Group, string Description)> Info = Build();

    private static Dictionary<string, (BgdaObjectGroup, string)> Build()
    {
        var map = new Dictionary<string, (BgdaObjectGroup, string)>(StringComparer.Ordinal);

        void Add(BgdaObjectGroup group, params (string Name, string Description)[] classes)
        {
            foreach (var (name, description) in classes) map.Add(name, (group, description));
        }

        const string unused = " No level uses it.";

        Add(BgdaObjectGroup.Characters,
            ("Bartender", "Alyth, the tavern's barkeep (callName=alyth, dialogScript=alyth_script)."),
            ("ShopKeep", "Bartley, the tavern's shopkeeper (callName=bartley, dialogScript=bartley_script)."),
            ("Ethon", "Ethon in the tavern; also met in the sewers."),
            ("Fayed", "Fayed in the crypt."),
            ("Garik", "Jherek in the tavern (callName=Jherek, dialogScript=garik_script)."),
            ("Bartley", "Bartley's model." + unused + " The tavern's Bartley is a ShopKeep."),
            ("Drunk", "Lortimer, the tavern's drunk."),
            ("Lecher", "Nebbish in the tavern."),
            ("Uncle", "Ipswitch in the tavern."),
            ("CaravanGuard", "Keaira, the caravan guard in the tavern."),
            ("Hoochie", "Osala in the tavern."),
            ("Peyton", "A barkeep (bartend.lmp)." + unused),
            ("Branoch", "Branoch, MineCamp's shopkeeper."),
            ("Brogan", "Brogan in MINE3."),
            ("Torrgeir", "Torrgeir in MineCamp."),
            ("Kolgrim", "Kolgrim in SMLCAVE3."),
            ("Thief1", "A thief character (thief1.lmp)." + unused),
            ("Thief2", "A thief character (thief2.lmp)." + unused),
            ("Thief3", "A thief character (thief3.lmp; CRYPT2)."),
            ("NPCGuard1", "A watchman (watchmen.lmp)." + unused),
            ("NPCGuard2", "A watchman (watchmen.lmp)." + unused),
            ("Sleyvas", "Sleyvas in the swamp and the temple."),
            ("Keledon", "Keledon in TOWERH (dialogScript=pig_script)."),
            ("Guard", "A watchman (watchmen.lmp)." + unused),
            ("DeadDwarf", "A dead dwarf, with Kolgrim's model." + unused),
            ("TownDwarf", "A dwarf of MineCamp, who doesn't talk."),
            ("TownFemale1", "A townswoman of Baldur's Gate (TOWN)."),
            ("TownFemale2", "A townswoman of Baldur's Gate (TOWN)."),
            ("TownMale1", "A townsman of Baldur's Gate (TOWN)."),
            ("NPC", "A character with no model of its own." + unused));

        Add(BgdaObjectGroup.Bosses,
            ("Beholder", "Xantam, the beholder (BTHRONE). With scale= and Mini Beholders, a mini beholder instead."),
            ("Dragon", "Ciraxis, the white dragon (ICECAVE3; SNOWPEAK). With scale= and White Dragon Wyrmlings, a wyrmling instead."),
            ("Eldrith", "Eldrith the Betrayer, the last boss (TOWERT)."),
            ("Karne", "Karne, boss of THIEVES2."),
            ("Lilivarra", "Ilivarra, boss of MINE3."),
            ("Sessth", "Sess'sth, the lizard king (CHEKEEP2)."));

        Add(BgdaObjectGroup.Monsters,
            ("BlackSteelGolem", "A black steel golem (the Onyx Tower)."),
            ("BrassGolem", "A brass golem, whose breath is acid (the Onyx Tower)."),
            ("BronzeGolem", "A bronze golem (the Onyx Tower)."),
            ("SteelGolem", "A steel golem (GAUNTLET, TOWER4)."),
            ("OnyxGolem", "An onyx golem (TOWER3, TOWER4)."),
            ("BugBear", "A bugbear (the sewers, THIEVES3)."),
            ("Bulette", "A bulette (BOG1)."),
            ("DisplacerBeast", "A displacer beast (the ice caves)."),
            ("DrowFemale", "A drow woman (the mines)."),
            ("DrowMale", "A drow warrior (the mines, GAUNTLET)."),
            ("DrowRider", "A drow riding a spider (the mines)."),
            ("FireElemental", "A fire elemental (TOWER4)."),
            ("FrostGiant", "A frost giant (ICECAVE2)."),
            ("Gargoyle", "A gargoyle (the Onyx Tower, GAUNTLET)."),
            ("GasSpore", "A gas spore (THIEVES1-2)."),
            ("GelCube", "A gelatinous cube (SEWER2, THIEVES2)."),
            ("GiantRat", "A giant rat that fights (the cellar, the sewers, the mines)."),
            ("GhostMale", "A harmless ghost (the crypt, TOWERH)."),
            ("Gnoll", "A gnoll (BURNEYE1-4 and others)."),
            ("Kobold", "A kobold."),
            ("KoboldShaman", "A kobold shaman, who casts poison gas."),
            ("Lizardman", "A lizardman (SWAMP1-2, CHELIMB1, CHEKEEP1-2)."),
            ("Minotaur", "A minotaur (TEMPLE1, the Onyx Tower)."),
            ("Ogre", "An ogre."),
            ("Skeleton", "A skeleton; buried=1 has it rise from the ground (the crypt, the chapel)."),
            ("Slime", "A slime (SEWER2, THIEVES2)."),
            ("SmallSpider", "A small spider."),
            ("Spider", "A giant spider."),
            ("Thief", "A thief who fights (THIEVES1-2, CSEWER1)."),
            ("Umberhulk", "An umber hulk."),
            ("Wisp", "A will-o'-wisp (SIGTOWER)."),
            ("Wolf", "A wolf."),
            ("Yeti", "A yeti (the snow and ice levels)."),
            ("Zombie", "A zombie; buried=1 has it rise from the ground (the crypt, the chapel, BOG1)."));

        Add(BgdaObjectGroup.Animals,
            ("AmbientRat", "A small rat that scurries about and does no harm."),
            ("Cat", "A cat that wanders about (Friendly Cats goes into the executable with it)." + unused));

        Add(BgdaObjectGroup.Containers,
            ("Chest", "A chest to open: gold=, potions=, item= and random= say what's inside."),
            ("Chest2", "A chest to open, another look (chest2.lmp)."),
            ("Chest3", "A chest to open, another look (chest3.lmp)."),
            ("OnyxChest", "A chest to open, the Onyx Tower's look."),
            ("IceChestLarge", "A large chest to open, the ice caves' look."),
            ("WickBasketA", "A wicker basket (baskets.lmp)." + unused),
            ("WickBasketB", "A wicker basket (baskets.lmp; CHELIMB1)."),
            ("Basket", "A basket to smash (baskets2.lmp)." + unused),
            ("Barrel", "A barrel to smash."),
            ("SnowBarrel", "A snowy barrel to smash."),
            ("IceBarrel", "An icy barrel to smash (the ice caves)."),
            ("OnyxBarrel", "A barrel to smash, the Onyx Tower's look."),
            ("HRBarrel", "A barrel to smash (onyxhr.lmp; TOWERH)."),
            ("PowderKeg", "A powder keg to smash."),
            ("PowderKegSnow", "A snowy powder keg to smash."),
            ("Crate", "A crate to smash."),
            ("SnowCrate", "A snowy crate to smash."),
            ("IceCrate", "An icy crate to smash (the ice caves)."),
            ("OnyxCrateLarge", "A large crate to smash, the Onyx Tower's look."),
            ("OnyxCrateSmall", "A small crate to smash, the Onyx Tower's look."),
            ("HRCratea", "A crate to smash (onyxhr.lmp; TOWERH)."),
            ("HRCrateb", "A crate to smash, another look (onyxhr.lmp; TOWERH)."),
            ("OnyxPalletEmpty", "An empty pallet to smash, the Onyx Tower's look."),
            ("OnyxPalletLeaned", "A leaning pallet to smash, the Onyx Tower's look."),
            ("PotA1", "A pot to smash (pot.lmp)."),
            ("PotA2", "A pot to smash (pot.lmp)."),
            ("PotB1", "A pot to smash, another shape (pot.lmp)."),
            ("PotB2", "A pot to smash, another shape (pot.lmp)."),
            ("PotC", "A pot to smash, a third shape (pot.lmp)."),
            ("OnyxPotA", "A pot to smash, the Onyx Tower's look."),
            ("OnyxPotB", "A pot to smash, the Onyx Tower's look."),
            ("OnyxPotC", "A pot to smash, the Onyx Tower's look."),
            ("OnyxPotD", "A pot to smash, the Onyx Tower's look."),
            ("Stonejar", "A stone jar to smash (the crypt, the chapel)."),
            ("Stonejar2", "A stone jar to smash, another look (the crypt)."),
            ("UrnBronze", "A bronze urn; CRYPT1's pressure plates ask for it by name (keyObject=bronzeUrn)."),
            ("UrnSilver", "A silver urn; CRYPT1's pressure plates ask for it by name (keyObject=silverUrn)."),
            ("UrnGold", "A gold urn; CRYPT1's pressure plates ask for it by name (keyObject=goldUrn)."),
            ("WeaponRack", "A weapon rack; random= as on chests."),
            ("Container", "The container the barrels and crates are made from, with no model of its own." + unused));

        Add(BgdaObjectGroup.ItemsAndGold,
            ("ItemProp", "An item lying on the ground: item= names it in item text, as the shops do (item=ltMace+1)."),
            ("Gold", "A heap of gold to pick up; gold= says how much, as on chests."));

        Add(BgdaObjectGroup.LightsAndFire,
            ("Torch", "A torch."),
            ("Campfire", "A campfire."),
            ("Firepot", "A fire pot."),
            ("Firepot2", "A fire pot, another look (CHEKEEP2, MINE3)."),
            ("OilLamp", "An oil lamp (BTHRONE)."),
            ("Candle", "A candle."),
            ("Candle2", "A candle, another look (BTHRONE)."),
            ("Candle3", "A candle, a third look (BTHRONE)."),
            ("Lantern", "A lantern."),
            ("Lamp", "A street lamp (TOWN, CUTTOWN)."),
            ("SignalFire", "SIGTOWER's signal fire."),
            ("charAmbient_Light", "The level's ambient light on its characters; every level has one."),
            ("charDirectional_Light", "A light from one side on the level's characters; every level has one."),
            ("charDirectional_LightD", "A second light from one side on the level's characters; every level has one."));

        Add(BgdaObjectGroup.DoorsAndSwitches,
            ("DoorSwing", "A door that swings open: key= asks for a key; action=+level and message= make it the way to another level."),
            ("DoorSecret", "A secret door (sound=secret)."),
            ("RollDoor", "A door that rolls up; in the sewers levers open them (action==rolldooropen)."),
            ("VineDoor", "A door of vines (SWAMP1)."),
            ("ForceField", "A force field across a way (startOn=1: on from the start)."),
            ("Lever", "A lever: action= says what pulling it does."),
            ("Switch", "A switch." + unused),
            ("FloorSwitch", "A pressure plate: keyObject= names what must be put on it (CRYPT1's urns)."),
            ("CryptPall", "CRYPT1's pall."),
            ("Orb", "CRYPT2's orb."),
            ("WaterStair", "TEMPLE1's stairs in the water."),
            ("Ice", "A sheet of ice (BURNFRST, callName=iceSheet)."),
            ("MetalCrateLrg", "A large metal crate the heroes can push (a PushPhysicsProp with mtlcrate.lmp's model)."),
            ("MetalCrateSml", "A small metal crate the heroes can push (a PushPhysicsProp with mtlcrate.lmp's model)."),
            ("PushPhysicsProp", "Something the heroes can push, with no model of its own." + unused));

        Add(BgdaObjectGroup.Traps,
            ("arrowShooter", "Shoots arrows (THIEVES3, the Onyx Tower)."),
            ("fireballShooter", "Shoots fireballs (THIEVES2, the Onyx Tower)."),
            ("Shooter", "A shooter." + unused),
            ("MissileTrap", "A missile trap (THIEVES2)."),
            ("Watcher", "One of THIEVES3's eyes (callName=centralEye, eyeShooter1, hallSentry, deathBall1)."),
            ("FallPlatform", "A floor that falls (THIEVES2)."),
            ("FallPlatformMaze", "A tile of THIEVES2's falling-floor maze (goal=1 on some)."));

        Add(BgdaObjectGroup.SaveAndPortals,
            ("SaveCrystal", "A save crystal."),
            ("Teleporter", "A portal (BTHRONE, CHAPEL, ICECAVE3, TOWERT and WINDWALK each have one)."));

        Add(BgdaObjectGroup.Scenery,
            ("UserParamProp", "A model from an archive, playing an animation (lump=, model=, texture=, anim=): choose “A model from an archive”. " +
                "The heroes can't talk to one by itself: the Code view's Talking prop template does it with a PushTrigger."),
            ("Prop", "A prop with no model of its own." + unused),
            ("CosmeticProp", "A prop to look at, with no model of its own." + unused),
            ("CosmeticPropAnim", "An animated prop to look at, with no model of its own." + unused),
            ("SackSpill", "A burlap sack (TOWN, CELLAR1, CUTTOWN)."),
            ("Flag", "A flag."),
            ("OnyxFlag1a", "A banner of the Onyx Tower."),
            ("OnyxFlag2a", "A banner of the Onyx Tower (TOWER4)."),
            ("OnyxFlag3a", "A banner of the Onyx Tower (TOWERH)."),
            ("OnyxFlag3b", "A banner of the Onyx Tower (onyxhr.lmp)." + unused),
            ("Tree", "A tree (CHELIMB1, SWAMP2)."),
            ("Bogtree", "A bog tree (BOG1)."),
            ("Hardwood", "A broad-leaved tree."),
            ("EverGrn", "A pine tree."),
            ("EverSnw", "A snowy pine tree."),
            ("Bush", "A bush (CHELIMB1, SWAMP2)."),
            ("HutCloth", "A hut's cloth (CHELIMB1, SWAMP2)."),
            ("CemetaryBlock", "A piece of the cemetery's wall (TOWN, CUTTOWN)."),
            ("CemetaryCorner", "A corner of the cemetery's wall (TOWN, CUTTOWN)."),
            ("CemetaryGate", "The cemetery's gate (TOWN, CUTTOWN)."),
            ("CemetaryWall", "A length of the cemetery's wall (TOWN, CUTTOWN)."),
            ("BTube", "A blue tube (btube.lmp)." + unused),
            ("GTube", "A green tube (gtube.lmp)." + unused),
            ("Steam", "Steam (the sewers)."),
            (LevelObjects.WaterSpoutClass, "A spout of water (the sewers)."),
            (LevelObjects.FishClass, "A calm fountain jet, for Town's stone fish (Spitting Fish, put in when you add one)."));

        Add(BgdaObjectGroup.LevelLogic,
            ("Player1", "Where the heroes appear: from= names the level they come from; default=1 marks the usual start."),
            ("PushTrigger", "An area the heroes walk into: action= says what happens (action=+level leads to another level)."),
            ("Trigger", "An area w= by h= of a kind t= (t=noSaveZone)."),
            ("TriggerParams", "An action= other objects set off by its callName= (chests and save crystals: action=!*triggerParam5)."),
            ("Counter", "Counts what other objects send it; at count= it does its action=."),
            ("Timer", "Does its action= after time= seconds."),
            ("Blocker", "An unseen round blocker (radius=38)."),
            ("PokeReflector", "Passes a poke on to the character target= names (target=Sleyvas)."),
            ("InitScriptLauncher", "Starts a script when the level starts." + unused));

        return map;
    }
}
