// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/LevelLogic.cs
//
// A level's lock-and-key logic, read from its own data, and the play-through it allows (a port
// of the prototypes' logic.py).
//
// Gates are world parts (doors) and what opens them:
//   DoorSwing        open, or key=@flag
//   DoorSecret       open (the floor behind it is a secret room), or callName= (opened by a signal)
//   RollDoor / CryptPall / ForceField / VineDoor with callName=N: opened by signal N; with none, never
// plus force fields that start on (startOn=1) and Blockers (invisible cylinders), shut until their signal.
// Sources give flags (#F) and signals (*N): Lever / FloorSwitch / UserParamProp / PushTrigger actions;
// Counters; Timers; Trigger areas; a monster's deathScript; an NPC's dialogue and dialogScript; cuts
// that open doors; and the few flags the game's own code sets (a boss's death, the Burning Forest horn).
// A source fires once a hero can reach it (within ReachSource units of reachable floor). Sphere 0 is
// the floor reachable from the arrival point with only the open doors; each later sphere is the floor
// that the gates opened by the one before add.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldExplorer.Randomizer;

/// <summary>A gate's key: a world part (its record index), a force field or a blocker (their object index).</summary>
public readonly record struct GateKey(int Kind, int Index) : IComparable<GateKey>
{
    public const int PartKind = 0, BlockKind = 1, FieldKind = 2;

    public static GateKey Part(int record) => new(PartKind, record);
    public bool IsPart => Kind == PartKind;

    public int CompareTo(GateKey other) => Kind != other.Kind ? Kind.CompareTo(other.Kind) : Index.CompareTo(other.Index);

    /// <summary>As Python prints the key: 12, ('field', 40) or ('block', 41).</summary>
    public override string ToString() => Kind switch
    {
        PartKind => Index.ToString(),
        BlockKind => $"('block', {Index})",
        _ => $"('field', {Index})"
    };
}

public sealed class Gate
{
    public int? Part;
    public List<int> Objs = new();
    public List<(string Kind, string Value)> Need = new();
    public bool Secret, Never, Floor, Field;

    public string NeedRepr() => "[" + string.Join(", ", Need.Select(n => $"({PyMath.Repr(n.Kind)}, {PyMath.Repr(n.Value)})")) + "]";
}

/// <summary>Something in the level that sets flags, sends signals or opens gates.</summary>
public sealed class Source
{
    public HashSet<string> Flags = new();
    public HashSet<string> Sigs = new();
    public HashSet<GateKey> Gates = new();
    public HashSet<string> Needs = new();
    public string? KeyObject;
    public string? Call;
    public int Count;
    public (double X1, double Y1, double X2, double Y2)? Area;
    public int Obj;
    public string Name = "";
}

/// <summary>What a play-through found.</summary>
public sealed class PlayResult
{
    public Grid<short> Sphere = null!;
    public Grid<bool> Secret = null!;
    public int X0, Y0;
    public OrderedMap<GateKey, int> GateSphere = new();
    public OrderedMap<int, int> SrcSphere = new();
    public OrderedMap<int, int> ExitSphere = new();
    public int[] Lab = Array.Empty<int>();
    public HashSet<string> Flags = new();
    public Dictionary<string, int> Sigs = new();
    public List<string> Log = new();
    public Grid<double> S = null!;
}

public sealed class LevelLogic
{
    public const double ReachSource = 28.0;

    /// <summary>An exit's push trigger can stand in a fenced stairwell (Sewer 2, 42 units) or a lift cage (Mine 2, 60).</summary>
    public const double ReachExit = 64.0;

    private const int FieldMax = 200;
    private const int FieldThick = 8;

    /// <summary>Flags the game's code sets itself (the names are in the executable, not the level).</summary>
    private static readonly Dictionary<string, string[]> EngineActions = new()
    {
        ["startIceScript"] = new[] { "iceSheetBroken" }         // Burning Forest: the horn breaks the ice
    };

    private static readonly Dictionary<string, string> EngineDeaths = new()
    {
        ["Dragon"] = "ciraxisDead",                             // Icecave 3: killing Ciraxis opens the gate
        ["Sessth"] = "SLEY_KilledKing",                         // Chelimber keep 2: the lizard king's death
        ["Eldrith"] = "SLEY_EldrithDead"                        // Tower top: the victory gate
    };

