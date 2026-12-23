using JetBlackEngineLib.Data.Animation;
using System.Windows.Media.Media3D;
using System.Windows;

namespace JetBlackEngineLib.Data.Models;

public class Mesh
{
    public readonly IList<Vector3D> Normals;
    public readonly IList<Point3D> Positions;
    public readonly IList<Point> TextureCoordinates;
    public readonly IList<int> TriangleIndices;
    public readonly IList<VertexWeight> VertexWeights;

    /// <summary>
    /// True when <see cref="TriangleIndices"/> contains each triangle twice
    /// (forward then reversed winding) — the PS2 VifDecoder's double-sided
    /// hack. False for one-winding-per-triangle decoders like Xbox. The GLTF
    /// exporter uses this to decide whether to stride past the duplicate.
    /// </summary>
    public bool WindingDuplicated;

    /// <summary>
    /// True when <see cref="Normals"/> are known to face out of the model whichever way a triangle is wound, so that they
    /// are all it needs to be lit, as the console lights it. True of Dark Alliance's models (on the 238 of its disc that
    /// were looked at from six sides, all but a hood's or a skirt's inside faces the viewer); not looked at for the
    /// other games' ("1.30").
    /// </summary>
    public bool NormalsFaceOut;

    public Mesh(IList<Vector3D> normals, IList<Point3D> positions, IList<Point> textureCoordinates,
        IList<int> triangleIndices, IList<VertexWeight> vertexWeights)
    {
        Normals = normals;
        Positions = positions;
        TextureCoordinates = textureCoordinates;
        TriangleIndices = triangleIndices;
        VertexWeights = vertexWeights;
    }
}