using System.IO;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// Repaints a built level's floor for the furniture it now has. A Dark Alliance level's light is painted into
/// its textures: every table left a shadow on the floor, which stays when the table is taken out, and a piece
/// brought from another level has none.
/// </summary>
/// <remarks>
/// <para>
/// The floor's pictures are always worked out afresh from the pictures of the level the floor came from
/// (<c>source</c>: the level this one is a copy of, or the level its floor piece was taken from), so running it
/// again after moving furniture gives the floor for the new arrangement and nothing piles up.
/// </para>
/// <list type="bullet">
/// <item><b>Out.</b> Where a piece of the source level no longer stands, its shadow is found (its shape swept along
/// the level's directional light, grown along the darkness really there) and each texel in it takes the colour of
/// clean floor a whole number of flagstone repeats away, scaled to the light its own place would have had: the
/// light of the clean floor round the shadow, carried across it. A floor with no repeat to be found is brightened
/// to that light instead.</item>
/// <item><b>In.</b> Under and beside each piece the source level didn't have there, the floor is darkened: a soft
/// shadow along the light and a darker rim where the piece meets the floor.</item>
/// <item><b>New floor.</b> Where the source level had no floor at all under a piece that is gone (the Tavern's
/// bar), tiles of floor are laid, each with a picture painted for its place.</item>
/// </list>
/// <para>
/// Made for the Tavern's upper floor (December 2026) and tuned on the Tavern. Walls aren't repainted, and only the
/// floor at one height is.
/// </para>
/// </remarks>
public static class BgdaFloorPaint
{
    public sealed class Options
    {
        /// <summary>The floor's height, or null to take the height most of the level's flat floor lies at.</summary>
        public double? FloorZ;

        /// <summary>The floor pattern's repeat in world units; null to look for it, 0 for none.</summary>
        public double? Period;

        public bool PaintOut = true;
        public bool PaintIn = true;
        public bool NewFloor = true;

        /// <summary>How dark a new piece's soft shadow is (0 none, 1 black) and the rim where it meets the floor.</summary>
        public double Shadow = 0.48;
        public double Rim = 0.22;
    }

    public sealed class Report
    {
        public double FloorZ;
        public int FloorPieces;
        public int FloorPiecesNotFromSource;
        public int Texels;
        public int PiecesGone;
        public int PiecesNew;
        public int Cleaned;
        public int Copied;
        public int Brightened;
        public int Shaded;
        public double PeriodX;
        public double PeriodY;
        public double MatchX;
        public double MatchY;
        public int TilesAdded;
        public int TexturesPainted;
        public int TexturesMadeOwn;
        public (double X, double Y) Light;
        public List<string> Notes = new();
    }

    private sealed class Item
    {
        public BgdaWorldParts.Element Element = null!;
        public BgdaArea.AreaTexture Texture = null!;
        public int Width, Height;
        public byte[] Original = Array.Empty<byte>();
        public bool[] Has = Array.Empty<bool>();
        public bool InPlace;
        public bool Changed;
        public byte[]? Result;
    }

    // a mesh's fingerprint, the same whether or not triangles of it were switched off
    private static string Fingerprint(byte[] mesh)
    {
        var copy = (byte[])mesh.Clone();
        for (var i = 1; i < copy.Length; i += 2) copy[i] &= 0x7F;
        return Convert.ToHexString(SHA1.HashData(copy));
    }

    private static bool SamePlace(BgdaWorldParts.Element a, BgdaWorldParts.Element b) =>
        a.Flags == b.Flags && a.Sin == b.Sin && a.Position[0] == b.Position[0] && a.Position[1] == b.Position[1] && a.Position[2] == b.Position[2];

    private readonly struct Tri
    {
        public readonly double X0, Y0, Z0, X1, Y1, Z1, X2, Y2, Z2;
        public readonly double U0, V0, U1, V1, U2, V2;

        public Tri((double X, double Y, double Z)[] p, BgdaPieceMesh.Triangle t)
        {
            (X0, Y0, Z0) = p[0];
            (X1, Y1, Z1) = p[1];
            (X2, Y2, Z2) = p[2];
            U0 = t.UvA.U / 16.0;
            V0 = t.UvA.V / 16.0;
            U1 = t.UvB.U / 16.0;
            V1 = t.UvB.V / 16.0;
            U2 = t.UvC.U / 16.0;
            V2 = t.UvC.V / 16.0;
        }

        public double MaxZ => Math.Max(Z0, Math.Max(Z1, Z2));
        public double MinZ => Math.Min(Z0, Math.Min(Z1, Z2));
        public double Area => 0.5 * Math.Abs(((X1 - X0) * (Y2 - Y0)) - ((Y1 - Y0) * (X2 - X0)));
        public bool FlatAt(double z) => MaxZ - MinZ < 0.01 && Math.Abs(((Z0 + Z1 + Z2) / 3) - z) < 0.01;

        /// <summary>Flat at the floor's height, or just under it as the tiles laid where there was no floor are.</summary>
        public bool FloorAt(double z) => MaxZ - MinZ < 0.01 && ((Z0 + Z1 + Z2) / 3) - z is > -0.75 and < 0.01;
    }

    private static List<Tri> Triangles(BgdaWorldParts.Element e) =>
        BgdaPieceMesh.Triangles(e.Mesh).Select(t => new Tri(BgdaPieceMesh.Place(e, t), t)).ToList();

