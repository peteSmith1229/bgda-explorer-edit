using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The object classes WorldExplorer's patches give the game's object factory, beside the 186 it has (<see cref="BgdaObjectClasses"/>). The game makes one
/// only with its patch in the executable, which the app puts in when such an object is added to a level.
/// </summary>
public static class BgdaAddedClasses
{
    public static readonly IReadOnlyList<BgdaObjectClass> All = new BgdaObjectClass[]
    {
        // Spitting Fish (BgdaExecutable.Fish.cs): the size of the WaterSpout, whose factory entry it shares
        new(LevelObjects.FishClass, 76, null, BgdaObjectKind.Object)
    };

    /// <summary>The added class called <paramref name="name"/> (exact, case-sensitive), or null.</summary>
    public static BgdaObjectClass? Find(string name) => All.FirstOrDefault(c => c.Name.Equals(name, StringComparison.Ordinal));
}
