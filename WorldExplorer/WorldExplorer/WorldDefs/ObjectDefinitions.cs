using HelixToolkit.Wpf;
using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using WorldExplorer.Logging;
using WorldExplorer.TreeView;
using WorldExplorer.Win3D;

namespace WorldExplorer.WorldDefs;

public class ObjectDefinitions
{
    private readonly ObjectManager _manager;
    private readonly Dictionary<string, ParseObjectDelegate> _objectDefinitions = new();

    /// <summary>The lights and triggers: their own shapes in every render mode.</summary>
    private readonly HashSet<string> _helperDefinitions = new(StringComparer.Ordinal);

    /// <summary>
    /// The definitions Dark Alliance keeps in Rendered mode: UserParamProp's model comes from its own properties, and the
    /// Beholder is sized by scale=. Every other Dark Alliance object is drawn from BgdaObjectModels (the definitions
    /// below that load fixed archives, such as Player1's SELECT.LMP, are for Return to Arms).
    /// </summary>
    private static readonly HashSet<string> DarkAllianceDefinitions = new(StringComparer.Ordinal)
    {
        LevelObjects.ModelPropClass, LevelObjects.BeholderClass
    };

    // Decoded object models, shared (frozen) between every object that uses
    // them. Previously each barrel / NPC re-read its LMP from disk and
    // re-decoded it — again on every undo, redo and paste. A null value
    // records a model that couldn't be found. Cleared when a new file opens.
    private readonly Dictionary<string, Model3D?> _externalModelCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(LmpFile Lmp, string File, string Texture, uint? AnimMask), Model3D?> _archiveModelCache = new();
    private World? _cacheWorld;

    public ObjectDefinitions(ObjectManager manager)
    {
        _manager = manager;

        SetupDefinitions();
    }

    private void SetupDefinitions()
    {
        // Lights and triggers: their own shapes in every render mode
        AddHelperDef("Ambient_Light", ParseLightObject);
        AddHelperDef("Ambient_Light2", ParseLightObject);
        AddHelperDef("charAmbient_Light", ParseLightObject);
        AddHelperDef("charAmbient_Light2", ParseLightObject);
        AddHelperDef("Directional_Light", ParseDirectionalObject);
        AddHelperDef("Directional_Light2", ParseDirectionalObject);
        AddHelperDef("Directional_LightD", ParseDirectionalObject);
        AddHelperDef("Directional_LightD2", ParseDirectionalObject);
        AddHelperDef("charDirectional_Light", ParseDirectionalObject);
        AddHelperDef("charDirectional_Light2", ParseDirectionalObject);
        AddHelperDef("charDirectional_LightD", ParseDirectionalObject);
        AddHelperDef("charDirectional_LightD2", ParseDirectionalObject);
        AddHelperDef("clearColor", ParseLightObject);

        AddHelperDef("Trigger", ParseTriggerObject);
        AddHelperDef("PushTrigger", ParsePushTriggerObject);

        AddDef("SaveCrystal", ParseSaveCrystalObject);

        // Characters
        AddDef("Bartender", ParseBartenderObject);
        AddDef("Garik", ParseGarikObject);
        AddDef("Drunk", ParseDrunkObject);
        AddDef("Hoochie", ParseHoochieObject);
        AddDef("CaravanGuard", ParseCaravanGuardObject);
        AddDef("Ethon", ParseEthonObject);
        AddDef("ShopKeep", ParseShopKeepObject);
        AddDef("Lecher", ParseLecherObject);

        // A model from any archive (Dark Alliance: lump=, model=, texture=)
        AddDef(LevelObjects.ModelPropClass, ParseUserParamPropObject);

        // Xantam, or with scale= a mini beholder (Dark Alliance)
        AddDef(LevelObjects.BeholderClass, ParseBeholderObject);

        // == RTA Objects
        // Characters
        AddDef("NPC", ParseObjectWithLumpProp("name"));
        AddDef("bflya", ParseToMappedLmp("BFLYA.LMP", "BFLYA.vif", "BFLYA.tex"));
        AddDef("bflyb", ParseToMappedLmp("BFLYB.LMP", "BFLYB.vif", "BFLYB.tex"));
        AddDef("Kobold", ParseToMappedLmp("KOBOLD.LMP", "kobold.vif", "kobold.tex"));
        AddDef("Bullfrog", ParseToMappedLmp("BULLFROG.LMP", "bullfrog.vif", "bullfrog.tex"));
        AddDef("Rat", ParseToMappedLmp("RAT.LMP", "rat.vif", "rat.tex"));
        AddDef("Seagull", ParseToMappedLmp("SEAGULL.LMP", "seagull.vif", "seagull.tex"));
        AddDef("fgoblin", ParseToMappedLmp("FGOBLIN.LMP", "firegoblin.vif", "firegoblin.tex"));
        AddDef("Samurai", ParseToMappedLmp("SAMURAI.LMP", "Samurai.vif", "Samurai.tex"));
        AddDef("Player1", ParseToMappedLmp("SELECT.LMP", "im_bodyv1.vif", "im_bodyv1.tex"));

        // Objects
        AddDef("Savepoint", ParseToMappedLmp("SAVEPNT.LMP", "savepoint.vif", "savepoint.tex"));
        AddDef("Portal", ParseObjectWithLumpProp("lump"));
        AddDef("orkbox", ParseObjectWithLumpProp("lumpname"));
        AddDef("lavakeg", ParseObjectWithLumpProp("lumpname"));
        AddDef("gearbox", ParseObjectWithLumpProp("lumpname"));
        AddDef("PowderKeg", ParseToMappedLmp("POWDERK.LMP", "powderkeg.vif", "powderkeg.tex"));
        AddDef("Barrel", ParseToMappedLmp("BARREL.LMP", "barrel.vif", "barrel.tex"));
        AddDef("Wingedv", ParseToMappedLmp("BARREL.LMP", "barrel.vif", "barrel.tex"));
    }

