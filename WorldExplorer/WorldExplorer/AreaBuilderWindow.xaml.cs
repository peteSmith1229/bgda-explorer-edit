// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/AreaBuilderWindow.xaml.cs
//
// Build Area (Dark Alliance): the window of AreaBuilderModel. Each tab's button reads its
// fields, runs one step of the model away from the window's thread, and puts what the step
// reports in the log. The folders and the level names typed are remembered.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using JetBlackEngineLib.Data.World;
using WorldExplorer.Themes;
using FolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;

namespace WorldExplorer;

public partial class AreaBuilderWindow : Window
{
    private const string Title0 = "Build Area";
    private const string GameSetting = "AreaBuilder.GameFolder";
    private const string WorkSetting = "AreaBuilder.WorkFolder";
    private const string LevelSetting = "AreaBuilder.Level";
    private const string SourceSetting = "AreaBuilder.Source";

    private readonly AreaBuilderModel _model = new();
    private bool _busy;

    /// <summary>The files written while the window was open, newest last.</summary>
    public IReadOnlyList<string> Written => _model.Written;

    public AreaBuilderWindow()
    {
        InitializeComponent();
        ThemeManager.Attach(this);
        var game = App.Settings.Get(GameSetting, "") ?? "";
        if (game.Length == 0) game = App.Settings.Get("Files.DataPath", "") ?? "";
        gameBox.Text = game;
        workBox.Text = App.Settings.Get(WorkSetting, "") ?? "";
        var level = App.Settings.Get(LevelSetting, "") ?? "";
        var source = App.Settings.Get(SourceSetting, "") ?? "";
        foreach (var box in new[] { pieceLevelBox, holeLevelBox, floorAreaBox, doorLevelA }) box.Text = level;
        foreach (var box in new[] { copyFromBox, floorLevelBox, floorSourceBox }) box.Text = source;
        statusText.Text = "Nothing is written until a button is pressed.";
    }

    // ═══════════════════════════════ folders ═══════════════════════════════

    private void BrowseGame_Click(object sender, RoutedEventArgs e) =>
        Browse(gameBox, "The folder of the game's level files (BG\\DATA)");

    private void BrowseWork_Click(object sender, RoutedEventArgs e) =>
        Browse(workBox, "The work folder: where the levels being built are kept and written");

    private static void Browse(TextBox box, string description)
    {
        using var dialog = new FolderBrowserDialog { Description = description, UseDescriptionForTitle = true };
        var current = box.Text.Trim();
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        box.Text = dialog.SelectedPath;
    }

    // ═══════════════════════════════ running a step ═══════════════════════════════

    private void Log(string text)
    {
        logBox.AppendText(text.TrimEnd() + Environment.NewLine + Environment.NewLine);
        logBox.ScrollToEnd();
    }

    private void Warn(string text) => MessageBox.Show(this, text, Title0, MessageBoxButton.OK, MessageBoxImage.Warning);

