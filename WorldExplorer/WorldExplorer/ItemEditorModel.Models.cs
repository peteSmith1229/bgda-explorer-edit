// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/ItemEditorModel.Models.cs
//
// Adding models on the Items page's Models tab (BgdaExecutable.ModelTable.cs). The game's model table has no room for
// more, so the first model added moves it into the end of the room after the item table (three-player executables
// only), which leaves added items less room. A new model names a .vif and a .tex in EQUIPMNT.LMP; an item then uses it as
// its pickup model (the shop, inventory and ground picture) or held model. The last added model can be taken out when no
// item uses it.
// ═══════════════════════════════════════════════════════════════════════════════
using System.Linq;
using JetBlackEngineLib.Data.Executable;

namespace WorldExplorer;

public partial class ItemEditorModel
{
    private int _removedModels;
    private ItemModelRow? _selectedModel;

    /// <summary>The model the Models tab has selected.</summary>
    public ItemModelRow? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (SetProperty(ref _selectedModel, value)) OnPropertyChanged(nameof(CanRemoveModel));
        }
    }

    /// <summary>The models listed but not yet in the executable.</summary>
    internal System.Collections.Generic.IEnumerable<ItemModelRow> AddedModelRows => Models.Where(m => m.IsNew);

    /// <summary>Why no model can be added, or null.</summary>
    public string? AddModelProblem
    {
        get
        {
            if (!IsSupported) return ItemsProblem;
            return _exe.GetModelTableState() switch
            {
                ModelTableState.Unknown => "The instructions that point at the model table aren't the game's, so it can't take more models.",
                ModelTableState.Stock => _exe.ModelTableMoveProblem() is { } move
                    ? move
                    : RoomLeftWithTableMoved() < 0
                        ? "The added items leave no room for the model table at the end of the room after the item table: remove some or shorten their names."
                        : null,
                _ => null
            };
        }
    }

    private int RoomLeftWithTableMoved() =>
        BgdaExecutable.MovedModelTableVa - BgdaExecutable.AddedItemsVa - BgdaExecutable.AddedItemsSize(Items.Where(r => r.IsAdded).Select(r => r.Name.Trim()));

    public bool CanAddModel => AddModelProblem == null && Models.Count < BgdaExecutable.MovedModelCapacity - 1;

    /// <summary>The last model, added (by this tab or earlier) and shown by no item.</summary>
    public bool CanRemoveModel =>
        SelectedModel is { } row && ReferenceEquals(row, Models.LastOrDefault()) && row.Index >= BgdaExecutable.StockModelCount &&
        !NamesUsingModel(row.Index).Any();

    /// <summary>The models, and what adding one does.</summary>
    public string ModelsNote
    {
        get
        {
            var added = Models.Count - BgdaExecutable.StockModelCount;
            var head = added > 0 ? $"The game's {BgdaExecutable.StockModelCount} models and {added} added. " : $"The game's {BgdaExecutable.StockModelCount} models. ";
            if (AddModelProblem is { } problem) return head + problem;
            return _exe.GetModelTableState() == ModelTableState.Moved || AddedModelRows.Any()
                ? head + $"The model table is in the end of the room after the item table: room for {BgdaExecutable.MovedModelCapacity - 1 - Models.Count} more models, " +
                         $"and added items have {BgdaExecutable.MovedModelTableVa - BgdaExecutable.AddedItemsVa:N0} bytes."
                : head + "Add model moves the model table into the end of the room after the item table (the game's place has no room), " +
                         $"with room for {BgdaExecutable.MovedModelCapacity - 1 - BgdaExecutable.StockModelCount} more; added items then have " +
                         $"{BgdaExecutable.MovedModelTableVa - BgdaExecutable.AddedItemsVa:N0} of the room's {BgdaExecutable.AddedItemsEndVa - BgdaExecutable.AddedItemsVa:N0} bytes. " +
                         "The game keeps EQUIPMNT.LMP in memory, so every model added there takes memory in every level.";
        }
    }

    /// <summary>Adds a model row after the last (its files are typed in; they must be in EQUIPMNT.LMP). Returns it, or null.</summary>
    public ItemModelRow? AddModel()
    {
        if (!CanAddModel) return null;
        var row = new ItemModelRow(this, new GameItemModel { Index = Models.Count, Vif = "", Tex = "" }, isNew: true);
        Models.Add(row);
        SelectedModel = row;
        ModelsEdited();
        return row;
    }

    /// <summary>Takes out the last added model (one added on this tab, or one saved before that no item uses).</summary>
    public void RemoveModel()
    {
        if (!CanRemoveModel || SelectedModel is not { } row) return;
        if (!row.IsNew) _removedModels++;
        Models.Remove(row);
        SelectedModel = Models.LastOrDefault();
        ModelsEdited();
    }

    /// <summary>Why a new model's files can't be used, or null.</summary>
    internal string? CheckNewModel(string vif, string tex) => BgdaExecutable.CheckModelFileNames(vif, tex);

    private void ModelsEdited()
    {
        Forget();
        foreach (var m in Models) m.Refresh();
        foreach (var row in Items) row.RefreshDerived();
        OnPropertyChanged(nameof(ModelsNote));
        OnPropertyChanged(nameof(CanAddModel));
        OnPropertyChanged(nameof(CanRemoveModel));
        RefreshRoom();
    }

    /// <summary>The model edits: new models' files, and how many saved added models to take out.</summary>
    private void BuildModelEdits(ItemEdits edits)
    {
        if (_removedModels > 0 && AddedModelRows.Any())
            throw new System.ArgumentException("Save after taking a model out before adding another.");
        foreach (var row in AddedModelRows)
        {
            if (row.Problem is { } problem) throw new System.ArgumentException($"Model {row.Index}: {problem}");
            edits.AddedModels.Add((row.Vif.Trim(), row.Tex.Trim()));
        }

        edits.RemoveAddedModels = _removedModels;
    }
}
