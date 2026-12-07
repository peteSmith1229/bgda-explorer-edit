// ═══════════════════════════════════════════════════════════════════════════════
// Held equipment as glTF, for Blender: the model on its own (its own space: the grip at the origin, the blade along
// +y, which is Blender's +Y too, bone 00 at the origin), or in a hero's hand in the bind pose (placed by the hero's
// mount, weighted to the mount's bone, with the hero's body as "body: …" objects for reference). Its effect points
// travel as the object "effect points": one small diamond per point, its size the point's; duplicate, move or scale
// them in Blender, and each diamond (any separate piece of that object) becomes a point again on import. Import reads
// the model back into its own space either way: a file with a hero's body is checked against each hero
// (ArmorBodyCheck) to know whose hand it was in.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Armour;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.Equipment;

public static class HeldGltf
{
    /// <summary>The name (and name prefix, when read) of the object that carries the effect points.</summary>
    public const string PointsObject = "effect points";

    /// <summary>The prefix of the held model's own object.</summary>
    public const string ModelPrefix = "held: ";

    /// <summary>
    /// A diamond's half-size, in units, per unit of an effect point's size (768-4,096 in the game's weapons): about
    /// 1/1024, chosen so that a half-size is never a whole number of sixteenths, the grid points lie on. So diamonds of
    /// neighbouring points can overlap but never share an edge, and each one comes back as its own point.
    /// </summary>
    public const double PointRadiusPerSize = 0.000977;

    /// <summary>A hero to show a held model with: the character class (0 Vahn, 1 Adrianna, 2 Kromlech) and their own models.</summary>
    public sealed record Hero(int Child, ArmorWearer Wearer)
    {
        public string Name => HeldMounts.HeroName(Child);
        public HeldMount?[] Mounts { get; } = HeldMounts.FromBody(Wearer.BodyVif);
    }

    /// <summary>
    /// A .glb of the held model (object "held: <paramref name="name"/>", textured), its effect points (object "effect
    /// points") and, with <paramref name="hero"/>, the model in the hero's hand in the bind pose with the hero's body and
    /// hair. Throws <see cref="ArgumentException"/> when the hero has no such mount.
    /// </summary>
    public static byte[] Write(string name, byte[] vif, byte[]? tex, Hero? hero)
    {
        var mesh = HeldModel.Mesh(vif);
        var points = HeldModel.ReadEffectPoints(vif);
        HeldMount? mount = null;
        if (hero != null)
        {
            var m = HeldModel.Mount(vif);
            mount = m >= 0 && m < hero.Mounts.Length ? hero.Mounts[m] : null;
            if (mount == null)
            {
                throw new ArgumentException(m == HeldModel.NoMount
                    ? "This model isn't held (it's a shop, ground and inventory model), so no hero holds it."
                    : $"{hero.Name} has no mount {m} to hold it at.");
            }
        }

        var bone = mount?.Bone ?? 0;
        var placed = Placed(mesh, mount, bone);
        byte[]? rgba = null;
        int width = 0, height = 0;
        if (tex != null && HeldTexture.Problem(tex) == null)
        {
            var texture = new HeldTexture(tex);
            rgba = texture.ToRgba();
            (width, height) = (texture.Width, texture.Height);
        }

        var parts = new List<ArmorGltf.Part> { new(ModelPrefix + name, placed, rgba, width, height) };
        if (points is { Count: > 0 }) parts.Add(new ArmorGltf.Part(PointsObject, Diamonds(points, mount, bone), null, 0, 0));

        IReadOnlyDictionary<int, (double X, double Y, double Z)> bones;
        if (hero != null)
        {
            var bodyModel = new ArmorModel(hero.Wearer.BodyVif);
            var bodyTexture = new ArmorTexture(hero.Wearer.BodyTex);
            var bodyRgba = bodyTexture.ToRgba();
            var names = ArmorYakInfo.BodyParts(hero.Child);
            for (var m = 0; m < hero.Wearer.BodyMeshCount; m++)
            {
                parts.Add(new ArmorGltf.Part($"{ArmorGltf.BodyPrefix}{(m < names.Count ? names[m] : $"mesh {m}")}",
                    ArmorMesh.FromModel(bodyModel, m), bodyRgba, bodyTexture.Width, bodyTexture.Height));
            }

            var hairTexture = new ArmorTexture(hero.Wearer.HairTex);
            parts.Add(new ArmorGltf.Part($"{ArmorGltf.BodyPrefix}hair", ArmorMesh.FromModel(new ArmorModel(hero.Wearer.HairVif)),
                hairTexture.ToRgba(), hairTexture.Width, hairTexture.Height));
            bones = ArmorGltf.BoneCentres(new[] { ArmorMesh.FromModel(bodyModel) });
        }
        else
        {
            bones = new Dictionary<int, (double X, double Y, double Z)> { [0] = (0, 0, 0) };
        }

        var where = hero == null
            ? "on its own: the grip at the origin, the blade along +y (Blender's +Y)"
            : $"in {hero.Name}'s hand ({HeldModel.MountName(HeldModel.Mount(vif))}), in the bind pose";
        var note = $"EQUIPMNT.LMP {name}, {where}. Shape it or model anew (new objects are read back too) and keep its UVs on " +
                   $"this texture. \"{PointsObject}\": one diamond per point where Flaming flames and Shock arcs appear; " +
                   $"duplicate, move or scale them. Objects named \"{ArmorGltf.BodyPrefix}…\" are the hero, for reference: " +
                   "they aren't read back.";
        return ArmorGltf.Write(parts, bones, note);
    }