    private static readonly HashSet<string> Doorish = new()
        { "DoorSwing", "DoorSecret", "RollDoor", "CryptPall", "ForceField", "FloorSwitch", "VineDoor" };

    /// <summary>An action that leaves the level: '+level', or a cut that ends by leaving ('=water:+towerb', Temple 1).</summary>
    public static bool IsExit(string a) => a.StartsWith('+') || (a.StartsWith('=') && a.Contains(":+"));

    public Level L { get; }
    public OrderedMap<GateKey, Gate> Gates { get; } = new();
    public OrderedMap<string, ScriptEffects> Funcs { get; }
    public OrderedMap<string, List<(string Name, double X, double Y, double Z, int Facing, bool Existing)>> Cuts { get; } = new();
    public List<Source> Sources { get; }
    public HashSet<string> Sent { get; }

    private readonly Dictionary<string, byte[]> _dbin = new();
    private readonly Dictionary<string, (Grid<double> S, int X0, int Y0, Grid<bool> R, int[] Lab)> _cache = new();
    private Grid<bool>? _secretCache;
    private readonly Dictionary<int, Grid<bool>> _blockers = new();
    private readonly Dictionary<int, Grid<bool>> _fields = new();
    private HeightMap? _hm;
    private Grid<double>? _h0;
    private Grid<short>? _f0;
    private Grid<double> _h = null!;
    private Grid<short> _f = null!;

    private HeightMap Hm => _hm ??= new HeightMap(L.Col);

    public LevelLogic(Level level)
    {
        L = level;
        var objs = L.Objs;
        // world parts -> the door objects in them (each object to the part whose centre is nearest)
        var recs = L.Col.Records;
        var partObjs = new Dictionary<int, List<int>>();
        for (var i = 0; i < objs.Count; i++)
        {
            var o = objs[i];
            if (!Doorish.Contains(o.Name)) continue;
            double x = o.X, y = o.Y;
            (double D, int K)? best = null;
            foreach (var k in L.PartRecs)
            {
                var r = recs[k];
                if (r.MinX - 24 <= x && x <= r.MaxX + 24 && r.MinY - 24 <= y && y <= r.MaxY + 24)
                {
                    var d = PyMath.Dist(x, y, (r.MinX + r.MaxX) / 2.0, (r.MinY + r.MaxY) / 2.0);
                    if (best == null || d < best.Value.D) best = (d, k);
                }
            }

            if (best == null) continue;
            if (!partObjs.TryGetValue(best.Value.K, out var list)) partObjs[best.Value.K] = list = new List<int>();
            list.Add(i);
        }

        foreach (var k in L.PartRecs)
        {
            var ob = partObjs.TryGetValue(k, out var l) ? l : new List<int>();
            var g = new Gate { Part = k, Objs = ob };
            if (ob.Count == 0) g.Never = true;                  // a part with no door object: leave as built
            foreach (var i in ob)
            {
                var o = objs[i];
                switch (o.Name)
                {
                    case "FloorSwitch":
                        g.Floor = true;
                        break;
                    case "DoorSwing":
                        foreach (var key in o.Get("key"))
                            g.Need.Add(key.StartsWith('@') ? ("flag", key[1..]) : ("never", key));
                        break;
                    case "DoorSecret":
                        if (o.Has("callName")) g.Need.Add(("sig", o.Get("callName")[0]));
                        else g.Secret = true;
                        break;
                    case "RollDoor":
                    case "CryptPall":
                    case "ForceField":
                    case "VineDoor":
                        if (o.Has("callName")) g.Need.Add(("sig", o.Get("callName")[0]));
                        else g.Never = true;
                        break;
                }
            }

            Gates[GateKey.Part(k)] = g;
        }

        // force fields: objects, not world parts; one shuts the doorway it stands in until its signal turns it off
        for (var i = 0; i < objs.Count; i++)
        {
            var o = objs[i];
            if (o.Name != "ForceField" || (o.First("startOn") ?? "0") != "1") continue;
            var g = new Gate { Objs = new List<int> { i }, Field = true };
            if (o.Has("callName")) g.Need.Add(("sig", o.Get("callName")[0]));
            else g.Never = true;
            Gates[new GateKey(GateKey.FieldKind, i)] = g;
        }

        // blockers: invisible cylinders (radius 24 unless radius= says otherwise). One with a callName can be taken
        // away by its signal (Burning Forest's ice blockers); one without stays for good
        for (var i = 0; i < objs.Count; i++)
        {
            var o = objs[i];
            if (o.Name != "Blocker") continue;
            var g = new Gate { Objs = new List<int> { i }, Field = true };
            if (o.Has("callName")) g.Need.Add(("sig", o.Get("callName")[0]));
            else g.Never = true;
            Gates[new GateKey(GateKey.BlockKind, i)] = g;
        }

        // scripts, dialogue, cuts
        Funcs = L.Files.TryGetValue("script.scr", out var scr) && scr.Length > 0
            ? ScriptEffects.Read(scr)
            : new OrderedMap<string, ScriptEffects>();
        foreach (var f in L.FileOrder)
        {
            if (f.EndsWith(".cut", StringComparison.Ordinal)) Cuts[f[..^4]] = LevelTalk.CutCast(L.Files[f]);
            if (f.EndsWith(".dbin", StringComparison.Ordinal)) _dbin[f[..^5].ToLowerInvariant()] = L.Files[f];
        }

        Sources = ReadSources();
        Sent = new HashSet<string>(Sources.SelectMany(s => s.Sigs));
    }

