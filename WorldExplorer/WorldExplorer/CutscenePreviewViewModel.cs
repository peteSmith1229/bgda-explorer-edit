using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.Sound;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>
/// The preview of the cutscene that is open in the Cutscene view: the scene played in its level, as the game plays it, at any of its frames. It is
/// worked out again after every change, and keeps its place. Nothing is read or worked out until it is shown.
/// </summary>
public sealed class CutscenePreviewViewModel : ObservableObject
{
    public const string ShownSetting = "Cutscene.ShowPreview", SoundSetting = "Cutscene.Sound", VolumeSetting = "Cutscene.Volume";

    /// <summary>One for all cutscenes: only one is played at a time.</summary>
    private static readonly SoundOutput Output = new();

    private readonly CutsceneEditorViewModel _editor;
    private readonly Func<Task<CutsceneSet>> _makeSet;

    private CutsceneSet? _set;
    private bool _isShown = App.Settings.Get(ShownSetting, true);
    private bool _isOpen, _isWorking, _again, _setIsOld = true, _isPlaying, _isLoading;
    private double _position;
    private string? _problem;
    private CutsceneKeyframe? _at;
    private IReadOnlyList<string> _notes = Array.Empty<string>();
    private SoundMix? _sound;
    private bool _hasSound = App.Settings.Get(SoundSetting, true), _soundIsOff = true;
    private double _volume = Math.Clamp(App.Settings.Get(VolumeSetting, 0.8), 0, 1);

    /// <param name="makeSet">Makes the set of the level the cutscene is in, as it is now.</param>
    public CutscenePreviewViewModel(CutsceneEditorViewModel editor, Func<Task<CutsceneSet>> makeSet)
    {
        _editor = editor;
        _makeSet = makeSet;
        PlayCommand = new RelayCommand(TogglePlay, () => HasScene);
        StartCommand = new RelayCommand(() => GoTo(0), () => HasScene);
        _editor.Edited += () =>
        {
            if (_isOpen && IsShown) Refresh();
        };
    }

    /// <summary>The preview is wanted (the Preview button; remembered in the settings).</summary>
    public bool IsShown
    {
        get => _isShown;
        set
        {
            if (!SetProperty(ref _isShown, value)) return;
            App.Settings[ShownSetting] = value;
            if (!value) IsPlaying = false;
            else if (_isOpen) Refresh();
        }
    }

    /// <summary>The set it is drawn with, once it is made.</summary>
    public CutsceneSet? Set => _set;

    /// <summary>The scene, as it is played now.</summary>
    public CutscenePlayback? Playback { get; private set; }

    /// <summary>What each member of the cast is drawn with, in cast order.</summary>
    public IReadOnlyList<IReadOnlyList<CutsceneSet.Part>> Cast { get; private set; } = Array.Empty<IReadOnlyList<CutsceneSet.Part>>();

    /// <summary>The level's other people and things.</summary>
    public IReadOnlyList<CutsceneSet.Other> Others { get; private set; } = Array.Empty<CutsceneSet.Other>();

    /// <summary>The light on them all.</summary>
    public CutsceneLight? Light { get; private set; }

    public bool HasScene => Playback != null;

    /// <summary>The scene or its set is another than before.</summary>
    public event Action? SceneChanged;

    /// <summary>Another frame is to be shown.</summary>
    public event Action? FrameChanged;

    /// <summary>The scene is heard while it plays (remembered in the settings).</summary>
    public bool HasSound
    {
        get => _hasSound;
        set
        {
            if (!SetProperty(ref _hasSound, value)) return;
            App.Settings[SoundSetting] = value;
            StopSound();
        }
    }

