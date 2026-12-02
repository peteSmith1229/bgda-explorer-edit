// ═══════════════════════════════════════════════════════════════════════════════
// Which meshes of a Dark Alliance model the game draws, and the options that change them.
//
// The game draws a model with a mask of meshes (bit n draws mesh n). FUN_0013FEA0(model, options) makes it:
//   • the default is the complement of the u64 at header +0x08;
//   • when the header's flags (+0x10, u16) have 2, each bit i set in the options applies row i of a table at header byte
//     +0x21 × 0x10: two u64s, {show, hide}, and the mask becomes (mask | show) & ~hide, bit 0 first.
// UserParamProp (FUN_001133A8) passes its animMask= property (read with sscanf "%d", so 32 bits) and stores the result at
// +0x150; its draw (FUN_00113E78) hands that to the model drawer (FUN_0013E618). Other classes pass their own bits.
//
// 282 of the disc's 1,030 models have such a table: characters' hair, hats and bodies, monsters' weapons and armour,
// chests' and baskets' states. barpatron.vif (TMAN2.LMP) shows only its body and bald head by default; animMask=1 adds
// its tankard and 16384 its wide-brimmed hat (confirmed in the game, Pete, 2 Dec 2026).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Models;

/// <summary>One option of a model: the bit that picks it, the meshes it shows and hides, and its name when known.</summary>
/// <param name="Bit">0-31: its value in animMask is <see cref="Value"/>.</param>
/// <param name="Show">The meshes it adds (bit n: mesh n).</param>
/// <param name="Hide">The meshes it takes away, after adding.</param>
/// <param name="Name">What it is ("tankard"), or null when the model isn't one WorldExplorer knows.</param>
public sealed record VifMeshOption(int Bit, ulong Show, ulong Hide, string? Name)
{
    /// <summary>Its value in animMask: 1 for bit 0, 2 for bit 1, 4…</summary>
    public uint Value => 1u << Bit;
}

/// <summary>A model's meshes as the game draws them: the default ones, and the options (animMask) that change them.</summary>
public sealed class VifMeshOptions
{
    private const ushort OptionsFlag = 2;
    private readonly ulong[] _show = new ulong[32];
    private readonly ulong[] _hide = new ulong[32];
    private readonly string[]? _meshNames;

    /// <summary>The model's meshes (header +0x12).</summary>
    public int MeshCount { get; }

    /// <summary>Every mesh of the model.</summary>
    public ulong AllMeshes => MeshCount >= 64 ? ulong.MaxValue : (1UL << MeshCount) - 1;

    /// <summary>The meshes drawn with no options: the complement of header +0x08.</summary>
    public ulong DefaultMeshes { get; }

    /// <summary>True when the game applies options to this model (header flags have 2).</summary>
    public bool TakesOptions { get; }

    /// <summary>The options that change something, by bit (none when <see cref="TakesOptions"/> is false).</summary>
    public IReadOnlyList<VifMeshOption> Options { get; }

    private VifMeshOptions(ReadOnlySpan<byte> vif, string? modelName)
    {
        MeshCount = vif[0x12];
        DefaultMeshes = ~BitConverter.ToUInt64(vif.Slice(0x08, 8)) & AllMeshes;
        TakesOptions = (BitConverter.ToUInt16(vif.Slice(0x10, 2)) & OptionsFlag) != 0;
        KnownModels.TryGetValue(modelName ?? "", out var known);
        if (known.Meshes?.Length == MeshCount) _meshNames = known.Meshes;

        var options = new List<VifMeshOption>();
        if (TakesOptions)
        {
            var table = vif[0x21] * 0x10;
            var firstMesh = BitConverter.ToInt32(vif.Slice(0x28, 4));
            for (var bit = 0; bit < 32; bit++)
            {
                var row = table + 0x10 * bit;
                if (row + 0x10 > vif.Length) break; // past the file: unknown, taken as nothing
                _show[bit] = BitConverter.ToUInt64(vif.Slice(row, 8));
                _hide[bit] = BitConverter.ToUInt64(vif.Slice(row + 8, 8));

                // An option is a row in the header that names only the model's own meshes; later rows are whatever follows.
                var changes = _show[bit] | _hide[bit];
                if (changes == 0 || row + 0x10 > firstMesh || (changes & ~AllMeshes) != 0) continue;
                var name = known.Options != null && bit < known.Options.Length ? known.Options[bit] : null;
                options.Add(new VifMeshOption(bit, _show[bit], _hide[bit], name));
            }
        }

        Options = options;
    }

    /// <summary>
    /// The options of a Dark Alliance model (a .vif), named when <paramref name="modelName"/> is one WorldExplorer knows; null
    /// when the bytes aren't such a model: too short, another layout ("1.30"), no meshes, or mesh offsets out of order.
    /// </summary>
    public static VifMeshOptions? Read(ReadOnlySpan<byte> vif, string? modelName = null)
    {
        if (vif.Length < 0x30 || BitConverter.ToInt32(vif[..4]) == 0x30332E31) return null;
        int meshes = vif[0x12];
        if (meshes == 0 || meshes > 64 || 0x28 + 4 * (meshes + 1) > vif.Length) return null;
        var previous = 0x2C + 4 * meshes; // the meshes follow the offsets
        for (var m = 0; m <= meshes; m++)
        {
            var offset = BitConverter.ToInt32(vif.Slice(0x28 + 4 * m, 4));
            if (offset < previous || offset > vif.Length) return null;
            previous = offset;
        }

        return new VifMeshOptions(vif, modelName);
    }

