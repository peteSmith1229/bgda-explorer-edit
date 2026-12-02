using System;
using System.Collections.Generic;
using System.Windows.Input;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>A label/value pair on the Overview page.</summary>
public sealed record OverviewFact(string Label, string Value);

/// <summary>
/// A kind of file in the Contents tree (e.g. Animation): how many there are and their size, with the files
/// themselves under it.
/// </summary>
public sealed class OverviewContentGroup : ObservableObject
{
    private bool _isExpanded;

    public OverviewContentGroup(string iconKey, string brushKey, string label, string size, List<OverviewContentFile> files)
    {
        IconKey = iconKey;
        BrushKey = brushKey;
        Label = label;
        Size = size;
        Files = files;
    }

    public string IconKey { get; }
    public string BrushKey { get; }
    public string Label { get; }
    public string Size { get; }
    public List<OverviewContentFile> Files { get; }
    public int Count => Files.Count;

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }
}

/// <summary>
/// A file in the Contents tree. <see cref="Open"/> selects it in the explorer, which opens it as clicking it there
/// would. <see cref="Archive"/> is the archive it is in, on a GOB's page (where files come from several).
/// </summary>
public sealed record OverviewContentFile(string Name, string? Archive, string Size, string IconKey, string BrushKey, Action Open)
{
    public bool HasArchive => Archive != null;
}

/// <summary>A button on the Overview page (e.g. "Export all textures…").</summary>
public sealed record OverviewAction(string Title, string IconKey, ICommand Command, bool IsPrimary = false);

/// <summary>
/// Summary shown when a container (GOB, archive, folder, database) is selected,
/// instead of leaving the previous item's content on screen.
/// </summary>
public sealed class OverviewModel
{
    public OverviewModel(string title, string subtitle, string iconKey, string iconBrushKey)
    {
        Title = title;
        Subtitle = subtitle;
        IconKey = iconKey;
        IconBrushKey = iconBrushKey;
    }

    public string Title { get; }
    public string Subtitle { get; }
    public string IconKey { get; }
    public string IconBrushKey { get; }

    public List<OverviewFact> Facts { get; } = new();
    /// <summary>The Contents tree: the files, grouped by kind.</summary>
    public List<OverviewContentGroup> Contents { get; } = new();

    /// <summary>Entries changed since the last save.</summary>
    public List<string> PendingChanges { get; } = new();

    public List<OverviewAction> Actions { get; } = new();

    /// <summary>Optional hint shown under the facts.</summary>
    public string? Note { get; set; }

    /// <summary>Object-pool and memory budget of a Dark Alliance level (GOB pages only).</summary>
    public LevelBudgetModel? Budget { get; set; }

    public bool HasBudget => Budget != null;

    public bool HasContents => Contents.Count > 0;
    public bool HasPendingChanges => PendingChanges.Count > 0;
    public bool HasActions => Actions.Count > 0;
}