    /// <summary>The mesh in the hero's hand (or as it is), every vertex on <paramref name="bone"/>.</summary>
    private static ArmorMesh Placed(ArmorMesh mesh, HeldMount? mount, int bone)
    {
        var placed = new ArmorMesh();
        foreach (var v in mesh.Vertices)
        {
            var (x, y, z) = mount?.Place(v.X, v.Y, v.Z) ?? (v.X, v.Y, v.Z);
            var (nx, ny, nz) = mount?.Turn(v.NX, v.NY, v.NZ) ?? (v.NX, v.NY, v.NZ);
            placed.Vertices.Add(new ArmorMesh.Vertex(x, y, z, nx, ny, nz, new[] { (bone, 255) }));
        }

        placed.Triangles.AddRange(mesh.Triangles);
        return placed;
    }

    /// <summary>One octahedron per point (6 vertices, 8 triangles), half-size <see cref="PointRadiusPerSize"/> × its size.</summary>
    private static ArmorMesh Diamonds(IEnumerable<EffectPoint> points, HeldMount? mount, int bone)
    {
        var mesh = new ArmorMesh();
        var axes = new (double X, double Y, double Z)[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        var faces = new[] { (0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5) };
        foreach (var p in points)
        {
            var r = p.Size * PointRadiusPerSize;
            var first = mesh.Vertices.Count;
            foreach (var a in axes)
            {
                var (x, y, z) = (p.UnitsX + a.X * r, p.UnitsY + a.Y * r, p.UnitsZ + a.Z * r);
                if (mount != null) (x, y, z) = mount.Place(x, y, z);
                var (nx, ny, nz) = mount?.Turn(a.X, a.Y, a.Z) ?? a;
                mesh.Vertices.Add(new ArmorMesh.Vertex(x, y, z, nx, ny, nz, new[] { (bone, 255) }));
            }

            foreach (var (a, b, c) in faces)
            {
                mesh.Triangles.Add(new ArmorMesh.Triangle(new ArmorMesh.Corner(first + a, 0, 0), new ArmorMesh.Corner(first + b, 0, 0),
                    new ArmorMesh.Corner(first + c, 0, 0)));
            }
        }

        return mesh;
    }

    // ───────────────────────────── reading ─────────────────────────────

    /// <summary>What a glTF file gave for a held model.</summary>
    public sealed class Imported
    {
        /// <summary>The model in its own space, every vertex on bone 0.</summary>
        public ArmorMesh Mesh { get; init; } = new();

        /// <summary>The effect points from the "effect points" object, or null when the file has none.</summary>
        public List<EffectPoint>? Points { get; init; }

        /// <summary>The hero whose hand it was in, or null (its own space).</summary>
        public Hero? Hero { get; init; }

        /// <summary>How the file's hero lies against the game's, when it had one.</summary>
        public ArmorBodyCheck? Body { get; init; }

        public List<string> Objects { get; init; } = new();
        public List<string> Skipped { get; init; } = new();
    }

    /// <summary>
    /// The held model in a glTF file, back in its own space, with UVs read against a <paramref name="textureWidth"/> ×
    /// <paramref name="textureHeight"/> texture. A file with a hero's body ("body: …") is matched against each of
    /// <paramref name="heroes"/> and taken out of that hero's hand at the model's <paramref name="mount"/>. Throws
    /// <see cref="InvalidDataException"/> with what's wrong.
    /// </summary>
    public static Imported Read(byte[] file, int textureWidth, int textureHeight, int mount, IReadOnlyList<Hero> heroes,
        Func<string, byte[]?>? external = null)
    {
        // every vertex the file doesn't weight is the model's (bone 0)
        var anchor = new ArmorMesh();
        anchor.Vertices.Add(new ArmorMesh.Vertex(0, 0, 0, 0, 0, 1, new[] { (0, 255) }));
        var aside = new[] { PointsObject };
        var plain = ArmorGltf.Read(file, textureWidth, textureHeight, external, anchor, null, aside);
        var hasBody = plain.Skipped.Any(s => s.EndsWith("(the wearer's)", StringComparison.Ordinal));

        ArmorGltf.Imported chosen = plain;
        Hero? holder = null;
        if (hasBody)
        {
            ArmorGltf.Imported? moved = null;
            Hero? movedHero = null;
            foreach (var hero in heroes)
            {
                var character = new[] { ArmorMesh.FromModel(new ArmorModel(hero.Wearer.BodyVif)), ArmorMesh.FromModel(new ArmorModel(hero.Wearer.HairVif)) };
                var read = ArmorGltf.Read(file, textureWidth, textureHeight, external, anchor, character, aside);
                if (read.Body is { LinesUp: true })
                {
                    chosen = read;
                    holder = hero;
                    break;
                }

                if (read.Body is { Moved: true } b &&
                    (moved?.Body is not { } best || (double)b.OnMovedBack / b.Points > (double)best.OnMovedBack / best.Points))
                {
                    moved = read;
                    movedHero = hero;
                }
            }

            if (holder == null && moved != null)
            {
                chosen = moved;
                holder = movedHero;
            }

            if (holder == null)
            {
                throw new InvalidDataException(heroes.Count == 0
                    ? "The file has a hero's body (\"body: …\" objects), but the heroes' own models (HUMAN.LMP, ELF.LMP, DWARF.LMP) weren't found to tell whose hand the model is in."
                    : "The file has a hero's body (\"body: …\" objects) that lines up with none of the heroes. Export it again with " +
                      "Export Model in a Hero's Hand, or delete the body objects to import the model as it lies (its own space).");
            }
        }

        HeldMount? hand = null;
        if (holder != null)
        {
            hand = mount >= 0 && mount < holder.Mounts.Length ? holder.Mounts[mount] : null;
            if (hand == null)
            {
                throw new InvalidDataException(mount == HeldModel.NoMount
                    ? $"The file shows the model in {holder.Name}'s hand, but this model isn't held: delete the body objects to import it as it lies."
                    : $"{holder.Name} has no mount {mount} to take the model out of.");
            }
        }

        var mesh = new ArmorMesh();
        foreach (var v in chosen.Mesh.Vertices)
        {
            var (x, y, z) = hand?.Unplace(v.X, v.Y, v.Z) ?? (v.X, v.Y, v.Z);
            var (nx, ny, nz) = hand?.Unturn(v.NX, v.NY, v.NZ) ?? (v.NX, v.NY, v.NZ);
            mesh.Vertices.Add(new ArmorMesh.Vertex(x, y, z, nx, ny, nz, new[] { (0, 255) }));
        }

        mesh.Triangles.AddRange(chosen.Mesh.Triangles);

        List<EffectPoint>? points = null;
        foreach (var (_, diamonds) in chosen.Aside)
        {
            points ??= new List<EffectPoint>();
            points.AddRange(PointsFrom(diamonds, hand));
        }

        return new Imported
        {
            Mesh = mesh, Points = points, Hero = holder, Body = chosen.Body, Objects = chosen.Objects.ToList(),
            Skipped = chosen.Skipped.Where(s => !s.EndsWith("(the wearer's)", StringComparison.Ordinal) || holder == null).ToList()
        };
    }

    /// <summary>
    /// One point per separate piece of the object: triangles joined by a shared edge (Blender may give each face its own
    /// corners, so edges are matched by their ends' positions; diamonds that only touch stay apart). A point is its
    /// piece's middle (the middle of its box), its size from the box's half-width (the largest of the three).
    /// </summary>
    private static IEnumerable<EffectPoint> PointsFrom(ArmorMesh diamonds, HeldMount? hand)
    {
        var triangles = diamonds.Triangles;
        var parent = Enumerable.Range(0, triangles.Count).ToArray();
        int Find(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }

        (long, long, long) At(int vertex)
        {
            var v = diamonds.Vertices[vertex];
            return ((long)Math.Round(v.X * 10000), (long)Math.Round(v.Y * 10000), (long)Math.Round(v.Z * 10000));
        }

        var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
        for (var t = 0; t < triangles.Count; t++)
        {
            var c = new[] { At(triangles[t].A.Vertex), At(triangles[t].B.Vertex), At(triangles[t].C.Vertex) };
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (c[k], c[(k + 1) % 3]);
                if (a == b) continue;
                var key = a.CompareTo(b) < 0 ? (a, b) : (b, a);
                if (edges.TryGetValue(key, out var other)) parent[Find(t)] = Find(other);
                else edges[key] = t;
            }
        }

        // vertices with no triangle (loose points) are points of their own
        var used = new HashSet<int>(triangles.SelectMany(t => new[] { t.A.Vertex, t.B.Vertex, t.C.Vertex }));
        var pieces = Enumerable.Range(0, triangles.Count).GroupBy(Find)
            .Select(g => g.SelectMany(t => new[] { triangles[t].A.Vertex, triangles[t].B.Vertex, triangles[t].C.Vertex }).Distinct().ToList())
            .Concat(Enumerable.Range(0, diamonds.Vertices.Count).Where(v => !used.Contains(v)).Select(v => new List<int> { v }));

        var points = new List<(int First, EffectPoint Point)>();
        foreach (var piece in pieces)
        {
            var own = piece.Select(i =>
            {
                var v = diamonds.Vertices[i];
                return hand?.Unplace(v.X, v.Y, v.Z) ?? (v.X, v.Y, v.Z);
            }).ToList();
            double Lo(Func<(double X, double Y, double Z), double> f) => own.Min(f);
            double Hi(Func<(double X, double Y, double Z), double> f) => own.Max(f);
            var (x0, x1, y0, y1, z0, z1) = (Lo(p => p.X), Hi(p => p.X), Lo(p => p.Y), Hi(p => p.Y), Lo(p => p.Z), Hi(p => p.Z));
            var radius = Math.Max(x1 - x0, Math.Max(y1 - y0, z1 - z0)) / 2;
            var size = radius > 0 ? radius / PointRadiusPerSize : 1024;
            points.Add((piece.Min(), EffectPoint.At((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2, size)));
        }

        // in the order the file lists them (the export's order: the game's)
        return points.OrderBy(p => p.First).Select(p => p.Point);
    }
}