    /// <summary>The meshes the game draws with <paramref name="animMask"/>, as FUN_0013FEA0 makes them.</summary>
    public ulong MeshesFor(uint animMask)
    {
        var mask = DefaultMeshes;
        if (!TakesOptions) return mask;
        for (var bit = 0; animMask != 0; bit++, animMask >>= 1)
        {
            if ((animMask & 1) != 0) mask = (mask | _show[bit]) & ~_hide[bit];
        }

        return mask & AllMeshes;
    }

    /// <summary>The bits of <paramref name="animMask"/> that aren't options of this model (they change nothing, or read past its table).</summary>
    public uint UnknownBits(uint animMask) =>
        TakesOptions ? animMask & ~Options.Aggregate(0u, (all, o) => all | o.Value) : animMask;

    /// <summary>"tankard" for a known model's mesh, else "mesh 19".</summary>
    public string MeshName(int mesh) => _meshNames != null && mesh < _meshNames.Length ? _meshNames[mesh] : $"mesh {mesh}";

    /// <summary>What an option is: its name, or for a model WorldExplorer doesn't know, the meshes it adds and takes away.</summary>
    public string Describe(VifMeshOption option)
    {
        if (option.Name != null) return option.Name;
        var shows = MeshList(option.Show);
        var hides = MeshList(option.Hide);
        return (shows.Length > 0, hides.Length > 0) switch
        {
            (true, true) => $"adds {shows}, takes away {hides}",
            (true, false) => $"adds {shows}",
            _ => $"takes away {hides}"
        };
    }

    /// <summary>"the body, the bald scalp and the tankard", or "meshes 0, 1 and 19" for a model WorldExplorer doesn't know.</summary>
    public string DescribeMeshes(ulong meshes)
    {
        var list = Enumerable.Range(0, MeshCount).Where(m => (meshes >> m & 1) != 0).ToList();
        if (list.Count == 0) return "no mesh at all";
        if (_meshNames == null) return (list.Count == 1 ? "mesh " : "meshes ") + JoinAnd(list.Select(m => m.ToString()).ToList());
        return JoinAnd(list.Select(m => "the " + _meshNames[m]).ToList());
    }

    private string MeshList(ulong meshes)
    {
        var list = Enumerable.Range(0, MeshCount).Where(m => (meshes >> m & 1) != 0).ToList();
        if (list.Count == 0) return "";
        return _meshNames != null
            ? JoinAnd(list.Select(m => _meshNames[m]).ToList())
            : (list.Count == 1 ? "mesh " : "meshes ") + JoinAnd(list.Select(m => m.ToString()).ToList());
    }

    private static string JoinAnd(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];

    // ─────────────────────────────────────────────────────────────────────────
    // Models whose meshes and options have been looked at (renders of each mesh, 2 Dec 2026)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The four hair sets: the same three shapes, each painted from a different part of the texture.</summary>
    private static IEnumerable<string> HairSets() => Enumerable.Range(1, 4)
        .SelectMany(set => new[] { $"short hair (set {set})", $"long hair (set {set})", $"beard (set {set})" });

    private static readonly string[] Hats = { "cap", "wide-brimmed hat", "cap 2", "cap 3" };

    private static readonly string[] HeadMeshes = { "body", "bald scalp", "back of the head" };

    /// <summary>The bar patron (TMAN2.LMP): meshes 0-2 the body and head, 3-14 hair, 15-18 hats, 19 the tankard.</summary>
    private static readonly (string[] Meshes, string[] Options) BarPatron = (
        HeadMeshes.Concat(HairSets()).Concat(Hats).Append("tankard").ToArray(),
        new[] { "tankard" }.Concat(HairSets()).Concat(Hats).ToArray());

    /// <summary>The townsman (TMAN1.LMP, TownMale1): the bar patron's head pieces, with two more bodies in place of a tankard.</summary>
    private static readonly (string[] Meshes, string[] Options) Townsman = (
        HeadMeshes.Concat(HairSets()).Concat(Hats)
            .Concat(new[] { "second body", "bald scalp (second body)", "back of the head (second body)" })
            .Concat(new[] { "third body", "bald scalp (third body)", "back of the head (third body)" }).ToArray(),
        new[] { "second body", "third body" }.Concat(HairSets()).Concat(Hats).ToArray());

    private static readonly Dictionary<string, (string[] Meshes, string[] Options)> KnownModels =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["barpatron.vif"] = BarPatron,
            ["man1.vif"] = Townsman,
            ["man1_blue.vif"] = Townsman
        };
}
