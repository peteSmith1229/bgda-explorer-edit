// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/Us/BgdaUsVersion.cs
//
// The US game's engine file (SLUS_200.35), read and written through the EU one's (SLES_506.72) code.
//
// Everything in BgdaExecutable is written for the EU file: some two thousand addresses, the words that should be at them, and
// patches made of EU code. The US file is the same program built again: nearly every function and table is there, at another
// address, with other addresses inside it. So a US file isn't edited where it is:
//
//   Opening   makes the stock EU file from the stock US one (UsVersion.StockEu: the US file's words, put at their EU places, plus a
//             stored difference; exact, by its MD5) and, for a file WorldExplorer saved, puts the changes back in. That copy, "the EU
//             twin", is what BgdaExecutable and BgdaMonsters read and change. They need to know nothing about the US version.
//   Saving    takes the words of the twin that aren't the stock EU file's, and writes each at its US place in the stock US file,
//             with the addresses inside it converted (UsConverter). What can't be converted is refused and nothing is saved.
//
// A saved US file is the US game's file with its changes, then a record of them (SaveRecord): the words the changes replaced and the
// twin's changed words. The console loads the stretches its header names and never reads the record. With it, opening needs
// neither the disc's file nor any guessing: the original words go back, the MD5 must be the stock file's, and the twin's words go in. A
// US file that is neither the disc's nor WorldExplorer's (or that something else has changed since) can't be opened.
//
// us_version.bin (made by tools/us-version/make_us_version.py) holds the map of addresses and the stored difference.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Which of the game's PlayStation 2 versions an engine file is.</summary>
public enum BgdaVersion
{
    /// <summary>The EU (PAL) version, SLES_506.72: 50 frames a second.</summary>
    Eu,

    /// <summary>The US (NTSC) version, SLUS_200.35: 60 frames a second.</summary>
    Us
}

/// <summary>A US engine file that is open: the file as it is on the disc. Its changes are in the EU twin that goes with it.</summary>
internal sealed record UsFile(byte[] Stock);

internal static class UsVersion
{
    public const string FileName = "SLUS_200.35";

    /// <summary>The stock US file's length and MD5, and the stock EU file's MD5.</summary>
    public const int StockLength = 3418328;
    public const string StockMd5 = "73da8b3558048b919041053f2ac3c565", StockEuMd5 = "34874fe1aaed80fe52ad3911a7f304aa";

    /// <summary>An address in memory less this is its place in the file, in both versions (in the US file for its first segment, which is everything but the loading screen).</summary>
    public const int VaToFile = 0xFF000;

    // the US file's second segment, the loading screen: no EU build has a segment there
    private const uint LoadingScreenVa = 0x01800000, LoadingScreenFile = 0x00226000;

    // ═══════════════════════════════ the map ═══════════════════════════════

    private sealed class Data
    {
        public int EuLength, EuGp, UsGp, EuMemoryEnd;
        public int[] Start = Array.Empty<int>(), End = Array.Empty<int>(), Us = Array.Empty<int>();
        public Dictionary<int, int> Functions = new();
        public HashSet<int> Differs = new();
        public uint[] Difference = Array.Empty<uint>();
    }

    private static readonly Lazy<Data> Map = new(ReadData);

    private static Data ReadData()
    {
        const string resource = "JetBlackEngineLib.Data.Executable.Us.us_version.bin";
        using var packed = typeof(UsVersion).Assembly.GetManifestResourceStream(resource)
                           ?? throw new InvalidDataException($"WorldExplorer's {resource} is missing.");
        using var unpacked = new MemoryStream();
        using (var inflate = new DeflateStream(packed, CompressionMode.Decompress)) inflate.CopyTo(unpacked);
        var words = new uint[unpacked.Length / 4];
        Buffer.BlockCopy(unpacked.GetBuffer(), 0, words, 0, words.Length * 4);
        var at = 0;
        int Next() => unchecked((int)words[at++]);
        if (Next() != 0x53554557 || Next() != 1) throw new InvalidDataException($"WorldExplorer's {resource} isn't the one this version reads.");
        var d = new Data { EuLength = Next() };
        if (Next() != StockLength) throw new InvalidDataException($"WorldExplorer's {resource} is for another file.");
        (d.EuGp, d.UsGp, d.EuMemoryEnd) = (Next(), Next(), Next());
        var n = Next();
        (d.Start, d.End, d.Us) = (new int[n], new int[n], new int[n]);
        for (var i = 0; i < n; i++) (d.Start[i], d.End[i], d.Us[i]) = (Next(), Next(), Next());
        for (var left = Next(); left > 0; left--) d.Functions.Add(Next(), Next());
        var va = 0;
        for (var left = Next(); left > 0; left--) d.Differs.Add(va += 4 * Next());
        d.Difference = words[at..];
        if (d.Difference.Length != d.EuLength / 4) throw new InvalidDataException($"WorldExplorer's {resource} is cut short.");
        return d;
    }

