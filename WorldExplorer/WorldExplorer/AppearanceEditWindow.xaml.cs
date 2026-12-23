// ═══════════════════════════════════════════════════════════════════════════════
// Edit Appearance: gives the hair, skin and clothes of a character new colours.
//
// AppearanceEditor (JetBlackEngineLib) finds the colour areas and makes the textures; this window shows them on the character,
// lets areas be picked by clicking it, and keeps one AreaEdit for each. Finding and recolouring run on a worker thread, one at
// a time (Refresh), so the sliders stay smooth; everything the preview shows is the bytes that Apply will write.
// ═══════════════════════════════════════════════════════════════════════════════
using HelixToolkit.Wpf;
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WorldExplorer.Logging;
using WorldExplorer.Themes;
using WorldExplorer.Win3D;

namespace WorldExplorer;

/// <summary>The textures <see cref="AppearanceEditWindow"/> made.</summary>
/// <param name="Texture">The entry to write: the look's own, or a new one.</param>
/// <param name="LowTexture">The low copy's entry, or null when the character has none.</param>
public sealed record AppearanceResult(string Texture, byte[] Bytes, string? LowTexture, byte[]? LowBytes, bool IsNew);

/// <summary>Recolours a character's hair, skin and clothes by area, with a live 3D preview.</summary>
public partial class AppearanceEditWindow : Window
{
    /// <summary>One colour area in the list.</summary>
    private sealed class AreaItem : INotifyPropertyChanged
    {
        private AreaEdit _edit;

        public AreaItem(int index, AppearanceArea area, AreaEdit edit)
        {
            Index = index;
            Name = PlaceFirst(area.Name);
            Share = area.Share < 0.005 ? "<1%" : $"{area.Share * 100:0}%";
            Before = BrushOf(edit.Original);
            _edit = edit;
        }

        /// <summary>
        /// "Dark brown (upper body)" as "Upper body (dark brown)": where it is stays true when its colour is changed.
        /// </summary>
        private static string PlaceFirst(string name)
        {
            var at = name.IndexOf(" (", StringComparison.Ordinal);
            if (at <= 0 || !name.EndsWith(')')) return name;
            var place = name[(at + 2)..^1];
            return $"{char.ToUpperInvariant(place[0])}{place[1..]} ({char.ToLowerInvariant(name[0])}{name[1..at]})";
        }

        public int Index { get; }
        public string Name { get; }
        public string Share { get; }
        public Brush Before { get; }

        /// <summary>The ready-made colours that suit it, by what it seems to be.</summary>
        public Palette Suits => Name.StartsWith("Skin", StringComparison.Ordinal) ? Palette.Skin
            : Name.StartsWith("Hair", StringComparison.Ordinal) ? Palette.Hair : Palette.Cloth;
        public Brush After => BrushOf(_edit.Gradient);
        public bool IsChanged => _edit.Changes;

        public AreaEdit Edit
        {
            get => _edit;
            set
            {
                _edit = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(After)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChanged)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() => Name;
    }

    private enum Palette { Hair, Skin, Cloth }

    /// <summary>A ready-made gradient's button.</summary>
    private sealed record PresetItem(string Name, AreaGradient Gradient)
    {
        public Brush Brush { get; } = BrushOf(Gradient);
    }

    /// <summary>
    /// A palette's buttons. Named by the colour alone ("Black", not "Black hair"): any of them can be given to any part.
    /// </summary>
    private static List<PresetItem> Presets(Palette palette) =>
        (palette switch { Palette.Hair => AreaPresets.Hair, Palette.Skin => AreaPresets.Skin, _ => AreaPresets.Cloth })
        .Select(p => new PresetItem(p.Name.Replace(" hair", "").Replace(" skin", "").Replace(" cloth", ""), p.Gradient)).ToList();

    /// <summary>A part of the model that can be shown or hidden.</summary>
    private sealed class PartItem
    {
        public required string Name { get; init; }
        public required VifMeshOption Option { get; init; }
        public bool IsShown { get; set; }
    }

    private readonly IReadOnlyList<AppearanceSet> _costumes;
    private readonly Func<string, byte[]> _bytesOf;
    private readonly Func<string, bool> _exists;

    private AppearanceSet _set;
    private AppearanceEditor? _editor;
    private List<AreaItem> _items = new();
    private byte[] _vif = Array.Empty<byte>(), _tex = Array.Empty<byte>();
    private byte[]? _lowVif, _lowTex;
    private VifMeshOptions? _options;
    private GeometryModel3D? _model, _lowModel;
    private bool _framed;

