// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/AreaBuilderWindow.xaml.cs
//
// Build Area (Dark Alliance): the window of AreaBuilderModel. The level is shown in 3D and
// clicked in: pieces to bring or take out, where they go, the box of a hole, where a door is.
// Each tool's button then runs one step of the model away from the window's thread; the level
// is read again and shown as it is now. Undo puts the last step's files back.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using JetBlackEngineLib.Data.World;
using Microsoft.Win32;
using WorldExplorer.Infrastructure;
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

    /// <summary>With a level's name after it: the level it is a copy of, or whose floor it has.</summary>
    private const string OriginSetting = "AreaBuilder.From.";

    private static readonly Color PickColor = Color.FromRgb(0x3D, 0xA0, 0xFF), RemoveColor = Color.FromRgb(0xFF, 0x50, 0x38);

    private enum Tool { New, Add, Remove, Hole, Swing, Connect, Shadows }

    private sealed record FloorChoice(int Piece, string Label, double Width, double Depth)
    {
        public override string ToString() => Label;
    }

    private readonly AreaBuilderModel _model = new();
    private readonly Dictionary<string, AreaScene> _scenes = new();   // read already, by level; forgotten when a step writes it
    private readonly AreaBuilderDoor _here = new(), _there = new() { Icon = "south" };
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _busy, _updating = true, _closed;
    private int _turns, _version;
    private AreaScene? _newFloor;   // the empty floor as it would be made
    private bool _newFloorStale = true;

    /// <summary>The files written while the window was open, newest last.</summary>
    public IReadOnlyList<string> Written => _model.Written;

    /// <summary>The level file to open once the window has closed, or null.</summary>
    public string? OpenAfter { get; private set; }

    /// <param name="openFile">The file open in the main window: a level's GOB is offered as the level to build on.</param>
    public AreaBuilderWindow(string? openFile = null)
    {
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);
        var game = App.Settings.Get(GameSetting, "") ?? "";
        if (!Directory.Exists(game)) game = App.Settings.Get("Files.DataPath", "") ?? "";
        var openLevel = openFile != null && openFile.EndsWith(".gob", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(openFile, ".TEX")) ? openFile : null;
        if (!Directory.Exists(game) && openLevel != null) game = Path.GetDirectoryName(openLevel)!;
        _model.GameFolder = Directory.Exists(game) ? game : "";
        var work = App.Settings.Get(WorkSetting, "") ?? "";
        if (work.Length == 0) work = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WorldExplorer Areas");
        _model.WorkFolder = work;

        _here.PropertyChanged += Door_Changed;
        _there.PropertyChanged += Door_Changed;
        preview.Picked += Preview_Picked;
        preview.BoxDrawn += Preview_BoxDrawn;
        _soon.Tick += (_, _) =>
        {
            _soon.Stop();
            if (Current == Tool.Hole) ShowHole();
            else if (Current == Tool.New) ShowView();
        };

        _updating = false;
        FillLevels();
        _updating = true;
        Choose(levelBox, openLevel != null && Path.GetFileNameWithoutExtension(openLevel) is { } open && Known(open) ? open : App.Settings.Get(LevelSetting, ""));
        var source = App.Settings.Get(SourceSetting, "") ?? "";
        if (!Known(source)) source = Known("tavern") ? "tavern" : (levelBox.Items.OfType<AreaBuilderLevel>().FirstOrDefault(l => !l.InWork) ?? levelBox.Items.OfType<AreaBuilderLevel>().FirstOrDefault())?.Name ?? "";
        foreach (var box in new[] { copyFromBox, floorFromBox, pieceFromBox }) Choose(box, source);
        ChooseOrigin();
        _updating = false;
        statusText.Text = "Nothing is saved until you press a step's blue button.";
        ShowTool();
        Closed += (_, _) =>
        {
            _closed = true;
            _soon.Stop();
        };
    }

    private Tool Current => (Tool)Math.Max(0, tools.SelectedIndex);
    private int Side => Math.Max(0, sides.SelectedIndex);
    private static string NameIn(ComboBox box) => (box.SelectedItem as AreaBuilderLevel)?.Name ?? "";
    private string Level => NameIn(levelBox);
    private bool Known(string? name) => name != null && _model.Find(name) != null;

    // ═══════════════════════════════ folders and levels ═══════════════════════════════

    private void BrowseGame_Click(object sender, RoutedEventArgs e)
    {
        if (Browse(_model.GameFolder, "The folder of the game's level files (BG\\DATA)") is not { } folder) return;
        _model.GameFolder = folder;
        App.Settings[GameSetting] = folder;
        FoldersChanged();
    }

    private void BrowseWork_Click(object sender, RoutedEventArgs e)
    {
        if (Browse(_model.WorkFolder, "The folder your own levels are kept in") is not { } folder) return;
        _model.WorkFolder = folder;
        App.Settings[WorkSetting] = folder;
        FoldersChanged();
    }

    private static string? Browse(string current, string description)
    {
        using var dialog = new FolderBrowserDialog { Description = description, UseDescriptionForTitle = true };
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
    }

    private void FoldersChanged()
    {
        _scenes.Clear();
        _newFloorStale = true;
        FillLevels();
        if (NameIn(copyFromBox).Length == 0 && Known("tavern"))
        {
            foreach (var box in new[] { copyFromBox, floorFromBox, pieceFromBox }) Choose(box, "tavern");
        }

        ShowTool();
    }

    /// <summary>Lists the levels in every picker, keeping what each has picked.</summary>
    private void FillLevels()
    {
        gameText.Text = _model.GameFolder.Length > 0 ? _model.GameFolder : "not chosen";
        workText.Text = _model.WorkFolder;
        gameText.ToolTip = _model.GameFolder.Length > 0 ? _model.GameFolder : null;
        workText.ToolTip = _model.WorkFolder;
        List<AreaBuilderLevel> levels;
        try
        {
            levels = _model.Levels();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            levels = new List<AreaBuilderLevel>();
            statusText.Text = ex.Message;
        }

        var was = _updating;
        _updating = true;
        foreach (var box in new[] { levelBox, copyFromBox, floorFromBox, pieceFromBox, doorToBox, floorSourceBox })
        {
            var name = NameIn(box);
            box.ItemsSource = ReferenceEquals(box, pieceFromBox) ? levels.Concat(_model.PieceFiles()).ToList() : levels;
            Choose(box, name);
        }

        _updating = was;
    }

    private static void Choose(ComboBox box, string? name) =>
        box.SelectedItem = box.Items.OfType<AreaBuilderLevel>().FirstOrDefault(l => l.Name == AreaBuilderModel.CleanName(name ?? ""));

    /// <summary>Floor Shadows: the level this one was made from, if it was made here.</summary>
    private void ChooseOrigin() => Choose(floorSourceBox, Level.Length == 0 ? "" : App.Settings.Get(OriginSetting + Level, ""));

    private void Level_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        App.Settings[LevelSetting] = Level;
        ChooseOrigin();
        _updating = true;
        takeBox.Text = "";
        swingPieceBox.Text = hingeXBox.Text = hingeYBox.Text = "";
        clickSwingPieceRadio.IsChecked = true;
        _updating = false;
        ShowTool();
    }

    private void Source_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        if (Known(NameIn((ComboBox)sender))) App.Settings[SourceSetting] = NameIn((ComboBox)sender);   // (pieces from a file aren't there the next time)
        if (ReferenceEquals(sender, pieceFromBox)) pickBox.Text = "";
        if (ReferenceEquals(sender, floorFromBox))
        {
            _newFloorStale = true;
            _updating = true;
            floorPieceBox.ItemsSource = null;
            _updating = false;
        }

        SetSide(0);
        ShowView();
    }

    // ═══════════════════════════════ the tools ═══════════════════════════════

    private void Tool_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && IsInitialized) ShowTool();
    }

    /// <summary>Shows the tool picked at the left: its panel, and the level or levels it is about.</summary>
    private void ShowTool()
    {
        var panels = new FrameworkElement[] { newPanel, addPanel, removePanel, holePanel, swingPanel, joinPanel, floorPanel };
        for (var i = 0; i < panels.Length; i++) panels[i].Visibility = i == (int)Current ? Visibility.Visible : Visibility.Collapsed;
        preview.DrawsBox = Current == Tool.Hole;
        preview.ThroughWater = Current is Tool.New or Tool.Swing or Tool.Connect;   // a floor, a leaf, a place to stand: never water
        mouseText.Text = Current == Tool.Hole ? "Drag to draw · right-drag to turn · middle-drag to move · scroll to zoom" : "Drag to turn · middle-drag to move · scroll to zoom";
        if (Current == Tool.Add && pickBox.Text.Trim().Length == 0) SetSide(0);
        else if (Current != Tool.Add) SetSide(0);
        ShowView();
    }

    private void SetSide(int side)
    {
        _updating = true;
        sides.SelectedIndex = side;
        _updating = false;
    }

    private void Side_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating) ShowView();
    }

    private void Start_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || !IsInitialized) return;
        copyPanel.Visibility = copyRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        emptyPanel.Visibility = copyRadio.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        SetSide(0);
        ShowView();
    }

    /// <summary>The level the view is to show, for the tool and the side picked; null for the floor that is only planned.</summary>
    private string? Wanted => Current switch
    {
        Tool.New when emptyRadio.IsChecked == true => Side == 0 ? NameIn(floorFromBox) : null,
        Tool.New => NameIn(copyFromBox),
        Tool.Add when Side == 0 => NameIn(pieceFromBox),
        Tool.Connect when Side == 1 => NameIn(doorToBox),
        _ => Level,
    };

    /// <summary>Reads the level wanted, if it hasn't been, and shows it with the tool's marks on it.</summary>
    private async void ShowView()
    {
        ShowSides();
        UpdateButtons();
        var version = ++_version;
        var wanted = Wanted;
        try
        {
            AreaScene? scene;
            if (wanted == null)
            {
                scene = await MakeNewFloor(version);
            }
            else if (wanted.Length == 0)
            {
                scene = null;
            }
            else if (!_scenes.TryGetValue(wanted, out scene))
            {
                Working(true);
                scene = await Task.Run(() =>
                {
                    var (name, gob, tex) = _model.Load(wanted);
                    return AreaScene.Load(name, gob, tex);
                });
                _scenes[wanted] = scene;
                while (_scenes.Count > 6) _scenes.Remove(_scenes.Keys.First(k => k != wanted && k != Level));   // a big level takes some memory
            }

            if (version != _version || _closed) return;
            emptyState.Visibility = scene == null ? Visibility.Visible : Visibility.Collapsed;
            hintPanel.Visibility = scene == null ? Visibility.Collapsed : Visibility.Visible;
            if (scene == null) ShowEmptyState();
            if (!ReferenceEquals(preview.Scene, scene)) preview.Show(scene, frame: wanted == null);
            if (scene != null) Decorate();
            UpdateButtons();
        }
        catch (Exception ex) when (ex is AreaBuilderException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            if (version != _version || _closed) return;
            preview.Show(null);
            hintPanel.Visibility = Visibility.Collapsed;
            emptyState.Visibility = Visibility.Visible;
            emptyButton.Visibility = Visibility.Collapsed;
            emptyText.Text = ex.Message;
            UpdateButtons();
        }
        finally
        {
            if (version == _version) Working(false);
        }
    }

    private void ShowEmptyState()
    {
        var none = levelBox.Items.Count == 0;
        emptyButton.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        emptyText.Text = none ? "Choose the folder of the game's levels first: BG\\DATA, with TAVERN.GOB and the others in it."
            : Current == Tool.Connect && Side == 1 ? "Choose the level this one leads to."
            : Level.Length == 0 && Current != Tool.New ? "Choose the level you're building at the top, or make one with New Area."
            : "Choose a level at the left.";
    }

    private void ShowSides()
    {
        _updating = true;
        var (first, second) = Current switch
        {
            Tool.New when emptyRadio.IsChecked == true => ("Floor tiles in " + NameIn(floorFromBox), "The new floor"),
            Tool.Add => ("Pieces in " + NameIn(pieceFromBox), Level.Length > 0 ? "Your level: " + Level : "Your level"),
            Tool.Connect => (Level.Length > 0 ? Level : "Your level", NameIn(doorToBox) is { Length: > 0 } to ? to : "The other level"),
            _ => ("", ""),
        };
        sidePanel.Visibility = first.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        side0.Content = first;
        side1.Content = second;
        _updating = false;
    }

    /// <summary>Puts the tool's marks on the level shown.</summary>
    private void Decorate()
    {
        if (preview.Scene is not { } scene) return;
        preview.ClearGhost();
        var pieces = Array.Empty<int>() as IReadOnlyCollection<int>;
        var color = PickColor;
        var markers = new List<AreaMarker>();
        var hint = "";
        switch (Current)
        {
            case Tool.New when emptyRadio.IsChecked == true && Side == 0:
                FillFloorPieces(scene);
                if (floorPieceBox.SelectedItem is FloorChoice floor) pieces = new[] { floor.Piece };
                hint = "Click a flat floor tile to use it";
                break;
            case Tool.New when emptyRadio.IsChecked == true:
                hint = "The floor as it will be made";
                break;
            case Tool.New:
                hint = $"{scene.Name}: {Plural.Of(scene.Area.World.Elements.Count, "piece")}";
                break;
            case Tool.Add when Side == 0:
                pieces = Numbers(pickBox.Text, scene);
                hint = pieces.Count == 0 ? "Click pieces to pick them" : $"{Plural.Of(pieces.Count, "piece")} picked · click again to drop one";
                break;
            case Tool.Add:
                hint = Numbers(pickBox.Text, null).Count == 0 ? "Pick pieces first" : PlaceGhost() ? "Click elsewhere to move them, then Add to Level" : "Click the floor where they go";
                break;
            case Tool.Remove:
                pieces = Numbers(takeBox.Text, scene);
                color = RemoveColor;
                hint = pieces.Count == 0 ? "Click pieces to remove" : $"{Plural.Of(pieces.Count, "piece")} to remove · click again to keep one";
                break;
            case Tool.Hole:
                hint = "Drag a box over the floor";
                break;
            case Tool.Swing:
                pieces = Numbers(swingPieceBox.Text, scene);
                hint = pieces.Count == 0 ? "Click the piece that swings" : Number(hingeXBox) == null || Number(hingeYBox) == null ? "Click it near the edge its hinge is on" : "Press Make It Swing";
                if (Number(hingeXBox) is { } hx && Number(hingeYBox) is { } hy)
                {
                    var foot = pieces.Count > 0 ? scene.Area.World.Elements[pieces.First()].Bounds[2] : StartHeight(scene);
                    markers.Add(new AreaMarker("Hinge", Colors.Orange, new Point3D(hx, hy, foot)));
                }

                break;
            case Tool.Connect:
                var side = Side == 0 ? _here : _there;
                hint = side.Missing is { } missing ? char.ToUpperInvariant(missing[0]) + missing[1..] : "This side is ready";
                foreach (var o in scene.Area.Objects.Where(o => o.Name == "PushTrigger" && o.Floats.Length > 2))
                {
                    var to = o.Properties.FirstOrDefault(p => p.StartsWith("action=+", StringComparison.Ordinal))?[8..];
                    markers.Add(new AreaMarker(to == null ? "trigger" : "to " + to, Color.FromRgb(0xB0, 0xB0, 0xB0), new Point3D(o.Floats[0], o.Floats[1], o.Floats[2])));
                }

                double Floor(double x, double y) => scene.Area.World.Floor(x, y, StartHeight(scene) + 20) is > -1000 and var z ? z : StartHeight(scene);
                if (side.Door is { } door) markers.Add(new AreaMarker("Door", Colors.Orange, new Point3D(door.X, door.Y, Floor(door.X, door.Y)), null, AreaBuilderDoor.Reach));
                if (side.Arrive is { } arrive) markers.Add(new AreaMarker("Heroes arrive", Color.FromRgb(0x40, 0xC8, 0x60), new Point3D(arrive.X, arrive.Y, Floor(arrive.X, arrive.Y)), side.FacingDegrees));
                break;
            case Tool.Shadows:
                hint = scene.Name;
                break;
        }

        // where the heroes come in, so there is something to go by
        if (Current is Tool.New or Tool.Add or Tool.Remove or Tool.Hole or Tool.Swing && scene.Area.Objects.FirstOrDefault(o => o.Name == "Player1") is { } start)
        {
            markers.Add(new AreaMarker("Heroes start", Color.FromRgb(0x40, 0xC8, 0x60), new Point3D(start.Floats[0], start.Floats[1], start.Floats[2])));
        }

        preview.Light(pieces, color);
        preview.SetMarkers(markers);
        hintText.Text = hint;
        if (Current == Tool.Hole) ShowHole();
        else preview.SetBox(null);
    }

    private static double StartHeight(AreaScene scene) => scene.Area.Objects.FirstOrDefault(o => o.Name == "Player1") is { } start ? start.Floats[2] : 0;

    /// <summary>The piece numbers in a box, or none while they can't be read; with a level, only the ones it has.</summary>
    private static List<int> Numbers(string text, AreaScene? scene)
    {
        try
        {
            var pieces = AreaBuilderModel.Pieces(text, true);
            return scene == null ? pieces : pieces.Where(p => p < scene.Area.World.Elements.Count).ToList();
        }
        catch (AreaBuilderException)
        {
            return new List<int>();
        }
    }

    private static double? Number(TextBox box) =>
        double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsInfinity(v) ? v : null;

    private static string Say(double value) => (Math.Round(value, 1) + 0.0).ToString("0.#", CultureInfo.InvariantCulture);

    // ═══════════════════════════════ clicks in the view ═══════════════════════════════

    private void Preview_Picked(AreaPick pick)
    {
        if (_busy || preview.Scene is not { } scene) return;
        switch (Current)
        {
            case Tool.New when emptyRadio.IsChecked == true && Side == 0 && pick.Piece is { } tile:
                ChooseFloor(scene, tile);
                break;
            case Tool.Add when Side == 0 && pick.Piece is { } piece:
                Toggle(pickBox, piece);
                break;
            case Tool.Add when Numbers(pickBox.Text, null).Count > 0:
                _updating = true;
                pieceXBox.Text = Say(Math.Round(pick.At.X));
                pieceYBox.Text = Say(Math.Round(pick.At.Y));
                pieceZBox.Text = Say(pick.At.Z);
                _updating = false;
                Decorate();
                break;
            case Tool.Remove when pick.Piece is { } gone:
                Toggle(takeBox, gone);
                break;
            case Tool.Swing when clickSwingPieceRadio.IsChecked == true && pick.Piece is { } leaf:
                _updating = true;
                swingPieceBox.Text = leaf.ToString(CultureInfo.InvariantCulture);
                hingeXBox.Text = hingeYBox.Text = "";
                clickHingeRadio.IsChecked = true;   // that is what comes next
                _updating = false;
                Decorate();
                break;
            case Tool.Swing when clickHingeRadio.IsChecked == true && Numbers(swingPieceBox.Text, scene) is { Count: 1 } hung:
                var hinge = BgdaArea.HingePlaces(scene.Area.World.Elements[hung[0]])
                    .MinBy(p => ((p.X - pick.At.X) * (p.X - pick.At.X)) + ((p.Y - pick.At.Y) * (p.Y - pick.At.Y)));
                _updating = true;
                (hingeXBox.Text, hingeYBox.Text) = (Say(hinge.X), Say(hinge.Y));
                _updating = false;
                Decorate();
                break;
            case Tool.Connect:
                var side = Side == 0 ? _here : _there;
                if (clickDoorRadio.IsChecked == true)
                {
                    (side.DoorX, side.DoorY) = (Say(Math.Round(pick.At.X)), Say(Math.Round(pick.At.Y)));
                    if (side.Arrive == null) clickArriveRadio.IsChecked = true;   // that is what comes next
                }
                else
                {
                    (side.ArriveX, side.ArriveY) = (Say(Math.Round(pick.At.X)), Say(Math.Round(pick.At.Y)));
                }

                break;
        }

        UpdateButtons();
    }

    private static void Toggle(TextBox box, int piece)
    {
        var pieces = Numbers(box.Text, null);
        if (!pieces.Remove(piece)) pieces.Add(piece);
        box.Text = AreaBuilderModel.PieceText(pieces);
    }

    private void Preview_BoxDrawn(Point3D from, Point3D to)
    {
        if (_busy) return;
        var step = double.Parse((string)((ComboBoxItem)snapBox.SelectedItem).Tag, CultureInfo.InvariantCulture);
        // outwards, so what was dragged over is inside
        (double Low, double High) Snap(double a, double b) =>
            step <= 0 ? (Math.Min(a, b), Math.Max(a, b)) : (Math.Floor(Math.Min(a, b) / step) * step, Math.Ceiling(Math.Max(a, b) / step) * step);
        var (x0, x1) = Snap(from.X, to.X);
        var (y0, y1) = Snap(from.Y, to.Y);
        _updating = true;
        (holeX0Box.Text, holeX1Box.Text, holeY0Box.Text, holeY1Box.Text) = (Say(x0), Say(x1), Say(y0), Say(y1));
        (holeZ0Box.Text, holeZ1Box.Text) = (Say(from.Z - 1), Say(from.Z + 1));
        _updating = false;
        DrawHoleBox(null);
        _soon.Stop();
        _soon.Start();
    }

    private void Above_Click(object sender, RoutedEventArgs e) => preview.FrameFromAbove();
    private void Frame_Click(object sender, RoutedEventArgs e) => preview.Frame();

    // ═══════════════════════════════ New Area ═══════════════════════════════

    private void NewName_Changed(object sender, TextChangedEventArgs e) => UpdateButtons();

    private void FillFloorPieces(AreaScene scene)
    {
        if (floorPieceBox.ItemsSource != null) return;
        var pieces = AreaBuilderModel.FloorPieces(scene.Area).Take(40)
            .Select(p => new FloorChoice(p.Element, $"Piece {p.Element}: {p.Side:0} × {p.Side:0}, {(p.Unevenness < 0.05 ? "even light" : p.Unevenness < 0.12 ? "some shading" : "strong shading")}", p.Side, p.Side)).ToList();
        _updating = true;
        floorPieceBox.ItemsSource = pieces;
        floorPieceBox.SelectedIndex = pieces.Count > 0 ? 0 : -1;
        _updating = false;
        _newFloorStale = true;
    }

    private void ChooseFloor(AreaScene scene, int piece)
    {
        var items = floorPieceBox.Items.OfType<FloorChoice>().ToList();
        var item = items.FirstOrDefault(i => i.Piece == piece);
        if (item == null)
        {
            var b = scene.Area.World.Elements[piece].Bounds;
            item = new FloorChoice(piece, $"Piece {piece}: {b[3] - b[0]:0} × {b[4] - b[1]:0}", Math.Round(b[3] - b[0]), Math.Round(b[4] - b[1]));
            _updating = true;
            floorPieceBox.ItemsSource = items.Prepend(item).ToList();
            _updating = false;
        }

        floorPieceBox.SelectedItem = item;
    }

    private void FloorPiece_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        _newFloorStale = true;
        ShowView();
    }

    private void FloorSize_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || !IsInitialized) return;
        _newFloorStale = true;
        UpdateButtons();
        if (Side == 0) SetSide(1);   // what is being changed
        _soon.Stop();
        _soon.Start();
    }

    /// <summary>The empty floor as Create would make it, made in memory only.</summary>
    private async Task<AreaScene?> MakeNewFloor(int version)
    {
        if (floorPieceBox.ItemsSource == null && NameIn(floorFromBox) is { Length: > 0 } from && _scenes.TryGetValue(from, out var source)) FillFloorPieces(source);
        if (floorPieceBox.SelectedItem is not FloorChoice floor) return null;
        if (!_newFloorStale) return _newFloor;
        var level = NameIn(floorFromBox);
        int columns = (int)columnsSlider.Value, rows = (int)rowsSlider.Value;
        Working(true);
        var made = await Task.Run(() =>
        {
            var (gob, tex) = _model.PreviewEmpty("newfloor", level, floor.Piece, columns, rows);
            return AreaScene.Load("newfloor", gob, tex);
        });
        if (version == _version) (_newFloor, _newFloorStale) = (made, false);
        return made;
    }

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        var name = AreaBuilderModel.CleanName(newNameBox.Text);
        var empty = emptyRadio.IsChecked == true;
        var from = NameIn(empty ? floorFromBox : copyFromBox);
        var piece = (floorPieceBox.SelectedItem as FloorChoice)?.Piece ?? -1;
        string columns = $"{columnsSlider.Value:0}", rows = $"{rowsSlider.Value:0}";
        var everything = everythingRadio.IsChecked == true;
        if (!await Run($"make {name}", () => empty ? _model.NewEmpty(name, from, $"{piece}", columns, rows) : _model.NewCopy(name, from, everything),
                $"{name} is made. Now furnish it: add or remove pieces, cut holes, connect it.")) return;
        App.Settings[OriginSetting + name] = from;
        _updating = true;
        Choose(levelBox, name);
        ChooseOrigin();
        newNameBox.Text = "";
        tools.SelectedIndex = (int)Tool.Add;
        _updating = false;
        App.Settings[LevelSetting] = name;
        App.SaveSettings();   // where it came from matters for Floor Shadows later
        ShowTool();
        SetSide(1);
        ShowView();
    }

    // ═══════════════════════════════ Add Pieces ═══════════════════════════════

    private void PickBox_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        Decorate();
        UpdateButtons();
    }

    private void PickOnTop_Click(object sender, RoutedEventArgs e) => PickOnTop(pickBox, NameIn(pieceFromBox));
    private void TakeOnTop_Click(object sender, RoutedEventArgs e) => PickOnTop(takeBox, Level);

    private void PickOnTop(TextBox box, string level)
    {
        if (!_scenes.TryGetValue(level, out var scene)) return;
        var pieces = Numbers(box.Text, scene);
        var more = scene.Area.StandingOn(pieces);
        box.Text = AreaBuilderModel.PieceText(pieces.Concat(more));
        statusText.Text = more.Count == 0 ? "Nothing else stands on them." : $"{Plural.Of(more.Count, "more piece")} picked.";
    }

    private void PickClear_Click(object sender, RoutedEventArgs e) => pickBox.Text = "";
    private void TakeClear_Click(object sender, RoutedEventArgs e) => takeBox.Text = "";

    private async void ExportPieces_Click(object sender, RoutedEventArgs e)
    {
        string from = NameIn(pieceFromBox), pieces = pickBox.Text;
        if (from.Length == 0 || Numbers(pieces, null).Count == 0) return;
        var dialog = new SaveFileDialog { Title = "Export the picked pieces", Filter = "glTF Binary|*.glb", FileName = from + " pieces.glb" };
        if (dialog.ShowDialog(this) != true) return;
        var count = Numbers(pieces, null).Count;
        await Run($"export {Plural.Of(count, "piece")} of {from}", () =>
        {
            File.WriteAllBytes(dialog.FileName, _model.ExportPieces(from, pieces));
            return $"Exported {Plural.Of(count, "piece")} of {from} to {dialog.FileName}. Keep a material's name to keep the game's own texture.";
        }, $"Exported to {Path.GetFileName(dialog.FileName)}.");
        ShowView();
    }

    private async void ImportPieces_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Pieces from a glTF file", Filter = "glTF Model|*.glb;*.gltf|All Files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        string level = Level, name = "";
        if (await Run($"read {Path.GetFileName(dialog.FileName)}", () => _model.ImportPieces(dialog.FileName, level, DecodePicture, out name),
                "Pieces read. Now show the level and click where they go."))
        {
            _updating = true;
            Choose(pieceFromBox, name);
            pickBox.Text = "";
            _updating = false;
            SetSide(0);
            pickBox.Text = _model.EveryPiece(name);
        }

        ShowView();
    }

    /// <summary>A PNG's or JPEG's pixels as R, G, B, A.</summary>
    private static BgdaPieceGltf.Image DecodePicture(byte[] file)
    {
        using var stream = new MemoryStream(file);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var picture = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        return new BgdaPieceGltf.Image(pixels, picture.PixelWidth, picture.PixelHeight);
    }

    private void Place_Click(object sender, RoutedEventArgs e)
    {
        SetSide(1);
        ShowView();
    }

    private void Place_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updating || !IsInitialized) return;
        if (Side == 1) Decorate();
        UpdateButtons();
    }

    private void TurnLeft_Click(object sender, RoutedEventArgs e) => Turn(1);
    private void TurnRight_Click(object sender, RoutedEventArgs e) => Turn(3);

    private void Turn(int quarters)
    {
        _turns = (_turns + quarters) % 4;
        turnText.Text = $"{_turns * 90}°";
        if (Side == 1) Decorate();
    }

    /// <summary>Shows the picked pieces where they would stand; false while there is no place for them.</summary>
    private bool PlaceGhost()
    {
        if (Number(pieceXBox) is not { } x || Number(pieceYBox) is not { } y) return false;
        if (!_scenes.TryGetValue(NameIn(pieceFromBox), out var from)) return false;
        var pieces = Numbers(pickBox.Text, from);
        if (pieces.Count == 0) return false;
        preview.ShowGhost(from, pieces, x, y, Number(pieceZBox), _turns);
        return true;
    }

    private async void SetDown_Click(object sender, RoutedEventArgs e)
    {
        string level = Level, from = NameIn(pieceFromBox), pieces = pickBox.Text, x = pieceXBox.Text, y = pieceYBox.Text, z = pieceZBox.Text;
        var turns = _turns;
        var count = Numbers(pieces, null).Count;
        var collision = pieceCollisionBox.SelectedIndex switch
        {
            1 => BgdaPieceCollision.Box,
            2 => BgdaPieceCollision.None,
            3 => BgdaPieceCollision.OwnLevel,
            _ => BgdaPieceCollision.Shape,
        };
        var tint = pieceTintBox.IsChecked == true;
        if (!await Run($"add {Plural.Of(count, "piece")} to {level}", () => _model.SetDown(level, from, pieces, x, y, z, turns, collision, tint),
                $"{Plural.Of(count, "piece")} added to {level}. Click another spot to add them again.")) return;
        _updating = true;
        pieceXBox.Text = pieceYBox.Text = pieceZBox.Text = "";
        _updating = false;
        ShowView();
    }

    // ═══════════════════════════════ Remove Pieces ═══════════════════════════════

    private void TakeBox_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        Decorate();
        UpdateButtons();
    }

    private async void TakeOut_Click(object sender, RoutedEventArgs e)
    {
        string level = Level, pieces = takeBox.Text;
        var clear = takeOutCollisionBox.IsChecked == true;
        var count = Numbers(pieces, null).Count;
        if (takeWhenBox.SelectedIndex == 1)
        {
            var name = takeNameBox.Text;
            if (!await Run($"let the script take {Plural.Of(count, "piece")} from {level}", () => _model.MakeVanish(level, pieces, name, clear), $"The script of {level} can take {Plural.Of(count, "piece")} away now.")) return;
        }
        else if (!await Run($"remove {Plural.Of(count, "piece")} from {level}", () => _model.TakeOut(level, pieces, clear), $"{Plural.Of(count, "piece")} removed from {level}."))
        {
            return;
        }

        _updating = true;
        takeBox.Text = takeNameBox.Text = "";
        _updating = false;
        ShowView();
    }

    private void TakeWhen_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        takeNamePanel.Visibility = takeWhenBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    // ═══════════════════════════════ Cut a Hole ═══════════════════════════════

    private void Hole_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updating || !IsInitialized) return;
        _soon.Stop();
        _soon.Start();
    }

    private (double X0, double Y0, double X1, double Y1, double Z0, double Z1)? HoleBox() =>
        Number(holeX0Box) is { } x0 && Number(holeY0Box) is { } y0 && Number(holeX1Box) is { } x1 && Number(holeY1Box) is { } y1 && Number(holeZ0Box) is { } z0 && Number(holeZ1Box) is { } z1
            ? (x0, y0, x1, y1, z0, z1) : null;

    private void DrawHoleBox(IReadOnlyList<(double X, double Y, double Z)>? corners)
    {
        if (HoleBox() is not { } b) preview.SetBox(null);
        else preview.SetBox((new Point3D(b.X0, b.Y0, b.Z0), new Point3D(b.X1, b.Y1, b.Z1)), corners);
    }

    private int _holeTriangles;

    /// <summary>Works out and shows what the box would take away.</summary>
    private void ShowHole()
    {
        _holeTriangles = 0;
        if (preview.Scene is not { } scene || Current != Tool.Hole) return;
        if (HoleBox() is not { } b)
        {
            holeText.Text = "";
            DrawHoleBox(null);
        }
        else
        {
            var only = Numbers(holePiecesBox.Text, scene);
            var corners = scene.Area.HoleTriangles(b.X0, b.Y0, b.X1, b.Y1, b.Z0, b.Z1, only.Count == 0 ? null : only);
            _holeTriangles = corners.Count / 3;
            DrawHoleBox(corners);
            holeText.Text = _holeTriangles == 0
                ? $"Nothing at height {Say((b.Z0 + b.Z1) / 2)} is wholly inside the box. Draw it bigger, or let it grow."
                : $"{Plural.Of(_holeTriangles, "triangle")} will go.";
        }

        UpdateButtons();
    }

    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        if (preview.Scene is not { } scene || HoleBox() is not { } b) return;
        var fit = scene.Area.FitHole(b.X0, b.Y0, b.X1, b.Y1, b.Z0, b.Z1);
        _updating = true;
        (holeX0Box.Text, holeY0Box.Text, holeX1Box.Text, holeY1Box.Text) = (Say(fit.X0), Say(fit.Y0), Say(fit.X1), Say(fit.Y1));
        _updating = false;
        ShowHole();
    }

    private async void Hole_Click(object sender, RoutedEventArgs e)
    {
        string level = Level, x0 = holeX0Box.Text, y0 = holeY0Box.Text, x1 = holeX1Box.Text, y1 = holeY1Box.Text;
        string z0 = holeZ0Box.Text, z1 = holeZ1Box.Text, pieces = holePiecesBox.Text;
        var close = holeCloseBox.IsChecked == true;
        if (!await Run($"cut a hole in {level}", () => _model.CutHole(level, x0, y0, x1, y1, z0, z1, pieces, close), $"The hole is cut in {level}.")) return;
        _updating = true;
        holeX0Box.Text = holeY0Box.Text = holeX1Box.Text = holeY1Box.Text = "";
        _updating = false;
        ShowView();
    }

    // ═══════════════════════════════ Swinging Door ═══════════════════════════════

    private void Swing_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updating || !IsInitialized) return;
        if (Current == Tool.Swing) Decorate();
        UpdateButtons();
    }

    private void SwingOpener_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        swingNamePanel.Visibility = swingOpenerBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    /// <summary>Why the piece can't be made to swing yet, or null.</summary>
    private string? SwingMissing()
    {
        if (preview.Scene is not { } scene) return "";
        var pieces = Numbers(swingPieceBox.Text, scene);
        if (pieces.Count != 1) return pieces.Count == 0 ? "Pick the piece first." : "One piece at a time: each has a hinge of its own.";
        if (scene.Area.DoorProblem(pieces[0]) is { } problem) return problem;
        if (Number(hingeXBox) == null || Number(hingeYBox) == null) return "Now its hinge.";
        return swingOpenerBox.SelectedIndex == 1 && swingNameBox.Text.Trim().Length == 0 ? "The script needs a name to open it by." : null;
    }

    private async void Swing_Click(object sender, RoutedEventArgs e)
    {
        string level = Level, piece = swingPieceBox.Text, x = hingeXBox.Text, y = hingeYBox.Text;
        var towards = swingWayBox.SelectedIndex == 1;
        var name = swingOpenerBox.SelectedIndex == 1 ? swingNameBox.Text : null;
        var sound = (string)((ComboBoxItem)swingSoundBox.SelectedItem).Tag;
        if (!await Run($"make piece {piece} of {level} swing", () => _model.MakeDoor(level, piece, x, y, towards, name, sound), $"Piece {piece} of {level} swings now.")) return;
        _updating = true;
        swingPieceBox.Text = hingeXBox.Text = hingeYBox.Text = swingNameBox.Text = "";
        clickSwingPieceRadio.IsChecked = true;
        _updating = false;
        ShowView();
    }

    // ═══════════════════════════════ Connect Levels ═══════════════════════════════

    private void DoorTo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        ClearDoor(_there);
        ShowView();
    }

    private static void ClearDoor(AreaBuilderDoor door) => door.DoorX = door.DoorY = door.ArriveX = door.ArriveY = door.English = door.French = door.German = door.Italian = door.Spanish = door.Key = door.Facing = "";

    private void Door_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (_updating || Current != Tool.Connect) return;
        Decorate();
        UpdateButtons();
    }

    private void OtherSide_Click(object sender, RoutedEventArgs e)
    {
        clickDoorRadio.IsChecked = true;
        SetSide(1 - Side);
        ShowView();
    }

    private async void Join_Click(object sender, RoutedEventArgs e)
    {
        string a = Level, b = NameIn(doorToBox);
        var (fieldsA, fieldsB) = (_here.ToFields(b), _there.ToFields(a));
        if (!await Run($"connect {a} and {b}", () => _model.Join(a, fieldsA, b, fieldsB), $"{a} and {b} are connected.")) return;
        ClearDoor(_here);
        ClearDoor(_there);
        clickDoorRadio.IsChecked = true;
        SetSide(0);
        ShowView();
    }

    // ═══════════════════════════════ Floor Shadows ═══════════════════════════════

    private void FloorSource_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        if (Level.Length > 0) App.Settings[OriginSetting + Level] = NameIn(floorSourceBox);
        UpdateButtons();
    }

    private async void Floor_Click(object sender, RoutedEventArgs e)
    {
        string level = Level, source = NameIn(floorSourceBox), period = periodBox.Text;
        bool paintOut = paintOutBox.IsChecked == true, paintIn = paintInBox.IsChecked == true, newFloor = newFloorBox.IsChecked == true;
        if (await Run($"repaint {level}'s floor", () => _model.RepaintFloor(level, source, paintOut, paintIn, newFloor, period), $"{level}'s floor is repainted.")) ShowView();
    }

    private async void Map_Click(object sender, RoutedEventArgs e)
    {
        var level = Level;
        await Run($"draw {level}'s automap", () => _model.RedrawMap(level), $"{level}'s automap is drawn.");
    }

    private async void Unseen_Click(object sender, RoutedEventArgs e)
    {
        var level = Level;
        await Run($"look through {level}'s pictures", () => _model.LeaveOutUnseen(level), FirstLine);
    }

    private async void Closer_Click(object sender, RoutedEventArgs e)
    {
        var level = Level;
        await Run($"lay {level}'s pictures closer", () => _model.LayCloser(level), FirstLine);
    }

    // ═══════════════════════════════ running a step ═══════════════════════════════

    private void UpdateButtons()
    {
        var problem = newNameBox.Text.Trim().Length == 0 ? null : _model.NameProblem(newNameBox.Text);
        newNameNote.Text = problem ?? "Up to 8 letters, digits and _, starting with a letter.";
        newNameNote.ToolTip = "A name with one of the game's level names in it takes that level's settings: tavern2 is peaceful and in Act 1, as the Tavern is. Others get their settings in Executable Tuning, New Areas.";
        newNameNote.SetResourceReference(TextBlock.ForegroundProperty, problem == null ? "Brush.TextMuted" : "Brush.Danger");
        var named = newNameBox.Text.Trim().Length > 0 && problem == null;
        var floor = floorPieceBox.SelectedItem as FloorChoice;
        var (width, depth) = floor == null ? (0, 0) : (columnsSlider.Value * floor.Width, rowsSlider.Value * floor.Depth);
        floorSizeText.Text = floor == null ? "" : $"{width:0} × {depth:0} units" +
                                                  (Math.Max(width, depth) > BgdaNewArea.MaxFloor ? $": too big, a floor can be {BgdaNewArea.MaxFloor} each way." : "");
        createButton.IsEnabled = named && (emptyRadio.IsChecked == true ? floor != null : NameIn(copyFromBox).Length > 0);
        createButton.Content = named ? $"Create {AreaBuilderModel.CleanName(newNameBox.Text)}" : "Create Area";

        var level = Level;
        var picked = Numbers(pickBox.Text, null).Count;
        pickOnTopButton.IsEnabled = pickClearButton.IsEnabled = exportPiecesButton.IsEnabled = picked > 0;
        placeButton.Visibility = Side == 0 ? Visibility.Visible : Visibility.Collapsed;
        placePanel.Visibility = setDownButton.Visibility = Side == 0 ? Visibility.Collapsed : Visibility.Visible;
        placeButton.IsEnabled = picked > 0 && level.Length > 0;
        placeButton.Content = level.Length == 0 ? "Choose a level at the top first" : $"Place Them in {level}";
        setDownButton.IsEnabled = picked > 0 && level.Length > 0 && Number(pieceXBox) != null && Number(pieceYBox) != null;
        setDownButton.Content = level.Length > 0 ? $"Add to {level}" : "Add to Level";

        var taken = Numbers(takeBox.Text, null).Count;
        takeOnTopButton.IsEnabled = takeClearButton.IsEnabled = taken > 0;
        var later = takeWhenBox.SelectedIndex == 1;
        takeOutButton.IsEnabled = taken > 0 && level.Length > 0 && (!later || takeNameBox.Text.Trim().Length > 0);
        takeOutButton.Content = later ? "Let the Script Remove Them" : taken > 0 ? $"Remove {Plural.Of(taken, "Piece")}" : "Remove Pieces";

        fitButton.IsEnabled = HoleBox() != null;
        holeButton.IsEnabled = level.Length > 0 && HoleBox() != null && _holeTriangles > 0;

        var to = NameIn(doorToBox);
        if (Current == Tool.Swing)
        {
            var missing = level.Length == 0 ? "" : SwingMissing();
            swingText.Text = missing ?? "";
            swingButton.IsEnabled = level.Length > 0 && missing == null;
        }

        doorPanel.Visibility = level.Length > 0 && to.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        doorPanel.DataContext = Side == 0 ? _here : _there;
        doorTitle.Text = Side == 0 ? $"In {level}" : $"In {to}";
        var same = to.Length > 0 && to == level;
        string? State(string name, AreaBuilderDoor door) => door.Missing is { } missing ? $"{name}: {missing}." : null;
        joinText.Text = to.Length == 0 || level.Length == 0 ? "" : same ? "Choose another level: a level can't lead to itself."
            : string.Join("\n", new[] { State(level, _here), State(to, _there) }.Where(s => s != null)) is { Length: > 0 } left ? left : "Both sides are ready.";
        otherSideButton.Visibility = doorPanel.Visibility;
        otherSideButton.Content = Side == 0 ? $"Now the Side in {to}" : $"Back to the Side in {level}";
        joinButton.IsEnabled = level.Length > 0 && to.Length > 0 && !same && _here.Missing == null && _there.Missing == null;

        floorButton.IsEnabled = level.Length > 0 && NameIn(floorSourceBox) is { Length: > 0 } origin && origin != level;
        mapButton.IsEnabled = unseenButton.IsEnabled = closerButton.IsEnabled = level.Length > 0;

        undoButton.IsEnabled = !_busy && _model.UndoName != null;
        undoButton.ToolTip = _model.UndoName is { } undo ? $"Undo: {undo}" : "Nothing to undo";
        openButton.IsEnabled = !_busy && level.Length > 0;
        openButton.Content = level.Length > 0 ? $"Open {level} in Level View" : "Open in Level View";
    }

    private void Working(bool on) => progressBar.Visibility = on || _busy ? Visibility.Visible : Visibility.Hidden;

    private void Log(string text)
    {
        logBox.AppendText(text.TrimEnd() + Environment.NewLine + Environment.NewLine);
        logBox.ScrollToEnd();
    }

    private void Warn(string text) => MessageBox.Show(this, text, Title0, MessageBoxButton.OK, MessageBoxImage.Warning);

    /// <summary>Runs one step of the model, logs what it reports and says <paramref name="done"/>; false when it wasn't done.</summary>
    private Task<bool> Run(string what, Func<string> step, string done, bool undo = false) => Run(what, step, _ => done, undo);

    /// <summary>What a step did, when its report begins with that.</summary>
    private static string FirstLine(string report) => report.Split('\n')[0].Trim();

    /// <param name="done">What to say when it is done, from the step's report.</param>
    private async Task<bool> Run(string what, Func<string> step, Func<string, string> done, bool undo = false)
    {
        if (_busy) return false;
        _busy = true;
        work.IsEnabled = false;
        Working(true);
        UpdateButtons();
        statusText.Text = $"Working: {what}…";
        var before = _model.Written.Count;
        try
        {
            var text = await Task.Run(() => undo ? step() : _model.Do(what, step));
            Log(text);
            statusText.Text = done(text);
            return true;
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
            work.IsEnabled = true;
            Working(false);
            _scenes.Clear();   // read again as they now are
            _newFloorStale = true;
            FillLevels();
            UpdateButtons();
        }

        return false;
    }

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_model.UndoName is not { } what) return;
        if (await Run($"undo: {what}", _model.Undo, $"Undone: {what}.", undo: true)) ShowView();
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_model.Find(Level) is not { } files) return;
        OpenAfter = files.Gob;
        Close();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_busy)
        {
            App.SaveSettings();
            return;
        }

        e.Cancel = true;
        MessageBox.Show(this, "A step is still running: wait for it to finish.", Title0, MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
