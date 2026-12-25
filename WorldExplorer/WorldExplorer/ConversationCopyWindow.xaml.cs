using JetBlackEngineLib.Data.Dialogue;
using Microsoft.Win32;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WorldExplorer.Themes;

namespace WorldExplorer;

/// <summary>
/// Copy a Conversation from Another Level… (ConversationCopyModel.cs): picks a level and its conversations, and says what comes with them. The
/// caller puts <see cref="Plan"/> in the open level.
/// </summary>
public partial class ConversationCopyWindow : Window
{
    private readonly ConversationCopyModel _model;

    /// <summary>What to change, when the window closes with Copy.</summary>
    public ConversationCopy? Plan { get; private set; }

    public ConversationCopyWindow(ConversationCopyModel model)
    {
        InitializeComponent();
        ThemeManager.Attach(this);
        _model = model;
        headerText.Text = $"Copy a conversation to {model.LevelName}";
        FillSources(model.First);
    }

    private void FillSources(ConversationSourceFile? pick)
    {
        sourceBox.ItemsSource = _model.Sources.ToList();
        sourceBox.SelectedItem = pick;
        if (pick == null) ShowRows();
    }

    private void SourceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sourceBox.SelectedItem is not ConversationSourceFile source) return;
        _model.Pick(source);
        ShowRows();
    }

    private void ShowRows()
    {
        rowsPanel.Children.Clear();
        foreach (var row in _model.Rows)
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = row.Title, TextWrapping = TextWrapping.Wrap });
            if (row.Line.Length > 0)
            {
                var line = new TextBlock { Text = row.Line, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
                line.SetResourceReference(StyleProperty, "Text.Secondary");
                text.Children.Add(line);
            }

            var box = new CheckBox { Content = text, Margin = new Thickness(0, 4, 0, 4) };
            box.Click += (_, _) =>
            {
                row.Take = box.IsChecked == true;
                _model.Update();
                ShowSummary();
            };
            rowsPanel.Children.Add(box);
        }

        ShowSummary();
    }

    private void ShowSummary()
    {
        summaryText.Text = _model.Sources.Count == 0
            ? "There are no levels in the open file's folder or the game's data folder (Settings): pick one with Browse…."
            : _model.Summary;
        notesText.Text = string.Join("\n", _model.Notes);
        notesText.Visibility = _model.Notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        copyButton.IsEnabled = _model.Plan is { Files.Count: > 0 };
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "The level to copy from", Filter = "GOB Archive|*.gob|All Files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        FillSources(_model.AddSource(dialog.FileName));
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        Plan = _model.Plan;
        DialogResult = Plan != null;
    }
}
