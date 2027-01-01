using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Data.CutScenes;

/// <summary>The sounds a movement carries with it.</summary>
/// <param name="Archive">The archive it is in, where its sounds are looked for first.</param>
/// <param name="Kind">Of the movements with the same number here, two at most are heard in a frame; 0 for as many as there are.</param>
public sealed record MovementSounds(string Archive, int Kind, IReadOnlyList<AnimationSound> Sounds);

/// <summary>
/// The archives a cutscene's people come from: their files, and their movements, each read once. Where an archive is (in the level's GOB, or beside
/// it, or in the game's data folder) is the caller's to say.
/// </summary>
public sealed class CutsceneFiles
{
    private readonly Func<string, LmpFile?> _find;
    private readonly Dictionary<string, LmpFile?> _archives = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Archive, string Name), BgdaAnimation?> _movements = new();
    private readonly Dictionary<BgdaAnimation, MovementSounds> _sounds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Dictionary<int, string>> _hashes = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="find">An archive by its name ("karne.lmp"), or null when there is none.</param>
    public CutsceneFiles(Func<string, LmpFile?> find) => _find = find;

    public LmpFile? Archive(string name)
    {
        if (_archives.TryGetValue(name, out var found)) return found;
        LmpFile? archive = null;
        try
        {
            archive = _find(name);
            if (archive is { Directory.Count: 0 }) archive.ReadDirectory();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or IndexOutOfRangeException)
        {
            // one that can't be read is as good as none
        }

        return _archives[name] = archive;
    }

    /// <summary>A file of an archive, or null.</summary>
    public byte[]? Bytes(string archive, string name) => Archive(archive)?.GetEntryBytes(name);

    /// <summary>A movement of an archive by its file's name, or null when it isn't there or can't be read.</summary>
    public BgdaAnimation? Movement(string archive, string? name)
    {
        if (name == null) return null;
        var key = (archive.ToLowerInvariant(), name);
        if (_movements.TryGetValue(key, out var found)) return found;
        BgdaAnimation? movement = null;
        try
        {
            if (Bytes(archive, name) is { } bytes)
            {
                movement = BgdaAnimation.Read(bytes);
                if (AnimationSounds.Read(bytes) is { Count: > 0 } sounds) _sounds[movement] = new MovementSounds(archive, bytes[0x3C], sounds);
            }
        }
        catch (InvalidDataException)
        {
            // not one of the game's: nothing is played
        }

        return _movements[key] = movement;
    }

    /// <summary>The sounds of a movement that was read here, or null when it has none.</summary>
    public MovementSounds? SoundsOf(BgdaAnimation movement) => _sounds.GetValueOrDefault(movement);

    /// <summary>A movement by the number a "Play animation" keyframe has for it (<see cref="CutsceneAnimations.Hash"/>).</summary>
    public BgdaAnimation? Movement(string archive, int hash)
    {
        if (!_hashes.TryGetValue(archive, out var names))
        {
            names = new Dictionary<int, string>();
            foreach (var name in Archive(archive)?.Directory.Keys.ToArray() ?? Array.Empty<string>())
            {
                if (name.EndsWith(CutsceneAnimations.Extension, StringComparison.OrdinalIgnoreCase)) names.TryAdd(CutsceneAnimations.Hash(name), name);
            }

            _hashes[archive] = names;
        }

        return names.TryGetValue(hash, out var file) ? Movement(archive, file) : null;
    }
}
