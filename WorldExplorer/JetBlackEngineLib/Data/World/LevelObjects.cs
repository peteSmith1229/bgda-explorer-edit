using JetBlackEngineLib.Data.DataContainers;
using System.Globalization;

namespace JetBlackEngineLib.Data.World;

/// <summary>What a spider is with the spiders patch (BgdaExecutable.Spiders.cs): its three bits (+0x294 in the game).</summary>
[Flags]
public enum SpiderKind
{
    Ordinary = 0,

    /// <summary>sword= above 0: hasted, tougher, dark red.</summary>
    Sword = 1,

    /// <summary>phase= above 0: it blinks behind the hero it chases, violet.</summary>
    Phase = 2,

    SwordAndPhase = Sword | Phase,

    /// <summary>brood= above 0 on a giant Spider: a Broodmother, who releases small spiders; sickly green. She doesn't blink.</summary>
    Brood = 4,

    SwordBrood = Sword | Brood
}

/// <summary>What a monster's champion= makes it with Champion Monsters (BgdaExecutable.Champions.cs).</summary>
public enum ChampionChoice
{
    /// <summary>No champion= (or 0): a Champion by chance, by the difficulty, with a power at random.</summary>
    Chance,

    /// <summary>champion= below 0: never a Champion.</summary>
    Never,

    /// <summary>champion=1, or 10 and up: always a Champion, with a power at random.</summary>
    AnyPower,

    /// <summary>champion=2 to 9: always a Champion, with that power (Fiery to Stoneskin).</summary>
    Power
}

/// <summary>
/// New objects for a Baldur's Gate: Dark Alliance level (objects.ob). An object
/// is a class name (what the game's object factory creates, see
/// <see cref="BgdaObjectClasses"/>), a position, a facing and "name=value"
/// properties. The class decides the archive its model comes from; the game
/// takes that archive from the level's GOB, or from the disc when the GOB
/// doesn't have it.
/// </summary>
public static class LevelObjects
{
    /// <summary>
    /// The farthest from the middle of its level, along any axis, that a position is taken for one (game units). The game's
    /// levels reach about 3,500. A damaged position can have 22 digits, and one thing that far out breaks the Level view's
    /// test of what is under the mouse, whatever is there.
    /// </summary>
    public const double FarthestPlace = 100_000;

    /// <summary>Whether a position (game units) can be one in a level: false for numbers far beyond any level, and for NaN.</summary>
    public static bool IsPlace(double x, double y, double z) =>
        Math.Abs(x) <= FarthestPlace && Math.Abs(y) <= FarthestPlace && Math.Abs(z) <= FarthestPlace;

    /// <summary>
    /// The class that shows a model from any archive: lump names the archive;
    /// model, texture and anim name the files in it (exact names, as the game
    /// finds them by binary search); noCollide=1 lets characters walk through it.
    /// </summary>
    public const string ModelPropClass = "UserParamProp";

    /// <summary>
    /// The class of an item lying in a level: its item= property names the item in item text, as the shops
    /// do ("item=ltMace+1"), and without one it is a healing potion. The game reads the property only with
    /// the ItemProp fix in the executable (BgdaExecutable.ItemProp.cs).
    /// </summary>
    public const string ItemPropClass = "ItemProp";

    /// <summary>The property an ItemProp's item comes from (the game compares the four letters and then wants '=').</summary>
    public const string ItemPropKey = "item";

    /// <summary>The item an ItemProp is without an item= property (and, without the ItemProp fix, always).</summary>
    public const string ItemPropDefault = "healingpotion";

    /// <summary>
    /// The item text <paramref name="properties"/> give an ItemProp, as its constructor (FUN_0011E620) reads
    /// them: the value of the first property that starts with exactly "item=", or null when none does.
    /// </summary>
    public static string? ItemPropText(IEnumerable<string> properties)
    {
        foreach (var property in properties)
        {
            if (IsItemProperty(property)) return property[(ItemPropKey.Length + 1)..];
        }

        return null;
    }

    /// <summary>
    /// What in <paramref name="properties"/> looks meant for an ItemProp's item but isn't read: a second item=
    /// (only the first counts), or "Item=", "item =", " item=" (the game wants exactly "item=").
    /// </summary>
    public static IReadOnlyList<string> ItemPropUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var found = false;
        foreach (var property in properties)
        {
            if (IsItemProperty(property))
            {
                if (found) problems.Add($"Only the first item= counts: the game doesn't read \"{property}\".");
                found = true;
                continue;
            }

            var equals = property.IndexOf('=');
            var name = equals < 0 ? property : property[..equals];
            if (name.Trim().Equals(ItemPropKey, StringComparison.OrdinalIgnoreCase))
                problems.Add($"The game doesn't read \"{property}\": it wants item= exactly (lower case, no spaces).");
        }

