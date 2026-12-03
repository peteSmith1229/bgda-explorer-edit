using JetBlackEngineLib.Data.Textures.Logo;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using WorldExplorer.Themes;

namespace WorldExplorer;

/// <summary>
/// Changes the words of the Baldur's Gate: Dark Alliance title in <c>langmenu.tex</c> (the PAL language menu) or
/// <c>title.tex</c>: a text box for "Baldur's Gate", one for "Dark Alliance" and one for a new line under the
/// title, each with its font, size and place, and a live preview. The drawing is done by
/// <see cref="LogoTextEditor"/>; this window rasterizes the text with WPF fonts and shows the result.
/// </summary>
public partial class LogoTextWindow : Window
{
    private static readonly LogoLine[] Lines = { LogoLine.BaldursGate, LogoLine.DarkAlliance, LogoLine.Subtitle };

    private readonly LogoTextEditor _editor;
    private readonly Dictionary<LogoLine, LogoLineLook> _looks;
    private readonly Dictionary<LogoLine, Action> _refreshers = new();
    private float[]? _frame;
    private int _version;
    private bool _building;

    /// <summary>The new texture, when the window closes with Apply.</summary>
    public byte[]? ResultTex { get; private set; }

    /// <summary>Save the archive after applying (the "Apply and Save .LMP…" button).</summary>
    public bool SaveArchiveAfter { get; private set; }

    /// <summary>How many pixels the result changed.</summary>
    public int ChangedPixels { get; private set; }

    internal IReadOnlyDictionary<LogoLine, LogoLineLook> Looks => _looks;

    /// <param name="editor">The editor of the texture as it was before any edit with this window.</param>
    /// <param name="looks">The settings from the last time (null: the original text).</param>
    internal LogoTextWindow(LogoTextEditor editor, IReadOnlyDictionary<LogoLine, LogoLineLook>? looks)
    {
        _editor = editor;
        _looks = Lines.ToDictionary(l => l, l => looks != null && looks.TryGetValue(l, out var look)
            ? look.Clone()
            : LogoLineLook.For(editor.Preset.Anchors[l]));
        InitializeComponent();
        ThemeManager.Attach(this);

        headerText.Text = editor.Preset.Description;
        if (!editor.IsStock)
        {
            noteText.Text = "This texture is not the one on the disc (it has been edited before). Lines are taken off " +
                            "where they are on the original picture, so anything added elsewhere stays. For a clean " +
                            "result, start from the original archive.";
            noteText.Visibility = Visibility.Visible;
        }

        previewImage.Source = LogoTextRasterizer.ToBitmap(editor.OriginalBgra(), editor.Width, editor.Height,
            !editor.Preset.HasAlpha);
        BuildPanels();
        Loaded += async (_, _) => await PrepareAsync();
    }

    private async Task PrepareAsync()
    {
        busyPanel.Visibility = Visibility.Visible;
        var progress = new Progress<double>(p => busyBar.Value = p);
        try
        {
            await Task.Run(() => _editor.Prepare(progress));
        }
        catch (Exception ex)
        {
            busyText.Text = "Couldn't take the title off: " + ex.Message;
            return;
        }

        busyPanel.Visibility = Visibility.Collapsed;
        applyButton.IsEnabled = true;
        exportButton.IsEnabled = true;
        await RenderAsync();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Settings panels
    // ─────────────────────────────────────────────────────────────────────────

    private void BuildPanels()
    {
        _building = true;
        linesPanel.Children.Clear();
        _refreshers.Clear();
        AddLinePanel(LogoLine.BaldursGate, "\"Baldur's Gate\"");
        AddLinePanel(LogoLine.DarkAlliance, "\"Dark Alliance\"");
        AddLinePanel(LogoLine.Subtitle, "New line under the title");
        _building = false;
    }

    private void AddLinePanel(LogoLine line, string title)
    {
        var look = _looks[line];
        var anchor = _editor.Preset.Anchors[line];
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("Text.Section") });

