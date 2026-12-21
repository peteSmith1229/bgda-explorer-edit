using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// A level's elements as they stood at one moment, for undo and redo: which elements the list held and in what
/// order (a duplicate appends an element or takes over a deleted one's slot), which were deleted, and everything
/// the editor can change on each.
///
/// <para><see cref="Restore"/> puts the same <see cref="WorldElement"/> instances back rather than copies, so
/// whatever refers to an element (its geometry, its tree node) still means the same one.</para>
/// </summary>
public sealed class WorldElementsSnapshot
{
    private readonly record struct State(
        WorldElement Element,
        Vector3D Position,
        // Dragging moves the bounds with the element (they drive in-game culling), so they go back too.
        Rect3D BoundingBox,
        bool NegYaxis,
        double SinAlpha,
        double CosAlpha,
        bool UsesRotFlags,
        int XyzRotFlags,
        // The texture it shows and, while that is another copy's (BgdaWorldTextures), its own.
        WorldElementDataInfo? DataInfo,
        WriteableBitmap? Texture,
        WorldElementDataInfo? OwnDataInfo,
        WriteableBitmap? OwnTexture,
        bool IsDeleted,
        int ElementIndex,
        int OriginalIndex);

    private readonly List<State> _states;

    private WorldElementsSnapshot(List<State> states) => _states = states;

    /// <summary>No elements: a level that isn't open.</summary>
    public static WorldElementsSnapshot Empty { get; } = new(new List<State>());

    /// <summary>How many elements the list held, deleted ones included.</summary>
    public int Count => _states.Count;

    public static WorldElementsSnapshot Capture(IReadOnlyCollection<WorldElement> elements)
    {
        var states = new List<State>(elements.Count);
        foreach (var e in elements)
        {
            states.Add(new State(e, e.Position, e.BoundingBox, e.NegYaxis, e.SinAlpha, e.CosAlpha, e.UsesRotFlags,
                e.XyzRotFlags, e.DataInfo, e.Texture, e.OwnDataInfo, e.OwnTexture, e.IsDeleted, e.ElementIndex,
                e.OriginalIndex));
        }

        return new WorldElementsSnapshot(states);
    }

    /// <summary>
    /// Makes <paramref name="elements"/> what it was when the snapshot was taken. Returns true when that brought
    /// elements back or took some away (an undone deletion or duplicate), false when it only changed the elements there.
    /// </summary>
    public bool Restore(IList<WorldElement> elements)
    {
        var setChanged = elements.Count != _states.Count;
        for (var i = 0; !setChanged && i < _states.Count; i++)
        {
            setChanged = !ReferenceEquals(elements[i], _states[i].Element) || elements[i].IsDeleted != _states[i].IsDeleted;
        }

        elements.Clear();
        foreach (var s in _states)
        {
            var e = s.Element;
            e.Position = s.Position;
            e.BoundingBox = s.BoundingBox;
            e.NegYaxis = s.NegYaxis;
            e.SinAlpha = s.SinAlpha;
            e.CosAlpha = s.CosAlpha;
            e.UsesRotFlags = s.UsesRotFlags;
            e.XyzRotFlags = s.XyzRotFlags;
            e.DataInfo = s.DataInfo;
            e.Texture = s.Texture;
            e.OwnDataInfo = s.OwnDataInfo;
            e.OwnTexture = s.OwnTexture;
            e.IsDeleted = s.IsDeleted;
            e.ElementIndex = s.ElementIndex;
            e.OriginalIndex = s.OriginalIndex;
            elements.Add(e);
        }

        return setChanged;
    }
}
