// The Details page of a level: how much is in it, and where each of its elements stands.
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Media.Media3D;
using WorldExplorer.Infrastructure;
using WorldExplorer.Win3D;

namespace WorldExplorer;

internal static class LevelSummary
{
    private const double Units = 4;   // the game's to one of the scene's, as the Level view's coordinates

    public static string Describe(WorldData level)
    {
        var elements = level.WorldElements.Where(e => !e.IsDeleted).ToList();
        var rows = new List<(int Number, Rect3D Box, int Triangles, string Texture)>();
        var all = Rect3D.Empty;
        foreach (var element in elements)
        {
            var box = Rect3D.Empty;
            var triangles = 0;
            if (level.GetElementModel(element) is { } model)
            {
                var place = SceneTransforms.BuildElementTransform(element).Value;
                double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
                foreach (var mesh in model.MeshList)
                {
                    triangles += Triangles(mesh.TriangleIndices);
                    foreach (var corner in mesh.Positions)
                    {
                        var p = place.Transform(corner);
                        (x0, y0, z0) = (Math.Min(x0, p.X), Math.Min(y0, p.Y), Math.Min(z0, p.Z));
                        (x1, y1, z1) = (Math.Max(x1, p.X), Math.Max(y1, p.Y), Math.Max(z1, p.Z));
                    }
                }

                if (x1 >= x0) box = new Rect3D(x0 * Units, y0 * Units, z0 * Units, (x1 - x0) * Units, (y1 - y0) * Units, (z1 - z0) * Units);
            }

            all.Union(box);
            rows.Add((element.ElementIndex, box, triangles, element.Texture is { } t ? $"{t.PixelWidth} × {t.PixelHeight}" : "none"));
        }

        var text = new StringBuilder();
        text.AppendLine($"{Plural.Of(rows.Count, "element")}, {Plural.Of(rows.Sum(r => r.Triangles), "triangle")}, " +
                        Plural.Of(elements.Where(e => e.Texture != null).Select(e => e.Texture).Distinct().Count(), "texture"));
        if (!all.IsEmpty)
        {
            text.AppendLine($"X {N(all.X)} to {N(all.X + all.SizeX)}, Y {N(all.Y)} to {N(all.Y + all.SizeY)}, Z {N(all.Z)} to {N(all.Z + all.SizeZ)}");
        }

        text.AppendLine();
        text.AppendLine($"{"Element",7}  {"Middle X",9} {"Middle Y",9} {"Foot Z",8}  {"Size X",7} {"Size Y",7} {"Size Z",7}  {"Triangles",9}  Texture");
        foreach (var (number, box, triangles, texture) in rows)
        {
            text.Append($"{number,7}  ");
            text.Append(box.IsEmpty
                ? $"{"-",9} {"-",9} {"-",8}  {"-",7} {"-",7} {"-",7}"
                : $"{N(box.X + (box.SizeX / 2)),9} {N(box.Y + (box.SizeY / 2)),9} {N(box.Z),8}  {N(box.SizeX),7} {N(box.SizeY),7} {N(box.SizeZ),7}");
            text.AppendLine($"  {triangles,9:N0}  {texture}");
        }

        return text.ToString();
    }

    /// <summary>How many triangles a mesh has: the decoder lists each twice, once for either side.</summary>
    private static int Triangles(IList<int> corners)
    {
        var seen = new HashSet<(int, int, int)>();
        for (var i = 0; i + 2 < corners.Count; i += 3)
        {
            int a = corners[i], b = corners[i + 1], c = corners[i + 2];
            int low = Math.Min(a, Math.Min(b, c)), high = Math.Max(a, Math.Max(b, c));
            seen.Add((low, a + b + c - low - high, high));
        }

        return seen.Count;
    }

    private static string N(double value) => (Math.Round(value, 1) + 0.0).ToString("0.#", CultureInfo.InvariantCulture);
}
