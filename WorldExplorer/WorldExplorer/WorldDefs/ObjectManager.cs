using JetBlackEngineLib.Data.World;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Windows.Media.Media3D;

namespace WorldExplorer.WorldDefs;

public class ObjectManager
{
    private readonly ObjectDefinitions _defs;
    private readonly List<ObjectData> _objects = new();
    private readonly List<VisualObjectData> _visualObjects = new();
    
    /// <summary>
    /// The decoded objects from <c>objects.ob</c>, in original file order.
    /// <see cref="LevelObjectPropertiesArea"/> mutates these instances in place,
    /// so this list always reflects the current edited state.
    /// </summary>
    public IReadOnlyList<ObjectData> Objects => _objects;

    /// <summary>The objects that aren't drawn, as they stand far beyond any level (<see cref="VisualObjectData.OutOfView"/>).</summary>
    public IEnumerable<VisualObjectData> OutOfView => _visualObjects.Where(vod => vod.OutOfView);

    public LevelViewModel LevelViewModel { get; }

    public ObjectManager(LevelViewModel levelViewModel)
    {
        LevelViewModel = levelViewModel;
        _defs = new ObjectDefinitions(this);
    }

    public void LoadScene(byte[] data, int offset, int length)
    {
        _visualObjects.Clear();
        _objects.Clear();

        _objects.AddRange(ObDecoder.Decode(data, offset, length));

        foreach (var obj in _objects)
        {
            ParseObject(obj);
        }
    }

    /// <summary>
    /// Builds every object's visual again from the same objects (Settings changed how objects are drawn). The objects
    /// themselves, and so the level's objects.ob, don't change.
    /// </summary>
    public void RebuildVisuals()
    {
        _visualObjects.Clear();
        foreach (var obj in _objects)
        {
            ParseObject(obj);
        }
    }

    /// <summary>
    /// Adds the objects' visuals to the scene: the solid ones, or the triggers' see-through boxes. The boxes go in after
    /// everything else, as what is drawn after one can't be seen through it.
    /// </summary>
    public void AddObjectsToScene(List<ModelVisual3D> scene, bool seeThrough)
    {
        foreach (var vod in _visualObjects)
        {
            if (vod.SeeThrough == seeThrough) vod.AddToScene(scene);
        }
    }

    /// <summary>
    /// Removes only the VISUAL for an object — the ObjectData stays in the
    /// object list.  Used by ApplyChangesClicked to refresh a visual via a
    /// Remove + ParseObject round-trip.  To truly delete an object use
    /// <see cref="DeleteObject"/>.
    /// </summary>
    public void RemoveObjectFromList(VisualObjectData vod)
    {
        if (_visualObjects.Contains(vod))
        {
            _visualObjects.Remove(vod);
        }
    }
 
// ── 2. ADD this separate true-deletion method ─────────────────────────────────
 
    /// <summary>
    /// Permanently removes an object from the level: both its visual and its
    /// ObjectData entry, so the deletion is reflected when objects.ob is
    /// re-encoded on save.
    /// </summary>
    public void DeleteObject(VisualObjectData vod)
    {
        RemoveObjectFromList(vod);
 
        if (vod.ObjectData != null)
        {
            _objects.Remove(vod.ObjectData);
        }
    }

    public VisualObjectData? ParseObject(ObjectData obj)
    {
        var vod = _defs.Parse(new()
        {
            ObjectData = obj,
            Offset = new Vector3D(obj.Floats[0] / 4, obj.Floats[1] / 4, obj.Floats[2] / 4),
            ZRotation = 22.5 * (obj.I6 >> 12)
        });
        if (vod != null)
        {
            _visualObjects.Add(vod);
        }
        return vod;
    }

    /// <summary>
    /// Adds a brand-new object to the level: registers it in the object list
    /// (so it is included when objects.ob is re-encoded) and builds its visual.
    /// The caller is responsible for rebuilding the scene afterwards.
    /// </summary>
    public VisualObjectData? AddObject(ObjectData obj)
    {
        _objects.Add(obj);
        return ParseObject(obj);
    }

    public VisualObjectData? HitTest(ModelVisual3D hitResult)
    {
        foreach (var vod in _visualObjects)
        {
            if (vod.Model != null && HitTestModel(vod.Model, hitResult))
            {
                return vod;
            }
        }

        return null;
    }

    private static bool HitTestModel(ModelVisual3D? obj, ModelVisual3D hitResult)
    {
        if (obj == null) return false;
        if (obj == hitResult)
        {
            return true;
        }

        foreach (var child in obj.Children)
        {
            if (child == hitResult)
            {
                return true;
            }

            if (child is ModelVisual3D visual3D)
            {
                if (HitTestModel(visual3D, hitResult))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public ObjectData? GetObjectByName(string name)
    {
        foreach (var obj in _objects)
        {
            if (obj.Name == name)
            {
                return obj;
            }
        }

        return null;
    }

    public bool TryGetObjectByName(string name, [NotNullWhen(true)] out ObjectData? result)
    {
        result = GetObjectByName(name);
        return result != null;
    }
    /// <summary>
    /// Replaces the entire object list with <paramref name="objects"/> and rebuilds
    /// each object's visual.  Used by undo/redo to restore a captured object set.
    /// </summary>
    public void ReplaceAllObjects(IEnumerable<ObjectData> objects)
    {
        _visualObjects.Clear();
        _objects.Clear();
        _objects.AddRange(objects);
        foreach (var obj in _objects)
            ParseObject(obj);
    }
    
}