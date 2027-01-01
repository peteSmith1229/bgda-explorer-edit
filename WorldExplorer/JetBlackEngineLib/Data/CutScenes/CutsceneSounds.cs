// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/CutScenes/CutsceneSounds.cs
//
// What is heard in a cutscene. CutscenePlayback says which sound begins when, and how loud it is on either side; this finds the sounds and puts them
// together.
//
// The game plays three streams from the disc: the level's background (0), voices (1), and music or ambience (2). Everything else comes from the
// archives: the sounds of the movements, and steps. Those are heard from where they are: fully as far as 360 units from the camera, and not at all
// from 840 (FUN_001F3B98).
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Sound;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

public enum CutsceneSoundKind
{
    /// <summary>A line, or the narration.</summary>
    Voice,
    Music,

    /// <summary>One of the sounds a level has now and then by itself.</summary>
    Ambience,

    /// <summary>A sound a movement carries with it, or a step.</summary>
    Movement
}

/// <summary>A sound of a cutscene.</summary>
/// <param name="Name">The clip's name in the level's list of voices, or the file's in an archive.</param>
/// <param name="Clip">Where it is in the level's voice bank; null for one from an archive.</param>
/// <param name="Archive">The archive it is looked for in first; then comes fx.lmp.</param>
/// <param name="From">When it is heard, in seconds from the scene's start.</param>
/// <param name="To">When it is cut off, if it isn't over by then.</param>
/// <param name="Left">How loud it is on the left: 1 as it was recorded.</param>
public sealed record CutsceneSound(CutsceneSoundKind Kind, string Name, VoiceClip? Clip, string? Archive, double From, double To, double Left, double Right, double Pitch = 1);

/// <summary>The sounds of a level's cutscenes, read from its files as they are needed.</summary>
public sealed class CutsceneSounds
{
    /// <summary>The archive whose sounds are always there.</summary>
    public const string CommonArchive = "fx.lmp";

    /// <summary>How loud the game plays music and the level's background with its options as they come.</summary>
    public const double StreamVolume = 0.78125;

    /// <summary>Sounds are heard fully to here, and no more from there, in units from the camera.</summary>
    public const double Near = 360, Far = 840;

    private readonly CutsceneStage _stage;
    private readonly Func<VoiceClip, byte[]?> _bank;
    private readonly SoundClip? _background;
    private readonly Dictionary<(string Name, long Start), SoundClip?> _clips = new();
    private readonly Dictionary<(string Archive, string Name), SoundClip?> _files = new();

    /// <param name="bank">A clip's bytes from the level's voice bank, or null when they aren't there.</param>
    /// <param name="background">The level's background (.VA1), or null.</param>
    public CutsceneSounds(CutsceneStage stage, Func<VoiceClip, byte[]?> bank, SoundClip? background) => (_stage, _bank, _background) = (stage, bank, background);

    /// <summary>The scene's sounds together, and the names of those that weren't found.</summary>
    public (SoundMix Mix, IReadOnlyList<string> Missing) Of(CutscenePlayback playback)
    {
        var missing = new List<string>();
        var mixed = new List<MixedSound>();
        if (_background != null) mixed.Add(new MixedSound(_background, 0, playback.Seconds, StreamVolume, StreamVolume, Loops: true));
        foreach (var sound in playback.Sounds)
        {
            var clip = sound.Clip != null ? FromBank(sound) : FromArchive(sound.Archive ?? CommonArchive, sound.Name);
            if (clip != null) mixed.Add(new MixedSound(clip, sound.From, sound.To, sound.Left, sound.Right, sound.Pitch));
            else if (!missing.Contains(sound.Name)) missing.Add(sound.Name);
        }

        return (new SoundMix(mixed), missing);
    }

    private SoundClip? FromBank(CutsceneSound sound)
    {
        var key = (sound.Name, sound.Clip!.Start);
        if (_clips.TryGetValue(key, out var found)) return found;
        SoundClip? clip = null;
        try
        {
            if (sound.Clip.IsVoice && _bank(sound.Clip) is { Length: > 0 } bytes)
                clip = sound.Kind == CutsceneSoundKind.Voice ? SoundClip.Voice(bytes) : SoundClip.TwoChannels(bytes, SoundClip.BankRate);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // it isn't heard
        }

        return _clips[key] = clip;
    }

    private SoundClip? FromArchive(string archive, string name)
    {
        if (!name.EndsWith(".vag", StringComparison.OrdinalIgnoreCase)) name += ".vag";
        var key = (archive.ToLowerInvariant(), name.ToLowerInvariant());
        if (_files.TryGetValue(key, out var found)) return found;
        var bytes = _stage.Files.Bytes(archive, name) ?? _stage.Files.Bytes(CommonArchive, name);
        return _files[key] = bytes == null ? null : SoundClip.FromVag(bytes);
    }

    // ───────────────────────────── how loud, and which ─────────────────────────────

    /// <summary>How loud a sound is on either side from where the camera is, of 1 for as loud as it is (FUN_001F3B98, FUN_001F2198).</summary>
    public static (double Left, double Right) HeardAt(CutsceneView view, CutscenePoint place, double volume)
    {
        double x = place.X - view.Place.X, y = place.Y - view.Place.Y, z = place.Z - view.Place.Z;
        var far = Math.Sqrt(x * x + y * y + z * z);
        var loud = far > Near ? Math.Max(0, 1 - (far - Near) / (Far - Near)) : 1;
        var (ahead, up) = (view.Direction, view.Up);
        var side = x * (ahead.Y * up.Z - ahead.Z * up.Y) + y * (ahead.Z * up.X - ahead.X * up.Z) + z * (ahead.X * up.Y - ahead.Y * up.X);
        side = Math.Clamp(side / Far, -1, 1);
        return (Math.Min(1, loud * (1 - side) * volume), Math.Min(1, loud * (1 + side) * volume));
    }

    /// <summary>The game's table of twelfths of an octave, which it takes for half decibels as well (0x00446278).</summary>
    public static double Twelfths(double number) => Math.Pow(2, Math.Clamp(number, -64, 63) / 12);

    /// <summary>
    /// What a step sounds like in a level: the first of fx.lmp's files for its floor is this with a 1 behind it, and there are four (0x002ABE80, and the
    /// table of levels at 0x002AB2D8).
    /// </summary>
    public static string StepOf(string level)
    {
        var floor = Floors.FirstOrDefault(f => level.Contains(f.Level, StringComparison.OrdinalIgnoreCase)).Floor ?? "stone";
        return "fs_boot_" + floor;
    }

    private static readonly (string Level, string Floor)[] Floors =
    {
        ("tavern", "wd"), ("crypt1", "dirt"), ("crypt2", "dirt"), ("windwalk", "dirt"), ("minecamp", "dirt"), ("burneye1", "dirt"), ("burneye", "snow"),
        ("smlcave", "ice"), ("sigtower", "snow"), ("snowpeak", "snow"), ("burnfrst", "dirt"), ("icecave", "ice"), ("swamp", "dirt")
    };
}
