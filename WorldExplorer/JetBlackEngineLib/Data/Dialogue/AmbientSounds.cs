// ════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Dialogue/AmbientSounds.cs
//
// What is heard in a level by itself: the Tavern's chatter and the elfsong lady, the Town's cats, the thunder at the top of the tower.
//
// A level's archive has a text for it, ambient.bin, read when the level loads (FUN_001F3238). It is a list of groups, a line each:
//
//     ;elf spirit singing singles     whatever follows a semicolon is for people
//     1-30                            from so many seconds to so many between two of them (or one number; Crypt 1 has 115-30, which works too)
//     256                             a row of a table of loudness in the executable (0x002341D8), where every row is 1
//     5                               each time it is from no steps to twice this many quieter
//     elfsong_walla1_l.vag            the clips. One is picked each time, none again before all have been heard
//     elfsong_walla2_l.vag
//
// The clips are in the level's voice banks beside the GOB (VoiceBanks.cs), like the voices, and in the five lists of them. Every group counts
// its own seconds, but only while no other ambient clip is heard: they share one channel, which no conversation uses.
// ════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>Sounds that are heard in a level now and then, one of them at a time.</summary>
/// <param name="Title">What ambient.bin calls them, for people.</param>
/// <param name="From">Seconds between two: from here ...</param>
/// <param name="To">... to here, in either order.</param>
/// <param name="Row">The row of the executable's table of loudness (all its rows are the same).</param>
/// <param name="Quieter">Each time it is from no steps to twice this many quieter.</param>
/// <param name="Clips">The clips' names in the voice lists.</param>
public sealed record AmbientGroup(string Title, int From, int To, int Row, int Quieter, IReadOnlyList<string> Clips)
{
    public bool SameAs(AmbientGroup other) => this with { Clips = Array.Empty<string>() } == other with { Clips = Array.Empty<string>() } && Clips.SequenceEqual(other.Clips);
}

/// <summary>What taking ambient sounds to another level does to it (<see cref="AmbientSounds.Take"/>); nothing is changed until the caller does.</summary>
public sealed class AmbientTake
{
    /// <summary>The level's files, new or changed: ambient.bin and the voice lists.</summary>
    public List<(string Entry, byte[] Bytes)> Files { get; } = new();

    /// <summary>The clips for the voice banks: the bank's extension, the clip in its list and its bytes.</summary>
    public List<(string Extension, VoiceClip Clip, byte[] Bytes)> Clips { get; } = new();

    public List<string> Notes { get; } = new();
}

/// <summary>A level's ambient.bin.</summary>
public static class AmbientSounds
{
    public const string FileName = "ambient.bin";

    /// <summary>The room the game has: groups, clips in one, and letters in a clip's name.</summary>
    public const int MostGroups = 16, MostClips = 16, LongestName = 40;

    /// <summary>The groups, read as the game reads them.</summary>
    public static IReadOnlyList<AmbientGroup> Read(byte[]? file)
    {
        var groups = new List<AmbientGroup>();
        if (file == null) return groups;
        var end = Array.IndexOf(file, (byte)0);
        var lines = Encoding.Latin1.GetString(file, 0, end < 0 ? file.Length : end).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var title = "";
        for (var i = 0; i < lines.Length;)
        {
            if (lines[i][0] == ';')
            {
                title = lines[i++][1..].Trim();
                continue;
            }

            if (Seconds(lines[i]) is not { } seconds)
            {
                i++; // (the game passes over it too)
                continue;
            }

            i++;
            var numbers = new List<int>();
            var clips = new List<string>();
            for (; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line[0] == ';') continue;
                if (clips.Count == 0 && line.Trim().TakeWhile((c, k) => char.IsAsciiDigit(c) || k == 0 && c == '-').ToArray() is { Length: > 0 } digits &&
                    int.TryParse(new string(digits), out var number)) numbers.Add(number);
                else if (line.Contains(".vag", StringComparison.Ordinal)) clips.Add(line.Trim().Split(' ', '\t')[0]);
                else break;
            }

            // a comment after the last clip is the next group's
            var after = i - 1;
            groups.Add(new AmbientGroup(title, seconds.From, seconds.To, numbers.FirstOrDefault(), numbers.Count > 1 ? numbers[^1] : 0, clips));
            title = after >= 0 && lines[after][0] == ';' ? lines[after][1..].Trim() : "";
        }