    private ScriptEffects Func(string name) => Funcs.TryGetValue(name, out var f) ? f : new ScriptEffects();

    /// <summary>Gates a cut opens: its cast members that take an existing door object ('cut:callback' names the cut first).</summary>
    private HashSet<GateKey> CutGates(string cut)
    {
        var output = new HashSet<GateKey>();
        var name0 = cut.Split(':', 2)[0];
        if (!Cuts.TryGetValue(name0, out var cast)) return output;
        foreach (var c in cast)
        {
            if (!c.Existing) continue;
            foreach (var (k, g) in Gates.Items)
            foreach (var i in g.Objs)
            {
                var o = L.Objs[i];
                if (o.Name == c.Name && Math.Abs(o.X - c.X) <= 12 && Math.Abs(o.Y - c.Y) <= 12) output.Add(k);
            }
        }

        return output;
    }

    private static string After(string s, char sep)
    {
        var at = s.IndexOf(sep);
        return at < 0 ? "" : s[(at + 1)..];
    }

    private Source Effects(IEnumerable<string> actions, int depth = 0)
    {
        var e = new Source();
        void Merge(Source e2)
        {
            e.Flags.UnionWith(e2.Flags);
            e.Sigs.UnionWith(e2.Sigs);
            e.Gates.UnionWith(e2.Gates);
            e.Needs.UnionWith(e2.Needs);
        }

        foreach (var a0 in actions)
        {
            var a = a0.TrimStart('!');
            if (a.StartsWith('#'))
            {
                e.Flags.Add(a[1..]);
            }
            else if (a.StartsWith('*'))
            {
                e.Sigs.Add(a[1..]);
            }
            else if (a.StartsWith('='))
            {
                e.Gates.UnionWith(CutGates(a[1..]));
                var cb = After(a[1..], ':');
                if (Funcs.ContainsKey(cb) && depth < 4) Merge(Effects(new[] { cb }, depth + 1));
            }
            else if (EngineActions.TryGetValue(a, out var flags))
            {
                e.Flags.UnionWith(flags);
            }
            else if (a.Length == 0 || a.StartsWith('%') || a.StartsWith('+') || a.StartsWith('@'))
            {
            }
            else if (Funcs.ContainsKey(a))
            {
                var f = Func(a);
                e.Flags.UnionWith(f.Flags);
                e.Sigs.UnionWith(f.Sigs);
                e.Needs.UnionWith(f.Needs);
                foreach (var c in f.Cuts)
                {
                    e.Gates.UnionWith(CutGates(c));
                    var cb = After(c, ':');                     // the function the cut calls when it ends
                    if (cb.Length > 0 && Funcs.ContainsKey(cb) && cb != a && depth < 4) Merge(Effects(new[] { cb }, depth + 1));
                }
            }
        }

        return e;
    }

