/*  Copyright (C) 2012 Ian Brown

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using WorldExplorer.Logging;
using WorldExplorer.TreeView;
using WorldExplorer.Win3D;
using WorldExplorer.WorldDefs;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>
/// Frozen element geometry keyed by (model, texture) identity. Duplicated
/// elements share their source's model and texture, so they share geometry.
/// </summary>
public sealed class ElementGeometryCache
{
    private readonly Dictionary<(Model Model, BitmapSource? Texture), Model3D> _items = new();

    /// <summary>
    /// Returns the frozen geometry for <paramref name="model"/> textured with
    /// <paramref name="texture"/>, building it on first use. Safe to call from
    /// a worker thread provided the texture is frozen (frozen WPF objects can
    /// be shared across threads).
    /// </summary>
    public Model3D Get(Model model, BitmapSource? texture)
    {
        var key = (model, texture);
        if (_items.TryGetValue(key, out var geometry)) return geometry;

        geometry = Conversions.CreateModel3D(model.MeshList, texture, null, 0);
        if (geometry.CanFreeze) geometry.Freeze();
        _items[key] = geometry;
        return geometry;
    }

    /// <summary>Builds geometry for every element of <paramref name="worldData"/>.</summary>
    public static ElementGeometryCache BuildFor(WorldData worldData)
    {
        var cache = new ElementGeometryCache();
        foreach (var element in worldData.WorldElements)
        {
            var model = worldData.GetElementModel(element);
            if (model != null) cache.Get(model, element.Texture);
        }
        return cache;
    }
}

public class LevelViewModel : BaseViewModel, ICollisionLevel
{
    /// <summary>
    /// Editor state that belongs to one level and survives switching to
    /// another level and back: undo history, the structural-edit flag and the
    /// scene caches.
    /// </summary>
    private sealed class LevelSession
    {
        public LevelEditHistory History { get; } = new();

        /// <summary>
        /// True once an element has been added or removed. While set, commits go
        /// through <see cref="WorldElementPatcher.Rebuild"/> (which can change the
        /// element count) instead of the surgical in-place patch.
        /// </summary>
        public bool ElementsDirty { get; set; }

        public ElementGeometryCache Geometry { get; set; } = new();

        /// <summary>Sky-dome geometry, decoded once per level.</summary>
        public List<Model3D>? Dome { get; set; }

        /// <summary>Texture pictures changed in this level (Dark Alliance); null until one is looked at.</summary>
        public BgdaWorldTexEdits? TexEdits { get; set; }

        /// <summary>Collision heights and block flags changed on the collision map (Dark Alliance).</summary>
        public BgdaCollisionEdits CollisionEdits { get; set; } = new();

        /// <summary>The .world as the last commit made it before the collision edits went in.</summary>
        public byte[]? CollisionBase { get; set; }

        /// <summary>What the last commit's collision edits did.</summary>
        public BgdaCollisionEdits.Report? CollisionReport { get; set; }

        /// <summary>
        /// The element Copy Element took, as it stood then. An element is a record of its own level (its mesh and
        /// texture are in the level's files), so it can only be pasted there, and is kept with it.
        /// </summary>
        public WorldElement? CopiedElement { get; set; }

        /// <summary>The squares of water Copy took instead (one, or a pool), as they stood then.</summary>
        public List<WorldElement>? CopiedWater { get; set; }

        /// <summary>What the level's water is drawn with; null until it is first drawn.</summary>
        public WaterVisuals? Water { get; set; }
    }

    private LmpFile? _domeLmp;
    private bool _enableLights = true;
    private string? _infoText;
    private List<ModelVisual3D>? _scene;
    private WorldElementTreeViewModel? _selectedElement;
    private VisualObjectData? _selectedObject;
    private Rect3D _worldBounds = Rect3D.Empty;
    private double _pieceSpan;
    private WorldData? _worldData;
    private WorldFileTreeViewModel? _worldNode;
    private LevelSession _session = new();
    private readonly Dictionary<WorldElement, ModelVisual3D> _elementVisuals = new();
    private readonly Dictionary<ModelVisual3D, WorldElement> _visualElements = new();
    private readonly List<WorldElement> _outOfViewElements = new();
    private IReadOnlyList<WorldElement> _selectedWater = Array.Empty<WorldElement>();
    private bool _wholePool = true;
    private string? _outOfViewText;

    /// <summary>
    /// The size of the level's pieces: the longest side of the box around all their meshes, each at the origin. The
    /// gizmos are sized from this, so they suit the pieces however far the level spreads.
    /// </summary>
    public double PieceSpan => _pieceSpan;

    /// <summary>The box around the level's pieces where they stand (water, the sky dome and the objects aren't counted).</summary>
    public Rect3D WorldBounds
    {
        get => _worldBounds;
        private set
        {
            _worldBounds = value;
            OnPropertyChanged(nameof(WorldBounds));
        }
    }

    public WorldFileTreeViewModel? WorldNode
    {
        get => _worldNode;
        set
        {
            _worldNode = value;
            OnPropertyChanged(nameof(WorldNode));
            OnPropertyChanged(nameof(IsEditable));
        }
    }

    public WorldData? WorldData
    {
        get => _worldData;
        set
        {
            _worldData = value;
            NewWorldLoaded(null);
            OnPropertyChanged(nameof(WorldData));
        }
    }

    /// <summary>
    /// False for read-only previews (BoS levels shown from a DDF entity or a
    /// CLP archive): those can be inspected but edits can't be saved back.
    /// </summary>
    public bool IsEditable => WorldNode != null && WorldNode.LmpFileProperty is not ClpFile;

    /// <summary>Summary shown in the level view's status overlay.</summary>
    public string? InfoText
    {
        get => _infoText;
        set
        {
            _infoText = value;
            OnPropertyChanged(nameof(InfoText));
        }
    }

    /// <summary>Says what of the level isn't drawn, as it stands far outside it (<see cref="SceneTransforms.IsInReach(Rect3D)"/>); null when all is.</summary>
    public string? OutOfViewText
    {
        get => _outOfViewText;
        private set
        {
            _outOfViewText = value;
            OnPropertyChanged(nameof(OutOfViewText));
        }
    }

    /// <summary>The elements that aren't drawn, as they stand far outside the level.</summary>
    public IReadOnlyList<WorldElement> OutOfViewElements => _outOfViewElements;

    public List<ModelVisual3D>? Scene
    {
        get => _scene;
        set
        {
            _scene = value;
            OnPropertyChanged(nameof(Scene));
        }
    }

    public bool EnableLevelSpecifiedLights
    {
        get => _enableLights;
        set
        {
            _enableLights = value;
            RebuildScene();
            OnPropertyChanged(nameof(EnableLevelSpecifiedLights));
        }
    }

    public VisualObjectData? SelectedObject
    {
        get => _selectedObject;
        set
        {
            _selectedObject = value;
            OnPropertyChanged(nameof(SelectedObject));
            OnPropertyChanged(nameof(HasSelection));
        }
    }

    /// <summary>
    /// Gets or sets the currently selected world element.
    /// </summary>
    public WorldElementTreeViewModel? SelectedElement
    {
        get => _selectedElement;
        set
        {
            // The same square again (its node was made anew, or a binding says it back): the water selected with it stays.
            var water = value?.WorldElement is not { IsWater: true } square ? Array.Empty<WorldElement>()
                : ReferenceEquals(square, _selectedElement?.WorldElement) && _selectedWater.Count > 0 ? _selectedWater
                : WaterWith(square);
            SelectWater(value, water);
        }
    }

    /// <summary>
    /// The squares of water a move, copy or deletion takes: the pool the selected square is part of, or that square alone
    /// (<see cref="WholePool"/>); after a copy, the copies. Empty while no water is selected.
    /// </summary>
    public IReadOnlyList<WorldElement> SelectedWater => _selectedWater;

    /// <summary>Whether selecting a square of water selects all of its pool (it does until the user says otherwise).</summary>
    public bool WholePool
    {
        get => _wholePool;
        set
        {
            if (_wholePool == value) return;
            _wholePool = value;
            OnPropertyChanged(nameof(WholePool));
            if (_selectedElement?.WorldElement is { IsWater: true } square) SelectWater(_selectedElement, WaterWith(square));
        }
    }

    private IReadOnlyList<WorldElement> WaterWith(WorldElement square) =>
        _wholePool && _worldData != null ? BgdaWater.Pool(_worldData.WorldElements, square) : new[] { square };

    /// <summary>Selects an element, and with a square of water the ones that go with it.</summary>
    private void SelectWater(WorldElementTreeViewModel? element, IReadOnlyList<WorldElement> water)
    {
        var before = _selectedWater;
        _selectedElement = element;
        _selectedWater = water;
        if (!ReferenceEquals(before, water))
        {
            var now = new HashSet<WorldElement>(water, ReferenceEqualityComparer.Instance);
            foreach (var square in before.Where(s => !now.Contains(s))) ShowWaterSelected(square, false);
            foreach (var square in water) ShowWaterSelected(square, true);
        }

        OnPropertyChanged(nameof(SelectedElement));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedWater));
    }

    private void ShowWaterSelected(WorldElement square, bool selected)
    {
        if (_session.Water is { } water && GetElementVisual(square) is { } visual) visual.Content = water.Get(square, selected);
    }

    public bool HasSelection => _selectedObject != null || _selectedElement != null;

    public ObjectManager ObjectManager { get; }

    public LevelViewModel(MainWindowViewModel mainViewWindow) : base(mainViewWindow)
    {
        ObjectManager = new ObjectManager(this);
    }

    public event EventHandler? SceneUpdated;

    /// <summary>
    /// Shows a decoded level. <paramref name="node"/> is the editable .world
    /// tree node, or null for a read-only preview. <paramref name="geometry"/>
    /// is optional element geometry already built on a worker thread.
    /// </summary>
    public void SetWorld(WorldFileTreeViewModel? node, WorldData? worldData, ElementGeometryCache? geometry = null)
    {
        _worldNode = node;
        _worldData = worldData;
        OnPropertyChanged(nameof(WorldNode));
        OnPropertyChanged(nameof(IsEditable));
        NewWorldLoaded(geometry);
        OnPropertyChanged(nameof(WorldData));
    }

    public void RebuildScene()
    {
        _elementVisuals.Clear();
        _visualElements.Clear();
        _outOfViewElements.Clear();
        List<ModelVisual3D> scene = new();
        AddLights(EnableLevelSpecifiedLights, scene);

        var worldBounds = Rect3D.Empty;
        var pieceBounds = Rect3D.Empty;
        var elementCount = 0;
        var waterCount = 0;

        if (_worldData != null)
        {
            foreach (var element in _worldData.WorldElements)
            {
                if (element.IsDeleted) continue;
                if (element.IsWater)
                {
                    waterCount++;
                    continue;               // see-through: after everything solid
                }

                var elementModel = _worldData.GetElementModel(element);
                if (elementModel == null) continue;

                // Geometry is built once per level and shared (frozen) across
                // rebuilds; only the cheap per-element visual + transform is new.
                var model3D = _session.Geometry.Get(elementModel, element.Texture);
                ModelVisual3D mv3d = new()
                {
                    Content = model3D,
                    Transform = SceneTransforms.BuildElementTransform(element)
                };

                elementCount++;
                var placed = mv3d.Transform.TransformBounds(model3D.Bounds);
                if (!SceneTransforms.IsInReach(placed))
                {
                    _outOfViewElements.Add(element);
                    continue;
                }

                pieceBounds.Union(model3D.Bounds);
                worldBounds.Union(placed);
                _elementVisuals[element] = mv3d;
                _visualElements[mv3d] = element;
                scene.Add(mv3d);
            }
        }

        ObjectManager.AddObjectsToScene(scene, seeThrough: false);

        AddSkyDomeModels(scene);

        if (waterCount > 0) AddWater(scene);

        ObjectManager.AddObjectsToScene(scene, seeThrough: true);

        _pieceSpan = pieceBounds.IsEmpty ? 0 : Math.Max(pieceBounds.SizeX, Math.Max(pieceBounds.SizeY, pieceBounds.SizeZ));
        WorldBounds = worldBounds;
        Scene = scene;
        OutOfViewText = DescribeOutOfView(ObjectManager.OutOfView.Count(), _outOfViewElements.Count);

        InfoText = _worldData == null
            ? null
            : $"{Plural.Of(elementCount, "element")} · {(waterCount > 0 ? $"{LevelSummary.WaterCount(waterCount)} · " : "")}{Plural.Of(ObjectManager.Objects.Count, "object")}" +
              SlotSummary() + (IsEditable ? "" : " · read-only preview");
    }

    /// <summary>The level's water, unless Settings hides it: a sheet for each square, which can be picked like any element.</summary>
    private void AddWater(List<ModelVisual3D> scene)
    {
        if (_worldData == null) return;
        _session.Water ??= WaterVisuals.For(Path.GetFileNameWithoutExtension(WorldNode?.LmpFileProperty.Name ?? MainViewModel.World?.Name ?? ""),
            MainViewModel.World?.WorldGob, App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""),
            new[] { MainViewModel.World?.DataPath, App.Settings.Get("Files.DataPath", "") });
        var selected = new HashSet<WorldElement>(_selectedWater, ReferenceEqualityComparer.Instance);
        foreach (var square in _worldData.WorldElements)
        {
            if (!square.IsWater || square.IsDeleted) continue;
            if (!SceneTransforms.IsInReach(BgdaWater.Sheet(square)))
            {
                _outOfViewElements.Add(square);
                continue;
            }

            if (!WaterVisuals.Show) continue;
            ModelVisual3D visual = new() { Content = _session.Water.Get(square, selected.Contains(square)), Transform = WaterVisuals.Place(square) };
            _elementVisuals[square] = visual;
            _visualElements[visual] = square;
            scene.Add(visual);
        }
    }

    private static string? DescribeOutOfView(int objects, int elements)
    {
        if (objects + elements == 0) return null;
        var what = string.Join(" and ", new[]
        {
            objects > 0 ? Plural.Of(objects, "object") : null,
            elements > 0 ? Plural.Of(elements, "element") : null
        }.OfType<string>());
        return objects + elements == 1
            ? $"{what} isn't shown: its position is far outside the level."
            : $"{what} aren't shown: their positions are far outside the level.";
    }

    /// <summary>
    /// Dark Alliance: how many of the 384 monster slots (768-byte object pool) the level's objects
    /// take, updated after every edit; the GOB's Overview page has the full budget.
    /// </summary>
    private string SlotSummary()
    {
        if (MainViewModel is not { } main || !ReferenceEquals(main.SelectedGame, GameOption.DarkAlliance)) return "";
        var slots = BgdaLevelBudget.CountSlots(ObjectManager.Objects.Select(o => o.Name), BgdaGameMemory.Of(GameVersion).Players);
        return $" · {slots.Medium:N0} of {BgdaLevelBudget.PoolSlots[1]:N0} monster slots" +
               (slots.NotCreated > 0 ? $" · {Plural.Of(slots.NotCreated, "object")} won't fit" : "");
    }

    private void ResetState()
    {
        _domeLmp = null;
    }

    private void NewWorldLoaded(ElementGeometryCache? geometry)
    {
        ResetState();

        // Restore this level's editor session (undo history, structural-edit
        // flag, caches) or start a fresh one. Previews get a throwaway session.
        if (_worldNode?.EditorState is LevelSession existing)
        {
            _session = existing;
        }
        else
        {
            _session = new LevelSession();
            if (_worldNode != null) _worldNode.EditorState = _session;
        }

        if (geometry != null) _session.Geometry = geometry;
        _session.Water = null;      // the executable that says its colour may be another one now

        SelectedObject = null;
        SelectedElement = null;
        LoadObjects();
        LoadSkyDome();
        RebuildScene();
        RaiseHistoryChanged();

        SceneUpdated?.Invoke(this, EventArgs.Empty);
    }

    private void LoadObjects()
    {
        if (WorldNode == null)
        {
            ObjectManager.ReplaceAllObjects(Array.Empty<ObjectData>());
            return;
        }

        var lmpFile = WorldNode.LmpFileProperty;

        if (!lmpFile.Directory.TryGetValue("objects.ob", out var obNode))
        {
            ObjectManager.ReplaceAllObjects(Array.Empty<ObjectData>());
            return;
        }

        // If an edited objects.ob has been queued (paste, duplicate, delete,
        // apply-changes), reload from THOSE bytes — otherwise a scene reload
        // would silently revert the object list to the original file content.
        if (lmpFile.PendingEdits.TryGetValue("objects.ob", out var pendingBytes))
        {
            ObjectManager.LoadScene(pendingBytes, 0, pendingBytes.Length);
        }
        else
        {
            ObjectManager.LoadScene(lmpFile.FileData, obNode.StartOffset, obNode.Length);
        }
    }

    private void LoadSkyDome()
    {
        var gobFile = WorldNode?.Parent?.Parent as GobTreeViewModel;
        var domeFile = gobFile?.Children.OfType<LmpTreeViewModel>()
            .FirstOrDefault(e => e.Label.Equals("dome.lmp", StringComparison.OrdinalIgnoreCase));
        if (domeFile == null)
        {
            _domeLmp = null;
            return;
        }

        if (domeFile.HasDummyChild)
        {
            domeFile.ForceLoadChildren();
        }

        _domeLmp = domeFile.LmpFileProperty;
    }

    private void AddSkyDomeModels(List<ModelVisual3D> scene)
    {
        if (_domeLmp == null)
        {
            return;
        }

        // Decoding the dome on every rebuild (each drag, undo, apply…) was a
        // large share of edit latency; decode once per level instead.
        _session.Dome ??= DecodeSkyDome(_domeLmp);

        foreach (var model in _session.Dome)
        {
            scene.Add(new ModelVisual3D { Content = model });
        }
    }

    private static List<Model3D> DecodeSkyDome(LmpFile domeLmp)
    {
        var models = new List<Model3D>();
        var vifChildren = domeLmp.Directory.Keys
            .Where(e => e.EndsWith(".vif", StringComparison.OrdinalIgnoreCase));

        foreach (var vifFileName in vifChildren)
        {
            if (!domeLmp.Directory.TryGetValue(vifFileName, out var vifEntry))
                continue;
            var texFilename = Path.GetFileNameWithoutExtension(vifFileName) + ".tex";

            if (!domeLmp.Directory.TryGetValue(texFilename.ToLowerInvariant(), out var texEntry))
                // Couldn't find the tex file, ignore this vif entry
                continue;

            var selectedNodeImage =
                TexDecoder.Decode(domeLmp.FileData.AsSpan().Slice(texEntry.StartOffset, texEntry.Length));
            StringLogger log = new();

            Model model = new(VifDecoder.Decode(
                log,
                domeLmp.FileData.AsSpan().Slice(vifEntry.StartOffset, vifEntry.Length),
                selectedNodeImage?.PixelWidth ?? 0,
                selectedNodeImage?.PixelHeight ?? 0));

            var newModel = Conversions.CreateModel3D(model.MeshList, selectedNodeImage);
            if (newModel.CanFreeze) newModel.Freeze();
            models.Add(newModel);
        }

        return models;
    }

    private void AddLights(bool enableLevelSpecifiedLights, List<ModelVisual3D> scene)
    {
        var ambientColor = Color.FromRgb(0x80, 0x80, 0x80);
        var directionalColor = Color.FromRgb(0x80, 0x80, 0x80);
        Vector3D directionalAngle = new(0, -1, -1);

        // Attempt to find the correct values from objects
        if (enableLevelSpecifiedLights)
        {
            if (ObjectManager.TryGetObjectByName("Ambient_Light", out var ambientLightObj))
            {
                ambientColor = Color.FromRgb((byte)ambientLightObj.Floats[0], (byte)ambientLightObj.Floats[1],
                    (byte)ambientLightObj.Floats[2]);
            }

            if (ObjectManager.TryGetObjectByName("Directional_Light", out var dirLightColorObj))
            {
                directionalColor = Color.FromRgb((byte)dirLightColorObj.Floats[0],
                    (byte)dirLightColorObj.Floats[1], (byte)dirLightColorObj.Floats[2]);
            }

            if (ObjectManager.TryGetObjectByName("Directional_LightD", out var dirLightAngleObj))
            {
                directionalAngle = new Vector3D(-dirLightAngleObj.Floats[0], -dirLightAngleObj.Floats[1],
                    -dirLightAngleObj.Floats[2]);
            }
        }

        ModelVisual3D ambientLight = new() {Content = new AmbientLight(ambientColor)};
        ModelVisual3D directionalLight = new() {Content = new DirectionalLight(directionalColor, directionalAngle)};
        scene.Add(ambientLight);
        scene.Add(directionalLight);
    }

    /// <summary>
    /// Adds <paramref name="newObject"/> to the level, rebuilds the scene,
    /// queues the updated objects.ob into the archive's pending-edit layer, and
    /// returns the new visual (or null if the object type produced no visual,
    /// e.g. a black light).
    /// </summary>
    public VisualObjectData? AddObjectToLevel(ObjectData newObject)
    {
        PushUndoSnapshot();
        var vod = ObjectManager.AddObject(newObject);
        RebuildScene();

        if (CommitChangesToArchive())
        {
            MainViewModel.MainWindow.UpdateTitle();
        }

        return vod;
    }

    /// <summary>True when there is a level edit that can be undone / redone.</summary>
    public bool CanUndo => _session.History.CanUndo;
    public bool CanRedo => _session.History.CanRedo;

    private void RaiseHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    /// <summary>
    /// Records the current level state so the next edit can be undone.  MUST be
    /// called at the START of every edit operation, before anything is mutated.
    /// No-op when no editable world is loaded.
    /// </summary>
    public void PushUndoSnapshot()
    {
        if (!IsEditable) return;
        _session.History.PushUndo(CaptureMemento());
        RaiseHistoryChanged();
    }

    /// <summary>
    /// Draws the level's objects again with the render mode now chosen in Settings (Render models/objects). Nothing in the
    /// level changes, so there's nothing to save or undo; the selected object is cleared, as its visual is replaced.
    /// </summary>
    public void RefreshObjectVisuals()
    {
        ObjectManager.RebuildVisuals();
        SelectedObject = null;
        RebuildScene();
    }

    /// <summary>Reverts the most recent edit.</summary>
    public void Undo()
    {
        if (!IsEditable) return;
        var restored = _session.History.Undo(CaptureMemento());
        if (restored != null) RestoreMemento(restored);
        RaiseHistoryChanged();
    }

    /// <summary>Re-applies the most recently undone edit.</summary>
    public void Redo()
    {
        if (!IsEditable) return;
        var restored = _session.History.Redo(CaptureMemento());
        if (restored != null) RestoreMemento(restored);
        RaiseHistoryChanged();
    }

    private LevelEditMemento CaptureMemento()
    {
        // Clone objects so the snapshot is never aliased to the live list.
        var objects = ObjectManager.Objects
            .Select(ObjectClipboard.Clone)
            .ToList();

        var elements = _worldData != null
            ? WorldElementsSnapshot.Capture(_worldData.WorldElements)
            : WorldElementsSnapshot.Empty;

        return new LevelEditMemento(objects, elements)
        {
            ElementsDirty = _session.ElementsDirty,
            TextureChunks = _session.TexEdits?.Chunks ?? new Dictionary<(int X, int Y), byte[]>(),
            CollisionEdits = _session.CollisionEdits.Clone(),
        };
    }

    private void RestoreMemento(LevelEditMemento m)
    {
        // Hand ObjectManager fresh clones so later in-place edits can't corrupt
        // the stored snapshot.
        ObjectManager.ReplaceAllObjects(
            m.Objects.Select(ObjectClipboard.Clone));

        // The elements go back to what they were: moved ones to their places, deleted ones
        // back in the level, copies made since out of it.
        var elementSetChanged = _worldData != null && m.Elements.Restore(_worldData.WorldElements);
        _session.ElementsDirty = m.ElementsDirty;

        // The elements above got the bitmaps they showed then; the chunks behind them go back too.
        if (_session.TexEdits != null) _session.TexEdits.Chunks = m.TextureChunks;

        // A copy, so later collision changes can't reach the one kept for redo.
        _session.CollisionEdits = m.CollisionEdits?.Clone() ?? new BgdaCollisionEdits();

        // The previous selection points at now-replaced instances — clear it so
        // the properties panel doesn't act on stale references.
        SelectedObject = null;
        SelectedElement = null;

        RebuildScene();

        if (CommitChangesToArchive())
            MainViewModel.MainWindow.UpdateTitle();

        // The explorer lists the level's elements: show the ones that came back, drop the ones that went.
        if (elementSetChanged) ReloadElementNodes();
    }

    /// <summary>
    /// Deletes <paramref name="vod"/> from the level, rebuilds the scene, and
    /// queues the updated objects.ob into the archive's pending-edit layer.
    /// </summary>
    public void DeleteObjectFromLevel(VisualObjectData vod)
    {
        PushUndoSnapshot();
        ObjectManager.DeleteObject(vod);

        if (SelectedObject == vod)
        {
            SelectedObject = null;
        }

        RebuildScene();

        if (CommitChangesToArchive())
        {
            MainViewModel.MainWindow.UpdateTitle();
        }
    }

    /// <summary>
    /// Duplicates the selected world element in place (small offset; water beside itself, so that the pool grows), sharing the
    /// source's geometry, then selects the copy. Changes the element count, so the
    /// .world is re-serialised with a relocated element array on commit.
    /// </summary>
    public void DuplicateSelectedElement()
    {
        if (_selectedWater.Count > 0 && _worldData != null)
            AddWaterCopies(_selectedWater, BgdaWater.Beside(_worldData.WorldElements, _selectedWater));
        else if (SelectedElement?.WorldElement is { } src)
            AddElementCopy(src, new Vector3D(src.Position.X + 2.0, src.Position.Y + 2.0, src.Position.Z));
    }

    /// <summary>True when an element of this level has been copied, so it can be pasted.</summary>
    public bool CanPasteElement => IsEditable && _worldData != null && (_session.CopiedElement != null || _session.CopiedWater != null);

    /// <summary>What <see cref="PasteElement"/> pastes: "Element", "Water" or "Pool".</summary>
    public string CopiedKind => _session.CopiedWater is { } water ? KindOf(water) : "Element";

    /// <summary>What is selected of the level's elements: "Element", "Water" (one square) or "Pool".</summary>
    public string SelectedKind => _selectedWater.Count > 0 ? KindOf(_selectedWater) : "Element";

    private static string KindOf(IReadOnlyCollection<WorldElement> water) => water.Count == 1 ? "Water" : "Pool";

    /// <summary>Remembers the selected element as it stands now, to be pasted in this level.</summary>
    public bool CopySelectedElement()
    {
        if (SelectedElement?.WorldElement is not { } src || WorldNode == null) return false;
        _session.CopiedWater = _selectedWater.Count > 0 ? _selectedWater.Select(s => s.Clone()).ToList() : null;
        _session.CopiedElement = _session.CopiedWater == null ? src.Clone() : null;
        return true;
    }

    /// <summary>
    /// Adds a copy of the copied element and selects it: standing on <paramref name="at"/> (scene units, the middle of
    /// its underside there), or a little beside where it was copied from when that is null. Water is laid around that
    /// point: at the height of water already there, or just above the ground; at its own height where
    /// <paramref name="onLevel"/> says there is neither.
    /// </summary>
    public bool PasteElement(Point3D? at, bool onLevel = true)
    {
        if (!CanPasteElement) return false;
        if (_session.CopiedWater is { } water)
        {
            var step = BgdaWater.Beside(_worldData!.WorldElements, water);
            if (at is { } middle)
            {
                var box = BgdaWater.Box(water);
                step = BgdaWater.Step(water, new Vector3D(middle.X - (box.X + (box.SizeX / 2)), middle.Y - (box.Y + (box.SizeY / 2)),
                    onLevel ? WaterHeightAt(middle) - box.Z : 0));
            }

            AddWaterCopies(water, step);
            return true;
        }

        if (_session.CopiedElement is not { } src) return false;

        var position = new Vector3D(src.Position.X + 2.0, src.Position.Y + 2.0, src.Position.Z);
        if (at is { } target && _worldData!.GetElementModel(src) is { } model)
        {
            var bounds = SceneTransforms.BuildElementTransform(src)
                .TransformBounds(_session.Geometry.Get(model, src.Texture).Bounds);
            if (!bounds.IsEmpty)
            {
                var move = target - new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z);
                position = src.Position + SceneTransforms.ToPositionChange(src, move);
                // The .world keeps sixteenths: show now where it will stand once saved.
                position = new Vector3D(Math.Round(position.X * 16) / 16, Math.Round(position.Y * 16) / 16,
                    Math.Round(position.Z * 16) / 16);
            }
        }

        AddElementCopy(src, position);
        return true;
    }

    /// <summary>How high water laid at a point of the level goes: level with the water that is there, or a film's 2 units above the ground.</summary>
    private double WaterHeightAt(Point3D at)
    {
        foreach (var square in _worldData!.WorldElements)
        {
            if (!square.IsWater || square.IsDeleted) continue;
            var sheet = BgdaWater.Sheet(square);
            if (Math.Abs(sheet.Z - at.Z) < 0.1 && at.X >= sheet.X && at.X <= sheet.X + sheet.SizeX && at.Y >= sheet.Y && at.Y <= sheet.Y + sheet.SizeY)
                return sheet.Z;
        }

        return at.Z + 0.5;
    }

    /// <summary>Adds copies of squares of water, <paramref name="step"/> away from them, and selects the copies: one undoable edit.</summary>
    private void AddWaterCopies(IReadOnlyList<WorldElement> squares, Vector3D step)
    {
        if (_worldData == null || WorldNode == null || !IsEditable || squares.Count == 0) return;
        if (_worldData.WorldElements.Count + squares.Count > short.MaxValue)
        {
            MainViewModel.Notifications.Warning("That is too much water",
                $"A square of water names the ones beside it by number, up to {short.MaxValue:N0}: the level has {_worldData.WorldElements.Count:N0} elements already.");
            return;
        }

        PushUndoSnapshot();
        var copies = new List<WorldElement>(squares.Count);
        foreach (var square in squares)
        {
            var copy = square.Clone();
            BgdaWater.Move(copy, step);
            copy.ElementIndex = _worldData.WorldElements.Count;     // always a new slot: a deleted one may still be named by others
            _worldData.WorldElements.Add(copy);
            copies.Add(copy);
        }

        _session.ElementsDirty = true;
        FinalizeEdit();
        ReloadElementNodes();
        var node = NodeOf(copies[0]);
        if (node == null) return;
        node.IsSelected = true;
        SelectedObject = null;
        SelectWater(node, copies);
    }

    /// <summary>
    /// Moves the selected water by <paramref name="move"/> (the Level view's units, to the nearest place the file can hold):
    /// one undoable edit. Returns false when that is where it already lies.
    /// </summary>
    public bool MoveSelectedWater(Vector3D move)
    {
        if (!IsEditable || _selectedWater.Count == 0) return false;
        var step = BgdaWater.Step(_selectedWater, move);
        if (step.X == 0 && step.Y == 0 && step.Z == 0) return false;
        PushUndoSnapshot();
        foreach (var square in _selectedWater) BgdaWater.Move(square, step);
        FinalizeEdit();
        return true;
    }

    private WorldElementTreeViewModel? NodeOf(WorldElement element) => WorldNode?.Children
        .OfType<WorldElementTreeViewModel>()
        .FirstOrDefault(n => ReferenceEquals(n.WorldElement, element));

    private void AddElementCopy(WorldElement src, Vector3D position)
    {
        if (_worldData == null || WorldNode == null || !IsEditable) return;

        PushUndoSnapshot();

        var clone = src.Clone();
        clone.Position = position;
        // Prefer a freed (deleted) slot: the file keeps its shape. A stock element that
        // stands for a model from another archive (flag 0x800: the burnt forest's trees)
        // has no mesh and also reads as deleted, but it is not free to take; nor is water
        // deleted since the level was opened, which others may still name (flag 0x80).
        var freeIdx = -1;
        for (var i = 0; i < _worldData.WorldElements.Count; i++)
        {
            var slot = _worldData.WorldElements[i];
            if (slot.IsDeleted && (slot.RawFlags & 0x880) == 0) { freeIdx = i; break; }
        }

        if (freeIdx >= 0)
        {
            clone.ElementIndex  = freeIdx;
            clone.OriginalIndex = freeIdx;   // owns that original slot now
            _worldData.WorldElements[freeIdx] = clone;
        }
        else
        {
            // No freed slot: append. The game draws from the .world's kd-tree, which
            // the commit rebuilds with the new element in it (BgdaWorldTree).
            clone.ElementIndex = _worldData.WorldElements.Count;
            _worldData.WorldElements.Add(clone);
        }

        _session.ElementsDirty = true;
        FinalizeEdit();             // RebuildScene + Rebuild() + renumber + title

        // Rebuild the tree nodes (now renumbered) and select the new element so
        // its gizmo appears immediately.
        ReloadElementNodes();
        var cloneNode = NodeOf(clone);
        if (cloneNode == null) return;
        cloneNode.IsSelected = true;
        // The explorer only passes that on while it shows the node (the level opened, no filter hiding it).
        // Without this the element copied stays selected, and Delete would take that one.
        SelectedObject = null;
        SelectedElement = cloneNode;
    }

    /// <summary>After elements were added, deleted or brought back: the explorer's list and the view's count follow.</summary>
    private void ReloadElementNodes()
    {
        if (WorldNode == null || _worldData == null) return;
        WorldNode.ReloadChildren();
        MainViewModel.MainWindow.SetViewportText(ContentView.Level, WorldNode.Label, LevelSummary.Count(_worldData));
    }

    /// <summary>
    /// Deletes the selected world element (or water: the square or the pool). Changes the element count, so the
    /// .world is re-serialised with a relocated element array on commit.
    /// </summary>
    public void DeleteSelectedElement()
    {
        var target = SelectedElement?.WorldElement;
        if (_worldData == null || WorldNode == null || target == null || !IsEditable) return;

        PushUndoSnapshot();

        target.IsDeleted = true;   // keep as a dead slot — no renumber/reorder
        foreach (var square in _selectedWater) square.IsDeleted = true;
        SelectedElement = null;     // detaches the gizmo via the LevelView observer

        _session.ElementsDirty = true;
        FinalizeEdit();             // RebuildScene + Rebuild() + renumber + title

        ReloadElementNodes();       // refresh the tree with renumbered labels
    }

    /// <summary>
    /// Queues all level edits (moved world elements and edited objects) into the
    /// world LMP's pending-edit layer so they are included the next time the
    /// archive is saved (File → Save GOB… / Save Archive…).
    ///
    /// Two entries are regenerated:
    ///   1. The <c>.world</c> entry — element transforms are surgically patched
    ///      in place via <see cref="WorldElementPatcher"/>; everything else in
    ///      the file stays byte-identical.
    ///   2. The <c>objects.ob</c> entry — fully re-encoded from the in-memory
    ///      object list via <see cref="ObEncoder"/>.
    ///
    /// Returns true if anything was queued.
    /// </summary>
    public bool CommitChangesToArchive()
    {
        if (WorldNode == null || !IsEditable)
            return false;   // No editable world loaded (e.g. BoS preview).

        var lmpFile = WorldNode.LmpFileProperty;
        var queued  = false;

        // ── 1. Patch element transforms back into the .world entry ────────────
        if (_worldData != null && lmpFile.Directory.TryGetValue(WorldNode.Label, out var worldEntry))
        {
            var engineVersion = MainViewModel.World?.EngineVersion
                                ?? App.Settings.Get<EngineVersion>("Core.EngineVersion");

            // Always from the archive's ORIGINAL bytes, the ones the elements were decoded
            // from: nothing appended by an earlier commit piles up, and the layout pass can
            // compare each element with where it stood.
            var originalBytes = new byte[worldEntry.Length];
            Buffer.BlockCopy(lmpFile.FileData, worldEntry.StartOffset,
                             originalBytes, 0, worldEntry.Length);

            if (_session.ElementsDirty)
            {
                // An element was added/removed: the array is rewritten (at the end of the
                // lump) with slot i holding list entry i, so renumber to match.
                for (var i = 0; i < _worldData.WorldElements.Count; i++)
                    _worldData.WorldElements[i].ElementIndex = i;
            }

            // One call writes the elements and (Dark Alliance) makes the rest of the lump
            // follow them: bounds, the collision record of each piece that has one, the
            // collision cell lists and the kd-tree the game draws from.
            var newWorldBytes = WorldElementPatcher.Commit(originalBytes,
                _worldData.WorldElements, engineVersion, _session.ElementsDirty, out _);

            // Collision changes from the collision map go in on top, so they follow pieces that moved.
            // They are kept by record and patch cell; a piece whose patch is shared gets a copy of its own.
            if (engineVersion == EngineVersion.DarkAlliance)
            {
                _session.CollisionBase = newWorldBytes;
                _session.CollisionReport = null;
                if (_session.CollisionEdits.Any)
                {
                    newWorldBytes = _session.CollisionEdits.Apply((byte[])newWorldBytes.Clone(), out var collisionReport);
                    _session.CollisionReport = collisionReport;
                }
            }

            // Changed texture pictures: the .TEX is written again whole and the level's table must
            // point into that file, so the two are queued as a pair (MainWindow.SaveGob writes both).
            if (_session.TexEdits != null && MainViewModel.World is { } openWorld)
            {
                openWorld.PendingTex = _session.TexEdits.Any
                    ? _session.TexEdits.Save(newWorldBytes, out newWorldBytes, out _)
                    : null;
            }

            lmpFile.ReplaceEntry(WorldNode.Label, newWorldBytes);
            queued = true;
        }

        // ── 2. Re-encode objects.ob from the in-memory object list ────────────
        if (lmpFile.Directory.TryGetValue("objects.ob", out var obEntry)
            && ObjectManager.Objects.Count > 0)
        {
            // Preserve the opaque flags i16 at +0x02 of the ORIGINAL entry —
            // ObDecoder skips it on read and the editor never changes it.
            var flags = BitConverter.ToInt16(lmpFile.FileData, obEntry.StartOffset + 2);

            var encoded = ObEncoder.Encode(ObjectManager.Objects, flags);
            lmpFile.ReplaceEntry("objects.ob", encoded);
            queued = true;
        }

        return queued;
    }

    // ── The collision map (CollisionWindow) ──────────────────────────────────────────────────────

    /// <summary>True for a level of Dark Alliance (the only game whose objects and texts are known).</summary>
    public bool IsDarkAlliance =>
        (MainViewModel.World?.EngineVersion ?? App.Settings.Get<EngineVersion>("Core.EngineVersion")) == EngineVersion.DarkAlliance;

    string? ICollisionLevel.LevelName => WorldNode?.Label;

    byte[]? ICollisionLevel.CollisionWorld =>
        WorldNode == null || _worldData == null || !IsDarkAlliance ? null : WorldNode.LmpFileProperty.GetEntryBytes(WorldNode.Label);

    byte[]? ICollisionLevel.CollisionBaseWorld => _session.CollisionBase;

    BgdaCollisionEdits? ICollisionLevel.CollisionEdits => IsEditable && IsDarkAlliance ? _session.CollisionEdits : null;

    BgdaCollisionEdits.Report? ICollisionLevel.CollisionReport => _session.CollisionReport;

    IReadOnlyList<ObjectData> ICollisionLevel.LevelObjects => ObjectManager.Objects;

    void ICollisionLevel.BeginCollisionEdit() => PushUndoSnapshot();

    void ICollisionLevel.EndCollisionEdit()
    {
        if (CommitChangesToArchive())
            MainViewModel.MainWindow.UpdateTitle();
    }

    void ICollisionLevel.ReplaceCollisionEdits(BgdaCollisionEdits edits)
    {
        if (!IsEditable) return;
        PushUndoSnapshot();
        _session.CollisionEdits = edits;
        if (CommitChangesToArchive())
            MainViewModel.MainWindow.UpdateTitle();
    }

    IReadOnlyCollection<string> ICollisionLevel.LevelArchives =>
        MainViewModel.World?.WorldGob?.Directory.Keys.ToList() ?? (IReadOnlyCollection<string>)Array.Empty<string>();

    void ICollisionLevel.AddObjects(IReadOnlyList<ObjectData> objects) => AddObjectsToLevel(objects);

    /// <summary>The version of Dark Alliance the level is for.</summary>
    public BgdaVersion GameVersion => MainViewModel?.World?.GameVersion ?? BgdaVersion.Eu;

    /// <summary>The level's text as it is now, with GTEXT behind it, or null when it can't be read.</summary>
    public LevelText? ReadLevelText()
    {
        if (WorldNode == null || !IsDarkAlliance) return null;
        try
        {
            return LevelText.Read(WorldNode.LmpFileProperty, MainViewModel.GameTextOfFile());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>The names in an archive of the game's data folder, or null when it isn't there or can't be read.</summary>
    private static IReadOnlyCollection<string>? DiscArchiveEntries(string? folder, string archive)
    {
        try
        {
            if (folder == null || !Directory.Exists(folder)) return null;
            var path = Directory.GetFiles(folder, archive, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).FirstOrDefault();
            if (path == null) return null;
            var bytes = File.ReadAllBytes(path);
            var lmp = new LmpFile(EngineVersion.DarkAlliance, Path.GetFileName(path), bytes, 0, bytes.Length);
            lmp.EnsureDirectory();
            return lmp.EffectiveEntryNames().ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException)
        {
            return null; // then it isn't compared
        }
    }

    BgdaLevelCheckInput? ICollisionLevel.MakeCheckInput(BgdaCollisionReach? reach)
    {
        if (WorldNode == null || !IsDarkAlliance) return null;
        var lmp = WorldNode.LmpFileProperty;
        var world = MainViewModel.World;
        var gob = world?.WorldGob;

        var text = ReadLevelText(); // without it, keys aren't checked and prompts aren't measured

        // The levels there are: the GOBs in the game's data folder.
        List<string>? levels = null;
        try
        {
            if (world != null && Directory.Exists(world.DataPath))
                levels = Directory.GetFiles(world.DataPath, "*.gob", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
                    .Select(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant()).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Then levels aren't checked.
        }

        var gobEntries = new List<string>();
        IEnumerable<LmpFile> archives = gob != null ? gob.Directory.Values : new[] { lmp };
        foreach (var archive in archives)
        {
            archive.EnsureDirectory();
            gobEntries.AddRange(archive.EffectiveEntryNames());
        }

        return new BgdaLevelCheckInput
        {
            LevelName = Path.GetFileNameWithoutExtension(lmp.Name),
            Version = GameVersion,
            Objects = ObjectManager.Objects.ToList(),
            EntryNames = lmp.EffectiveEntryNames(),
            Entry = lmp.GetEntryBytes,
            TextExists = text == null ? null : key => text.Get(key, 0) != null,
            Text = text == null ? null : text.Get,
            GobArchives = gob?.Directory.Keys.ToList() ?? new List<string> { lmp.Name },
            GobEntryNames = gobEntries,
            GobArchiveEntries = name => gob?.Directory.FirstOrDefault(a => a.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value?.EffectiveEntryNames().ToList(),
            DiscArchiveEntries = name => DiscArchiveEntries(world?.DataPath, name),
            Levels = levels,
            Reach = reach,
            // the story flags the executable adds (More story flags), read from the one the level view checks objects against
            AddedFlags = LevelStoryFlags.Added(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""),
                new[] { world?.DataPath, App.Settings.Get("Files.DataPath", "") }),
        };
    }

    /// <summary>Adds several objects as one undo step (the collision map's Add monsters).</summary>
    public void AddObjectsToLevel(IReadOnlyList<ObjectData> objects)
    {
        if (!IsEditable || objects.Count == 0) return;
        PushUndoSnapshot();
        foreach (var o in objects) ObjectManager.AddObject(o);
        RebuildScene();
        if (CommitChangesToArchive())
            MainViewModel.MainWindow.UpdateTitle();
    }

    /// <summary>
    /// The elements whose texture <paramref name="element"/> could show instead of its
    /// own: other copies of the same piece whose texture is in the same texture cell
    /// (<see cref="BgdaWorldTextures"/>), nearest first. Empty for the other games.
    /// </summary>
    public IReadOnlyList<WorldElement> TextureDonors(WorldElement element)
    {
        var engineVersion = MainViewModel.World?.EngineVersion
                            ?? App.Settings.Get<EngineVersion>("Core.EngineVersion");
        if (_worldData == null || engineVersion != EngineVersion.DarkAlliance)
            return Array.Empty<WorldElement>();
        return BgdaWorldTextures.Donors(_worldData.WorldElements, element);
    }

    /// <summary>
    /// Makes <paramref name="element"/> show <paramref name="donor"/>'s texture, or its
    /// own again when <paramref name="donor"/> is null: one undoable edit, drawn and
    /// queued for saving straight away. A way to get rid of a shadow painted into a
    /// floor or wall where something used to stand.
    /// </summary>
    public void BorrowElementTexture(WorldElement element, WorldElement? donor)
    {
        if (!IsEditable) return;
        if (donor == null ? !BgdaWorldTextures.HasBorrowed(element)
                          : !BgdaWorldTextures.CanBorrow(element, donor))
            return;

        PushUndoSnapshot();
        if (donor == null) BgdaWorldTextures.GiveBack(element);
        else BgdaWorldTextures.Borrow(element, donor);
        FinalizeEdit();
    }

    /// <summary>
    /// This level's texture changes, started the first time they are needed; null where a
    /// texture's picture can't be changed (the other games, a preview, no .TEX beside the GOB).
    /// </summary>
    private BgdaWorldTexEdits? TextureEdits()
    {
        if (_session.TexEdits != null) return _session.TexEdits;

        var world = MainViewModel.World;
        if (!IsEditable || WorldNode == null || world?.WorldTex == null ||
            world.EngineVersion != EngineVersion.DarkAlliance)
            return null;

        var lmpFile = WorldNode.LmpFileProperty;
        if (!lmpFile.Directory.TryGetValue(WorldNode.Label, out var entry)) return null;

        // The archive's ORIGINAL bytes: their texture table is the one that goes with the .TEX
        // as it was opened, whatever has been queued or saved since.
        var original = new byte[entry.Length];
        Buffer.BlockCopy(lmpFile.FileData, entry.StartOffset, original, 0, entry.Length);
        return _session.TexEdits = new BgdaWorldTexEdits(world.WorldTex.FileData, original);
    }

    /// <summary>True where an element's texture can be exported and given a new picture.</summary>
    public bool CanEditTextures => TextureEdits() != null;

    /// <summary>The picture of the texture <paramref name="element"/> shows, as it now stands; null when there is none.</summary>
    public BgdaWorldTexEdits.TexturePicture? ElementTexturePicture(WorldElement element)
        => element.DataInfo == null ? null : TextureEdits()?.Picture(element.DataInfo);

    /// <summary>
    /// Gives the texture <paramref name="element"/> shows a new picture (R, G, B, A over the
    /// texture's picture, alpha 0..0x80): one undoable edit, drawn on every element that uses
    /// the texture and queued for saving with the level. Returns null where textures can't be
    /// changed; throws <see cref="InvalidDataException"/> or <see cref="ArgumentException"/>
    /// when this texture or this picture can't be used.
    /// </summary>
    public BgdaWorldTexEdits.ImportResult? ImportElementTexture(WorldElement element, byte[] rgba)
    {
        var edits = TextureEdits();
        var info = element.DataInfo;
        if (edits == null || info == null || _worldData == null) return null;

        var before = edits.Chunks;
        var result = edits.Import(info, rgba);
        if (result.Unchanged) return result;

        // The undo snapshot must hold the textures as they were: take it with the old set in place.
        var after = edits.Chunks;
        edits.Chunks = before;
        PushUndoSnapshot();
        edits.Chunks = after;

        // Draw it: the changed chunk reads as a small .TEX of its own (a texture's pointers are
        // all relative to its descriptor), and each element gets the look its flags call for.
        var chunk = edits.Chunk(info);
        if (chunk != null)
        {
            var file = new WorldTexFile(EngineVersion.DarkAlliance, chunk, "changed chunk");
            foreach (var other in _worldData.WorldElements)
            {
                var shows = SameTexture(other.DataInfo, info);
                var owns = SameTexture(other.OwnDataInfo, info);
                if (!shows && !owns) continue;

                var bitmap = file.GetBitmap(0, info.TextureNumber,
                    BgdaWorldLight.LookFor(EngineVersion.DarkAlliance, other.RawFlags));
                if (bitmap == null) continue;
                if (bitmap is { IsFrozen: false, CanFreeze: true }) bitmap.Freeze();
                if (shows) other.Texture = bitmap;
                if (owns) other.OwnTexture = bitmap;
            }
        }

        FinalizeEdit();
        return result;
    }

    private static bool SameTexture(WorldElementDataInfo? a, WorldElementDataInfo b)
        => a != null && a.TextureNumber == b.TextureNumber && a.TextureMod == b.TextureMod &&
           a.TextureDiv == b.TextureDiv;

    /// <summary>
    /// Rebuilds the scene and commits pending edits to the archive, refreshing the
    /// title.  Called after a viewport drag completes.
    /// </summary>
    public void FinalizeEdit()
    {
        RebuildScene();
        if (CommitChangesToArchive())
            MainViewModel.MainWindow.UpdateTitle();
    }

    /// <summary>
    /// Returns the <see cref="ModelVisual3D"/> built for <paramref name="element"/>
    /// in the most recent RebuildScene, or null if the element has no visual
    /// (e.g. no model). The map is rebuilt every RebuildScene, so this always
    /// reflects the current scene.
    /// </summary>
    public ModelVisual3D? GetElementVisual(WorldElement element)
        => _elementVisuals.TryGetValue(element, out var v) ? v : null;

    /// <summary>
    /// Reverse of <see cref="GetElementVisual"/>: returns the element whose scene
    /// visual is <paramref name="visual"/>, or null. Lets the viewport hit-test
    /// resolve a clicked model to its element without assuming the scene and tree
    /// are index-aligned (they diverge whenever an element is hidden, e.g. deleted).
    /// </summary>
    public WorldElement? GetElementForVisual(ModelVisual3D visual)
        => _visualElements.TryGetValue(visual, out var element) ? element : null;
}
