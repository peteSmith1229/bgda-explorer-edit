using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Which way round Dark Alliance draws an object's model. An object's facing is where it looks: 0 is along +x, 90 along +y. Most models are made looking
/// down -y, so the game draws them a quarter turn further round than they face. From the draw routine of each class, run with two facings
/// (turnrule.py in BGDA_patches/cutscene-preview-2/tools).
/// </summary>
public static class BgdaObjectTurns
{
    /// <summary>Scenery and a few things whose models are drawn just as they face.</summary>
    private static readonly HashSet<string> AsTheyFace = new(StringComparer.Ordinal)
    {
        "Lever", "SaveCrystal", "Flag", "OnyxFlag1a", "OnyxFlag2a", "OnyxFlag3a", "OnyxFlag3b", "Bogtree", "Tree", "Hardwood", "EverSnw", "EverGrn",
        "CemetaryBlock", "CemetaryCorner", "CemetaryGate", "CemetaryWall", "Bush", "HutCloth",

        // these two are turned by their own physics, whatever they face: it isn't known which way, so they stay as they were
        "MetalCrateLrg", "MetalCrateSml"
    };

    /// <summary>Drawn the same way round whatever they face.</summary>
    private static readonly HashSet<string> Still = new(StringComparer.Ordinal) { "CryptPall", "Orb" };

    /// <summary>How far round the game draws the model of a class that faces this way, in degrees anticlockwise seen from above.</summary>
    public static double Drawn(string className, double facing) =>
        Still.Contains(className) ? 90 : facing + (className == "RollDoor" ? 180 : AsTheyFace.Contains(className) ? 0 : 90);
}
