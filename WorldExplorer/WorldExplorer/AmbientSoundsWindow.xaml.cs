using JetBlackEngineLib.Core;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Sound;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WorldExplorer.Themes;

namespace WorldExplorer;

/// <summary>
/// Ambient Sounds… for a level (AmbientSounds.cs): what is heard in it by itself, and taking that from another level. The clips of one level at a
/// time can be taken before Apply.
/// </summary>
public partial class AmbientSoundsWindow : Window
{
    private readonly ConversationLevel _level;
    private readonly ObservableCollection<AmbientRow> _rows;
    private readonly string? _folder;
    private ConversationLevel? _other;
    private ConversationLevel? _takenFrom;

    private readonly Func<string, VoiceClip, byte[]?> _pending;
    private readonly SoundOutput _output = new();
    private readonly Dictionary<AmbientRow, int> _heard = new();   // how many of a row's clips have been listened to
    private AmbientRow? _chosen;

    /// <summary>What to do to the level, when the window closes with Apply.</summary>
    public AmbientTake? Result { get; private set; }

    /// <param name="folder">Where the other levels' GOBs are looked for first.</param>
    /// <param name="pending">The level's clips that wait to be saved, to listen to.</param>
    public AmbientSoundsWindow(ConversationLevel level, string? folder, Func<string, VoiceClip, byte[]?> pending)
    {
        InitializeComponent();
        ThemeManager.Attach(this);
        _pending = pending;
        _output.Volume = Math.Clamp(App.Settings.Get(CutscenePreviewViewModel.VolumeSetting, 0.8), 0, 1);
        Closed += (_, _) => _output.Dispose();
        _level = level;
        _folder = folder;
        headerText.Text = $"Heard in {level.Name}";
        _rows = new ObservableCollection<AmbientRow>(AmbientSounds.Read(level.File(AmbientSounds.FileName)).Select(g => new AmbientRow(g)));
        _rows.CollectionChanged += (_, _) => ShowEmpty();
        grid.ItemsSource = _rows;
        ShowEmpty();
    }