    /// <summary>
    /// The visual for an object, by the render mode chosen in Settings (<see cref="ObjectMarkers.RenderMode"/>). Lights and
    /// triggers keep their own shapes in every mode. Rendered (the default): a Dark Alliance object is drawn with the model
    /// the game uses (<see cref="BgdaObjectModels"/>: from the level's GOB, else the game's data folder), or its
    /// colour-coded marker when its class has no model; UserParamProp and Beholder keep their own definitions; other games
    /// use the definitions below. Colour-coded markers: every object as its marker. Yellow cubes: every object as a yellow
    /// cube. A model that can't be loaded is a red cube, and a class the game doesn't create a yellow cube.
    /// </summary>
    public VisualObjectData? Parse(VisualObjectData obj)
    {
        var name = obj.ObjectData?.Name ?? "";
        if (_helperDefinitions.Contains(name)) return Invoke(_objectDefinitions[name], obj);

        var darkAlliance = _manager.LevelViewModel.MainViewModel.EngineVersion == EngineVersion.DarkAlliance;
        switch (ObjectMarkers.RenderMode)
        {
            case ObjectRenderMode.YellowCubes:
                return ParseBaseObject(obj);
            case ObjectRenderMode.Markers:
                // the markers know Dark Alliance's classes; other games' objects stay yellow cubes
                return darkAlliance ? ParseMarker(obj) : ParseBaseObject(obj);
        }

        if (darkAlliance && !DarkAllianceDefinitions.Contains(name)) return Invoke(ParseDarkAllianceObject, obj);
        return _objectDefinitions.TryGetValue(name, out var del) ? Invoke(del, obj) : ParseBaseObject(obj);
    }

    /// <summary>Runs a definition; one that throws (a model that can't be decoded) gives a red cube.</summary>
    private static VisualObjectData? Invoke(ParseObjectDelegate del, VisualObjectData obj)
    {
        try
        {
            return del.Invoke(obj);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Error parsing object definition\r\n" + ex);
            obj.Model = new ModelVisual3D();
            obj.Model.Children.Add(CreateBox(5, ObjectMarkers.MissingModel));
            return obj;
        }
    }

    private VisualObjectData ParseBaseObject(VisualObjectData obj)
    {
        obj.Model = ObjectMarkers.CreateCube(5, ObjectMarkers.YellowCube);

        return obj;
    }

    /// <summary>The object's colour-coded marker: what it is (BgdaObjectMarkers), or a yellow cube for a class the game doesn't create.</summary>
    private static VisualObjectData ParseMarker(VisualObjectData obj)
    {
        obj.Model = ObjectMarkers.Create(BgdaObjectMarkers.KindOf(obj.ObjectData?.Name ?? ""));
        return obj;
    }