    /// <summary>
    /// Repaints the floor of <paramref name="area"/>, whose floor came from <paramref name="source"/>. The level
    /// isn't saved: call <see cref="BgdaArea.Save"/> afterwards.
    /// </summary>
    public static Report Run(BgdaArea area, BgdaArea source, Options? options = null)
    {
        options ??= new Options();
        var report = new Report();

        // ── which pieces are the source's own, and which of them still stand where they did ──
        var sourceByPrint = new Dictionary<string, List<BgdaWorldParts.Element>>();
        var prints = new Dictionary<byte[], string>(ReferenceEqualityComparer.Instance);
        string Print(byte[] mesh) => prints.TryGetValue(mesh, out var p) ? p : prints[mesh] = Fingerprint(mesh);
        foreach (var e in source.World.Elements.Where(e => e.Mesh.Length > 0))
        {
            if (!sourceByPrint.TryGetValue(Print(e.Mesh), out var list)) sourceByPrint[Print(e.Mesh)] = list = new List<BgdaWorldParts.Element>();
            list.Add(e);
        }

        var inPlace = new Dictionary<BgdaWorldParts.Element, BgdaWorldParts.Element>(ReferenceEqualityComparer.Instance);
        var stillThere = new HashSet<BgdaWorldParts.Element>(ReferenceEqualityComparer.Instance);
        foreach (var e in area.World.Elements.Where(e => e.Mesh.Length > 0))
        {
            if (!sourceByPrint.TryGetValue(Print(e.Mesh), out var list)) continue;
            var same = list.FirstOrDefault(s => SamePlace(s, e) && !stillThere.Contains(s));
            if (same == null) continue;
            inPlace[e] = same;
            stillThere.Add(same);
        }

        // The level is a copy of the source when most of the source's pieces it has stand where they did. Otherwise
        // its floor was laid somewhere else (a level started empty), and a piece that happens to lie in its old
        // place means nothing.
        var fromSource = area.World.Elements.Count(e => e.Mesh.Length > 0 && sourceByPrint.ContainsKey(Print(e.Mesh)));
        if (inPlace.Count * 2 < fromSource)
        {
            inPlace.Clear();
            stillThere.Clear();
        }

        var tris = new Dictionary<BgdaWorldParts.Element, List<Tri>>(ReferenceEqualityComparer.Instance);
        List<Tri> TrisOf(BgdaWorldParts.Element e) => tris.TryGetValue(e, out var t) ? t : tris[e] = Triangles(e);

        // ── the floor's height ──
        double floorZ;
        if (options.FloorZ != null)
        {
            floorZ = options.FloorZ.Value;
        }
        else
        {
            var byHeight = new Dictionary<double, double>();
            foreach (var e in area.World.Elements.Where(e => e.Mesh.Length > 0))
            {
                foreach (var t in TrisOf(e).Where(t => t.MaxZ - t.MinZ < 0.01))
                {
                    var z = Math.Round(t.Z0 * 4) / 4;
                    byHeight[z] = byHeight.GetValueOrDefault(z) + t.Area;
                }
            }

            if (byHeight.Count == 0) throw new InvalidOperationException("The level has no flat floor to paint.");
            floorZ = byHeight.OrderByDescending(h => h.Value).First().Key;
        }

        report.FloorZ = floorZ;

        // ── every floor texel, with its place ──
        var items = new List<Item>();
        var px = new List<double>();
        var py = new List<double>();
        var pr = new List<float>();
        var pg = new List<float>();
        var pb = new List<float>();
        var owner = new List<int>();
        var spot = new List<int>();
        double floorArea = 0;
        var users = new Dictionary<BgdaArea.AreaTexture, int>();
        foreach (var used in area.Textures.Values) users[used] = users.GetValueOrDefault(used) + 1;
        var anyInPlace = false;
        foreach (var e in area.World.Elements.Where(e => e.Mesh.Length > 0))
        {
            var flat = TrisOf(e).Where(t => t.FloorAt(floorZ)).ToList();
            var areaOf = flat.Sum(t => t.Area);
            if (flat.Count < 2 || areaOf < 300) continue;
            if (!area.Textures.TryGetValue(e, out var texture)) continue;
            if (!sourceByPrint.TryGetValue(Print(e.Mesh), out var twins))
            {
                report.FloorPiecesNotFromSource++;
                continue;
            }

            var twin = inPlace.TryGetValue(e, out var same) ? same : twins[0];
            if (!source.Textures.TryGetValue(twin, out var sourceTexture)) continue;
            var decoded = BgdaWorldTex.Picture(sourceTexture.Chunk, sourceTexture.Texture, out var has);
            var original = sourceTexture.Picture != null ? (byte[])sourceTexture.Picture.Clone() : decoded;
            int w = sourceTexture.Texture.PictureWidth, h = sourceTexture.Texture.PictureHeight;
            if (texture.Texture.PictureWidth != w || texture.Texture.PictureHeight != h) continue;
            var item = new Item { Element = e, Texture = texture, Width = w, Height = h, Original = original, Has = has, InPlace = inPlace.ContainsKey(e) };
            anyInPlace |= item.InPlace;
            var (wx, wy) = TexelWorld(flat, w, h);
            var k = items.Count;
            items.Add(item);
            floorArea += areaOf;
            for (var i = 0; i < w * h; i++)
            {
                if (double.IsNaN(wx[i]) || !has[i]) continue;
                px.Add(wx[i]);
                py.Add(wy[i]);
                pr.Add(original[i * 4]);
                pg.Add(original[(i * 4) + 1]);
                pb.Add(original[(i * 4) + 2]);
                owner.Add(k);
                spot.Add(i);
            }
        }

        report.FloorPieces = items.Count;
        report.Texels = px.Count;
        if (px.Count == 0)
        {
            report.Notes.Add($"No floor of this level came from {source.Name}, so there is nothing to paint.");
            return report;
        }

        if (report.FloorPiecesNotFromSource > 0)
        {
            report.Notes.Add($"{report.FloorPiecesNotFromSource} floor pieces didn't come from {source.Name} and were left as they are.");
        }

        // ── what stands on the floor ──
        bool StandsOnFloor(BgdaWorldParts.Element e)
        {
            if (e.Mesh.Length == 0 || e.Bounds[5] - floorZ < 1 || e.Bounds[2] - floorZ >= 60) return false;     // not the ceiling's pieces
            var flatArea = TrisOf(e).Where(t => t.FlatAt(floorZ)).Sum(t => t.Area);
            return flatArea < 0.5 * (e.Bounds[3] - e.Bounds[0]) * (e.Bounds[4] - e.Bounds[1]);
        }

        bool IsFurniture(BgdaWorldParts.Element e) =>
            StandsOnFloor(e) && e.Bounds[5] - floorZ <= 100 && Math.Max(e.Bounds[3] - e.Bounds[0], e.Bounds[4] - e.Bounds[1]) <= 260;

        var gone = source.World.Elements.Where(e => e.Mesh.Length > 0 && !stillThere.Contains(e) && StandsOnFloor(e)).ToList();
        var kept = area.World.Elements.Where(e => inPlace.ContainsKey(e) && IsFurniture(e)).ToList();
        var fresh = area.World.Elements.Where(e => e.Mesh.Length > 0 && !inPlace.ContainsKey(e) && StandsOnFloor(e)).ToList();
        if (!anyInPlace) gone.Clear();       // a floor laid somewhere else has none of the source level's furniture on it
        report.PiecesGone = gone.Count;
        report.PiecesNew = fresh.Count;

        var lightObject = area.Objects.FirstOrDefault(o => o.Name == "Directional_LightD") ?? source.Objects.FirstOrDefault(o => o.Name == "Directional_LightD");
        (double X, double Y) sun = (0.7071, -0.7071);
        if (lightObject != null && lightObject.Floats[2] > 0.05) sun = (lightObject.Floats[0] / lightObject.Floats[2], lightObject.Floats[1] / lightObject.Floats[2]);
        report.Light = sun;

        // ── the grid: about one cell a texel ──
        var density = Math.Sqrt(px.Count / Math.Max(1.0, floorArea));
        var s = Math.Max(0.4, Math.Min(2.5, density * 1.03));
        double gx0 = px.Min() - 24, gy0 = py.Min() - 24;
        int gw = (int)((px.Max() + 24 - gx0) * s) + 1, gh = (int)((py.Max() + 24 - gy0) * s) + 1;
        if ((long)gw * gh > 16_000_000) throw new InvalidOperationException("The floor is too big to paint in one go.");
        var grid = new Grid(gw, gh, s, gx0, gy0);
        int Px(double units) => Math.Max(1, (int)Math.Round(units * s));
        var n = px.Count;
        var cellOf = new int[n];
        for (var i = 0; i < n; i++) cellOf[i] = grid.Cell(px[i], py[i]);

        var image = new[] { new float[gw * gh], new float[gw * gh], new float[gw * gh] };
        var count = new int[gw * gh];
        var movedCover = new bool[gw * gh];
        for (var i = 0; i < n; i++)
        {
            if (anyInPlace && !items[owner[i]].InPlace)
            {
                movedCover[cellOf[i]] = true;
                continue;
            }

            image[0][cellOf[i]] += pr[i];
            image[1][cellOf[i]] += pg[i];
            image[2][cellOf[i]] += pb[i];
            count[cellOf[i]]++;
        }

        var cover = new bool[gw * gh];
        for (var c = 0; c < cover.Length; c++)
        {
            if (count[c] == 0) continue;
            cover[c] = true;
            for (var k = 0; k < 3; k++) image[k][c] /= count[c];
        }

        // ── what cast the old shadows, and what still casts its own ──
        IEnumerable<(double, double)[]> Shadows(IEnumerable<BgdaWorldParts.Element> pieces, double cap) =>
            pieces.SelectMany(e => TrisOf(e)).Where(t => t.MaxZ - floorZ >= 1).Select(t => ShadowOf(t, floorZ, cap, sun));
        IEnumerable<(double, double)[]> Feet(IEnumerable<BgdaWorldParts.Element> pieces, double above) =>
            pieces.SelectMany(e => TrisOf(e)).Where(t => t.MaxZ - floorZ > above).Select(t => new[] { (t.X0, t.Y0), (t.X1, t.Y1), (t.X2, t.Y2) });

        var removed = grid.Fill(options.PaintOut ? Shadows(gone, 48) : Array.Empty<(double, double)[]>());
        var foot = grid.Fill(options.PaintOut ? Feet(gone, double.NegativeInfinity) : Array.Empty<(double, double)[]>());
        var keep0 = grid.Fill(Shadows(kept, 1e9));
        var keep = grid.Dilate(keep0, Px(5));
        var closed = grid.Erode(grid.Dilate(cover, 3), 3);
        var domain = Or(Or(closed, foot), movedCover);
        var hole = grid.Dilate(grid.Erode(AndNot(foot, closed), 2), 2);
        var mask = Or(AndNot(grid.Dilate(removed, Px(5)), keep0), hole);
        var near = grid.Dilate(removed, Px(40));
        var small = grid.Blur(image, cover, 2.0, out _);

        float[][] lightAcross = null!, lightSeen = null!;
        bool[] known = null!;
        void Light()
        {
            lightSeen = grid.Blur(image, AndNot(cover, mask), 8.0, out var weight);
            known = new bool[gw * gh];
            for (var c = 0; c < known.Length; c++) known[c] = cover[c] && !mask[c] && weight[c] > 0.3f;
            lightAcross = grid.Membrane(lightSeen, known, Or(domain, known));
        }

        var anyMask = mask.Any(v => v);
        if (anyMask)
        {
            for (var round = 0; round < 3; round++)        // the shadow as painted reaches further than the swept shape: follow the dark
            {
                Light();
                var dark = new bool[gw * gh];
                for (var c = 0; c < dark.Length; c++)
                {
                    dark[c] = mask[c] || (cover[c] && near[c] && !keep[c] && Lum(small, c) < 0.84f * Lum(lightAcross, c));
                }

                mask = grid.Spread(mask, dark);
            }

            mask = Or(AndNot(grid.Dilate(mask, Px(3.5)), keep0), hole);
        }

        Light();

        // ── clean floor to copy from: no old shadow, no furniture, as bright as the light round it says ──
        var wide = grid.Blur(image, AndNot(cover, mask), 16.0, out _);
        var flatLight = new bool[gw * gh];
        for (var c = 0; c < flatLight.Length; c++)
        {
            flatLight[c] = Math.Abs(Math.Log(Math.Max(Lum(small, c), 1e-3f) / Math.Max(Lum(wide, c), 1e-3f))) < 0.13;
        }

        var maskWide = grid.Dilate(mask, Px(2));
        var flatInside = grid.Erode(flatLight, 2);
        var clean = new bool[gw * gh];
        for (var c = 0; c < clean.Length; c++) clean[c] = known[c] && !maskWide[c] && !keep[c] && flatInside[c];

        // ── the floor's repeat ──
        double periodX = 0, periodY = 0;
        if (anyMask || movedCover.Any(v => v))
        {
            if (options.Period is { } given)
            {
                periodX = periodY = given;
                report.MatchX = report.MatchY = 1;
            }
            else
            {
                (periodX, report.MatchX) = grid.Repeat(image, clean, true);
                (periodY, report.MatchY) = grid.Repeat(image, clean, false);
            }
        }

        report.PeriodX = periodX;
        report.PeriodY = periodY;
        var offsets = new List<(double X, double Y)>();
        if (periodX > 0 || periodY > 0)
        {
            double weightX = 1, weightY = 1;
            if (periodX > 0 && periodY > 0)
            {
                if (report.MatchY >= report.MatchX) weightX = Math.Max(1, Math.Min(3, report.MatchY / Math.Max(report.MatchX, 1e-6))) * 1.3;
                else weightY = Math.Max(1, Math.Min(3, report.MatchX / Math.Max(report.MatchY, 1e-6))) * 1.3;
            }

            for (var i = -4; i <= 4; i++)
            for (var j = -5; j <= 5; j++)
            {
                if ((i == 0 && j == 0) || (i != 0 && periodX <= 0) || (j != 0 && periodY <= 0)) continue;
                offsets.Add((i * periodX, j * periodY));
            }

            double unit = Math.Max(periodX, periodY);
            offsets = offsets.OrderBy(o => (Math.Abs(o.Y) / unit * weightY) + (Math.Abs(o.X) / unit * weightX) + (o.X != 0 && o.Y != 0 ? 0.5 : 0))
                .ThenBy(o => o.X).ThenBy(o => o.Y).ToList();
        }
        else if (anyMask)
        {
            report.Notes.Add("No repeat was found in the floor's pattern: old shadows were brightened to the light round them, not painted over with clean floor.");
        }

        // clean texels by place, to find the one nearest a point
        var finder = new Finder(px, py, Enumerable.Range(0, n).Where(i => clean[cellOf[i]] && (!anyInPlace || items[owner[i]].InPlace)), gx0, gy0, gw / s, gh / s);

        // colours for floor points: each from clean floor a whole number of repeats away, in the light of its own place
        (float[][] Colour, bool[] Got) CopyTo(IReadOnlyList<double> xs, IReadOnlyList<double> ys, float[][]? own)
        {
            var m = xs.Count;
            var colour = new[] { new float[m], new float[m], new float[m] };
            var got = new bool[m];
            var cells = new int[m];
            var blocks = new SortedDictionary<long, List<int>>();
            for (var i = 0; i < m; i++)
            {
                cells[i] = grid.Cell(xs[i], ys[i]);
                var block = ((long)Math.Floor(xs[i] / 32) * 100003) + (long)Math.Floor(ys[i] / 32);
                if (!blocks.TryGetValue(block, out var members)) blocks[block] = members = new List<int>();
                members.Add(i);
            }

            var found = new int[m];
            foreach (var members in blocks.Values)
            {
                foreach (var need in new[] { 0.97, 0.6, 0.0 })
                {
                    var open = members.Where(i => !got[i]).ToList();
                    if (open.Count == 0) break;
                    foreach (var (ox, oy) in offsets)
                    {
                        var ok = 0;
                        foreach (var i in open)
                        {
                            found[i] = finder.Nearest(xs[i] + ox, ys[i] + oy, 0.55);
                            if (found[i] >= 0) ok++;
                        }

                        if (ok == 0 || ok < need * open.Count) continue;
                        var taken = 0;
                        foreach (var i in open)
                        {
                            var from = found[i];
                            if (from < 0) continue;
                            int fromCell = cellOf[from], toCell = cells[i];
                            if (!(Lum(lightSeen, fromCell) > 0.45f * Lum(lightAcross, toCell))) continue;    // not from somewhere much darker
                            colour[0][i] = pr[from] * Ratio(lightAcross[0][toCell], lightSeen[0][fromCell]);
                            colour[1][i] = pg[from] * Ratio(lightAcross[1][toCell], lightSeen[1][fromCell]);
                            colour[2][i] = pb[from] * Ratio(lightAcross[2][toCell], lightSeen[2][fromCell]);
                            got[i] = true;
                            taken++;
                        }

                        if (taken == 0) continue;
                        open = members.Where(i => !got[i]).ToList();
                        if (open.Count == 0) break;
                    }
                }
            }

            for (var i = 0; i < m; i++)
            {
                if (got[i]) continue;
                for (var k = 0; k < 3; k++)
                {
                    colour[k][i] = own == null
                        ? lightAcross[k][cells[i]]
                        : own[k][i] * Math.Max(0.5f, Math.Min(3.0f, lightAcross[k][cells[i]] / Math.Max(small[k][cells[i]], 1e-3f)));
                }
            }

            return (colour, got);
        }

        var result = new[] { pr.ToArray(), pg.ToArray(), pb.ToArray() };
        var changed = new bool[n];

        // ── old shadows out; floor laid where the source had none is painted whole for its place ──
        var shadowed = Enumerable.Range(0, n).Where(i => mask[cellOf[i]] && (items[owner[i]].InPlace || !anyInPlace)).ToList();
        var laid = anyInPlace ? Enumerable.Range(0, n).Where(i => !items[owner[i]].InPlace).ToList() : new List<int>();
        if (shadowed.Count > 0)
        {
            var own = new[] { shadowed.Select(i => pr[i]).ToArray(), shadowed.Select(i => pg[i]).ToArray(), shadowed.Select(i => pb[i]).ToArray() };
            var (colour, got) = CopyTo(shadowed.Select(i => px[i]).ToList(), shadowed.Select(i => py[i]).ToList(), own);
            var feather = Px(2.5);
            for (var t = 0; t < shadowed.Count; t++)
            {
                var i = shadowed[t];
                var weight = Math.Min(1f, grid.DepthInside(mask, cellOf[i], feather + 1) / feather);
                result[0][i] = (weight * colour[0][t]) + ((1 - weight) * pr[i]);
                result[1][i] = (weight * colour[1][t]) + ((1 - weight) * pg[i]);
                result[2][i] = (weight * colour[2][t]) + ((1 - weight) * pb[i]);
                changed[i] = true;
                if (got[t]) report.Copied++;
                else report.Brightened++;
            }

            report.Cleaned = shadowed.Count;
        }

        if (laid.Count > 0)
        {
            var (colour, _) = CopyTo(laid.Select(i => px[i]).ToList(), laid.Select(i => py[i]).ToList(), null);
            for (var t = 0; t < laid.Count; t++)
            {
                for (var k = 0; k < 3; k++) result[k][laid[t]] = colour[k][t];
                changed[laid[t]] = true;
            }
        }

        // ── the new furniture's shadows ──
        float[]? shade = null;
        if (options.PaintIn && fresh.Count > 0)
        {
            var cast = grid.Fill(Shadows(fresh, 34));
            var feet = grid.Dilate(grid.Fill(Feet(fresh, 1)), Px(2));
            var soft = grid.Blur(ToFloat(cast), Px(2.2));
            var rim = grid.Blur(ToFloat(feet), Px(3.0));
            shade = new float[gw * gh];
            for (var c = 0; c < shade.Length; c++) shade[c] = (float)((1 - (options.Shadow * soft[c])) * (1 - (options.Rim * rim[c])));
            for (var i = 0; i < n; i++)
            {
                var f = shade[cellOf[i]];
                if (f >= 0.985f) continue;
                for (var k = 0; k < 3; k++) result[k][i] *= f;
                changed[i] = true;
                report.Shaded++;
            }
        }

        // ── the pictures ──
        foreach (var item in items) item.Result = (byte[])item.Original.Clone();
        for (var i = 0; i < n; i++)
        {
            if (!changed[i]) continue;
            var item = items[owner[i]];
            for (var k = 0; k < 3; k++) item.Result![(spot[i] * 4) + k] = (byte)Math.Max(0, Math.Min(255, Math.Round(result[k][i])));
            item.Changed = true;
        }

        foreach (var item in items)
        {
            var now = item.Texture.Picture ?? BgdaWorldTex.Picture(item.Texture.Chunk, item.Texture.Texture, out _);
            var same = true;
            for (var i = 0; i < item.Has.Length && same; i++)
            {
                if (!item.Has[i]) continue;
                same = now[i * 4] == item.Result![i * 4] && now[(i * 4) + 1] == item.Result[(i * 4) + 1] && now[(i * 4) + 2] == item.Result[(i * 4) + 2];
            }

            if (same) continue;
            if (users.GetValueOrDefault(item.Texture) > 1)
            {
                var copy = area.Bring(item.Texture, item.Texture.Cell, true);
                users[item.Texture]--;
                area.Repaint(copy, item.Result!);
                area.Textures[item.Element] = copy;
                report.TexturesMadeOwn++;
            }
            else
            {
                area.Repaint(item.Texture, item.Result!);
            }

            report.TexturesPainted++;
        }

        // ── tiles of new floor where there never was any ──
        if (options.NewFloor && hole.Any(v => v))
        {
            var cleanTexels = new int[items.Count];
            for (var t = 0; t < n; t++)
            {
                if (clean[cellOf[t]]) cleanTexels[owner[t]]++;
            }

            var tile = Enumerable.Range(0, items.Count).Where(i => items[i].InPlace && IsPlainTile(items[i].Element, TrisOf(items[i].Element), floorZ))
                .OrderByDescending(i => cleanTexels[i]).Select(i => items[i]).FirstOrDefault();
            if (tile == null)
            {
                report.Notes.Add("The level had no floor under some of the pieces that are gone, and has no plain square floor piece to lay there: the gap is left.");
            }
            else
            {
                var side = Math.Round(tile.Element.Bounds[3] - tile.Element.Bounds[0]);
                var (twx, twy) = TexelWorld(TrisOf(tile.Element).Where(t => t.FlatAt(floorZ)).ToList(), tile.Width, tile.Height);
                var index = area.World.Elements.FindIndex(e => ReferenceEquals(e, tile.Element));
                var tilePrint = Print(tile.Element.Mesh);
                var wanted = new SortedSet<(int, int)>();
                for (var c = 0; c < hole.Length; c++)
                {
                    if (!hole[c]) continue;
                    var (x, y) = grid.Middle(c);
                    wanted.Add(((int)Math.Floor(x / side), (int)Math.Floor(y / side)));
                }

                foreach (var (ti, tj) in wanted)
                {
                    if (area.World.Elements.Any(e => e.Mesh.Length > 0 && Print(e.Mesh) == tilePrint && Math.Abs(e.Bounds[0] - (ti * side)) < 1 && Math.Abs(e.Bounds[1] - (tj * side)) < 1))
                    {
                        continue;
                    }

                    var xs = new List<double>();
                    var ys = new List<double>();
                    var at = new List<int>();
                    for (var i = 0; i < tile.Width * tile.Height; i++)
                    {
                        if (double.IsNaN(twx[i]) || !tile.Has[i]) continue;
                        xs.Add(twx[i] - tile.Element.Bounds[0] + (ti * side));
                        ys.Add(twy[i] - tile.Element.Bounds[1] + (tj * side));
                        at.Add(i);
                    }

                    var (colour, _) = CopyTo(xs, ys, null);
                    var picture = (byte[])tile.Original.Clone();
                    var painted = new bool[tile.Width * tile.Height];
                    for (var t = 0; t < at.Count; t++)
                    {
                        var f = shade == null ? 1f : shade[grid.Cell(xs[t], ys[t])];
                        for (var k = 0; k < 3; k++) picture[(at[t] * 4) + k] = (byte)Math.Max(0, Math.Min(255, Math.Round(colour[k][t] * f)));
                        painted[at[t]] = true;
                    }

                    SpreadOutwards(picture, painted, tile.Width, tile.Height);
                    var piece = area.Lift(new[] { index })[0];
                    piece.OwnTexture = true;
                    piece.OwnPicture = picture;
                    area.Place(new[] { piece }, (ti + 0.5) * side, (tj + 0.5) * side, floorZ - 0.5, 0, BgdaPieceCollision.None);
                    report.TilesAdded++;
                }
            }
        }

        return report;
    }

