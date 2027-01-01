using System.IO;
using System.Text;

namespace JetBlackEngineLib.Data.Animation;

/// <summary>One sound of a movement: when it is heard, which one, and how.</summary>
/// <param name="Frame">60 to a second, the first is 0.</param>
/// <param name="Name">The sound's file, with or without its “.vag”: in the movement's own archive, or in fx.lmp, which is always loaded.</param>
/// <param name="Loudness">In decibels: 0 as it was recorded, less is quieter.</param>
/// <param name="Pitch">Higher or lower, 0 as it was recorded.</param>
/// <param name="Group">0 for a sound that is always heard. Of those with the same number, the game picks one each time.</param>
public sealed record AnimationSound(int Frame, string Name, int Loudness = 0, int Pitch = 0, int Group = 0)
{
    /// <summary>How many twelfths of an octave it can be higher or lower, picked anew each time.</summary>
    public int PitchVaries => Record is { } r ? Math.Max(0, (int)(sbyte)r[11]) : 0;

    /// <summary>How many decibels it can be louder or quieter, picked anew each time.</summary>
    public int LoudnessVaries => Record is { } r ? Math.Max(0, (int)(sbyte)r[13]) : 0;

    /// <summary>How many 60ths of a second later it can be, picked anew each time.</summary>
    public int LateBy => Record is { } r ? Math.Max(0, (int)(sbyte)r[14]) : 0;

    /// <summary>The record it was read from, for what isn't known: those bytes stay as they are.</summary>
    internal byte[]? Record { get; init; }

    public bool Equals(AnimationSound? o) => o != null && (Frame, Name, Loudness, Pitch, Group) == (o.Frame, o.Name, o.Loudness, o.Pitch, o.Group);
    public override int GetHashCode() => (Frame, Name, Loudness, Pitch, Group).GetHashCode();
}

// The sounds are the last thing in the file. +0x34: a table of {where the name is, 0}, ended by zeros, and the names after it. +0x38: 28 bytes a sound, in the
// order of their frames, ended by 0x7FFFFFFF: i32 frame, i16 which name (-2: a step), i16, u16 group, i8 pitch, u8, i8 loudness, the rest unknown. The byte at +0x3D has to be
// 2, as in every one of the game's files that has sounds: with another, the game throws loudness, pitch and groups away as it loads the file. The byte before
// it (+0x3C): of the files with the same number there, two at most are heard at a time; 0 for as many as there are. It stays as it is.
/// <summary>Reads the sounds of an animation file (.anm), and writes others into it. The movement isn't touched.</summary>
public static class AnimationSounds
{
    private const int NamesAt = 0x34, EventsAt = 0x38, KindAt = 0x3D, Kind = 2, RecordSize = 28;
    private const short StepNumber = -2;

    /// <summary>In place of a sound's name: the step the game picks itself. Only walks and runs have it (Ethon's, Karne's, the thieves').</summary>
    public const string Step = "(a step)";

    public const int LowestLoudness = -60, HighestLoudness = 6, LowestPitch = -48, HighestPitch = 48, MostSounds = 200, LongestName = 40;

    /// <summary>Why the file's sounds can't be read, or null when they can (it may have none).</summary>
    public static string? Problem(byte[] anm)
    {
        if (BgdaAnimation.Problem(anm) is { } problem) return problem;
        if (I32(anm, NamesAt) == 0) return null;
        const string other = "Its sounds aren't laid out as the game's are.";
        if (BgdaAnimation.SoundsOf(anm) is not { } table) return other;
        var names = Names(anm, table).Count;
        for (var o = I32(anm, EventsAt); o + RecordSize <= anm.Length && I32(anm, o) != int.MaxValue; o += RecordSize)
            if (BitConverter.ToInt16(anm, o + 4) is var which && which != StepNumber && (which < 0 || which >= names)) return other;
        return null;
    }

