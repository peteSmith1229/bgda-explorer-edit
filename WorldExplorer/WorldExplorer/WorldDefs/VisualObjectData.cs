using JetBlackEngineLib.Data.World;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using WorldExplorer.Win3D;

namespace WorldExplorer.WorldDefs;

public class VisualObjectData
{
    public ModelVisual3D? Model;
    public ObjectData? ObjectData;
    public Vector3D Offset = new(0, 0, 0);

    /// <summary>The way the object faces, in degrees: what its I6 holds. How far round its model is drawn for that is another matter (<see cref="IsGameModel"/>).</summary>
    public double ZRotation;

    /// <summary>
    /// True for the model Dark Alliance draws the object with: it is shown as far round as the game draws it, which for most is a quarter turn more than
    /// the object faces (<see cref="BgdaObjectTurns"/>). Only the picture turns: the facing, and so what is saved, stays what it is.
    /// </summary>
    public bool IsGameModel;

    /// <summary>A trigger's box or ball: what stands in it is seen, and picked, through it.</summary>
    public bool SeeThrough;

    /// <summary>
    /// True when the object can't be drawn, as its position or size is far beyond any level
    /// (<see cref="LevelObjects.IsPlace"/>). It is still one of the level's objects and saved as it is.
    /// </summary>
    public bool OutOfView => !SceneTransforms.IsInReach(Offset, Model);

    public void AddToScene(List<ModelVisual3D> scene)
    {
        if (Model == null || OutOfView)
        {
            return;
        }
 
        Model.Transform = BuildTransform();
        scene.Add(Model);
    }
 
    /// <summary>
    /// Rebuilds <see cref="Model"/>'s transform from the current <see cref="Offset"/>
    /// and <see cref="ZRotation"/>.  Used for live drag feedback so a single object
    /// can be repositioned without rebuilding the whole scene.
    /// </summary>
    public void UpdateTransform()
    {
        if (Model != null)
            Model.Transform = BuildTransform();
    }
 
    private Transform3D BuildTransform()
    {
        Transform3DGroup transform3DGroup = new();
 
        var turn = IsGameModel && ObjectData != null ? BgdaObjectTurns.Drawn(ObjectData.Name, ZRotation) : ZRotation;
        if (turn != 0.0)
        {
            transform3DGroup.Children.Add(
                new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), turn)));
        }
 
        transform3DGroup.Children.Add(new TranslateTransform3D(Offset));
        return transform3DGroup;
    }
}