using JetBlackEngineLib.Data.Animation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using WorldExplorer.Themes;

namespace WorldExplorer;

/// <summary>Sounds… for an animation (AnimationSounds.cs): which sounds are heard while it plays, when, and how loud.</summary>
public partial class AnimationSoundsWindow : Window
{
    private readonly ObservableCollection<AnimationSoundRow> _rows;

    /// <summary>The sounds as they are to be, when the window closes with Apply.</summary>
    public IReadOnlyList<AnimationSound> Sounds { get; private set; } = Array.Empty<AnimationSound>();

    /// <param name="offered">The names of the sounds in the animation's archive.</param>
    public AnimationSoundsWindow(string name, int frames, IReadOnlyList<AnimationSound> sounds, IReadOnlyList<string> offered)
    {
        InitializeComponent();
        ThemeManager.Attach(this);
        headerText.Text = $"{name}, {frames:N0} frames";
        DataContext = offered;
        _rows = new ObservableCollection<AnimationSoundRow>(sounds.Select(s => new AnimationSoundRow(s)));
        _rows.CollectionChanged += (_, _) => ShowEmpty();
        grid.ItemsSource = _rows;
        ShowEmpty();
    }

    private void ShowEmpty() => emptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var row = new AnimationSoundRow();
        _rows.Add(row);
        grid.SelectedItem = row;
        grid.ScrollIntoView(row);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in grid.SelectedItems.OfType<AnimationSoundRow>().ToList()) _rows.Remove(row);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        string? problem;
        try
        {
            var sounds = _rows.Select(r => r.Sound()).ToList();
            problem = AnimationSounds.Problem(sounds);
            if (problem == null)
            {
                Sounds = sounds;
                DialogResult = true;
                return;
            }
        }
        catch (FormatException ex)
        {
            problem = ex.Message;
        }

        MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