    /// <summary>Runs one step of the model, with the folders as they now are, and logs what it reports.</summary>
    private async Task Run(string doing, Func<string> step, string? level = null, string? source = null)
    {
        if (_busy) return;
        _model.GameFolder = gameBox.Text.Trim();
        _model.WorkFolder = workBox.Text.Trim();
        if (_model.WorkFolder.Length == 0)
        {
            Warn("Choose the work folder: the folder the levels being built are kept in and written to.");
            return;
        }

        _busy = true;
        tabs.IsEnabled = false;
        progressBar.Visibility = Visibility.Visible;
        statusText.Text = doing + "…";
        try
        {
            var text = await Task.Run(step);
            Log(text);
            statusText.Text = "Done: " + doing.ToLowerInvariant() + ".";
            App.Settings[GameSetting] = _model.GameFolder;
            App.Settings[WorkSetting] = _model.WorkFolder;
            if (!string.IsNullOrWhiteSpace(level))
            {
                App.Settings[LevelSetting] = AreaBuilderModel.CleanName(level);
                foreach (var box in new[] { pieceLevelBox, holeLevelBox, floorAreaBox, doorLevelA })
                {
                    if (box.Text.Trim().Length == 0) box.Text = AreaBuilderModel.CleanName(level);
                }
            }

            if (!string.IsNullOrWhiteSpace(source))
            {
                App.Settings[SourceSetting] = AreaBuilderModel.CleanName(source);
                if (floorSourceBox.Text.Trim().Length == 0) floorSourceBox.Text = AreaBuilderModel.CleanName(source);
            }
        }
        catch (AreaBuilderException ex)
        {
            statusText.Text = "Not done.";
            Warn(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            statusText.Text = "Not done.";
            Log("Not done: " + ex.Message);
            Warn(ex.Message);
        }
        finally
        {
            _busy = false;
            tabs.IsEnabled = true;
            progressBar.Visibility = Visibility.Hidden;
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_busy) return;
        e.Cancel = true;
        MessageBox.Show(this, "A step is still running: wait for it to finish.", Title0, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ═══════════════════════════════ the tabs ═══════════════════════════════

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        var name = newNameBox.Text;
        if (emptyRadio.IsChecked == true)
        {
            string from = floorLevelBox.Text, piece = floorPieceBox.Text, columns = floorColumnsBox.Text, rows = floorRowsBox.Text;
            await Run("Making the empty level", () => _model.NewEmpty(name, from, piece, columns, rows), name, from);
        }
        else
        {
            var from = copyFromBox.Text;
            var everything = everythingRadio.IsChecked == true;
            await Run("Copying the level", () => _model.NewCopy(name, from, everything), name, from);
        }
    }

    private async void FindFloor_Click(object sender, RoutedEventArgs e)
    {
        var from = floorLevelBox.Text;
        await Run("Looking for floor pieces", () => _model.FloorPieces(from));
    }

    private async void SetDown_Click(object sender, RoutedEventArgs e)
    {
        string level = pieceLevelBox.Text, from = pieceFromBox.Text, pieces = piecesBox.Text, x = pieceXBox.Text, y = pieceYBox.Text, z = pieceZBox.Text;
        var turns = Math.Max(0, pieceTurnBox.SelectedIndex);
        var collision = pieceCollisionBox.SelectedIndex switch
        {
            1 => BgdaPieceCollision.Box,
            2 => BgdaPieceCollision.None,
            _ => BgdaPieceCollision.Shape,
        };
        var tint = pieceTintBox.IsChecked == true;
        await Run("Setting the pieces down", () => _model.SetDown(level, from, pieces, x, y, z, turns, collision, tint), level);
    }

    private async void TakeOut_Click(object sender, RoutedEventArgs e)
    {
        string level = pieceLevelBox.Text, pieces = takeOutBox.Text;
        var clear = takeOutCollisionBox.IsChecked == true;
        await Run("Taking the pieces out", () => _model.TakeOut(level, pieces, clear), level);
    }

    private static (string X, string Y) Pair(string text)
    {
        var parts = text.Split(new[] { ',', ';' }, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : (text, "");
    }

    private static AreaBuilderDoorFields DoorFields(TextBox trigger, TextBox arrive, TextBox facing, ComboBox icon, TextBox key, TextBox text, TextBox others)
    {
        var (tx, ty) = Pair(trigger.Text);
        var (ax, ay) = Pair(arrive.Text);
        var fields = new AreaBuilderDoorFields
        {
            TriggerX = tx, TriggerY = ty, ArriveX = ax, ArriveY = ay, Facing = facing.Text,
            Icon = (icon.SelectedItem as ComboBoxItem)?.Content as string ?? "north", PromptKey = key.Text,
        };
        fields.Prompts[0] = text.Text;
        var more = others.Text.Split('|');
        for (var i = 0; i < 4 && i < more.Length; i++) fields.Prompts[i + 1] = more[i].Trim();
        return fields;
    }

    private async void Join_Click(object sender, RoutedEventArgs e)
    {
        string a = doorLevelA.Text, b = doorLevelB.Text;
        var fieldsA = DoorFields(doorTriggerA, doorArriveA, doorFacingA, doorIconA, doorKeyA, doorTextA, doorOthersA);
        var fieldsB = DoorFields(doorTriggerB, doorArriveB, doorFacingB, doorIconB, doorKeyB, doorTextB, doorOthersB);
        await Run("Joining the levels", () => _model.Join(a, fieldsA, b, fieldsB), a);
    }

    private async void Hole_Click(object sender, RoutedEventArgs e)
    {
        string level = holeLevelBox.Text, x0 = holeX0Box.Text, y0 = holeY0Box.Text, x1 = holeX1Box.Text, y1 = holeY1Box.Text;
        string z0 = holeZ0Box.Text, z1 = holeZ1Box.Text, pieces = holePiecesBox.Text;
        var close = holeCloseBox.IsChecked == true;
        await Run("Cutting the hole", () => _model.CutHole(level, x0, y0, x1, y1, z0, z1, pieces, close), level);
    }

    private async void Floor_Click(object sender, RoutedEventArgs e)
    {
        string level = floorAreaBox.Text, source = floorSourceBox.Text, period = periodBox.Text;
        bool paintOut = paintOutBox.IsChecked == true, paintIn = paintInBox.IsChecked == true, newFloor = newFloorBox.IsChecked == true;
        await Run("Repainting the floor", () => _model.RepaintFloor(level, source, paintOut, paintIn, newFloor, period), level, source);
    }
}