    /// <summary>
    /// A Dark Alliance object drawn as the game draws it: its class's model and texture (BgdaObjectModels) from the level's
    /// GOB, or from the game's data folder when the GOB doesn't hold the archive (the game loads it from the disc then).
    /// A class with no model of its own (a player start, a flame, a door, game logic) is drawn as its marker.
    /// </summary>
    private VisualObjectData? ParseDarkAllianceObject(VisualObjectData obj)
    {
        if (obj.ObjectData == null) return ParseBaseObject(obj);
        var model = BgdaObjectModels.Find(obj.ObjectData.Name);
        if (model == null) return ParseMarker(obj);

        obj.IsGameModel = true;
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(FindLevelArchive(model.Archive) != null
            ? LoadModelFromOtherLmp(model.Archive, model.Model, model.Texture)
            : LoadModelFromExternalLmp(model.Archive, model.Model, model.Texture));
        return obj;
    }

    // Utility Methods
    private void AddDef(string name, ParseObjectDelegate del)
    {
        _objectDefinitions.Add(name, del);
    }

    /// <summary>A light or trigger: drawn with its own shape whatever the render mode.</summary>
    private void AddHelperDef(string name, ParseObjectDelegate del)
    {
        _objectDefinitions.Add(name, del);
        _helperDefinitions.Add(name);
    }

    private Color ColorFromArray(float[] floats)
    {
        return Color.FromRgb((byte)floats[0], (byte)floats[1], (byte)floats[2]);
    }

    /// <summary>Drops cached models when a different file has been opened.</summary>
    private void EnsureCacheMatchesWorld(World world)
    {
        if (ReferenceEquals(world, _cacheWorld)) return;
        _externalModelCache.Clear();
        _archiveModelCache.Clear();
        _cacheWorld = world;
    }

    private static Visual3D InstantiateObjectModel(Model3D? model)
    {
        if (model == null) return CreateBox(5, ObjectMarkers.MissingModel);
        return new ModelVisual3D
        {
            Content = model,
            Transform = new ScaleTransform3D(1.0 / 4, 1.0 / 4, 1.0 / 4)
        };
    }

    /// <param name="animMask">A model prop's animMask (only the meshes the game draws with it), or null for every mesh.</param>
    private Visual3D LoadModelFromExternalLmp(string lmpName, string file, string textureFile, uint? animMask = null)
    {
        var world = _manager.LevelViewModel.MainViewModel.World;
        if (world == null)
            throw new InvalidOperationException("Missing world instance");
        EnsureCacheMatchesWorld(world);

        var lmpPath = FindDataFile(world, lmpName);
        var cacheKey = lmpPath + "|" + file + "|" + textureFile + "|" + animMask;

        if (!_externalModelCache.TryGetValue(cacheKey, out var model))
        {
            model = DecodeExternalModel(world, lmpPath, lmpName, file, textureFile, animMask);
            _externalModelCache[cacheKey] = model;
        }

        return InstantiateObjectModel(model);
    }

    /// <summary>
    /// An archive the GOB doesn't hold, as the game finds it on the disc: in the opened file's folder, else in the game's
    /// data folder (Settings: Files). When it is in neither, the path in the opened file's folder (the model is missing).
    /// </summary>
    private static string FindDataFile(World world, string fileName)
    {
        var name = fileName.ToUpperInvariant();
        var inFileFolder = Path.Combine(world.DataPath, name);
        if (File.Exists(inFileFolder)) return inFileFolder;

        var dataFolder = App.Settings.Get("Files.DataPath", "");
        if (!string.IsNullOrWhiteSpace(dataFolder))
        {
            var inDataFolder = Path.Combine(dataFolder, name);
            if (File.Exists(inDataFolder)) return inDataFolder;
        }

        return inFileFolder;
    }

    private static Model3D? DecodeExternalModel(World world, string lmpPath, string lmpName, string file,
        string textureFile, uint? animMask)
    {
        if (File.Exists(lmpPath))
        {
            var data = File.ReadAllBytes(lmpPath);
            LmpFile externalLmp = new(world.EngineVersion, lmpName,
                data,
                0, data.Length);
            externalLmp.ReadDirectory();

            var entry = externalLmp.FindFile(file);
            var texEntry = externalLmp.FindFile(textureFile);

            if (entry == null || texEntry == null)
            {
                return null;
            }

            var tex =
                TexDecoder.Decode(externalLmp.FileData.AsSpan().Slice(texEntry.StartOffset, texEntry.Length));
            tex?.Freeze();

            StringLogger logger = new();
            var vif = externalLmp.FileData.AsSpan().Slice(entry.StartOffset, entry.Length);
            var vifModel = GameMeshes(vif, file, VifDecoder.Decode(logger, vif, tex?.PixelWidth ?? 0, tex?.PixelHeight ?? 0),
                animMask);
            if (vifModel == null) return null;

            var model = Conversions.CreateModel3D(vifModel, tex);
            if (model.CanFreeze) model.Freeze();
            return model;
        }

        return null;
    }

