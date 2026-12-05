using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace JetBlackEngineLib.Data.Video;

/// <summary>
/// The table that says where each chunk of a streamed menu video lies in its <c>.SMG</c> file: <c>water.bin</c>,
/// <c>trio.bin</c> and <c>empty.bin</c> in <c>PMAINMNU.LMP</c>.
///
/// <para>72-byte records: the chunk's name (64 bytes, zero-padded, such as <c>water001.m2v</c>), its place in the
/// file and its size (little-endian 32-bit). A last record with no name carries the file's total size as its place.
/// Each chunk is a complete MPEG-2 sequence (sequence header … end code); the room after it up to the next chunk is
/// zeros. Chunks start on 2048-byte (DVD sector) boundaries.</para>
/// </summary>
public sealed class StreamChunkTable
{
    public const int RecordSize = 72;
    public const int NameSize = 64;

    /// <summary>One chunk: its name, place in the stream file and size in bytes.</summary>
    public readonly record struct Chunk(string Name, int Offset, int Size);

    private readonly byte[] _raw;

    private StreamChunkTable(byte[] raw, List<Chunk> chunks, int fileSize)
    {
        _raw = raw;
        Chunks = chunks;
        FileSize = fileSize;
    }

    public IReadOnlyList<Chunk> Chunks { get; }

    /// <summary>The stream file's size as the table gives it.</summary>
    public int FileSize { get; }

    /// <summary>Reads a table; throws <see cref="InvalidDataException"/> if it isn't one.</summary>
    public static StreamChunkTable Parse(byte[] table)
    {
        if (table.Length < RecordSize || table.Length % RecordSize != 0)
            throw new InvalidDataException($"A stream table is a multiple of {RecordSize} bytes long; this is {table.Length}.");

        var chunks = new List<Chunk>();
        var fileSize = -1;
        for (var at = 0; at < table.Length; at += RecordSize)
        {
            var nameLength = Array.IndexOf(table, (byte)0, at, NameSize) is var z and >= 0 ? z - at : NameSize;
            var name = Encoding.ASCII.GetString(table, at, nameLength);
            var offset = BitConverter.ToInt32(table, at + NameSize);
            var size = BitConverter.ToInt32(table, at + NameSize + 4);
            if (name.Length == 0)
            {
                fileSize = offset;
                break;
            }

            if (offset < 0 || size <= 0) throw new InvalidDataException($"Chunk '{name}' has place {offset} and size {size}.");
            chunks.Add(new Chunk(name, offset, size));
        }

        if (chunks.Count == 0) throw new InvalidDataException("The stream table lists no chunks.");
        if (fileSize < 0)
        {
            var last = chunks[^1];
            fileSize = last.Offset + last.Size;
        }

        for (var i = 0; i < chunks.Count; i++)
        {
            var end = i + 1 < chunks.Count ? chunks[i + 1].Offset : fileSize;
            if (chunks[i].Offset + chunks[i].Size > end)
                throw new InvalidDataException($"Chunk '{chunks[i].Name}' runs into the next one.");
        }

        return new StreamChunkTable((byte[])table.Clone(), chunks, fileSize);
    }

    /// <summary>The room chunk <paramref name="index"/> has in the file: up to the next chunk, or the file's end.</summary>
    public int SlotSize(int index) =>
        (index + 1 < Chunks.Count ? Chunks[index + 1].Offset : FileSize) - Chunks[index].Offset;

    /// <summary>The table with new chunk sizes; everything else (names, places, the end record) as it was.</summary>
    public byte[] WithSizes(IReadOnlyList<int> sizes)
    {
        if (sizes.Count != Chunks.Count) throw new ArgumentException($"{Chunks.Count} sizes are needed.", nameof(sizes));
        var table = (byte[])_raw.Clone();
        for (var i = 0; i < sizes.Count; i++)
        {
            if (sizes[i] <= 0 || sizes[i] > SlotSize(i))
                throw new ArgumentOutOfRangeException(nameof(sizes), $"Chunk '{Chunks[i].Name}' has room for {SlotSize(i):N0} bytes, not {sizes[i]:N0}.");
            BitConverter.GetBytes(sizes[i]).CopyTo(table, (i * RecordSize) + NameSize + 4);
        }

        return table;
    }

    /// <summary>
    /// The stream file with <paramref name="chunks"/> in it: the same size and the same places as before, each
    /// chunk at its place and zeros after it.
    /// </summary>
    public byte[] BuildStreamFile(IReadOnlyList<byte[]> chunks)
    {
        if (chunks.Count != Chunks.Count) throw new ArgumentException($"{Chunks.Count} chunks are needed.", nameof(chunks));
        var file = new byte[FileSize];
        for (var i = 0; i < chunks.Count; i++)
        {
            if (chunks[i].Length > SlotSize(i))
                throw new ArgumentOutOfRangeException(nameof(chunks), $"Chunk '{Chunks[i].Name}' has room for {SlotSize(i):N0} bytes, not {chunks[i].Length:N0}.");
            chunks[i].CopyTo(file, Chunks[i].Offset);
        }

        return file;
    }

    /// <summary>The chunks' bytes as they are in <paramref name="streamFile"/>.</summary>
    public IReadOnlyList<byte[]> ReadChunks(byte[] streamFile)
    {
        var list = new List<byte[]>();
        foreach (var c in Chunks)
        {
            if (c.Offset + c.Size > streamFile.Length)
                throw new InvalidDataException($"Chunk '{c.Name}' lies past the end of the stream file ({streamFile.Length:N0} bytes).");
            list.Add(streamFile.AsSpan(c.Offset, c.Size).ToArray());
        }

        return list;
    }
}