    private void ShowEmpty()
    {
        emptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var once = AmbientSounds.HeardOnce(_rows.Select(r => r.Sounds).ToList());
        onceText.Text = once.Count == 0 ? "" : $"{Wording.List(once.Select(AmbientSounds.NameOf).ToList(), 3)} {(once.Count == 1 ? "has a single clip, so the game plays it" : "have a single clip each, so the game plays them")} once and never again in the level. A group needs two clips.";
        onceText.Visibility = once.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // ───────────────────────────── listening ─────────────────────────────

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => Choose(grid.SelectedItem as AmbientRow);
    private void OtherList_SelectionChanged(object sender, SelectionChangedEventArgs e) => Choose(otherList.SelectedItem as AmbientRow);

    private void Choose(AmbientRow? row)
    {
        if (row != null) _chosen = row;
        listenButton.IsEnabled = _chosen != null;
    }

    /// <summary>Plays one of the chosen row's clips, the next of them each time.</summary>
    private void Listen_Click(object sender, RoutedEventArgs e)
    {
        if (_chosen is not { } row) return;
        var level = row.Origin ?? _level;
        var clips = row.Sounds.Clips;
        if (clips.Count == 0) return;
        var name = clips[_heard.GetValueOrDefault(row) % clips.Count];
        _heard[row] = _heard.GetValueOrDefault(row) + 1;
        try
        {
            if (AmbientSounds.Clip(level, name, ReferenceEquals(level, _level) ? _pending : null) is not { } bytes)
            {
                heardText.Text = $"{name} isn't in {level.Name.ToUpperInvariant()}{VoiceList.Languages[0].Extension} beside the level's GOB.";
                return;
            }

            var clip = SoundClip.TwoChannels(bytes, SoundClip.BankRate);
            _output.Play(new SoundMix(new[] { new MixedSound(clip, 0, clip.Seconds, 1, 1) }), 0);
            heardText.Text = _output.Works ? $"{name}, {clip.Seconds:0.0} s ({(_heard[row] - 1) % clips.Count + 1} of {clips.Count})" : "This computer has no sound device to play it on.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            heardText.Text = $"{name} can't be played: {ex.Message}";
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in grid.SelectedItems.OfType<AmbientRow>().ToList())
        {
            _rows.Remove(row);
            if (ReferenceEquals(row, _chosen)) _chosen = null;
        }

        Choose(null);
        if (_takenFrom != null && _rows.All(r => r.Origin != _takenFrom)) _takenFrom = null;
    }

    private void Other_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose the level to take sounds from", Filter = "Levels|*.gob|All Files|*.*" };
        if (_folder != null && Directory.Exists(_folder)) dialog.InitialDirectory = _folder;
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _other = ConversationCopyModel.Open(new GobFile(JetBlackEngineLib.EngineVersion.DarkAlliance, dialog.FileName), dialog.FileName);
            otherList.ItemsSource = AmbientSounds.Read(_other.File(AmbientSounds.FileName)).Select(g => new AmbientRow(g, _other)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            MessageBox.Show(this, $"{Path.GetFileName(dialog.FileName)} can't be read: {ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        otherText.Text = otherList.Items.Count == 0 ? $"Nothing is heard in {_other.Name} by itself" : $"Heard in {_other.Name}";
        otherPanel.Visibility = Visibility.Visible;
    }

    private void Take_Click(object sender, RoutedEventArgs e)
    {
        if (_other == null || otherList.SelectedItems.Count == 0) return;
        if (_takenFrom != null && _takenFrom != _other)
        {
            MessageBox.Show(this, $"These rows are from {_takenFrom.Name}. Apply them first, then open this window again for {_other.Name}'s.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _takenFrom = _other;
        foreach (var row in otherList.SelectedItems.OfType<AmbientRow>().ToList()) _rows.Add(new AmbientRow(row.Group(), _other));
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        string? problem;
        try
        {
            var groups = _rows.Select(r => r.Group()).ToList();
            problem = AmbientSounds.Problem(groups);
            if (problem == null)
            {
                Result = AmbientSounds.Take(_takenFrom, _level, groups);
                DialogResult = true;
                return;
            }
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            problem = ex.Message;
        }

        MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}

/// <summary>A row of the window: a group of sounds with its numbers as they are typed.</summary>
public sealed class AmbientRow
{
    private readonly AmbientGroup _group;

    public AmbientRow(AmbientGroup group, ConversationLevel? from = null)
    {
        _group = group;
        Origin = from;
        Title = group.Title;
        From = group.From.ToString();
        To = group.To.ToString();
        Quieter = group.Quieter.ToString();
    }

    /// <summary>The group as it was read, whatever is typed in the row.</summary>
    public AmbientGroup Sounds => _group with { Title = Title.Trim() };

    /// <summary>The level whose banks have the clips; null for this one's own.</summary>
    public ConversationLevel? Origin { get; }

    public string Title { get; set; }
    public string From { get; set; }
    public string To { get; set; }
    public string Quieter { get; set; }
    public string ClipsText => string.Join(", ", _group.Clips.Select(Path.GetFileNameWithoutExtension));
    public string Line => $"{(Title.Length > 0 ? Title : "(no name)")}  ·  after {From} to {To} s  ·  {ClipsText}";

    /// <exception cref="FormatException">Something typed isn't a number.</exception>
    public AmbientGroup Group() => _group with { Title = Title.Trim(), From = Number(From, "After"), To = Number(To, "to"), Quieter = Number(Quieter, "Quieter") };

    private int Number(string text, string column) =>
        int.TryParse(text.Trim(), out var n) ? n : throw new FormatException($"{(Title.Length > 0 ? Title : "A row")}: “{text}” in the column “{column}” isn't a whole number.");
}
