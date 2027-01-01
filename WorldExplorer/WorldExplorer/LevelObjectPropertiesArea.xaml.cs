using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using WorldExplorer.TreeView;
using WorldExplorer.WorldDefs;

namespace WorldExplorer;

/// <summary>
/// Interaction logic for LevelObjectPropertiesArea.xaml
/// </summary>
public partial class LevelObjectPropertiesArea : UserControl
{
    // Using a DependencyProperty as the backing store for SelectedElement.  This enables animation, styling, binding, etc...
    public static readonly DependencyProperty SelectedElementProperty =
        DependencyProperty.Register("SelectedElement", typeof(WorldElementTreeViewModel),
            typeof(LevelObjectPropertiesArea), new PropertyMetadata(null, SelectedElementChanged));

    // Using a DependencyProperty as the backing store for SelectedObject.  This enables animation, styling, binding, etc...
    public static readonly DependencyProperty SelectedObjectProperty =
        DependencyProperty.Register("SelectedObject", typeof(VisualObjectData), typeof(LevelObjectPropertiesArea),
            new PropertyMetadata(null, SelectedObjectChanged));

    public WorldElementTreeViewModel? SelectedElement
    {
        get => (WorldElementTreeViewModel?)GetValue(SelectedElementProperty);
        set => SetValue(SelectedElementProperty, value);
    }

    public VisualObjectData? SelectedObject
    {
        get => (VisualObjectData?)GetValue(SelectedObjectProperty);
        set => SetValue(SelectedObjectProperty, value);
    }