        CheckBox? change = null;
        if (line != LogoLine.Subtitle)
        {
            change = new CheckBox { Content = "Change this line", IsChecked = look.Change, Margin = new Thickness(0, 0, 0, 6) };
            change.Checked += (_, _) => Set(() => look.Change = true);
            change.Unchecked += (_, _) => Set(() => look.Change = false);
            panel.Children.Add(change);
        }

        var text = new TextBox { Text = look.Text, Margin = new Thickness(0, 0, 0, 4) };
        text.TextChanged += (_, _) =>
        {
            if (_building) return;
            look.Text = text.Text;
            if (change != null && change.IsChecked != true && text.Text != anchor.Text) change.IsChecked = true;
            Changed();
        };
        panel.Children.Add(text);

        CheckBox? crescent = null;
        if (line == LogoLine.DarkAlliance)
        {
            crescent = new CheckBox
            {
                Content = "Keep the crescent moon as the D", IsChecked = look.CrescentAsD, Margin = new Thickness(0, 4, 0, 0),
                ToolTip = "When the text starts with D, the crescent stays as its first letter. Untick to take the crescent off and draw the whole text."
            };
            crescent.Checked += (_, _) => Set(() => look.CrescentAsD = true);
            crescent.Unchecked += (_, _) => Set(() => look.CrescentAsD = false);
            panel.Children.Add(crescent);
        }

