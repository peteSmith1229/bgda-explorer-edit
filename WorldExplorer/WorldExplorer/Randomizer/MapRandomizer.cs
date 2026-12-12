// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/MapRandomizer.cs
//
// The Fellowship map randomizer (a port of the prototypes' rando.py and rando2.py; the Python
// prototypes 4-8 were played through on PCSX2 and a PS2, Acts 1-4).
//
// The level's lock-and-key logic is read from its own data and played through (LevelLogic):
// sphere 0 is the floor a hero reaches from the arrival point, each later sphere the floor
// that the doors opened in the sphere before add. Everything that moves stays in its sphere,
// so every story step still comes in its original order:
// - quest props (the bottle, the medallion...) trade places with a container in their own
//   sphere, at least QuestMin from home and from the arrival point, never into a secret room;
// - containers, chests and gold trade places within their sphere;
// - urns (pushed onto their floor plates) start somewhere new on the flat open floor joined
//   to their plate, with room all round to push them;
// - monster groups move to new open floor in their sphere; plain monsters trade classes
//   within it (no new classes: the level's memory budget doesn't change).
// What stays: geometry, doors, exits, arrival points, lights, NPCs, bosses and boss arenas
// (noSaveZone triggers), save crystals and levers (they stand on a base that is level
// geometry), triggers, counters, monsters that wait for a cutscene or carry a boss's flag,
// and anything the play-through never reaches. objects.ob is patched in place (position,
// facing, class name only), so the save's per-level state and the callName table hold.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldExplorer.Randomizer;

public static class Rando
{
    public const double QuestMin = 800.0;
    public const double LeverMin = 600.0;
    public const double LeverGap = 200.0;
    public const int LeverClear = 4;
    public const int Big = 1500;
    public const double GroupLink = 160.0;
    public const double GroupGap = 320.0;
    public const double KeepOff = 96.0;
    public const double StartOff = 480.0;
    public const int MonClear = 3;
    public const int AnchorClear = 7;
    public const int ChestClear = 4;
    public const int UrnClear = 9;
    public const int UrnPath = 5;
    public const double UrnFlat = 2.0;
    public const double UrnPlate = 150.0;
    public const double UrnGap = 120.0;
    public const double UrnMin = 300.0;
    public const double ArenaPad = 48.0;
    public const double BossOff = 480.0;

    public static readonly HashSet<string> Breakable = new()
    {
        "Barrel", "PotA1", "PotA2", "PotB1", "PotB2", "PotC", "Crate", "PowderKeg", "PowderKegSnow", "Stonejar",
        "Stonejar2", "IceBarrel", "IceCrate", "SnowBarrel", "SnowCrate", "OnyxBarrel", "OnyxCrateSmall",
        "OnyxCrateLarge", "OnyxPotA", "OnyxPotB", "OnyxPotC", "OnyxPotD", "HRBarrel", "HRCratea", "HRCrateb",
        "UrnGold", "UrnSilver", "UrnBronze", "WickBasketB", "OnyxPalletEmpty", "OnyxPalletLeaned"
    };

    public static readonly HashSet<string> Chests = new() { "Chest", "Chest2", "Chest3", "OnyxChest", "IceChestLarge" };
    public static readonly HashSet<string> Loot = new() { "Gold", "ItemProp" };

    public static readonly HashSet<string> Monsters = new()
    {
        "GiantRat", "Kobold", "KoboldShaman", "SmallSpider", "Spider", "Gnoll", "Zombie", "Skeleton", "Gargoyle",
        "Lizardman", "DrowMale", "DrowFemale", "DrowRider", "Minotaur", "Wolf", "Yeti", "Slime", "GasSpore",
        "GhostMale", "Bulette", "Ogre", "BugBear", "Thief", "DisplacerBeast", "Umberhulk", "FrostGiant", "Wisp",
        "GelCube", "FireElemental", "BrassGolem", "BronzeGolem", "SteelGolem", "BlackSteelGolem", "OnyxGolem"
    };

    public static readonly HashSet<string> Doors = new() { "DoorSwing", "DoorSecret", "RollDoor", "VineDoor", "ForceField" };
    public static readonly HashSet<string> Urns = new() { "UrnGold", "UrnSilver", "UrnBronze" };
    public static readonly string[] FixedMonProps = { "wait", "caged", "dead" };

    public static readonly HashSet<string> Designed = new()
        { "SaveCrystal", "Lever", "PushTrigger", "Player1", "Chest", "FloorSwitch", "UserParamProp", "ItemProp", "Gold" };

    public static readonly HashSet<string> Bosses = new() { "Beholder", "Sessth", "Lilivarra", "Karne", "Eldrith", "Dragon", "Kolgrim", "Orb" };

    public static bool IsContainer(string n) => Breakable.Contains(n) || Chests.Contains(n) || Loot.Contains(n);

