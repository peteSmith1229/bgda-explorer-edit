// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/Randomizer/LevelScript.cs
//
// What the randomizer reads from a level's script.scr, dialogue trees (.dbin) and cutscenes
// (.cut) to work out its lock-and-key logic: which script functions set which story flags,
// send which signals and play which cuts (a port of the prototypes' scr.py, dlg.py and
// logic.cut_cast / logic.script_effects).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WorldExplorer.Randomizer;

/// <summary>A level script (script.scr): its functions, external calls, code and data.</summary>
public sealed class LevelScript
{
    private const int Prefix = 0x60;

    /// <summary>Argument kinds per opcode: 0 none, 1 one, 2 one (code address), 3 two, 4 var (count, then count-1), 5 switch table.</summary>
    private static readonly int[] ArgKinds =
    {
        0, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 0, 1, 0, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 0, 0, 1, 1, 0, 0, 0, 2, 0, 2, 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 0,
        1, 1, 0, 1, 1, 1, 1, 1, 0, 1, 4, 3, 4, 3, 0, 2, 5
    };

    public List<(int Address, string Name)> Internals { get; } = new();
    public List<string> Externals { get; } = new();
    public byte[] Code { get; }
    public byte[] Data { get; }

    public LevelScript(byte[] file)
    {
        var hb = file[Prefix..];
        var h = hb.AsSpan();
        ushort U16(int o) => BinaryPrimitives.ReadUInt16LittleEndian(hb.AsSpan(o));
        uint U32(int o) => BinaryPrimitives.ReadUInt32LittleEndian(hb.AsSpan(o));
        if (U16(4) != 0xF1E0 || U16(6) != 0x103 || U16(8) != 0 || U16(10) != 0x18) throw new FormatException("not a script");
        var codeOff = (int)U32(0x0C);
        var dataOff = (int)U32(0x10);
        var off3 = (int)U32(0x14);
        var off4 = (int)U32(0x18);
        var off5 = BinaryPrimitives.ReadInt32LittleEndian(h[0x1C..]);
        if (U32(0) != off3 || off5 != -1 || off4 != off3 + 0x2000) throw new FormatException("bad script header");
        var ni = (int)U32(0x20);
        var io = (int)U32(0x24);
        var ne = (int)U32(0x28);
        var eo = (int)U32(0x2C);
        for (var i = 0; i < ni; i++)
            Internals.Add(((int)U32(io + (0x18 * i)), Name(h.Slice(io + (0x18 * i) + 4, 0x14))));
        for (var i = 0; i < ne; i++)
        {
            if (U32(eo + (0x18 * i)) != 0) throw new FormatException("bad script externals");
            Externals.Add(Name(h.Slice(eo + (0x18 * i) + 4, 0x14)));
        }

        Code = h[codeOff..dataOff].ToArray();
        Data = h[dataOff..off3].ToArray();
        foreach (var b in h[off3..off4])
            if (b != 0) throw new FormatException("script stack region not empty");
        if (file.Length != Prefix + off4) throw new FormatException("script size");
    }

    private static string Name(ReadOnlySpan<byte> b)
    {
        var end = b.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? b : b[..end]);
    }

    /// <summary>The string at a data offset (the data stores each 32-bit word byte-reversed); null if it isn't one.</summary>
    public string? StringAt(int off)
    {
        var (start, stop) = PyMath.Slice(off & ~3, Data.Length, Data.Length);
        var len = stop - start;
        if (len % 4 != 0) return null;
        var b = new byte[len];
        for (var i = 0; i < len; i += 4)
        for (var k = 0; k < 4; k++)
            b[i + k] = Data[start + i + 3 - k];
        var skip = off & 3;
        if (skip > b.Length) return null;
        var end = Array.IndexOf(b, (byte)0, skip);
        if (end < 0) return null;
        return Encoding.Latin1.GetString(b, skip, end - skip);
    }

    /// <summary>The instructions from start to end: (offset, opcode, arguments).</summary>
    public IEnumerable<(int Pc, uint Op, int[] Args)> Instructions(int start, int? end)
    {
        var c = Code;
        var p = start;
        var stop = end ?? c.Length;
        int S32(int o) => BinaryPrimitives.ReadInt32LittleEndian(c.AsSpan(o));
        while (p < stop)
        {
            var op = BinaryPrimitives.ReadUInt32LittleEndian(c.AsSpan(p));
            if (op >= ArgKinds.Length)
            {
                yield return (p, op, Array.Empty<int>());
                p += 4;
                continue;
            }

            int[] args;
            int n;
            switch (ArgKinds[op])
            {
                case 0:
                    args = Array.Empty<int>();
                    n = 4;
                    break;
                case 1:
                case 2:
                    args = new[] { S32(p + 4) };
                    n = 8;
                    break;
                case 3:
                    args = new[] { S32(p + 4), S32(p + 8) };
                    n = 12;
                    break;
                case 4:
                {
                    var cnt = (int)BinaryPrimitives.ReadUInt32LittleEndian(c.AsSpan(p + 4));
                    args = new int[Math.Max(0, cnt - 1)];
                    for (var i = 0; i < args.Length; i++) args[i] = S32(p + 8 + (4 * i));
                    n = 4 + (4 * cnt);
                    break;
                }
                default:
                {
                    var cnt = (int)BinaryPrimitives.ReadUInt32LittleEndian(c.AsSpan(p + 4));
                    args = new int[(2 * cnt) + 1];
                    for (var i = 0; i < args.Length; i++) args[i] = S32(p + 8 + (4 * i));
                    n = 8 + (4 * ((2 * cnt) + 1));
                    break;
                }
            }

            yield return (p, op, args);
            p += n;
        }
    }
}

