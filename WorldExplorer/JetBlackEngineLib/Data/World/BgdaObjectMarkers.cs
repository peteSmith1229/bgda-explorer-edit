// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/World/BgdaObjectMarkers.cs
//
// What an object is, for the level view's colour-coded markers: a monster, a character, an animal, a player
// start, a prop, an item, an effect, a trap, a mechanism or game logic. Creatures, characters, animals and
// player starts follow the class's kind (BgdaObjectClasses); the object classes are sorted here by what they
// do in the game. Most of these have no model of their own (BgdaObjectModels lists the ones that do): the
// flames, lamps and steam are effects, the doors and platforms move parts of the level's own geometry, the
// shooters fire arrows and fireballs, and the rest are invisible game logic.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.World;

/// <summary>What an object is, for a colour-coded marker in the level view.</summary>
public enum BgdaMarkerKind
{
    /// <summary>A creature that fights the players.</summary>
    Monster,

    /// <summary>A townsperson or story character.</summary>
    Character,

    /// <summary>A harmless animal (cats, ambient rats).</summary>
    Animal,

    /// <summary>Where the players start (Player1).</summary>
    PlayerStart,

    /// <summary>Breakables, containers, trees, banners and other props.</summary>
    Prop,

    /// <summary>Gold and items lying in the level.</summary>
    Item,

    /// <summary>Flames, lamps, steam and water: effects with no model of their own.</summary>
    Effect,

    /// <summary>Arrow and fireball shooters and other traps.</summary>
    Trap,

    /// <summary>Doors, switches, levers, falling platforms and teleporters.</summary>
    Mechanism,

    /// <summary>Invisible game logic: blockers, triggers, timers, counters, reflectors.</summary>
    Logic,

    /// <summary>The character lights the factory creates.</summary>
    Light,

    /// <summary>A name the game's object factory doesn't create: the game makes nothing for it.</summary>
    Unknown
}

public static class BgdaObjectMarkers
{
    /// <summary>The object classes that aren't props, by what they do in the game.</summary>
    private static readonly IReadOnlyDictionary<string, BgdaMarkerKind> ObjectKinds =
        new Dictionary<string, BgdaMarkerKind>(StringComparer.Ordinal)
        {
            // effects: flames, lamps, steam, water
            ["Torch"] = BgdaMarkerKind.Effect,
            ["Campfire"] = BgdaMarkerKind.Effect,
            ["Firepot"] = BgdaMarkerKind.Effect,
            ["Firepot2"] = BgdaMarkerKind.Effect,
            ["OilLamp"] = BgdaMarkerKind.Effect,
            ["Candle"] = BgdaMarkerKind.Effect,
            ["Candle2"] = BgdaMarkerKind.Effect,
            ["Candle3"] = BgdaMarkerKind.Effect,
            ["Lantern"] = BgdaMarkerKind.Effect,
            ["Lamp"] = BgdaMarkerKind.Effect,
            ["SignalFire"] = BgdaMarkerKind.Effect,
            ["Steam"] = BgdaMarkerKind.Effect,
            [LevelObjects.WaterSpoutClass] = BgdaMarkerKind.Effect,
            [LevelObjects.FishClass] = BgdaMarkerKind.Effect,
            ["ForceField"] = BgdaMarkerKind.Effect,

            // traps
            ["MissileTrap"] = BgdaMarkerKind.Trap,
            ["arrowShooter"] = BgdaMarkerKind.Trap,
            ["fireballShooter"] = BgdaMarkerKind.Trap,
            ["Shooter"] = BgdaMarkerKind.Trap,

            // mechanisms: doors and platforms move parts of the level's geometry
            ["DoorSwing"] = BgdaMarkerKind.Mechanism,
            ["DoorSecret"] = BgdaMarkerKind.Mechanism,
            ["VineDoor"] = BgdaMarkerKind.Mechanism,
            ["RollDoor"] = BgdaMarkerKind.Mechanism,
            ["Switch"] = BgdaMarkerKind.Mechanism,
            ["FloorSwitch"] = BgdaMarkerKind.Mechanism,
            ["Lever"] = BgdaMarkerKind.Mechanism,
            ["FallPlatform"] = BgdaMarkerKind.Mechanism,
            ["FallPlatformMaze"] = BgdaMarkerKind.Mechanism,
            ["Teleporter"] = BgdaMarkerKind.Mechanism,
            ["WaterStair"] = BgdaMarkerKind.Mechanism,

            // items
            ["Gold"] = BgdaMarkerKind.Item,
            [LevelObjects.ItemPropClass] = BgdaMarkerKind.Item,

            // invisible game logic
            ["Trigger"] = BgdaMarkerKind.Logic,
            ["TriggerParams"] = BgdaMarkerKind.Logic,
            ["PushTrigger"] = BgdaMarkerKind.Logic,
            ["PokeReflector"] = BgdaMarkerKind.Logic,
            ["InitScriptLauncher"] = BgdaMarkerKind.Logic,
            ["Counter"] = BgdaMarkerKind.Logic,
            ["Timer"] = BgdaMarkerKind.Logic,
            ["Blocker"] = BgdaMarkerKind.Logic,
        };

    /// <summary>What <paramref name="className"/> is, for its marker; Unknown when the game doesn't create it.</summary>
    public static BgdaMarkerKind KindOf(string className)
    {
        if (ObjectKinds.TryGetValue(className, out var kind)) return kind;
        return BgdaObjectClasses.Find(className)?.Kind switch
        {
            null => BgdaMarkerKind.Unknown,
            BgdaObjectKind.Monster => BgdaMarkerKind.Monster,
            BgdaObjectKind.Npc => BgdaMarkerKind.Character,
            BgdaObjectKind.Ambient => BgdaMarkerKind.Animal,
            BgdaObjectKind.PlayerStart => BgdaMarkerKind.PlayerStart,
            BgdaObjectKind.Light => BgdaMarkerKind.Light,
            _ => BgdaMarkerKind.Prop // every other object: breakables, containers, trees, banners, props
        };
    }
}