    /// <summary>From 0 to 1, which is as loud as in the game with its options as they come.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (!SetProperty(ref _volume, Math.Clamp(value, 0, 1))) return;
            App.Settings[VolumeSetting] = _volume;
            Output.Volume = _volume;
            if (!HasSound && _volume > 0) HasSound = true;
        }
    }

    /// <summary>It is heard again, from where the scene is, when that next goes on.</summary>
    private void StopSound()
    {
        _soundIsOff = true;
        Output.Stop();
    }

    public ICommand PlayCommand { get; }
    public ICommand StartCommand { get; }

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    /// <summary>Why there is nothing to see, or null.</summary>
    public string? Problem
    {
        get => _problem;
        private set => SetProperty(ref _problem, value);
    }

    /// <summary>What isn't as it will be in the game, a line for each; null when there is nothing to say.</summary>
    public string? NotesText => _notes.Count == 0 ? null : string.Join("\n", _notes.Select(n => "• " + n));

    public string? NotesTitle => _notes.Count == 0 ? null : Plural.Of(_notes.Count, "note");

    // ───────────────────────────── opening and working it out ─────────────────────────────

    /// <summary>The Cutscene view shows this cutscene now. The level may have changed since it did last, so its set is made again.</summary>
    public void Open()
    {
        _isOpen = true;
        _setIsOld = true;
        if (IsShown) Refresh();
    }

    /// <summary>The Cutscene view shows something else.</summary>
    public void Close()
    {
        _isOpen = false;
        IsPlaying = false;
    }

    /// <summary>Works the scene out again on another thread, and once more when it changed meanwhile.</summary>
    private async void Refresh()
    {
        _again = true;
        if (_isWorking) return;
        _isWorking = true;
        try
        {
            while (_again && _isOpen && IsShown)
            {
                _again = false;
                if (_editor.Cutscene is not { } now)
                {
                    Clear("This cutscene can't be read.");
                    return;
                }

                IsLoading = _setIsOld;
                if (_setIsOld)
                {
                    _setIsOld = false;
                    _set = await _makeSet();
                }

                var (set, bytes) = (_set!, now.ToArray());
                var before = (Playback, Frame);
                var made = await Task.Run(() =>
                {
                    var cutscene = EditableCutscene.Load(bytes);
                    var playback = new CutscenePlayback(cutscene, set.Stage);
                    var notes = new List<string>(playback.Notes);
                    var cast = playback.Cast.Select(m =>
                    {
                        var parts = set.PartsOf(m, out var problem);
                        if (problem != null && !notes.Contains(problem)) notes.Add(problem);
                        return parts;
                    }).ToList();
                    var (sound, silent) = set.Sounds.Of(playback);
                    if (set.SoundNote != null) notes.Add(set.SoundNote);
                    else if (silent.Count > 0) notes.Add($"{string.Join(", ", silent.Take(4))}{(silent.Count > 4 ? " and others" : "")} can't be heard: the game's files don't have {(silent.Count == 1 ? "it" : "them")}.");
                    var light = new CutsceneLight(set.Stage, cutscene.LightTenths / (double)EditableCutscene.UsualLight);
                    return (playback, notes, cast, Others: set.Others(cutscene, light), sound, light);
                });
                if (_again) continue; // it changed while this was worked out

                (Playback, Cast, Others, _notes, _sound, Light) = (made.playback, made.cast, made.Others, made.notes, made.sound, made.light);
                StopSound();
                Problem = null;
                var at = _at == null ? -1 : _editor.Cutscene?.IndexOf(_at) ?? -1;
                var (wanted, stays) = (at >= 0 ? Playback.FrameOf(at) : before.Playback != null ? Playback.FrameLike(before.Playback, before.Frame) : 0, _at);
                _position = wanted;
                OnPropertyChanged(nameof(HasScene));
                OnPropertyChanged(nameof(LastFrame));
                (_position, _at) = (wanted, stays); // (a slider that became shorter puts its own frame there)
                OnPropertyChanged(nameof(NotesText));
                OnPropertyChanged(nameof(NotesTitle));
                CommandManager.InvalidateRequerySuggested();
                SceneChanged?.Invoke();
                ShowFrame();
            }
        }
        catch (Exception ex) // a file that can't be read, whatever is wrong with it, must not close WorldExplorer
        {
            _setIsOld = true;
            Clear($"The preview couldn't be made: {ex.Message}");
        }
        finally
        {
            _isWorking = false;
            IsLoading = false;
        }
    }

    private void Clear(string problem)
    {
        IsPlaying = false;
        _sound = null;
        (Playback, Cast, Others, _notes) = (null, Array.Empty<IReadOnlyList<CutsceneSet.Part>>(), Array.Empty<CutsceneSet.Other>(), Array.Empty<string>());
        _position = 0;
        Problem = problem;
        foreach (var name in new[] { nameof(HasScene), nameof(LastFrame), nameof(NotesText), nameof(NotesTitle), nameof(Frame), nameof(TimeText), nameof(ClockText) })
            OnPropertyChanged(name);
        SceneChanged?.Invoke();
    }

    // ───────────────────────────── playing ─────────────────────────────

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (!SetProperty(ref _isPlaying, value && HasScene)) return;
            if (_isPlaying) _at = null;
            else StopSound();
        }
    }

    public int LastFrame => Playback == null ? 0 : Playback.Frames.Count - 1;

    /// <summary>The frame to show, 50 a second. Setting it (the slider) goes there, and plays on from there.</summary>
    public int Frame
    {
        get => Math.Clamp((int)_position, 0, LastFrame);
        set
        {
            if (Playback == null || value == Frame) return;
            _at = null;
            _position = value;
            StopSound();
            ShowFrame();
        }
    }

    private void TogglePlay()
    {
        if (!IsPlaying && Frame >= LastFrame) GoTo(0);
        IsPlaying = !IsPlaying;
    }

    private void GoTo(int frame)
    {
        _at = null;
        _position = frame;
        StopSound();
        ShowFrame();
    }

    /// <summary>Time has gone by while it plays.</summary>
    public void GoOn(double seconds)
    {
        if (!IsPlaying || Playback == null) return;
        var before = Frame;
        _position += Math.Min(seconds, 0.5) * CutscenePlayback.FramesPerSecond;
        if (HasSound && _sound != null) KeepWithSound();
        if (_position >= LastFrame)
        {
            _position = LastFrame;
            IsPlaying = false;
        }

        if (Frame != before) ShowFrame();
    }

    /// <summary>The picture goes by what is heard: a little faster or slower, or at once when the window was held up.</summary>
    private void KeepWithSound()
    {
        if (_soundIsOff)
        {
            _soundIsOff = false;
            Output.Volume = Volume;
            Output.Play(_sound!, _position / CutscenePlayback.FramesPerSecond);
        }
        else if (Output.Position is { } heard)
        {
            var behind = heard * CutscenePlayback.FramesPerSecond - _position;
            _position = Math.Max(0, Math.Abs(behind) > 10 ? _position + behind : _position + behind * 0.1);
        }
    }

    /// <summary>Shows the moment a keyframe is done, and stays with it when it is changed.</summary>
    public void JumpTo(CutsceneKeyframe keyframe)
    {
        if (!IsShown) return;
        IsPlaying = false;
        _at = keyframe;
        if (_isWorking || Playback == null) return; // it goes there when it is worked out
        var index = _editor.Cutscene?.IndexOf(keyframe) ?? -1;
        if (index < 0) return;
        _position = Playback.FrameOf(index);
        ShowFrame();
    }

    private void ShowFrame()
    {
        OnPropertyChanged(nameof(Frame));
        OnPropertyChanged(nameof(TimeText));
        OnPropertyChanged(nameof(ClockText));
        FrameChanged?.Invoke();
    }

    /// <summary>"0:12.4 / 1:44.1": how long it has played, of how long it takes.</summary>
    public string TimeText => Playback == null ? "" : $"{Minutes(Frame)} / {Minutes(LastFrame)}";

    /// <summary>"keyframe time 8.2 s": what the scene's own clock says, which the keyframes go by.</summary>
    public string ClockText => Playback == null ? "" :
        $"keyframe time {Playback.Frames[Frame].Time.ToString("0.0", CultureInfo.InvariantCulture)} s{(Playback.Frames[Frame].Waits ? " (waiting for the voice)" : "")}";

    private static string Minutes(int frame)
    {
        var tenths = frame * 10 / CutscenePlayback.FramesPerSecond;
        return string.Create(CultureInfo.InvariantCulture, $"{tenths / 600}:{tenths / 10 % 60:00}.{tenths % 10}");
    }

    /// <summary>The words that show in a frame, or null.</summary>
    public string? SubtitleAt(CutsceneMoment moment) =>
        moment.Subtitle >= 0 && Set?.Stage.Subtitles is { } all && moment.Subtitle < all.Subtitles.Count ? all.Subtitles[moment.Subtitle].Text : null;
}
