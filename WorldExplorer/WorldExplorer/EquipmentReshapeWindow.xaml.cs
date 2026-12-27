using HelixToolkit.Wpf;
using JetBlackEngineLib.Data.Equipment;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Textures;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WorldExplorer.Logging;
using WorldExplorer.Themes;
using WorldExplorer.Win3D;

namespace WorldExplorer;

/// <summary>
/// Reshapes a held model of EQUIPMNT.LMP (length along the blade, width, thickness; from the grip, or only beyond the
/// grip's end) with its effect points following (<see cref="HeldModel.Reshaped"/>). A live 3D preview shows the bytes that
/// will be written, on their own or in a hero's hand (<see cref="HeldPlace"/>), with the effect points as red dots.
/// </summary>
public partial class EquipmentReshapeWindow : Window
{
    private readonly byte[] _vif;
    private readonly BitmapSource? _texture;
    private readonly IReadOnlyList<HeldPlace> _places;
    private readonly double _top;
    private Rect3D _modelBounds = Rect3D.Empty;

    // reshaping is quick, but slider moves are gathered and drawn at most this often
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private bool _ready;

    /// <summary>The reshaped model, or null when the shape is as it was.</summary>
    public byte[]? ResultVif { get; private set; }

    private double LengthScale => lengthSlider.Value / 100;
    private double WidthScale => widthSlider.Value / 100;
    private double ThicknessScale => thicknessSlider.Value / 100;
    private double From => gripBox.IsChecked == true ? gripSlider.Value : double.NegativeInfinity;
    private bool ShapeChanged => LengthScale != 1 || WidthScale != 1 || ThicknessScale != 1;

    /// <param name="name">The model's entry name.</param>
    /// <param name="vif">The model as it is now.</param>
    /// <param name="tex">Its texture, or null when none was found.</param>
    /// <param name="dataFolder">The data folder, where the heroes' archives (HUMAN.LMP ...) are looked for.</param>
    public EquipmentReshapeWindow(string name, byte[] vif, byte[]? tex, string? dataFolder)
    {
        _vif = vif;
        _texture = tex != null ? Decode(tex) : null;
        _places = HeldPlace.For(vif, dataFolder);
        InitializeComponent();
        ThemeManager.Attach(this);

        headerText.Text = name;
        mountText.Full = HeldModel.Describe(vif);
        var (_, top) = HeldModel.Box(HeldModel.Mesh(vif));
        _top = top[1];
        gripSlider.Maximum = Math.Max(1, Math.Ceiling(_top));

        previewBox.ItemsSource = _places.Select(p => p.Label).ToList();
        previewBox.SelectedIndex = 0;
        previewBox.SelectionChanged += (_, _) => Update(frame: true);
        originalBox.Checked += (_, _) => Update();
        originalBox.Unchecked += (_, _) => Update();
        pointsBox.Checked += (_, _) => Update();
        pointsBox.Unchecked += (_, _) => Update();
        gripBox.Checked += (_, _) => Update();
        gripBox.Unchecked += (_, _) => Update();

        MainWindow.SetupViewport(viewport);
        viewport.SetResourceReference(HelixViewport3D.CoordinateSystemLabelForegroundProperty, "Brush.TextSecondary");
        _updateTimer.Tick += (_, _) =>
        {
            _updateTimer.Stop();
            Update();
        };
        Closed += (_, _) => _updateTimer.Stop();
        Loaded += (_, _) => FramePreview();

        _ready = true;
        Update(frame: true);
    }

    private void AnyValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // the first move starts the timer; moves until it fires are drawn together
        if (_ready && !_updateTimer.IsEnabled) _updateTimer.Start();
    }

    /// <summary>The model as Reshape writes it with the sliders as they are, or as it is with why it can't be.</summary>
    private (byte[] Vif, string? Problem) Shape()
    {
        if (!ShapeChanged) return (_vif, null);
        try
        {
            return (HeldModel.Reshaped(_vif, WidthScale, LengthScale, ThicknessScale, From), null);
        }
        catch (ArgumentException ex)
        {
            return (_vif, ex.Message);
        }
    }

    private static string Size(byte[] vif)
    {
        var (lo, hi) = HeldModel.Box(HeldModel.Mesh(vif));
        return string.Format(CultureInfo.CurrentCulture, "{0:0.0} × {1:0.0} × {2:0.0}", hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]);
    }

    private void Update(bool frame = false)
    {
        if (!_ready) return;
        var (vif, problem) = Shape();
        okButton.IsEnabled = ShapeChanged && problem == null;

        sizeText.Text = $"Size in units (width × length × thickness): {Size(_vif)}" +
                        (ShapeChanged ? problem == null ? $"  →  {Size(vif)}" : $"; can't be reshaped this far ({problem})" : "") +
                        (gripBox.IsChecked == true && From >= _top ? ". The grip's end is past the model's tip, so nothing changes." : ".");
        ShowPreview(frame, originalBox.IsChecked == true ? _vif : vif);
    }

    private void ShowPreview(bool frame, byte[] vif)
    {
        var place = _places[Math.Max(0, previewBox.SelectedIndex)];
        var content = new Model3DGroup();
        string? failure = null;
        try
        {
            var meshes = VifDecoder.Decode(new StringLogger(), vif, _texture?.PixelWidth ?? 256, _texture?.PixelHeight ?? 256);
            var model = Conversions.CreateModel3D(meshes, _texture);
            model.Transform = place.Transform;
            content.Children.Add(model);
            _modelBounds = model.Bounds;

            if (pointsBox.IsChecked == true && HeldModel.ReadEffectPoints(vif) is { Count: > 0 } points)
            {
                var builder = new MeshBuilder();
                foreach (var p in points) builder.AddSphere(new Point3D(p.UnitsX, p.UnitsY, p.UnitsZ), 0.3, 8, 6);
                content.Children.Add(new GeometryModel3D(builder.ToMesh(), MaterialHelper.CreateMaterial(Colors.Red)) { Transform = place.Transform });
            }

            foreach (var part in place.Hero()) content.Children.Add(part);
        }
        catch (Exception ex)
        {
            // a preview that can't be drawn mustn't close the window; Reshape itself is unaffected
            failure = ex.Message;
        }

        previewObject.Content = content;
        if (frame) FramePreview();
        previewText.Text = failure != null ? $"The preview couldn't be drawn ({failure})."
            : $"{place.Label}, {(originalBox.IsChecked == true ? "as it is now" : "as Reshape will write it")}" +
              (place.Wearer != null ? " (the bind pose: the arms out)." : ".");
    }

    private static BitmapSource? Decode(byte[] tex)
    {
        var bitmap = TexDecoder.Decode(tex);
        if (bitmap is { IsFrozen: false, CanFreeze: true }) bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Points the camera at the model (not the hero), as the model view's Frame button does.</summary>
    private void FramePreview()
    {
        if (!_modelBounds.IsEmpty) _places[Math.Max(0, previewBox.SelectedIndex)].Frame(viewport, _modelBounds);
    }

    private void Frame_Click(object sender, RoutedEventArgs e) => FramePreview();

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        var (vif, problem) = Shape();
        if (ShapeChanged && problem == null) ResultVif = vif;
        DialogResult = true;
    }
}
