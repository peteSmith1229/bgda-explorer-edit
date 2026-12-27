// ═══════════════════════════════════════════════════════════════════════════════
// Recolour: gives the parts of an ARMOR.YAK piece new colours, for the characters that are ticked.
//
// ArmorDesign (JetBlackEngineLib) finds which characters wear the same design, and its parts; PartColourPanel lists the parts
// and keeps what is done to those of the design shown; this window keeps the other designs' edits, shows one character's
// piece and lets parts be picked by clicking it. Finding and recolouring run on a worker thread, one at a time (Refresh);
// what the preview shows is the texture that Recolour will write.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.Armour;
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
using WorldExplorer.TreeView;
using WorldExplorer.Win3D;

namespace WorldExplorer;

/// <summary>Recolours an ARMOR.YAK entry by part, with a live 3D preview of one character's piece.</summary>
public partial class ArmourRecolourWindow : Window
{
    /// <summary>A design with what is done to its parts, by their numbers.</summary>
    private sealed class DesignEdits
    {
        public required ArmorDesign Design { get; init; }
        public Dictionary<int, AreaEdit> Edits { get; set; } = new();
        public int Parts { get; set; }
    }

    private readonly int _entry;
    private readonly string? _dataFolder;
    private readonly (byte[] Vif, byte[] Tex)[] _pieces;
    private readonly string?[] _problems = new string?[4];
    private readonly ArmorOwnParts?[] _own;
    private readonly CheckBox[] _characters = new CheckBox[4];
    private readonly GeometryModel3D?[] _models = new GeometryModel3D?[4];

    private List<DesignEdits> _designs = new();
    private DesignEdits? _shown; // the design of the character that is shown
    private int _character;
    private int _framed = -1;
    private Point? _pressedAt;
    private bool _showWearer = ArmourScene.ShowWearer;

    // what the worker is asked for: how many parts of the design shown (null: those there are), and to go round again
    private int? _wantedParts;
    private bool _again, _working, _finding, _closed;
    private readonly bool _ready;

    /// <summary>For each character that gets new colours: its new texture.</summary>
    public List<(int Child, byte[] Tex)> Results { get; } = new();

    /// <summary>What to tell about the results (ticked characters that stay as they were).</summary>
    public List<string> Notes { get; } = new();

    /// <param name="previewChild">The character shown first (and ticked).</param>
    /// <param name="allCharacters">Tick the human, elf and dwarf (the entry's menu) rather than only that one.</param>
    /// <param name="dataFolder">ARMOR.YAK's folder, where the characters' archives (HUMAN.LMP ...) are looked for.</param>
    public ArmourRecolourWindow(YakFile yak, int entry, int previewChild, bool allCharacters, string? dataFolder)
    {
        _entry = entry;
        _dataFolder = dataFolder;
        _character = previewChild;
        _pieces = Enumerable.Range(0, 4).Select(c => (yak.GetChild(entry, c).Vif, yak.GetChild(entry, c).Tex)).ToArray();
        _own = ArmourScene.OwnParts(yak, entry, dataFolder);
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);

        headerText.Text = YakTreeViewModel.EntryLabel(yak, entry);
        for (var c = 0; c < 4; c++)
        {
            _problems[c] = AppearanceEditor.Problem(_pieces[c].Vif, _pieces[c].Tex);
            _characters[c] = new CheckBox
            {
                Content = ArmorYakInfo.Characters[c],
                Margin = new Thickness(0, 0, 18, 0),
                IsEnabled = _problems[c] == null,
                IsChecked = _problems[c] == null && (allCharacters ? c < 3 : c == previewChild),
                ToolTip = _problems[c]
            };
            _characters[c].Checked += (_, _) => Ticks_Changed();
            _characters[c].Unchecked += (_, _) => Ticks_Changed();
            characterPanel.Children.Add(_characters[c]);
        }

        if (ArmourScene.OwnPartsText(_own) is { } ownText)
        {
            keepText.Full = ownText;
            keepBox.Visibility = Visibility.Visible;
            keepText.Visibility = Visibility.Visible;
        }