    /// <summary>Where the US game has what the EU game has at <paramref name="va"/>, or null when it has nothing like it.</summary>
    public static int? ToUs(int va)
    {
        var d = Map.Value;
        if (d.Functions.TryGetValue(va, out var function)) return function == 0 ? null : function;
        var i = Array.BinarySearch(d.Start, va);
        if (i < 0) i = ~i - 1;
        return i >= 0 && va < d.End[i] ? d.Us[i] + va - d.Start[i] : null;
    }

    /// <summary>As <see cref="ToUs(int)"/>, for a place in the two files (0x1000 and on).</summary>
    public static int? FileToUs(int offset) => ToUs(offset + VaToFile) - VaToFile;

    /// <summary>Whether the US game has another number or instruction at this address's place (50 and 60 frames a second, mostly).</summary>
    public static bool Differs(int va) => Map.Value.Differs.Contains(va);

    public static int EuGp => Map.Value.EuGp;
    public static int UsGp => Map.Value.UsGp;

    /// <summary>Whether a word could be an address in the EU game's memory.</summary>
    public static bool IsEuAddress(uint word) => word >= 0x00100000 && word < (uint)Map.Value.EuMemoryEnd;

    // ═══════════════════════════════ the stock EU file ═══════════════════════════════

    private static byte[]? _stockEu;

    /// <summary>The stock EU file, once a US file has been opened (it is made from it). Not to be changed: <see cref="Open"/> gives copies.</summary>
    public static byte[] StockEu => _stockEu ?? throw new InvalidOperationException("No US file has been opened.");

    private static byte[] MakeStockEu(byte[] us)
    {
        if (_stockEu != null) return _stockEu;
        var d = Map.Value;
        var eu = new byte[d.EuLength];
        for (var i = 0; i < d.Start.Length; i++)
        {
            var from = d.Start[i] - VaToFile;
            var to = Math.Min(d.End[i] - VaToFile, eu.Length);
            if (from < to) Array.Copy(us, d.Us[i] - VaToFile, eu, from, to - from);
        }

        for (var i = 0; i < d.Difference.Length; i++)
        {
            if (d.Difference[i] != 0) BitConverter.GetBytes(unchecked(BitConverter.ToUInt32(eu, 4 * i) + d.Difference[i])).CopyTo(eu, 4 * i);
        }

        if (Md5(eu) != StockEuMd5) throw new InvalidDataException("WorldExplorer's data for the US version is damaged.");
        return _stockEu = eu;
    }

    private static string Md5(ReadOnlySpan<byte> data) => Convert.ToHexString(MD5.HashData(data)).ToLowerInvariant();

    // ═══════════════════════════════ opening ═══════════════════════════════

    /// <summary>Whether this is the US game's engine file, changed or not (by its header: only the US game has a loading screen in it).</summary>
    public static bool Is(byte[] data) =>
        data.Length >= StockLength && data[0] == 0x7F && data[1] == (byte)'E' && data[2] == (byte)'L' && data[3] == (byte)'F' &&
        BitConverter.ToInt32(data, 28) == 52 && BitConverter.ToUInt16(data, 44) == 2 &&
        BitConverter.ToUInt32(data, 52 + 32 + 4) == LoadingScreenFile && BitConverter.ToUInt32(data, 52 + 32 + 8) == LoadingScreenVa;

    /// <summary>
    /// The US file's disc version and its EU twin with the file's changes in. Throws <see cref="NotSupportedException"/>, saying what to do,
    /// for a US file that isn't the disc's and that WorldExplorer didn't save as it is now.
    /// </summary>
    public static (UsFile File, byte[] Twin) Open(byte[] data)
    {
        if (data.Length == StockLength && Md5(data) == StockMd5)
        {
            var stockFile = (byte[])data.Clone();
            return (new UsFile(stockFile), (byte[])MakeStockEu(stockFile).Clone());
        }

        if (SaveRecord.Read(data) is not { } record)
            throw new NotSupportedException(
                $"This is the US version ({FileName}), but not as it is on the disc, and WorldExplorer didn't save it. WorldExplorer can open the US " +
                "engine file from the disc, or one it saved itself. Open the one from the disc and make your changes there.");
        var stock = data[..StockLength];
        if (Md5(stock) != record.SavedMd5)
            throw new NotSupportedException(
                $"WorldExplorer saved this US engine file ({FileName}), but something else has changed it since, so WorldExplorer can't tell what is in " +
                "it. Open the file as WorldExplorer saved it, or the one from the disc.");
        foreach (var (at, word) in record.Replaced) BitConverter.GetBytes(word).CopyTo(stock, at);
        if (Md5(stock) != StockMd5) throw new NotSupportedException($"This US engine file ({FileName}) has a damaged record of its changes, so it can't be opened.");
        var twin = (byte[])MakeStockEu(stock).Clone();
        foreach (var (at, word) in record.Changed)
        {
            if (at < 0 || at > twin.Length - 4) throw new NotSupportedException($"This US engine file ({FileName}) has a damaged record of its changes, so it can't be opened.");
            BitConverter.GetBytes(word).CopyTo(twin, at);
        }

        return (new UsFile(stock), twin);
    }

    // ═══════════════════════════════ saving ═══════════════════════════════