    private List<Source> ReadSources()
    {
        var objs = L.Objs;
        var output = new List<Source>();
        for (var i = 0; i < objs.Count; i++)
        {
            var o = objs[i];
            var n = o.Name;
            var acts = o.Get("action");
            Source? src = null;
            if (n is "Lever" or "UserParamProp" or "PushTrigger" or "TriggerParams" && acts.Count > 0)
            {
                src = Effects(acts);
                foreach (var k in o.Get("key"))
                    if (k.StartsWith('@')) src.Needs.Add(k[1..]);             // !@flag: only until set
            }
            else if (n == "FloorSwitch")
            {
                src = Effects(acts);
                src.KeyObject = o.First("keyObject");
            }
            else if (n == "Timer" && acts.Count > 0 && o.Has("callName"))
            {
                src = Effects(acts);
                src.Call = o.Get("callName")[0];
            }
            else if (n == "Counter")
            {
                src = Effects(acts);
                src.Count = PyMath.ParseInt(o.First("count") ?? "1");
                src.Call = o.Get("callName")[0];
            }
            else if (n == "Trigger" && o.Has("t"))
            {
                var t = o.Get("t")[0].Split(':')[0];       // 'on entering:on leaving' (Mine 3: *Ilivarra:!*Ilivarra)
                src = Effects(new[] { t });
                var w = PyMath.ParseFloat(o.First("w") ?? "0");
                var h = PyMath.ParseFloat(o.First("h") ?? "0");
                double xa = o.X, xb = o.X + w, ya = o.Y - h, yb = o.Y;      // h can be negative
                src.Area = (Math.Min(xa, xb), Math.Min(ya, yb), Math.Max(xa, xb), Math.Max(ya, yb));
            }
            else if (o.Has("deathScript"))
            {
                src = Effects(new[] { o.Get("deathScript")[0] });
            }
            else if (o.Has("dialogName") || o.Has("dialogScript"))
            {
                var acts2 = new List<string>();
                // its tree: dialogName, or the file its script opens (Sleyvas: dialogNameu=Sleyvas, sleyvas.dbin)
                var names = new HashSet<string>();
                foreach (var key in new[] { "dialogName", "dialogNameu", "callName" })
                foreach (var v in o.Get(key))
                    names.Add(v.ToLowerInvariant());
                foreach (var dn in PyMath.Sorted(names))
                    if (_dbin.TryGetValue(dn, out var b) && b.Length > 0)
                        acts2.AddRange(LevelTalk.ReplyActions(b));
                foreach (var ds in o.Get("dialogScript")) acts2.AddRange(ds.Split(':'));
                src = Effects(acts2);
                src.Needs = new HashSet<string>();      // the script picks which dialogue plays; it doesn't stop the NPC talking
            }

            if (EngineDeaths.TryGetValue(n, out var flag))  // the game's code sets a flag when this boss dies
            {
                src ??= Effects(Array.Empty<string>());
                src.Flags.Add(flag);
            }

            if (src != null && (src.Flags.Count > 0 || src.Sigs.Count > 0 || src.Gates.Count > 0 || n is "Counter" or "FloorSwitch" or "Timer"))
            {
                src.Obj = i;
                src.Name = n;
                output.Add(src);
            }
        }

        return output;
    }

    // ═══════════════════════════════ masks ═══════════════════════════════

    /// <summary>Cells inside the bounds of every door part that is shut (a jump can't go past a shut door).</summary>
    private Grid<bool> ClosedMask(HashSet<GateKey> openParts)
    {
        var hm = Hm;
        var m = new Grid<bool>(hm.W, hm.H);
        foreach (var (k, g) in Gates.Items)
        {
            if (openParts.Contains(k) || g.Floor || g.Objs.Count == 0) continue;     // a part with no door in it is geometry
            if (g.Field)
            {
                var om = ObjMask(k);
                for (var i = 0; i < m.A.Length; i++) m.A[i] |= om.A[i];
                continue;
            }

            var r = L.Col.Records[k.Index];
            var y1 = Math.Max(0, PyMath.FloorDiv(r.MinY - hm.Y0, 4));
            var y2 = Math.Min(hm.H, PyMath.FloorDiv(r.MaxY - hm.Y0, 4) + 1);
            var x1 = Math.Max(0, PyMath.FloorDiv(r.MinX - hm.X0, 4));
            var x2 = Math.Min(hm.W, PyMath.FloorDiv(r.MaxX - hm.X0, 4) + 1);
            foreach (var (y, x) in m.Window(y1, y2, x1, x2)) m[y, x] = true;
        }

        return m;
    }

