using JetBlackEngineLib.Core;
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
        StoreCommand = new RelayCommand(() => Store(false), () => CanStore);
        StoreEarlierCommand = new RelayCommand(() => Store(true), () => CanStore && _spot?.Earlier != null);
        LandCommand = new RelayCommand(() => IsFlying = false);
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
            if (!value)
            {
                IsPlaying = false;
                EndFlight();
            }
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
        EndFlight();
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
                        if (problem != null && !CutsceneModels.IsMissing(m, set.Stage.Files) && !notes.Contains(problem)) notes.Add(problem);
                        return parts;
                    }).ToList();
                    var (sound, silent) = set.Sounds.Of(playback);
                    if (set.SoundNote != null) notes.Add(set.SoundNote);
                    else if (silent.Count > 0) notes.Add($"{Wording.List(silent, 4)} can't be heard: the game's files don't have {(silent.Count == 1 ? "it" : "them")}.");
                    var light = new CutsceneLight(set.Stage, cutscene.LightTenths / (double)EditableCutscene.UsualLight);
                    var others = set.Others(cutscene, light, out var inLevel);
                    if (CutsceneModels.MissingNote(playback.Cast.Concat(inLevel), set.Stage.Files) is { } missing) notes.Insert(0, missing);
                    return (playback, notes, cast, Others: others, sound, light);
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
                var stored = _stored;
                if (stored != null) EndFlight(); // what was flown to is in the scene now: that shows it
                CommandManager.InvalidateRequerySuggested();
                SceneChanged?.Invoke();
                ShowFrame();
                if (stored != null) CameraNote = stored;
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
        EndFlight();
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
        IsFlying = false;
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
        CameraNote = null;
        if (IsFlying) FindSpot();
        FrameChanged?.Invoke();
    }

    // ───────────────────────────── flying the camera ─────────────────────────────

    private CutsceneFlight? _flight;
    private CutsceneViewSpot? _spot;
    private bool _asCut;
    private string? _cameraNote;

    /// <summary>What to say about a view that was stored, until the scene is worked out with it.</summary>
    private string? _stored;

    /// <summary>
    /// The camera is in the user's hands: it stays where it was flown to, whatever the scene's own camera does, until it is let go or its view is stored.
    /// </summary>
    public bool IsFlying
    {
        get => _flight != null;
        set
        {
            if (value == IsFlying) return;
            if (value && HasScene) BeginFlight();
            else EndFlight();
            OnPropertyChanged(); // (a button that was pressed in vain comes up again)
            FrameChanged?.Invoke();
        }
    }

    /// <summary>What the camera shows: the scene's own view of the frame, or where it was flown to.</summary>
    public CutsceneView View => _flight?.View ?? (Playback == null ? default : Playback.Frames[Frame].View);

    public ICommand StoreCommand { get; }

    /// <summary>Stores it in the keyframes before this moment instead of new ones.</summary>
    public ICommand StoreEarlierCommand { get; }

    /// <summary>Back to the scene's own camera.</summary>
    public ICommand LandCommand { get; }

    private bool CanStore => IsFlying && _stored == null && !_editor.IsReadOnly;

    /// <summary>"X 120  Y -340  Z 95" and "turn 45°  tilt 12°", as the keyframes will have them.</summary>
    public string PlaceText => _flight is not { } f ? "" : string.Create(CultureInfo.InvariantCulture, $"X {f.View.Place.X:0}   Y {f.View.Place.Y:0}   Z {f.View.Place.Z:0}");

    public string DirectionText => _flight is not { } f ? "" : string.Create(CultureInfo.InvariantCulture, $"turn {f.View.TurnDegrees:0.0}°   tilt {f.View.TiltDegrees:0.0}°");

    public string StoreText => _spot == null ? "" : $"{(_spot.HasKeyframes ? "Change the view at" : "Store at")} {NumberText.Format(_spot.Time)} s";

    public string StoreToolTip => _spot == null ? "" : _editor.ReadOnlyReason ?? (_spot.HasKeyframes
        ? "Changes the camera's keyframes at this time to this view (Enter). Ctrl+Z undoes it."
        : "Adds a Position, a Turn and a Tilt of the camera at this time (Enter). The camera goes over to this view from the keyframes before it, and on to the next ones. Ctrl+Z undoes it.");

    /// <summary>"Change the view at 6.9 s instead", or null when that can't be done.</summary>
    public string? EarlierText => _spot?.Earlier is { } earlier ? $"Change the view at {NumberText.Format(earlier)} s instead" : null;

    /// <summary>A Cut can be added with the view: there is none at that time.</summary>
    public bool CanCut => _spot is { HasCut: false, Time: > 0 };

    /// <summary>The camera jumps to the stored view.</summary>
    public bool AsCut
    {
        get => _asCut;
        set => SetProperty(ref _asCut, value);
    }

    /// <summary>Why only the place will be stored, or null.</summary>
    public string? FlightNote => _spot is { LooksAt: >= 0 and var member }
        ? $"A Look at turns the camera to {_editor.CastName(member)} here, so only its place can be stored."
        : null;

    /// <summary>What was stored, until the scene goes on.</summary>
    public string? CameraNote
    {
        get => _cameraNote;
        private set => SetProperty(ref _cameraNote, value);
    }

    private void BeginFlight()
    {
        _flight = new CutsceneFlight(Playback!.Frames[Frame].View);
        if (!Playback.HasCamera && Playback.Cast.Zip(Playback.Frames[Frame].Cast).FirstOrDefault(m => m.Second.Shown) is { First: { } member } first)
            _flight = CutsceneFlight.Before(CutsceneSet.MiddleOf(member, first.Second), first.Second.FacingDegrees);
        (_spot, _stored, AsCut, CameraNote) = (null, null, false, null);
        OnPropertyChanged(nameof(IsFlying));
        FindSpot();
        Flown();
        CommandManager.InvalidateRequerySuggested();
    }

    private void EndFlight()
    {
        _stored = null;
        if (_flight == null) return;
        (_flight, _spot) = (null, null);
        OnPropertyChanged(nameof(IsFlying));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Turns and moves the camera, which the scene's own gives up to the user with that. It is for the caller to draw it.</summary>
    /// <param name="right">How far to turn it to the right, in degrees.</param>
    /// <param name="down">How far to tilt it down.</param>
    /// <param name="by">How far it flies: ahead, to its right and up; then how far it slides to the right and up in its picture. In units.</param>
    public void Fly(double right, double down, (double Ahead, double Right, double Up, double SlideRight, double SlideUp) by)
    {
        if (!HasScene || _stored != null) return;
        if (!IsFlying) BeginFlight();
        _flight!.Look(right, down);
        _flight.Go(by.Ahead, by.Right, by.Up);
        _flight.Slide(by.SlideRight, by.SlideUp);
        Flown();
    }

    private void Flown()
    {
        OnPropertyChanged(nameof(PlaceText));
        OnPropertyChanged(nameof(DirectionText));
    }

    /// <summary>Where the view goes when it is stored in this frame.</summary>
    private void FindSpot()
    {
        var spot = _editor.Cutscene is { } cutscene && Playback != null ? CutsceneViews.Find(cutscene, Playback.Frames[Frame].Time) : null;
        if (Equals(spot, _spot)) return;
        _spot = spot;
        foreach (var name in new[] { nameof(StoreText), nameof(StoreToolTip), nameof(EarlierText), nameof(CanCut), nameof(FlightNote) }) OnPropertyChanged(name);
        if (!IsPlaying) CommandManager.InvalidateRequerySuggested();
    }

    private void Store(bool earlier)
    {
        if (!CanStore || _spot is not { } spot || (earlier && spot.Earlier == null)) return;
        IsPlaying = false;
        var (time, cut) = (earlier ? spot.Earlier!.Value : spot.Time, !earlier && AsCut && CanCut);
        _stored = ""; // the flight ends when the scene is worked out with the view in it
        try
        {
            if (_editor.StoreView(time, _flight!.View, cut) is not { } stored)
            {
                _stored = null;
                return;
            }

            var next = !earlier && stored.HasDirection && spot.LooksNext >= 0
                ? $" The camera is turning to {_editor.CastName(spot.LooksNext)} already (a Look at), so it looks a little further round than you left it." : "";
            _stored = $"{(stored.HasDirection ? "View" : "Place")} stored at {NumberText.Format(time)} s{(cut ? ", as a cut" : "")}." + next +
                      (stored.Kept > 0 ? $" {Plural.Of(stored.Kept, "more keyframe")} so that the rest stays as it was." : "");
        }
        catch (InvalidOperationException ex) // no room for more keyframes
        {
            _stored = null;
            CameraNote = ex.Message;
        }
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