    public LevelObjectPropertiesArea()
    {
        InitializeComponent();
        ElementSelected(null);
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is LevelViewModel was) was.PropertyChanged -= Level_PropertyChanged;
            if (e.NewValue is LevelViewModel now) now.PropertyChanged += Level_PropertyChanged;
        };
        editor_Obj_NameBox.TextChanged += (_, _) => UpdateItemPropNote();
        editor_Obj_PropertiesBox.TextChanged += (_, _) => UpdateItemPropNote();
        editor_Obj_FacingBox.ItemsSource = Enumerable.Range(0, 16)
            .Select(i => (i * LevelObjects.FacingStep).ToString("0.#", CultureInfo.InvariantCulture) + "°")
            .ToList();
    }

    private void Level_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // More or less water goes with the same square now, or it was moved: the panel follows.
        if (e.PropertyName is nameof(LevelViewModel.SelectedWater) or nameof(LevelViewModel.Scene)) ShowWater();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Water
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The game's units are 4 to one of the Level view's.</summary>
    private const double GameUnits = 4;

    private bool _syncingWater;     // the radio buttons are being set to match
    private int _depthAsked;        // so that only the last answer is shown

    /// <summary>Shows the water selected: how much there is, where it lies and how deep it is. Nothing while none is.</summary>
    private void ShowWater()
    {
        _depthAsked++;
        if (SelectedElement?.WorldElement is not { IsWater: true } square || DataContext is not LevelViewModel level || level.SelectedWater.Count == 0) return;

        var water = level.SelectedWater;
        var box = BgdaWater.Box(water);
        var sides = water.Select(s => Math.Round(BgdaWater.Sheet(s).SizeX * GameUnits)).Distinct().OrderBy(s => s).ToList();
        var kind = BgdaWater.IsFilm(square) ? "film of water" : "water";
        editor_KindText.Text = water.Count == 1 ? $"A square of {kind}" : $"A pool: {LevelSummary.WaterCount(water.Count)}";
        editor_WaterText.Text = water.Count == 1
            ? $"{sides[0]:0} × {sides[0]:0}."
            : $"{box.SizeX * GameUnits:0} × {box.SizeY * GameUnits:0} from end to end. " +
              (sides.Count == 1 ? $"Each square is {sides[0]:0} × {sides[0]:0}." : $"The squares are {sides[0]:0} to {sides[^1]:0} wide.");
        if (BgdaWater.IsFilm(square)) editor_WaterText.Text += " A film: its surface stays flat, and it has a colour of its own.";

        _syncingWater = true;
        editor_WaterPoolRadio.IsChecked = level.WholePool;
        editor_WaterSquareRadio.IsChecked = !level.WholePool;
        _syncingWater = false;
        editor_WaterWhich.Visibility = level.WholePool && water.Count == 1 ? Visibility.Collapsed : Visibility.Visible;
        RefreshWaterFields();
        ShowWaterDepth(level, water.Select(BgdaWater.Sheet).ToList());
    }

    /// <summary>Puts where the selected water lies into the fields (also while it is dragged).</summary>
    public void RefreshWaterFields()
    {
        if (DataContext is not LevelViewModel level || level.SelectedWater.Count == 0) return;
        var (x, y, z) = MiddleOf(level.SelectedWater);
        editor_WaterXBox.Text = Say(x);
        editor_WaterYBox.Text = Say(y);
        editor_WaterZBox.Text = Say(z);

        static string Say(double value) => (Math.Round(value, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>The middle of some water and its height, in the game's units.</summary>
    private static (double X, double Y, double Z) MiddleOf(IReadOnlyList<WorldElement> water)
    {
        var box = BgdaWater.Box(water);
        return ((box.X + (box.SizeX / 2)) * GameUnits, (box.Y + (box.SizeY / 2)) * GameUnits, box.Z * GameUnits);
    }

    /// <summary>Says how deep the water is, from the level's collision: worked out beside the editor, as a large level's takes a moment.</summary>
    private async void ShowWaterDepth(LevelViewModel level, List<Rect3D> sheets)
    {
        var asked = _depthAsked;
        editor_WaterDepth.Text = "Depth: …";
        string said;
        try
        {
            await Task.Delay(100);      // selecting and saving ask several times over: only the last counts
            if (asked != _depthAsked) return;
            var world = ((ICollisionLevel)level).CollisionWorld;
            var ground = world == null ? null : await Task.Run(() =>
                BgdaCollisionMap.Build(world) is { } map ? BgdaWater.Depth(map, sheets) : (BgdaWater.Ground?)null);
            said = ground switch
            {
                null => "",
                { Floor: 0 } => "There is no floor under it to stand on: no one can get in.",
                { } g => $"Up to {g.Deepest:0.#} deep, with a floor to stand on under {(g.Floor < 0.01 ? "less than 1" : (g.Floor * 100).ToString("0", CultureInfo.InvariantCulture))}% of it."
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            said = "";      // a collision that can't be read: the rest of the panel still works
        }

        if (asked == _depthAsked) editor_WaterDepth.Text = said;
    }

    /// <summary>The whole pool or this square: what moving, copying and deleting take.</summary>
    private void WaterWhich_Checked(object sender, RoutedEventArgs e)
    {
        if (!_syncingWater && DataContext is LevelViewModel level) level.WholePool = editor_WaterPoolRadio.IsChecked == true;
    }

    /// <summary>Apply Changes for water: moves what is selected so that its middle and height are as typed.</summary>
    private void ApplyWater(LevelViewModel level)
    {
        var (x, y, z) = MiddleOf(level.SelectedWater);
        // A field left as it was shown doesn't move anything by what its two decimals left out.
        double By(TextBox box, double now) => GetDouble(box.Text, out var typed) && Math.Abs(typed - now) > 0.006 ? (typed - now) / GameUnits : 0;
        level.MoveSelectedWater(new Vector3D(By(editor_WaterXBox, x), By(editor_WaterYBox, y), By(editor_WaterZBox, z)));
        RefreshWaterFields();
        ChangesApplied?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>True while the facing box is being set to match I6 (so it doesn't turn the object).</summary>
    private bool _syncingFacing;

    /// <summary>Shows the facing <paramref name="i6"/> holds (its top four bits), without turning anything.</summary>
    private void ShowFacing(short? i6)
    {
        _syncingFacing = true;
        try
        {
            editor_Obj_FacingBox.SelectedIndex = i6 is { } v ? (ushort)v >> 12 : -1;
        }
        finally
        {
            _syncingFacing = false;
        }
    }

    /// <summary>Typing in I6 moves the facing box with it.</summary>
    private void I6Box_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncingFacing || editor_Obj_FacingBox == null) return;
        if (GetIntHex(editor_Obj_I6Box.Text ?? "", out var i6)) ShowFacing(unchecked((short)i6));
    }

    /// <summary>
    /// Picking a facing turns the object straight away: the direction goes into I6's top four bits (the rest of I6 is
    /// kept) and the changes are applied, as Enter would.
    /// </summary>
    private void FacingBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var step = editor_Obj_FacingBox.SelectedIndex;
        if (_syncingFacing || step < 0 || SelectedObject?.ObjectData is not { } data) return;
        if (DataContext is not LevelViewModel { IsEditable: true })
        {
            ShowFacing(data.I6);   // read-only: nothing turns
            return;
        }

        var i6 = GetIntHex(editor_Obj_I6Box.Text ?? "", out var typed) ? unchecked((short)typed) : data.I6;
        var turned = unchecked((short)((i6 & 0x0FFF) | (step << 12)));
        _syncingFacing = true;
        try
        {
            editor_Obj_I6Box.Text = "0x" + turned.ToString("X4");
        }
        finally
        {
            _syncingFacing = false;
        }

        ApplyChangesClicked(this, new RoutedEventArgs());
    }

    /// <summary>True while the texture box is being filled (so filling it borrows nothing).</summary>
    private bool _syncingTexture;

    /// <summary>
    /// What each entry of the texture box stands for: null for the texture the element shows now, the element
    /// itself for its own texture back, otherwise the element to borrow from.
    /// </summary>
    private List<WorldElement?> _textureChoices = new();

    /// <summary>
    /// Fills the texture box for <paramref name="element"/>: the texture it shows, its own if it has borrowed
    /// one, and every other copy of the same piece whose texture it could show (nearest first). The section is
    /// hidden for an element with no texture to name and in the other games.
    /// </summary>
    private void ShowTextureChoices(WorldElement? element)
    {
        _syncingTexture = true;
        try
        {
            var level = DataContext as LevelViewModel;
            var donors = element != null && level != null
                ? level.TextureDonors(element)
                : (IReadOnlyList<WorldElement>)Array.Empty<WorldElement>();
            var borrowed = element != null && BgdaWorldTextures.HasBorrowed(element);
            var isDarkAlliance = level?.MainViewModel.World?.EngineVersion == JetBlackEngineLib.EngineVersion.DarkAlliance;

            _textureChoices = new List<WorldElement?>();
            var labels = new List<string>();
            if (element?.DataInfo != null && isDarkAlliance && !element.IsDeleted)
            {
                _textureChoices.Add(null);
                labels.Add(borrowed ? "Borrowed (as shown)" : "Its own");
                if (borrowed)
                {
                    _textureChoices.Add(element);
                    labels.Add("Its own again");
                }

                foreach (var donor in donors)
                {
                    _textureChoices.Add(donor);
                    var away = BgdaWorldTextures.Distance(element, donor).ToString("0", CultureInfo.InvariantCulture);
                    labels.Add($"From element {donor.ElementIndex} ({away} away)");
                }
            }

            editor_TexturePanel.Visibility = labels.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var canChangePicture = labels.Count > 0 && level is { CanEditTextures: true };
            editor_TexturePicturePanel.Visibility = canChangePicture ? Visibility.Visible : Visibility.Collapsed;
            editor_TexturePictureNote.Visibility = editor_TexturePicturePanel.Visibility;
            editor_TextureBox.ItemsSource = labels;
            editor_TextureBox.SelectedIndex = labels.Count > 0 ? 0 : -1;
            editor_TextureBox.IsEnabled = labels.Count > 1 && level is { IsEditable: true };
            editor_TextureNote.Full = donors.Count > 0
                ? "A shadow painted on this piece stays when what cast it is moved or deleted. Another copy's texture " +
                  "may not have it; its light is that other spot's."
                : "No other copy of this piece has its texture in the same texture cell, so there is none to borrow.";
        }
        finally
        {
            _syncingTexture = false;
        }
    }

    /// <summary>Picking a texture shows it on the element straight away (one undoable edit).</summary>
    private void TextureBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = editor_TextureBox.SelectedIndex;
        if (_syncingTexture || index <= 0 || index >= _textureChoices.Count || SelectedElement == null) return;

        var element = SelectedElement.WorldElement;
        if (DataContext is LevelViewModel { IsEditable: true } level)
        {
            var choice = _textureChoices[index];
            level.BorrowElementTexture(element, ReferenceEquals(choice, element) ? null : choice);
        }

        ShowTextureChoices(element);
    }

    /// <summary>Saves the selected element's texture as a colour PNG and a light PNG beside it.</summary>
    private void TextureExport_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedElement == null || DataContext is not LevelViewModel level) return;
        var element = SelectedElement.WorldElement;
        try
        {
            var picture = level.ElementTexturePicture(element);
            if (picture == null || element.DataInfo == null)
            {
                level.MainViewModel.Notifications.Info("This element has no texture to export");
                return;
            }

            var info = element.DataInfo;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"texture_{info.TextureMod}_{info.TextureDiv}_{info.TextureNumber:X}.png",
                Filter = "PNG picture|*.png",
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

            var colourPath = LevelTextureImages.ColourPath(dialog.FileName);
            LevelTextureImages.Save(colourPath, picture);
            level.MainViewModel.Notifications.Success("Texture exported",
                $"{colourPath}\nand {System.IO.Path.GetFileName(LevelTextureImages.LightPath(colourPath))} beside it (its light). " +
                $"The texture is {picture.TextureWidth} x {picture.TextureHeight}; the picture is {picture.Width} x {picture.Height}, " +
                "and clear where the texture has nothing.");
        }
        catch (Exception ex)
        {
            level.MainViewModel.MainWindow.ReportError("Couldn't export the texture", ex);
        }
    }

    /// <summary>Gives the selected element's texture the picture in a PNG (one undoable edit).</summary>
    private void TextureImport_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedElement == null || DataContext is not LevelViewModel { IsEditable: true } level) return;
        var element = SelectedElement.WorldElement;
        try
        {
            var current = level.ElementTexturePicture(element);
            if (current == null)
            {
                level.MainViewModel.Notifications.Info("This element has no texture to replace");
                return;
            }

            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PNG picture|*.png|All files|*.*" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

            var colourPath = LevelTextureImages.ColourPath(dialog.FileName);
            var rgba = LevelTextureImages.Load(colourPath, current, out var hadLight);
            var result = level.ImportElementTexture(element, rgba);
            if (result == null) return;
            if (result.Unchanged)
            {
                level.MainViewModel.Notifications.Info("The texture already has that picture");
                return;
            }

            var report = result.Report;
            var message =
                (hadLight ? "Colours and light imported. " : "Colours imported; no .light.png beside it, so the light is as it was. ") +
                (report.KeptColours
                    ? "The texture kept its own 256 colours"
                    : "The picture got 256 colours of its own") +
                (report.Error > 0.005
                    ? $", which are {report.Error.ToString("0.0", CultureInfo.InvariantCulture)} levels off the picture on average. "
                    : ", which match it exactly. ") +
                $"Its chunk is now {report.NewSize:N0} bytes (was {report.OldSize:N0}).";
            if (result.PoolAfter > result.PoolBefore)
            {
                level.MainViewModel.Notifications.Warning("Texture imported; the level now asks for more texture memory",
                    message + $" The level sets aside {result.PoolAfter} blocks of 128 KB for textures instead of {result.PoolBefore}. " +
                    "Whether the game has that much to spare here hasn't been tested: check this level in game.");
            }
            else
            {
                level.MainViewModel.Notifications.Success("Texture imported", message);
            }
        }
        catch (Exception ex) when (ex is System.IO.InvalidDataException or ArgumentException)
        {
            level.MainViewModel.Notifications.Warning("That picture can't be used here", ex.Message);
        }
        catch (Exception ex)
        {
            level.MainViewModel.MainWindow.ReportError("Couldn't import the texture", ex);
        }

        ShowTextureChoices(SelectedElement?.WorldElement);
    }

    private void TurnDown_Click(object sender, RoutedEventArgs e) => Turn(-1);

    private void TurnUp_Click(object sender, RoutedEventArgs e) => Turn(1);

    /// <summary>Turns the selected object <paramref name="steps"/> × 22.5°, through the facing box.</summary>
    private void Turn(int steps)
    {
        if (SelectedObject?.ObjectData == null) return;
        var step = Math.Max(editor_Obj_FacingBox.SelectedIndex, 0);
        editor_Obj_FacingBox.SelectedIndex = ((step + steps) % 16 + 16) % 16;
    }

    /// <summary>The properties as Apply Changes writes them: one a line, empty lines dropped.</summary>
    private string[] TypedProperties() =>
        (editor_Obj_PropertiesBox.Text ?? "").Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// For an ItemProp, says what the game lays in the level with the properties as typed (LevelItemPropCheck); for a Beholder,
    /// whether it is Xantam or a mini beholder and how big (LevelBeholderCheck); for a Cat, whether it wanders or sits, its
    /// coat and whether it stops the heroes talking (LevelCatCheck); for a spittingFish, where its jet lands (LevelFishCheck);
    /// for any object, how wide its prompt is on its line and when its deathScript runs (LevelObjectNotes); and what is wrong
    /// with them. Hidden for other objects.
    /// </summary>
    private void UpdateItemPropNote()
    {
        ItemPropNote? note = null;
        if (editor_ObjectGrid.Visibility == Visibility.Visible)
        {
            var level = DataContext as LevelViewModel;
            var world = level?.MainViewModel.World;
            var dataFolders = new[] { world?.DataPath, App.Settings.Get("Files.DataPath", "") };
            var className = (editor_Obj_NameBox.Text ?? "").Trim();
            note = className == LevelObjects.ModelPropClass
                ? LevelModelPropCheck.Describe(TypedProperties(), world?.WorldGob, dataFolders) // which parts its animMask draws
                : LevelObjectChecks.Describe(className, TypedProperties(), App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""),
                    dataFolders);
            if (level is { IsDarkAlliance: true }) note = LevelObjectNotes.AddTo(note, className, TypedProperties(), level.GameVersion, level.ReadLevelText);
        }

        editor_Obj_ItemNote.Full = note?.Note ?? "";
        editor_Obj_ItemNote.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
        editor_Obj_ItemProblem.Text = note?.Problem ?? "";
        editor_Obj_ItemProblem.Visibility = note?.Problem == null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Enter in a single-line field applies the changes.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.OriginalSource is not TextBox { AcceptsReturn: false } box) return;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        ApplyChangesClicked(this, new RoutedEventArgs());
        e.Handled = true;
    }

    /// <summary>Shows the hint when nothing is selected, the Apply button otherwise.</summary>
    private void UpdateEmptyState()
    {
        var hasSelection = editor_ElementGrid.Visibility == Visibility.Visible ||
                           editor_WaterGrid.Visibility == Visibility.Visible ||
                           editor_ObjectGrid.Visibility == Visibility.Visible;
        editor_EmptyText.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;
        editor_ApplyChangesButton.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        editor_ApplyHint.Visibility = editor_ApplyChangesButton.Visibility;
        if (!hasSelection) editor_KindText.Text = "";
    }

    public event EventHandler? ChangesApplied;

    private static void SelectedElementChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (!(d is LevelObjectPropertiesArea control))
        {
            return;
        }

        control.ElementSelected(e.NewValue as WorldElementTreeViewModel);
    }

    private static void SelectedObjectChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (!(d is LevelObjectPropertiesArea control))
        {
            return;
        }

        control.ObjectSelected(e.NewValue as VisualObjectData);
    }

    private void ResetValues()
    {
        SelectedElement = null;
        SelectedObject = null;

        editor_NameText.Text = "Nothing selected";
        editor_UseRotFlagsBox.IsChecked = false;
        editor_XYZRotFlagsBox.Text =
            editor_CosBox.Text =
                editor_SinBox.Text =
                    editor_PosXBox.Text =
                        editor_PosYBox.Text =
                            editor_PosZBox.Text = null;

        editor_Obj_NameBox.Text =
            editor_Obj_I6Box.Text =
                editor_Obj_Float1Box.Text =
                    editor_Obj_Float2Box.Text =
                        editor_Obj_Float3Box.Text =
                            editor_Obj_PropertiesBox.Text = null;
        ShowFacing(null);
    }

    private void ApplyChangesClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedElement == null && SelectedObject == null)
        {
            return;
        }

        if (DataContext is not LevelViewModel { IsEditable: true })
        {
            return;
        }

        int tempIntValue;
        double tempDoubleValue;
        var levelViewModel = (LevelViewModel)DataContext;
        if (SelectedElement?.WorldElement.IsWater == true)
        {
            ApplyWater(levelViewModel);
            return;
        }

        levelViewModel.PushUndoSnapshot();   // ← ADD (capture state before edit)
        ObjectData? appliedObject = null;     // the object whose changes are applied (a cat gets Friendly Cats below)

        if (SelectedElement != null)
        {
            SelectedElement.WorldElement.UsesRotFlags =
                editor_UseRotFlagsBox.IsChecked.GetValueOrDefault(); // Uses Rot Flags
            if (GetIntHex(editor_XYZRotFlagsBox.Text, out tempIntValue)) // XYZ Rot Flags
            {
                SelectedElement.WorldElement.XyzRotFlags = tempIntValue;
            }

            if (GetDouble(editor_CosBox.Text, out tempDoubleValue)) // Cos
            {
                SelectedElement.WorldElement.CosAlpha = tempDoubleValue;
            }

            if (GetDouble(editor_SinBox.Text, out tempDoubleValue)) // Sin
            {
                SelectedElement.WorldElement.SinAlpha = tempDoubleValue;
            }

            if (!GetDouble(editor_PosXBox.Text, out var posX)) // X
            {
                posX = SelectedElement.WorldElement.Position.X;
            }

            if (!GetDouble(editor_PosYBox.Text, out var posY)) // Y
            {
                posY = SelectedElement.WorldElement.Position.Y;
            }

            if (!GetDouble(editor_PosZBox.Text, out var posZ)) // Z
            {
                posZ = SelectedElement.WorldElement.Position.Z;
            }

            SelectedElement.WorldElement.Position = new Vector3D(posX, posY, posZ);

            levelViewModel.RebuildScene();
        }
        else if (SelectedObject != null)
        {
            // Ensure there's an ObjectData instance before changing it
            SelectedObject.ObjectData ??= ObjectData.Empty;
            appliedObject = SelectedObject.ObjectData;

            SelectedObject.ObjectData.Name = editor_Obj_NameBox.Text; // Name
            if (GetIntHex(editor_Obj_I6Box.Text, out tempIntValue)) // I6
            {
                SelectedObject.ObjectData.I6 = (short)tempIntValue;
            }

            if (GetDouble(editor_Obj_Float1Box.Text, out tempDoubleValue)) // Float 1
            {
                SelectedObject.ObjectData.Floats[0] = (float)tempDoubleValue;
            }

            if (GetDouble(editor_Obj_Float2Box.Text, out tempDoubleValue)) // Float 2
            {
                SelectedObject.ObjectData.Floats[1] = (float)tempDoubleValue;
            }

            if (GetDouble(editor_Obj_Float3Box.Text, out tempDoubleValue)) // Float 3
            {
                SelectedObject.ObjectData.Floats[2] = (float)tempDoubleValue;
            }

            SelectedObject.ObjectData.Properties.Clear();
            SelectedObject.ObjectData.Properties.AddRange(TypedProperties());

            levelViewModel.ObjectManager.RemoveObjectFromList(SelectedObject);

            var newObject = levelViewModel.ObjectManager.ParseObject(SelectedObject.ObjectData);

            SelectedObject = newObject;

            levelViewModel.RebuildScene();
        }
        // Queue the edits into the archive's pending-edit layer so that
        // File → Save GOB… / Save Archive… includes them.
        if (levelViewModel.CommitChangesToArchive())
        {
            levelViewModel.MainViewModel.MainWindow.UpdateTitle();
        }

        if (appliedObject != null)
        {
            // a cat or a fountain fish (one placed before WorldExplorer did this too): its patch into the executable, and the note says so
            LevelView.PutPatchIn(appliedObject, levelViewModel.MainViewModel.World?.DataPath,
                levelViewModel.MainViewModel.Notifications);
            UpdateItemPropNote();
        }

        ChangesApplied?.Invoke(this, EventArgs.Empty);
    }
    
    /// <summary>
    /// Repopulates the element coordinate fields from the live
    /// <see cref="JetBlackEngineLib.Data.World.WorldElement.Position"/>. Called
    /// while a gizmo drags so the fields track the element — otherwise
    /// "Apply Changes" would write the stale (pre-drag) values back and revert
    /// the move.
    /// </summary>
    public void RefreshElementFields()
    {
        if (SelectedElement == null) return;
        var el = SelectedElement.WorldElement;
        editor_PosXBox.Text = el.Position.X.ToString(CultureInfo.InvariantCulture);
        editor_PosYBox.Text = el.Position.Y.ToString(CultureInfo.InvariantCulture);
        editor_PosZBox.Text = el.Position.Z.ToString(CultureInfo.InvariantCulture);
        // the rotate gizmo turns it with cos/sin
        editor_UseRotFlagsBox.IsChecked = el.UsesRotFlags;
        editor_CosBox.Text = el.CosAlpha.ToString(CultureInfo.InvariantCulture);
        editor_SinBox.Text = el.SinAlpha.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Repopulates the object position, I6 and facing fields from the live
    /// <c>ObjectData</c> — the object-gizmo counterpart of
    /// <see cref="RefreshElementFields"/>, after a move or a turn.
    /// </summary>
    public void RefreshObjectFields()
    {
        if (SelectedObject?.ObjectData == null) return;
        var d = SelectedObject.ObjectData;
        editor_Obj_Float1Box.Text = d.Floats[0].ToString(CultureInfo.InvariantCulture);
        editor_Obj_Float2Box.Text = d.Floats[1].ToString(CultureInfo.InvariantCulture);
        editor_Obj_Float3Box.Text = d.Floats[2].ToString(CultureInfo.InvariantCulture);
        editor_Obj_I6Box.Text = "0x" + d.I6.ToString("X4");
        ShowFacing(d.I6);
    }
    
    private void ElementSelected(WorldElementTreeViewModel? ele)
    {
        if (ele == null)
        {
            ResetValues();

            editor_ElementGrid.Visibility = Visibility.Collapsed;
            editor_WaterGrid.Visibility = Visibility.Collapsed;
            editor_ObjectGrid.Visibility = Visibility.Collapsed;
            ShowTextureChoices(null);
            UpdateEmptyState();

            return;
        }

        ShowTextureChoices(ele.WorldElement);
        editor_NameText.Text = ele.Label;
        editor_KindText.Text = "Level element";
        editor_UseRotFlagsBox.IsChecked = ele.WorldElement.UsesRotFlags;
        editor_XYZRotFlagsBox.Text = "0x" + ele.WorldElement.XyzRotFlags.ToString("X4");
        editor_CosBox.Text = ele.WorldElement.CosAlpha.ToString(CultureInfo.InvariantCulture);
        editor_SinBox.Text = ele.WorldElement.SinAlpha.ToString(CultureInfo.InvariantCulture);
        editor_PosXBox.Text = ele.WorldElement.Position.X.ToString(CultureInfo.InvariantCulture);
        editor_PosYBox.Text = ele.WorldElement.Position.Y.ToString(CultureInfo.InvariantCulture);
        editor_PosZBox.Text = ele.WorldElement.Position.Z.ToString(CultureInfo.InvariantCulture);

        editor_ElementGrid.Visibility = ele.WorldElement.IsWater ? Visibility.Collapsed : Visibility.Visible;
        editor_WaterGrid.Visibility = ele.WorldElement.IsWater ? Visibility.Visible : Visibility.Collapsed;
        editor_ObjectGrid.Visibility = Visibility.Collapsed;
        UpdateEmptyState();
        ShowWater();
    }

    private void ObjectSelected(VisualObjectData? obj)
    {
        if (obj == null)
        {
            ResetValues();

            editor_ElementGrid.Visibility = Visibility.Collapsed;
            editor_WaterGrid.Visibility = Visibility.Collapsed;
            editor_ObjectGrid.Visibility = Visibility.Collapsed;
            UpdateEmptyState();

            return;
        }
            
        // Ensure there's a value set before reading from it
        obj.ObjectData ??= ObjectData.Empty;

        editor_NameText.Text = string.IsNullOrEmpty(obj.ObjectData.Name) ? "Object" : obj.ObjectData.Name;
        editor_KindText.Text = "Level object";
        editor_Obj_NameBox.Text = obj.ObjectData.Name;
        editor_Obj_I6Box.Text = "0x" + obj.ObjectData.I6.ToString("X4");
        ShowFacing(obj.ObjectData.I6);
        editor_Obj_Float1Box.Text = obj.ObjectData.Floats[0].ToString(CultureInfo.InvariantCulture);
        editor_Obj_Float2Box.Text = obj.ObjectData.Floats[1].ToString(CultureInfo.InvariantCulture);
        editor_Obj_Float3Box.Text = obj.ObjectData.Floats[2].ToString(CultureInfo.InvariantCulture);
        editor_Obj_PropertiesBox.Text = obj.ObjectData.Properties.Count > 0
            ? string.Join("\n", obj.ObjectData.Properties)
            : null;

        editor_ElementGrid.Visibility = Visibility.Collapsed;
        editor_WaterGrid.Visibility = Visibility.Collapsed;
        editor_ObjectGrid.Visibility = Visibility.Visible;
        UpdateEmptyState();
        UpdateItemPropNote();
    }

    private bool GetDouble(string text, out double value)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private bool GetInt(string text, out int value)
    {
        if (int.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private bool GetIntHex(string text, out int value)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        if (int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}