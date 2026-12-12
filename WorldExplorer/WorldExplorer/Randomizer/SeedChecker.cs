// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/SeedChecker.cs
//
// Checks a randomized level against the stock one by playing both through (a port of the
// prototypes' check_seed2.py): only objects.ob changed and kept its size; the same objects
// with the same properties; class totals per sphere unchanged; nothing that must stay has
// moved; every door opens, every source fires and every exit unlocks in the same sphere as
// in the stock level; and everything moved stands where it may (its own sphere, open floor,
// away from bosses, arrival points and doors; containers on stock container spots).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldExplorer.Randomizer;

public sealed class SeedCheckResult
{
    public List<string> Failures { get; } = new();
    public List<string> Notes { get; } = new();
    public bool Passed => Failures.Count == 0;
}

public static class SeedChecker
{
    public static SeedCheckResult Check(byte[] stock, byte[] seeded, LevelWorld? world = null)
    {
        var res = new SeedCheckResult();
        var bad = res.Failures;
        var note = res.Notes;
        var W = world ?? new LevelWorld(stock);
        var A = W.L;
        var B = new Level(seeded);

        // 1. the archive: only objects.ob changed, same size
        var ga = LevelArchive.ReadGob(stock);
        var gb = LevelArchive.ReadGob(seeded);
        if (!ga.Select(g => g.Name).SequenceEqual(gb.Select(g => g.Name))) bad.Add("GOB lump list differs");
        for (var n = 0; n < Math.Min(ga.Count, gb.Count); n++)
        {
            var (name, ao, asz) = ga[n];
            var (_, bo, bsz) = gb[n];
            if (name != A.Lump)
            {
                if (!Same(stock, ao, asz, seeded, bo, bsz)) bad.Add($"lump {name} changed");
                continue;
            }

            var fa = LevelArchive.ReadLmp(stock, ao, asz);
            var fb = LevelArchive.ReadLmp(seeded, bo, bsz);
            if (!fa.Select(f => f.Name).SequenceEqual(fb.Select(f => f.Name))) bad.Add("level lump file list differs");
            for (var k = 0; k < Math.Min(fa.Count, fb.Count); k++)
            {
                var (f, po, ps) = fa[k];
                var (_, qo, qs) = fb[k];
                if (f == "objects.ob")
                {
                    if (ps != qs) bad.Add("objects.ob size changed");
                }
                else if (!Same(stock, ao + po, ps, seeded, bo + qo, qs))
                {
                    bad.Add($"{f} changed");
                }
            }
        }

        if (stock.Length != seeded.Length)
        {
            bad.Add($"GOB size {stock.Length} -> {seeded.Length}");
        }
        else
        {
            var lo = stock.AsSpan().IndexOf(A.Ob);
            var hi = lo + A.Ob.Length;
            var outside = lo < 0 || !stock.AsSpan(0, lo).SequenceEqual(seeded.AsSpan(0, lo)) ||
                          !stock.AsSpan(hi).SequenceEqual(seeded.AsSpan(hi));
            if (outside) bad.Add("bytes outside objects.ob changed");
        }

        var oa = A.Objs;
        var ob = B.Objs;
        if (oa.Count != ob.Count)
        {
            bad.Add("object count changed");
            return res;
        }

        for (var i = 0; i < oa.Count; i++)
            if (!oa[i].Props.SequenceEqual(ob[i].Props))
            {
                bad.Add("properties changed");
                break;
            }

        var callnames = ob.SelectMany(o => o.Props).Count(p => p.StartsWith("callName=", StringComparison.Ordinal));
        if (callnames >= 64) bad.Add($"{callnames} callNames (the game keeps 63 at most)");
        var osph = oa.Select(o => W.SphereOf(o.X, o.Y)).ToArray();

        // 2. class totals, per sphere (plain monsters trade classes only within a sphere)
        var ca = new Dictionary<(int, string), int>();
        var cb = new Dictionary<(int, string), int>();
        for (var i = 0; i < oa.Count; i++)
        {
            ca[(osph[i], oa[i].Name)] = ca.GetValueOrDefault((osph[i], oa[i].Name)) + 1;
            cb[(osph[i], ob[i].Name)] = cb.GetValueOrDefault((osph[i], ob[i].Name)) + 1;
        }

        if (ca.Count != cb.Count || ca.Any(kv => cb.GetValueOrDefault(kv.Key) != kv.Value)) bad.Add("classes per sphere changed");
        for (var i = 0; i < oa.Count; i++)
        {
            var a = oa[i];
            var b = ob[i];
            if (a.Name != b.Name && !(Rando.Monsters.Contains(a.Name) && Rando.Monsters.Contains(b.Name) && a.Props.Count == 0))
                bad.Add($"#{i} {a.Name} became {b.Name}");
        }

        // 3. what may not move hasn't
        for (var i = 0; i < oa.Count; i++)
        {
            var a = oa[i];
            var b = ob[i];
            var same = a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.Facing == b.Facing && a.Name == b.Name;
            if (same) continue;
            if (!W.Movable(i, "lever", "quest", "container", "monster", "urn"))
                bad.Add($"#{i} {a.Name} changed but should stay ({(W.FixedWhy.TryGetValue(i, out var why) ? why : "fixed class")})");
        }

        // 4. the play-through: every door opens, every source fires and every exit unlocks in the same sphere
        var pos = new Dictionary<int, (double X, double Y, double Z)>();
        for (var i = 0; i < ob.Count; i++) pos[i] = (ob[i].X, ob[i].Y, ob[i].Z);
        var p2 = W.G.Play(pos);
        Compare(W.P.GateSphere, p2.GateSphere, "door part", bad);
        Compare(W.P.SrcSphere, p2.SrcSphere, "source", bad);
        Compare(W.P.ExitSphere, p2.ExitSphere, "exit", bad);
        note.Add("play-through: " + string.Join(" | ", p2.Log));

        // 5. where moved things stand
        var stockSpots = new Dictionary<(double, double), int>();
        for (var i = 0; i < oa.Count; i++)
        {
            var o = oa[i];
            if (Rando.IsContainer(o.Name) || Rando.IsQuestProp(o))
                stockSpots[(Math.Round(o.X, 3), Math.Round(o.Y, 3))] = osph[i];
        }

        var starts = A.Starts.Select(o => (o.X, o.Y)).ToList();
        var fixedPts = ob.Where(o => Rando.Doors.Contains(o.Name) ||
                                     o.Name is "PushTrigger" or "SaveCrystal" or "Teleporter" or "FloorSwitch" or "Counter" or "PokeReflector" or "CryptPall")
            .Select(o => (o.X, o.Y)).ToList();
        var moved = 0;
        for (var i = 0; i < oa.Count; i++)
        {
            var a = oa[i];
            var b = ob[i];
            if (a.X == b.X && a.Y == b.Y && a.Z == b.Z) continue;
            moved++;
            var k = osph[i];
            var (cx, cy) = W.Cell(b.X, b.Y);
            var k2 = W.SphereOf(b.X, b.Y);
            if (k2 != k) bad.Add($"#{i} {b.Name} moved from sphere {k} to sphere {k2}");
            if (W.InArena(b.X, b.Y, Rando.ArenaPad)) bad.Add($"#{i} {b.Name} moved into a boss arena");
            if (Rando.Monsters.Contains(b.Name))
            {
                var d = W.BossPositions.Count == 0 ? 1e9 : W.BossPositions.Min(q => PyMath.Dist(b.X, b.Y, q.X, q.Y));
                if (d < Rando.BossOff) bad.Add($"#{i} {b.Name} {PyMath.F0(d)} from a boss");
                if (!W.Ok(cx, cy, Rando.MonClear, k)) bad.Add($"#{i} {b.Name} at ({PyMath.F0(b.X)}, {PyMath.F0(b.Y)}) is not on open floor of its sphere");
                else if (Math.Abs(b.Z - W.S[cy, cx]) > 0.01) bad.Add($"#{i} {b.Name} z {PyMath.F1(b.Z)} is not the floor {PyMath.F1(W.S[cy, cx])}");
                d = starts.Min(q => PyMath.Dist(b.X, b.Y, q.X, q.Y));
                if (d < Rando.StartOff) bad.Add($"#{i} {b.Name} {PyMath.F0(d)} from an arrival point");
                d = fixedPts.Count > 0 ? fixedPts.Min(q => PyMath.Dist(b.X, b.Y, q.X, q.Y)) : 1e9;
                if (d < Rando.KeepOff) bad.Add($"#{i} {b.Name} {PyMath.F0(d)} from a door, exit, switch or crystal");
            }
            else if (Rando.Urns.Contains(b.Name))
            {
                var pl = W.PlateOf(i);
                if (pl == null || !W.PushArea(pl.Value).At(cy, cx)) bad.Add($"urn #{i} is not on the flat open floor joined to its plate");
                else if (W.Clear.At(cy, cx) < Rando.UrnClear) bad.Add($"urn #{i} has no room round it to be pushed");
                if (ob.Any(o => o.Name == "FloorSwitch" && PyMath.Dist(b.X, b.Y, o.X, o.Y) < Rando.UrnPlate))
                    bad.Add($"urn #{i} starts too close to a plate");
                if (ob.Where((o, j) => Rando.Urns.Contains(o.Name) && j != i).Any(o => PyMath.Dist(b.X, b.Y, o.X, o.Y) < Rando.UrnGap))
                    bad.Add($"urn #{i} is too close to another urn");
                if (Math.Abs(b.Z - W.S.At(cy, cx)) > 0.01) bad.Add($"urn #{i} z {PyMath.F1(b.Z)} is not the floor");
                note.Add($"urn #{i}: {PyMath.F0(PyMath.Dist(b.X, b.Y, a.X, a.Y))} from home, in its plate's push area");
            }
            else if (b.Name == "Lever")
            {
                if (!W.Ok(cx, cy, Rando.LeverClear, k)) bad.Add($"lever #{i} at ({PyMath.F0(b.X)}, {PyMath.F0(b.Y)}) is not on open floor of its sphere");
                else if (Math.Abs(b.Z - W.S[cy, cx]) > 0.01) bad.Add($"lever #{i} z {PyMath.F1(b.Z)} is not the floor");
                note.Add($"lever #{i}: sphere {k}, {PyMath.F0(PyMath.Dist(b.X, b.Y, a.X, a.Y))} from home");
            }
            else
            {
                var key = (Math.Round(b.X, 3), Math.Round(b.Y, 3));
                if (!stockSpots.TryGetValue(key, out var spotK)) bad.Add($"#{i} {b.Name} is not on a stock container spot");
                else if (spotK != k) bad.Add($"#{i} {b.Name} took a spot in another sphere");
                if (Rando.Chests.Contains(b.Name) && !W.NearClear(b.X, b.Y, Rando.ChestClear)) bad.Add($"chest #{i} has no room");
                if (Rando.IsQuestProp(b))
                {
                    if (W.Secret.At(cy, cx)) bad.Add($"quest prop #{i} in a secret room");
                    note.Add($"quest prop #{i}: sphere {k}, {PyMath.F0(PyMath.Dist(b.X, b.Y, a.X, a.Y))} from home, " +
                             $"{PyMath.F0(PyMath.Dist(b.X, b.Y, A.Arrival.X, A.Arrival.Y))} from the arrival point");
                }
            }
        }

        var mp = ob.Where(o => Rando.Monsters.Contains(o.Name)).Select(o => (o.X, o.Y)).ToList();
        var close = 0;
        for (var x = 0; x < mp.Count; x++)
        for (var y = x + 1; y < mp.Count; y++)
            if (PyMath.Dist(mp[x].X, mp[x].Y, mp[y].X, mp[y].Y) < 8)
                close++;
        if (close > 0) bad.Add($"{close} pairs of monsters closer than 8 units");
        note.Insert(0, $"{moved} objects moved; {callnames} callNames");
        return res;
    }

    private static bool Same(byte[] a, int ao, int asz, byte[] b, int bo, int bsz) =>
        asz == bsz && a.AsSpan(ao, asz).SequenceEqual(b.AsSpan(bo, bsz));

    private static void Compare<TKey>(OrderedMap<TKey, int> s1, OrderedMap<TKey, int> s2, string what, List<string> bad) where TKey : notnull
    {
        var keys = new List<TKey>(s1.Keys);
        foreach (var k in s2.Keys)
            if (!s1.ContainsKey(k))
                keys.Add(k);
        foreach (var k in keys)
        {
            int? a = s1.TryGetValue(k, out var va) ? va : null;
            int? b = s2.TryGetValue(k, out var vb) ? vb : null;
            if (a != b) bad.Add($"{what} {k}: sphere {(a?.ToString() ?? "None")} in stock, {(b?.ToString() ?? "None")} in the seed");
        }
    }
}
