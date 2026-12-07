using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Equipment;
using JetBlackEngineLib.Data.Text;
using Microsoft.Win32;

namespace WorldExplorer.Views;

/// <summary>
/// The Items tab of Executable Tuning: items, models, shops, glow, Corrosive, Wisdom &amp; Charisma, loot and effects (DataContext: ItemEditorModel).
/// Everything is edited in the model; this only opens GTEXT.LMP, EQUIPMNT.LMP and INVENTRY.LMP, and asks before an added
/// item is removed, glow settings are replaced or the Corrosive patch is taken out.
/// </summary>
public partial class ItemEditorView : UserControl
{
    public ItemEditorView()
    {
        InitializeComponent();
    }

    private ItemEditorModel? Model => DataContext as ItemEditorModel;

    /// <summary>A glow style's halo or core colour box: picks a colour and puts it in that layer's red, green and blue.</summary>
    private void GlowSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: GlowStyleRow row, Tag: string layer } || !row.IsEditable) return;
        var core = layer == "Core";
        var (r, g, b) = row.LayerColour(core);
        var picked = ColorPickerWindow.Pick(Window.GetWindow(this), System.Windows.Media.Color.FromRgb(r, g, b),
            $"Glow Style {row.Index}: {(core ? "Core" : "Halo")} Colour");
        if (picked is { } c) row.SetLayerColour(core, c.R, c.G, c.B);
    }

    /// <summary>Reads GTEXT.LMP into <paramref name="model"/>; says why when it can't (unless <paramref name="quiet"/>).</summary>
    public static bool TryLoadNames(ItemEditorModel model, string path, Window? owner, bool quiet = false)
    {
        try
        {
            model.LoadNames(GameText.Read(File.ReadAllBytes(path)), path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!quiet) Show(owner, $"{path} couldn't be read: {ex.Message}");
            return false;
        }
    }

    /// <summary>Reads the file names in EQUIPMNT.LMP into <paramref name="model"/>.</summary>
    public static bool TryLoadEquipment(ItemEditorModel model, string path, Window? owner, bool quiet = false)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            var lmp = new LmpFile(EngineVersion.DarkAlliance, Path.GetFileName(path), data, 0, data.Length);
            lmp.ReadDirectory();
            var names = lmp.Directory.Keys.ToList();
            if (!names.Any(n => n.EndsWith(".vif", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("It has no models (.vif files).");
            // weapon models (held in a hand) that list no effect points: Flaming or Shock on them crashes the game
            var withoutPoints = names.Where(n => n.EndsWith(".vif", StringComparison.OrdinalIgnoreCase)).Where(n =>
            {
                var entry = lmp.Directory[n];
                var vif = lmp.FileData.AsSpan(entry.StartOffset, entry.Length).ToArray();
                return vif.Length >= 0x30 && HeldModel.Mount(vif) is 0 or 1 or 5 or 6 && !HeldModel.HasEffectPoints(vif);
            }).ToList();
            model.LoadEquipment(names, path, withoutPoints);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or
                                       IndexOutOfRangeException)
        {
            if (!quiet) Show(owner, $"{path} isn't an archive of models: {ex.Message}");
            return false;
        }
    }

    /// <summary>Reads INVENTRY.LMP (the item card's icons) into <paramref name="model"/>, for the acid drop.</summary>
    public static bool TryLoadInventry(ItemEditorModel model, string path, Window? owner, bool quiet = false)
    {
        try
        {
            model.LoadInventry(File.ReadAllBytes(path), path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!quiet) Show(owner, $"{path} can't take the acid drop: {ex.Message}");
            return false;
        }
    }

    private static void Show(Window? owner, string message)
    {
        if (owner != null) MessageBox.Show(owner, message, "Items", MessageBoxButton.OK, MessageBoxImage.Warning);
        else MessageBox.Show(message, "Items", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static bool Ask(Window? owner, string message) =>
        (owner != null
            ? MessageBox.Show(owner, message, "Items", MessageBoxButton.OKCancel, MessageBoxImage.Question)
            : MessageBox.Show(message, "Items", MessageBoxButton.OKCancel, MessageBoxImage.Question)) == MessageBoxResult.OK;

    private void OpenNames_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        var owner = Window.GetWindow(this);
        if (model.TypedNamesNeedSaving && !Ask(owner, "The names you changed haven't been saved. Open another GTEXT.LMP and lose them?")) return;

        var dialog = new OpenFileDialog
        {
            Title = "Open GTEXT.LMP (the game's text, with the item names)",
            Filter = "Game text|GTEXT.LMP|LMP archives|*.lmp|All files|*.*"
        };
        if (model.NamesPath is { } current && Path.GetDirectoryName(current) is { } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(owner) == true) TryLoadNames(model, dialog.FileName, owner);
    }

    private void OpenEquipment_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        var dialog = new OpenFileDialog
        {
            Title = "Open EQUIPMNT.LMP (the models of the items)",
            Filter = "Item models|EQUIPMNT.LMP|LMP archives|*.lmp|All files|*.*"
        };
        var known = model.EquipmentPath ?? model.NamesPath;
        if (known != null && Path.GetDirectoryName(known) is { } folder && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) TryLoadEquipment(model, dialog.FileName, Window.GetWindow(this));
    }

    private void RevertItem_Click(object sender, RoutedEventArgs e) => Model?.SelectedItem?.Revert();

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        if (Model?.AddItem() is { } row) itemGrid.ScrollIntoView(row);
    }

    /// <summary>Removes the selected added item; asks first when items already in the executable (which saves may hold) are affected.</summary>
    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model || model.SelectedItem is not { IsAdded: true } row) return;
        var saved = model.Items.Count(r => r.Index >= row.Index && !r.IsNew);
        if (saved > 0)
        {
            var later = model.Items.Count - 1 - row.Index;
            var message = $"Remove {row.DisplayName} (item {row.Index})? " +
                          (later > 0 ? $"The {later} item{(later == 1 ? "" : "s")} after it move down a place. " : "") +
                          "Saves keep items by their number, so a save that holds " + (later > 0 ? "any of them" : "it") +
                          " won't load " + (later > 0 ? "them" : "it") + " properly with the executable you save.";
            if (!Ask(Window.GetWindow(this), message)) return;
        }

        model.RemoveItem(row);
    }

    // ── the Models tab ──

    private void AddModel_Click(object sender, RoutedEventArgs e)
    {
        if (Model?.AddModel() is not { } row) return;
        modelGrid.ScrollIntoView(row);
        modelGrid.CurrentCell = new DataGridCellInfo(row, modelGrid.Columns[1]);
        modelGrid.Focus();
        modelGrid.BeginEdit();
    }

    private void RemoveModel_Click(object sender, RoutedEventArgs e) => Model?.RemoveModel();

    // ── the Shops tab ──

    private void AddShopExtra_Click(object sender, RoutedEventArgs e)
    {
        if (Model?.AddShopExtra() is not { } row) return;
        shopExtraGrid.ScrollIntoView(row);
        shopExtraGrid.CurrentCell = new DataGridCellInfo(row, shopExtraGrid.Columns[2]);
        shopExtraGrid.Focus();
        shopExtraGrid.BeginEdit();
        // the list is as tall as its rows and the page scrolls: bring the new row onto the page once it is laid out
        Dispatcher.BeginInvoke(() =>
            (shopExtraGrid.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement)?.BringIntoView(),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void RemoveShopExtra_Click(object sender, RoutedEventArgs e) => Model?.RemoveShopExtra();

    // ── the Glow tab ──

    private void UseGlowStyles_Click(object sender, RoutedEventArgs e) => Model?.TurnOnGlowStyles();

    /// <summary>Back to the game's own glow; asks first when rules, styles or item settings would go.</summary>
    private void UseGameGlow_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        if (model.GlowSettingsWouldBeLost &&
            !Ask(Window.GetWindow(this), "Back to the game's own glow? Every item's glow setting goes back to Automatic now, and the " +
                                         "rules and the styles other than style 0 are taken out of the executable when you save."))
            return;
        model.TurnOffGlowStyles();
    }

    private void GlowPresetGame_Click(object sender, RoutedEventArgs e) => ApplyPreset(GlowPreset.Game, "the game's own glow");

    private void GlowPresetTested_Click(object sender, RoutedEventArgs e) => ApplyPreset(GlowPreset.Tested, "the tested set");

    /// <summary>Applies a ready-made set; asks first when it would replace styles, rules or item settings.</summary>
    private void ApplyPreset(GlowPreset preset, string name)
    {
        if (Model is not { } model) return;
        if (model.GlowSettingsWouldBeLost &&
            !Ask(Window.GetWindow(this), $"Replace every glow style, rule and item glow setting with {name}?"))
            return;
        model.ApplyGlowPreset(preset);
    }

    private void AddGlowRule_Click(object sender, RoutedEventArgs e)
    {
        if (Model?.AddGlowRule() is { } row) glowRuleGrid.ScrollIntoView(row);
    }

    private void RemoveGlowRule_Click(object sender, RoutedEventArgs e)
    {
        if (Model is { SelectedGlowRule: { } rule } model) model.RemoveGlowRule(rule);
    }

    private void MoveGlowRuleUp_Click(object sender, RoutedEventArgs e)
    {
        if (Model is { SelectedGlowRule: { } rule } model) model.MoveGlowRule(rule, -1);
    }

    private void MoveGlowRuleDown_Click(object sender, RoutedEventArgs e)
    {
        if (Model is { SelectedGlowRule: { } rule } model) model.MoveGlowRule(rule, +1);
    }

    private void SetGroupGlow_Click(object sender, RoutedEventArgs e) => Model?.ApplyGroupGlow();

    // ── the Corrosive page ──

    private void UseCorrosive_Click(object sender, RoutedEventArgs e) => Model?.TurnOnCorrosive();

    /// <summary>Takes the Corrosive patch out when the executable is saved; asks first, as levels and scripts may name the modifiers.</summary>
    private void RemoveCorrosive_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { CanTurnOffCorrosive: true } model) return;
        if (model.CorrosiveState is not JetBlackEngineLib.Data.Executable.CorrosiveState.Off &&
            !Ask(Window.GetWindow(this), "Take the Corrosive patch out when you save, with its names in GTEXT.LMP and the acid drop in " +
                                         "INVENTRY.LMP? Item text in levels and scripts that says acid or acidburst would then make plain weapons."))
            return;
        model.TurnOffCorrosive();
    }

    private void CorrosiveDefaults_Click(object sender, RoutedEventArgs e) => Model?.CorrosiveDefaults();

    // ── the Wisdom & Charisma page ──

    private void UseWisdomCharisma_Click(object sender, RoutedEventArgs e) => Model?.TurnOnWisdomCharisma();

    /// <summary>Takes the Wisdom &amp; Charisma patch out when the executable is saved; asks first, as levels and scripts may name the modifiers.</summary>
    private void RemoveWisdomCharisma_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { CanTurnOffWisdomCharisma: true } model) return;
        if (model.WisdomCharismaState == JetBlackEngineLib.Data.Executable.WisdomCharismaState.On &&
            !Ask(Window.GetWindow(this), "Take the Wisdom & Charisma patch out when you save, with its names in GTEXT.LMP? Item text in " +
                                         "levels and scripts that says wisdom or charisma would then make items without them."))
            return;
        model.TurnOffWisdomCharisma();
    }

    private void OpenInventry_Click(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        var dialog = new OpenFileDialog
        {
            Title = "Open INVENTRY.LMP (the inventory's pictures and the item card's icons)",
            Filter = "Inventory pictures|INVENTRY.LMP|LMP archives|*.lmp|All files|*.*"
        };
        var known = model.InventryPath ?? model.NamesPath ?? model.EquipmentPath;
        if (known != null && Path.GetDirectoryName(known) is { } folder && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) TryLoadInventry(model, dialog.FileName, Window.GetWindow(this));
    }

    private void AddAcidGlow_Click(object sender, RoutedEventArgs e) => Model?.AddAcidGlow();

    /// <summary>
    /// A grid inside the page's ScrollViewer, or the Glow page's sideways scroller round the styles, would swallow
    /// the mouse wheel with its own scroll viewer, so the wheel is handed on to the page.
    /// </summary>
    private void Grid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not FrameworkElement { Parent: UIElement parent }) return;
        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        });
    }
}