    // what the worker is asked for: how many areas (null: those there are), and to go round again
    private int? _wantedAreas;
    private bool _again, _working, _closed;
    private bool _ready, _updating;

    // a picked area is lit up for a moment, the rest greyed
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private bool _flash;
    private Point? _pressedAt;

    /// <summary>What to write, once the window closes with Apply.</summary>
    public AppearanceResult? Result { get; private set; }

    /// <param name="set">The look to start with.</param>
    /// <param name="costumes">The looks of its model (<paramref name="set"/> among them).</param>
    /// <param name="bytesOf">An entry's bytes as they are now.</param>
    /// <param name="exists">Whether the archive has an entry.</param>
    public AppearanceEditWindow(AppearanceSet set, IReadOnlyList<AppearanceSet> costumes, Func<string, byte[]> bytesOf, Func<string, bool> exists)
    {
        _set = set;
        _costumes = costumes;
        _bytesOf = bytesOf;
        _exists = exists;
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);

        costumeBox.ItemsSource = costumes.Select(c => c.Texture).ToList();
        costumeBox.SelectedItem = set.Texture;
        costumePanel.Visibility = costumes.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        MainWindow.SetupViewport(viewport);
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            _flash = false;
            Refresh();
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _flashTimer.Stop();
        };
        Loaded += (_, _) => Open(_set);
        _ready = true;
    }

    // ───────────────────────────── opening a look ─────────────────────────────

    private async void Open(AppearanceSet set)
    {
        _set = set;
        _editor = null;
        settingsPanel.IsEnabled = false;
        busyText.Text = "Looking at the colours…";
        busyText.Visibility = Visibility.Visible;
        UpdateButtons();

        AppearanceEditor editor;
        try
        {
            _vif = _bytesOf(set.Model);
            _tex = _bytesOf(set.Texture);
            _lowVif = set.HasLow ? _bytesOf(set.LowModel!) : null;
            _lowTex = set.HasLow ? _bytesOf(set.LowTexture!) : null;
            var (vif, tex, lowVif, lowTex) = (_vif, _tex, _lowVif, _lowTex);
            editor = await Task.Run(() => new AppearanceEditor(vif, tex, lowVif, lowTex));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_closed && _set == set) busyText.Text = $"This character can't be edited: {ex.Message}";
            return;
        }

        if (_closed || _set != set) return; // another costume was picked meanwhile

        _editor = editor;
        busyText.Visibility = Visibility.Collapsed;
        settingsPanel.IsEnabled = true;
        Title = $"Edit Appearance: {set.Texture}";
        filesText.Text = $"New colours for {set.Texture}.";
        filesText.More = $"The texture {set.Texture} is drawn on the model {set.Model}." +
                         (editor.HasLow ? $" From further away the game draws {set.LowTexture} on {set.LowModel}, which gets the same colours." : "");
        lowBox.IsEnabled = editor.HasLow;
        if (!editor.HasLow) lowBox.IsChecked = false;

        _updating = true;
        countSlider.Value = editor.Areas.Areas.Count;
        nameBox.Text = AppearanceFiles.NextCostume(set.Texture, _exists);
        _updating = false;
        countText.Text = $"More parts ({editor.Areas.Areas.Count})";

        ShowAreas(null);
        ShowParts();
        BuildModels();
        UpdateSaveText();
        Refresh();
    }

    private void ShowParts()
    {
        _options = VifMeshOptions.Read(_vif, _set.Model);
        var parts = _options?.Options.Select(o => new PartItem { Name = _options.Describe(o), Option = o }).ToList();
        partsList.ItemsSource = parts;
        partsExpander.Visibility = parts is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The models to draw, without a texture yet (<see cref="Refresh"/> gives them one).</summary>
    private void BuildModels()
    {
        if (_editor is not { } editor) return;
        try
        {
            var meshes = VifDecoder.Decode(new StringLogger(), _vif, editor.Width, editor.Height);
            if (_options != null && _options.MeshCount == meshes.Count)
            {
                var bits = (partsList.ItemsSource as List<PartItem> ?? new List<PartItem>()).Where(p => p.IsShown)
                    .Aggregate(0u, (all, p) => all | p.Option.Value);
                var shown = _options.MeshesFor(bits);
                if (shown != 0) meshes = meshes.Where((_, i) => (shown >> i & 1) != 0).ToList();
            }

            _model = Conversions.CreateModel3D(meshes, null) as GeometryModel3D;
            _lowModel = null;
            if (_lowVif != null && editor.LowAreas is { } low)
            {
                _lowModel = Conversions.CreateModel3D(VifDecoder.Decode(new StringLogger(), _lowVif, low.Width, low.Height), null) as GeometryModel3D;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // a preview that can't be drawn mustn't close the window; the texture can still be edited
            _model = _lowModel = null;
            busyText.Text = $"The model couldn't be drawn ({ex.Message}). The texture can still be edited.";
            busyText.Visibility = Visibility.Visible;
            textureBox.IsChecked = true;
        }
    }

    /// <summary>
    /// Lists the areas. <paramref name="from"/> gives, for each, the area of the old list it was part of, whose colours it keeps.
    /// </summary>
    private void ShowAreas(IReadOnlyList<int>? from)
    {
        var editor = _editor!;
        var old = _items;
        var picked = SelectedItems().Select(i => i.Index).ToHashSet();
        _items = editor.Areas.Areas.Select((area, k) =>
        {
            var edit = new AreaEdit(editor.GradientOf(k));
            if (from != null && from[k] < old.Count && old[from[k]].Edit is { Changes: true } was)
            {
                // moved by the sliders alone: the same again from its own colours; given a gradient: that one
                edit = was.Base == was.Original ? was with { Original = edit.Original, Base = edit.Original } : was with { Original = edit.Original };
            }

            return new AreaItem(k, area, edit);
        }).ToList();

        _updating = true;
        areaList.ItemsSource = _items;
        if (from != null)
        {
            foreach (var item in _items.Where(i => picked.Contains(from[i.Index]))) areaList.SelectedItems.Add(item);
        }

        _updating = false;
        ShowSelection();
    }

    // ───────────────────────────── drawing ─────────────────────────────

    private Dictionary<int, AreaChange> Changes() =>
        _items.Where(i => i.Edit.Changes).ToDictionary(i => i.Index, i => i.Edit.ToChange());

    /// <summary>
    /// Finds the areas again if another number was asked for, then recolours and draws; called while that is going on, it
    /// goes round once more after.
    /// </summary>
    private async void Refresh()
    {
        _again = true;
        if (_working) return;
        _working = true;
        try
        {
            while (_again && !_closed && _editor is { } editor)
            {
                _again = false;
                if (_wantedAreas is { } count)
                {
                    _wantedAreas = null;
                    var from = await Task.Run(() => editor.FindAreas(count));
                    if (_closed) return;
                    if (editor != _editor)
                    {
                        _again = true;
                        continue;
                    }

                    ShowAreas(from);
                }

                var low = lowBox.IsChecked == true && editor.HasLow;
                var original = originalBox.IsChecked == true;
                var changes = Changes();
                var picked = _flash ? SelectedItems().Select(i => i.Index).ToHashSet() : new HashSet<int>();
                var before = low ? _lowTex! : _tex;
                var (bitmap, report) = await Task.Run(() =>
                {
                    var made = original || changes.Count == 0 ? (Texture: before, Report: new RecolourReport(0, 0, 0))
                        : low ? editor.ApplyToLow(changes)!.Value : editor.Apply(changes);
                    var picture = TexDecoder.Decode(made.Texture) as BitmapSource;
                    if (picture != null && picked.Count > 0) picture = Lit(picture, (low ? editor.LowAreas! : editor.Areas).AreaOf, picked);
                    if (picture is { IsFrozen: false, CanFreeze: true }) picture.Freeze();
                    return (picture, made.Report);
                });
                if (_closed) return;
                if (editor != _editor)
                {
                    _again = true;
                    continue;
                }

                Draw(bitmap, low, original, changes.Count, report);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            previewText.Text = $"The preview couldn't be drawn ({ex.Message}).";
        }
        finally
        {
            _working = false;
            if (!_closed) UpdateButtons();
        }
    }

    private void Draw(BitmapSource? picture, bool low, bool original, int changed, RecolourReport report)
    {
        var model = low ? _lowModel : _model;
        if (model != null) model.Material = Conversions.GetMaterial(picture);
        if (!ReferenceEquals(previewObject.Content, model)) previewObject.Content = model;
        textureImage.Source = picture;
        textureImage.Visibility = textureBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        viewport.Visibility = textureBox.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        if (!_framed && model != null)
        {
            _framed = true;
            FramePreview();
        }

        previewText.Text = original ? "Showing the original colours."
            : changed == 0 ? "Nothing is changed yet."
            : $"{Infrastructure.Plural.Of(changed, "part")} changed.";
        previewText.More = original || changed == 0 ? null
            : "The character is drawn with exactly what Apply will write. " +
              (report.Merged == 0
                  ? "Every colour is exactly as made."
                  : "A texture holds 256 colours, so the nearest ones share" +
                    (report.KeptShift == 0 ? "; those you didn't change stay exactly as they were." : $"; those you didn't change moved by {report.KeptShift} of 255 at most."));
    }

    /// <summary>The picture with everything but the picked areas in dark grey.</summary>
    private static BitmapSource Lit(BitmapSource picture, int[] areaOf, HashSet<int> picked)
    {
        var bgra = picture.Format == PixelFormats.Bgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var (w, h) = (bgra.PixelWidth, bgra.PixelHeight);
        if (w * h != areaOf.Length) return picture;
        var pixels = new byte[4 * w * h];
        bgra.CopyPixels(pixels, 4 * w, 0);
        for (var i = 0; i < areaOf.Length; i++)
        {
            if (picked.Contains(areaOf[i])) continue;
            var grey = (byte)((pixels[4 * i] + 2 * pixels[4 * i + 1] + pixels[4 * i + 2]) / 10);
            pixels[4 * i] = pixels[4 * i + 1] = pixels[4 * i + 2] = grey;
        }

        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, 4 * w);
    }

    private void FramePreview()
    {
        if (previewObject.Content is { } model && !model.Bounds.IsEmpty) MainWindow.FrameBounds(viewport, model.Bounds);
    }

    private void Frame_Click(object sender, RoutedEventArgs e) => FramePreview();

    private void View_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void Part_Click(object sender, RoutedEventArgs e)
    {
        BuildModels();
        Refresh();
    }

    // ───────────────────────────── picking areas ─────────────────────────────

    private List<AreaItem> SelectedItems() => areaList.SelectedItems.OfType<AreaItem>().OrderBy(i => i.Index).ToList();

    private void Areas_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        ShowSelection();
        if (areaList.SelectedItems.Count == 0) return;
        _flash = true;
        _flashTimer.Stop();
        _flashTimer.Start();
        Refresh();
    }

    private void Viewport_MouseDown(object sender, MouseButtonEventArgs e) => _pressedAt = e.GetPosition(viewport);

    private void Viewport_MouseUp(object sender, MouseButtonEventArgs e)
    {
        // a drag turns the character; only a click picks
        if (_pressedAt is not { } from || (e.GetPosition(viewport) - from).Length > 4) return;
        _pressedAt = null;
        var low = ReferenceEquals(previewObject.Content, _lowModel);
        var area = -1;
        VisualTreeHelper.HitTest(viewport.Viewport, null, result =>
        {
            if (result is not RayMeshGeometry3DHitTestResult hit || !ReferenceEquals(hit.ModelHit, previewObject.Content)) return HitTestResultBehavior.Continue;
            var uv = hit.MeshHit.TextureCoordinates;
            Point a = uv[hit.VertexIndex1], b = uv[hit.VertexIndex2], c = uv[hit.VertexIndex3];
            area = _editor?.AreaAt(a.X * hit.VertexWeight1 + b.X * hit.VertexWeight2 + c.X * hit.VertexWeight3,
                a.Y * hit.VertexWeight1 + b.Y * hit.VertexWeight2 + c.Y * hit.VertexWeight3, low) ?? -1;
            return HitTestResultBehavior.Stop;
        }, new PointHitTestParameters(e.GetPosition(viewport.Viewport)));
        Pick(area);
    }

    private void Texture_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (textureImage.ActualWidth <= 0 || textureImage.ActualHeight <= 0) return;
        var at = e.GetPosition(textureImage);
        Pick(_editor?.AreaAt(at.X / textureImage.ActualWidth, at.Y / textureImage.ActualHeight, lowBox.IsChecked == true) ?? -1);
    }

    private void Pick(int area)
    {
        if (area < 0 || area >= _items.Count) return;
        var item = _items[area];
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (areaList.SelectedItems.Contains(item)) areaList.SelectedItems.Remove(item);
            else areaList.SelectedItems.Add(item);
        }
        else
        {
            if (areaList.SelectedItems.Count == 1 && ReferenceEquals(areaList.SelectedItem, item))
            {
                Areas_SelectionChanged(areaList, null!); // the same again: light it up again
                return;
            }

            areaList.SelectedItem = item;
        }

        areaList.ScrollIntoView(item);
    }

    private void Count_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updating || _editor == null) return;
        _wantedAreas = (int)countSlider.Value;
        countText.Text = $"More parts ({_wantedAreas})";
        Refresh();
    }

    // ───────────────────────────── colours ─────────────────────────────

    /// <summary>Puts the first picked area's colours in the settings.</summary>
    private void ShowSelection()
    {
        var picked = SelectedItems();
        colourPanel.Visibility = picked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        pickFirstText.Visibility = picked.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        selectionText.Text = picked.Count switch
        {
            0 => "Choose its colour",
            1 => $"Choose a colour for: {picked[0].Name}",
            _ => $"Choose a colour for {picked.Count} parts"
        };
        selectionText.ToolTip = picked.Count > 1 ? string.Join(", ", picked.Select(i => i.Name)) : null;
        if (picked.Count > 0) ShowPalette(picked[0].Suits);
        beforeBar.Background = picked.FirstOrDefault()?.Before;
        var edit = picked.FirstOrDefault()?.Edit;
        _updating = true;
        hueSlider.Value = edit?.Hue ?? 0;
        vividSlider.Value = 100 * (edit?.Vividness ?? 1);
        lightSlider.Value = edit?.Lightness ?? 0;
        patternSlider.Value = 100 * (edit?.PatternKept ?? 1);
        _updating = false;
        ShowGradient(edit);
        UpdateButtons();
    }

    private Palette? _palette;

    /// <summary>Offers the colours that suit the picked part; the rest are under Other colours.</summary>
    private void ShowPalette(Palette palette)
    {
        if (_palette == palette) return;
        _palette = palette;
        suggestedText.Text = palette switch { Palette.Hair => "Hair colours", Palette.Skin => "Skin tones", _ => "Cloth, leather and metal colours" };
        suggestedPresets.ItemsSource = Presets(palette);
        otherPresets.ItemsSource = Enum.GetValues<Palette>().Where(p => p != palette).SelectMany(Presets).ToList();
    }

    private void ShowGradient(AreaEdit? edit)
    {
        gradientBar.Background = edit == null ? null : BrushOf(edit.Gradient);
        darkButton.Background = edit == null ? null : Solid(edit.Gradient.Dark);
        middleButton.Background = edit == null ? null : Solid(edit.Gradient.Middle);
        lightButton.Background = edit == null ? null : Solid(edit.Gradient.Light);
    }

    /// <summary>Changes the picked areas and draws them.</summary>
    private void Edit(Func<AreaEdit, AreaEdit> change)
    {
        var picked = SelectedItems();
        if (picked.Count == 0) return;
        foreach (var item in picked) item.Edit = change(item.Edit);
        _flashTimer.Stop();
        _flash = false; // the new colours are what is wanted now
        originalBox.IsChecked = false;
        ShowSelection();
        Refresh();
    }

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updating) return;
        var pattern = ReferenceEquals(sender, patternSlider);
        Edit(edit => pattern
            ? edit with { Pattern = patternSlider.Value / 100 }
            : edit with { Hue = hueSlider.Value, Vividness = vividSlider.Value / 100, Lightness = lightSlider.Value });
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItems().FirstOrDefault()?.Edit.Gradient is not { } now) return;
        var dark = ReferenceEquals(sender, darkButton);
        var light = ReferenceEquals(sender, lightButton);
        var start = dark ? now.Dark : light ? now.Light : now.Middle;
        if (ColorPickerWindow.Pick(this, Color.FromRgb(start.R, start.G, start.B), dark ? "Shadows" : light ? "Highlights" : "Middle") is not { } colour) return;
        var rgb = (colour.R, colour.G, colour.B);
        Edit(edit => edit.With(dark ? edit.Gradient with { Dark = rgb } : light ? edit.Gradient with { Light = rgb } : edit.Gradient with { Middle = rgb }));
    }

    private void OneColour_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedItems().FirstOrDefault()?.Edit.Gradient is not { } now) return;
        if (ColorPickerWindow.Pick(this, Color.FromRgb(now.Middle.R, now.Middle.G, now.Middle.B), "One Colour") is not { } colour) return;
        Edit(edit => edit.With(edit.Original.Around((colour.R, colour.G, colour.B))));
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PresetItem preset) Edit(edit => edit.With(edit.Original.Fitted(preset.Gradient)));
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => Edit(edit => new AreaEdit(edit.Original));

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.Edit = new AreaEdit(item.Edit.Original);
        ShowSelection();
        Refresh();
    }

    private static Brush Solid((byte R, byte G, byte B) c)
    {
        var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }

    private static Brush BrushOf(AreaGradient gradient)
    {
        var steps = gradient.Steps(9);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i < steps.Count; i++) brush.GradientStops.Add(new GradientStop(Color.FromRgb(steps[i].R, steps[i].G, steps[i].B), i / (steps.Count - 1.0)));
        brush.Freeze();
        return brush;
    }

    // ───────────────────────────── costumes and saving ─────────────────────────────

    private void Costume_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _updating || costumeBox.SelectedItem is not string name || name == _set.Texture) return;
        if (_items.Any(i => i.Edit.Changes) && MessageBox.Show(this,
                $"The changes to {_set.Texture} haven't been applied. Leave them and go to {name}?",
                "Edit Appearance", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _updating = true;
            costumeBox.SelectedItem = _set.Texture;
            _updating = false;
            return;
        }

        _wantedAreas = null;
        _items = new List<AreaItem>();
        areaList.ItemsSource = null;
        Open(_costumes.First(c => c.Texture == name));
    }

    private void Save_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) UpdateSaveText();
    }

    private void Name_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _updating) return;
        newButton.IsChecked = true;
        UpdateSaveText();
    }

    /// <summary>The new costume's entry name, or null with why it can't be one.</summary>
    private string? NewName(out string? problem)
    {
        var name = nameBox.Text.Trim().ToLowerInvariant();
        if (name.Length > 0 && !name.EndsWith(".tex", StringComparison.Ordinal)) name += ".tex";
        var low = _set.HasLow ? AppearanceFiles.LowName(name) : null;
        problem = name.Length == 0 ? "Give the new costume a name."
            : LmpFile.CheckEntryName(name) ?? (low != null ? LmpFile.CheckEntryName(low) : null)
            ?? (_exists(name) ? $"The archive already has {name}." : low != null && _exists(low) ? $"The archive already has {low}." : null);
        return problem == null ? name : null;
    }

    private void UpdateSaveText()
    {
        if (newButton.IsChecked != true)
        {
            saveText.Text = "Every character that wears it changes.";
            saveText.More = $"{(_set.HasLow ? $"{_set.Texture} and {_set.LowTexture} are" : $"{_set.Texture} is")} written in place, the same size as before. " +
                            "Everything in the game that uses the texture changes with it.";
        }
        else if (NewName(out var problem) is { } name)
        {
            var bytes = _tex.Length + (_lowTex?.Length ?? 0);
            saveText.Text = $"Adds {name} and leaves {_set.Texture} as it is.";
            saveText.More = $"Adds {name}{(_set.HasLow ? $" and {AppearanceFiles.LowName(name)}" : "")} to the archive ({bytes:N0} bytes). " +
                            "To see it in the game, use Add Object in the Level view with a model from the archive, and pick it as the texture.";
        }
        else
        {
            saveText.Text = problem;
            saveText.More = null;
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var changed = _items.Any(i => i.Edit.Changes);
        okButton.IsEnabled = _editor != null && _wantedAreas == null && changed && (newButton.IsChecked != true || NewName(out _) != null);
        resetButton.IsEnabled = SelectedItems().Any(i => i.Edit.Changes);
        resetAllButton.IsEnabled = changed;
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (_editor is not { } editor || !okButton.IsEnabled) return;
        var changes = Changes();
        var isNew = newButton.IsChecked == true;
        var name = isNew ? NewName(out _) : _set.Texture;
        if (name == null || changes.Count == 0) return;
        var low = editor.ApplyToLow(changes)?.Texture;
        Result = new AppearanceResult(name, editor.Apply(changes).Texture,
            low == null ? null : isNew ? AppearanceFiles.LowName(name) : _set.LowTexture, low, isNew);
        DialogResult = true;
    }
}
