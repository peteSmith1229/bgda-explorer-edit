using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Executable;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WorldExplorer.Themes;

namespace WorldExplorer;

/// <summary>
/// Who May Wear It… for an ARMOR.YAK entry (ArmourWhoMayWear.cs): four hero ticks on each item that wears it, saved into the
/// executable (and GTEXT.LMP's refusal texts) in place. ARMOR.YAK itself doesn't change.
/// </summary>
public partial class ArmourWhoMayWearWindow : Window
{
    private static readonly string[] HeroNames = { "Archer", "Sorceress", "Fighter", "Drizzt" };

    private readonly int _entry;
    private readonly int? _child;
    private readonly string? _dataPath;
    private ArmourWhoMayWear? _model;
    private string? _exePath;
    private string _where = "";
    private string? _namesPath;

    /// <summary>What was written, when the window closes with Save.</summary>
    public ArmourWhoMayWear.SaveResult? Result { get; private set; }

    /// <param name="entry">The ARMOR.YAK entry.</param>
    /// <param name="child">The character's look right-clicked (its hero's ticks are in bold), or null for the whole entry.</param>
    /// <param name="exePath">The executable found (null: none), and <paramref name="where"/> how.</param>
    /// <param name="namesPath">GTEXT.LMP found, or null.</param>
    /// <param name="dataPath">ARMOR.YAK's folder: where GTEXT.LMP is looked for first when another executable is chosen.</param>
    public ArmourWhoMayWearWindow(int entry, int? child, string title, string? exePath, string where, string? namesPath, string? dataPath)
    {
        InitializeComponent();
        ThemeManager.Attach(this);
        _entry = entry;
        _child = child;
        _dataPath = dataPath;
        headerText.Text = title;
        Load(exePath, where, namesPath, null);
    }

