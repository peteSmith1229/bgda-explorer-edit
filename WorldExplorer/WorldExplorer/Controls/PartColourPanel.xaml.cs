// ═══════════════════════════════════════════════════════════════════════════════
// Steps 1 and 2 of Edit Appearance and of the armour's Recolour: pick a part, choose its colour.
//
// The panel keeps the list of parts and what is done to each (ColourPart.Edit). Its window finds the parts, makes the
// textures and draws them: it gives the parts with ShowParts, and is told by Edited, RedrawNeeded and CountChanged.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Appearance;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WorldExplorer.Controls;

/// <summary>A list of coloured parts, and the choice of new colours for those picked in it.</summary>
public partial class PartColourPanel : UserControl
{
    private enum Palette { Hair, Skin, Cloth, Metal }

    /// <summary>A ready-made gradient's button.</summary>
    private sealed record PresetItem(string Name, AreaGradient Gradient)
    {
        public Brush Brush { get; } = ColourPart.BrushOf(Gradient);
    }

    private sealed record PaletteItem(string Title, IReadOnlyList<PresetItem> Presets);

    /// <summary>
    /// A palette's buttons. Named by the colour alone ("Black", not "Black hair"): any of them can be given to any part.
    /// </summary>
    private static PaletteItem Of(Palette palette)
    {
        var (title, presets) = palette switch
        {
            Palette.Hair => ("Hair colours", AreaPresets.Hair),
            Palette.Skin => ("Skin tones", AreaPresets.Skin),
            Palette.Metal => ("Metal colours", AreaPresets.Metal),
            _ => ("Cloth and leather colours", AreaPresets.Cloth)
        };
        return new PaletteItem(title, presets.Select(p =>
            new PresetItem(p.Name.Replace(" hair", "").Replace(" skin", "").Replace(" cloth", ""), p.Gradient)).ToList());
    }

    private List<ColourPart> _parts = new();
    private Palette[]? _suggested;
    private bool _ready, _updating;

    // a picked part is lit up for a moment, the rest greyed
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private bool _flash;

    public PartColourPanel()
    {
        InitializeComponent();
        _flashTimer.Tick += (_, _) =>
        {
            StopFlash();
            RedrawNeeded?.Invoke(this, EventArgs.Empty);
        };
        Unloaded += (_, _) => _flashTimer.Stop();
        _ready = true;
    }

    /// <summary>What the parts are of: "character", "piece".</summary>
    public string Thing
    {
        get => _thing;
        set
        {
            _thing = value;
            pickText.Text = $"Pick a part of the {value}";
            pickFirstText.Text = $"Pick a part above, or click it on the {value}.";
        }
    }

    private string _thing = "";

    /// <summary>Whether metal is offered before cloth.</summary>
    public bool IsArmour { get; set; }

    /// <summary>A part was given other colours.</summary>
    public event EventHandler? Edited;

    /// <summary>What is lit up (<see cref="LitParts"/>) changed.</summary>
    public event EventHandler? RedrawNeeded;

    /// <summary>Another number of parts was asked for (<see cref="Count"/>).</summary>
    public event EventHandler? CountChanged;

    /// <summary>How many parts are asked for.</summary>
    public int Count
    {
        get => (int)countSlider.Value;
        set
        {
            _updating = true;
            countSlider.Value = value;
            _updating = false;
            countText.Text = $"More parts ({value})";
        }
    }

    // ───────────────────────────── the parts ─────────────────────────────

    internal IReadOnlyList<ColourPart> Parts => _parts;

    internal List<ColourPart> SelectedParts() => partList.SelectedItems.OfType<ColourPart>().OrderBy(i => i.Index).ToList();

    /// <summary>What is done to the parts, by their numbers; those left as they are aren't in it.</summary>
    public Dictionary<int, AreaEdit> Edits() => _parts.Where(p => p.Edit.Changes).ToDictionary(p => p.Index, p => p.Edit);

