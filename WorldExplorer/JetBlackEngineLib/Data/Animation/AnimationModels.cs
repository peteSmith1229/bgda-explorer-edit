using System.IO;

namespace JetBlackEngineLib.Data.Animation;

/// <summary>
/// Which model of an archive an animation belongs to. The game's scripts and object classes say so by name, and the
/// animation file itself only holds a skeleton, so it is worked out: the skeletons must match, then the names, then
/// the model that uses most of the skeleton (a character's body, not its hair or belt).
/// </summary>
public static class AnimationModels
{
    /// <param name="Name">The entry's name, such as "bartender.vif".</param>
    /// <param name="Bones">Model.CountBones: one more than the highest bone it uses, 0 when it isn't skinned.</param>
    /// <param name="Size">The entry's size in bytes.</param>
    public readonly record struct Candidate(string Name, int Bones, int Size);

    /// <summary>Fewer letters in common than this say nothing ("hair1.vif" and "hch_idle.anm").</summary>
    private const int LettersThatCount = 3;

    /// <summary>Whether a model that uses <paramref name="modelBones"/> bones can be posed by an animation that has <paramref name="animationBones"/>.</summary>
    /// <remarks>The animation may have more: bones at the end that move no vertex (roots, hands to hold things).</remarks>
    public static bool Fits(int modelBones, int animationBones) => modelBones > 0 && modelBones <= animationBones;

    /// <summary>
    /// The models in the order to try them by name and size alone, the likeliest first: names that begin like the
    /// animation's, then full models before their distant versions ("lowbartender.vif"), then the bigger.
    /// </summary>
    public static IEnumerable<string> Likeliest(string animation, IReadOnlyCollection<(string Name, int Size)> models)
    {
        var names = new HashSet<string>(models.Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
        return models
            .OrderByDescending(m => SharedStart(animation, m.Name))
            .ThenBy(m => IsDistant(m.Name, names))
            .ThenByDescending(m => m.Size)
            .Select(m => m.Name);
    }

    /// <summary>The model <paramref name="animation"/> most likely moves, or null when none of them fits its skeleton.</summary>
    public static string? Pick(string animation, int animationBones, IReadOnlyCollection<Candidate> models)
    {
        var names = new HashSet<string>(models.Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
        return models
            .Where(m => Fits(m.Bones, animationBones))
            .OrderByDescending(m => SharedStart(animation, m.Name))
            .ThenBy(m => IsDistant(m.Name, names))
            .ThenByDescending(m => m.Bones)
            .ThenByDescending(m => m.Size)
            .Select(m => m.Name)
            .FirstOrDefault();
    }

    /// <summary>How many letters the two names begin with alike, 0 when too few to mean anything.</summary>
    private static int SharedStart(string animation, string model)
    {
        var a = Path.GetFileNameWithoutExtension(animation);
        var m = Path.GetFileNameWithoutExtension(model);
        var n = 0;
        while (n < a.Length && n < m.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(m[n])) n++;
        return n >= LettersThatCount ? n : 0;
    }

    /// <summary>"lowbartender.vif" beside "bartender.vif", or any "low…" name: the model drawn from far away.</summary>
    private static bool IsDistant(string name, HashSet<string> names) =>
        name.StartsWith("low", StringComparison.OrdinalIgnoreCase) &&
        (names.Contains(name[3..]) || names.Any(n => !n.StartsWith("low", StringComparison.OrdinalIgnoreCase)));
}
