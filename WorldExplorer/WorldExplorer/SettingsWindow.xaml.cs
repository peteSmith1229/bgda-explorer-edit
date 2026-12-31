using JetBlackEngineLib.Data.Textures;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Forms;
using WorldExplorer.Infrastructure;
using WorldExplorer.Themes;
using WorldExplorer.WorldDefs;
using WpfControls = System.Windows.Controls;
using Media = System.Windows.Media;

namespace WorldExplorer;

/// <summary>
/// Application settings. Saving stores everything in <see cref="App.Settings"/>;
/// the caller decides whether the open file needs reloading.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>A line of a hex dump: the Up and Down keys change the length by one.</summary>
    private const int HexDumpLineLength = 16;

    public SettingsWindow()
    {
        InitializeComponent();
        ThemeManager.Attach(this);
        FitToScreen();

        engineVersionBox.ItemsSource = GameOption.All;
        engineVersionBox.SelectedItem = GameOption.FromSettings();

        darkThemeRadio.IsChecked = ThemeManager.Current == AppTheme.Dark;
        lightThemeRadio.IsChecked = ThemeManager.Current == AppTheme.Light;

        moreInfoCheckBox.IsChecked = Controls.HelpText.ShowAll;

        dataPathTextblock.Text = App.Settings.Get("Files.DataPath", "");
        reopenLastFileCheckBox.IsChecked = App.Settings.Get("Files.ReopenLastFile", true);
        patchNotesCheckBox.IsChecked = App.Settings.Get(ExecutableEditorWindow.PatchNotesSetting, false);
        forceOpaqueCheckBox.IsChecked = App.ForceOpaqueSetting;
        worldLightCheckBox.IsChecked = App.WorldLightSetting;
        waterCheckBox.IsChecked = Win3D.WaterVisuals.Show;
        gizmoSizeSlider.Value = App.Settings.Get("Editor.GizmoScale", 1.0);

        foreach (var style in ObjectMarkers.All)
        {
            markerLegend.Children.Add(LegendItem(style.Color, style.Label, style.Sphere));
        }

        markerLegend.Children.Add(LegendItem(ObjectMarkers.YellowCube, "Not a class the game creates", false));
        _missingModelLegend = LegendItem(ObjectMarkers.MissingModel, "Model not found", false);
        markerLegend.Children.Add(_missingModelLegend);
        var renderMode = ObjectMarkers.RenderMode;
        renderModelsRadio.IsChecked = renderMode == ObjectRenderMode.Rendered;
        renderMarkersRadio.IsChecked = renderMode == ObjectRenderMode.Markers;
        renderCubesRadio.IsChecked = renderMode == ObjectRenderMode.YellowCubes;
        ShowRenderMode();

        var range = $"{App.MinHexDumpLength} to {App.MaxHexDumpLength:N0} bytes";
        hexDumpLengthHint.Text = "How much of an entry Details shows as a hex dump when there is no decoder for it, " +
                                 $"or decoding it fails: {range}, {HexDumpLineLength} to a line. " +
                                 "Long dumps take a moment to show.";
        hexDumpLengthError.Text = $"Enter a whole number from {range}.";
        hexDumpLengthBox.Text = App.HexDumpLengthSetting.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Keeps the window within the screen the main window is on: no taller than its work area (the options then scroll)
    /// and not past its edges. A large display scaling, as 4K screens and TVs use, leaves less height than the options need.
    /// </summary>
    private void FitToScreen()
    {
        if (System.Windows.Application.Current?.MainWindow is not { } main || ReferenceEquals(main, this)) return;
        var handle = new System.Windows.Interop.WindowInteropHelper(main).Handle;
        if (handle == IntPtr.Zero) return;

        const double gap = 12;
        var area = Screen.FromHandle(handle).WorkingArea;       // in pixels
        var dpi = Media.VisualTreeHelper.GetDpi(main);
        double top = area.Top / dpi.DpiScaleY, bottom = area.Bottom / dpi.DpiScaleY;
        double left = area.Left / dpi.DpiScaleX, right = area.Right / dpi.DpiScaleX;
        MaxHeight = Math.Max(240, bottom - top - 2 * gap);

        // Centred on the main window, it can still reach past an edge.
        Loaded += (_, _) =>
        {
            Top = Math.Max(top + gap, Math.Min(Top, bottom - gap - ActualHeight));
            Left = Math.Max(left + gap, Math.Min(Left, right - gap - ActualWidth));
        };
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        // Save is disabled while the hex dump length isn't a number in range.
        if (!TryReadHexDumpLength(out var hexDumpLength)) return;

        var game = engineVersionBox.SelectedItem as GameOption ?? GameOption.All[0];
        var theme = lightThemeRadio.IsChecked == true ? AppTheme.Light : AppTheme.Dark;

        GameOption.SaveToSettings(game);
        App.Settings["Appearance.Theme"] = theme.ToString();
        Controls.HelpText.ShowAll = moreInfoCheckBox.IsChecked == true;
        App.Settings[Controls.HelpText.ShowAllSetting] = Controls.HelpText.ShowAll;
        App.Settings["Files.DataPath"] = dataPathTextblock.Text.Trim();
        App.Settings["Files.ReopenLastFile"] = reopenLastFileCheckBox.IsChecked == true;
        App.Settings[ExecutableEditorWindow.PatchNotesSetting] = patchNotesCheckBox.IsChecked == true;
        App.Settings["Textures.ForceOpaque"] = forceOpaqueCheckBox.IsChecked == true;
        App.Settings["Textures.WorldLight"] = worldLightCheckBox.IsChecked == true;
        App.Settings[Win3D.WaterVisuals.ShowSetting] = waterCheckBox.IsChecked == true;
        App.Settings["Editor.GizmoScale"] = gizmoSizeSlider.Value;
        App.Settings[ObjectMarkers.RenderSetting] = SelectedRenderMode().ToString();
        App.Settings["Details.HexDumpLength"] = hexDumpLength;
        PalEntry.ForceOpaque = forceOpaqueCheckBox.IsChecked == true;
        JetBlackEngineLib.Data.World.BgdaWorldLight.Show = worldLightCheckBox.IsChecked == true;

        if (theme != ThemeManager.Current)
        {
            ThemeManager.Apply(theme);
        }

        App.SaveSettings();
        DialogResult = true;
    }

    private void EngineVersionBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var note = (engineVersionBox.SelectedItem as GameOption)?.Note;
        gameNoteText.Text = note ?? "";
        gameNoteText.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        using FolderBrowserDialog dialog = new() { Description = "Choose the game's data folder", UseDescriptionForTitle = true };

        // Start in the current folder when it's valid.
        if (!string.IsNullOrEmpty(dataPathTextblock.Text) && Directory.Exists(dataPathTextblock.Text))
        {
            dialog.SelectedPath = dataPathTextblock.Text;
        }

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            dataPathTextblock.Text = dialog.SelectedPath;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Render models/objects: Rendered (the default), colour-coded markers or yellow cubes
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The legend's "Model not found" entry: shown for Rendered only, the one mode that loads models.</summary>
    private WpfControls.StackPanel? _missingModelLegend;

    private ObjectRenderMode SelectedRenderMode() =>
        renderMarkersRadio.IsChecked == true ? ObjectRenderMode.Markers
        : renderCubesRadio.IsChecked == true ? ObjectRenderMode.YellowCubes
        : ObjectRenderMode.Rendered;

    private void RenderMode_Checked(object sender, RoutedEventArgs e) => ShowRenderMode();

    /// <summary>Says what the chosen mode draws, and shows the legend for the modes that use markers.</summary>
    private void ShowRenderMode()
    {
        if (renderModeHint == null || markerLegend == null) return; // still being built

        const string helpers = " Lights and triggers keep their own shapes.";
        var mode = SelectedRenderMode();
        renderModeHint.Full = mode switch
        {
            ObjectRenderMode.Markers =>
                "Every object is a marker coloured by what it is, as below. No models are loaded. The markers know Dark " +
                "Alliance's objects; other games' objects are yellow cubes." + helpers,
            ObjectRenderMode.YellowCubes => "Every object is a plain yellow cube." + helpers,
            _ => "Each object is drawn with the model the game uses, from the level's GOB, or else from the game's data " +
                 "folder (as the game loads it from the disc). Objects with no model of their own, such as player starts, " +
                 "flames, doors and game logic, are coloured markers, as below." + helpers
        };
        markerLegend.Visibility = mode == ObjectRenderMode.YellowCubes ? Visibility.Collapsed : Visibility.Visible;
        if (_missingModelLegend != null)
            _missingModelLegend.Visibility = mode == ObjectRenderMode.Rendered ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A swatch of <paramref name="color"/> (round for a sphere) and its name, for the marker legend.</summary>
    private static WpfControls.StackPanel LegendItem(Media.Color color, string label, bool round)
    {
        var brush = new Media.SolidColorBrush(color);
        brush.Freeze();
        var swatch = new WpfControls.Border
        {
            Width = 12,
            Height = 12,
            CornerRadius = new CornerRadius(round ? 6 : 2),
            Background = brush,
            BorderBrush = Media.Brushes.Black,
            BorderThickness = new Thickness(0.5),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var text = new WpfControls.TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "Brush.TextSecondary");

        var item = new WpfControls.StackPanel
        {
            Orientation = WpfControls.Orientation.Horizontal,
            Margin = new Thickness(0, 2, 16, 2)
        };
        item.Children.Add(swatch);
        item.Children.Add(text);
        return item;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Hex dump length: a whole number of bytes
    // ─────────────────────────────────────────────────────────────────────────

    private bool TryReadHexDumpLength(out int length) =>
        int.TryParse(hexDumpLengthBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out length) &&
        length is >= App.MinHexDumpLength and <= App.MaxHexDumpLength;

    private void HexDumpLengthBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var valid = TryReadHexDumpLength(out _);
        SaveButton.IsEnabled = valid;

        // Hidden, not collapsed: the window keeps its size while the error shows.
        hexDumpLengthHint.Visibility = valid ? Visibility.Visible : Visibility.Hidden;
        hexDumpLengthError.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Only digits can be typed.</summary>
    private void HexDumpLengthBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
        => e.Handled = !e.Text.All(char.IsAsciiDigit);

    /// <summary>Up and Down move to the next or previous whole line of the dump.</summary>
    private void HexDumpLengthBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case System.Windows.Input.Key.Space:
                e.Handled = true; // a space isn't a digit, and typing one doesn't raise PreviewTextInput
                break;

            case System.Windows.Input.Key.Up:
            case System.Windows.Input.Key.Down:
            {
                var current = int.TryParse(hexDumpLengthBox.Text.Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var typed)
                    ? typed
                    : App.HexDumpLengthSetting;
                var next = e.Key == System.Windows.Input.Key.Up
                    ? (current / HexDumpLineLength + 1) * HexDumpLineLength
                    : (current - 1) / HexDumpLineLength * HexDumpLineLength;

                hexDumpLengthBox.Text = Math.Clamp(next, App.MinHexDumpLength, App.MaxHexDumpLength)
                    .ToString(CultureInfo.InvariantCulture);
                hexDumpLengthBox.CaretIndex = hexDumpLengthBox.Text.Length;
                e.Handled = true;
                break;
            }
        }
    }

    /// <summary>Pasted text must be a number too (surrounding spaces are dropped).</summary>
    private void HexDumpLengthBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        var text = (e.SourceDataObject.GetData(System.Windows.DataFormats.UnicodeText) as string)?.Trim();
        if (string.IsNullOrEmpty(text) || !text.All(char.IsAsciiDigit))
        {
            e.CancelCommand();
            return;
        }

        e.DataObject = new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, text);
    }
}
