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
/// grip's end) with its effect points following (<see cref="HeldModel.Reshaped"/>), and recolours its 16-colour texture
/// (<see cref="HeldTexture.Recoloured"/>). A live 3D preview shows the bytes that will be written, on their own or in a
/// hero's hand (the hero's own mount, <see cref="HeldMounts"/>), with the effect points as red dots.
/// </summary>
public partial class EquipmentEditWindow : Window
{
    private readonly byte[] _vif;
    private readonly byte[]? _tex;
    private readonly int _mount;
    private readonly List<(string Label, ArmourScene.Wearer? Wearer, HeldMount? Mount)> _previews = new();
    private readonly double _top;
    private Rect3D _modelBounds = Rect3D.Empty;

    // reshaping is quick, but slider moves are gathered and drawn at most this often
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private bool _ready;

    /// <summary>The reshaped model, or null when the shape is as it was.</summary>
    public byte[]? ResultVif { get; private set; }

    /// <summary>The recoloured texture, or null when the colours are as they were (or there is no texture).</summary>
    public byte[]? ResultTex { get; private set; }

    private double LengthScale => lengthSlider.Value / 100;
    private double WidthScale => widthSlider.Value / 100;
    private double ThicknessScale => thicknessSlider.Value / 100;
    private double From => gripBox.IsChecked == true ? gripSlider.Value : double.NegativeInfinity;
    private bool ShapeChanged => LengthScale != 1 || WidthScale != 1 || ThicknessScale != 1;
    private bool ColourChanged => _tex != null && (hueSlider.Value != 0 || saturationSlider.Value != 100 || brightnessSlider.Value != 100);

    /// <param name="name">The model's entry name.</param>
    /// <param name="vif">The model as it is now.</param>
    /// <param name="texName">Its texture's entry name, or null when none was found.</param>
    /// <param name="tex">Its texture as it is now (16 colours), or null.</param>
    /// <param name="sharingTexture">Other models drawn with the same texture (they change colour too).</param>
    /// <param name="dataFolder">The data folder, where the heroes' archives (HUMAN.LMP ...) are looked for.</param>
    public EquipmentEditWindow(string name, byte[] vif, string? texName, byte[]? tex, IReadOnlyList<string> sharingTexture,
        string? dataFolder)
    {
        _vif = vif;
        _tex = tex;
        _mount = HeldModel.Mount(vif);
        InitializeComponent();
        ThemeManager.Attach(this);

        headerText.Text = name;
        mountText.Text = HeldModel.Describe(vif);
        var (_, top) = HeldModel.Box(HeldModel.Mesh(vif));
        _top = top[1];
        gripSlider.Maximum = Math.Max(1, Math.Ceiling(_top));

        textureText.Text = tex == null
            ? "No 16-colour texture was found by the model's name, so its colours can't be changed here."
            : $"{texName} ({new HeldTexture(tex)}). Only its palette changes: shading and shapes stay." +
              (sharingTexture.Count > 0 ? $" Also used by {string.Join(", ", sharingTexture)}, which change colour too." : "");
        if (tex == null)
        {
            hueSlider.IsEnabled = false;
            saturationSlider.IsEnabled = false;
            brightnessSlider.IsEnabled = false;
        }
        else
        {
            beforeImage.Source = Decode(tex);
        }

        // the preview: on its own, or in each hero's hand whose models are found and who has the mount
        _previews.Add(("On its own", null, null));
        foreach (var c in HeldMounts.Heroes)
        {
            if (_mount == HeldModel.NoMount) break;
            if (ArmourScene.Find(c, dataFolder, out _) is not { } wearer) continue;
            var mounts = HeldMounts.FromBody(wearer.Models.BodyVif);
            if (_mount < mounts.Length && mounts[_mount] is { } mount) _previews.Add(($"In {HeldMounts.HeroName(c)}'s hand", wearer, mount));
        }

        previewBox.ItemsSource = _previews.Select(p => p.Label).ToList();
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

    /// <summary>The model as Apply writes it with the sliders as they are, or as it is with why it can't be.</summary>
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

    private byte[]? Colour() => _tex == null ? null
        : ColourChanged ? new HeldTexture(_tex).Recoloured(hueSlider.Value, saturationSlider.Value / 100, brightnessSlider.Value / 100)
        : _tex;

    private static string Size(byte[] vif)
    {
        var (lo, hi) = HeldModel.Box(HeldModel.Mesh(vif));
        return string.Format(CultureInfo.CurrentCulture, "{0:0.0} × {1:0.0} × {2:0.0}", hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]);
    }