    /// <summary>A pick-up that sets a quest flag or calls a quest function (the wine bottle, the medallion, gears...).</summary>
    public static bool IsQuestProp(LevelObject o) =>
        o.Name == "UserParamProp" && o.Get("action").Any(a => a.StartsWith('#') || a.StartsWith('%'));

    /// <summary>Monsters within link of each other, as groups (each group's members in order, groups by first member).</summary>
    public static List<List<int>> Groups(IReadOnlyList<(double X, double Y)> pts, double link)
    {
        var n = pts.Count;
        var parent = Enumerable.Range(0, n).ToArray();
        int F(int a)
        {
            while (parent[a] != a)
            {
                parent[a] = parent[parent[a]];
                a = parent[a];
            }

            return a;
        }

        for (var a = 0; a < n; a++)
        for (var b = a + 1; b < n; b++)
            if (PyMath.Dist(pts[a].X, pts[a].Y, pts[b].X, pts[b].Y) <= link)
                parent[F(a)] = F(b);
        var g = new OrderedMap<int, List<int>>();
        for (var a = 0; a < n; a++)
        {
            var root = F(a);
            if (!g.TryGetValue(root, out var list)) g[root] = list = new List<int>();
            list.Add(a);
        }

        return g.Values.ToList();
    }

    /// <summary>A seed from text: a whole number as it is, anything else by its MD5 (rando.seed_number).</summary>
    public static ulong SeedNumber(string text)
    {
        var t = text.Trim().Replace("_", "");
        if (t.Length > 0 && long.TryParse(t, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var v))
            return (ulong)Math.Abs(v);
        var md5 = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return ((ulong)md5[0] << 24) | ((ulong)md5[1] << 16) | ((ulong)md5[2] << 8) | md5[3];
    }

    /// <summary>The seed a level is randomized with: the run's seed and the level's name together.</summary>
    public static ulong LevelSeed(string seed, string level) => SeedNumber($"{seed}:{level.ToLowerInvariant()}");
}

/// <summary>The stock level, its play-through, and the floor things may be put on (rando2.World).</summary>
public sealed class LevelWorld
{
    public Level L { get; }
    public LevelLogic G { get; }
    public PlayResult P { get; }
    public Grid<short> Sp => P.Sphere;
    public Grid<bool> Secret => P.Secret;
    public Grid<double> S => P.S;
    public int X0 => P.X0;
    public int Y0 => P.Y0;
    public List<LevelObject> Objs => L.Objs;
    public List<(double X1, double Y1, double X2, double Y2)> Arenas { get; } = new();
    public Grid<bool> ArenaCells { get; }
    public List<(double X, double Y)> BossPositions { get; }
    public Grid<bool> Floor { get; }
    public Grid<double> Clear { get; }
    public OrderedMap<int, string> FixedWhy { get; }

    private readonly Dictionary<int, Grid<bool>> _push = new();

    public LevelWorld(byte[] gob)
    {
        L = new Level(gob);
        G = new LevelLogic(L);
        P = G.Play();
        var lab = P.Lab;
        int w = Sp.W, h = Sp.H;
        var nLab = lab.Length == 0 ? 0 : lab.Max() + 1;
        var sizes = new int[Math.Max(1, nLab)];
        foreach (var c in lab)
            if (c >= 0)
                sizes[c]++;
        // floor the designers meant heroes to walk: walk areas that hold at least one stock monster, container,
        // crystal, lever or exit (a long jump can reach ledges nobody would think to try)
        var used = new HashSet<int>();
        foreach (var o in Objs)
        {
            if (!(Rando.Designed.Contains(o.Name) || Rando.Monsters.Contains(o.Name) || Rando.Breakable.Contains(o.Name) || Rando.Chests.Contains(o.Name)))
                continue;
            var (cx, cy) = Cell(o.X, o.Y);
            foreach (var (yy, xx) in Sp.Window(Math.Max(0, cy - 3), cy + 4, Math.Max(0, cx - 3), cx + 4))
            {
                var v = lab[(yy * w) + xx];
                if (v >= 0) used.Add(v);
            }
        }

        // boss arenas: the game's own noSaveZone triggers mark them (Crypt 2's orb room, Bthrone, Icecave 3's dragon).
        // The orb summons monsters every round, and with too many bodies about the game glitches, so nothing in an
        // arena moves and nothing moves into one
        foreach (var o in Objs)
        {
            if (o.Name != "Trigger" || (o.First("t") ?? "") != "noSaveZone") continue;
            double x = o.X, y = o.Y, ww = PyMath.ParseFloat(o.Get("w")[0]), hh = PyMath.ParseFloat(o.Get("h")[0]);
            Arenas.Add((Math.Min(x, x + ww), Math.Min(y - hh, y), Math.Max(x, x + ww), Math.Max(y - hh, y)));
        }

        ArenaCells = new Grid<bool>(w, h);
        foreach (var (x1, y1, x2, y2) in Arenas)
        {
            var c1 = Cell(x1 - Rando.ArenaPad, y1 - Rando.ArenaPad);
            var c2 = Cell(x2 + Rando.ArenaPad, y2 + Rando.ArenaPad);
            foreach (var (yy, xx) in ArenaCells.Window(Math.Max(0, c1.Y), Math.Max(0, c2.Y + 1), Math.Max(0, c1.X), Math.Max(0, c2.X + 1)))
                ArenaCells[yy, xx] = true;
        }

        BossPositions = Objs.Where(o => Rando.Bosses.Contains(o.Name) && !InArena(o.X, o.Y)).Select(o => (o.X, o.Y)).ToList();
        Floor = new Grid<bool>(w, h);
        for (var i = 0; i < Floor.A.Length; i++)
        {
            var c = lab[i];
            Floor.A[i] = Sp.A[i] >= 0 && !Secret.A[i] && c >= 0 && sizes[c] >= Rando.Big && used.Contains(c) && !ArenaCells.A[i];
        }

        Clear = Reach.Clearance(Floor);
        FixedWhy = ReadFixed();
    }