/// <summary>What a script function does to the story: flags it sets, signals it sends, cuts it plays, flags it tests.</summary>
public sealed class ScriptEffects
{
    public HashSet<string> Flags { get; } = new();
    public HashSet<string> Sigs { get; } = new();
    public HashSet<string> Cuts { get; } = new();
    public HashSet<string> Needs { get; } = new();

    public bool Any => Flags.Count > 0 || Sigs.Count > 0 || Cuts.Count > 0;

    /// <summary>{function: effects} of a script.scr (logic.script_effects).</summary>
    public static OrderedMap<string, ScriptEffects> Read(byte[] data)
    {
        var s = new LevelScript(data);
        var ext = s.Externals;
        var funcs = s.Internals.OrderBy(t => t.Address).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
        var output = new OrderedMap<string, ScriptEffects>();
        string? Str(int off)
        {
            try
            {
                var v = s.StringAt(off);
                return !string.IsNullOrEmpty(v) && v.All(c => c >= 32 && c < 127) ? v : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        for (var n = 0; n < funcs.Count; n++)
        {
            var (addr, name) = funcs[n];
            int? end = n + 1 < funcs.Count ? funcs[n + 1].Address : null;
            var ins = s.Instructions(addr, end).ToList();
            var eff = new ScriptEffects();
            var pushes = new List<int>();
            for (var j = 0; j < ins.Count; j++)
            {
                var (_, op, args) = ins[j];
                if (op == 0x27)
                {
                    pushes.Add(args.Length > 0 ? args[0] : 0);
                }
                else if (op == 0x7B)
                {
                    var fn = "?";
                    if (args.Length > 0 && args[0] < ext.Count && args[0] >= -ext.Count)
                        fn = ext[args[0] < 0 ? args[0] + ext.Count : args[0]];
                    // the last push is the arguments' size in bytes; the first argument was pushed just before it
                    var first = pushes.Count >= 2 ? Str(pushes[^2]) : null;
                    if (fn == "setv" && first != null) eff.Flags.Add(first);
                    if (fn == "callScript" && first != null)
                    {
                        if (first.StartsWith('*')) eff.Sigs.Add(first[1..]);
                        else if (first.StartsWith('=')) eff.Cuts.Add(first[1..]);
                    }

                    if (fn == "getv" && first != null)
                    {
                        // a condition only when the next jump skips on zero with no 'not' before it (jz = 'if (getv)')
                        for (var k = j + 1; k < Math.Min(ins.Count, j + 5); k++)
                        {
                            var op2 = ins[k].Op;
                            if (op2 == 0x54) break;
                            if (op2 is 0x35 or 0x36 or 0x37 or 0x38)
                            {
                                if (op2 == 0x35) eff.Needs.Add(first);
                                break;
                            }
                        }
                    }

                    pushes.Clear();
                }
            }

            output[name] = eff;
        }

        return output;
    }
}

/// <summary>Dialogue trees (.dbin) and cutscene casts (.cut).</summary>
public static class LevelTalk
{
    private const int NodeSize = 0x444;
    private const int ReplySize = 0x54;

    private static string Z(byte[] d, int o, int n)
    {
        var end = o;
        while (end < o + n && end < d.Length && d[end] != 0) end++;
        return Encoding.Latin1.GetString(d, o, end - o);
    }

    /// <summary>Every reply action in a dialogue tree, node by node.</summary>
    public static List<string> ReplyActions(byte[] d)
    {
        var output = new List<string>();
        for (var i = 0; i < d.Length / NodeSize; i++)
        {
            var b = d.AsSpan(i * NodeSize, NodeSize).ToArray();
            var count = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(0x50));
            for (var k = 0; k < count; k++)
            {
                var o = 0x54 + (k * ReplySize);
                if (o + 0x54 > b.Length) throw new FormatException("dialogue reply past its node");
                var action = Z(b, o + 0x30, 32);
                if (action.Length > 0) output.Add(action);
            }
        }

        return output;
    }

    /// <summary>A cut's cast: (name, position, facing, takes an existing object).</summary>
    public static List<(string Name, double X, double Y, double Z, int Facing, bool Existing)> CutCast(byte[] d)
    {
        var off = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x0C));
        var n = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x10));
        var output = new List<(string, double, double, double, int, bool)>();
        for (var k = 0; k < n; k++)
        {
            var e = off + (k * 0x2C);
            output.Add((Z(d, e + 8, 0x14),
                BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(e + 0x1C)),
                BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(e + 0x20)),
                BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(e + 0x24)),
                BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(e + 0x28)),
                d[e + 0x2B] == 0));
        }

        return output;
    }
}