        ComboBox? styleBox = null;
        if (line == LogoLine.Subtitle)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(RowLabel("Look of"));
            styleBox = new ComboBox { ItemsSource = new[] { "\"Dark Alliance\"", "\"Baldur's Gate\"" } };
            styleBox.SelectedIndex = look.StyleFrom == LogoLine.BaldursGate ? 1 : 0;
            var box = styleBox;
            box.SelectionChanged += (_, _) => Set(() => look.StyleFrom = box.SelectedIndex == 1 ? LogoLine.BaldursGate : LogoLine.DarkAlliance);
            row.Children.Add(styleBox);
            panel.Children.Add(row);
        }

        // Font and placement, folded away.
        var more = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        var toggle = new ToggleButton
        {
            Content = "Font, size and place…", Style = (Style)FindResource("ToggleButton.Subtle"),
            HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 6, 0, 0)
        };
        toggle.Checked += (_, _) => more.Visibility = Visibility.Visible;
        toggle.Unchecked += (_, _) => more.Visibility = Visibility.Collapsed;
        panel.Children.Add(toggle);
        panel.Children.Add(more);

        var fontRow = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        fontRow.Children.Add(RowLabel("Font"));
        var font = new ComboBox { ItemsSource = LogoTextRasterizer.FontNames(), SelectedItem = look.Font, IsEditable = false };
        font.SelectionChanged += (_, _) =>
        {
            if (font.SelectedItem is string name) Set(() => look.Font = name);
        };
        fontRow.Children.Add(font);
        more.Children.Add(fontRow);

        var size = AddSlider(more, "Size", 8, 120, look.CapHeight, 1, "{0:0} px", v => look.CapHeight = v);
        var width = AddSlider(more, "Width", 0.5, 1.5, look.WidthScale, 0.01, "{0:P0}", v => look.WidthScale = v);
        var spacing = AddSlider(more, "Spacing", -0.1, 0.4, look.Tracking, 0.01, "{0:0.00}", v => look.Tracking = v);
        var smallCaps = AddCheck(more, "Lower-case letters as small capitals", look.SmallCaps, v => look.SmallCaps = v);
        var autoBold = AddCheck(more, "Stroke weight like the original", look.AutoBold, v => look.AutoBold = v);
        var bold = AddSlider(more, "Weight", -1.5, 4, look.Bold, 0.1, "{0:+0.0;-0.0;0} px", v => look.Bold = v);
        var grain = AddSlider(more, "Grain", 0, 1.5, look.Grain, 0.05, "{0:0.00}", v => look.Grain = v);
        var moveX = AddSlider(more, "Move across", -200, 200, look.NudgeX, 1, "{0:+0;-0;0} px", v => look.NudgeX = (int)v);
        var moveY = AddSlider(more, "Move down", -120, 120, look.NudgeY, 1, "{0:+0;-0;0} px", v => look.NudgeY = (int)v);
        var fit = AddCheck(more, "Make smaller if too wide", look.FitWidth, v => look.FitWidth = v);

        _refreshers[line] = () =>
        {
            change?.SetCurrentValue(ToggleButton.IsCheckedProperty, look.Change);
            crescent?.SetCurrentValue(ToggleButton.IsCheckedProperty, look.CrescentAsD);
            if (styleBox != null) styleBox.SelectedIndex = look.StyleFrom == LogoLine.BaldursGate ? 1 : 0;
            text.Text = look.Text;
            font.SelectedItem = look.Font;
            size.Value = look.CapHeight;
            width.Value = look.WidthScale;
            spacing.Value = look.Tracking;
            smallCaps.IsChecked = look.SmallCaps;
            autoBold.IsChecked = look.AutoBold;
            bold.Value = look.Bold;
            grain.Value = look.Grain;
            moveX.Value = look.NudgeX;
            moveY.Value = look.NudgeY;
            fit.IsChecked = look.FitWidth;
        };

        linesPanel.Children.Add(panel);
    }

    private static TextBlock RowLabel(string text) => new()
    {
        Text = text, Width = 92, VerticalAlignment = VerticalAlignment.Center
    };

    private Slider AddSlider(Panel panel, string label, double min, double max, double value, double step, string format,
        Action<double> set)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        row.Children.Add(RowLabel(label));
        var shown = new TextBlock { Width = 64, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(shown, Dock.Right);
        row.Children.Add(shown);
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        shown.Text = string.Format(format, value);
        slider.ValueChanged += (_, e) =>
        {
            shown.Text = string.Format(format, e.NewValue);
            Set(() => set(e.NewValue));
        };
        row.Children.Add(slider);
        panel.Children.Add(row);
        return slider;
    }

    private CheckBox AddCheck(Panel panel, string label, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 4, 0, 2) };
        box.Checked += (_, _) => Set(() => set(true));
        box.Unchecked += (_, _) => Set(() => set(false));
        panel.Children.Add(box);
        return box;
    }

    private void Set(Action change)
    {
        if (_building) return;
        change();
        Changed();
    }

    private async void Changed()
    {
        if (_building) return;
        await RenderAsync();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Drawing
    // ─────────────────────────────────────────────────────────────────────────

    private async Task RenderAsync()
    {
        if (!_editor.IsPrepared) return;
        var version = ++_version;
        await Task.Delay(120); // let a slider settle
        if (version != _version) return;

        LogoEdit edit;
        try
        {
            edit = BuildEdit();
        }
        catch (Exception ex)
        {
            statusText.Text = "Couldn't draw the text: " + ex.Message;
            return;
        }

        statusText.Text = "Drawing…";
        var frame = await Task.Run(() => _editor.Compose(edit));
        if (version != _version) return;
        _frame = frame;
        statusText.Text = "";
        if (originalToggle.IsChecked != true) ShowFrame();
    }

    /// <summary>Rasterizes the lines that are to be drawn (WPF, so on this thread) and places them.</summary>
    private LogoEdit BuildEdit()
    {
        var edit = new LogoEdit();
        var anchors = _editor.Preset.Anchors;

        var bg = _looks[LogoLine.BaldursGate];
        if (bg.Change)
        {
            edit.EraseBaldursGate = true;
            Add(edit, bg.Text, bg, anchors[LogoLine.BaldursGate], false, _editor.BaldursGateStyle!,
                anchors[LogoLine.BaldursGate].CapHeight, 11);
        }

        var da = _looks[LogoLine.DarkAlliance];
        if (da.Change)
        {
            var (draw, keepCrescent) = LogoLayout.MainLine(da.Text, da.CrescentAsD);
            edit.EraseDarkAlliance = true;
            edit.EraseCrescent = !keepCrescent;
            Add(edit, draw, da, anchors[LogoLine.DarkAlliance], keepCrescent, _editor.DarkAllianceStyle!,
                anchors[LogoLine.DarkAlliance].CapHeight, 23);
        }

        var sub = _looks[LogoLine.Subtitle];
        if (!string.IsNullOrWhiteSpace(sub.Text))
        {
            var fromBg = sub.StyleFrom == LogoLine.BaldursGate;
            Add(edit, sub.Text, sub, anchors[LogoLine.Subtitle], false,
                fromBg ? _editor.BaldursGateStyle! : _editor.DarkAllianceStyle!,
                anchors[fromBg ? LogoLine.BaldursGate : LogoLine.DarkAlliance].CapHeight, 37);
        }

        return edit;
    }

    private static void Add(LogoEdit edit, string text, LogoLineLook look, LineAnchor anchor, bool alignLeft,
        LogoStyle style, int styleCapHeight, int seed)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var maxWidth = alignLeft ? anchor.MaxWidthLeft : anchor.MaxWidthCentred;
        var mask = LogoTextRasterizer.Rasterize(text, look, maxWidth, out var capHeight);
        if (mask.IsEmpty) return;
        var styleScale = (float)(capHeight / styleCapHeight);
        var (x, y) = LogoLayout.Place(mask, anchor, alignLeft, look.NudgeX, look.NudgeY);
        var bold = look.AutoBold ? LogoLayout.AutoBold(mask, style, styleScale) : (float)look.Bold;
        edit.Texts.Add(new PlacedText(mask, x, y, style, bold, (float)look.Grain, seed, styleScale));
    }

    private void ShowFrame()
    {
        var bgra = originalToggle.IsChecked == true || _frame == null
            ? _editor.OriginalBgra()
            : LogoTextEditor.ToBgra(_frame);
        previewImage.Source = LogoTextRasterizer.ToBitmap(bgra, _editor.Width, _editor.Height, !_editor.Preset.HasAlpha);
    }

    private void OriginalToggle_Changed(object sender, RoutedEventArgs e) => ShowFrame();

    // ─────────────────────────────────────────────────────────────────────────
    // Buttons
    // ─────────────────────────────────────────────────────────────────────────

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _building = true;
        foreach (var line in Lines)
        {
            var fresh = LogoLineLook.For(_editor.Preset.Anchors[line]);
            var look = _looks[line];
            foreach (var p in typeof(LogoLineLook).GetProperties().Where(p => p.CanWrite))
            {
                p.SetValue(look, p.GetValue(fresh));
            }

            _refreshers[line]();
        }

        _building = false;
        Changed();
    }

    private void SavePng_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PNG Image|*.png",
            FileName = Path.GetFileNameWithoutExtension(_editor.Preset.EntryName) + "_title.png"
        };
        if (dialog.ShowDialog(this) != true) return;
        var bgra = _frame == null ? _editor.OriginalBgra() : LogoTextEditor.ToBgra(_frame);
        using var stream = new FileStream(dialog.FileName, FileMode.Create);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(LogoTextRasterizer.ToBitmap(bgra, _editor.Width, _editor.Height,
            !_editor.Preset.HasAlpha)));
        encoder.Save(stream);
        statusText.Text = "Saved " + Path.GetFileName(dialog.FileName);
    }

    private async void Apply_Click(object sender, RoutedEventArgs e) => await FinishAsync(false);

    private async void Export_Click(object sender, RoutedEventArgs e) => await FinishAsync(true);

    private async Task FinishAsync(bool save)
    {
        applyButton.IsEnabled = false;
        exportButton.IsEnabled = false;
        statusText.Text = "Writing the texture…";
        try
        {
            // Draw once more from the settings as they are now, then write it with the texture's own palette.
            var edit = BuildEdit();
            var (tex, changed) = await Task.Run(() =>
            {
                var frame = _editor.Compose(edit);
                return (_editor.Encode(frame, out var count), count);
            });
            ResultTex = tex;
            ChangedPixels = changed;
            SaveArchiveAfter = save;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            statusText.Text = "Couldn't write the texture: " + ex.Message;
            applyButton.IsEnabled = true;
            exportButton.IsEnabled = true;
        }
    }
}
