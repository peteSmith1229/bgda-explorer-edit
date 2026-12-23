using JetBlackEngineLib.Data.Video;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WorldExplorer.Themes;
using FolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;

namespace WorldExplorer;

/// <summary>
/// Menu Videos: new moving pictures for the main menu and character select (<c>PMAINMNU.LMP</c> and the
/// <c>.SMG</c> stream files beside it). Each video can be shown, exported to work from, and replaced with any
/// video or numbered pictures, fitted to the length the game plays; saving encodes them with ffmpeg the way the
/// game plays them (<see cref="MenuVideoBuilder"/>).
/// </summary>
public partial class MenuVideosWindow : Window
{
    public const string FfmpegSetting = "Tools.FfmpegPath";
    public const string ArchiveSetting = "MenuVideos.Archive";
    private const string ImportFolderSetting = "MenuVideos.ImportFolder";

    /// <summary>The menus play at the PAL rate: two fields of the TV a picture.</summary>
    private const double PicturesPerSecond = 25;

    private sealed class ClipRow : INotifyPropertyChanged
    {
        private string _status = "";

        public ClipRow(MenuClip clip) => Clip = clip;

        public MenuClip Clip { get; set; }
        public string Title => Clip.Definition.Title;

        public string Status
        {
            get => _status;
            set
            {
                _status = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
            }
        }

        /// <summary>The video as it is in the files, read when first shown.</summary>
        public FrameStore? Original { get; set; }

        /// <summary>New pictures for it, and how they are fitted.</summary>
        public FrameStore? Source { get; set; }

        public string? SourceName { get; set; }
        public FrameFitMode Fit { get; set; }

        public double[]? Positions =>
            Source == null ? null : FrameFit.Map(Source.Count, Clip.TotalFrames, Fit, Clip.IsLoop);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly ObservableCollection<ClipRow> _rows = new();
    private readonly DispatcherTimer _timer;
    private MenuVideoSet? _set;
    private Ffmpeg? _ffmpeg;
    private CancellationTokenSource? _busy;
    private WriteableBitmap? _bitmap;
    private byte[] _frame = Array.Empty<byte>();
    private byte[] _scratch = Array.Empty<byte>();
    private double[]? _shownPositions;
    private FrameStore? _shownStore;
    private bool _updating;
    private bool _closeWhenDone;

    /// <summary>The archive written by the last save (null if nothing was saved).</summary>
    public string? WrittenArchive { get; private set; }

