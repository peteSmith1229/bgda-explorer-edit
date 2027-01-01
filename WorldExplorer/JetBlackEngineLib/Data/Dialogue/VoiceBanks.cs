// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Dialogue/VoiceBanks.cs
//
// A level's voices: what is said in its dialogue and cutscenes, and the talking animations that go with it.
//
// They are not in the level's GOB but in five files beside it, the banks, one a language: TAVERN.VAT (English), .VBF (French), .VBG
// (German), .VBI (Italian) and .VBS (Spanish; when a language's file isn't on the disc the game reads the .VAT). Which clip is where is
// in a list in the level's archive: dialog.bin, f_dialog.bin, g_, i_ and s_dialog.bin, 68 bytes an entry: the clip's name (64 bytes)
// and where it starts in the bank. A clip runs to the next entry's start; the last entry has no name and holds the bank's length. Clips
// start on whole 2,048 byte sectors.
//
// A dialogue line names two clips (DialogueNode.Voice and Face). The game looks the voice (FUN_00187DA8) up in the list; the animation
// (0x001881E8-0x00188318) first in the speaker's own archive, then in the list; one that is in neither isn't played. Cutscenes play the
// clips in the list's order from the one they name, so the order of what is there is never changed: new clips go at the end.
//
// The clips are the PlayStation's ADPCM (voices one channel, music and ambience two; 23,977 samples a second, see SoundClip), and the game's .anm
// files; they are carried over as they are.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>A clip of a voice bank: a voice (.vag) or a talking animation (.anm).</summary>
public sealed record VoiceClip(string Name, long Start, int Length)
{
    public bool IsVoice => Name.EndsWith(".vag", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A level's list of the clips in one of its voice banks (dialog.bin and its four language files).</summary>
public sealed class VoiceList
{
    public const int EntrySize = 0x44, NameSize = 0x40, Sector = 0x800;

    /// <summary>The languages: the list's name in the level's archive, the bank's extension beside the GOB, and the language, in the order of
    /// <see cref="LevelText.Languages"/>.</summary>
    public static readonly IReadOnlyList<(string Entry, string Extension, string Language)> Languages = new[]
    {
        ("dialog.bin", ".VAT", "English"), ("f_dialog.bin", ".VBF", "French"), ("g_dialog.bin", ".VBG", "German"),
        ("i_dialog.bin", ".VBI", "Italian"), ("s_dialog.bin", ".VBS", "Spanish")
    };

    /// <summary>The entries as they are in the file, the nameless last one left out (names can have leftovers after their end).</summary>
    private readonly List<byte[]> _entries = new();

    private readonly byte[] _last;
    private readonly List<VoiceClip> _clips = new();

    private VoiceList(byte[] last) => _last = last;

    public IReadOnlyList<VoiceClip> Clips => _clips;

    /// <summary>The bank's length: where a new clip would start.</summary>
    public long End => BitConverter.ToUInt32(_last, NameSize);

    /// <summary>A list with no clips (what the game's levels without voices have).</summary>
    public static VoiceList Empty() => new(new byte[EntrySize]);

    /// <summary>Reads a list; throws <see cref="InvalidDataException"/> when it isn't one.</summary>
    public static VoiceList Read(byte[] data)
    {
        if (data.Length == 0) return Empty();
        if (data.Length % EntrySize != 0) throw new InvalidDataException($"Its length ({data.Length:N0}) isn't a whole number of {EntrySize}-byte entries.");
        var count = data.Length / EntrySize;
        var list = new VoiceList(data[^EntrySize..]);
        if (list._last[0] != 0) throw new InvalidDataException("Its last entry has a name; the game's have none there.");
        for (var i = 0; i < count - 1; i++)
        {
            var entry = data.AsSpan(i * EntrySize, EntrySize).ToArray();
            var start = BitConverter.ToUInt32(entry, NameSize);
            var next = BitConverter.ToUInt32(data, (i + 1) * EntrySize + NameSize);
            if (next < start) throw new InvalidDataException($"The clip after {NameOf(entry)} starts before it.");
            list._entries.Add(entry);
            list._clips.Add(new VoiceClip(NameOf(entry), start, checked((int)(next - start))));
        }

        return list;
    }

    private static string NameOf(byte[] entry)
    {
        var end = Array.IndexOf(entry, (byte)0, 0, NameSize);
        return Encoding.Latin1.GetString(entry, 0, end < 0 ? NameSize : end);
    }

    /// <summary>The clip of this name (exactly, as the game compares), or null.</summary>
    public VoiceClip? Find(string name) => _clips.FirstOrDefault(c => c.Name == name);

    /// <summary>Adds a clip after the others and says where it starts. Its length must be whole sectors.</summary>
    public VoiceClip Add(string name, int length)
    {
        if (name.Length is 0 or >= NameSize || name.Any(c => c is < '!' or > '~')) throw new ArgumentException($"\"{name}\" can't be a clip's name.");
        if (Find(name) != null) throw new ArgumentException($"The list has {name} already.");
        if (length <= 0 || length % Sector != 0) throw new ArgumentException($"{name} is {length:N0} bytes, which isn't whole sectors of {Sector:N0}.");
        if (End + length > uint.MaxValue) throw new ArgumentException("The voice bank would be too long.");
        var clip = new VoiceClip(name, End, length);
        var entry = new byte[EntrySize];
        Encoding.Latin1.GetBytes(name).CopyTo(entry, 0);
        BitConverter.GetBytes((uint)clip.Start).CopyTo(entry, NameSize);
        _entries.Add(entry);
        _clips.Add(clip);
        BitConverter.GetBytes((uint)(clip.Start + length)).CopyTo(_last, NameSize);
        return clip;
    }

    public byte[] ToArray()
    {
        var data = new byte[(_entries.Count + 1) * EntrySize];
        for (var i = 0; i < _entries.Count; i++) _entries[i].CopyTo(data, i * EntrySize);
        _last.CopyTo(data, _entries.Count * EntrySize);
        return data;
    }
}

/// <summary>
/// Clips added to an open level's lists and not yet in its banks: they are written beside the GOB when it is saved. What a list says is what
/// counts, so a change that was undone leaves nothing behind and one that was done again finds its clips here.
/// </summary>
public sealed class PendingVoices
{
    private readonly Dictionary<(string Extension, string Name, long Start), byte[]> _clips = new();

    public void Add(string extension, VoiceClip clip, byte[] bytes)
    {
        if (bytes.Length != clip.Length) throw new ArgumentException($"{clip.Name} is {bytes.Length:N0} bytes, not {clip.Length:N0}.");
        _clips[(extension, clip.Name, clip.Start)] = bytes;
    }

    /// <summary>The bytes of a clip that was added here and isn't in its bank yet, or null.</summary>
    public byte[]? Find(string extension, VoiceClip clip) =>
        _clips.TryGetValue((extension, clip.Name, clip.Start), out var bytes) && bytes.Length == clip.Length ? bytes : null;

    /// <summary>The clips of <paramref name="list"/> that were added here.</summary>
    private List<(VoiceClip Clip, byte[] Bytes)> Of(string extension, VoiceList list) => list.Clips
        .Select(c => (c, _clips.TryGetValue((extension, c.Name, c.Start), out var b) && b.Length == c.Length ? b : null))
        .Where(x => x.Item2 != null).Select(x => (x.c, x.Item2!)).ToList();

    /// <summary>The banks a save with these lists writes: (list's entry, extension). <paramref name="lists"/> gives a list's bytes by its entry's name.</summary>
    public IReadOnlyList<(string Entry, string Extension)> ToWrite(Func<string, byte[]?> lists) => VoiceList.Languages
        .Where(l => lists(l.Entry) is { } bytes && Of(l.Extension, VoiceList.Read(bytes)).Count > 0)
        .Select(l => (l.Entry, l.Extension)).ToList();

    /// <summary>
    /// Writes the banks of a level saved as <paramref name="savedGob"/>, opened from <paramref name="openedGob"/>: the clips added go after the
    /// opened level's own, in its banks, or in copies of them when it is saved somewhere else. A clip that is there already is written again.
    /// Gives the files written. Throws <see cref="IOException"/> (nothing of that bank changed) when the opened level's bank is needed and isn't
    /// there or is too short.
    /// </summary>
    public IReadOnlyList<string> Write(Func<string, byte[]?> lists, string openedGob, string savedGob)
    {
        var written = new List<string>();
        foreach (var (entry, extension) in ToWrite(lists))
        {
            var list = VoiceList.Read(lists(entry)!);
            var clips = Of(extension, list);
            var first = clips.Min(c => c.Clip.Start);
            var from = BankBeside(openedGob, extension);
            var to = BankBeside(savedGob, extension) ?? Path.ChangeExtension(savedGob, extension);
            if (from == null && first > 0)
                throw new IOException($"{Path.GetFileName(Path.ChangeExtension(openedGob, extension))} has to be beside the GOB: the level's own voices are in it.");
            if (from != null && new FileInfo(from).Length < first)
                throw new IOException($"{Path.GetFileName(from)} is shorter than the level's list says, so it isn't this level's.");

            var same = from != null && string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase);
            var work = same ? to : to + ".tmp";
            if (!same)
            {
                if (from != null) File.Copy(from, work, true);
                else File.WriteAllBytes(work, Array.Empty<byte>());
                File.SetAttributes(work, File.GetAttributes(work) & ~FileAttributes.ReadOnly); // (copied from a disc)
            }

            using (var stream = new FileStream(work, FileMode.Open, FileAccess.Write))
            {
                foreach (var (clip, bytes) in clips)
                {
                    stream.Position = clip.Start;
                    stream.Write(bytes);
                }

                stream.SetLength(list.End);
            }

            if (!same) File.Move(work, to, true);
            written.Add(to);
        }

        return written;
    }

    /// <summary>The bank beside a GOB (its extension in either case), or null when there is none.</summary>
    public static string? BankBeside(string gob, string extension)
    {
        foreach (var e in new[] { extension, extension.ToLowerInvariant() })
        {
            var path = Path.ChangeExtension(gob, e);
            if (File.Exists(path)) return path;
        }

        return null;
    }
}