        return groups;
    }

    private static (int From, int To)? Seconds(string line)
    {
        var parts = line.Trim().Split('-');
        if (parts.Length == 2 && int.TryParse(parts[0], out var from) && int.TryParse(parts[1], out var to)) return (from, to);
        return parts.Length == 1 && int.TryParse(parts[0], out var one) ? (one, one) : null;
    }

    /// <summary>The file for these groups. It ends in a zero: the game reads on until it meets one.</summary>
    public static byte[] Write(string level, IReadOnlyList<AmbientGroup> groups)
    {
        if (Problem(groups) is { } problem) throw new InvalidDataException(problem);
        var text = new StringBuilder(";" + level + "\r\n");
        foreach (var g in groups)
        {
            text.Append("\r\n");
            if (g.Title.Length > 0) text.Append(';').Append(g.Title).Append("\r\n");
            text.Append(g.From == g.To ? $"{g.From}" : $"{g.From}-{g.To}").Append("\r\n").Append(g.Row).Append("\r\n").Append(g.Quieter).Append("\r\n");
            foreach (var clip in g.Clips) text.Append(clip).Append("\r\n");
        }

        return Encoding.Latin1.GetBytes(text.Append('\0').ToString());
    }

    /// <summary>Why the game couldn't use these groups, or null.</summary>
    public static string? Problem(IReadOnlyList<AmbientGroup> groups)
    {
        if (groups.Count > MostGroups) return $"The game has room for {MostGroups} groups of sounds in a level; these are {groups.Count}.";
        foreach (var g in groups)
        {
            var name = g.Title.Length > 0 ? $"\u201c{g.Title}\u201d" : "A group without a name";
            if (g.Title.Any(c => c is < ' ' or > '\u00FF')) return $"{name}: the name can only have the letters of Western Europe, on one line.";
            if (g.From is < 0 or > 3600 || g.To is < 0 or > 3600) return $"{name}: the seconds have to be from 0 to 3600.";
            if (g.Row is < 0 or > 299) return $"{name}: {g.Row} isn't a row of the game's table.";
            if (g.Quieter is < 0 or > 32) return $"{name}: \u201cquieter\u201d has to be from 0 to 32.";
            if (g.Clips.Count is 0 or > MostClips) return $"{name}: it needs from 1 to {MostClips} clips, not {g.Clips.Count}.";
            if (g.Clips.FirstOrDefault(c => c.Length > LongestName || !c.EndsWith(".vag", StringComparison.Ordinal) || c.Any(x => x is <= ' ' or > '~' or ';')) is { } bad)
                return $"{name}: \u201c{bad}\u201d can't be a clip's name there.";
        }

        return null;
    }

    /// <summary>
    /// The groups that are heard once in a level and then never again: those with a single clip. The game takes back that a clip has been heard only when
    /// another of its group takes over, so a group needs two (the game's own levels have no group with one).
    /// </summary>
    public static IReadOnlyList<AmbientGroup> HeardOnce(IReadOnlyList<AmbientGroup> groups) => groups.Where(g => g.Clips.Distinct(StringComparer.Ordinal).Count() == 1).ToList();

    /// <summary>What a group is called in a sentence.</summary>
    public static string NameOf(AmbientGroup group) => group.Title.Length > 0 ? $"\u201c{group.Title}\u201d" : group.Clips.Count > 0 ? $"The group of {group.Clips[0]}" : "A group without a name";

    /// <summary>
    /// A clip's English bytes, to listen to: from what waits to be saved (<paramref name="pending"/>), else from the level's voice bank. Null when the
    /// level's list doesn't have it or the bank isn't there.
    /// </summary>
    public static byte[]? Clip(ConversationLevel level, string name, Func<string, VoiceClip, byte[]?>? pending = null)
    {
        var (entry, extension, _) = VoiceList.Languages[0];
        if (level.File(entry) is not { Length: > 0 } file || VoiceList.Read(file).Find(name) is not { IsVoice: true } clip) return null;
        if (pending?.Invoke(extension, clip) is { } waiting) return waiting;
        using var bank = level.OpenBank(extension);
        if (bank == null || clip.Start + clip.Length > bank.Length) return null;
        var bytes = new byte[clip.Length];
        bank.Position = clip.Start;
        bank.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    /// Makes these the ambient sounds of <paramref name="to"/>. Nothing is changed when they are its own already. The clips it doesn't have yet come from the banks of <paramref name="from"/>, each
    /// language's from its own, and go behind the level's own.
    /// </summary>
    public static AmbientTake Take(ConversationLevel? from, ConversationLevel to, IReadOnlyList<AmbientGroup> groups)
    {
        var take = new AmbientTake();
        var now = Read(to.File(FileName));
        var isChanged = now.Count != groups.Count || now.Zip(groups).Any(p => !p.First.SameAs(p.Second));
        if (isChanged) take.Files.Add((to.Files.Select(f => f.Name).FirstOrDefault(n => string.Equals(n, FileName, StringComparison.OrdinalIgnoreCase)) ?? FileName, Write(to.Name, groups)));
        var wanted = groups.SelectMany(g => g.Clips).ToHashSet(StringComparer.Ordinal);
        if (from != null)
        {
            var noBank = ConversationCopy.TakeClips(from, to, wanted, take.Clips, take.Files);
            if (noBank.Count > 0) take.Notes.Add($"No {string.Join(", ", noBank)} beside {from.Name}'s GOB, so those clips aren't taken.");
        }

        var english = VoiceList.Languages[0].Entry;
        var list = (take.Files.FirstOrDefault(f => f.Entry == english).Bytes ?? to.File(english)) is { } bytes ? VoiceList.Read(bytes) : VoiceList.Empty();
        var missing = wanted.Where(w => list.Find(w) == null).OrderBy(w => w, StringComparer.Ordinal).ToList();
        if (missing.Count > 0) take.Notes.Add($"{string.Join(", ", missing)} {(missing.Count == 1 ? "isn't" : "aren't")} in {to.Name}'s voice list, so nothing is heard when the game picks {(missing.Count == 1 ? "it" : "one of them")}.");
        return take;
    }
}