        previewBox.ItemsSource = ArmorYakInfo.Characters;
        previewBox.SelectedIndex = previewChild;
        MainWindow.SetupViewport(viewport);
        Closed += (_, _) => _closed = true;
        Loaded += (_, _) => FindDesigns();
        _ready = true;
    }

    private static string NameOf(int character) => ArmorYakInfo.Characters[character].ToLowerInvariant();

    /// <summary>"human, elf and dwarf".</summary>
    private static string NamesOf(IEnumerable<int> characters)
    {
        var names = characters.Select(NameOf).ToList();
        return names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
    }

    private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    // ───────────────────────────── the designs ─────────────────────────────

    /// <summary>Finds the designs and their parts, with the characters' own skin in them or not; edits made before stay.</summary>
    private async void FindDesigns()
    {
        settingsPanel.IsEnabled = false;
        okButton.IsEnabled = false;
        busyText.Text = "Looking at the colours…";
        busyText.Visibility = Visibility.Visible;
        KeepEdits();
        var before = _designs;
        _designs = new List<DesignEdits>();
        _shown = null;

        var keep = keepBox.IsChecked == true;
        var pieces = Enumerable.Range(0, 4).Where(c => _problems[c] == null)
            .Select(c => new ArmorPiece(c, _pieces[c].Vif, _pieces[c].Tex, keep ? _own[c]?.Texels : null)).ToList();
        try
        {
            var designs = await Task.Run(() => ArmorDesign.Find(pieces));
            if (_closed || keep != (keepBox.IsChecked == true)) return; // the box was clicked again: that call finds them
            _designs = designs.Select(d => new DesignEdits { Design = d, Parts = d.SuggestedParts, Edits = Carried(d, before) }).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_closed) busyText.Text = $"This piece can't be recoloured: {ex.Message}";
            return;
        }

        settingsPanel.IsEnabled = true;
        ShowCharacter();
    }

    /// <summary>What was done to the same texels before the designs were found again.</summary>
    private static Dictionary<int, AreaEdit> Carried(ArmorDesign design, List<DesignEdits> before)
    {
        var character = design.Characters[0];
        if (before.FirstOrDefault(b => b.Design.Characters.Contains(character)) is not { Edits.Count: > 0 } old) return new Dictionary<int, AreaEdit>();
        return Moved(design.PartsOf(character).MostlyIn(old.Design.PartsOf(character)), old.Edits);
    }

    /// <summary>The edits of parts that were found again, <paramref name="from"/> the part of before that each was in.</summary>
    private static Dictionary<int, AreaEdit> Moved(IReadOnlyList<int> from, IReadOnlyDictionary<int, AreaEdit> edits) =>
        Enumerable.Range(0, from.Count).Where(k => edits.ContainsKey(from[k])).ToDictionary(k => k, k => edits[from[k]]);

    /// <summary>
    /// Takes the panel's edits to the design they are of. Parts that the character shown hasn't aren't in the panel, and keep theirs.
    /// </summary>
    private void KeepEdits()
    {
        if (_shown == null) return;
        foreach (var part in colours.Parts)
        {
            if (part.IsChanged) _shown.Edits[part.Index] = part.Edit;
            else _shown.Edits.Remove(part.Index);
        }
    }

    /// <summary>Shows the character picked above the preview: its design's parts, in its own colours, and its piece.</summary>
    private void ShowCharacter()
    {
        KeepEdits();
        var was = _shown;
        _character = previewBox.SelectedIndex;
        _wantedParts = null;
        _shown = _designs.FirstOrDefault(d => d.Design.Characters.Contains(_character));
        settingsPanel.IsEnabled = _shown != null;
        busyText.Text = _shown != null ? "" : $"The {NameOf(_character)}'s piece can't be recoloured: {_problems[_character]}";
        busyText.Visibility = _shown != null ? Visibility.Collapsed : Visibility.Visible;
        if (_shown == null)
        {
            previewObject.Content = null;
            textureImage.Source = null;
            previewText.Text = null;
            previewText.More = null;
            return;
        }

        var hasWearer = ArmourScene.Find(_character, _dataFolder, out var wearerProblem) != null;
        wearerBox.IsEnabled = hasWearer;
        wearerBox.IsChecked = hasWearer && _showWearer;
        wearerBox.ToolTip = hasWearer ? "Draw the character's own body and hair under the piece" : $"The wearer can't be drawn: {wearerProblem}.";

        var sharing = _shown.Design.Characters;
        designText.Text = _designs.Count == 1 && sharing.Count > 1 ? "Every character wears this same design, so one choice of colours does for all of them."
            : sharing.Count > 1 ? $"The {NamesOf(sharing)} wear this same design, so one choice of colours does for {(sharing.Count == 2 ? "both" : "all")} of them."
            : _designs.Count > 1 ? $"The {NameOf(_character)} wears a design of its own, with its own parts." : "Shading and shapes stay the same.";
        designText.More = _designs.Count == 1 ? "Step 3 chooses whose are saved. Shading and shapes stay the same."
            : "Every character has a model and a texture of its own for each piece. Where the pictures are the same, their parts are too; " +
              "where they aren't, choose the other character above the preview and colour its parts as well. " +
              "Step 3 chooses whose are saved.";

        ShowParts(was == _shown ? colours.SelectedParts().Select(p => p.Index).ToHashSet() : null);
        ShowOthers();
        Refresh();
    }

    private void ShowParts(IReadOnlySet<int>? picked)
    {
        if (_shown is not { } shown) return;
        colours.Count = shown.Parts;
        colours.ShowParts(shown.Design.PartsOf(_character).Areas.Select((area, k) => (area, k)).Where(p => p.area.Texels > 0).Select(p =>
        {
            var gradient = shown.Design.GradientOf(_character, p.k);
            return new ColourPart(p.k, p.area, shown.Edits.TryGetValue(p.k, out var edit) ? edit.On(gradient) : new AreaEdit(gradient));
        }), picked == null ? null : part => picked.Contains(part.Index));
    }

    private void Preview_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && _designs.Count > 0) ShowCharacter();
    }

    private void Keep_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) FindDesigns();
    }

    // ───────────────────────────── drawing ─────────────────────────────

    /// <summary>
    /// Finds the parts again if another number was asked for, then recolours and draws; called while that is going on, it
    /// goes round once more after.
    /// </summary>
    private async void Refresh()
    {
        _again = true;
        if (_working) return;
        _working = true;
        try
        {
            while (_again && !_closed && _shown is { } shown)
            {
                _again = false;
                if (_wantedParts is { } count)
                {
                    _wantedParts = null;
                    var from = await Task.Run(() => shown.Design.FindParts(count));
                    if (_closed) return;
                    if (shown == _shown) KeepEdits();
                    shown.Parts = count;
                    shown.Edits = Moved(from, shown.Edits);
                    if (shown == _shown)
                    {
                        var picked = colours.SelectedParts().Select(p => p.Index).ToHashSet();
                        ShowParts(Enumerable.Range(0, from.Count).Where(k => picked.Contains(from[k])).ToHashSet());
                    }

                    _finding = _wantedParts != null;
                    UpdateButtons();
                }

                if (_shown is not { } now) break;
                var (character, original) = (_character, originalBox.IsChecked == true);
                var (edits, lit) = (colours.Edits(), colours.LitParts());
                var areas = now.Design.PartsOf(character);
                var (bitmap, report) = await Task.Run(() =>
                {
                    var made = original || edits.Count == 0 ? (Texture: _pieces[character].Tex, Report: new RecolourReport(0, 0, 0))
                        : now.Design.Apply(character, edits);
                    var picture = TexDecoder.Decode(made.Texture) as BitmapSource;
                    if (picture != null && lit.Count > 0) picture = PartColourPanel.Lit(picture, areas.AreaOf, lit);
                    if (picture is { IsFrozen: false, CanFreeze: true }) picture.Freeze();
                    return (picture, made.Report);
                });
                if (_closed) return;
                if (character == _character && now == _shown) Draw(bitmap, original, edits.Count, report);
                else _again = true;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            previewText.Text = $"The preview couldn't be drawn ({ex.Message}).";
        }
        finally
        {
            _working = _finding = false;
            if (!_closed) UpdateButtons();
        }
    }

    private void Draw(BitmapSource? picture, bool original, int changed, RecolourReport report)
    {
        var flat = textureBox.IsChecked == true;
        // the alpha of an armour's texture is its shine, not how much shows through
        textureImage.Source = !flat || picture == null ? null : new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        textureImage.Visibility = flat ? Visibility.Visible : Visibility.Collapsed;
        viewport.Visibility = flat ? Visibility.Collapsed : Visibility.Visible;

        string? problem = null;
        var content = new Model3DGroup();
        try
        {
            _models[_character] ??= Conversions.CreateModel3D(VifDecoder.Decode(new StringLogger(), _pieces[_character].Vif,
                picture?.PixelWidth ?? 0, picture?.PixelHeight ?? 0), null) as GeometryModel3D;
            if (_models[_character] is { } model)
            {
                model.Material = Conversions.GetMaterial(picture);
                content.Children.Add(model);
            }

            if (wearerBox.IsChecked == true && ArmourScene.Find(_character, _dataFolder, out _) is { } wearer)
            {
                foreach (var (part, texture) in ArmourScene.Parts(wearer, _entry, _pieces[_character].Vif))
                {
                    content.Children.Add(Conversions.CreateModel3D(part.MeshList, texture));
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // a preview that can't be drawn mustn't close the window; the texture can still be recoloured
            problem = $"The model couldn't be drawn ({ex.Message}). Tick Flat texture to see the colours.";
        }

        previewObject.Content = content;
        if (_framed != _character && _models[_character] != null)
        {
            _framed = _character;
            FramePreview();
        }

        var name = Sentence(NameOf(_character));
        previewText.Text = problem ?? (original ? $"{name}: the original colours."
            : changed == 0 ? $"{name}: nothing is changed yet."
            : $"{name}: {Infrastructure.Plural.Of(changed, "part")} changed.") +
            (_characters[_character].IsChecked == true ? "" : $" The {NameOf(_character)} isn't ticked, so it stays as it is.");
        previewText.More = original || changed == 0 ? null
            : "The piece is drawn with exactly what Recolour will write. " +
              (report.Merged == 0
                  ? "Every colour is exactly as made."
                  : "A texture holds 256 colours, so the nearest ones share" +
                    (report.KeptShift == 0 ? "; those you didn't change stay exactly as they were." : $"; those you didn't change moved by {report.KeptShift} of 255 at most."));
    }

    private void FramePreview()
    {
        if (_models[_character] is { } model && !model.Bounds.IsEmpty) MainWindow.FrameBounds(viewport, OneOfAPair(model) ?? model.Bounds);
    }

    /// <summary>
    /// The box of one glove: a pair is far apart, at the ends of outstretched arms, and would be tiny in the view. Null for a
    /// piece that is in one place.
    /// </summary>
    private static Rect3D? OneOfAPair(GeometryModel3D model)
    {
        if (model.Geometry is not MeshGeometry3D { Positions.Count: > 0 } mesh) return null;
        var points = mesh.Positions.Select(p => model.Transform.Transform(p)).ToList();
        if (points.Min(p => Math.Abs(p.X)) < 0.4 * points.Max(p => Math.Abs(p.X))) return null;
        var one = points.Where(p => p.X > 0).ToList();
        if (one.Count == 0 || one.Count == points.Count) return null;
        double x = one.Min(p => p.X), y = one.Min(p => p.Y), z = one.Min(p => p.Z);
        return new Rect3D(x, y, z, one.Max(p => p.X) - x, one.Max(p => p.Y) - y, one.Max(p => p.Z) - z);
    }

    private void Frame_Click(object sender, RoutedEventArgs e) => FramePreview();

    private void View_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        if (ReferenceEquals(sender, wearerBox) && wearerBox.IsEnabled) _showWearer = wearerBox.IsChecked == true;
        Refresh();
    }

    // ───────────────────────────── picking parts ─────────────────────────────

    private void PickAt(double u, double v)
    {
        if (_shown != null) colours.Pick(_shown.Design.PartsOf(_character).AreaAt(u, v));
    }

    private void Viewport_MouseDown(object sender, MouseButtonEventArgs e) => _pressedAt = e.GetPosition(viewport);

    private void Viewport_MouseUp(object sender, MouseButtonEventArgs e)
    {
        // a drag turns the piece; only a click picks
        if (_pressedAt is not { } from || (e.GetPosition(viewport) - from).Length > 4) return;
        _pressedAt = null;
        Point? at = null;
        VisualTreeHelper.HitTest(viewport.Viewport, null, result =>
        {
            if (result is not RayMeshGeometry3DHitTestResult hit || !ReferenceEquals(hit.ModelHit, _models[_character])) return HitTestResultBehavior.Continue;
            var uv = hit.MeshHit.TextureCoordinates;
            Point a = uv[hit.VertexIndex1], b = uv[hit.VertexIndex2], c = uv[hit.VertexIndex3];
            at = new Point(a.X * hit.VertexWeight1 + b.X * hit.VertexWeight2 + c.X * hit.VertexWeight3,
                a.Y * hit.VertexWeight1 + b.Y * hit.VertexWeight2 + c.Y * hit.VertexWeight3);
            return HitTestResultBehavior.Stop;
        }, new PointHitTestParameters(e.GetPosition(viewport.Viewport)));
        if (at is { } point) PickAt(point.X, point.Y);
    }

    private void Texture_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (textureImage.ActualWidth <= 0 || textureImage.ActualHeight <= 0) return;
        var at = e.GetPosition(textureImage);
        PickAt(at.X / textureImage.ActualWidth, at.Y / textureImage.ActualHeight);
    }

    // ───────────────────────────── colours, and who gets them ─────────────────────────────

    private void Colours_Edited(object? sender, EventArgs e)
    {
        originalBox.IsChecked = false;
        KeepEdits();
        ShowOthers();
        Refresh();
    }

    private void Colours_RedrawNeeded(object? sender, EventArgs e) => Refresh();

    private void Colours_CountChanged(object? sender, EventArgs e)
    {
        if (_shown == null) return;
        _wantedParts = colours.Count;
        _finding = true;
        UpdateButtons();
        Refresh();
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var design in _designs) design.Edits.Clear();
        colours.ResetAll();
    }

    private void Ticks_Changed()
    {
        ShowOthers();
        if (_ready) Refresh();
    }

    private IEnumerable<int> Ticked => Enumerable.Range(0, 4).Where(c => _characters[c].IsChecked == true);

    /// <summary>The ticked characters whose design has no changes yet.</summary>
    private List<int> Unchanged() => Ticked.Where(c => _designs.Any(d => d.Edits.Count == 0 && d.Design.Characters.Contains(c))).ToList();

    /// <summary>Tells which ticked characters would stay as they are, once something is changed on another.</summary>
    private void ShowOthers()
    {
        if (!_ready) return;
        var others = _designs.Any(d => d.Edits.Count > 0) ? Unchanged() : new List<int>();
        othersPanel.Visibility = others.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (others.Count > 0)
        {
            var (it, its) = others.Count == 1 ? ("it", "its") : ("them", "their");
            othersText.Text = $"Nothing is changed yet on the {NamesOf(others)}: {its} design is different.";
            othersText.More = $"Matching colours are a quick start: each part gets the new colour of the part that looks most like it, and you can " +
                              $"change it after. Or choose {it} above the preview and pick the colours by hand.";
            matchButton.Content = others.Count == 1 ? $"Give the {ArmorYakInfo.Characters[others[0]]} Matching Colours" : "Give Them Matching Colours";
        }

        UpdateButtons();
    }

    /// <summary>Carries the changes over to the ticked characters whose design has none, and shows the first of them.</summary>
    private void Match_Click(object sender, RoutedEventArgs e)
    {
        KeepEdits();
        var others = Unchanged();
        if ((_shown is { Edits.Count: > 0 } ? _shown : _designs.FirstOrDefault(d => d.Edits.Count > 0)) is not { } source || others.Count == 0) return;
        foreach (var design in _designs.Where(d => d.Design.Characters.Any(others.Contains)))
        {
            design.Edits = design.Design.Matching(source.Design, source.Edits).ToDictionary(m => m.Key, m => m.Value);
        }

        _shown = null; // the panel's edits may be older than what was just made
        if (previewBox.SelectedIndex == others[0]) ShowCharacter();
        else previewBox.SelectedIndex = others[0];
    }

    private void UpdateButtons()
    {
        matchButton.IsEnabled = !_finding;
        okButton.IsEnabled = !_finding && _shown != null && Ticked.Any(c => _designs.Any(d => d.Edits.Count > 0 && d.Design.Characters.Contains(c)));
        resetAllButton.IsEnabled = _designs.Any(d => d.Edits.Count > 0);
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (!okButton.IsEnabled) return;
        KeepEdits();
        Results.Clear();
        Notes.Clear();
        foreach (var c in Ticked)
        {
            if (_designs.FirstOrDefault(d => d.Edits.Count > 0 && d.Design.Characters.Contains(c)) is { } design)
            {
                Results.Add((c, design.Design.Apply(c, design.Edits).Texture));
            }
        }

        if (Unchanged() is { Count: > 0 } same) Notes.Add($"The {NamesOf(same)} stayed as before: nothing was changed on {(same.Count == 1 ? "it" : "them")}.");
        DialogResult = true;
    }
}