    /// <summary>
    /// The US file for this twin: the stock US file with the twin's changes converted, and the record of them. Every US file gets the EU
    /// version's room for saved state (<see cref="StateRoom"/>). Throws <see cref="UsConversionException"/> when a change can't be converted.
    /// </summary>
    public static byte[] Save(UsFile file, byte[] twin, UsShape shape)
    {
        var us = (byte[])file.Stock.Clone();
        foreach (var (at, word) in StateRoom()) BitConverter.GetBytes(word).CopyTo(us, at);
        UsConverter.Convert(StockEu, twin, file.Stock, us, shape);
        return SaveRecord.Append(us, WordsThatDiffer(us, file.Stock), WordsThatDiffer(StockEu, twin));
    }

    /// <summary>Where two files of the same length differ, word by word: the place, and <paramref name="b"/>'s word there.</summary>
    private static List<(int At, uint Word)> WordsThatDiffer(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) throw new UsConversionException("the changes make the file longer or shorter");
        var list = new List<(int, uint)>();
        for (var i = 0; i + 4 <= a.Length; i += 4)
        {
            var word = BitConverter.ToUInt32(b, i);
            if (BitConverter.ToUInt32(a, i) != word) list.Add((i, word));
        }

        return list;
    }

    // the EU game's act lists: how many levels each act has, and where its list is ({name, bytes of saved state} each)
    private static readonly (int List, int Levels)[] ActLists = { (0x002AFFF8, 11), (0x002B0050, 19), (0x002B00E8, 9), (0x002B0130, 7) };

    /// <summary>
    /// The EU game's room for each level's saved state, for the US act lists: 26 of the 46 levels have 2,000 to 6,000 bytes less in the US
    /// game, too little for a level made for the EU one (a Tavern with one more person in it). The room comes from an area that is
    /// the same size in both games and that Act 2 fills in both, so it costs no memory and a save stays the same size; a save made
    /// before keeps the room it was made with for the levels it holds.
    /// </summary>
    private static IEnumerable<(int UsFileOffset, uint Word)> StateRoom()
    {
        foreach (var (list, levels) in ActLists)
        {
            for (var i = 0; i < levels; i++)
            {
                var va = list + 8 * i + 4;
                yield return (ToUs(va)!.Value - VaToFile, BitConverter.ToUInt32(StockEu, va - VaToFile));
            }
        }
    }
}

/// <summary>
/// What WorldExplorer puts after the US engine file it saves: "WorldExplorer US", 1, the MD5 of the file before it, then, compressed,
/// the words its changes replaced and the EU twin's changed words, each list as a count and (place in the file, word) pairs.
/// </summary>
internal static class SaveRecord
{
    private static readonly byte[] Magic = System.Text.Encoding.ASCII.GetBytes("WorldExplorer US");
    private const int Version = 1, HeaderLength = 16 + 4 + 16 + 4;

    public static byte[] Append(byte[] us, IReadOnlyList<(int At, uint Word)> replaced, IReadOnlyList<(int At, uint Word)> changed)
    {
        using var lists = new MemoryStream();
        using (var w = new BinaryWriter(new DeflateStream(lists, CompressionLevel.SmallestSize)))
        {
            foreach (var list in new[] { replaced, changed })
            {
                w.Write(list.Count);
                foreach (var (at, word) in list)
                {
                    w.Write(at);
                    w.Write(word);
                }
            }
        }

        var packed = lists.ToArray();
        using var file = new MemoryStream();
        using (var w = new BinaryWriter(file))
        {
            w.Write(us);
            w.Write(Magic);
            w.Write(Version);
            w.Write(MD5.HashData(us));
            w.Write(packed.Length);
            w.Write(packed);
            while (file.Length % 16 != 0) w.Write((byte)0);
        }

        return file.ToArray();
    }

    /// <summary>The record after the US file, or null when there is none (or none that can be read).</summary>
    public static (string SavedMd5, List<(int At, uint Word)> Replaced, List<(int At, uint Word)> Changed)? Read(byte[] data)
    {
        const int start = UsVersion.StockLength;
        if (data.Length < start + HeaderLength || !data.AsSpan(start, Magic.Length).SequenceEqual(Magic)) return null;
        try
        {
            using var r = new BinaryReader(new MemoryStream(data, start + Magic.Length, data.Length - start - Magic.Length));
            if (r.ReadInt32() != Version)
                throw new NotSupportedException($"This US engine file ({UsVersion.FileName}) was saved by a newer WorldExplorer. Open it with that one.");
            var md5 = Convert.ToHexString(r.ReadBytes(16)).ToLowerInvariant();
            var packed = r.ReadBytes(r.ReadInt32());
            using var lists = new BinaryReader(new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress));
            var both = new List<(int, uint)>[2];
            for (var k = 0; k < 2; k++)
            {
                both[k] = new List<(int, uint)>();
                for (var left = lists.ReadInt32(); left > 0; left--)
                {
                    var at = lists.ReadInt32();
                    if (at < 0 || at > start - 4) return null;
                    both[k].Add((at, lists.ReadUInt32()));
                }
            }

            return (md5, both[0], both[1]);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException)
        {
            return null;
        }
    }
}