    private static float Ratio(float to, float from) => Math.Max(0.25f, Math.Min(2.5f, to / Math.Max(from, 1e-3f)));

    private static float Lum(float[][] image, int cell) => (image[0][cell] + image[1][cell] + image[2][cell]) / 3f;

    private static bool[] Or(bool[] a, bool[] b)
    {
        var r = new bool[a.Length];
        for (var i = 0; i < r.Length; i++) r[i] = a[i] || b[i];
        return r;
    }

    private static bool[] AndNot(bool[] a, bool[] b)
    {
        var r = new bool[a.Length];
        for (var i = 0; i < r.Length; i++) r[i] = a[i] && !b[i];
        return r;
    }

    private static float[] ToFloat(bool[] a)
    {
        var r = new float[a.Length];
        for (var i = 0; i < r.Length; i++) r[i] = a[i] ? 1f : 0f;
        return r;
    }

    // a plain square piece of floor: nothing but flat floor, its triangles filling its bounds
    private static bool IsPlainTile(BgdaWorldParts.Element e, List<Tri> triangles, double floorZ)
    {
        double w = e.Bounds[3] - e.Bounds[0], d = e.Bounds[4] - e.Bounds[1];
        if (Math.Abs(w - d) > 0.5 || w < 31 || w > 129 || Math.Abs(w - Math.Round(w)) > 0.26) return false;
        if (triangles.Any(t => !t.FlatAt(floorZ))) return false;
        return Math.Abs(triangles.Sum(t => t.Area) - (w * d)) < 0.02 * w * d;
    }