    public MenuVideosWindow(string archivePath)
    {
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);
        clipList.ItemsSource = _rows;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1 / PicturesPerSecond) };
        _timer.Tick += (_, _) =>
        {
            if (frameSlider.Maximum <= 0) return;
            frameSlider.Value = frameSlider.Value >= frameSlider.Maximum ? 0 : frameSlider.Value + 1;
        };
        Loaded += async (_, _) =>
        {
            await FindFfmpegAsync(App.Settings.Get(FfmpegSetting, "") ?? "");
            LoadSet(archivePath);
        };
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ffmpeg and the files
    // ─────────────────────────────────────────────────────────────────────────

    private async Task FindFfmpegAsync(string configured)
    {
        var path = Ffmpeg.Locate(configured);
        _ffmpeg = null;
        if (path == null)
        {
            ffmpegText.Text = "Not found. WorldExplorer uses ffmpeg to read and write video: install it (ffmpeg.org, or " +
                              "\"winget install ffmpeg\" in a command prompt) and press Locate… to pick ffmpeg.exe. " +
                              "The videos can be looked at only with it.";
            ffmpegText.Foreground = (Brush)FindResource("Brush.Warning");
            UpdateButtons();
            return;
        }

        try
        {
            var candidate = new Ffmpeg(path);
            var version = await candidate.ProbeAsync();
            _ffmpeg = candidate;
            ffmpegText.Text = $"{version}  ({path})";
            ffmpegText.ClearValue(TextBlock.ForegroundProperty);
        }
        catch (Exception ex)
        {
            ffmpegText.Text = $"{path}: {ex.Message}";
            ffmpegText.Foreground = (Brush)FindResource("Brush.Warning");
        }

        UpdateButtons();
        if (clipList.SelectedItem is ClipRow row) await ShowClipAsync(row);
    }

    private async void LocateFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Where is ffmpeg?",
            Filter = "ffmpeg|ffmpeg.exe;ffmpeg|All Files|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;
        App.Settings[FfmpegSetting] = dialog.FileName;
        await FindFfmpegAsync(dialog.FileName);
    }

    private void LoadSet(string archivePath)
    {
        StopPlaying();
        foreach (var row in _rows) DisposeStores(row);
        _rows.Clear();
        _set = null;
        try
        {
            _set = MenuVideoSet.Load(archivePath);
        }
        catch (Exception ex)
        {
            folderText.Text = archivePath;
            statusText.Text = "Couldn't read the menu videos: " + ex.Message;
            previewNote.Full = "Press Change… to pick PMAINMNU.LMP in the game's BG\\DATA folder (the .SMG files must be beside it).";
            UpdateButtons();
            return;
        }

        App.Settings[ArchiveSetting] = archivePath;
        headerText.Text = $"Menu videos — {_set.Definition.ArchiveName}, {_set.Definition.Description}";
        folderText.Text = _set.Folder;
        foreach (var clip in _set.Clips)
        {
            _rows.Add(new ClipRow(clip) { Status = "As it is in the files" });
        }

        statusText.Text = "";
        clipList.SelectedIndex = 0;
        UpdateButtons();
    }

    private void ChangeArchive_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Any(r => r.Source != null) &&
            MessageBox.Show(this, "The new pictures you brought in haven't been saved. Forget them?", "Menu Videos",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        var dialog = new OpenFileDialog
        {
            Title = "Open the menu videos (PMAINMNU.LMP in the game's BG\\DATA folder)",
            Filter = "Menu videos|PMAINMNU.LMP;MAINMENU.LMP|LMP Archive|*.lmp",
        };
        if (_set != null) dialog.InitialDirectory = _set.Folder;
        if (dialog.ShowDialog(this) == true) LoadSet(dialog.FileName);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Showing a video
    // ─────────────────────────────────────────────────────────────────────────

    private async void ClipList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (clipList.SelectedItem is ClipRow row) await ShowClipAsync(row);
    }

    private async Task ShowClipAsync(ClipRow row)
    {
        StopPlaying();
        var clip = row.Clip;
        var archiveName = _set?.Definition.ArchiveName ?? "";
        clipTitle.Text = clip.Definition.Title;
        clipDescription.Full = clip.Definition.Description;
        clipLayout.Full = clip.Layout(archiveName) +
                          $" — {clip.TotalFrames / PicturesPerSecond:0.0} seconds at {PicturesPerSecond:0} pictures a second.";
        ShowSource(row);
        UpdateButtons();

        if (row.Original == null && _ffmpeg != null && _busy == null)
        {
            previewNote.Full = "Reading the video…";
            try
            {
                row.Original = await _ffmpeg.DecodeStreamsAsync(clip.PlayingOrder(), _set!.Definition.Width, _set.Definition.Height);
            }
            catch (Exception ex)
            {
                previewNote.Full = "Couldn't read it: " + ex.Message;
                return;
            }
        }

        if (!ReferenceEquals(clipList.SelectedItem, row)) return;
        ShowStore(row);
    }

    /// <summary>The lines about the new pictures and how they are fitted.</summary>
    private void ShowSource(ClipRow row)
    {
        _updating = true;
        var clip = row.Clip;
        showNew.IsEnabled = row.Source != null;
        if (row.Source == null)
        {
            showOriginal.IsChecked = true;
            sourceText.Full = "New pictures: none yet.";
            fitRow.Visibility = Visibility.Collapsed;
            fitNote.Full = clip.IsLoop
                ? $"Bring in {clip.TotalFrames} pictures for a loop that fits exactly; make the last lead into the first so it doesn't jump."
                : $"Bring in {clip.TotalFrames} pictures for an exact fit; other lengths are stretched.";
            _updating = false;
            return;
        }

        sourceText.Full = $"New pictures: {row.SourceName} — {row.Source.Count} picture{(row.Source.Count == 1 ? "" : "s")}.";
        var modes = Modes(clip);
        fitBox.ItemsSource = modes.Select(m => m.Label).ToList();
        fitBox.SelectedIndex = Math.Max(0, modes.FindIndex(m => m.Mode == row.Fit));
        var exact = row.Source.Count == clip.TotalFrames;
        fitRow.Visibility = exact || row.Source.Count == 1 ? Visibility.Collapsed : Visibility.Visible;
        fitNote.Full = FitNote(row);
        _updating = false;
    }

    private static List<(FrameFitMode Mode, string Label)> Modes(MenuClip clip) => clip.IsLoop
        ? new() { (FrameFitMode.Repeat, "Repeat from the start"), (FrameFitMode.BackAndForth, "Back and forth"), (FrameFitMode.Stretch, "Faster or slower to fit") }
        : new() { (FrameFitMode.Stretch, "Faster or slower to fit"), (FrameFitMode.Repeat, "As it is, then hold the last picture") };

    private static string FitNote(ClipRow row)
    {
        var n = row.Source!.Count;
        var t = row.Clip.TotalFrames;
        if (n == 1) return $"One picture: it is shown for all {t} pictures of the video.";
        if (n == t) return row.Clip.IsLoop
            ? $"Exactly the {t} pictures the loop needs. The picture after your last is your first again."
            : $"Exactly the {t} pictures needed.";
        var head = $"Your clip has {n} pictures; this video plays {t}. ";
        return row.Fit switch
        {
            FrameFitMode.Repeat when row.Clip.IsLoop && n > t => head + $"Only the first {t} are used, and the loop jumps from the last of them back to the first.",
            FrameFitMode.Repeat when row.Clip.IsLoop && t % n != 0 => head + $"It plays {t / (double)n:0.##} times round, so it jumps where it starts again part-way through ({t} isn't a multiple of {n}).",
            FrameFitMode.Repeat when row.Clip.IsLoop => head + $"It plays {t / n} times round.",
            FrameFitMode.Repeat => head + (n > t ? $"Only the first {t} are used." : "The last picture is held to the end."),
            FrameFitMode.BackAndForth => head + "It plays forward, then backward, slowing into each turn, so the loop never jumps (anything that should only move one way, such as flames, runs backward half the time).",
            _ => head + $"It plays {(n > t ? "faster" : "slower")} ({n / (double)t:0.00} of your pictures to each of the game's)" +
                 (row.Clip.IsLoop ? ", and your last picture leads into your first." : ".")
        };
    }

    private void FitBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || clipList.SelectedItem is not ClipRow row || row.Source == null || fitBox.SelectedIndex < 0) return;
        row.Fit = Modes(row.Clip)[fitBox.SelectedIndex].Mode;
        row.Status = NewStatus(row);
        fitNote.Full = FitNote(row);
        ShowStore(row);
    }

    private void Show_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || clipList.SelectedItem is not ClipRow row) return;
        ShowStore(row);
    }

    /// <summary>Shows the new pictures (as fitted) or the video as it is, from the first picture.</summary>
    private void ShowStore(ClipRow row)
    {
        var showingNew = showNew.IsChecked == true && row.Source != null;
        _shownStore = showingNew ? row.Source : row.Original;
        _shownPositions = showingNew
            ? row.Positions
            : row.Original == null ? null : Enumerable.Range(0, row.Original.Count).Select(i => (double)i).ToArray();
        if (_shownStore == null || _shownPositions == null)
        {
            previewImage.Source = null;
            if (_ffmpeg == null) previewNote.Full = "The video can be shown once ffmpeg is found.";
            frameSlider.Maximum = 0;
            frameText.Text = "";
            return;
        }

        previewNote.Full = "";
        var size = _shownStore.FrameSize;
        if (_frame.Length != size)
        {
            _frame = new byte[size];
            _scratch = new byte[size];
        }

        _updating = true;
        frameSlider.Maximum = _shownPositions.Length - 1;
        frameSlider.Value = 0;
        _updating = false;
        DrawFrame(0);
    }

    private void FrameSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        DrawFrame((int)e.NewValue);
    }

    private void DrawFrame(int index)
    {
        if (_shownStore == null || _shownPositions == null || clipList.SelectedItem is not ClipRow row) return;
        index = Math.Clamp(index, 0, _shownPositions.Length - 1);
        try
        {
            _shownStore.ReadAt(_shownPositions[index], row.Clip.IsLoop, _frame, _scratch);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        var bgra = FrameStore.ToBgra(_frame, _shownStore.Width, _shownStore.Height, 2, out var w, out var h);
        if (_bitmap == null || _bitmap.PixelWidth != w || _bitmap.PixelHeight != h)
        {
            _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        }

        _bitmap.WritePixels(new Int32Rect(0, 0, w, h), bgra, w * 4, 0);
        previewImage.Source = _bitmap;
        frameText.Text = $"Picture {index + 1} of {_shownPositions.Length} — {PieceName(row.Clip, index)}";
    }

    /// <summary>"in PMAINMNU.LMP" or "PTRIO.SMG, part 2".</summary>
    private string PieceName(MenuClip clip, int index)
    {
        var counts = clip.PieceFrames;
        var at = 0;
        for (var p = 0; p < counts.Count; p++)
        {
            if (index < at + counts[p])
            {
                return p == 0 ? $"in {_set?.Definition.ArchiveName}" : $"{Path.GetFileName(clip.StreamPath)}, part {p}";
            }

            at += counts[p];
        }

        return "";
    }

    private void Play_Changed(object sender, RoutedEventArgs e)
    {
        if (playToggle.IsChecked == true) _timer.Start();
        else _timer.Stop();
        playToggle.Content = playToggle.IsChecked == true ? "Pause" : "Play";
    }

    private void StopPlaying()
    {
        if (playToggle.IsChecked == true) playToggle.IsChecked = false;
        _timer.Stop();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Bringing pictures in, and out
    // ─────────────────────────────────────────────────────────────────────────

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_ffmpeg == null || _set == null || clipList.SelectedItem is not ClipRow row) return;
        var dialog = new OpenFileDialog
        {
            Title = $"New pictures for \"{row.Clip.Definition.Title}\"",
            Filter = "Videos and pictures|*.mp4;*.mov;*.m4v;*.avi;*.mkv;*.webm;*.wmv;*.mpg;*.mpeg;*.m2v;*.gif;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.tga;*.webp|All Files|*.*",
        };
        var folder = App.Settings.Get(ImportFolderSetting, "") ?? "";
        if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return;
        App.Settings[ImportFolderSetting] = Path.GetDirectoryName(dialog.FileName) ?? "";

        StopPlaying();
        var store = await RunAsync($"Reading {Path.GetFileName(dialog.FileName)}…", async (cancel, progress) =>
            await _ffmpeg.DecodeAsync(dialog.FileName, _set.Definition.Width, _set.Definition.Height,
                new Progress<int>(n => statusText.Text = $"Reading {Path.GetFileName(dialog.FileName)}: {n} pictures"), cancel));
        if (store == null) return;

        row.Source?.Dispose();
        row.Source = store;
        row.SourceName = Path.GetFileName(dialog.FileName);
        row.Fit = FrameFit.Suggest(store.Count, row.Clip.TotalFrames, row.Clip.IsLoop);
        row.Status = NewStatus(row);
        statusText.Text = $"{store.Count} pictures read from {row.SourceName}.";
        if (ReferenceEquals(clipList.SelectedItem, row))
        {
            ShowSource(row);
            _updating = true;
            showNew.IsChecked = true;
            _updating = false;
            ShowStore(row);
        }

        UpdateButtons();
    }

    private static string NewStatus(ClipRow row)
    {
        var n = row.Source!.Count;
        var how = n == row.Clip.TotalFrames || n == 1
            ? ""
            : row.Fit switch
            {
                FrameFitMode.Repeat => row.Clip.IsLoop ? ", repeated" : ", last picture held",
                FrameFitMode.BackAndForth => ", back and forth",
                _ => ", stretched",
            };
        return $"New: {row.SourceName} ({n} picture{(n == 1 ? "" : "s")}{how})";
    }

    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        if (clipList.SelectedItem is not ClipRow row || row.Source == null) return;
        StopPlaying();
        row.Source.Dispose();
        row.Source = null;
        row.SourceName = null;
        row.Status = "As it is in the files";
        ShowSource(row);
        ShowStore(row);
        UpdateButtons();
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_ffmpeg == null || clipList.SelectedItem is not ClipRow row || _shownStore == null || _shownPositions == null) return;
        var showingNew = ReferenceEquals(_shownStore, row.Source);
        var dialog = new SaveFileDialog
        {
            Title = $"Export \"{row.Clip.Definition.Title}\"{(showingNew ? " (new, as fitted)" : "")}",
            Filter = "Numbered PNG pictures|*.png|MP4 video|*.mp4|QuickTime ProRes video|*.mov",
            FileName = row.Clip.Name + (showingNew ? "_new" : ""),
        };
        if (dialog.ShowDialog(this) != true) return;
        var kind = dialog.FilterIndex switch { 2 => Ffmpeg.ExportKind.Mp4, 3 => Ffmpeg.ExportKind.ProRes, _ => Ffmpeg.ExportKind.Pictures };
        var store = _shownStore;
        var positions = _shownPositions;
        var loop = row.Clip.IsLoop;
        var done = await RunAsync("Exporting…", async (cancel, _) =>
        {
            await _ffmpeg.ExportAsync(store, positions, loop, dialog.FileName, kind, PicturesPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture), cancel);
            return true;
        });
        if (done)
        {
            statusText.Text = kind == Ffmpeg.ExportKind.Pictures
                ? $"{positions.Length} pictures written as {Path.GetFileName(Ffmpeg.PicturePattern(dialog.FileName)).Replace("%03d", "000…")}, in the order the game plays them."
                : $"Written to {Path.GetFileName(dialog.FileName)}.";
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Saving
    // ─────────────────────────────────────────────────────────────────────────

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_ffmpeg == null || _set == null) return;
        var changed = _rows.Where(r => r.Source != null).ToList();
        if (changed.Count == 0) return;
        StopPlaying();

        using var folderDialog = new FolderBrowserDialog
        {
            Description = $"The folder to write {_set.Definition.ArchiveName} and the stream files to (the game's BG\\DATA, or a copy of it)",
            UseDescriptionForTitle = true,
            SelectedPath = _set.Folder,
        };
        if (folderDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        var folder = folderDialog.SelectedPath;

        var files = new List<string> { Path.GetFileName(_set.ArchivePath) };
        files.AddRange(changed.Where(r => r.Clip.IsLoop).Select(r => Path.GetFileName(r.Clip.StreamPath!)));
        var existing = files.Where(f => MenuVideoSet.FindFile(folder, f) != null).ToList();
        if (existing.Count > 0 &&
            MessageBox.Show(this,
                $"This replaces {string.Join(", ", existing)} in {folder}.\n\nKeep the disc's own files somewhere else, to go back to them.",
                "Menu Videos", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        var sources = changed.ToDictionary(r => r.Clip.Name, r => new MenuClipSource(r.Source!, r.Fit, r.SourceName ?? ""));
        var set = _set;
        var ffmpeg = _ffmpeg;
        var result = await RunAsync<(MenuVideoBuild? Build, IReadOnlyList<string> Written)>("Encoding…", async (cancel, progress) =>
        {
            var build = await MenuVideoBuilder.BuildAsync(set, sources, ffmpeg, progress, cancel);
            var written = await Task.Run(() => MenuVideoBuilder.Write(set, build, folder), cancel);
            return (build, written);
        });
        if (result.Build == null) return;

        var archive = result.Written.First(p => string.Equals(Path.GetFileName(p), Path.GetFileName(set.ArchivePath), StringComparison.OrdinalIgnoreCase));
        WrittenArchive = archive;
        statusText.Text = $"Written: {string.Join(", ", result.Written.Select(p => Path.GetFileName(p)))}.";
        var otherFolder = !string.Equals(Path.GetFullPath(folder).TrimEnd('\\', '/'), Path.GetFullPath(set.Folder).TrimEnd('\\', '/'),
            StringComparison.OrdinalIgnoreCase);
        MessageBox.Show(this,
            $"Written to {folder}:\n\n{string.Join("\n", result.Written.Select(p => Path.GetFileName(p)))}\n\n" +
            string.Join("\n", result.Build.Report) +
            (otherFolder
                ? $"\n\nPut these files in the game's BG\\DATA folder together: {set.Definition.ArchiveName} holds the tables that say where the pictures are in the stream files."
                : ""),
            "Menu Videos", MessageBoxButton.OK, MessageBoxImage.Information);

        if (!otherFolder)
        {
            // The files are now the new ones: read them again, so "as it is in the files" shows them.
            var selected = clipList.SelectedIndex;
            LoadSet(archive);
            clipList.SelectedIndex = Math.Max(0, selected);
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _busy?.Cancel();

    /// <summary>Runs a long job with the progress bar and Stop button; returns default if it failed or was stopped.</summary>
    private async Task<T?> RunAsync<T>(string what, Func<CancellationToken, IProgress<VideoProgress>, Task<T>> job)
    {
        if (_busy != null) return default;
        _busy = new CancellationTokenSource();
        statusText.Text = what;
        progressBar.Visibility = Visibility.Visible;
        progressBar.IsIndeterminate = true;
        UpdateButtons();
        var progress = new Progress<VideoProgress>(p =>
        {
            progressBar.IsIndeterminate = false;
            progressBar.Value = p.Fraction;
            statusText.Text = p.Step;
        });
        try
        {
            return await job(_busy.Token, progress);
        }
        catch (OperationCanceledException)
        {
            statusText.Text = "Stopped.";
            return default;
        }
        catch (Exception ex)
        {
            statusText.Text = ex.Message;
            if (!_closeWhenDone) MessageBox.Show(this, ex.Message, "Menu Videos", MessageBoxButton.OK, MessageBoxImage.Error);
            return default;
        }
        finally
        {
            _busy.Dispose();
            _busy = null;
            progressBar.Visibility = Visibility.Hidden;
            UpdateButtons();
            if (_closeWhenDone) Dispatcher.BeginInvoke(new Action(Close));
        }
    }

    private void UpdateButtons()
    {
        var idle = _busy == null;
        var ready = _ffmpeg != null && _set != null && idle;
        var row = clipList.SelectedItem as ClipRow;
        importButton.IsEnabled = ready && row != null;
        exportButton.IsEnabled = ready && row != null;
        revertButton.IsEnabled = idle && row?.Source != null;
        saveButton.IsEnabled = ready && _rows.Any(r => r.Source != null);
        stopButton.IsEnabled = !idle;
        clipList.IsEnabled = idle;
    }

    private static void DisposeStores(ClipRow row)
    {
        row.Original?.Dispose();
        row.Source?.Dispose();
        row.Original = null;
        row.Source = null;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_busy != null)
        {
            // Stop the job first; the window closes when it has (its pictures are still being read).
            e.Cancel = true;
            if (_closeWhenDone ||
                MessageBox.Show(this, "Stop and close?", "Menu Videos", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            _closeWhenDone = true;
            _busy.Cancel();
            return;
        }

        var unsaved = _rows.Any(r => r.Source != null) && WrittenArchive == null;
        if (!_closeWhenDone && unsaved &&
            MessageBox.Show(this, "The new pictures haven't been saved. Close anyway?", "Menu Videos",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            e.Cancel = true;
            return;
        }

        _timer.Stop();
        foreach (var row in _rows) DisposeStores(row);
    }
}