    private Grid<bool> ObjMask(GateKey k) => k.Kind == GateKey.FieldKind ? FieldMask(k.Index) : BlockerMask(k.Index);

    /// <summary>Cells inside a blocker's cylinder.</summary>
    private Grid<bool> BlockerMask(int i)
    {
        if (_blockers.TryGetValue(i, out var cached)) return cached;
        var hm = Hm;
        var o = L.Objs[i];
        var r = PyMath.ParseFloat(o.First("radius") ?? "24");
        var m = new Grid<bool>(hm.W, hm.H);
        var cx = PyMath.Cell(o.X, hm.X0);
        var cy = PyMath.Cell(o.Y, hm.Y0);
        var n = (int)Math.Floor(r / 4) + 2;
        int y1 = Math.Max(0, cy - n), y2 = Math.Min(hm.H, cy + n + 1), x1 = Math.Max(0, cx - n), x2 = Math.Min(hm.W, cx + n + 1);
        if (y1 < y2 && x1 < x2)
        {
            for (var gy = y1; gy < y2; gy++)
            for (var gx = x1; gx < x2; gx++)
            {
                var dx = hm.X0 + (gx * 4) + 2 - o.X;
                var dy = hm.Y0 + (gy * 4) + 2 - o.Y;
                m[gy, gx] = (dx * dx) + (dy * dy) <= r * r;
            }
        }

        _blockers[i] = m;
        return m;
    }

    /// <summary>Cells a force field fills: a line through the object across its facing, out to the walls either side.</summary>
    private Grid<bool> FieldMask(int i)
    {
        if (_fields.TryGetValue(i, out var cached)) return cached;
        var hm = Hm;
        if (_h0 == null) (_h0, _f0) = hm.Build(new HashSet<int>());
        var h = _h0;
        var f = _f0!;
        var o = L.Objs[i];
        double x = o.X, y = o.Y;
        var (fx, fy) = PyMath.Facing(o.Facing);     // facing
        double px = -fy, py = fx;                    // across
        (int X, int Y) Cell(double wx, double wy) => (PyMath.Cell(wx, hm.X0), PyMath.Cell(wy, hm.Y0));
        var (cx, cy) = Cell(x, y);
        var z0 = cy >= 0 && cy < hm.H && cx >= 0 && cx < hm.W && !double.IsNaN(h[cy, cx]) ? h[cy, cx] : o.Z;
        var ends = new List<int>();
        foreach (var sgn in new[] { 1, -1 })
        {
            var t = 0;
            while (t < FieldMax)
            {
                var (gx, gy) = Cell(x + (sgn * px * (t + 2)), y + (sgn * py * (t + 2)));
                if (!(gy >= 0 && gy < hm.H && gx >= 0 && gx < hm.W)) break;
                var hh = h[gy, gx];
                if (double.IsNaN(hh) || hh < Reach.NoFloor || hh > z0 + 12 || (f[gy, gx] & 1) != 0) break;
                t += 2;
            }

            ends.Add(t + 6);                         // into the wall a little
        }

        var m = new Grid<bool>(hm.W, hm.H);
        for (double t = -ends[1]; t <= ends[0]; t += 2.0)
        for (double u = -FieldThick; u <= FieldThick; u += 2.0)
        {
            var (gx, gy) = Cell(x + (px * t) + (fx * u), y + (py * t) + (fy * u));
            if (gy >= 0 && gy < hm.H && gx >= 0 && gx < hm.W) m[gy, gx] = true;
        }

        _fields[i] = m;
        return m;
    }

    // ═══════════════════════════════ the play-through ═══════════════════════════════

    /// <summary>Stand heights with the world parts in openParts open (left out) and every other part closed.</summary>
    private (Grid<double> S, int X0, int Y0) Stand(HashSet<GateKey> openParts)
    {
        var hm = Hm;
        var (h, f) = hm.Build(new HashSet<int>(openParts.Where(k => k.IsPart).Select(k => k.Index)));
        f = f.Copy();
        foreach (var (k, g) in Gates.Items)
        {
            if (!g.Field || openParts.Contains(k)) continue;        // a shut field or a blocker: a wall
            var om = ObjMask(k);
            for (var i = 0; i < f.A.Length; i++)
                if (om.A[i])
                    f.A[i] |= 1;
        }

        _h = h;
        _f = f;
        return (Reach.Stand(h, f), hm.X0, hm.Y0);
    }

