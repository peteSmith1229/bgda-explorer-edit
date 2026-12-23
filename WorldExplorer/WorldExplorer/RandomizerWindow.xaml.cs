// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/RandomizerWindow.xaml.cs
//
// Map Randomizer (Dark Alliance): the window of Randomizer.RandomizerRun. The levels are read
// from the game's disc image or a folder of its files (only read), randomized from the seed,
// played through again (SeedChecker) and written to the output folder with a spoiler log;
// optionally also into a copy of the disc image. The paths and seed are remembered.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WorldExplorer.Infrastructure;
using WorldExplorer.Randomizer;
using WorldExplorer.Themes;
using FolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;

namespace WorldExplorer;

public partial class RandomizerWindow : Window
{
    private const string Title0 = "Map Randomizer";
    private const string SourceSetting = "Randomizer.Source";
    private const string SeedSetting = "Randomizer.Seed";
    private const string OutputSetting = "Randomizer.Output";
    private const string DiscSetting = "Randomizer.MakeDisc";
    private const string DiscOutputSetting = "Randomizer.DiscOutput";
    private const string SkipSetting = "Randomizer.Skip";

    public sealed class LevelRow : ObservableObject
    {
        private bool _include = true;
        private string _result = "";
        private string _time = "";

        public string Act { get; init; } = "";
        public string Level { get; init; } = "";

        public bool Include
        {
            get => _include;
            set => SetProperty(ref _include, value);
        }

        public string Result
        {
            get => _result;
            set => SetProperty(ref _result, value);
        }

        public string Time
        {
            get => _time;
            set => SetProperty(ref _time, value);
        }
    }

    private readonly List<LevelRow> _rows;
    private CancellationTokenSource? _cancel;
    private bool _outputEdited, _discEdited, _loading = true;

    public RandomizerWindow()
    {
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);
        _rows = RandomizerRun.Acts
            .SelectMany(a => a.Levels.Select(l => new LevelRow { Act = $"{a.Act}: {a.Title}", Level = l }))
            .ToList();
        var skip = (App.Settings.Get(SkipSetting, "") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var r in _rows) r.Include = !skip.Contains(r.Level);
        levelGrid.ItemsSource = _rows;

        var source = App.Settings.Get(SourceSetting, "") ?? "";
        if (source.Length == 0) source = App.Settings.Get("Files.DataPath", "") ?? "";
        sourceBox.Text = source;
        var seed = App.Settings.Get(SeedSetting, "") ?? "";
        seedBox.Text = seed.Length > 0 ? seed : NewSeed();
        var output = App.Settings.Get(OutputSetting, "") ?? "";
        if (output.Length > 0)
        {
            outputBox.Text = output;
            _outputEdited = true;
        }

        var disc = App.Settings.Get(DiscOutputSetting, "") ?? "";
        if (disc.Length > 0)
        {
            discBox.Text = disc;
            _discEdited = true;
        }