    public static IReadOnlyList<AnimationSound> Read(byte[] anm)
    {
        var sounds = new List<AnimationSound>();
        if (BgdaAnimation.SoundsOf(anm) is not { } table) return sounds;
        var names = Names(anm, table);
        for (var o = I32(anm, EventsAt); o + RecordSize <= anm.Length && I32(anm, o) != int.MaxValue; o += RecordSize)
        {
            var which = BitConverter.ToInt16(anm, o + 4);
            if (which != StepNumber && (which < 0 || which >= names.Count)) continue;
            var heard = anm[KindAt] == Kind;
            sounds.Add(new AnimationSound(I32(anm, o), which == StepNumber ? Step : names[which], heard ? (sbyte)anm[o + 12] : 0, heard ? (sbyte)anm[o + 10] : 0,
                heard ? BitConverter.ToUInt16(anm, o + 8) : 0) { Record = anm[o..(o + RecordSize)] });
        }

        return sounds;
    }

    private static List<string> Names(byte[] anm, int table)
    {
        var names = new List<string>();
        for (var o = table; I32(anm, o) is var at && at != 0; o += 8)
        {
            var end = Array.IndexOf(anm, (byte)0, at);
            names.Add(Encoding.Latin1.GetString(anm, at, (end < 0 ? anm.Length : end) - at));
        }

        return names;
    }

    /// <summary>What keeps these sounds from being written, or null.</summary>
    public static string? Problem(IReadOnlyCollection<AnimationSound> sounds)
    {
        if (sounds.Count > MostSounds) return $"There are {sounds.Count} sounds, and {MostSounds} at most can go in.";
        foreach (var s in sounds)
        {
            var what = s.Name.Length > 0 ? $"“{s.Name}”" : "One of the sounds";
            if (s.Name.Trim().Length == 0) return $"The sound at frame {s.Frame} has no name.";
            if (s.Name.Length > LongestName || s.Name.Any(c => c is < ' ' or > 'ÿ')) return $"{what} can't be a sound's name: {LongestName} plain characters at most.";
            if (s.Frame is < 0 or > 100_000) return $"{what} can't be heard at frame {s.Frame}.";
            if (s.Loudness is < LowestLoudness or > HighestLoudness) return $"{what}: the loudness goes from {LowestLoudness} to {HighestLoudness}.";
            if (s.Pitch is < LowestPitch or > HighestPitch) return $"{what}: the pitch goes from {LowestPitch} to {HighestPitch}.";
            if (s.Group is < 0 or > ushort.MaxValue) return $"{what}: the group goes from 0 to {ushort.MaxValue}.";
        }

        return null;
    }