    public (int X, int Y) Cell(double x, double y) => (PyMath.Cell(x, X0), PyMath.Cell(y, Y0));

    public (double X, double Y) WorldXY(int cx, int cy) => (X0 + (cx * 4) + 2.0, Y0 + (cy * 4) + 2.0);

    public bool InArena(double x, double y, double pad = 0.0) =>
        Arenas.Any(a => a.X1 - pad <= x && x <= a.X2 + pad && a.Y1 - pad <= y && y <= a.Y2 + pad);

    /// <summary>The sphere a spot is in (or the lowest within r cells; -1 if none).</summary>
    public int SphereOf(double x, double y, int r = 8)
    {
        var (cx, cy) = Cell(x, y);
        if (cy >= 0 && cy < Sp.H && cx >= 0 && cx < Sp.W && Sp[cy, cx] >= 0) return Sp[cy, cx];
        var best = int.MaxValue;
        foreach (var (yy, xx) in Sp.Window(Math.Max(0, cy - r), cy + r + 1, Math.Max(0, cx - r), cx + r + 1))
        {
            var v = Sp[yy, xx];
            if (v >= 0 && v < best) best = v;
        }

        return best == int.MaxValue ? -1 : best;
    }

    public bool Ok(int x, int y, int clear, int k) =>
        y >= 0 && y < Sp.H && x >= 0 && x < Sp.W && Floor[y, x] && Sp[y, x] == k && Clear[y, x] >= clear;

    /// <summary>{object index: why it stays} for every object that could otherwise move.</summary>
    private OrderedMap<int, string> ReadFixed()
    {
        var why = new OrderedMap<int, string>();
        var objs = Objs;
        // cutscene cast members that take an existing object
        foreach (var (cut, cast) in G.Cuts.Items)
        foreach (var c in cast)
        {
            if (!c.Existing) continue;
            for (var i = 0; i < objs.Count; i++)
                if (Math.Abs(objs[i].X - c.X) <= 12 && Math.Abs(objs[i].Y - c.Y) <= 12)
                    why[i] = $"in cutscene {cut}";
        }

        var scripts = new Dictionary<string, int>();
        foreach (var o in objs)
        {
            var ds = o.First("deathScript");
            if (ds != null) scripts[ds] = (scripts.TryGetValue(ds, out var n) ? n : 0) + 1;
        }

        var flagScripts = new HashSet<string>(G.Funcs.Items.Where(kv => kv.Value.Any).Select(kv => kv.Key));
        var bossObjs = objs.Where(b => Rando.Bosses.Contains(b.Name)).ToList();
        for (var i = 0; i < objs.Count; i++)
        {
            var o = objs[i];
            if (Rando.Monsters.Contains(o.Name) || Rando.Bosses.Contains(o.Name))
            {
                foreach (var k in Rando.FixedMonProps)
                    if (o.Has(k))
                        why.SetDefault(i, $"{k}=");
                if (Rando.Bosses.Contains(o.Name)) why.SetDefault(i, "boss");
                var ds = o.First("deathScript");
                if (!string.IsNullOrEmpty(ds) && flagScripts.Contains(ds) && scripts[ds] < 3) why.SetDefault(i, $"deathScript {ds}");
            }

            if (o.Name == "Lever") why.SetDefault(i, "lever (its base is level geometry)");
            if (InArena(o.X, o.Y)) why.SetDefault(i, "in a boss arena");
            // a quest prop beside a boss is that boss's reward (Mine 3's horn and key by Ilivarra, Kolgrim's flask):
            // moved elsewhere, it could be picked up before the fight
            if (Rando.IsQuestProp(o) && bossObjs.Any(b => PyMath.Dist(o.X, o.Y, b.X, b.Y) < Rando.BossOff))
                why.SetDefault(i, "next to a boss (its reward)");
            if (Rando.Urns.Contains(o.Name) && PlateOf(i) == null) why.SetDefault(i, "urn with no plate");
            if ((Rando.Monsters.Contains(o.Name) || Rando.IsContainer(o.Name) || Rando.IsQuestProp(o) || o.Name == "Lever") &&
                SphereOf(o.X, o.Y) < 0)
                why.SetDefault(i, "never reached in this level");
        }

        return why;
    }

