using JetBlackEngineLib.Data.Textures;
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
using System.Windows.Media;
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

    // A background of one's own (language menu only): the picture, whether it is used, and the last result.
    private BackgroundSettings? _background;
    private bool _useBackground;
    private byte[]? _pictureBgra;
    private Action? _refreshBackground;

    /// <summary>The new texture, when the window closes with Apply.</summary>
    public byte[]? ResultTex { get; private set; }

    /// <summary>Save the archive after applying (the "Apply and Save .LMP…" button).</summary>
    public bool SaveArchiveAfter { get; private set; }

    /// <summary>How many pixels the result changed.</summary>
    public int ChangedPixels { get; private set; }

    internal IReadOnlyDictionary<LogoLine, LogoLineLook> Looks => _looks;

    /// <summary>The background picture chosen (kept for next time, whether used or not).</summary>
    internal BackgroundSettings? BackgroundPicture => _background;

    /// <summary>True if the result is on <see cref="BackgroundPicture"/> rather than the map.</summary>
    internal bool UseBackground => _useBackground && _background != null;

    /// <param name="editor">The editor of the texture as it was before any edit with this window.</param>
    /// <param name="looks">The settings from the last time (null: the original text).</param>
    /// <param name="background">The background picture from the last time, and whether it was used.</param>
    internal LogoTextWindow(LogoTextEditor editor, IReadOnlyDictionary<LogoLine, LogoLineLook>? looks,
        BackgroundSettings? background = null, bool useBackground = false)
    {
        _background = background?.Clone();
        _useBackground = useBackground && background != null && editor.CanChangeBackground;
        _editor = editor;
        _looks = Lines.ToDictionary(l => l, l => looks != null && looks.TryGetValue(l, out var look)
            ? look.Clone()
            : LogoLineLook.For(editor.Preset.Anchors[l]));
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);

        headerText.Text = editor.Preset.Description;
        if (!editor.IsStock)
        {
            noteText.Full = "This texture is not the one on the disc (it has been edited before). Lines are taken off " +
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
        if (_editor.CanChangeBackground) AddBackgroundPanel();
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

    /// <summary>The map as on the disc, or a picture of one's own behind the title.</summary>
    private void AddBackgroundPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        panel.Children.Add(new TextBlock { Text = "Background", Style = (Style)FindResource("Text.Section") });
        var map = new RadioButton { Content = "The map, as on the disc", GroupName = "background", Margin = new Thickness(0, 0, 0, 4) };
        var own = new RadioButton { Content = "A picture of your own", GroupName = "background", Margin = new Thickness(0, 0, 0, 4) };
        panel.Children.Add(map);
        panel.Children.Add(own);

        var options = new StackPanel { Margin = new Thickness(20, 2, 0, 0) };
        var chooseRow = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        var choose = new Button { Content = "Choose Picture…", Padding = new Thickness(10, 3, 10, 3) };
        DockPanel.SetDock(choose, Dock.Left);
        var name = new TextBlock
        {
            Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Style = (Style)FindResource("Text.Caption")
        };
        chooseRow.Children.Add(choose);
        chooseRow.Children.Add(name);
        options.Children.Add(chooseRow);

        var fitRow = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        fitRow.Children.Add(RowLabel("Fit"));
        var fit = new ComboBox
        {
            ItemsSource = new[] { "Fill the screen (cut the edges)", "Show it all (black bars)", "Stretch to the screen" }
        };
        fitRow.Children.Add(fit);
        options.Children.Add(fitRow);
        var darkRow = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        darkRow.Children.Add(RowLabel("Darker below"));
        var darkShown = new TextBlock { Width = 64, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(darkShown, Dock.Right);
        darkRow.Children.Add(darkShown);
        var dark = new Slider
        {
            Minimum = 0, Maximum = 0.8, TickFrequency = 0.05, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Darkens the lower half towards the bottom, where the game lists the languages"
        };
        darkRow.Children.Add(dark);
        options.Children.Add(darkRow);
        var drawTitle = new CheckBox { Content = "Draw the title over it", Margin = new Thickness(0, 4, 0, 2) };
        options.Children.Add(drawTitle);
        options.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
            Text = "The title is the main menu's own (title.tex in FRONTEND.LMP: the same picture, on transparency), put over " +
                   "the picture as the game puts it over the menu video; new words are lifted off the map. The texture gets " +
                   "a new set of 256 colours made for the picture, dithered alike on both lines of each pair so it doesn't " +
                   "flicker on a TV. The picture is shown 640 x 512."
        });

        // Without FRONTEND.LMP the title is lifted off the map, rougher where the D's bowl fades into dark map.
        var copyPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        copyPanel.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Text.Caption"), TextWrapping = TextWrapping.Wrap,
            Text = "FRONTEND.LMP (the disc's) wasn't found next to this archive, so the title is lifted off the map instead: " +
                   "rougher round the inside of the D."
        });
        var findCopy = new Button
        {
            Content = "Find FRONTEND.LMP…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        copyPanel.Children.Add(findCopy);
        options.Children.Add(copyPanel);
        panel.Children.Add(options);
        linesPanel.Children.Add(panel);

        void Refresh()
        {
            _building = true;
            map.IsChecked = !_useBackground;
            own.IsChecked = _useBackground;
            own.IsEnabled = true;
            options.IsEnabled = _useBackground;
            name.Text = _background == null ? "No picture chosen" : _background.Name;
            fit.SelectedIndex = (int)(_background?.Fit ?? BackgroundFit.Fill);
            dark.Value = _background?.DarkenLower ?? 0.35;
            darkShown.Text = string.Format("{0:P0}", dark.Value);
            drawTitle.IsChecked = _background?.DrawTitle ?? true;
            copyPanel.Visibility = _editor.Preset.CopyOf != null && !_editor.HasTitleCopy ? Visibility.Visible : Visibility.Collapsed;
            _building = false;
        }

        _refreshBackground = Refresh;
        Refresh();

        map.Checked += (_, _) =>
        {
            if (_building) return;
            _useBackground = false;
            Refresh();
            Changed();
        };
        own.Checked += (_, _) =>
        {
            if (_building) return;
            if (_background == null && !ChooseBackground())
            {
                Refresh();
                return;
            }

            _useBackground = true;
            Refresh();
            Changed();
        };
        choose.Click += (_, _) =>
        {
            if (!ChooseBackground()) return;
            _useBackground = true;
            Refresh();
            Changed();
        };
        fit.SelectionChanged += (_, _) =>
        {
            if (_building || _background == null || fit.SelectedIndex < 0) return;
            _background.Fit = (BackgroundFit)fit.SelectedIndex;
            Changed();
        };
        dark.ValueChanged += (_, e) =>
        {
            darkShown.Text = string.Format("{0:P0}", e.NewValue);
            if (_building || _background == null) return;
            _background.DarkenLower = (float)e.NewValue;
            Changed();
        };
        findCopy.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog
            {
                Title = "The disc's FRONTEND.LMP (the main menu's title is copied from it)",
                Filter = "Main menu|FRONTEND.LMP|LMP Archive|*.lmp"
            };
            if (dialog.ShowDialog(this) != true) return;
            if (!TitleCopyFiles.TryUse(_editor, dialog.FileName))
            {
                MessageBox.Show(this, $"title.tex in {Path.GetFileName(dialog.FileName)} isn't the one on the PAL disc.",
                    "Edit Title Text", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Refresh();
            Changed();
        };
        drawTitle.Checked += (_, _) => SetDrawTitle(true);
        drawTitle.Unchecked += (_, _) => SetDrawTitle(false);

        void SetDrawTitle(bool on)
        {
            if (_building || _background == null) return;
            _background.DrawTitle = on;
            Changed();
        }
    }

    /// <summary>Asks for a picture and reads it; false if none was taken.</summary>
    private bool ChooseBackground()
    {
        var dialog = new OpenFileDialog
        {
            Title = "A picture for the language menu (best at 640 x 512 or larger, 5:4; other shapes are fitted)",
            Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif|All Files|*.*"
        };
        if (dialog.ShowDialog(this) != true) return false;
        try
        {
            var decoder = BitmapDecoder.Create(new Uri(dialog.FileName), BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.OnLoad);
            var converted = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth, h = converted.PixelHeight;
            var pixels = new byte[w * h * 4];
            converted.CopyPixels(pixels, w * 4, 0);
            var previous = _background;
            _background = new BackgroundSettings
            {
                Bgra = pixels, Width = w, Height = h, Name = $"{Path.GetFileName(dialog.FileName)} ({w} x {h})",
                Fit = previous?.Fit ?? BackgroundFit.Fill,
                DarkenLower = previous?.DarkenLower ?? 0.35f,
                DrawTitle = previous?.DrawTitle ?? true
            };
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't read the picture: " + ex.Message, "Edit Title Text", MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }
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
        if (UseBackground)
        {
            var background = _background!.Clone();
            byte[] picture;
            try
            {
                picture = await Task.Run(() => _editor.ComposeOnBackground(edit, background).Picture.ToBgra());
            }
            catch (Exception ex)
            {
                statusText.Text = "Couldn't put the picture together: " + ex.Message;
                return;
            }

            if (version != _version) return;
            _pictureBgra = picture;
            statusText.Text = "Shown in the 256 colours it will have.";
        }
        else
        {
            var frame = await Task.Run(() => _editor.Compose(edit));
            if (version != _version) return;
            _frame = frame;
            _pictureBgra = null;
            statusText.Text = "";
        }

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
        previewImage.Source = LogoTextRasterizer.ToBitmap(ShownBgra(), _editor.Width, _editor.Height, !_editor.Preset.HasAlpha);
    }

    /// <summary>The picture on show: the original, the picture on its own background, or the edited map.</summary>
    private byte[] ShownBgra()
    {
        if (originalToggle.IsChecked == true) return _editor.OriginalBgra();
        if (UseBackground && _pictureBgra != null) return _pictureBgra;
        return _frame == null ? _editor.OriginalBgra() : LogoTextEditor.ToBgra(_frame);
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

        _useBackground = false;
        _building = false;
        _refreshBackground?.Invoke();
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
        var bgra = ShownBgra();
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
            var background = UseBackground ? _background!.Clone() : null;
            var (tex, changed) = await Task.Run(() =>
            {
                if (background != null)
                {
                    var (picture, onBackground) = _editor.ComposeOnBackground(edit, background);
                    var before = _editor.OriginalBgra();
                    var after = picture.ToBgra();
                    var differ = 0;
                    for (var i = 0; i < after.Length; i += 4)
                    {
                        if (after[i] != before[i] || after[i + 1] != before[i + 1] || after[i + 2] != before[i + 2]) differ++;
                    }

                    return (onBackground, differ);
                }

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