    // texels outside the tile's triangles take the nearest painted colour, so nothing odd is filtered in at the edge
    private static void SpreadOutwards(byte[] picture, bool[] painted, int width, int height)
    {
        var done = (bool[])painted.Clone();
        var queue = new Queue<int>(Enumerable.Range(0, done.Length).Where(i => done[i]));
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            int x = i % width, y = i / width;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                var j = (ny * width) + nx;
                if (done[j]) continue;
                done[j] = true;
                Buffer.BlockCopy(picture, i * 4, picture, j * 4, 3);
                queue.Enqueue(j);
            }
        }
    }

    // the floor a triangle's shadow sweeps along the light, with the triangle's own footprint
    private static (double, double)[] ShadowOf(Tri t, double floorZ, double cap, (double X, double Y) sun)
    {
        var points = new List<(double X, double Y)>(6);
        foreach (var (x, y, z) in new[] { (t.X0, t.Y0, t.Z0), (t.X1, t.Y1, t.Z1), (t.X2, t.Y2, t.Z2) })
        {
            var height = Math.Max(0, Math.Min(cap, z - floorZ));
            points.Add((x, y));
            points.Add((x + (height * sun.X), y + (height * sun.Y)));
        }

        return Hull(points);
    }

    private static (double, double)[] Hull(List<(double X, double Y)> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3) return sorted.Select(p => (p.X, p.Y)).ToArray();
        static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) => ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));
        var hull = new List<(double X, double Y)>();
        foreach (var p in sorted)
        {
            while (hull.Count >= 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }

        var lower = hull.Count + 1;
        for (var i = sorted.Count - 2; i >= 0; i--)
        {
            var p = sorted[i];
            while (hull.Count >= lower && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }

        hull.RemoveAt(hull.Count - 1);
        return hull.Select(p => (p.X, p.Y)).ToArray();
    }

    // where each texel of a picture lies on the floor (NaN: on no floor triangle)
    private static (double[] X, double[] Y) TexelWorld(List<Tri> flat, int width, int height)
    {
        var wx = new double[width * height];
        var wy = new double[width * height];
        Array.Fill(wx, double.NaN);
        Array.Fill(wy, double.NaN);
        foreach (var t in flat)
        {
            var den = ((t.V1 - t.V2) * (t.U0 - t.U2)) + ((t.U2 - t.U1) * (t.V0 - t.V2));
            if (Math.Abs(den) < 1e-9) continue;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(t.U0, Math.Min(t.U1, t.U2)) - 1)), x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(t.U0, Math.Max(t.U1, t.U2)) + 1));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(t.V0, Math.Min(t.V1, t.V2)) - 1)), y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(t.V0, Math.Max(t.V1, t.V2)) + 1));
            var slack = 0.75 / Math.Max(1.0, Math.Sqrt(Math.Abs(den)));      // texels a little outside are painted too: the game filters across the edge
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                double u = x + 0.5, v = y + 0.5;
                var a = (((t.V1 - t.V2) * (u - t.U2)) + ((t.U2 - t.U1) * (v - t.V2))) / den;
                var b = (((t.V2 - t.V0) * (u - t.U2)) + ((t.U0 - t.U2) * (v - t.V2))) / den;
                var c = 1 - a - b;
                if (a < -slack || b < -slack || c < -slack) continue;
                var i = (y * width) + x;
                if (!double.IsNaN(wx[i]) && !(a >= 0 && b >= 0 && c >= 0)) continue;
                wx[i] = (a * t.X0) + (b * t.X1) + (c * t.X2);
                wy[i] = (a * t.Y0) + (b * t.Y1) + (c * t.Y2);
            }
        }

        return (wx, wy);
    }

    // the clean texels, found by place
    private sealed class Finder
    {
        private const double Size = 0.6;
        private readonly IReadOnlyList<double> _x, _y;
        private readonly int[] _head, _next;
        private readonly int _columns, _rows;
        private readonly double _x0, _y0;

        public Finder(IReadOnlyList<double> x, IReadOnlyList<double> y, IEnumerable<int> members, double x0, double y0, double width, double height)
        {
            _x = x;
            _y = y;
            _x0 = x0;
            _y0 = y0;
            _columns = (int)(width / Size) + 2;
            _rows = (int)(height / Size) + 2;
            _head = new int[_columns * _rows];
            Array.Fill(_head, -1);
            _next = new int[x.Count];
            foreach (var i in members)
            {
                int cx = (int)((x[i] - x0) / Size), cy = (int)((y[i] - y0) / Size);
                if (cx < 0 || cy < 0 || cx >= _columns || cy >= _rows) continue;
                _next[i] = _head[(cy * _columns) + cx];
                _head[(cy * _columns) + cx] = i;
            }
        }

        public int Nearest(double x, double y, double within)
        {
            int cx = (int)Math.Floor((x - _x0) / Size), cy = (int)Math.Floor((y - _y0) / Size);
            var best = -1;
            var bestDistance = within * within;
            for (var j = cy - 1; j <= cy + 1; j++)
            {
                if (j < 0 || j >= _rows) continue;
                for (var i = cx - 1; i <= cx + 1; i++)
                {
                    if (i < 0 || i >= _columns) continue;
                    for (var k = _head[(j * _columns) + i]; k >= 0; k = _next[k])
                    {
                        double dx = _x[k] - x, dy = _y[k] - y, d = (dx * dx) + (dy * dy);
                        if (d > bestDistance) continue;
                        bestDistance = d;
                        best = k;
                    }
                }
            }

            return best;
        }
    }

    // a grid over the floor, and the picture work done on it
    private sealed class Grid
    {
        public readonly int W, H;
        private readonly double _s, _x0, _y0;

        public Grid(int w, int h, double s, double x0, double y0)
        {
            W = w;
            H = h;
            _s = s;
            _x0 = x0;
            _y0 = y0;
        }

        public int Cell(double x, double y)
        {
            int cx = Math.Max(0, Math.Min(W - 1, (int)((x - _x0) * _s))), cy = Math.Max(0, Math.Min(H - 1, (int)((y - _y0) * _s)));
            return (cy * W) + cx;
        }

        public (double X, double Y) Middle(int cell) => ((((cell % W) + 0.5) / _s) + _x0, (((cell / W) + 0.5) / _s) + _y0);

        /// <summary>The cells inside convex shapes given in world x, y, edges included.</summary>
        public bool[] Fill(IEnumerable<(double X, double Y)[]> shapes)
        {
            var mask = new bool[W * H];
            foreach (var shape in shapes)
            {
                if (shape.Length == 0) continue;
                var p = shape.Select(q => ((q.X - _x0) * _s, (q.Y - _y0) * _s)).ToArray();
                int y0 = Math.Max(0, (int)Math.Floor(p.Min(q => q.Item2))), y1 = Math.Min(H - 1, (int)Math.Floor(p.Max(q => q.Item2)));
                for (var y = y0; y <= y1; y++)
                {
                    double low = double.MaxValue, high = double.MinValue;
                    for (var k = 0; k < p.Length; k++)
                    {
                        var (ax, ay) = p[k];
                        var (bx, by) = p[(k + 1) % p.Length];

                        // the stretch of this edge that lies in the row of cells y .. y + 1
                        double t0 = 0, t1 = 1;
                        if (Math.Abs(by - ay) < 1e-12)
                        {
                            if (ay < y || ay > y + 1) continue;
                        }
                        else
                        {
                            double ta = (y - ay) / (by - ay), tb = (y + 1 - ay) / (by - ay);
                            t0 = Math.Max(0, Math.Min(ta, tb));
                            t1 = Math.Min(1, Math.Max(ta, tb));
                            if (t0 > t1) continue;
                        }

                        double xa = ax + (t0 * (bx - ax)), xb = ax + (t1 * (bx - ax));
                        low = Math.Min(low, Math.Min(xa, xb));
                        high = Math.Max(high, Math.Max(xa, xb));
                    }

                    if (low > high) continue;
                    int x0 = Math.Max(0, (int)Math.Floor(low)), x1 = Math.Min(W - 1, (int)Math.Floor(high));
                    for (var x = x0; x <= x1; x++) mask[(y * W) + x] = true;
                }
            }

            return mask;
        }

        // steps (left, right, up, down) to the nearest cell that is set, or with outsideCounts to the nearest that isn't
        private int[] Steps(bool[] mask, bool toUnset)
        {
            const int far = 1 << 28;
            var d = new int[W * H];
            for (var i = 0; i < d.Length; i++) d[i] = mask[i] != toUnset ? 0 : far;
            for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                var i = (y * W) + x;
                if (d[i] == 0) continue;
                var left = x > 0 ? d[i - 1] : toUnset ? 0 : far;
                var up = y > 0 ? d[i - W] : toUnset ? 0 : far;
                d[i] = Math.Min(d[i], Math.Min(left, up) + 1);
            }

            for (var y = H - 1; y >= 0; y--)
            for (var x = W - 1; x >= 0; x--)
            {
                var i = (y * W) + x;
                if (d[i] == 0) continue;
                var right = x < W - 1 ? d[i + 1] : toUnset ? 0 : far;
                var down = y < H - 1 ? d[i + W] : toUnset ? 0 : far;
                d[i] = Math.Min(d[i], Math.Min(right, down) + 1);
            }

            return d;
        }

        public bool[] Dilate(bool[] mask, int steps)
        {
            var d = Steps(mask, false);
            var r = new bool[d.Length];
            for (var i = 0; i < r.Length; i++) r[i] = d[i] <= steps;
            return r;
        }

        public bool[] Erode(bool[] mask, int steps)
        {
            var d = Steps(mask, true);
            var r = new bool[d.Length];
            for (var i = 0; i < r.Length; i++) r[i] = d[i] > steps;
            return r;
        }

        /// <summary>The seed grown through the cells allowed, as far as it reaches.</summary>
        public bool[] Spread(bool[] seed, bool[] allowed)
        {
            var r = (bool[])seed.Clone();
            var queue = new Queue<int>(Enumerable.Range(0, r.Length).Where(i => r[i]));
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                int x = i % W, y = i / W;
                if (x > 0) Try(i - 1);
                if (x < W - 1) Try(i + 1);
                if (y > 0) Try(i - W);
                if (y < H - 1) Try(i + W);
            }

            return r;

            void Try(int j)
            {
                if (r[j] || !allowed[j]) return;
                r[j] = true;
                queue.Enqueue(j);
            }
        }

        /// <summary>How far a cell inside a mask is from the mask's edge, in cells, up to a limit.</summary>
        public float DepthInside(bool[] mask, int cell, int limit)
        {
            if (!mask[cell]) return 0;
            int cx = cell % W, cy = cell / W;
            var best = (double)limit * limit;
            for (var y = cy - limit; y <= cy + limit; y++)
            for (var x = cx - limit; x <= cx + limit; x++)
            {
                if (x >= 0 && y >= 0 && x < W && y < H && mask[(y * W) + x]) continue;
                double d = ((x - cx) * (x - cx)) + ((y - cy) * (y - cy));
                if (d < best) best = d;
            }

            return (float)Math.Sqrt(best);
        }

        /// <summary>A Gaussian blur (reflecting at the edges).</summary>
        public float[] Blur(float[] image, double sigma)
        {
            var radius = (int)((4 * sigma) + 0.5);
            var kernel = new float[(2 * radius) + 1];
            double sum = 0;
            for (var k = -radius; k <= radius; k++) sum += kernel[k + radius] = (float)Math.Exp(-0.5 * k * k / (sigma * sigma));
            for (var k = 0; k < kernel.Length; k++) kernel[k] = (float)(kernel[k] / sum);
            var across = new float[W * H];
            var line = new float[Math.Max(W, H) + (2 * radius)];
            for (var y = 0; y < H; y++)
            {
                for (var x = -radius; x < W + radius; x++) line[x + radius] = image[(y * W) + Reflect(x, W)];
                for (var x = 0; x < W; x++)
                {
                    float v = 0;
                    for (var k = 0; k < kernel.Length; k++) v += kernel[k] * line[x + k];
                    across[(y * W) + x] = v;
                }
            }

            var result = new float[W * H];
            for (var x = 0; x < W; x++)
            {
                for (var y = -radius; y < H + radius; y++) line[y + radius] = across[(Reflect(y, H) * W) + x];
                for (var y = 0; y < H; y++)
                {
                    float v = 0;
                    for (var k = 0; k < kernel.Length; k++) v += kernel[k] * line[y + k];
                    result[(y * W) + x] = v;
                }
            }

            return result;
        }

        private static int Reflect(int i, int n)
        {
            while (i < 0 || i >= n) i = i < 0 ? -i - 1 : (2 * n) - i - 1;
            return i;
        }

        /// <summary>A blur that only counts the cells allowed: the blurred picture, and how much each cell had to go on.</summary>
        public float[][] Blur(float[][] image, bool[] valid, double sigma, out float[] weight)
        {
            var v = ToFloat(valid);
            weight = Blur(v, sigma);
            var result = new float[3][];
            for (var k = 0; k < 3; k++)
            {
                var masked = new float[W * H];
                for (var i = 0; i < masked.Length; i++) masked[i] = valid[i] ? image[k][i] : 0f;
                result[k] = Blur(masked, sigma);
                for (var i = 0; i < masked.Length; i++) result[k][i] /= Math.Max(weight[i], 1e-6f);
            }

            return result;
        }

        /// <summary>
        /// Fills the unknown cells of the domain so the values run smoothly between the known ones, nothing flowing
        /// through cells outside the domain (light doesn't leak through a wall). Coarse to fine.
        /// </summary>
        public float[][] Membrane(float[][] value, bool[] known, bool[] domain)
        {
            var levels = new List<(float[][] V, bool[] K, bool[] D, int W, int H)> { (value, known, domain, W, H) };
            while (Math.Min(levels[^1].W, levels[^1].H) > 40)
            {
                var (v, k, d, w, h) = levels[^1];
                int w2 = w / 2, h2 = h / 2;
                var nv = new[] { new float[w2 * h2], new float[w2 * h2], new float[w2 * h2] };
                var nk = new bool[w2 * h2];
                var nd = new bool[w2 * h2];
                for (var y = 0; y < h2; y++)
                for (var x = 0; x < w2; x++)
                {
                    var cnt = 0;
                    var any = false;
                    float s0 = 0, s1 = 0, s2 = 0;
                    for (var dy = 0; dy < 2; dy++)
                    for (var dx = 0; dx < 2; dx++)
                    {
                        var i = (((y * 2) + dy) * w) + (x * 2) + dx;
                        any |= d[i];
                        if (!k[i]) continue;
                        cnt++;
                        s0 += v[0][i];
                        s1 += v[1][i];
                        s2 += v[2][i];
                    }

                    var j = (y * w2) + x;
                    nk[j] = cnt > 0;
                    nd[j] = any || cnt > 0;
                    nv[0][j] = s0 / Math.Max(cnt, 1);
                    nv[1][j] = s1 / Math.Max(cnt, 1);
                    nv[2][j] = s2 / Math.Max(cnt, 1);
                }

                levels.Add((nv, nk, nd, w2, h2));
            }

            float[][] current;
            {
                var (v, k, d, w, h) = levels[^1];
                current = new[] { (float[])v[0].Clone(), (float[])v[1].Clone(), (float[])v[2].Clone() };
                var knownCount = k.Count(x => x);
                for (var c = 0; c < 3; c++)
                {
                    double sum = 0;
                    for (var i = 0; i < k.Length; i++)
                    {
                        if (k[i]) sum += v[c][i];
                    }

                    var mean = knownCount == 0 ? 0f : (float)(sum / knownCount);
                    for (var i = 0; i < k.Length; i++)
                    {
                        if (!k[i]) current[c][i] = mean;
                    }
                }

                Relax(current, k, d, w, h, 400);
            }

            for (var level = levels.Count - 2; level >= 0; level--)
            {
                var (v, k, d, w, h) = levels[level];
                var (_, _, _, w2, h2) = levels[level + 1];
                var finer = new[] { new float[w * h], new float[w * h], new float[w * h] };
                for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var i = (y * w) + x;
                    var j = (Math.Min(y / 2, h2 - 1) * w2) + Math.Min(x / 2, w2 - 1);
                    for (var c = 0; c < 3; c++) finer[c][i] = k[i] ? v[c][i] : current[c][j];
                }

                current = finer;
                Relax(current, k, d, w, h, 80);
            }

            return current;
        }

        private static void Relax(float[][] current, bool[] known, bool[] domain, int w, int h, int rounds)
        {
            var free = Enumerable.Range(0, known.Length).Where(i => domain[i] && !known[i]).ToArray();
            if (free.Length == 0) return;
            var next = new float[free.Length];
            for (var round = 0; round < rounds; round++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var a = current[c];
                    for (var f = 0; f < free.Length; f++)
                    {
                        var i = free[f];
                        int x = i % w, y = i / w, cnt = 0;
                        float sum = 0;
                        if (y > 0 && domain[i - w])
                        {
                            sum += a[i - w];
                            cnt++;
                        }

                        if (y < h - 1 && domain[i + w])
                        {
                            sum += a[i + w];
                            cnt++;
                        }

                        if (x > 0 && domain[i - 1])
                        {
                            sum += a[i - 1];
                            cnt++;
                        }

                        if (x < w - 1 && domain[i + 1])
                        {
                            sum += a[i + 1];
                            cnt++;
                        }

                        next[f] = cnt > 0 ? sum / cnt : a[i];
                    }

                    for (var f = 0; f < free.Length; f++) a[free[f]] = next[f];
                }
            }
        }

        /// <summary>
        /// The floor pattern's repeat along x or y in world units (0: none found), and how well the floor matches
        /// itself that far along (1 would be exactly).
        /// </summary>
        public (double Period, double Match) Repeat(float[][] image, bool[] valid, bool alongX)
        {
            var smooth = Blur(image, valid, 6.0, out _);
            var detail = new float[W * H];
            for (var i = 0; i < detail.Length; i++) detail[i] = valid[i] ? Lum(image, i) - Lum(smooth, i) : 0f;
            int first = Math.Max(4, (int)Math.Round(24 * _s)), last = Math.Min((alongX ? W : H) / 3, (int)Math.Round(160 * _s));
            if (last <= first + 2) return (0, 0);
            var match = new double[last + 2];
            var step = alongX ? 1 : W;
            for (var lag = first - 1; lag <= last + 1; lag++)
            {
                double sum = 0, a2 = 0, b2 = 0;
                int xEnd = alongX ? W - lag : W, yEnd = alongX ? H : H - lag;
                for (var y = 0; y < yEnd; y++)
                for (var x = 0; x < xEnd; x++)
                {
                    var i = (y * W) + x;
                    var j = i + (lag * step);
                    if (!valid[i] || !valid[j]) continue;
                    sum += detail[i] * detail[j];
                    a2 += detail[i] * detail[i];
                    b2 += detail[j] * detail[j];
                }

                match[lag] = a2 > 0 && b2 > 0 ? sum / Math.Sqrt(a2 * b2) : 0;
            }

            var best = 0.0;
            for (var lag = first; lag <= last; lag++) best = Math.Max(best, match[lag]);
            if (best < 0.2) return (0, best);
            for (var lag = first; lag <= last; lag++)
            {
                if (match[lag] < 0.8 * best || match[lag] < match[lag - 1] || match[lag] < match[lag + 1]) continue;
                var period = lag / _s;
                var round = Math.Round(period / 8) * 8;                  // levels are built on a grid of eights
                if (round > 0 && Math.Abs(round - period) <= 1.5) period = round;
                return (period, match[lag]);
            }

            return (0, best);
        }
    }
}
