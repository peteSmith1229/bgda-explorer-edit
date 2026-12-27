// ═══════════════════════════════════════════════════════════════════════════════
// Edit Appearance: gives the hair, skin and clothes of a character new colours. It is also the Recolour of held equipment
// (EQUIPMNT.LMP), which it can show in a hero's hand (HeldPlace).
//
// AppearanceEditor (JetBlackEngineLib) finds the colour areas and makes the textures; PartColourPanel lists the areas and
// keeps what is done to each; this window shows them on the character and lets areas be picked by clicking it. Finding and
// recolouring run on a worker thread, one at a time (Refresh), so the sliders stay smooth; everything the preview shows is
// the bytes that Apply will write.
// ═══════════════════════════════════════════════════════════════════════════════
using HelixToolkit.Wpf;
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using WorldExplorer.Controls;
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
    private readonly IReadOnlyList<HeldPlace>? _places;

    private AppearanceSet _set;
    private AppearanceEditor? _editor;
    private byte[] _vif = Array.Empty<byte>(), _tex = Array.Empty<byte>();
    private byte[]? _lowVif, _lowTex;
    private VifMeshOptions? _options;
    private GeometryModel3D? _model, _lowModel, _drawn;
    private bool _framed;

    // what the worker is asked for: how many areas (null: those there are), and to go round again
    private int? _wantedAreas;
    private bool _again, _working, _closed;
    private bool _ready, _updating;

    private Point? _pressedAt;

    /// <summary>What to write, once the window closes with Apply.</summary>
    public AppearanceResult? Result { get; private set; }

    /// <param name="set">The look to start with.</param>
    /// <param name="costumes">The looks of its model (<paramref name="set"/> among them).</param>
    /// <param name="bytesOf">An entry's bytes as they are now.</param>
    /// <param name="exists">Whether the archive has an entry.</param>
    /// <param name="places">For held equipment: where it can be shown, on its own first. Null for a character.</param>
    internal AppearanceEditWindow(AppearanceSet set, IReadOnlyList<AppearanceSet> costumes, Func<string, byte[]> bytesOf, Func<string, bool> exists,
        IReadOnlyList<HeldPlace>? places = null)
    {
        _places = places;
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
        if (places != null)
        {
            colours.Thing = "item";
            colours.IsArmour = true;
            clickText.Text = "Click the item to pick a part. Drag to turn it, scroll to zoom.";
            costumeLabel.Text = "Texture";
            replaceButton.Content = "Change this item's colours";
            newButton.Content = "Add them as a new texture named";
            lowBox.Visibility = Visibility.Collapsed;
            placePanel.Visibility = Visibility.Visible;
            placeBox.ItemsSource = places.Select(p => p.Label).ToList();
            placeBox.SelectedIndex = 0;
            placeBox.IsEnabled = places.Count > 1;
        }

        MainWindow.SetupViewport(viewport);
        Closed += (_, _) => _closed = true;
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
            if (!_closed && _set == set) busyText.Text = $"{(_places != null ? "These colours" : "This character")} can't be edited: {ex.Message}";
            return;
        }

        if (_closed || _set != set) return; // another costume was picked meanwhile

        _editor = editor;
        busyText.Visibility = Visibility.Collapsed;
        settingsPanel.IsEnabled = true;
        Title = _places != null ? $"Recolour: {set.Model}" : $"Edit Appearance: {set.Texture}";
        filesText.Text = $"New colours for {set.Texture}.";
        filesText.More = $"The texture {set.Texture} is drawn on the model {set.Model}." +
                         (editor.HasLow ? $" From further away the game draws {set.LowTexture} on {set.LowModel}, which gets the same colours." : "");
        lowBox.IsEnabled = editor.HasLow;
        if (!editor.HasLow) lowBox.IsChecked = false;

        colours.Count = editor.Areas.Areas.Count;
        _updating = true;
        nameBox.Text = _places != null ? NextTexture(set.Texture) : AppearanceFiles.NextCostume(set.Texture, _exists);
        _updating = false;

        ShowAreas(null);
        ShowParts();
        BuildModels();
        UpdateSaveText();
        Refresh();
    }

    /// <summary>"axe1_2.tex" for axe1.tex, "axe1_3.tex" for that: axe2.tex would look like the texture of another axe.</summary>
    private string NextTexture(string texture)
    {
        var stem = texture[..texture.LastIndexOf('.')];
        var first = stem.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd('_');
        if (first.Length > 0 && _exists(first + ".tex")) stem = first;
        for (var n = 2;; n++)
        {
            if (!_exists($"{stem}_{n}.tex")) return $"{stem}_{n}.tex";
        }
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
        var edits = colours.Edits();
        var picked = colours.SelectedParts().Select(i => i.Index).ToHashSet();
        colours.ShowParts(editor.Areas.Areas.Select((area, k) =>
        {
            var gradient = editor.GradientOf(k);
            return new ColourPart(k, area, from != null && edits.TryGetValue(from[k], out var was) ? was.On(gradient) : new AreaEdit(gradient));
        }), from == null ? null : part => picked.Contains(from[part.Index]));
    }

    // ───────────────────────────── drawing ─────────────────────────────

    private Dictionary<int, AreaChange> Changes() =>
        colours.Edits().ToDictionary(e => e.Key, e => e.Value.ToChange());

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
                var lit = colours.LitParts();
                var before = low ? _lowTex! : _tex;
                var (bitmap, report) = await Task.Run(() =>
                {
                    var made = original || changes.Count == 0 ? (Texture: before, Report: new RecolourReport(0, 0, 0))
                        : low ? editor.ApplyToLow(changes)!.Value : editor.Apply(changes);
                    var picture = TexDecoder.Decode(made.Texture) as BitmapSource;
                    if (picture != null && lit.Count > 0) picture = PartColourPanel.Lit(picture, (low ? editor.LowAreas! : editor.Areas).AreaOf, lit);
                    // the alpha of held equipment is its shine, not how much shows through
                    if (picture != null && _places != null) picture = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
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
        if (!ReferenceEquals(_drawn, model))
        {
            _drawn = model;
            var place = _places?[Math.Max(0, placeBox.SelectedIndex)];
            if (model != null && place != null) model.Transform = place.Transform;
            var scene = new Model3DGroup();
            if (model != null) scene.Children.Add(model);
            foreach (var part in place?.Hero() ?? Enumerable.Empty<Model3D>()) scene.Children.Add(part);
            previewObject.Content = scene;
        }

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
            : $"The {colours.Thing} is drawn with exactly what Apply will write. " +
              (report.Merged == 0
                  ? "Every colour is exactly as made."
                  : $"This texture holds {_editor?.Colours} colours, so the nearest ones share" +
                    (report.KeptShift == 0 ? "; those you didn't change stay exactly as they were." : $"; those you didn't change moved by {report.KeptShift} of 255 at most."));
    }

    private void FramePreview()
    {
        if (_drawn is not { } model || model.Bounds.IsEmpty) return;
        if (_places != null) _places[Math.Max(0, placeBox.SelectedIndex)].Frame(viewport, model.Bounds);
        else MainWindow.FrameBounds(viewport, model.Bounds);
    }

    private void Frame_Click(object sender, RoutedEventArgs e) => FramePreview();

    private void View_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void Place_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _drawn = null;
        _framed = false;
        Refresh();
    }

    private void Part_Click(object sender, RoutedEventArgs e)
    {
        BuildModels();
        Refresh();
    }

    // ───────────────────────────── picking areas ─────────────────────────────

    private void Viewport_MouseDown(object sender, MouseButtonEventArgs e) => _pressedAt = e.GetPosition(viewport);

    private void Viewport_MouseUp(object sender, MouseButtonEventArgs e)
    {
        // a drag turns it; only a click picks
        if (_pressedAt is not { } from || (e.GetPosition(viewport) - from).Length > 4) return;
        _pressedAt = null;
        if (_drawn == null) return;
        var low = ReferenceEquals(_drawn, _lowModel);
        var area = -1;
        VisualTreeHelper.HitTest(viewport.Viewport, null, result =>
        {
            if (result is not RayMeshGeometry3DHitTestResult hit || !ReferenceEquals(hit.ModelHit, _drawn)) return HitTestResultBehavior.Continue;
            var uv = hit.MeshHit.TextureCoordinates;
            Point a = uv[hit.VertexIndex1], b = uv[hit.VertexIndex2], c = uv[hit.VertexIndex3];
            area = _editor?.AreaAt(a.X * hit.VertexWeight1 + b.X * hit.VertexWeight2 + c.X * hit.VertexWeight3,
                a.Y * hit.VertexWeight1 + b.Y * hit.VertexWeight2 + c.Y * hit.VertexWeight3, low) ?? -1;
            return HitTestResultBehavior.Stop;
        }, new PointHitTestParameters(e.GetPosition(viewport.Viewport)));
        colours.Pick(area);
    }

    private void Texture_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (textureImage.ActualWidth <= 0 || textureImage.ActualHeight <= 0) return;
        var at = e.GetPosition(textureImage);
        colours.Pick(_editor?.AreaAt(at.X / textureImage.ActualWidth, at.Y / textureImage.ActualHeight, lowBox.IsChecked == true) ?? -1);
    }

    // ───────────────────────────── colours ─────────────────────────────

    private void Colours_Edited(object? sender, EventArgs e)
    {
        originalBox.IsChecked = false;
        UpdateButtons();
        Refresh();
    }

    private void Colours_RedrawNeeded(object? sender, EventArgs e) => Refresh();

    private void Colours_CountChanged(object? sender, EventArgs e)
    {
        if (_editor == null) return;
        _wantedAreas = colours.Count;
        UpdateButtons();
        Refresh();
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e) => colours.ResetAll();

    // ───────────────────────────── costumes and saving ─────────────────────────────

    private void Costume_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _updating || costumeBox.SelectedItem is not string name || name == _set.Texture) return;
        if (colours.Edits().Count > 0 && MessageBox.Show(this,
                $"The changes to {_set.Texture} haven't been applied. Leave them and go to {name}?",
                _places != null ? "Recolour" : "Edit Appearance", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _updating = true;
            costumeBox.SelectedItem = _set.Texture;
            _updating = false;
            return;
        }

        _wantedAreas = null;
        colours.ShowParts(Array.Empty<ColourPart>());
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
        problem = name.Length == 0 ? $"Give the new {(_places != null ? "texture" : "costume")} a name."
            : LmpFile.CheckEntryName(name) ?? (low != null ? LmpFile.CheckEntryName(low) : null)
            ?? (_exists(name) ? $"The archive already has {name}." : low != null && _exists(low) ? $"The archive already has {low}." : null);
        return problem == null ? name : null;
    }

    private void UpdateSaveText()
    {
        if (newButton.IsChecked != true)
        {
            saveText.Text = _places != null ? "Every item that shows it changes." : "Every character that wears it changes.";
            saveText.More = $"{(_set.HasLow ? $"{_set.Texture} and {_set.LowTexture} are" : $"{_set.Texture} is")} written in place, the same size as before. " +
                            "Everything in the game that uses the texture changes with it.";
        }
        else if (NewName(out var problem) is { } name)
        {
            var bytes = _tex.Length + (_lowTex?.Length ?? 0);
            saveText.Text = $"Adds {name} and leaves {_set.Texture} as it is.";
            saveText.More = _places != null
                ? $"Adds {name} to the archive ({bytes:N0} bytes, which the game keeps in memory in every level). To give it to an item, use " +
                  $"Executable Tuning › Items › Models › Add model with {_set.Model} and {name}, and point the item's model (and pickup model) at that row, with Looks 1."
                : $"Adds {name}{(_set.HasLow ? $" and {AppearanceFiles.LowName(name)}" : "")} to the archive ({bytes:N0} bytes). " +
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
        var changed = colours.Edits().Count > 0;
        okButton.IsEnabled = _editor != null && _wantedAreas == null && changed && (newButton.IsChecked != true || NewName(out _) != null);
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