    private Grid<bool> Flagged()
    {
        var m = new Grid<bool>(_f.W, _f.H);
        for (var i = 0; i < m.A.Length; i++) m.A[i] = (_f.A[i] & 3) != 0;
        return m;
    }

    private static string CacheKey(HashSet<GateKey> keys) => string.Join(",", keys.OrderBy(k => k).Select(k => k.Kind + ":" + k.Index));

    /// <summary>Plays the level through; positions: objects' moved positions to test a seed against the stock floor.</summary>
    public PlayResult Play(IReadOnlyDictionary<int, (double X, double Y, double Z)>? positions = null)
    {
        var objs = L.Objs;
        (double X, double Y, double Z) Pos(int i) =>
            positions != null && positions.TryGetValue(i, out var p) ? p : (objs[i].X, objs[i].Y, objs[i].Z);
        var openParts = new HashSet<GateKey>(Gates.Items.Where(kv => !kv.Value.Never && kv.Value.Need.Count == 0 && !kv.Value.Floor).Select(kv => kv.Key));
        var floorParts = new HashSet<GateKey>(Gates.Items.Where(kv => kv.Value.Floor).Select(kv => kv.Key));
        var res = new PlayResult();
        var flags = res.Flags;
        var sigs = res.Sigs;
        int Sig(string s) => sigs.TryGetValue(s, out var v) ? v : 0;
        var fired = new HashSet<int>();
        var log = res.Log;
        foreach (var (k, _) in Gates.Items.Where(kv => openParts.Contains(kv.Key))) res.GateSphere[k] = 0;
        Grid<short>? sphere = null;
        var ks = 0;
        Grid<double> S;
        int x0, y0;
        int[] lab;
        while (true)
        {
            var both = new HashSet<GateKey>(openParts);
            both.UnionWith(floorParts);
            var key = CacheKey(both);
            if (!_cache.TryGetValue(key, out var entry))
            {
                var (s0, sx0, sy0) = Stand(both);
                var start = (PyMath.Cell(L.Arrival.X, sx0), PyMath.Cell(L.Arrival.Y, sy0));
                var gr = new ReachGraph(s0, _h, ClosedMask(both), Flagged());
                entry = (s0, sx0, sy0, gr.ReachFrom(start), gr.Lab);
                _cache[key] = entry;
            }

            S = entry.S;
            x0 = entry.X0;
            y0 = entry.Y0;
            var r = entry.R;
            lab = entry.Lab;
            sphere ??= new Grid<short>(r.W, r.H, (short)-1);
            for (var i = 0; i < r.A.Length; i++)
                if (r.A[i] && sphere.A[i] < 0)
                    sphere.A[i] = (short)ks;
            int cx0 = x0, cy0 = y0;
            (int X, int Y) Cell(double px, double py) => (PyMath.Cell(px, cx0), PyMath.Cell(py, cy0));
            bool CanReach((double X, double Y, double Z) p)
            {
                var (cx, cy) = Cell(p.X, p.Y);
                return Reach.Near(r, cx, cy, (int)Math.Floor(ReachSource / 4));
            }

            var progress = true;
            while (progress)
            {
                progress = false;
                foreach (var src in Sources)
                {
                    var i = src.Obj;
                    if (fired.Contains(i) || !src.Needs.IsSubsetOf(flags)) continue;
                    bool ok;
                    if (src.Area is { } area)
                    {
                        var c1 = Cell(area.X1, area.Y1);
                        var c2 = Cell(area.X2, area.Y2);
                        ok = false;
                        foreach (var (yy, xx) in r.Window(Math.Max(0, c1.Y), Math.Max(0, c2.Y) + 1, Math.Max(0, c1.X), Math.Max(0, c2.X) + 1))
                            if (r[yy, xx])
                            {
                                ok = true;
                                break;
                            }
                    }
                    else if (src.Name == "Counter")
                    {
                        ok = Sig(src.Call!) >= src.Count;
                    }
                    else if (src.Name == "Timer")
                    {
                        // started by a signal when something sends one; otherwise by code (a boss's death): then
                        // count it once the room it stands in is reached
                        ok = Sent.Contains(src.Call!) ? Sig(src.Call!) > 0 : CanReach(Pos(i));
                    }
                    else if (src.Name == "FloorSwitch" && !string.IsNullOrEmpty(src.KeyObject))
                    {
                        var ko = -1;
                        for (var j = 0; j < objs.Count; j++)
                            if (objs[j].Get("callName").Contains(src.KeyObject))
                            {
                                ko = j;
                                break;
                            }

                        ok = ko >= 0 && CanReach(Pos(ko)) && CanReach(Pos(i));
                    }
                    else
                    {
                        ok = CanReach(Pos(i));
                    }

                    if (!ok) continue;
                    fired.Add(i);
                    res.SrcSphere[i] = ks;
                    progress = true;
                    flags.UnionWith(src.Flags);
                    foreach (var g in src.Sigs) sigs[g] = Sig(g) + 1;
                    foreach (var g in src.Gates.OrderBy(g => g))
                    {
                        if (openParts.Add(g)) res.GateSphere[g] = ks + 1;
                    }

                    log.Add($"sphere {ks}: #{i} {src.Name} -> " + string.Join(", ",
                        PyMath.Sorted(src.Flags).Select(f => "#" + f)
                            .Concat(PyMath.Sorted(src.Sigs).Select(g => "*" + g))
                            .Concat(src.Gates.OrderBy(g => g).Select(g => "part " + g))));
                }
            }

            var opened = new List<GateKey>();
            foreach (var (gk, g) in Gates.Items)
            {
                if (openParts.Contains(gk) || g.Never || g.Floor) continue;
                var all = g.Need.All(n => (n.Kind == "flag" && flags.Contains(n.Value)) || (n.Kind == "sig" && Sig(n.Value) > 0));
                if (all && g.Need.Count > 0) opened.Add(gk);
            }

            foreach (var gk in opened)
            {
                openParts.Add(gk);
                res.GateSphere[gk] = ks + 1;
                log.Add($"sphere {ks + 1}: part {gk} opens ({string.Join(", ", Gates[gk].Objs.Select(i => objs[i].Name))} " +
                        $"needs {Gates[gk].NeedRepr()})");
            }

            for (var i = 0; i < objs.Count; i++)
            {
                var o = objs[i];
                if (o.Name != "PushTrigger" || res.ExitSphere.ContainsKey(i)) continue;
                var acts = o.Get("action");
                if (!acts.Any(IsExit)) continue;
                var keys = o.Get("key").Where(v => v.StartsWith('@')).Select(v => v[1..]).ToList();
                var p = Pos(i);
                var (cx, cy) = Cell(p.X, p.Y);
                if (keys.All(flags.Contains) && Reach.Near(r, cx, cy, (int)Math.Floor(ReachExit / 4)))
                {
                    res.ExitSphere[i] = ks;
                    log.Add($"sphere {ks}: exit #{i} ({string.Join(", ", acts.Where(IsExit))}) unlocked");
                }
            }

            var any = false;
            foreach (var (_, v) in res.GateSphere.Items)
                if (v == ks + 1)
                {
                    any = true;
                    break;
                }

            if (opened.Count == 0 && !any) break;
            ks++;
        }

        // secret floor: reachable only through a DoorSecret without a callName
        var secParts = new HashSet<GateKey>(Gates.Items.Where(kv => kv.Value.Secret).Select(kv => kv.Key));
        var secret = new Grid<bool>(sphere!.W, sphere.H);
        if (secParts.Count > 0 && _secretCache != null)
        {
            secret = _secretCache;
        }
        else if (secParts.Count > 0)
        {
            var op2 = new HashSet<GateKey>(openParts);
            op2.ExceptWith(secParts);
            op2.UnionWith(floorParts);
            var (s2, _, _) = Stand(op2);
            var start = (PyMath.Cell(L.Arrival.X, x0), PyMath.Cell(L.Arrival.Y, y0));
            var r2 = new ReachGraph(s2, _h, ClosedMask(op2), Flagged()).ReachFrom(start);
            for (var i = 0; i < secret.A.Length; i++) secret.A[i] = sphere.A[i] >= 0 && !r2.A[i];
            _secretCache = secret;
        }

        res.Sphere = sphere;
        res.Secret = secret;
        res.X0 = x0;
        res.Y0 = y0;
        res.Lab = lab;
        res.S = S;
        return res;
    }
}