    private void Load(string? exePath, string where, string? namesPath, IReadOnlyDictionary<int, Heroes>? keepTicks)
    {
        _exePath = exePath;
        _where = where;
        _namesPath = namesPath;
        _model = null;
        rowsPanel.Children.Clear();
        noItemsText.Visibility = Visibility.Collapsed;

        if (exePath == null)
        {
            ShowNoItems("There's no executable to keep the items in. WorldExplorer uses the one last opened or saved in Executable " +
                        "Tuning, or else SLES_506.72 (US: SLUS_200.35) next to the game's data: choose yours with Other Executable….");
            Refresh();
            return;
        }

        try
        {
            _model = ArmourWhoMayWear.Open(_entry, exePath, where, namesPath);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
        {
            ShowNoItems($"{exePath} can't be read: {ex.Message}");
            Refresh();
            return;
        }

        foreach (var row in _model.Rows)
        {
            if (keepTicks != null && keepTicks.TryGetValue(row.Item.Index, out var ticked))
            {
                for (var c = 0; c < 4; c++) row.Tick(c, ((int)ticked >> c & 1) != 0);
            }

            rowsPanel.Children.Add(RowPanel(row));
        }

        if (_model.Rows.Count == 0 && _model.Exe.ItemsProblem() is { } itemsProblem)
            ShowNoItems($"The items of {Path.GetFileName(exePath)} can't be read: {itemsProblem}");
        else if (_model.Rows.Count == 0)
            ShowNoItems($"No item of {Path.GetFileName(exePath)} wears this entry. Point one at it in Executable Tuning (Items tab, " +
                        "Model), then keep it to some heroes here.");
        Refresh();
    }

    private UIElement RowPanel(ArmourWhoMayWear.Row row)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(new TextBlock
        {
            Text = row.Name + (row.Enchanted ? " — this is its enchanted look, worn when it has a +N" : ""),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        var ticks = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        for (var c = 0; c < 4; c++)
        {
            var heroClass = c;
            var box = new CheckBox
            {
                Content = $"{HeroNames[c]} ({ArmorYakInfo.Characters[c].ToLowerInvariant()})",
                IsChecked = row.IsTicked(c),
                IsEnabled = _model!.CanEdit,
                Margin = new Thickness(0, 0, 16, 6),
                FontWeight = _child == c ? FontWeights.SemiBold : FontWeights.Normal,
                ToolTip = $"Whether the {HeroNames[c]} may equip {row.Item.Name}; the {HeroNames[c]} wears the " +
                          $"{ArmorYakInfo.Characters[c].ToLowerInvariant()} look of each ARMOR.YAK entry."
            };
            box.Checked += (_, _) => Ticked(row, heroClass, true);
            box.Unchecked += (_, _) => Ticked(row, heroClass, false);
            ticks.Children.Add(box);
        }

        panel.Children.Add(ticks);
        return panel;
    }

    private void Ticked(ArmourWhoMayWear.Row row, int heroClass, bool on)
    {
        row.Tick(heroClass, on);
        Refresh();
    }

    private void ShowNoItems(string text)
    {
        noItemsText.Text = text;
        noItemsText.Visibility = Visibility.Visible;
    }

    private void Refresh()
    {
        var notes = _model?.Notes() ?? new List<string>();
        notesText.Full = string.Join("\n", notes);
        notesText.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var looks = _model?.LooksNote();
        looksText.Full = looks ?? "";
        looksText.Visibility = looks != null ? Visibility.Visible : Visibility.Collapsed;
        filesText.Full = _model?.FilesText() ??
                         (_exePath == null ? "No executable." : $"{_exePath} ({_where})") +
                         (_namesPath == null ? "" : $"\n{_namesPath}");
        saveButton.IsEnabled = _model?.CanSave == true;
    }

    private Dictionary<int, Heroes>? CurrentTicks() => _model?.Rows.ToDictionary(r => r.Item.Index, r => r.Ticked);

    private void OtherExecutable_Click(object sender, RoutedEventArgs e)
    {
        var open = new OpenFileDialog
        {
            Title = "The Dark Alliance executable to keep the items in (SLES_506.72, or SLUS_200.35 for the US version)",
            Filter = "PS2 Executable|SLES_506.72;SLUS_200.35;SLES_*;SLUS_*;*.*|All Files|*.*"
        };
        if (_exePath != null && Path.GetDirectoryName(_exePath) is { } folder && Directory.Exists(folder))
        {
            open.InitialDirectory = folder;
            open.FileName = Path.GetFileName(_exePath);
        }

        if (open.ShowDialog(this) != true) return;
        // remembered as Executable Tuning remembers what it opens (the level view checks ItemProp objects against it too)
        App.Settings[LevelItemPropCheck.ExecutableSetting] = open.FileName;
        App.SaveSettings();
        var names = _namesPath ?? ItemEditorModel.FindGameFile("GTEXT.LMP", new[] { _dataPath, Path.GetDirectoryName(open.FileName) });
        Load(open.FileName, "the executable you chose", names,
            string.Equals(open.FileName, _exePath, StringComparison.OrdinalIgnoreCase) ? CurrentTicks() : null);
    }

    private void OtherNames_Click(object sender, RoutedEventArgs e)
    {
        var open = new OpenFileDialog
        {
            Title = "The game's text (GTEXT.LMP) for the refusal's texts",
            Filter = "Game text|GTEXT.LMP|All Files|*.*"
        };
        var current = _namesPath ?? _dataPath;
        if (current != null && (Directory.Exists(current) ? current : Path.GetDirectoryName(current)) is { } folder && Directory.Exists(folder))
            open.InitialDirectory = folder;
        if (open.ShowDialog(this) != true) return;
        Load(_exePath, _where, open.FileName, CurrentTicks());
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_model == null) return;
        try
        {
            Result = _model.Save();
            DialogResult = true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message + " Nothing was saved.", "Who May Wear It", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var readOnly = ex is UnauthorizedAccessException
                ? " If the file is read-only (as files copied from a disc are), clear Read-only in its Properties and save again."
                : "";
            MessageBox.Show(this, ex.Message + readOnly, "Who May Wear It", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