    /// <summary>The numbers of the parts to light up now; none when nothing is.</summary>
    public HashSet<int> LitParts() => _flash ? SelectedParts().Select(p => p.Index).ToHashSet() : new HashSet<int>();

    /// <summary>Lists other parts, with those picked that <paramref name="isPicked"/> says.</summary>
    internal void ShowParts(IEnumerable<ColourPart> parts, Func<ColourPart, bool>? isPicked = null)
    {
        _parts = parts.ToList();
        _updating = true;
        partList.ItemsSource = _parts;
        if (isPicked != null)
        {
            foreach (var part in _parts.Where(isPicked)) partList.SelectedItems.Add(part);
        }

        _updating = false;
        ShowSelection();
    }

    /// <summary>Picks a part (its number; none for -1) that was clicked on the model; with Ctrl, as well as the others.</summary>
    public void Pick(int index)
    {
        if (_parts.FirstOrDefault(p => p.Index == index) is not { } part) return;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (partList.SelectedItems.Contains(part)) partList.SelectedItems.Remove(part);
            else partList.SelectedItems.Add(part);
        }
        else if (partList.SelectedItems.Count == 1 && ReferenceEquals(partList.SelectedItem, part)) Flash(); // the same again
        else partList.SelectedItem = part;

        partList.ScrollIntoView(part);
    }

    private void Parts_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        ShowSelection();
        if (partList.SelectedItems.Count > 0) Flash();
    }

    private void Flash()
    {
        _flash = true;
        _flashTimer.Stop();
        _flashTimer.Start();
        RedrawNeeded?.Invoke(this, EventArgs.Empty);
    }

    private void StopFlash()
    {
        _flashTimer.Stop();
        _flash = false;
    }

    private void Count_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updating) return;
        countText.Text = $"More parts ({Count})";
        CountChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The picture with everything but the parts in <paramref name="lit"/> in dark grey.</summary>
    public static BitmapSource Lit(BitmapSource picture, int[] areaOf, IReadOnlySet<int> lit)
    {
        var bgra = picture.Format == PixelFormats.Bgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var (w, h) = (bgra.PixelWidth, bgra.PixelHeight);
        if (w * h != areaOf.Length) return picture;
        var pixels = new byte[4 * w * h];
        bgra.CopyPixels(pixels, 4 * w, 0);
        for (var i = 0; i < areaOf.Length; i++)
        {
            if (lit.Contains(areaOf[i])) continue;
            var grey = (byte)((pixels[4 * i] + 2 * pixels[4 * i + 1] + pixels[4 * i + 2]) / 10);
            pixels[4 * i] = pixels[4 * i + 1] = pixels[4 * i + 2] = grey;
        }

        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, 4 * w);
    }

    // ───────────────────────────── colours ─────────────────────────────

    /// <summary>Puts the first picked part's colours in the settings.</summary>
    private void ShowSelection()
    {
        var picked = SelectedParts();
        colourPanel.Visibility = picked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        pickFirstText.Visibility = picked.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        selectionText.Text = picked.Count switch
        {
            0 => "Choose its colour",
            1 => $"Choose a colour for: {picked[0].Name}",
            _ => $"Choose a colour for {picked.Count} parts"
        };
        selectionText.ToolTip = picked.Count > 1 ? string.Join(", ", picked.Select(i => i.Name)) : null;
        if (picked.Count > 0) ShowPalettes(picked[0]);
        beforeBar.Background = picked.FirstOrDefault()?.Before;
        var edit = picked.FirstOrDefault()?.Edit;
        _updating = true;
        hueSlider.Value = edit?.Hue ?? 0;
        vividSlider.Value = 100 * (edit?.Vividness ?? 1);
        lightSlider.Value = edit?.Lightness ?? 0;
        patternSlider.Value = 100 * (edit?.PatternKept ?? 1);
        _updating = false;
        gradientBar.Background = edit == null ? null : ColourPart.BrushOf(edit.Gradient);
        darkButton.Background = edit == null ? null : Solid(edit.Gradient.Dark);
        middleButton.Background = edit == null ? null : Solid(edit.Gradient.Middle);
        lightButton.Background = edit == null ? null : Solid(edit.Gradient.Light);
        resetButton.IsEnabled = picked.Any(i => i.IsChanged);
        var similar = Similar(picked).Count;
        similarButton.Content = $"Pick {Infrastructure.Plural.Of(similar, "Similar Part")} Too";
        similarButton.Visibility = similar > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The parts not picked that have about the colour of one that is.</summary>
    private List<ColourPart> Similar(List<ColourPart> picked) =>
        _parts.Where(p => !picked.Contains(p) && picked.Any(k => k.Area.LooksLike(p.Area))).ToList();

    private void Similar_Click(object sender, RoutedEventArgs e)
    {
        var similar = Similar(SelectedParts());
        _updating = true;
        foreach (var part in similar) partList.SelectedItems.Add(part);
        _updating = false;
        ShowSelection();
        Flash();
    }

    /// <summary>Offers the colours that suit the picked part, by what it seems to be; the rest are under Other colours.</summary>
    private void ShowPalettes(ColourPart part)
    {
        var suggested = part.Area.IsSkin ? new[] { Palette.Skin } : part.Area.IsHair ? new[] { Palette.Hair }
            : IsArmour ? new[] { Palette.Metal, Palette.Cloth } : new[] { Palette.Cloth, Palette.Metal };
        if (_suggested != null && _suggested.SequenceEqual(suggested)) return;
        _suggested = suggested;
        suggestedPalettes.ItemsSource = suggested.Select(Of).ToList();
        otherPalettes.ItemsSource = Enum.GetValues<Palette>().Except(suggested).Select(Of).ToList();
    }

    /// <summary>Changes the picked parts.</summary>
    private void Edit(Func<AreaEdit, AreaEdit> change)
    {
        var picked = SelectedParts();
        if (picked.Count == 0) return;
        foreach (var part in picked) part.Edit = change(part.Edit);
        StopFlash(); // the new colours are what is wanted now
        ShowSelection();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updating) return;
        var pattern = ReferenceEquals(sender, patternSlider);
        Edit(edit => pattern
            ? edit with { Pattern = patternSlider.Value / 100 }
            : edit with { Hue = hueSlider.Value, Vividness = vividSlider.Value / 100, Lightness = lightSlider.Value });
    }

    private Color? PickColour((byte R, byte G, byte B) start, string title) =>
        ColorPickerWindow.Pick(Window.GetWindow(this)!, Color.FromRgb(start.R, start.G, start.B), title);

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedParts().FirstOrDefault()?.Edit.Gradient is not { } now) return;
        var dark = ReferenceEquals(sender, darkButton);
        var light = ReferenceEquals(sender, lightButton);
        if (PickColour(dark ? now.Dark : light ? now.Light : now.Middle, dark ? "Shadows" : light ? "Highlights" : "Middle") is not { } colour) return;
        var rgb = (colour.R, colour.G, colour.B);
        Edit(edit => edit.With(dark ? edit.Gradient with { Dark = rgb } : light ? edit.Gradient with { Light = rgb } : edit.Gradient with { Middle = rgb }));
    }

    private void OneColour_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedParts().FirstOrDefault()?.Edit.Gradient is not { } now) return;
        if (PickColour(now.Middle, "Any Colour") is not { } colour) return;
        Edit(edit => edit.With(edit.Original.Around((colour.R, colour.G, colour.B))));
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PresetItem preset) Edit(edit => edit.With(edit.Original.Fitted(preset.Gradient)));
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => Edit(edit => new AreaEdit(edit.Original));

    /// <summary>Gives every part its own colours again.</summary>
    public void ResetAll()
    {
        foreach (var part in _parts) part.Edit = new AreaEdit(part.Edit.Original);
        StopFlash();
        ShowSelection();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    private static Brush Solid((byte R, byte G, byte B) c)
    {
        var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }
}