    private void Update(bool frame = false)
    {
        if (!_ready) return;
        var (vif, problem) = Shape();
        var tex = Colour();
        okButton.IsEnabled = ShapeChanged && problem == null || ColourChanged;

        sizeText.Text = $"Size in units (width × length × thickness): {Size(_vif)}" +
                        (ShapeChanged ? problem == null ? $"  →  {Size(vif)}" : $"; can't be reshaped this far ({problem})" : "") +
                        (gripBox.IsChecked == true && From >= _top ? ". The grip's end is past the model's tip, so nothing changes." : ".");
        if (tex != null) afterImage.Source = Decode(tex);
        ShowPreview(frame, originalBox.IsChecked == true ? _vif : vif, originalBox.IsChecked == true ? _tex : tex);
    }

    private void ShowPreview(bool frame, byte[] vif, byte[]? tex)
    {
        var index = Math.Max(0, previewBox.SelectedIndex);
        var (label, wearer, mount) = _previews[index];
        var content = new Model3DGroup();
        string? failure = null;
        try
        {
            var texture = tex != null ? Decode(tex) : null;
            var meshes = VifDecoder.Decode(new StringLogger(), vif, texture?.PixelWidth ?? 256, texture?.PixelHeight ?? 256);
            var model = Conversions.CreateModel3D(meshes, texture);
            var place = mount != null ? new MatrixTransform3D(Placement(mount)) : null;
            if (place != null) model.Transform = place;
            content.Children.Add(model);
            _modelBounds = model.Bounds;

            if (pointsBox.IsChecked == true && HeldModel.ReadEffectPoints(vif) is { Count: > 0 } points)
            {
                var builder = new MeshBuilder();
                foreach (var p in points) builder.AddSphere(new Point3D(p.UnitsX, p.UnitsY, p.UnitsZ), 0.3, 8, 6);
                var dots = new GeometryModel3D(builder.ToMesh(), MaterialHelper.CreateMaterial(Colors.Red));
                if (place != null) dots.Transform = place;
                content.Children.Add(dots);
            }

            if (wearer != null)
            {
                content.Children.Add(Conversions.CreateModel3D(wearer.Body, wearer.BodyTexture));
                content.Children.Add(Conversions.CreateModel3D(wearer.Hair, wearer.HairTexture));
            }
        }
        catch (Exception ex)
        {
            // a preview that can't be drawn mustn't close the window; Apply itself is unaffected
            failure = ex.Message;
        }

        previewObject.Content = content;
        if (frame) FramePreview();
        previewText.Text = failure != null ? $"The preview couldn't be drawn ({failure})."
            : $"{label}, {(originalBox.IsChecked == true ? "as it is now" : "as Apply will write it")}" +
              (wearer != null ? " (the bind pose: the arms out)." : ".");
    }

    /// <summary>The mount as a WPF matrix (rows X, Y, Z, then the translation: the same row-vector convention).</summary>
    private static Matrix3D Placement(HeldMount m) => new(
        m.Rows[0], m.Rows[1], m.Rows[2], 0,
        m.Rows[3], m.Rows[4], m.Rows[5], 0,
        m.Rows[6], m.Rows[7], m.Rows[8], 0,
        m.Rows[9], m.Rows[10], m.Rows[11], 1);

    private static BitmapSource? Decode(byte[] tex)
    {
        var bitmap = TexDecoder.Decode(tex);
        if (bitmap is { IsFrozen: false, CanFreeze: true }) bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Points the camera at the model (not the hero), as the model view's Frame button does.</summary>
    private void FramePreview()
    {
        if (!_modelBounds.IsEmpty) MainWindow.FrameBounds(viewport, _modelBounds);
    }

    private void Frame_Click(object sender, RoutedEventArgs e) => FramePreview();

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        var (vif, problem) = Shape();
        if (ShapeChanged && problem == null) ResultVif = vif;
        if (ColourChanged) ResultTex = Colour();
        DialogResult = true;
    }
}
