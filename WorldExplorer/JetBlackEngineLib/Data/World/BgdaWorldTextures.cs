namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Lets a Dark Alliance level element show the texture of another copy of itself.
///
/// <para>A level's light and shade are painted into its textures: nearly every copy of a model has its own
/// texture, lit for the spot it stands in (Cellar 1 places 1,274 elements from 67 models with 580 textures). So
/// when something is moved or deleted, the shadow it cast stays on the floor and walls behind it. The way out
/// short of repainting is to give that floor or wall piece the texture of another copy of the same piece that had
/// nothing standing by it.</para>
///
/// <para>What makes a copy a safe donor:</para>
/// <list type="bullet">
///   <item><b>The same model</b> (the same mesh in the <c>.world</c>): the same shape and texture layout. Every
///         model's copies have textures of one size in the levels checked (51 of 51 models in CELLAR1, 12 of 12
///         in SMLCAVE4).</item>
///   <item><b>The same texture cell</b>. The game streams textures by cell (720 world units square), keeping the
///         3 × 3 cells round the view loaded (FUN_00142a08). A texture from the element's own cell is loaded
///         exactly when its own texture was; one from another cell might not be.</item>
/// </list>
///
/// <para>In the record only the texture's offset in the cell's chunk changes (the i32 at +0x24), which
/// <see cref="WorldElementPatcher"/> writes from <see cref="WorldElementDataInfo.TextureNumber"/>.</para>
/// </summary>
public static class BgdaWorldTextures
{
    /// <summary>True when <paramref name="donor"/>'s texture can be shown on <paramref name="element"/>.</summary>
    public static bool CanBorrow(WorldElement element, WorldElement donor)
    {
        var mine = element.DataInfo;
        var theirs = donor.DataInfo;
        if (mine == null || theirs == null || ReferenceEquals(element, donor)) return false;
        if (element.IsDeleted || donor.IsDeleted) return false;
        return theirs.VifDataOffset == mine.VifDataOffset && theirs.TextureMod == mine.TextureMod &&
               theirs.TextureDiv == mine.TextureDiv && theirs.TextureNumber != mine.TextureNumber;
    }

    /// <summary>
    /// The elements whose texture <paramref name="element"/> could show instead of the one it shows now, nearest
    /// first: one for each different texture (the nearest element that has it).
    /// </summary>
    public static List<WorldElement> Donors(IReadOnlyList<WorldElement> elements, WorldElement element)
    {
        var nearest = new Dictionary<int, (WorldElement Element, double Distance)>();
        foreach (var other in elements)
        {
            if (!CanBorrow(element, other)) continue;
            var distance = Distance(element, other);
            var texture = other.DataInfo!.TextureNumber;
            if (!nearest.TryGetValue(texture, out var best) || distance < best.Distance)
            {
                nearest[texture] = (other, distance);
            }
        }

        return nearest.Values.OrderBy(t => t.Distance).ThenBy(t => t.Element.ElementIndex)
            .Select(t => t.Element).ToList();
    }

    /// <summary>
    /// How far apart two elements are: between the middles of their bounds, in the level view's units (a quarter
    /// of the world units the bounds are in).
    /// </summary>
    public static double Distance(WorldElement a, WorldElement b)
    {
        double dx = (a.BoundingBox.X + a.BoundingBox.SizeX / 2) - (b.BoundingBox.X + b.BoundingBox.SizeX / 2);
        double dy = (a.BoundingBox.Y + a.BoundingBox.SizeY / 2) - (b.BoundingBox.Y + b.BoundingBox.SizeY / 2);
        double dz = (a.BoundingBox.Z + a.BoundingBox.SizeZ / 2) - (b.BoundingBox.Z + b.BoundingBox.SizeZ / 2);
        return Math.Sqrt(dx * dx + dy * dy + dz * dz) / 4.0;
    }

    /// <summary>True while <paramref name="element"/> shows a texture that isn't the one it was decoded with.</summary>
    public static bool HasBorrowed(WorldElement element) => element.OwnDataInfo != null;

    /// <summary>
    /// Makes <paramref name="element"/> show <paramref name="donor"/>'s texture. Returns false, changing nothing,
    /// when the donor isn't one (<see cref="CanBorrow"/>). What the element had is kept, for
    /// <see cref="GiveBack"/>.
    /// </summary>
    public static bool Borrow(WorldElement element, WorldElement donor)
    {
        if (!CanBorrow(element, donor)) return false;
        var mine = element.DataInfo!;
        if (element.OwnDataInfo == null)
        {
            element.OwnDataInfo = mine;
            element.OwnTexture = element.Texture;
        }

        // A new DataInfo, never a changed one: copies of an element share theirs.
        element.DataInfo = new WorldElementDataInfo
        {
            VifDataOffset = mine.VifDataOffset,
            VifDataLength = mine.VifDataLength,
            TextureMod = mine.TextureMod,
            TextureDiv = mine.TextureDiv,
            TextureNumber = donor.DataInfo!.TextureNumber,
            TextureWidth = donor.DataInfo.TextureWidth,
            TextureHeight = donor.DataInfo.TextureHeight,
        };
        element.Texture = donor.Texture;

        // Borrowing its own texture back from a copy is the same as giving the borrowed one back.
        if (element.DataInfo.TextureNumber == element.OwnDataInfo.TextureNumber) GiveBack(element);
        return true;
    }

    /// <summary>Puts back the texture <paramref name="element"/> had before it borrowed one.</summary>
    public static bool GiveBack(WorldElement element)
    {
        if (element.OwnDataInfo == null) return false;
        element.DataInfo = element.OwnDataInfo;
        element.Texture = element.OwnTexture;
        element.OwnDataInfo = null;
        element.OwnTexture = null;
        return true;
    }
}