    public bool Movable(int i, params string[] kinds)
    {
        var o = Objs[i];
        if (FixedWhy.ContainsKey(i)) return false;
        var n = o.Name;
        return (kinds.Contains("lever") && n == "Lever") || (kinds.Contains("quest") && Rando.IsQuestProp(o)) ||
               (kinds.Contains("urn") && Rando.Urns.Contains(n)) ||
               (kinds.Contains("container") && Rando.IsContainer(n) && !Rando.Urns.Contains(n)) ||
               (kinds.Contains("monster") && Rando.Monsters.Contains(n));
    }

    /// <summary>The FloorSwitch whose keyObject is this object's callName.</summary>
    public int? PlateOf(int i)
    {
        var names = Objs[i].Get("callName");
        for (var j = 0; j < Objs.Count; j++)
        {
            var o = Objs[j];
            if (o.Name == "FloorSwitch" && o.Get("keyObject").Any(names.Contains)) return j;
        }

        return null;
    }

    /// <summary>Flat open floor (level with the plate, UrnPath cells clear) joined to the plate: an urn anywhere in it can be pushed home.</summary>
    public Grid<bool> PushArea(int plate)
    {
        if (_push.TryGetValue(plate, out var cached)) return cached;
        var o = Objs[plate];
        var (cx, cy) = Cell(o.X, o.Y);
        var vals = new List<double>();
        foreach (var (yy, xx) in S.Window(cy - 4, cy + 5, cx - 4, cx + 5))
            if (!double.IsNaN(S[yy, xx]))
                vals.Add(S[yy, xx]);
        var h0 = Median(vals);
        var ok = new Grid<bool>(S.W, S.H);
        for (var i = 0; i < ok.A.Length; i++)
        {
            var s = double.IsNaN(S.A[i]) ? 1e9 : S.A[i];
            ok.A[i] = Floor.A[i] && Clear.A[i] >= Rando.UrnPath && Math.Abs(s - h0) <= Rando.UrnFlat;
        }

        var seen = new Grid<bool>(S.W, S.H);
        (int X, int Y)? start = null;
        for (var r = 0; r < 24 && start == null; r++)
        {
            foreach (var (yy, xx) in ok.Window(cy - r, cy + r + 1, cx - r, cx + r + 1))
                if (ok[yy, xx])
                {
                    var (ya, _) = PyMath.Slice(cy - r, cy + r + 1, ok.H);
                    var (xa, _) = PyMath.Slice(cx - r, cx + r + 1, ok.W);
                    // numpy's nonzero gives the window's own row and column; the prototype adds them to cx - r, cy - r
                    start = (cx - r + (xx - xa), cy - r + (yy - ya));
                    break;
                }
        }

        if (start is { } st)
        {
            var q = new Queue<(int X, int Y)>();
            q.Enqueue(st);
            seen.A[(PyMath.Index(st.Y, seen.H) * seen.W) + PyMath.Index(st.X, seen.W)] = true;
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue();
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    var j = (PyMath.Index(ny, ok.H) * ok.W) + PyMath.Index(nx, ok.W);
                    if (ok.A[j] && !seen.A[j])
                    {
                        seen.A[j] = true;
                        q.Enqueue((nx, ny));
                    }
                }
            }
        }

        _push[plate] = seen;
        return seen;
    }

    /// <summary>numpy's median of the values (NaN if none).</summary>
    private static double Median(List<double> v)
    {
        if (v.Count == 0) return double.NaN;
        var s = v.OrderBy(x => x).ToList();
        var n = s.Count;
        return n % 2 == 1 ? s[n / 2] : (s[(n / 2) - 1] + s[n / 2]) / 2.0;
    }

    /// <summary>The facing that turns a chest or lever to the open side round a spot (65536 a turn, snapped to 45 degrees).</summary>
    public int OpenSide(double px, double py, int r = 16)
    {
        var (cx, cy) = Cell(px, py);
        double vx = 0.0, vy = 0.0;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            if ((dx == 0 && dy == 0) || (dx * dx) + (dy * dy) > r * r) continue;
            int yy = cy + dy, xx = cx + dx;
            if (!(yy >= 0 && yy < S.H && xx >= 0 && xx < S.W) || double.IsNaN(S[yy, xx]))
            {
                var d = PyMath.Hypot(dx, dy);
                vx -= dx / d / d;
                vy -= dy / d / d;
            }
        }

        var a = Math.Atan2(vy, vx);
        var f = (int)Math.Round(a / (Math.PI / 4), MidpointRounding.ToEven) * 8192;
        return PyMath.Mod(f + 32768, 65536) - 32768;
    }

    /// <summary>A spot is roomy enough if a standable cell with that clearance is within 6 cells of it.</summary>
    public bool NearClear(double px, double py, int clear)
    {
        var (cx, cy) = Cell(px, py);
        foreach (var (yy, xx) in Clear.Window(Math.Max(0, cy - 6), cy + 7, Math.Max(0, cx - 6), cx + 7))
            if (Clear[yy, xx] >= clear && !Secret[yy, xx])
                return true;
        return false;
    }
}