    /// <param name="animMask">A model prop's animMask (only the meshes the game draws with it), or null for every mesh.</param>
    private Visual3D LoadModelFromOtherLmp(string lmpName, string file, string textureFile, uint? animMask = null)
    {
        var archive = FindLevelArchive(lmpName);
        if (archive == null)
        {
            return CreateBox(5, ObjectMarkers.MissingModel);
        }

        var world = _manager.LevelViewModel.MainViewModel.World;
        if (world != null) EnsureCacheMatchesWorld(world);
        var key = (archive, file, textureFile, animMask);
        if (!_archiveModelCache.TryGetValue(key, out var model))
        {
            model = DecodeModelFromArchive(archive, file, textureFile, animMask);
            _archiveModelCache[key] = model;
        }

        return InstantiateObjectModel(model);
    }

    /// <summary>The GOB's archive called <paramref name="name"/> (added ones too), or null.</summary>
    private LmpFile? FindLevelArchive(string name)
    {
        var gob = _manager.LevelViewModel.MainViewModel.World?.WorldGob;
        if (gob == null) return null;
        foreach (var (key, lmp) in gob.Directory)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return lmp;
        }

        return null;
    }

    /// <summary>The entry's bytes as they would be saved, its name matched without regard to case.</summary>
    private static byte[]? FindEntryBytes(LmpFile archive, string name)
    {
        var actual = archive.EffectiveEntryNames()
            .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        return actual == null ? null : archive.GetEntryBytes(actual);
    }

    private static Model3D? DecodeModelFromArchive(LmpFile archive, string file, string textureFile, uint? animMask)
    {
        var vif = FindEntryBytes(archive, file);
        var texBytes = FindEntryBytes(archive, textureFile);
        if (vif == null || texBytes == null)
        {
            return null;
        }

        var tex = TexDecoder.Decode(texBytes);
        tex?.Freeze();

        StringLogger logger = new();
        var vifModel = GameMeshes(vif, file, VifDecoder.Decode(logger, vif, tex?.PixelWidth ?? 0, tex?.PixelHeight ?? 0),
            animMask);
        if (vifModel == null) return null;
        var model = Conversions.CreateModel3D(vifModel, tex);
        if (model.CanFreeze) model.Freeze();
        return model;
    }

    /// <summary>
    /// The meshes of a model prop the game draws with <paramref name="animMask"/> (VifMeshOptions: the model's default meshes and
    /// the options its bits pick), or every mesh when <paramref name="animMask"/> is null (a class picks its own) or the model
    /// isn't one whose meshes can be told apart. Null when the game would draw none of it (shown as a missing model).
    /// </summary>
    private static List<JetBlackEngineLib.Data.Models.Mesh>? GameMeshes(ReadOnlySpan<byte> vif, string file,
        List<JetBlackEngineLib.Data.Models.Mesh> meshes, uint? animMask)
    {
        if (animMask is not { } mask || XboxMeshDecoder.LooksLikeXboxMesh(vif)) return meshes;
        var options = VifMeshOptions.Read(vif, file);
        if (options == null || options.MeshCount != meshes.Count) return meshes;
        var drawn = options.MeshesFor(mask);
        var kept = meshes.Where((_, i) => (drawn >> i & 1) != 0).ToList();
        return kept.Count > 0 ? kept : null;
    }

    /// <summary>The beholder's archive and his fighting model (beholder.lmp also holds xantamtalk, his talking face).</summary>
    private const string BeholderArchive = "beholder.lmp", BeholderModel = "bh2.vif", BeholderTexture = "bh2.tex";

    /// <summary>Xantam's draw scale (his constructor sets +0x168 to 1.5; most creatures draw at 1).</summary>
    private const double XantamDrawScale = 1.5;

    /// <summary>
    /// A Dark Alliance Beholder: Xantam's fighting model from beholder.lmp (the GOB's, else the disc's), at his draw scale,
    /// or with scale= a mini beholder at that percentage of it (as the Mini Beholders patch makes one).
    /// </summary>
    private VisualObjectData? ParseBeholderObject(VisualObjectData obj)
    {
        if (obj.ObjectData == null || _manager.LevelViewModel.MainViewModel.EngineVersion != EngineVersion.DarkAlliance)
        {
            return ParseBaseObject(obj);
        }

        var model = FindLevelArchive(BeholderArchive) != null
            ? LoadModelFromOtherLmp(BeholderArchive, BeholderModel, BeholderTexture)
            : LoadModelFromExternalLmp(BeholderArchive.ToUpperInvariant(), BeholderModel, BeholderTexture);
        var size = XantamDrawScale *
                   (LevelObjects.MiniBeholderScale(LevelObjects.BeholderScaleValue(obj.ObjectData.Properties)) ?? LevelObjects.XantamScale) /
                   LevelObjects.XantamScale;
        obj.IsGameModel = true;
        var sized = new ModelVisual3D { Transform = new ScaleTransform3D(size, size, size) };
        sized.Children.Add(model);
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(sized);
        return obj;
    }

    // Static Utility Methods
    private static BoxVisual3D CreateBox(double all, Color color)
    {
        return CreateBox(all, all, all, color);
    }

    private static BoxVisual3D CreateBox(double width, double height, double length, Color color)
    {
        BoxVisual3D box = new()
        {
            Width = width,
            Height = height,
            Length = length,
            Material = new DiffuseMaterial(new SolidColorBrush(color))
        };

        return box;
    }

    private delegate VisualObjectData? ParseObjectDelegate(VisualObjectData obj);

    #region Object Definitions

    // Ambient_Light
    private VisualObjectData? ParseLightObject(VisualObjectData obj)
    {
        if (obj.ObjectData == null)
        {
            return null;
        }
            
        obj.Offset = new Vector3D(0, 0, 0);
        SphereVisual3D sphere = new() {Radius = 2.5};
            
        var color = ColorFromArray(obj.ObjectData.Floats);

        // Black light, don't show so that we can see actual colors
        if (color.R == 0 && color.G == 0 && color.B == 0)
        {
            return null;
        }

        sphere.Material = new DiffuseMaterial(new SolidColorBrush(color));

        obj.Model = sphere;
        return obj;
    }

    private VisualObjectData? ParseDirectionalObject(VisualObjectData obj)
    {
        if (obj.ObjectData == null)
        {
            return null;
        }
            
        obj.Offset = new Vector3D(0, 0, 0);

        if (obj.ObjectData.Name.EndsWith("D") || obj.ObjectData.Name.EndsWith("D2"))
        {
            return null;
        }

        var dName = obj.ObjectData.Name;

        dName = dName.EndsWith("2") ? dName[..^1] + "D2" : dName + "D";

        var directionObj = _manager.GetObjectByName(dName);

        if (directionObj == null)
        {
            Debug.Fail("Cannot find direction object");
            return null;
        }

        var color = ColorFromArray(obj.ObjectData.Floats);

        // Black light, don't show so that we can see actual colors
        if (color.R == 0 && color.G == 0 && color.B == 0)
        {
            return null;
        }

        Point3D point1 = new(0, 0, 0);
        Point3D point2 = new(directionObj.Floats[0] * 10, directionObj.Floats[1] * 10,
            directionObj.Floats[2] * 10);

        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(
            new SphereVisual3D {Center = point2, Radius = 1.0, Fill = new SolidColorBrush(color)});
        obj.Model.Children.Add(new ArrowVisual3D
        {
            Point1 = point2, Point2 = point1, Diameter = 0.5, Fill = new SolidColorBrush(color)
        });

        //obj.Model = sphere;
        return obj;
    }

    private VisualObjectData ParseTriggerObject(VisualObjectData obj)
    {
        BoxVisual3D box = new();


        if (obj.ObjectData == null || !double.TryParse(obj.ObjectData.GetProperty("w"), out var tempValue) || !double.IsFinite(tempValue))
        {
            tempValue = 2.5 * 4;
        }

        box.Width = tempValue / 4;
        box.Length = tempValue / 4;
        if (obj.ObjectData == null || !double.TryParse(obj.ObjectData.GetProperty("h"), out tempValue) || !double.IsFinite(tempValue))
        {
            tempValue = 2.5 * 4;
        }

        box.Height = tempValue / 4;

        box.BackMaterial =
            box.Material = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(128, 255, 171, 0)));


        obj.Model = box;
        obj.SeeThrough = true;
        return obj;
    }

    private VisualObjectData ParsePushTriggerObject(VisualObjectData obj)
    {
        SphereVisual3D sphere = new();


        if (obj.ObjectData == null || !double.TryParse(obj.ObjectData.GetProperty("radius"), out var tempRadius) || !double.IsFinite(tempRadius))
        {
            tempRadius = 2.5 * 4;
        }

        tempRadius = tempRadius / 4;
        sphere.Radius = tempRadius;
        obj.Offset.Z += tempRadius / 2;

        sphere.BackMaterial = sphere.Material =
            new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(128, 255, 171, 0)));

        obj.Model = sphere;
        obj.SeeThrough = true;
        return obj;
    }

    private VisualObjectData ParseSaveCrystalObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("crystal.lmp", "book.vif", "book.tex"));

        return obj;
    }

    private VisualObjectData ParseBartenderObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("bartend.lmp", "bartender.vif", "bartender.tex"));
        return obj;
    }

    private VisualObjectData ParseGarikObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("garik.lmp", "garik.vif", "garik.tex"));
        return obj;
    }

    private VisualObjectData ParseDrunkObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("drunk.lmp", "drunk.vif", "drunk.tex"));
        return obj;
    }

    private VisualObjectData ParseHoochieObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("hoochie.lmp", "hoochie.vif", "hoochie.tex"));
        return obj;
    }

    private VisualObjectData ParseCaravanGuardObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("cguard.lmp", "caravang.vif", "caravang.tex"));
        return obj;
    }

    private VisualObjectData ParseEthonObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("ethon.lmp", "ethon.vif", "ethon.tex"));
        return obj;
    }

    private VisualObjectData ParseShopKeepObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("bartley.lmp", "shopkeep1.vif", "shopkeep1.tex"));
        return obj;
    }

    private VisualObjectData ParseLecherObject(VisualObjectData obj)
    {
        obj.Model = new ModelVisual3D();
        obj.Model.Children.Add(LoadModelFromOtherLmp("nebbish.lmp", "nebbish.vif", "nebbish.tex"));
        return obj;
    }

    /// <summary>
    /// Dark Alliance's UserParamProp: the model and texture its lump= archive holds, with the meshes the game draws for its
    /// animMask= (VifMeshOptions: without one, only the model's default meshes, so a bar patron has no hat or tankard).
    /// </summary>
    private VisualObjectData ParseUserParamPropObject(VisualObjectData obj)
    {
        var data = obj.ObjectData;
        var lump = data?.GetProperty("lump")?.Trim();
        var model = data?.GetProperty("model")?.Trim();
        var texture = data?.GetProperty("texture")?.Trim();
        var animMask = LevelObjects.AnimMaskValue(data?.Properties ?? new List<string>()) ?? 0;

        obj.IsGameModel = _manager.LevelViewModel.MainViewModel.EngineVersion == EngineVersion.DarkAlliance;
        obj.Model = new ModelVisual3D();
        if (string.IsNullOrEmpty(lump) || string.IsNullOrEmpty(model) || string.IsNullOrEmpty(texture))
        {
            obj.Model.Children.Add(CreateBox(5, ObjectMarkers.MissingModel));
        }
        else if (FindLevelArchive(lump) != null)
        {
            obj.Model.Children.Add(LoadModelFromOtherLmp(lump, model, texture, animMask));
        }
        else
        {
            // Not in the GOB: the game loads it from the disc, as this looks for it in the data folder.
            obj.Model.Children.Add(LoadModelFromExternalLmp(lump, model, texture, animMask));
        }

        return obj;
    }

    private ParseObjectDelegate ParseObjectWithLumpProp(string propName)
    {
        return obj =>
        {
            if (obj.ObjectData != null)
            {
                var props = obj.ObjectData.Properties.Select(e => e.Split('='))
                    .ToDictionary(e => e[0], e => e.Length > 1 ? e[1] : e[0]);
                if (props.TryGetValue(propName, out var lump) && !string.IsNullOrEmpty(lump))
                {
                    lump = lump.Trim().TrimQuotes();
                    obj.Model = new ModelVisual3D();
                    obj.Model.Children.Add(LoadModelFromExternalLmp(lump + ".lmp", lump + ".vif", lump + ".tex"));
                }
                else
                {
                    obj.Model ??= new ModelVisual3D();
                    obj.Model.Children.Add(CreateBox(5, ObjectMarkers.MissingModel));
                }
            }

            return obj;
        };
    }

    private ParseObjectDelegate ParseToMappedLmp(string lmpFile, string vifFile, string texFile)
    {
        return obj =>
        {
            obj.Model = new ModelVisual3D();
            obj.Model.Children.Add(LoadModelFromExternalLmp(lmpFile, vifFile, texFile));
            return obj;
        };
    }

    #endregion
}