    /// <summary>
    /// What to know about these sounds in a movement of <paramref name="frames"/> frames, whose archive has <paramref name="entries"/>. None of it keeps them
    /// from being written.
    /// </summary>
    public static IReadOnlyList<string> Notes(IReadOnlyCollection<AnimationSound> sounds, int frames, IEnumerable<string> entries)
    {
        var notes = new List<string>();
        var here = entries.Select(Plain).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var elsewhere = sounds.Select(s => s.Name).Where(n => n != Step && !here.Contains(Plain(n))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (elsewhere.Count > 0)
            notes.Add($"{string.Join(", ", elsewhere)} {(elsewhere.Count == 1 ? "isn't" : "aren't")} in this archive. The game then takes {(elsewhere.Count == 1 ? "it" : "them")} " +
                      "from fx.lmp, or stays silent when it isn't there either.");
        var late = sounds.Count(s => s.Frame >= frames);
        if (late > 0) notes.Add($"{late} {(late == 1 ? "comes" : "come")} after the movement's last frame ({frames - 1}): heard only when a level's script plays the file with " +
                                "soundSequence, which goes on to the last sound.");
        foreach (var g in sounds.Where(s => s.Group != 0).GroupBy(s => s.Group).Where(g => g.Count() == 1))
            notes.Add($"{g.First().Name} is alone in group {g.Key}: there's nothing to choose from.");
        return notes;
    }

    private static string Plain(string name) => name.EndsWith(".vag", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    /// <summary>The file with these sounds in place of its own. The same file comes back when they are the same.</summary>
    public static byte[] Write(byte[] anm, IReadOnlyCollection<AnimationSound> sounds)
    {
        if ((Problem(anm) ?? Problem(sounds)) is { } problem) throw new InvalidDataException(problem);
        if (sounds.SequenceEqual(Read(anm))) return (byte[])anm.Clone();
        var old = BgdaAnimation.SoundsOf(anm);
        var file = new List<byte>(old is { } from ? anm[..from] : anm);
        if (sounds.Count == 0)
        {
            var silent = file.ToArray();
            silent.AsSpan(NamesAt, 8).Clear();
            return silent;
        }

        Pad(file);
        var kept = old is { } table ? Names(anm, table) : new List<string>();
        var names = kept.Where(n => sounds.Any(s => s.Name == n)).Concat(sounds.OrderBy(s => s.Frame).Select(s => s.Name)).Where(n => n != Step).Distinct().ToList();
        int at = file.Count, text = at + 8 * (names.Count + 1);
        foreach (var n in names)
        {
            file.AddRange(BitConverter.GetBytes(text));
            file.AddRange(new byte[4]);
            text += n.Length + 1;
        }

        file.AddRange(new byte[8]);
        foreach (var n in names) file.AddRange(Encoding.Latin1.GetBytes(n + "\0"));
        Pad(file);
        var events = file.Count;
        foreach (var s in sounds.OrderBy(s => s.Frame))
        {
            var r = (byte[]?)s.Record?.Clone() ?? new byte[RecordSize];
            BitConverter.TryWriteBytes(r.AsSpan(0), s.Frame);
            BitConverter.TryWriteBytes(r.AsSpan(4), s.Name == Step ? StepNumber : (short)names.IndexOf(s.Name));
            BitConverter.TryWriteBytes(r.AsSpan(8), (ushort)s.Group);
            r[10] = (byte)(sbyte)s.Pitch;
            r[12] = (byte)(sbyte)s.Loudness;
            file.AddRange(r);
        }

        file.AddRange(BitConverter.GetBytes(int.MaxValue));
        var made = file.ToArray();
        BitConverter.TryWriteBytes(made.AsSpan(NamesAt), at);
        BitConverter.TryWriteBytes(made.AsSpan(EventsAt), events);
        made[KindAt] = Kind;
        return made;
    }

    private static void Pad(List<byte> file)
    {
        while (file.Count % 4 != 0) file.Add(0);
    }

    private static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);
}

/// <summary>A sound as it is typed in, for a table on the screen.</summary>
public sealed class AnimationSoundRow
{
    private readonly byte[]? _record;

    public AnimationSoundRow() { }

    public AnimationSoundRow(AnimationSound sound) =>
        (Frame, Name, Loudness, Pitch, Group, _record) = ($"{sound.Frame}", sound.Name, $"{sound.Loudness}", $"{sound.Pitch}", $"{sound.Group}", sound.Record);

    public string Frame { get; set; } = "0";
    public string Name { get; set; } = "";
    public string Loudness { get; set; } = "0";
    public string Pitch { get; set; } = "0";
    public string Group { get; set; } = "0";

    public AnimationSound Sound()
    {
        int Number(string text, string what) => string.IsNullOrWhiteSpace(text) ? 0
            : int.TryParse(text.Trim(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n
            : throw new FormatException($"“{text.Trim()}” isn't a whole number ({what} of {(string.IsNullOrWhiteSpace(Name) ? "a sound without a name" : Name.Trim())}).");
        return new AnimationSound(Number(Frame, "the frame"), Name.Trim(), Number(Loudness, "the loudness"), Number(Pitch, "the pitch"), Number(Group, "the group")) { Record = _record };
    }
}