        discCheck.IsChecked = App.Settings.Get(DiscSetting, true);
        _loading = false;
        UpdateDefaults();
    }

    // ═══════════════════════════════ paths ═══════════════════════════════

    private string Source => sourceBox.Text.Trim();
    private string Seed => seedBox.Text.Trim();
    private bool SourceIsDisc => File.Exists(Source) && Path.GetExtension(Source).Equals(".iso", StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder the source is in: the disc image's folder, or the game folder's parent (beside it, not in it).</summary>
    private string? SourceHome()
    {
        var s = Source;
        if (s.Length == 0) return null;
        if (File.Exists(s)) return Path.GetDirectoryName(s);
        if (!Directory.Exists(s)) return null;
        var dir = new DirectoryInfo(s);
        // BG\DATA → the folder holding BG
        if (dir.Name.Equals("DATA", StringComparison.OrdinalIgnoreCase) && dir.Parent?.Name.Equals("BG", StringComparison.OrdinalIgnoreCase) == true)
            dir = dir.Parent.Parent ?? dir;
        return dir.Parent?.FullName ?? dir.FullName;
    }

    private void UpdateDefaults()
    {
        if (_loading) return;
        var home = SourceHome();
        var seedName = RandomizerRun.SafeName(Seed);
        if (!_outputEdited && home != null) SetText(outputBox, Path.Combine(home, $"Randomized seed {seedName}"));
        if (!_discEdited && SourceIsDisc)
            SetText(discBox, Path.Combine(Path.GetDirectoryName(Source)!, $"{Path.GetFileNameWithoutExtension(Source)} [seed {seedName}].iso"));
        var disc = SourceIsDisc;
        discCheck.IsEnabled = disc;
        discBox.IsEnabled = disc && discCheck.IsChecked == true;
        discBrowse.IsEnabled = discBox.IsEnabled;
        discHelp.Full = disc
            ? discCheck.IsChecked == true
                ? "The copy of the disc image gets the randomized levels written over the stock ones where they lie; play it in PCSX2 and start a new game."
                : "Only the GOBs are written: put them in BG\\DATA of your copy of the game files or disc image, then start a new game."
            : "Reading the levels from a folder of game files: copy the GOBs from the output folder over the ones in BG\\DATA of your copy of the " +
              "game (or rebuild your disc image with them), then start a new game. Pick the disc image (.iso) instead to have a randomized copy of it made too.";
    }

    private void SetText(TextBox box, string text)
    {
        var was = _loading;
        _loading = true;
        box.Text = text;
        _loading = was;
    }

    private void SourceBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateDefaults();
    private void SeedBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateDefaults();
    private void DiscCheck_Changed(object sender, RoutedEventArgs e) => UpdateDefaults();

    private void OutputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loading) _outputEdited = outputBox.Text.Trim().Length > 0;
    }

    private void DiscBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loading) _discEdited = discBox.Text.Trim().Length > 0;
    }

    private static string NewSeed() => Random.Shared.Next(100000, 1000000).ToString();

    private void NewSeed_Click(object sender, RoutedEventArgs e) => seedBox.Text = NewSeed();

    private void BrowseIso_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "The Dark Alliance disc image to randomize (it is only read)",
            Filter = "Disc image|*.iso|All Files|*.*"
        };
        if (Path.GetDirectoryName(Source) is { Length: > 0 } dir && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        if (dialog.ShowDialog(this) == true) sourceBox.Text = dialog.FileName;
    }

    private void BrowseSourceFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "The folder of Dark Alliance's files (the one holding BG\\DATA, or BG\\DATA itself)",
            UseDescriptionForTitle = true
        };
        if (Directory.Exists(Source)) dialog.SelectedPath = Source;
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) sourceBox.Text = dialog.SelectedPath;
    }

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Where the randomized level GOBs and the spoiler log go",
            UseDescriptionForTitle = true
        };
        var current = outputBox.Text.Trim();
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        else if (SourceHome() is { } home && Directory.Exists(home)) dialog.SelectedPath = home;
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        outputBox.Text = dialog.SelectedPath;
        _outputEdited = true;
    }

    private void BrowseDisc_Click(object sender, RoutedEventArgs e)
    {
        var current = discBox.Text.Trim();
        var dialog = new SaveFileDialog
        {
            Title = "The randomized copy of the disc image",
            Filter = "Disc image|*.iso|All Files|*.*",
            FileName = current.Length > 0 ? Path.GetFileName(current) : ""
        };
        if (Path.GetDirectoryName(current) is { Length: > 0 } dir && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        if (dialog.ShowDialog(this) != true) return;
        discBox.Text = dialog.FileName;
        _discEdited = true;
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        var tag = (string)((FrameworkElement)sender).Tag;
        foreach (var r in _rows)
            r.Include = tag == "all" || (tag != "none" && r.Act.StartsWith(tag + ":", StringComparison.Ordinal));
    }

    // ═══════════════════════════════ running ═══════════════════════════════

    private void Log(string line)
    {
        logBox.AppendText(line + Environment.NewLine);
        logBox.ScrollToEnd();
    }

    private void Warn(string text) => MessageBox.Show(this, text, Title0, MessageBoxButton.OK, MessageBoxImage.Warning);

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        levelGrid.CommitEdit(DataGridEditingUnit.Row, true);
        var source = Source;
        var seed = Seed;
        var output = outputBox.Text.Trim();
        var makeDisc = SourceIsDisc && discCheck.IsChecked == true;
        var disc = discBox.Text.Trim();
        var levels = _rows.Where(r => r.Include).Select(r => r.Level).ToList();
        if (!File.Exists(source) && !Directory.Exists(source))
        {
            Warn("Pick the game: its disc image (.iso), or the folder of its files.");
            return;
        }

        if (seed.Length == 0)
        {
            Warn("Type a seed (any word or number), or press New Seed.");
            return;
        }

        if (output.Length == 0)
        {
            Warn("Pick the output folder for the randomized levels.");
            return;
        }

        if (levels.Count == 0)
        {
            Warn("Tick the levels to randomize.");
            return;
        }

        if (makeDisc && disc.Length == 0)
        {
            Warn("Pick where the randomized copy of the disc image goes, or untick Disc image.");
            return;
        }

        try
        {
            if (makeDisc && string.Equals(Path.GetFullPath(disc), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            {
                Warn("The randomized copy must not be the original disc image: pick another name.");
                return;
            }

            Path.GetFullPath(output);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Warn("That path can't be used: " + ex.Message);
            return;
        }

        if (makeDisc && File.Exists(disc) &&
            MessageBox.Show(this, $"{disc} is there already. Replace it?", Title0, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        foreach (var r in _rows)
        {
            r.Result = r.Include ? "waiting" : "";
            r.Time = "";
        }

        logBox.Clear();
        SetBusy(true);
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        var done = 0;
        try
        {
            Log($"Seed \"{seed}\": {levels.Count} levels from {source}");
            var src = await Task.Run(() => new LevelSource(source), token);
            var reports = await Task.Run(() => RandomizerRun.Run(src, output, seed, levels,
                status => Dispatcher.InvokeAsync(() => { statusText.Text = status; }),
                rep => Dispatcher.InvokeAsync(() =>
                {
                    done++;
                    progressBar.Value = (double)done / levels.Count;
                    var row = _rows.First(r => r.Level == rep.Level);
                    row.Result = rep.Detail;
                    row.Time = rep.Time > TimeSpan.Zero ? $"{rep.Time.TotalSeconds:F0} s" : "";
                    Log($"{rep.Level}: {rep.Detail}");
                }), token), token);
            var written = reports.Count(r => r.Outcome == LevelOutcome.Written);
            var spoiler = RandomizerRun.SpoilerPath(output, seed);
            Log($"{written} levels written to {output}; spoilers in {Path.GetFileName(spoiler)}.");
            if (makeDisc && written > 0)
            {
                progressBar.IsIndeterminate = true;
                await Task.Run(() => RandomizerRun.MakeDisc(source, disc, reports,
                    s => Dispatcher.InvokeAsync(() => { statusText.Text = s; }), token), token);
                Log("The randomized disc image: " + disc);
            }

            App.Settings[SourceSetting] = source;
            App.Settings[SeedSetting] = seed;
            App.Settings[OutputSetting] = _outputEdited ? output : "";
            App.Settings[DiscSetting] = discCheck.IsChecked == true;
            App.Settings[DiscOutputSetting] = _discEdited ? disc : "";
            App.Settings[SkipSetting] = string.Join(",", _rows.Where(r => !r.Include).Select(r => r.Level));
            App.SaveSettings();

            await Dispatcher.InvokeAsync(() => { }); // the last log lines first
            var problems = reports.Where(r => r.Outcome is LevelOutcome.Failed or LevelOutcome.Error or LevelOutcome.Missing).ToList();
            var text = $"{written} of {levels.Count} levels randomized with seed \"{seed}\" and written to {output}" +
                       (makeDisc && written > 0 ? $", and into the copy of the disc image:\n{disc}" : ".") +
                       $"\n\nThe spoilers (where everything went) are in \"{Path.GetFileName(spoiler)}\" there. Start a new game to play them." +
                       (problems.Count > 0 ? $"\n\nLeft as they are: {string.Join(", ", problems.Select(p => p.Level))} (see the log)." : "");
            MessageBox.Show(this, text, Title0, MessageBoxButton.OK, problems.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            Log("Cancelled: the levels finished so far are in the output folder.");
        }
        catch (Exception ex)
        {
            Log("Failed: " + ex.Message);
            Warn(ex.Message);
        }
        finally
        {
            _cancel.Dispose();
            _cancel = null;
            foreach (var row in _rows.Where(w => w.Result == "waiting")) row.Result = "";
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        runButton.IsEnabled = !busy;
        cancelButton.IsEnabled = busy;
        closeButton.IsEnabled = !busy;
        fieldsGrid.IsEnabled = !busy;
        levelGrid.IsReadOnly = busy;
        progressBar.IsIndeterminate = false;
        progressBar.Value = 0;
        progressBar.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        if (!busy) statusText.Text = "";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cancel?.Cancel();
        statusText.Text = "Cancelling after the level being randomized…";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_cancel == null) return;
        e.Cancel = true;
        MessageBox.Show(this, "The levels are being randomized: wait for it to finish, or press Cancel first.", Title0,
            MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