        return problems;
    }

    private static bool IsItemProperty(string property) =>
        property.Length > ItemPropKey.Length && property.StartsWith(ItemPropKey, StringComparison.Ordinal) &&
        property[ItemPropKey.Length] == '=';

    /// <summary>
    /// The beholder's class: Xantam, the boss, or with a scale= property and the mini beholder patch in the executable
    /// (BgdaExecutable.MiniBeholders.cs) a mini beholder at that percentage of his size.
    /// </summary>
    public const string BeholderClass = "Beholder";

    /// <summary>The property a mini beholder's size comes from (the game compares the five letters and then wants '=').</summary>
    public const string BeholderScaleKey = "scale";

    /// <summary>What Add Object puts in a new mini beholder's properties: half Xantam's size.</summary>
    public const string MiniBeholderPreset = "scale=50";

    /// <summary>The scales a mini beholder can have: the patch makes a smaller one this and a larger one the most.</summary>
    public const int MiniBeholderScaleMin = 10, MiniBeholderScaleMax = 300, XantamScale = 100;

    /// <summary>
    /// The number a Beholder's <paramref name="properties"/> give the patch, as it reads them (FUN_0012CB48): the first
    /// property that starts with exactly "scale=", its value as C's atoi reads it (spaces, a sign, digits; 0 when there are
    /// none); null when no property is a scale=.
    /// </summary>
    public static int? BeholderScaleValue(IEnumerable<string> properties)
    {
        foreach (var property in properties)
        {
            if (IsScaleProperty(property)) return Atoi(property[(BeholderScaleKey.Length + 1)..]);
        }

        return null;
    }

    /// <summary>
    /// The scale the patch makes a Beholder with <paramref name="value"/> (<see cref="BeholderScaleValue"/>): null (Xantam
    /// himself) without one, at 0 or less, or at 100; else 10-300 (below 10 counts as 10, above 300 as 300).
    /// </summary>
    public static int? MiniBeholderScale(int? value) =>
        value is not { } v || v <= 0 || v == XantamScale ? null : Math.Clamp(v, MiniBeholderScaleMin, MiniBeholderScaleMax);

    /// <summary>
    /// What in <paramref name="properties"/> looks meant for a Beholder's scale but isn't read: a second scale= (only the first
    /// counts), "Scale=", "scale =", " scale=" (the game wants exactly "scale="), or a value with no number in front.
    /// </summary>
    public static IReadOnlyList<string> BeholderScaleUnread(IEnumerable<string> properties) =>
        ScaleUnread(properties, "this Beholder is Xantam himself");

    /// <summary>
    /// The white dragon's class: Ciraxis, the boss (ICECAVE3; SNOWPEAK's cutscene), or with a scale= property and White Dragon
    /// Wyrmlings in the executable (BgdaExecutable.Wyrmlings.cs) a wyrmling at that percentage of his size. The patch reads
    /// scale= as Mini Beholders does a Beholder's.
    /// </summary>
    public const string DragonClass = "Dragon";

    /// <summary>What Add Object puts in a new wyrmling's properties: a third of Ciraxis's size.</summary>
    public const string WyrmlingPreset = "scale=33";

    /// <summary>The scales a wyrmling can have (a smaller one is this, a larger one the most), and Ciraxis's own.</summary>
    public const int WyrmlingScaleMin = 10, WyrmlingScaleMax = 300, CiraxisScale = 100;

    /// <summary>True for the white dragon's class, the one White Dragon Wyrmlings reads scale= on.</summary>
    public static bool IsDragonClass(string className) => className == DragonClass;

    /// <summary>
    /// The number a Dragon's <paramref name="properties"/> give the patch, as it reads them (FUN_0012CB48): the first property
    /// that starts with exactly "scale=", its value as C's atoi reads it; null when no property is a scale=.
    /// </summary>
    public static int? DragonScaleValue(IEnumerable<string> properties) => BeholderScaleValue(properties);

    /// <summary>
    /// The scale the patch makes a Dragon with <paramref name="value"/> (<see cref="DragonScaleValue"/>): null (Ciraxis
    /// himself) without one, at 0 or less, or at 100; else 10-300 (below 10 counts as 10, above 300 as 300).
    /// </summary>
    public static int? WyrmlingScale(int? value) =>
        value is not { } v || v <= 0 || v == CiraxisScale ? null : Math.Clamp(v, WyrmlingScaleMin, WyrmlingScaleMax);

    /// <summary>
    /// What in <paramref name="properties"/> looks meant for a Dragon's scale but isn't read: a second scale= (only the first
    /// counts), "Scale=", "scale =", " scale=" (the game wants exactly "scale="), or a value with no number in front.
    /// </summary>
    public static IReadOnlyList<string> DragonScaleUnread(IEnumerable<string> properties) =>
        ScaleUnread(properties, "this Dragon is Ciraxis himself");

    /// <summary>A scale='s problems (BeholderScaleUnread, DragonScaleUnread); <paramref name="boss"/> says what 0 makes it.</summary>
    private static IReadOnlyList<string> ScaleUnread(IEnumerable<string> properties, string boss)
    {
        var problems = new List<string>();
        var found = false;
        foreach (var property in properties)
        {
            if (IsScaleProperty(property))
            {
                var value = property[(BeholderScaleKey.Length + 1)..];
                if (found) problems.Add($"Only the first scale= counts: the game doesn't read \"{property}\".");
                else if (!StartsWithNumber(value))
                    problems.Add($"\"{property}\" has no number, so the game reads 0: {boss}.");
                found = true;
                continue;
            }

            var equals = property.IndexOf('=');
            var name = equals < 0 ? property : property[..equals];
            if (name.Trim().Equals(BeholderScaleKey, StringComparison.OrdinalIgnoreCase))
                problems.Add($"The game doesn't read \"{property}\": it wants scale= exactly (lower case, no spaces).");
        }

        return problems;
    }

    private static bool IsScaleProperty(string property) => IsKeyProperty(property, BeholderScaleKey);

    /// <summary>
    /// The cat's class (no level of the game has one): it wanders, or with type= not 0 sits for good. With Friendly Cats in
    /// the executable (BgdaExecutable.Cats.cs) it doesn't stop the heroes talking, and color=1 to 9 picks its coat.
    /// </summary>
    public const string CatClass = "Cat";

    /// <summary>The property that makes a cat sit for good when it isn't 0 (the game compares the four letters, then wants '=').</summary>
    public const string CatTypeKey = "type";

    /// <summary>The property Friendly Cats reads a cat's coat from: 1 to 9 is cata.tex to cati.tex.</summary>
    public const string CatColorKey = "color";

    /// <summary>What Add Object puts in a new sitting cat's properties.</summary>
    public const string SittingCatPreset = "type=1";

    /// <summary>The value of a Cat's first type= as the game reads it (FUN_0012CB48: C's atoi); null when it has none.</summary>
    public static int? CatTypeValue(IEnumerable<string> properties) => FirstIntValue(properties, CatTypeKey);

    /// <summary>The value of a Cat's first color= as Friendly Cats reads it (FUN_0012CB48: C's atoi); null when it has none.</summary>
    public static int? CatColorValue(IEnumerable<string> properties) => FirstIntValue(properties, CatColorKey);

    /// <summary>The coat Friendly Cats gives a cat with color= <paramref name="color"/>: 0-8 (cata to cati) for 1-9, else null (random).</summary>
    public static int? CatCoat(int? color) => color is >= 1 and <= 9 ? color - 1 : null;

    /// <summary>
    /// What in a Cat's <paramref name="properties"/> looks meant for its type or coat but isn't read as meant: a second type= or
    /// color= (only the first counts), "Type=", "color =", " color=" (the game wants the names exactly), a value with no number
    /// in front, or a color outside 1 to 9.
    /// </summary>
    public static IReadOnlyList<string> CatUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var list = properties as IReadOnlyCollection<string> ?? properties.ToList();
        foreach (var key in new[] { CatTypeKey, CatColorKey })
        {
            var found = false;
            foreach (var property in list)
            {
                if (IsKeyProperty(property, key))
                {
                    var value = property[(key.Length + 1)..];
                    if (found)
                    {
                        problems.Add($"Only the first {key}= counts: the game doesn't read \"{property}\".");
                    }
                    else if (!StartsWithNumber(value))
                    {
                        problems.Add(key == CatTypeKey
                            ? $"\"{property}\" has no number, so the game reads 0: this cat wanders."
                            : $"\"{property}\" has no number, so the game reads 0: this cat's coat is random.");
                    }
                    else if (key == CatColorKey && Atoi(value) is var color && color != 0 && CatCoat(color) == null)
                    {
                        problems.Add($"\"{property}\" isn't 1 to 9, so this cat's coat is random.");
                    }

                    found = true;
                    continue;
                }

                var equals = property.IndexOf('=');
                var name = equals < 0 ? property : property[..equals];
                if (name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    problems.Add($"The game doesn't read \"{property}\": it wants {key}= exactly (lower case, no spaces).");
            }
        }

        return problems;
    }

    /// <summary>
    /// The fountain fish's class: the game's Town, CutTown and SHELLS1 place some, but its object factory has none until Spitting Fish
    /// (BgdaExecutable.Fish.cs) gives it the class. The object is only the jet: Town's stone fish are part of the level itself.
    /// </summary>
    public const string FishClass = "spittingFish";

    /// <summary>The sewers' outfall, whose code the fish shares. With Spitting Fish in, one in the level "town" becomes a fish.</summary>
    public const string WaterSpoutClass = "WaterSpout";

    /// <summary>The properties Spitting Fish reads: how far below the mouth the jet lands, and how far out.</summary>
    public const string FishDropKey = "drop", FishDistanceKey = "distance";

    /// <summary>The value of a fish's first drop= as the patch reads it (FUN_0012CB48: C's atoi); null when it has none.</summary>
    public static int? FishDropValue(IEnumerable<string> properties) => FirstIntValue(properties, FishDropKey);

    /// <summary>The value of a fish's first distance= as the patch reads it; null when it has none.</summary>
    public static int? FishDistanceValue(IEnumerable<string> properties) => FirstIntValue(properties, FishDistanceKey);

    /// <summary>
    /// What in a fish's <paramref name="properties"/> looks meant for its drop or distance but isn't read as meant: a second drop= or distance=
    /// (only the first counts), "Drop=", "drop =", " drop=" (the game wants the names exactly), or a value that isn't above 0.
    /// </summary>
    public static IReadOnlyList<string> FishUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var list = properties as IReadOnlyCollection<string> ?? properties.ToList();
        foreach (var key in new[] { FishDropKey, FishDistanceKey })
        {
            var found = false;
            foreach (var property in list)
            {
                if (IsKeyProperty(property, key))
                {
                    if (found) problems.Add($"Only the first {key}= counts: the game doesn't read \"{property}\".");
                    else if (Atoi(property[(key.Length + 1)..]) <= 0)
                        problems.Add($"\"{property}\" isn't a whole number above 0, so the jet lands as without {key}=.");
                    found = true;
                    continue;
                }

                var equals = property.IndexOf('=');
                var name = equals < 0 ? property : property[..equals];
                if (name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    problems.Add($"The game doesn't read \"{property}\": it wants {key}= exactly (lower case, no spaces).");
            }
        }

        return problems;
    }

    /// <summary>
    /// The spiders' classes: SmallSpider and Spider (the giant one). With the spiders patch in the executable
    /// (BgdaExecutable.Spiders.cs), sword=1 makes one a Sword Spider and phase=1 a Phase Spider, and brood=1 makes a Spider a
    /// Broodmother.
    /// </summary>
    public const string SmallSpiderClass = "SmallSpider", SpiderClass = "Spider";

    /// <summary>The properties the spiders patch reads (the game compares the five letters, then wants '='); above 0 is on.</summary>
    public const string SpiderSwordKey = "sword", SpiderPhaseKey = "phase", SpiderBroodKey = "brood";

    /// <summary>What Add Object puts in a new Sword Spider's and Phase Spider's properties.</summary>
    public const string SwordSpiderPreset = "sword=1", PhaseSpiderPreset = "phase=1";

    /// <summary>What Add Object puts in a new Broodmother's and Sword Broodmother's properties (one a line).</summary>
    public const string BroodmotherPreset = "brood=1", SwordBroodmotherPreset = "brood=1\nsword=1";

    /// <summary>True for the spiders' two classes.</summary>
    public static bool IsSpiderClass(string className) => className is SmallSpiderClass or SpiderClass;

    /// <summary>The value of a spider's first sword= as the patch reads it (FUN_0012CB48: C's atoi); null when it has none.</summary>
    public static int? SpiderSwordValue(IEnumerable<string> properties) => FirstIntValue(properties, SpiderSwordKey);

    /// <summary>The value of a spider's first phase= as the patch reads it; null when it has none.</summary>
    public static int? SpiderPhaseValue(IEnumerable<string> properties) => FirstIntValue(properties, SpiderPhaseKey);

    /// <summary>The value of a spider's first brood= as the patch reads it; null when it has none.</summary>
    public static int? SpiderBroodValue(IEnumerable<string> properties) => FirstIntValue(properties, SpiderBroodKey);

    /// <summary>
    /// What sword= and phase= above 0 make a spider of either class with the spiders patch (brood= aside: it depends on the class,
    /// <see cref="SpiderKindOf(string, IEnumerable{string})"/>).
    /// </summary>
    public static SpiderKind SpiderKindOf(IEnumerable<string> properties)
    {
        var list = properties as IReadOnlyCollection<string> ?? properties.ToList();
        return (SpiderSwordValue(list) > 0 ? SpiderKind.Sword : SpiderKind.Ordinary) |
               (SpiderPhaseValue(list) > 0 ? SpiderKind.Phase : SpiderKind.Ordinary);
    }

    /// <summary>
    /// What a spider of <paramref name="className"/> with <paramref name="properties"/> is with the spiders patch, as the game
    /// works it out: sword= and phase= above 0, and on a giant Spider brood= above 0 makes her a Broodmother, who doesn't
    /// blink (her phase bit cleared). brood= does nothing on a SmallSpider.
    /// </summary>
    public static SpiderKind SpiderKindOf(string className, IEnumerable<string> properties)
    {
        var list = properties as IReadOnlyCollection<string> ?? properties.ToList();
        var kind = SpiderKindOf(list);
        return className == SpiderClass && SpiderBroodValue(list) > 0 ? kind & SpiderKind.Sword | SpiderKind.Brood : kind;
    }

    /// <summary>
    /// What in a spider's <paramref name="properties"/> looks meant for sword=, phase= or brood= but isn't read as meant: a
    /// second one (only the first counts), "Sword=", "phase =", " brood=" (the game wants the names exactly), or a value with no
    /// number in front.
    /// </summary>
    public static IReadOnlyList<string> SpiderUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var list = properties as IReadOnlyCollection<string> ?? properties.ToList();
        foreach (var key in new[] { SpiderSwordKey, SpiderPhaseKey, SpiderBroodKey })
        {
            var found = false;
            foreach (var property in list)
            {
                if (IsKeyProperty(property, key))
                {
                    var value = property[(key.Length + 1)..];
                    if (found) problems.Add($"Only the first {key}= counts: the game doesn't read \"{property}\".");
                    else if (!StartsWithNumber(value))
                        problems.Add($"\"{property}\" has no number, so the game reads 0: it isn't a " +
                                     (key == SpiderSwordKey ? "Sword Spider." : key == SpiderPhaseKey ? "Phase Spider." : "Broodmother."));
                    found = true;
                    continue;
                }

                var equals = property.IndexOf('=');
                var name = equals < 0 ? property : property[..equals];
                if (name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    problems.Add($"The game doesn't read \"{property}\": it wants {key}= exactly (lower case, no spaces).");
            }
        }

        return problems;
    }

    /// <summary>
    /// The property Champion Monsters reads (BgdaExecutable.Champions.cs; the game compares the eight letters, then wants '='):
    /// below 0 never a Champion, 2 to 9 one with that power, 1 or 10 and up one with a power at random, 0 or none by chance.
    /// </summary>
    public const string ChampionKey = "champion";

    /// <summary>What Add Object puts in a new Champion's properties: always one, with a power at random.</summary>
    public const string ChampionPreset = "champion=1";

    /// <summary>The classes that can be Champions: the 31 kinds Improved Enemy AI knows, the Wisp left out.</summary>
    public static IReadOnlyList<string> ChampionClasses => Executable.ChampionPatch.Kinds;

    /// <summary>The two of them the game gives no properties (the base creature constructor's t1 = 0): Champions by chance only.</summary>
    public static readonly IReadOnlyList<string> ChampionClassesWithoutProperties = new[] { "GelCube", "Slime" };

    /// <summary>True for a class that can be a Champion.</summary>
    public static bool IsChampionClass(string className) => ChampionClasses.Contains(className, StringComparer.Ordinal);

    /// <summary>True for a class that can be a Champion and reads champion=.</summary>
    public static bool ReadsChampion(string className) =>
        IsChampionClass(className) && !ChampionClassesWithoutProperties.Contains(className, StringComparer.Ordinal);

    /// <summary>The value of the first champion= as the patch reads it (FUN_0012CB48: C's atoi); null when there is none.</summary>
    public static int? ChampionValue(IEnumerable<string> properties) => FirstIntValue(properties, ChampionKey);

    /// <summary>
    /// What <paramref name="value"/> (<see cref="ChampionValue"/>) makes a monster with the patch, and with
    /// <see cref="ChampionChoice.Power"/> which power (1 Fiery to 8 Stoneskin; champion=2 to 9).
    /// </summary>
    public static (ChampionChoice Choice, int Power) ChampionChoiceOf(int? value) => value switch
    {
        null or 0 => (ChampionChoice.Chance, 0),
        < 0 => (ChampionChoice.Never, 0),
        >= 2 and <= 9 => (ChampionChoice.Power, value.Value - 1),
        _ => (ChampionChoice.AnyPower, 0)
    };

    /// <summary>The champion= that makes a monster a Champion with <paramref name="power"/> (1-8), or with any power (0).</summary>
    public static string ChampionPresetFor(int power) =>
        power is >= 0 and <= 8 ? $"{ChampionKey}={(power == 0 ? 1 : power + 1)}" : throw new ArgumentOutOfRangeException(nameof(power));

    /// <summary>True when a property looks meant for champion=: its name is "champion" in any case, with or without spaces.</summary>
    public static bool MentionsChampion(IEnumerable<string> properties) => properties.Any(property =>
    {
        var equals = property.IndexOf('=');
        return (equals < 0 ? property : property[..equals]).Trim().Equals(ChampionKey, StringComparison.OrdinalIgnoreCase);
    });

    /// <summary>
    /// What in <paramref name="properties"/> looks meant for champion= but isn't read as meant: a second one (only the first
    /// counts), "Champion=", "champion =", " champion=" (the game wants the name exactly), or a value with no number in front.
    /// </summary>
    public static IReadOnlyList<string> ChampionUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var found = false;
        foreach (var property in properties)
        {
            if (IsKeyProperty(property, ChampionKey))
            {
                var value = property[(ChampionKey.Length + 1)..];
                if (found) problems.Add($"Only the first {ChampionKey}= counts: the game doesn't read \"{property}\".");
                else if (!StartsWithNumber(value))
                    problems.Add($"\"{property}\" has no number, so the game reads 0: it is a Champion only by chance.");
                found = true;
                continue;
            }

            var equals = property.IndexOf('=');
            var name = equals < 0 ? property : property[..equals];
            if (name.Trim().Equals(ChampionKey, StringComparison.OrdinalIgnoreCase))
                problems.Add($"The game doesn't read \"{property}\": it wants {ChampionKey}= exactly (lower case, no spaces).");
        }

        return problems;
    }

    /// <summary>
    /// The crypt ghost's class (CRYPT1, CRYPT2 and TOWERH have them). The game gives a GhostMale none of its properties (its
    /// constructor looks for them at +0x2C, where the object factory never puts them), so callName and the rest do nothing on
    /// one. With Shadows in the executable (BgdaExecutable.Shadows.cs), shadow= above 0 makes one a Shadow, which gets them.
    /// </summary>
    public const string GhostClass = "GhostMale";

    /// <summary>The property Shadows reads (the game compares the six letters, then wants '='): above 0 a Shadow.</summary>
    public const string ShadowKey = "shadow";

    /// <summary>What Add Object puts in a new Shadow's properties.</summary>
    public const string ShadowPreset = "shadow=1";

    /// <summary>True for the crypt ghost's class, the one Shadows reads shadow= on.</summary>
    public static bool IsGhostClass(string className) => className == GhostClass;

    /// <summary>The value of the first shadow= as the patch reads it (FUN_0012CB48: C's atoi); null when there is none.</summary>
    public static int? ShadowValue(IEnumerable<string> properties) => FirstIntValue(properties, ShadowKey);

    /// <summary>True when <paramref name="properties"/> make a GhostMale a Shadow with the patch in: shadow= above 0.</summary>
    public static bool IsShadow(IEnumerable<string> properties) => ShadowValue(properties) > 0;

    /// <summary>True when a property looks meant for shadow=: its name is "shadow" in any case, with or without spaces.</summary>
    public static bool MentionsShadow(IEnumerable<string> properties) => properties.Any(property =>
    {
        var equals = property.IndexOf('=');
        return (equals < 0 ? property : property[..equals]).Trim().Equals(ShadowKey, StringComparison.OrdinalIgnoreCase);
    });

    /// <summary>
    /// What in <paramref name="properties"/> looks meant for shadow= but isn't read as meant: a second one (only the first
    /// counts), "Shadow=", "shadow =", " shadow=" (the game wants the name exactly), or a value with no number in front.
    /// </summary>
    public static IReadOnlyList<string> ShadowUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var found = false;
        foreach (var property in properties)
        {
            if (IsKeyProperty(property, ShadowKey))
            {
                var value = property[(ShadowKey.Length + 1)..];
                if (found) problems.Add($"Only the first {ShadowKey}= counts: the game doesn't read \"{property}\".");
                else if (!StartsWithNumber(value))
                    problems.Add($"\"{property}\" has no number, so the game reads 0: it isn't a Shadow.");
                found = true;
                continue;
            }

            var equals = property.IndexOf('=');
            var name = equals < 0 ? property : property[..equals];
            if (name.Trim().Equals(ShadowKey, StringComparison.OrdinalIgnoreCase))
                problems.Add($"The game doesn't read \"{property}\": it wants {ShadowKey}= exactly (lower case, no spaces).");
        }

        return problems;
    }

    /// <summary>True when <paramref name="property"/> starts with exactly <paramref name="key"/> and '=', as FUN_0012CB48 matches.</summary>
    private static bool IsKeyProperty(string property, string key) =>
        property.Length > key.Length && property.StartsWith(key, StringComparison.Ordinal) && property[key.Length] == '=';

    /// <summary>The first property named exactly <paramref name="key"/>, its value as C's atoi reads it; null when there is none.</summary>
    private static int? FirstIntValue(IEnumerable<string> properties, string key)
    {
        foreach (var property in properties)
        {
            if (IsKeyProperty(property, key)) return Atoi(property[(key.Length + 1)..]);
        }

        return null;
    }

    private static bool IsCSpace(char c) => c is ' ' or '\t' or '\n' or '\v' or '\f' or '\r';

    private static bool StartsWithNumber(string text)
    {
        var i = 0;
        while (i < text.Length && IsCSpace(text[i])) i++;
        if (i < text.Length && text[i] is '+' or '-') i++;
        return i < text.Length && char.IsAsciiDigit(text[i]);
    }

    /// <summary>C's atoi: leading white space, an optional sign, then digits (as many as there are); 0 when there are none.</summary>
    internal static int Atoi(string text)
    {
        var i = 0;
        while (i < text.Length && IsCSpace(text[i])) i++;
        var negative = false;
        if (i < text.Length && text[i] is '+' or '-') negative = text[i++] == '-';
        long value = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            value = Math.Min(value * 10 + (text[i++] - '0'), int.MaxValue + 1L);
        }

        return (int)Math.Clamp(negative ? -value : value, int.MinValue, int.MaxValue);
    }

    /// <summary>An object faces one of 16 directions, 22.5° apart.</summary>
    public const double FacingStep = 22.5;

    /// <summary>The I6 value for <paramref name="degrees"/>: the direction (0-15) in the top four bits.</summary>
    public static short FacingToI6(double degrees)
    {
        if (!double.IsFinite(degrees)) throw new ArgumentOutOfRangeException(nameof(degrees));
        var step = (int)(Math.Round(degrees / FacingStep) % 16);
        if (step < 0) step += 16;
        return unchecked((short)(step << 12));
    }

    /// <summary>The direction an object faces, in degrees (0 to 337.5).</summary>
    public static double FacingOf(short i6) => FacingStep * ((ushort)i6 >> 12);

    /// <summary>Why <paramref name="className"/> can't be an object's class, or null when it can.</summary>
    public static string? CheckClassName(string className)
    {
        if (string.IsNullOrWhiteSpace(className)) return "Choose what to add.";
        foreach (var c in className)
        {
            if (c <= ' ' || c > '~') return "A class name is plain letters and digits, without spaces.";
        }

        return null;
    }

    /// <summary>Why <paramref name="property"/> can't be an object property, or null when it can.</summary>
    public static string? CheckProperty(string property)
    {
        var equals = property.IndexOf('=');
        if (equals <= 0) return $"\"{property}\" isn't name=value.";
        foreach (var c in property)
        {
            if (c < ' ' || c > '~') return $"\"{property}\" has characters the game can't read; use plain ASCII.";
        }

        return null;
    }

    /// <summary>
    /// A new object of <paramref name="className"/> at (x, y, z) in the level's
    /// units, facing <paramref name="degrees"/>, with "name=value"
    /// <paramref name="properties"/>. Throws <see cref="ArgumentException"/>
    /// when the class or a property can't be written.
    /// </summary>
    public static ObjectData Create(string className, float x, float y, float z, double degrees,
        IEnumerable<string> properties)
    {
        Require(CheckClassName(className), nameof(className));
        var list = properties.ToList();
        foreach (var property in list) Require(CheckProperty(property), nameof(properties));
        foreach (var value in new[] { x, y, z })
        {
            if (!float.IsFinite(value)) throw new ArgumentException("Enter a position.", nameof(x));
        }

        return new ObjectData(className, FacingToI6(degrees), new[] { x, y, z }, list);
    }

    /// <summary>
    /// The properties of a <see cref="ModelPropClass"/> showing <paramref name="model"/> from <paramref name="archive"/>, with
    /// <paramref name="animMask"/> (the model's options, VifMeshOptions) when it isn't 0.
    /// </summary>
    public static List<string> ModelPropProperties(string archive, string model, string texture, string anim,
        bool noCollide, uint animMask = 0)
    {
        var properties = new List<string>();
        if (noCollide) properties.Add("noCollide=1");
        properties.Add($"lump={archive}");
        properties.Add($"model={model}");
        properties.Add($"texture={texture}");
        properties.Add($"anim={anim}");
        if (animMask != 0) properties.Add($"{AnimMaskKey}={animMask.ToString(CultureInfo.InvariantCulture)}");
        return properties;
    }

    /// <summary>
    /// The <see cref="ModelPropClass"/> property that picks which parts of its model are drawn (VifMeshOptions): FUN_001133A8
    /// reads the first one with sscanf "%d".
    /// </summary>
    public const string AnimMaskKey = "animMask";

    /// <summary>The first animMask= as the game reads it (a 32-bit number; -1 is every bit), or null when there is none.</summary>
    public static uint? AnimMaskValue(IEnumerable<string> properties) =>
        FirstIntValue(properties, AnimMaskKey) is { } value ? unchecked((uint)value) : null;

    /// <summary>
    /// What in a model prop's <paramref name="properties"/> looks meant for animMask but isn't read as meant: a second animMask=
    /// (only the first counts), "animmask=" or " animMask=" (the game wants the name exactly), or a value with no number in front.
    /// </summary>
    public static IReadOnlyList<string> AnimMaskUnread(IEnumerable<string> properties)
    {
        var problems = new List<string>();
        var found = false;
        foreach (var property in properties)
        {
            if (IsKeyProperty(property, AnimMaskKey))
            {
                if (found) problems.Add($"Only the first {AnimMaskKey}= counts: the game doesn't read \"{property}\".");
                else if (!StartsWithNumber(property[(AnimMaskKey.Length + 1)..]))
                    problems.Add($"\"{property}\" has no number in front, so the game doesn't read it as one.");
                found = true;
                continue;
            }

            var equals = property.IndexOf('=');
            var name = equals < 0 ? property : property[..equals];
            if (name.Trim().Equals(AnimMaskKey, StringComparison.OrdinalIgnoreCase))
                problems.Add($"The game doesn't read \"{property}\": it wants {AnimMaskKey}= exactly (that case, no spaces).");
        }

        return problems;
    }

    /// <summary>
    /// Why <paramref name="archive"/> can't give a <see cref="ModelPropClass"/>
    /// these files, or null when it can. Each must be an entry of the archive as
    /// it will be saved, spelled exactly: the game compares names byte by byte.
    /// </summary>
    public static string? CheckModelProp(LmpFile archive, string model, string texture, string anim)
    {
        var names = new HashSet<string>(archive.EffectiveEntryNames(), StringComparer.Ordinal);

        string? Check(string file, string extension, string what)
        {
            if (string.IsNullOrEmpty(file)) return $"Choose the {what} ({extension}).";
            if (!file.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return $"The {what} must be a {extension} file.";
            return names.Contains(file) ? null : $"{archive.Name} has no {file}.";
        }

        return Check(model, ".vif", "model") ?? Check(texture, ".tex", "texture") ?? Check(anim, ".anm", "animation");
    }

    /// <summary>The classes whose model comes from <paramref name="archive"/> (e.g. chest.lmp: Chest).</summary>
    public static IReadOnlyList<BgdaObjectClass> ClassesUsing(string archive) => BgdaObjectClasses.All
        .Where(c => string.Equals(c.Archive, archive, StringComparison.OrdinalIgnoreCase))
        .ToList();

    private static void Require(string? problem, string parameter)
    {
        if (problem != null) throw new ArgumentException(problem, parameter);
    }
}
