/*  Copyright (C) 2012 Ian Brown

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.DataContainers;

/// <summary>
/// Serialises an <see cref="LmpFile"/> (including any pending edits, deletions,
/// and additions) back to the on-disk binary format.
///
/// <para><b>BGDA / BoS on-disk layout (default):</b></para>
/// <code>
///   [4]        numEntries  (int32 LE)
///   [n × 64]   directory — one 64-byte slot per entry:
///                [0..55]  null-terminated ASCII filename (max 55 chars + NUL)
///                [56..59] dataOffset — byte offset from the start of the file (int32 LE)
///                [60..63] dataLength (int32 LE)
///   [variable] entry data blobs, in directory order, each starting at a
///              multiple of 128 (0x80); an empty file still takes a slot of its own
/// </code>
///
/// <para>
/// <b>Why every file needs a start of its own:</b> when the game loads an
/// archive (FUN_001390E8) it treats an entry whose file doesn't start past
/// every earlier entry's as a second name for an earlier file, and never hands
/// it to its type's setup code. The game's own archives give an empty file
/// (the empty script.scr of Town, Windwalk, the Towers...) a 0x80 slot, so the
/// .world after it starts later. Packed at the same offset, the .world is never
/// set up: its pointers stay file offsets and the level hangs on its loading
/// screen, in the texture streamer (FUN_00142A08).
/// </para>
///
/// <para><b>RTA / JLH on-disk layout:</b></para>
/// <code>
///   [4]        numEntries  (int32 LE)
///   [n × 12]   directory entries:
///                [0..3]   stringOffset — byte offset within file to the null-terminated filename (int32 LE)
///                [4..7]   dataOffset   — byte offset within file to entry data (int32 LE)
///                [8..11]  dataLength   (int32 LE)
///   [variable] null-terminated filename strings, packed sequentially
///   [variable] entry data blobs, 4-byte aligned
/// </code>
///
/// <para>
/// <b>Round-trip note:</b> this writer always produces a <em>standalone</em> LMP
/// (start-offset = 0). Embedded LMPs inside GOB archives carry an additional
/// base offset that offsets all directory pointers. If you need to re-embed a
/// repacked LMP into an existing GOB you must adjust the GOB entry length and,
/// for BGDA-format GOBs, patch its own directory entry size field accordingly.
/// </para>
/// </summary>
public static class LmpWriter
{
    private const int BgdaHeaderEntryBytes = 64;
    private const int BgdaFilenameSizeBytes = 56; // 55 usable chars + NUL
    private const int RtaDirectoryEntryBytes = 12;

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    /// <summary>
    /// Packs <paramref name="lmpFile"/> — applying any pending edits, deletions,
    /// and additions — and returns the resulting byte array ready to be written
    /// to disk.  If the archive has no pending edits its original bytes are
    /// returned verbatim.
    /// </summary>
    public static byte[] Pack(LmpFile lmpFile)
    {
        // Untouched archive → byte-identical copy, no re-pack.
        if (!lmpFile.IsDirty)
            return lmpFile.GetRawData();
 
        // Defensive: the directory is lazily loaded by the tree view; make sure
        // it is populated before building the effective entry list, otherwise
        // the original entries would be silently dropped.
        lmpFile.EnsureDirectory();
 
        var entries = BuildEffectiveEntries(lmpFile);
        if (lmpFile.EngineVersion is EngineVersion.ReturnToArms or EngineVersion.JusticeLeagueHeroes) return PackRta(entries);

        // Files the archive stores once under two names (EQUIPMNT.LMP's pickup_padded_body.vif is pickup_leather_body.vif's
        // bytes, 16 such) stay stored once while neither name is edited: the game takes an entry that starts where an earlier
        // one does for a second name of that file, and keeps the archive in memory, so a second copy would only cost memory.
        // Names of one such file that are all given the same new bytes stay one file too (scimitar_sword2.vif and
        // scimitar_sword3.vif replaced by one new model); files that weren't shared never become shared.
        var original = new Dictionary<string, int>(StringComparer.Ordinal);
        var startOf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, info) in lmpFile.Directory)
        {
            if (lmpFile.PendingDeletions.Contains(name) || lmpFile.IsAdded(name) || NeedsItsOwnCopy(name)) continue;
            startOf[name] = info.StartOffset;
            if (!lmpFile.PendingEdits.ContainsKey(name)) original[name] = info.StartOffset;
        }

        // A name added as a second one of a file (LmpFile.AddSecondName) starts where that file does, whether the file was in
        // the archive before or is new itself.
        var newFile = 0;
        foreach (var (name, _) in lmpFile.PendingAdditions)
        {
            if (NeedsItsOwnCopy(name) || lmpFile.SecondNameOf(name) is not { } first) continue;
            if (original.TryGetValue(first, out var start)) original[name] = start;
            else
            {
                if (!startOf.TryGetValue(first, out var group)) startOf[first] = group = --newFile;
                startOf[name] = group;
            }
        }

        return PackBgda(entries, original, startOf);
    }

    /// <summary>
    /// True for a file that may not share its bytes with another name, whatever the archive had: a <c>.uni</c>, a level's texts.
    /// When heroes leave a level the game takes the texts out of its table file by file (FUN_00139608), and for a key that the
    /// file before has already taken out it searches for ever (FUN_0013B4E0): a black screen.
    /// </summary>
    public static bool NeedsItsOwnCopy(string name) => name.EndsWith(".uni", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Packs an arbitrary ordered list of (name, data) pairs into a new LMP
    /// binary using the encoding appropriate for <paramref name="version"/>.
    /// </summary>
    public static byte[] PackEntries(EngineVersion version,
                                     IList<(string Name, byte[] Data)> entries)
    {
        return version is EngineVersion.ReturnToArms or EngineVersion.JusticeLeagueHeroes
            ? PackRta(entries)
            : PackBgda(entries);
    }

    // -------------------------------------------------------------------------
    // Internal helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Merges the original archive directory with pending edits/deletions/
    /// additions into a flat ordered list of (name, bytes) pairs. The game finds
    /// an entry by binary search, so an archive in name order stays in name
    /// order: a new entry goes where its name sorts, not at the end.
    /// </summary>
    private static List<(string Name, byte[] Data)> BuildEffectiveEntries(LmpFile src)
    {
        var names = src.EffectiveEntryNames();
        var result = new List<(string Name, byte[] Data)>(names.Count);
        foreach (var name in names)
        {
            result.Add((name, src.GetEntryBytes(name)!));
        }

        return result;
    }

    // ---- BGDA / BoS format --------------------------------------------------

    private const int BgdaEntryAlignment = 128;   // matches original BGDA LMP layout
    private static int Align(int v, int a) => (v + a - 1) & ~(a - 1);
 
    /// <param name="original">
    /// Unedited entries' starts in the archive they come from: an entry that started where an earlier one did starts where
    /// that one now does (one copy of the bytes, as the game's own archives share files).
    /// </param>
    /// <param name="startOf">
    /// Every kept entry's start in the archive it comes from, edited ones too: an edited entry whose bytes are an earlier
    /// edited entry's of the same original file shares that entry's copy.
    /// </param>
    private static byte[] PackBgda(IList<(string Name, byte[] Data)> entries, IReadOnlyDictionary<string, int>? original = null,
                                   IReadOnlyDictionary<string, int>? startOf = null)
    {
        var n = entries.Count;
        var dirSize = 4 + n * BgdaHeaderEntryBytes;
 
        var dataOffsets = new int[n];
        var shared = new bool[n];
        var placed = new Dictionary<int, (int Offset, int Length)>();   // original start -> new start
        var editedOf = new Dictionary<int, (int Offset, byte[] Data)>(); // original start -> its first edited name's copy
        var cursor    = Align(dirSize, BgdaEntryAlignment);   // first entry 128-aligned
        var totalSize = cursor;
        for (var i = 0; i < n; i++)
        {
            if (original != null && original.TryGetValue(entries[i].Name, out var from))
            {
                if (placed.TryGetValue(from, out var earlier) && earlier.Length == entries[i].Data.Length)
                {
                    dataOffsets[i] = earlier.Offset;
                    shared[i] = true;
                    continue;
                }

                placed[from] = (cursor, entries[i].Data.Length);
            }
            else if (startOf != null && startOf.TryGetValue(entries[i].Name, out var was))
            {
                if (editedOf.TryGetValue(was, out var same) && entries[i].Data.Length > 0
                    && same.Data.AsSpan().SequenceEqual(entries[i].Data))
                {
                    dataOffsets[i] = same.Offset;
                    shared[i] = true;
                    continue;
                }

                editedOf.TryAdd(was, (cursor, entries[i].Data));
            }

            dataOffsets[i] = cursor;
            var end        = cursor + entries[i].Data.Length;
            totalSize      = end;                             // last entry's true end
            // Next entry start. An empty file still takes a 0x80 slot, as in the
            // game's archives: the next file must start past this one, or the
            // game takes it for another name of this file and never sets it up.
            cursor         = Align(Math.Max(end, cursor + 1), BgdaEntryAlignment);
        }
 
        var result = new byte[totalSize];                     // no trailing pad
 
        BitConverter.GetBytes(n).CopyTo(result, 0);
 
        for (var i = 0; i < n; i++)
        {
            var headerOff = 4 + i * BgdaHeaderEntryBytes;
            var nameBytes = Encoding.ASCII.GetBytes(entries[i].Name);
            var copyLen   = Math.Min(nameBytes.Length, BgdaFilenameSizeBytes - 1);
            Array.Copy(nameBytes, 0, result, headerOff, copyLen);
 
            BitConverter.GetBytes(dataOffsets[i]).CopyTo(result, headerOff + 56);
            BitConverter.GetBytes(entries[i].Data.Length).CopyTo(result, headerOff + 60);
 
            if (!shared[i]) entries[i].Data.CopyTo(result, dataOffsets[i]);
        }
 
        return result;
    }

    // ---- RTA / JLH format ---------------------------------------------------

    private static byte[] PackRta(IList<(string Name, byte[] Data)> entries)
    {
        var n = entries.Count;

        // Build string table and record each name's offset within it.
        var stringOffsets = new int[n];
        var stringBytes   = new List<byte>();
        for (var i = 0; i < n; i++)
        {
            stringOffsets[i] = stringBytes.Count;
            stringBytes.AddRange(Encoding.ASCII.GetBytes(entries[i].Name));
            stringBytes.Add(0); // NUL terminator
        }
        var stringTable = stringBytes.ToArray();

        // Layout:
        //   [4]               numEntries
        //   [n * 12]          directory
        //   [stringTable]     packed filenames
        //   (padding to 4)
        //   [data blobs]      4-byte aligned

        var entriesBlockStart = 4;
        var stringBlockStart  = entriesBlockStart + n * RtaDirectoryEntryBytes;
        var dataBlockStart    = Align4(stringBlockStart + stringTable.Length);

        var dataOffsets = new int[n];
        var cursor = dataBlockStart;
        for (var i = 0; i < n; i++)
        {
            dataOffsets[i] = cursor;
            cursor += entries[i].Data.Length;
            cursor = Align4(cursor);
        }

        var result = new byte[cursor];

        // Entry count
        BitConverter.GetBytes(n).CopyTo(result, 0);

        for (var i = 0; i < n; i++)
        {
            var slotOff = entriesBlockStart + i * RtaDirectoryEntryBytes;
            // String offset = absolute position within new file
            BitConverter.GetBytes(stringBlockStart + stringOffsets[i]).CopyTo(result, slotOff);
            BitConverter.GetBytes(dataOffsets[i]).CopyTo(result, slotOff + 4);
            BitConverter.GetBytes(entries[i].Data.Length).CopyTo(result, slotOff + 8);

            // Payload
            entries[i].Data.CopyTo(result, dataOffsets[i]);
        }

        // String table
        stringTable.CopyTo(result, stringBlockStart);

        return result;
    }

    // ---- Utility ------------------------------------------------------------

    private static int Align4(int v) => (v + 3) & ~3;
}