/// <summary>One level randomized: the new GOB, what changed, and the spoiler log.</summary>
public sealed class RandomizedLevel
{
    public byte[] Gob { get; init; } = Array.Empty<byte>();
    public OrderedMap<int, ObjectChange> Changes { get; init; } = new();
    public List<string> Log { get; init; } = new();
}

public static class MapRandomizer
{
    private static readonly string[] Kinds = { "lever", "quest", "container", "monster", "urn" };

    public static RandomizedLevel Randomize(byte[] gob, ulong seed, LevelWorld? world = null)
    {
        var rng = new PyRandom(seed);
        var W = world ?? new LevelWorld(gob);
        var L = W.L;
        var objs = W.Objs;
        var log = new List<string>();
        void Say(string s) => log.Add(s);
        var nsp = W.Sp.A.Length == 0 ? 0 : W.Sp.A.Max() + 1;
        Say($"Level {L.Lump}, seed {seed}: {objs.Count} objects, {nsp} spheres " +
            $"({string.Join(", ", Enumerable.Range(0, nsp).Select(k => W.Sp.A.Count(v => v == k)))} cells), " +
            $"{W.Secret.A.Count(v => v)} cells in secret rooms");
        foreach (var line in W.P.Log) Say("  stock " + line);
        var changes = new OrderedMap<int, ObjectChange>();
        var fixedGameplay = objs.Where(o => Rando.Doors.Contains(o.Name) ||
                                            o.Name is "PushTrigger" or "SaveCrystal" or "Teleporter" or "FloorSwitch" or "Counter" or "PokeReflector" or "CryptPall" ||
                                            o.Has("dialogName") || o.Has("dialogScript"))
            .Select(o => (o.X, o.Y)).ToList();
        var starts = L.Starts.Select(o => (o.X, o.Y)).ToList();
        var osph = new int[objs.Count];
        for (var i = 0; i < objs.Count; i++) osph[i] = W.SphereOf(objs[i].X, objs[i].Y);
        double Dist((double X, double Y) a, (double X, double Y) b) => PyMath.Dist(a.X, a.Y, b.X, b.Y);

        // ---- containers, loot and quest props: trade places within their sphere ----
        var movers = Enumerable.Range(0, objs.Count).Where(i => W.Movable(i, "container", "quest")).ToList();
        var bySphere = new SortedDictionary<int, List<int>>();
        foreach (var i in movers)
        {
            if (!bySphere.TryGetValue(osph[i], out var l)) bySphere[osph[i]] = l = new List<int>();
            l.Add(i);
        }

        foreach (var (k, group) in bySphere)
        {
            var spots = group.Select(i => (X: objs[i].X, Y: objs[i].Y, Z: objs[i].Z, F: objs[i].Facing)).ToList();
            var order = Enumerable.Range(0, spots.Count).ToList();
            rng.Shuffle(order);
            var taken = new OrderedMap<int, int>();
            int? Take(int i, Func<(double X, double Y, double Z, int F), bool> cond)
            {
                foreach (var j in order)
                    if (!taken.Values.Contains(j) && cond(spots[j]))
                    {
                        taken[i] = j;
                        return j;
                    }

                return null;
            }

            var quest = group.Where(i => Rando.IsQuestProp(objs[i])).ToList();
            var chests = group.Where(i => Rando.Chests.Contains(objs[i].Name)).ToList();
            var rest = group.Where(i => !quest.Contains(i) && !chests.Contains(i)).ToList();
            foreach (var i in quest)
            {
                var home = (objs[i].X, objs[i].Y);
                var arrival = (L.Arrival.X, L.Arrival.Y);
                bool Good((double X, double Y, double Z, int F) p, double dmin)
                {
                    var (cx, cy) = W.Cell(p.X, p.Y);
                    return Dist((p.X, p.Y), home) >= dmin && Dist((p.X, p.Y), arrival) >= dmin &&
                           cy >= 0 && cy < W.Sp.H && cx >= 0 && cx < W.Sp.W && W.Sp[cy, cx] == k && !W.Secret[cy, cx];
                }

                var j = Take(i, p => Good(p, Rando.QuestMin)) ?? Take(i, p => Good(p, 400)) ?? Take(i, p => Good(p, 0));
                if (j == null) throw new InvalidOperationException($"no spot for quest prop #{i}");
            }

            foreach (var i in chests)
                if (Take(i, p => W.NearClear(p.X, p.Y, Rando.ChestClear)) == null)
                    Take(i, _ => true);
            foreach (var i in rest) Take(i, _ => true);
            foreach (var (i, j) in taken.Items)
            {
                var p = spots[j];
                var f = p.F;
                if (Rando.Chests.Contains(objs[i].Name)) f = W.OpenSide(p.X, p.Y);
                else if (Rando.Breakable.Contains(objs[i].Name)) f = rng.RandRange(-32768, 32768, 2048);
                if (p.X != objs[i].X || p.Y != objs[i].Y || p.Z != objs[i].Z || f != objs[i].Facing)
                    changes[i] = new ObjectChange { Pos = (p.X, p.Y, p.Z), Facing = f };
            }

            foreach (var i in quest)
            {
                var o = objs[i];
                var p = spots[taken[i]];
                Say($"Quest prop #{i} {o.Name} ({string.Join(", ", o.Props.Where(a => a.StartsWith("action", StringComparison.Ordinal)))}), " +
                    $"sphere {k}: ({PyMath.F0(o.X)}, {PyMath.F0(o.Y)}) -> ({PyMath.F0(p.X)}, {PyMath.F0(p.Y)}), " +
                    $"{PyMath.F0(PyMath.Dist(p.X, p.Y, o.X, o.Y))} units");
            }

            foreach (var i in chests)
            {
                var o = objs[i];
                var p = spots[taken[i]];
                Say($"Chest #{i} [{(o.Props.Count > 0 ? string.Join(", ", o.Props) : "empty")}], sphere {k}: now at ({PyMath.F0(p.X)}, {PyMath.F0(p.Y)})");
            }
        }

        // ---- urns: a new start on the flat open floor joined to their own plate ----
        var plates = objs.Where(o => o.Name == "FloorSwitch").Select(o => (o.X, o.Y)).ToList();
        var plateBoxes = new List<(double, double, double, double)>();
        foreach (var (k2, g) in W.G.Gates.Items)
        {
            if (!g.Floor) continue;
            var r = L.Col.Records[k2.Index];
            plateBoxes.Add((r.MinX - 16, r.MinY - 16, r.MaxX + 16, r.MaxY + 16));
        }

        var urns = Enumerable.Range(0, objs.Count).Where(i => W.Movable(i, "urn")).ToList();
        rng.Shuffle(urns);
        var placedUrns = Enumerable.Range(0, objs.Count).Where(i => Rando.Urns.Contains(objs[i].Name) && !urns.Contains(i))
            .Select(i => (objs[i].X, objs[i].Y)).ToList();
        foreach (var i in urns)
        {
            var o = objs[i];
            var pl = W.PlateOf(i)!.Value;
            var pa = W.PushArea(pl);
            var cand = new List<(int Cy, int Cx)>();
            for (var y = 0; y < W.Sp.H; y++)
            for (var x = 0; x < W.Sp.W; x++)
                if (pa[y, x] && W.Clear[y, x] >= Rando.UrnClear && W.Sp[y, x] == osph[i])
                    cand.Add((y, x));
            rng.Shuffle(cand);
            (double X, double Y, int Cx, int Cy)? spot = null;
            foreach (var dmin in new[] { Rando.UrnMin, 150.0, 0.0 })
            {
                foreach (var (cy, cx) in cand)
                {
                    var p = W.WorldXY(cx, cy);
                    if (Dist(p, (o.X, o.Y)) < dmin) continue;
                    if (plates.Any(q => Dist(p, q) < Rando.UrnPlate)) continue;
                    if (plateBoxes.Any(b => b.Item1 <= p.X && p.X <= b.Item3 && b.Item2 <= p.Y && p.Y <= b.Item4)) continue;
                    if (placedUrns.Any(q => Dist(p, q) < Rando.UrnGap)) continue;
                    if (fixedGameplay.Any(q => Dist(p, q) < Rando.KeepOff)) continue;
                    if (starts.Any(q => Dist(p, q) < Rando.StartOff / 2)) continue;
                    spot = (p.X, p.Y, cx, cy);
                    break;
                }

                if (spot != null) break;
            }

            if (spot is not { } sp)
            {
                Say($"Urn #{i} {o.Name} kept where it was: no room");
                continue;
            }

            placedUrns.Add((sp.X, sp.Y));
            changes[i] = new ObjectChange { Pos = (sp.X, sp.Y, W.S[sp.Cy, sp.Cx]) };
            Say($"Urn #{i} {o.Name} (plate #{pl}): ({PyMath.F0(o.X)}, {PyMath.F0(o.Y)}) -> ({PyMath.F0(sp.X)}, {PyMath.F0(sp.Y)}), " +
                $"{PyMath.F0(PyMath.Dist(sp.X, sp.Y, o.X, o.Y))} units");
        }

        // ---- levers: new open floor in their sphere (none move now: their base is level geometry) ----
        var placedLevers = new List<(double X, double Y)>();
        var levers = Enumerable.Range(0, objs.Count).Where(i => W.Movable(i, "lever")).ToList();
        rng.Shuffle(levers);
        foreach (var i in levers)
        {
            var o = objs[i];
            var k = osph[i];
            var cand = new List<(int Cy, int Cx)>();
            for (var y = 0; y < W.Sp.H; y++)
            for (var x = 0; x < W.Sp.W; x++)
                if (W.Floor[y, x] && W.Sp[y, x] == k && W.Clear[y, x] >= Rando.LeverClear)
                    cand.Add((y, x));
            rng.Shuffle(cand);
            (double X, double Y, int Cx, int Cy)? spot = null;
            foreach (var dmin in new[] { Rando.LeverMin, 300.0, 0.0 })
            {
                foreach (var (cy, cx) in cand)
                {
                    var p = W.WorldXY(cx, cy);
                    if (Dist(p, (o.X, o.Y)) < dmin) continue;
                    if (fixedGameplay.Any(q => Dist(p, q) < Rando.KeepOff)) continue;
                    if (starts.Any(q => Dist(p, q) < Rando.StartOff / 2)) continue;
                    if (placedLevers.Any(q => Dist(p, q) < Rando.LeverGap)) continue;
                    spot = (p.X, p.Y, cx, cy);
                    break;
                }

                if (spot != null) break;
            }

            if (spot is not { } sp) throw new InvalidOperationException($"no spot for lever #{i}");
            placedLevers.Add((sp.X, sp.Y));
            var f = W.OpenSide(sp.X, sp.Y);
            changes[i] = new ObjectChange { Pos = (sp.X, sp.Y, W.S[sp.Cy, sp.Cx]), Facing = f };
            Say($"Lever #{i} ({string.Join(", ", o.Props)}), sphere {k}: ({PyMath.F0(o.X)}, {PyMath.F0(o.Y)}) -> " +
                $"({PyMath.F0(sp.X)}, {PyMath.F0(sp.Y)}), {PyMath.F0(PyMath.Dist(sp.X, sp.Y, o.X, o.Y))} units");
        }

        // ---- monsters: groups move to new open floor in their sphere ----
        var mons = Enumerable.Range(0, objs.Count).Where(i => W.Movable(i, "monster")).ToList();
        var monSpheres = mons.Select(i => osph[i]).Distinct().OrderBy(k => k).ToList();
        // plain monsters (no properties) trade classes, within their sphere so the early rooms don't get harder
        var newName = new Dictionary<int, string>();
        foreach (var k in monSpheres)
        {
            var plain = mons.Where(i => objs[i].Props.Count == 0 && osph[i] == k).ToList();
            var classes = plain.Select(i => objs[i].Name).ToList();
            rng.Shuffle(classes);
            for (var n = 0; n < plain.Count; n++) newName[plain[n]] = classes[n];
        }

        var avoid = fixedGameplay.Concat(placedLevers).Concat(placedUrns).ToList();
        var groups = new List<(int K, List<int> G)>();
        foreach (var k in monSpheres)
        {
            var ms = mons.Where(i => osph[i] == k).ToList();
            foreach (var g in Rando.Groups(ms.Select(i => (objs[i].X, objs[i].Y)).ToList(), Rando.GroupLink))
                groups.Add((k, g.Select(j => ms[j]).ToList()));
        }

        rng.Shuffle(groups);
        var anchors = new List<(double X, double Y)>();
        var candByK = new Dictionary<int, List<(int Cy, int Cx)>>();
        // monsters that stay put, and every monster placed so far: nobody lands on top of another
        var takenPts = Enumerable.Range(0, objs.Count).Where(i => Rando.Monsters.Contains(objs[i].Name) && !mons.Contains(i))
            .Select(i => (objs[i].X, objs[i].Y)).ToList();
        var pending = new OrderedMap<int, (double X, double Y)>();
        foreach (var (_, g) in groups)
        foreach (var i in g)
            pending[i] = (objs[i].X, objs[i].Y);
        var pendingGone = new HashSet<int>();
        foreach (var (k, g) in groups)
        {
            if (!candByK.ContainsKey(k))
            {
                var c = new List<(int Cy, int Cx)>();
                for (var y = 0; y < W.Sp.H; y++)
                for (var x = 0; x < W.Sp.W; x++)
                    if (W.Floor[y, x] && W.Sp[y, x] == k && W.Clear[y, x] >= Rando.AnchorClear)
                        c.Add((y, x));
                rng.Shuffle(c);
                candByK[k] = c;
            }

            double sx = 0.0, sy = 0.0;
            foreach (var i in g)
            {
                sx += objs[i].X;
                sy += objs[i].Y;
            }

            var cen = (X: sx / g.Count, Y: sy / g.Count);
            var offs = g.Select(i => (Dx: objs[i].X - cen.X, Dy: objs[i].Y - cen.Y)).ToList();
            var gset = new HashSet<int>(g);

            (List<(double X, double Y)> Pts, int Turn)? TryPlace(double gap, double minMove)
            {
                var list = candByK[k];
                for (var ci = 0; ci < Math.Min(4000, list.Count); ci++)
                {
                    var (cy, cx) = list[ci];
                    var (ax, ay) = W.WorldXY(cx, cy);
                    if (anchors.Any(a => PyMath.Dist(ax, ay, a.X, a.Y) < gap)) continue;
                    if (starts.Any(q => PyMath.Dist(ax, ay, q.X, q.Y) < Rando.StartOff)) continue;
                    if (PyMath.Dist(ax, ay, cen.X, cen.Y) < minMove) continue;
                    foreach (var turn in rng.SampleRange(8, 8))
                    {
                        var (c, sn) = PyMath.Turns[turn];
                        var pts = offs.Select(o => ((ax + (o.Dx * c)) - (o.Dy * sn), (ay + (o.Dx * sn)) + (o.Dy * c))).ToList();
                        var good = true;
                        foreach (var p in pts)
                        {
                            var (pcx, pcy) = W.Cell(p.Item1, p.Item2);
                            if (!W.Ok(pcx, pcy, Rando.MonClear, k) ||
                                avoid.Any(a => Dist(p, a) < Rando.KeepOff) ||
                                W.BossPositions.Any(b => Dist(p, b) < Rando.BossOff) ||
                                starts.Any(q => Dist(p, q) < Rando.StartOff) ||
                                takenPts.Any(q => Dist(p, q) < 24) ||
                                pending.Items.Any(kv => !pendingGone.Contains(kv.Key) && !gset.Contains(kv.Key) && Dist(p, kv.Value) < 24))
                            {
                                good = false;
                                break;
                            }
                        }

                        if (good) return (pts, turn);
                    }
                }

                return null;
            }

            var placed = TryPlace(Rando.GroupGap, 400) ?? TryPlace(Rando.GroupGap / 2, 150) ?? TryPlace(Rando.GroupGap / 4, 0);
            foreach (var i in g) pendingGone.Add(i);
            if (placed is not { } pl)
            {
                takenPts.AddRange(g.Select(i => (objs[i].X, objs[i].Y)));
                foreach (var i in g)
                    if (newName.TryGetValue(i, out var nn) && nn != objs[i].Name)
                        changes[i] = new ObjectChange { Name = nn };
                Say($"Monster group of {g.Count} in sphere {k} at ({PyMath.F0(cen.X)}, {PyMath.F0(cen.Y)}) kept where it was");
                continue;
            }

            takenPts.AddRange(pl.Pts);
            double mx = 0.0, my = 0.0;
            foreach (var p in pl.Pts)
            {
                mx += p.X;
                my += p.Y;
            }

            anchors.Add((mx / pl.Pts.Count, my / pl.Pts.Count));
            var names = new List<string>();
            for (var n = 0; n < g.Count; n++)
            {
                var i = g[n];
                var p = pl.Pts[n];
                var (cx, cy) = W.Cell(p.X, p.Y);
                var f = PyMath.Mod(objs[i].Facing + (pl.Turn * 8192), 65536);
                var ch = new ObjectChange { Pos = (p.X, p.Y, W.S[cy, cx]), Facing = f >= 32768 ? f - 65536 : f };
                if (newName.TryGetValue(i, out var nn) && nn != objs[i].Name) ch.Name = nn;
                changes[i] = ch;
                names.Add(newName.TryGetValue(i, out var nm) ? nm : objs[i].Name);
            }

            var counts = new OrderedMap<string, int>();
            foreach (var n in names) counts[n] = (counts.TryGetValue(n, out var c) ? c : 0) + 1;
            Say($"Monster group of {g.Count}, sphere {k}: ({PyMath.F0(cen.X)}, {PyMath.F0(cen.Y)}) -> ({PyMath.F0(anchors[^1].X)}, " +
                $"{PyMath.F0(anchors[^1].Y)}): " + string.Join(", ", counts.Items.Select(kv => $"{kv.Key} x{kv.Value}")));
        }

        var kept = new OrderedMap<string, int>();
        foreach (var v in W.FixedWhy.Values) kept[v] = (kept.TryGetValue(v, out var c) ? c : 0) + 1;
        Say("Kept in place: " + string.Join("; ", kept.Items.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value} {kv.Key}")));

        var dict = new Dictionary<int, ObjectChange>();
        foreach (var (i, c) in changes.Items) dict[i] = c;
        var newOb = ObjectsFile.Patch(L.Ob, dict);
        // objects.ob keeps its size, so it's overwritten in place: nothing else in the archive moves (a repacked lmp
        // can trip the game on an empty file, as Town's script.scr once did)
        var output = Level.PatchInPlace(gob, L.Lump, "objects.ob", newOb);
        return new RandomizedLevel { Gob = output, Changes = changes, Log = log };
    }
}
