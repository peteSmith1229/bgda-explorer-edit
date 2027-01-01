// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutsceneCharacters.cs
//
// How the game makes the people of a cutscene: which archive they come from, what they are drawn with, how they stand and walk, how fast,
// and how near they come. The table (CutsceneCharacters.Table.cs) is what the object factory (FUN_00121648) made of every class when it was
// run for every level. The heroes' stand-ins are made elsewhere, from the archives of the heroes who are playing.
//
// Every class has the same walk (FUN_0011CCA8): turn towards the place, go on the way it then faces, and stop when nearer to the place than
// twice its radius. Some monsters have another way to move that a cutscene doesn't use, so a Move to leaves them where they are (Walks).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>What the game makes of a class of character in a cutscene.</summary>
/// <param name="Name">The class, as the cast names it: "Karne".</param>
/// <param name="Archive">The archive its model and movements are in.</param>
/// <param name="Model">The model it is drawn with; its texture has the same name.</param>
/// <param name="Stand">The movement it stands with.</param>
/// <param name="Walk">The movement it walks with, or null when it has none.</param>
/// <param name="Walks">False when a Move to leaves it where it is.</param>
/// <param name="IsTownsperson">True for those no one fights, who don't turn for a Face.</param>
/// <param name="Speed">How fast it walks, in units a second.</param>
/// <param name="Radius">How wide it is.</param>
/// <param name="Scale">How many times the size of its model it is drawn.</param>
/// <param name="Turn">How fast it can turn: 1 is 7.2 degrees a game frame.</param>
/// <param name="Height">How tall the game takes it to be; the camera looks at half of it.</param>
/// <param name="Lift">How far above its place it is put.</param>
/// <param name="Blend">How long it takes to go from standing to walking and back, in seconds.</param>
/// <param name="Options">The options of its model it is drawn with (<see cref="Models.VifMeshOptions"/>); the game picks some of them at random.</param>
/// <param name="Movements">Its list of movements, without .anm and with a space between them: a keyframe can name one by its place in it. Empty for
/// those whose list isn't known.</param>
public sealed record CutsceneCharacter(string Name, string Archive, string Model, string? Stand, string? Walk, bool Walks, bool IsTownsperson, double Speed, double Radius,
    double Scale, double Turn, double Height, double Lift, double Blend, uint Options, string Movements)
{
    /// <summary>It stops when it is nearer than this to where it is going. The ghost, which has a walk of its own, comes nearer than the others.</summary>
    public double Stops => Name == "GhostMale" ? Radius : 2 * Radius;

    /// <summary>True for the four classes of townspeople who go for a walk when nobody tells them anything, in a cutscene as well.</summary>
    public bool Strolls => Name.StartsWith("Town", StringComparison.Ordinal);

    /// <summary>How many times as fast as it was made the walk is played.</summary>
    public double WalkRate { get; init; } = 1;

    /// <summary>The movement at a place in the character's list, counting from 0, or null.</summary>
    public string? MovementAt(int place) =>
        Movements.Length > 0 && place >= 0 && Movements.Split(' ') is var all && place < all.Length ? all[place] + CutsceneAnimations.Extension : null;

    public string Texture => Model.Length == 0 ? "" : Model[..^4] + ".tex";

    /// <summary>For a hero's stand-in: which hero (0 the human, 1 the elf, 2 the dwarf). Null for everybody else.</summary>
    public int? Hero { get; init; }
}

/// <summary>The characters a cutscene can have, and how the game makes them.</summary>
public static partial class CutsceneCharacters
{
    private static readonly Lazy<Dictionary<string, CutsceneCharacter>> ByName = new(() => Table.ToDictionary(c => c.Name, StringComparer.Ordinal));

    /// <summary>The character the game makes for a class, in a level; null for a class that isn't a character (a door, a fire) or that it doesn't know.</summary>
    /// <param name="level">The level's name, as its GOB has it ("cuttown"): a few classes are different in one level.</param>
    public static CutsceneCharacter? Find(string className, string? level = null)
    {
        foreach (var (where, character) in InLevels)
        {
            if (character.Name == className && string.Equals(where, level, StringComparison.OrdinalIgnoreCase)) return character;
        }

        return ByName.Value.TryGetValue(className, out var found) ? found : null;
    }

    public static IReadOnlyList<CutsceneCharacter> All => Table;

    /// <summary>The stand-in for a player whose hero is this one: 0 the human, 1 the elf, 2 the dwarf.</summary>
    public static CutsceneCharacter Hero(int hero)
    {
        var (archive, body, _) = Armour.ArmorWearer.Files(hero);
        return new CutsceneCharacter("Player", archive.ToLowerInvariant(), body + ".vif", "nw_idlea.anm", "nw_walk.anm", true, true, 80, 12, 1, 1.4, 72, 0, 0.3, 0, "")
        {
            WalkRate = hero == 2 ? 2 : 1, Hero = hero
        };
    }
}
