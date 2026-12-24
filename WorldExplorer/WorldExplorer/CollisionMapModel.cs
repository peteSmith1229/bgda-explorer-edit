using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>What the collision map needs from the level it shows (the Level view's <see cref="LevelViewModel"/>).</summary>
public interface ICollisionLevel
{
    /// <summary>The level's .world entry, for the window title; null when no level is open.</summary>
    string? LevelName { get; }

    /// <summary>True when the level's edits can be saved (not a preview).</summary>
    bool IsEditable { get; }

    /// <summary>The .world as it will be saved, collision edits in; null when there is none.</summary>
    byte[]? CollisionWorld { get; }

    /// <summary>The same before the collision edits (where an edited piece still has its stock patch).</summary>
    byte[]? CollisionBaseWorld { get; }

    /// <summary>The level's collision edits, or null where they can't be made (other games, previews).</summary>
    BgdaCollisionEdits? CollisionEdits { get; }

    /// <summary>What the last save of the edits into the .world did.</summary>
    BgdaCollisionEdits.Report? CollisionReport { get; }

    /// <summary>The level's objects, for the start points, exits and markers.</summary>
    IReadOnlyList<ObjectData> LevelObjects { get; }

    /// <summary>Called before <see cref="CollisionEdits"/> changes: an undo step.</summary>
    void BeginCollisionEdit();

    /// <summary>Called after it changed: the edits are written into the .world, to be saved with the GOB.</summary>
    void EndCollisionEdit();

    /// <summary>Replaces all the level's collision edits (an undo step of its own).</summary>
    void ReplaceCollisionEdits(BgdaCollisionEdits edits);

    /// <summary>The version of the game the level is for: its disc has the archives the GOB lacks.</summary>
    BgdaVersion GameVersion { get; }

    /// <summary>The archives in the level's GOB (an object whose archive isn't among them loads it from the disc).</summary>
    IReadOnlyCollection<string> LevelArchives { get; }

    /// <summary>Adds objects to the level: one undo step, saved with the GOB.</summary>
    void AddObjects(IReadOnlyList<ObjectData> objects);

    /// <summary>What the level check looks at (the level's archive, text, GOB and levels), with <paramref name="reach"/>.</summary>
    BgdaLevelCheckInput? MakeCheckInput(BgdaCollisionReach? reach);
}

/// <summary>
/// The collision map (Dark Alliance): the level's collision seen from above, coloured by floor height, with where the
/// heroes can walk from their start points and the places they can fall into but not climb out of. Cells picked on
/// the map can be raised, lowered, set or flattened, or made to block (or stop blocking) heroes and monsters; each
/// change is one undo step of the level and is saved with the GOB.
/// </summary>
public sealed class CollisionMapModel : ObservableObject
{
    /// <summary>Stuck areas smaller than this many cells (16 square units each) aren't listed.</summary>
    public const int SmallestArea = 6;

    private readonly ICollisionLevel _level;
    private BgdaCollisionMap? _map;
    private BgdaCollisionReach? _reach;
    private bool[] _selected = Array.Empty<bool>();
    private int _selectedCount;
    private bool _showReach = true;
    private bool _doorsOpen = true;
    private bool _showObjects = true;
    private int _step = 4;
    private int _height;
    private string _hoverText = "";
    private string _hoverDetail = "";
    private string _status = "";
    private int _pictureVersion;
    private int _hoverX = -1, _hoverY = -1;
    private (int Low, int High) _typical = (0, 1);
    private short[] _nearFloor = Array.Empty<short>();
    private MonsterChoice? _monster;
    private int _monsterCount = 6;
    private string _monsterProperties = "";
    private string _monsterCallName = "";
    private bool _inPickedCells;
    private bool _keepFromStarts = true;
    private string _monsterStatus = "";
    private string _checkSummary = "";

    public CollisionMapModel(ICollisionLevel level)
    {
        _level = level;
        RaiseCommand = new RelayCommand(() => Change(BgdaCollisionChange.Raise, Step), CanChange);
        LowerCommand = new RelayCommand(() => Change(BgdaCollisionChange.Lower, Step), CanChange);
        SetCommand = new RelayCommand(() => Change(BgdaCollisionChange.SetTo, Height), CanChange);
        FlattenCommand = new RelayCommand(Flatten, CanChange);
        BlockCommand = new RelayCommand(() => Change(BgdaCollisionChange.Block, 0), CanChange);
        UnblockCommand = new RelayCommand(() => Change(BgdaCollisionChange.Unblock, 0), CanChange);
        ClearSelectionCommand = new RelayCommand(ClearSelection, () => _selectedCount > 0);
        RemoveAllCommand = new RelayCommand(RemoveAll, () => CanEdit && _level.CollisionEdits is { Any: true });
        RefreshCommand = new RelayCommand(Refresh);
        CheckCommand = new RelayCommand(Check, () => _level.LevelName != null);
        AddMonstersCommand = new RelayCommand(AddMonsters, () => CanEdit && _monster != null && _reach is { StartsUsed: > 0 });
        Monsters = BgdaObjectClasses.All.Where(c => c.Kind == BgdaObjectKind.Monster && c.Archive != null)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Select(c => new MonsterChoice(c)).ToList();
        _monster = Monsters.FirstOrDefault(m => m.Class.Name == "Lizardman") ?? Monsters.FirstOrDefault();
        Refresh();
    }

    // ── What is shown ────────────────────────────────────────────────────────────────────────────

    public BgdaCollisionMap? Map => _map;
    public BgdaCollisionReach? Reach => _reach;
    public bool HasMap => _map != null;

    /// <summary>Why there's no map, when there isn't one.</summary>
    public string? NoMapText { get; private set; }

    /// <summary>The picture: <see cref="PictureWidth"/> × <see cref="PictureHeight"/> BGRA pixels, north up.</summary>
    public byte[] Pixels { get; private set; } = Array.Empty<byte>();

    public int PictureWidth => _map?.Width ?? 0;
    public int PictureHeight => _map?.Height ?? 0;

    /// <summary>Goes up each time <see cref="Pixels"/> changes.</summary>
    public int PictureVersion
    {
        get => _pictureVersion;
        private set => SetProperty(ref _pictureVersion, value);
    }

    /// <summary>The start points, exits and other objects, in picture pixels.</summary>
    public IReadOnlyList<CollisionMarker> Markers { get; private set; } = Array.Empty<CollisionMarker>();

    public ObservableCollection<CollisionAreaItem> Areas { get; } = new();

    /// <summary>True when the heroes' reach is known and there is no place they can't get out of.</summary>
    public bool HasNoAreas => _reach is { StartsUsed: > 0 } && Areas.Count == 0;

    public string Title => _level.LevelName is { } name ? $"Collision — {name}" : "Collision";

    /// <summary>One line on where the heroes can go.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>One line on the collision edits saved into the level.</summary>
    public string EditsSummary { get; private set; } = "";

    /// <summary>The floor heights the colours run between.</summary>
    public string LegendText => $"{_typical.Low}  ·  {(_typical.Low + _typical.High) / 2}  ·  {_typical.High}";

    /// <summary>Colour by where the heroes can go; otherwise by floor height.</summary>
    public bool ShowReach
    {
        get => _showReach;
        set
        {
            if (!SetProperty(ref _showReach, value)) return;
            OnPropertyChanged(nameof(ShowHeights));
            Render();
        }
    }

    /// <summary>Colour by floor height (the other way round from <see cref="ShowReach"/>).</summary>
    public bool ShowHeights
    {
        get => !_showReach;
        set => ShowReach = !value;
    }

    /// <summary>Doors left out of the map, as when they are open (they are the game's to move).</summary>
    public bool DoorsOpen
    {
        get => _doorsOpen;
        set
        {
            if (SetProperty(ref _doorsOpen, value)) Refresh();
        }
    }

    public bool ShowObjects
    {
        get => _showObjects;
        set
        {
            if (SetProperty(ref _showObjects, value)) MakeMarkers();
        }
    }

    public bool CanEdit => _map != null && _level.IsEditable && _level.CollisionEdits != null;

    // ── Hover ────────────────────────────────────────────────────────────────────────────────────

    public string HoverText
    {
        get => _hoverText;
        private set => SetProperty(ref _hoverText, value);
    }

    public string HoverDetail
    {
        get => _hoverDetail;
        private set => SetProperty(ref _hoverDetail, value);
    }

    /// <summary>The mouse is over picture pixel (px, py); (-1, -1) when it left the picture.</summary>
    public void Hover(int px, int py)
    {
        if (_map == null || px < 0 || py < 0 || px >= _map.Width || py >= _map.Height)
        {
            _hoverX = _hoverY = -1;
            HoverText = _selectedCount > 0 ? SelectionText() : "Drag to pick cells · Shift+drag adds · Alt+click takes a height";
            HoverDetail = "";
            return;
        }

        _hoverX = px;
        _hoverY = py;
        var gx = px;
        var gy = _map.Height - 1 - py;
        var i = _map.IndexOf(gx, gy);
        var (x, y) = _map.CentreOf(gx, gy);
        var h = _map.Heights[i];
        var floor = h == BgdaCollisionMap.Outside ? "no collision"
            : h == BgdaCollisionMap.Hole ? "no floor (a hole)"
            : $"floor {h}";
        var where = _reach == null ? "" : _reach.State[i] switch
        {
            BgdaCollisionReach.Reachable => " · the heroes can get here",
            BgdaCollisionReach.Stuck => " · the heroes can fall in here but not get out",
            BgdaCollisionReach.Unreached => " · out of the heroes' reach",
            _ when h > BgdaCollisionMap.Hole => " · too close to a wall or a drop to stand",
            _ => "",
        };
        HoverText = $"x {x:0}, y {y:0} · {floor}{where}";

        var hits = _map.HitsAt(gx, gy);
        var parts = new List<string>();
        if (_map.Blocks(i)) parts.Add("blocks heroes and monsters");
        else if (_map.BlocksMonstersOnly(i)) parts.Add("blocks monsters, not heroes");
        if (hits.FirstOrDefault(t => t.IsTop) is { IsTop: true } top)
        {
            var shared = _map.SharedBy(top.Record);
            parts.Add(shared > 1
                ? $"collision record {top.Record}, a shape {shared} pieces share (a change here is only for this one)"
                : $"collision record {top.Record}");
        }

        if (hits.Count > 1) parts.Add($"{hits.Count} records overlap here");
        HoverDetail = string.Join(" · ", parts);
    }

    /// <summary>Alt+click: the height box takes the floor under the mouse.</summary>
    public void PickHeight(int px, int py)
    {
        if (_map == null || px < 0 || py < 0 || px >= _map.Width || py >= _map.Height) return;
        var h = _map.Heights[_map.IndexOf(px, _map.Height - 1 - py)];
        if (h > BgdaCollisionMap.Hole) Height = h;
    }

    // ── Selection ────────────────────────────────────────────────────────────────────────────────

    public int SelectedCount => _selectedCount;

    public bool IsSelected(int gx, int gy) => _map != null && _map.Contains(gx, gy) && _selected[_map.IndexOf(gx, gy)];

    /// <summary>Picks the cells in a rectangle of picture pixels (corners included), adding to the pick or not.</summary>
    public void SelectRectangle(int px0, int py0, int px1, int py1, bool add)
    {
        if (_map == null) return;
        if (!add) Array.Clear(_selected);
        int x0 = Math.Max(0, Math.Min(px0, px1)), x1 = Math.Min(_map.Width - 1, Math.Max(px0, px1));
        int y0 = Math.Max(0, Math.Min(py0, py1)), y1 = Math.Min(_map.Height - 1, Math.Max(py0, py1));
        for (var py = y0; py <= y1; py++)
        for (var px = x0; px <= x1; px++)
            _selected[_map.IndexOf(px, _map.Height - 1 - py)] = true;
        SelectionChanged();
    }

    /// <summary>Picks a stuck area's cells and the low floor round them.</summary>
    public void SelectArea(CollisionAreaItem item, bool add = false)
    {
        if (_map == null || _reach == null) return;
        if (!add) Array.Clear(_selected);
        foreach (var i in AreaCells(item)) _selected[i] = true;
        SelectionChanged();
    }

    public void ClearSelection()
    {
        Array.Clear(_selected);
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        _selectedCount = _selected.Count(s => s);
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        CommandManager.InvalidateRequerySuggested();
        Render();
        if (_hoverX < 0) Hover(-1, -1);
        OnPropertyChanged(nameof(SelectionSummary));
    }

    public bool HasSelection => _selectedCount > 0;

    public string SelectionSummary => _selectedCount == 0 ? "Nothing picked: drag on the map" : SelectionText();

    private string SelectionText()
    {
        if (_map == null || _selectedCount == 0) return "";
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        var heights = new Dictionary<int, int>();
        for (var i = 0; i < _selected.Length; i++)
        {
            if (!_selected[i]) continue;
            int x = i % _map.Width, y = i / _map.Width;
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
            var h = _map.Heights[i];
            if (h > BgdaCollisionMap.Hole) heights[h] = heights.GetValueOrDefault(h) + 1;
        }

        var size = $"{(maxX - minX + 1) * BgdaWorldCollision.PatchUnits} × {(maxY - minY + 1) * BgdaWorldCollision.PatchUnits} units";
        var cells = Plural.Of(_selectedCount, "cell");
        if (heights.Count == 0) return $"Picked {cells} ({size}), no floor";
        var common = heights.OrderByDescending(k => k.Value).ThenBy(k => k.Key).First().Key;
        var range = heights.Count == 1 ? $"floor {common}" : $"floor {heights.Keys.Min()} to {heights.Keys.Max()}, mostly {common}";
        return $"Picked {cells} ({size}) · {range}";
    }

    // ── Changes ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>Units to raise or lower by.</summary>
    public int Step
    {
        get => _step;
        set => SetProperty(ref _step, Math.Clamp(value, 1, 1000));
    }

    /// <summary>The world height Set gives the picked cells.</summary>
    public int Height
    {
        get => _height;
        set => SetProperty(ref _height, Math.Clamp(value, -2000, 4000));
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public ICommand RaiseCommand { get; }
    public ICommand LowerCommand { get; }
    public ICommand SetCommand { get; }
    public ICommand FlattenCommand { get; }
    public ICommand BlockCommand { get; }
    public ICommand UnblockCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand RemoveAllCommand { get; }
    public ICommand RefreshCommand { get; }

    private bool CanChange() => CanEdit && _selectedCount > 0;

    /// <summary>Flatten: every picked cell to the floor height most of them have.</summary>
    private void Flatten()
    {
        if (_map == null) return;
        var heights = new Dictionary<int, int>();
        for (var i = 0; i < _selected.Length; i++)
        {
            if (!_selected[i] || _map.Heights[i] <= BgdaCollisionMap.Hole) continue;
            heights[_map.Heights[i]] = heights.GetValueOrDefault(_map.Heights[i]) + 1;
        }

        if (heights.Count == 0)
        {
            Status = "The picked cells have no floor to flatten.";
            return;
        }

        Change(BgdaCollisionChange.SetTo, heights.OrderByDescending(k => k.Value).ThenBy(k => k.Key).First().Key);
    }

    /// <summary>Makes a change to the picked cells: one undo step, saved into the level.</summary>
    public void Change(BgdaCollisionChange change, int amount) =>
        Change(change, amount, Enumerable.Range(0, _selected.Length).Where(i => _selected[i]).ToList());

    /// <summary>Fills a stuck area up to the floor round it: one undo step.</summary>
    public void Fill(CollisionAreaItem item)
    {
        if (_map == null || _reach == null) return;
        Change(BgdaCollisionChange.RaiseTo, item.Area.Rim, AreaCells(item).ToList(), $"Filled the pit up to {item.Area.Rim}");
    }

    private void Change(BgdaCollisionChange change, int amount, List<int> cells, string? what = null)
    {
        if (!CanEdit || _map == null || _level.CollisionEdits == null || cells.Count == 0) return;

        // Worked out on a copy first, so a change that does nothing makes no undo step.
        var trial = _level.CollisionEdits.Clone();
        var done = trial.Change(_map, cells, change, amount);
        if (done == 0)
        {
            Status = change switch
            {
                BgdaCollisionChange.Block => "Those cells block already.",
                BgdaCollisionChange.Unblock => "None of those cells blocks by its flags.",
                BgdaCollisionChange.RaiseTo => "The floor there is that high already.",
                _ => "Nothing to change there.",
            };
            return;
        }

        _level.BeginCollisionEdit();
        _level.CollisionEdits.Change(_map, cells, change, amount);
        _level.EndCollisionEdit();
        Refresh();

        what ??= change switch
        {
            BgdaCollisionChange.Raise => $"Raised the floor by {amount}",
            BgdaCollisionChange.Lower => $"Lowered the floor by {amount}",
            BgdaCollisionChange.SetTo => $"Set the floor to {amount}",
            BgdaCollisionChange.RaiseTo => $"Raised the floor to {amount}",
            BgdaCollisionChange.Block => "Made the cells block heroes and monsters",
            _ => "Made the cells stop blocking",
        };
        Status = $"{what} in {Plural.Of(done, "cell")}. Undo with Ctrl+Z; save the GOB (Ctrl+S) to keep it.";
    }

    private void RemoveAll()
    {
        if (!CanEdit) return;
        _level.ReplaceCollisionEdits(new BgdaCollisionEdits());
        Refresh();
        Status = "Removed every collision change in this level.";
    }

    private IEnumerable<int> AreaCells(CollisionAreaItem item) =>
        _map == null || _reach == null
            ? Enumerable.Empty<int>()
            : BgdaCollisionReach.Dilate(_map, _reach.CellsOf(item.Area), BgdaCollisionReach.BodyCells)
                .Where(i => _map.Heights[i] > BgdaCollisionMap.Outside);

    // ── Adding monsters ──────────────────────────────────────────────────────────────────────────

    /// <summary>The game's monster classes (with a model of their own), by name.</summary>
    public IReadOnlyList<MonsterChoice> Monsters { get; }

    public MonsterChoice? SelectedMonster
    {
        get => _monster;
        set
        {
            if (!SetProperty(ref _monster, value)) return;
            OnPropertyChanged(nameof(MonsterInfo));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public int MonsterCount
    {
        get => _monsterCount;
        set => SetProperty(ref _monsterCount, Math.Clamp(value, 1, 200));
    }

    /// <summary>Properties every one of them gets, as name=value separated by spaces or commas (type=1).</summary>
    public string MonsterProperties
    {
        get => _monsterProperties;
        set => SetProperty(ref _monsterProperties, value ?? "");
    }

    /// <summary>A callName for all of them (for a kill counter), or empty.</summary>
    public string MonsterCallName
    {
        get => _monsterCallName;
        set => SetProperty(ref _monsterCallName, (value ?? "").Trim());
    }

    /// <summary>Put them in the picked cells; otherwise spread them over the level in groups.</summary>
    public bool InPickedCells
    {
        get => _inPickedCells;
        set
        {
            if (!SetProperty(ref _inPickedCells, value)) return;
            OnPropertyChanged(nameof(SpreadOverLevel));
        }
    }

    public bool SpreadOverLevel
    {
        get => !_inPickedCells;
        set => InPickedCells = !value;
    }

    /// <summary>Keep them 280 units from the heroes' start points.</summary>
    public bool KeepFromStarts
    {
        get => _keepFromStarts;
        set => SetProperty(ref _keepFromStarts, value);
    }

    /// <summary>Where the chosen monster's model comes from, and the slot it takes.</summary>
    public string MonsterInfo
    {
        get
        {
            if (_monster == null) return "";
            var c = _monster.Class;
            var where = ArchiveWhere(c.Archive!) switch
            {
                ArchivePlace.InGob => $"{c.Archive}, which this GOB holds",
                ArchivePlace.Disc => $"{c.Archive}, loaded from the disc when the level starts " +
                                     $"({BgdaDisc.Archives(_level.GameVersion)[c.Archive!] / 1024:N0} KB of the level's memory)",
                _ => $"{c.Archive}, which isn't in this GOB or on the game disc: add it to the GOB first",
            };
            return $"Its model comes from {where}. Each takes a {c.Size}-byte object slot.";
        }
    }

    public ICommand AddMonstersCommand { get; }

    /// <summary>What the last Add monsters did.</summary>
    public string MonsterStatus
    {
        get => _monsterStatus;
        private set => SetProperty(ref _monsterStatus, value);
    }

    private enum ArchivePlace
    {
        InGob,
        Disc,
        Missing,
    }

    private ArchivePlace ArchiveWhere(string archive) =>
        _level.LevelArchives.Any(a => a.Equals(archive, StringComparison.OrdinalIgnoreCase)) ? ArchivePlace.InGob
        : BgdaDisc.Archives(_level.GameVersion).ContainsKey(archive) ? ArchivePlace.Disc
        : ArchivePlace.Missing;

    /// <summary>The properties typed for the monsters, each checked; null and a reason when one can't be written.</summary>
    private List<string>? MonsterPropertyList(out string? problem)
    {
        problem = null;
        var list = MonsterProperties.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (MonsterCallName.Length > 0)
        {
            if (MonsterCallName.Any(ch => ch <= ' ' || ch > '~'))
            {
                problem = "A callName is plain letters and digits, without spaces.";
                return null;
            }

            list.RemoveAll(p => p.StartsWith("callName=", StringComparison.Ordinal));
            list.Add("callName=" + MonsterCallName);
        }

        foreach (var property in list)
        {
            if (LevelObjects.CheckProperty(property) is { } why)
            {
                problem = why;
                return null;
            }
        }

        return list;
    }

    /// <summary>Adds the monsters: placed on floor the heroes can reach, one undo step.</summary>
    public void AddMonsters()
    {
        if (!CanEdit || _map == null || _reach == null || _monster == null) return;
        var c = _monster.Class;
        if (ArchiveWhere(c.Archive!) == ArchivePlace.Missing)
        {
            MonsterStatus = $"{c.Name}'s model comes from {c.Archive}, which isn't in this GOB or on the game disc: add it to the GOB " +
                     "first (right-click the GOB, Add Archive…).";
            return;
        }

        var properties = MonsterPropertyList(out var problem);
        if (properties == null)
        {
            MonsterStatus = problem!;
            return;
        }

        if (_inPickedCells && _selectedCount == 0)
        {
            MonsterStatus = "Pick the cells to put them in first (drag on the map), or spread them over the level.";
            return;
        }

        var starts = StartsOf(_level.LevelObjects).ToList();
        var result = BgdaHorde.Place(_reach, new BgdaHorde.Request
        {
            Count = MonsterCount,
            Cells = _inPickedCells ? Enumerable.Range(0, _selected.Length).Where(i => _selected[i]).ToList() : null,
            Avoid = _keepFromStarts ? starts : Array.Empty<(double, double)>(),
            Seed = Environment.TickCount,
        });
        if (result.Spots.Count == 0)
        {
            MonsterStatus = $"No room for them: {result.Shortfall}.";
            return;
        }

        var objects = result.Spots
            .Select(s => LevelObjects.Create(c.Name, s.X, s.Y, s.Z, s.Facing, properties)).ToList();
        _level.AddObjects(objects);
        MakeMarkers();

        var names = _level.LevelObjects.Select(o => o.Name).ToList();
        var slots = BgdaLevelBudget.CountSlots(names, BgdaGameMemory.Of(_level.GameVersion).Players);
        var callNames = _level.LevelObjects.Count(o => o.GetProperty("callName") != null);
        var text = $"Added {objects.Count} × {c.Name}" +
                   (_inPickedCells ? " in the picked cells" : $" in {Plural.Of(result.Groups, "group")}") +
                   (result.Shortfall != null ? $" (not {MonsterCount}: {result.Shortfall})" : "") + ". " +
                   $"The level now uses {slots.Medium:N0} of its {BgdaLevelBudget.PoolSlots[1]:N0} monster slots" +
                   (slots.NotCreated > 0 ? $", and {Plural.Of(slots.NotCreated, "object")} won't be made: remove some" : "") + ".";
        if (MonsterCallName.Length > 0)
        {
            text += $" Count them with the Kill counter template in the level script's Code view (callName {MonsterCallName}).";
            if (callNames > MaxCallNames)
                text += $" The level now has {callNames} objects with a callName, more than the {MaxCallNames} the game keeps: " +
                        "the ones after that can't be found by name.";
        }

        if (ArchiveWhere(c.Archive!) == ArchivePlace.Disc)
            text += $" {c.Archive} is loaded from the disc; the GOB's Overview shows whether the level has memory for it.";
        MonsterStatus = text + " Undo with Ctrl+Z.";
    }

    /// <summary>The objects with a callName the game keeps a table of (ScriptTemplates' kill counter says so too).</summary>
    public const int MaxCallNames = 64;

    // ── Checking the level ───────────────────────────────────────────────────────────────────────

    public ICommand CheckCommand { get; }

    /// <summary>What the last check found, problems first.</summary>
    public ObservableCollection<LevelIssueItem> Issues { get; } = new();

    /// <summary>One line on the last check ("" before the first).</summary>
    public string CheckSummary
    {
        get => _checkSummary;
        private set => SetProperty(ref _checkSummary, value);
    }

    /// <summary>
    /// Checks the level (BgdaLevelCheck): what objects, dialogue and the level script name that the level doesn't
    /// have, archives, callNames, and where the heroes can't go.
    /// </summary>
    public void Check()
    {
        Issues.Clear();
        var input = _level.MakeCheckInput(_reach is { StartsUsed: > 0 } ? _reach : null);
        if (input == null)
        {
            CheckSummary = "Open a level of Baldur's Gate: Dark Alliance to check it.";
            return;
        }

        var found = BgdaLevelCheck.Run(input);
        foreach (var issue in found) Issues.Add(new LevelIssueItem(issue));
        int problems = found.Count(i => i.Kind == BgdaLevelIssueKind.Problem),
            warnings = found.Count(i => i.Kind == BgdaLevelIssueKind.Warning),
            notes = found.Count(i => i.Kind == BgdaLevelIssueKind.Note);
        var skipped = new List<string>();
        if (input.TextExists == null) skipped.Add("text keys (the level's text couldn't be read)");
        if (input.Levels == null) skipped.Add("level names (the game's data folder wasn't found)");
        CheckSummary = (found.Count == 0
                           ? "Nothing found."
                           : $"{Plural.Of(problems, "problem")}, {Plural.Of(warnings, "warning")}, {Plural.Of(notes, "note")}.") +
                       (skipped.Count > 0 ? $" Not checked: {string.Join("; ", skipped)}." : "");
    }

    // ── Building ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Makes the map again from the level as it is now (after an edit, an undo, another level).</summary>
    public void Refresh()
    {
        var world = _level.CollisionWorld;
        var oldMap = _map;
        _map = world == null ? null : BgdaCollisionMap.Build(world, _level.CollisionBaseWorld, _doorsOpen, DoorsOf(_level.LevelObjects));
        NoMapText = world == null ? "Open a level (.world) of Baldur's Gate: Dark Alliance to see its collision."
            : _map == null ? "This level has no collision map." : null;

        if (_map == null || oldMap == null || oldMap.Width != _map.Width || oldMap.Height != _map.Height ||
            oldMap.OriginX != _map.OriginX || oldMap.OriginY != _map.OriginY)
        {
            _selected = new bool[_map == null ? 0 : _map.Width * _map.Height];
            _selectedCount = 0;
        }

        if (_map != null)
        {
            var objects = _level.LevelObjects;
            _reach = BgdaCollisionReach.Compute(_map, StartsOf(objects), ExitsOf(objects), SmallestArea);
            _typical = _map.TypicalHeights();
            _nearFloor = NearFloor(_map, _reach.Stand, 4);
            Pixels = new byte[_map.Width * _map.Height * 4];
        }
        else
        {
            _reach = null;
            _nearFloor = Array.Empty<short>();
            Pixels = Array.Empty<byte>();
        }

        Areas.Clear();
        if (_reach != null)
        {
            foreach (var area in _reach.StuckAreas)
                Areas.Add(new CollisionAreaItem(area, _map!, this));
        }

        Summary = MakeSummary();
        EditsSummary = MakeEditsSummary();
        OnPropertyChanged(nameof(Map));
        OnPropertyChanged(nameof(Reach));
        OnPropertyChanged(nameof(HasMap));
        OnPropertyChanged(nameof(NoMapText));
        OnPropertyChanged(nameof(PictureWidth));
        OnPropertyChanged(nameof(PictureHeight));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(EditsSummary));
        OnPropertyChanged(nameof(HasNoAreas));
        OnPropertyChanged(nameof(MonsterInfo));
        OnPropertyChanged(nameof(LegendText));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionSummary));
        MakeMarkers();
        Render();
        if (_hoverX >= 0) Hover(_hoverX, _hoverY);
        else Hover(-1, -1);
    }

    /// <summary>The heroes' start points: Player1 objects.</summary>
    public static IEnumerable<(double X, double Y)> StartsOf(IEnumerable<ObjectData> objects) =>
        objects.Where(o => o.Name == "Player1" && o.Floats.Length >= 2).Select(o => ((double)o.Floats[0], (double)o.Floats[1]));

    /// <summary>Where the level's doors are: the door objects (DoorSwing, RollDoor, DoorSecret, VineDoor).</summary>
    public static IEnumerable<(double X, double Y)> DoorsOf(IEnumerable<ObjectData> objects) =>
        objects.Where(o => o.Name.Contains("Door", StringComparison.OrdinalIgnoreCase) && o.Floats.Length >= 2)
            .Select(o => ((double)o.Floats[0], (double)o.Floats[1])).ToList();

    /// <summary>The ways out of a level: PushTriggers (to another level, or whatever their script does).</summary>
    public static IEnumerable<(double X, double Y)> ExitsOf(IEnumerable<ObjectData> objects) =>
        objects.Where(o => o.Name == "PushTrigger" && o.Floats.Length >= 2).Select(o => ((double)o.Floats[0], (double)o.Floats[1]));

    private string MakeSummary()
    {
        if (_map == null || _reach == null) return "";
        if (_reach.StartsUsed == 0) return "This level has no hero start point (Player1) on its floor, so where the heroes can go isn't shown.";
        var stuck = _reach.StuckAreas.Count switch
        {
            0 => "There is no place they can fall into and not get out of.",
            1 => "There is 1 place they can fall into and not get out of.",
            var n => $"There are {n} places they can fall into and not get out of.",
        };
        return $"Green is where the heroes can walk from their {Plural.Of(_reach.StartsUsed, "start point")}" +
               $"{(_doorsOpen ? ", with every door open" : ", with every door shut")}. {stuck}";
    }

    private string MakeEditsSummary()
    {
        var edits = _level.CollisionEdits;
        if (edits == null) return _level.IsEditable ? "" : "Read-only preview: changes can't be saved.";
        if (!edits.Any) return "No collision changes in this level yet.";
        var report = _level.CollisionReport;
        var pieces = edits.Records.Count();
        var text = $"Collision changes: {Plural.Of(edits.CellCount, "cell")} in {Plural.Of(pieces, "record")}";
        if (report is { PatchesCopied: > 0 })
            text += $"; {Plural.Of(report.PatchesCopied, "piece")} got a copy of its shared shape (+{report.BytesAdded / 1024.0:0.#} KB)";
        if (report is { RecordsSkipped: > 0 })
            text += $"; {Plural.Of(report.RecordsSkipped, "record")} no longer there (deleted or replaced), so left out";
        return text + ".";
    }

    private void MakeMarkers()
    {
        var markers = new List<CollisionMarker>();
        if (_map != null)
        {
            foreach (var o in _level.LevelObjects)
            {
                if (o.Floats.Length < 3) continue;
                var kind = o.Name switch
                {
                    "Player1" => CollisionMarkerKind.Start,
                    "PushTrigger" => CollisionMarkerKind.Exit,
                    _ => CollisionMarkerKind.Object,
                };
                if (kind == CollisionMarkerKind.Object && (!_showObjects || IsLight(o.Name))) continue;
                double px = (o.Floats[0] - _map.OriginX) / BgdaWorldCollision.PatchUnits;
                double py = _map.Height - (o.Floats[1] - _map.OriginY) / BgdaWorldCollision.PatchUnits;
                if (px < -2 || py < -2 || px > _map.Width + 2 || py > _map.Height + 2) continue;
                var label = kind switch
                {
                    CollisionMarkerKind.Start => o.GetProperty("from") is { } from ? $"Start (from {from})" : "Start",
                    CollisionMarkerKind.Exit => o.GetProperty("action") is { } action ? $"PushTrigger: {action}" : "PushTrigger",
                    _ => o.GetProperty("callName") is { } call ? $"{o.Name} ({call})" : o.Name,
                };
                markers.Add(new CollisionMarker(px, py, kind, $"{label} at {o.Floats[0]:0}, {o.Floats[1]:0}, {o.Floats[2]:0}"));
            }
        }

        Markers = markers;
        OnPropertyChanged(nameof(Markers));
    }

    /// <summary>The level-lighting entries objects.ob holds beside the real objects.</summary>
    private static bool IsLight(string name) => name.EndsWith("_Light", StringComparison.Ordinal) ||
                                                name.EndsWith("_LightD", StringComparison.Ordinal) ||
                                                name.EndsWith("_Light2", StringComparison.Ordinal) ||
                                                name.EndsWith("_LightD2", StringComparison.Ordinal);

    // ── The picture ──────────────────────────────────────────────────────────────────────────────

    private static readonly (double T, byte R, byte G, byte B)[] Ramp =
    {
        (0.00, 0x2B, 0x4C, 0x7E),
        (0.35, 0x3E, 0x8E, 0x7E),
        (0.65, 0xA3, 0xB8, 0x6C),
        (1.00, 0xE8, 0xD8, 0xA8),
    };

    /// <summary>Draws <see cref="Pixels"/> again from the map, the heroes' reach and the pick.</summary>
    public void Render()
    {
        var map = _map;
        if (map == null || Pixels.Length != map.Width * map.Height * 4)
        {
            PictureVersion++;
            return;
        }

        int w = map.Width, h = map.Height;
        var (low, high) = _typical;
        var span = Math.Max(1, high - low);
        var px = Pixels;
        for (var gy = 0; gy < h; gy++)
        {
            var row = (h - 1 - gy) * w * 4;
            for (var gx = 0; gx < w; gx++)
            {
                var i = gy * w + gx;
                var o = row + gx * 4;
                var height = map.Heights[i];
                if (height == BgdaCollisionMap.Outside && !_selected[i])
                {
                    px[o] = px[o + 1] = px[o + 2] = px[o + 3] = 0;
                    continue;
                }

                double r, g, b;
                if (height <= BgdaCollisionMap.Hole)
                {
                    r = 0x10;
                    g = 0x18;
                    b = 0x28;
                }
                else
                {
                    var t = (height - low) / (double)span;
                    if (_showReach && _reach != null)
                    {
                        // By where the heroes can go, a little lighter the higher.
                        (r, g, b) = _reach.State[i] switch
                        {
                            BgdaCollisionReach.Reachable => Reachable,
                            BgdaCollisionReach.Stuck => StuckColour,
                            BgdaCollisionReach.Unreached => OutOfReach,
                            _ => Wall,
                        };
                        var lift = 0.85 + 0.3 * Math.Clamp(t, 0, 1);
                        r *= lift;
                        g *= lift;
                        b *= lift;
                    }
                    else
                    {
                        (r, g, b) = RampAt(t);
                    }

                    // Light from the north-west, so steps and walls stand out.
                    var nw = gx > 0 && gy < h - 1 ? map.Heights[i + w - 1] : height;
                    if (nw <= BgdaCollisionMap.Hole) nw = height;
                    var shade = Math.Clamp(1.0 + (height - nw) * 0.03, 0.55, 1.35);
                    r *= shade;
                    g *= shade;
                    b *= shade;

                    // Stripes where flags block a floor the heroes could otherwise walk on (not on walls and rock,
                    // which stop them by their height anyway).
                    // A second colour where they stop monsters and let the heroes through.
                    if (((gx + gy) & 3) < 2 && (map.Blocks(i) || map.BlocksMonstersOnly(i)) && _nearFloor.Length == map.Heights.Length &&
                        _nearFloor[i] != short.MaxValue && height < _nearFloor[i] + BgdaWorldCollision.StepHeight)
                        (r, g, b) = Mix((r, g, b), map.Blocks(i) ? BlockColour : MonsterBlockColour, 0.7);
                }

                if (_selected[i])
                {
                    var edge = gx == 0 || gy == 0 || gx == w - 1 || gy == h - 1 ||
                               !_selected[i - 1] || !_selected[i + 1] || !_selected[i - w] || !_selected[i + w];
                    (r, g, b) = edge ? (0x38, 0xBD, 0xF8) : Mix((r, g, b), (0x38, 0xBD, 0xF8), 0.4);
                }

                px[o] = (byte)Math.Clamp(b, 0, 255);
                px[o + 1] = (byte)Math.Clamp(g, 0, 255);
                px[o + 2] = (byte)Math.Clamp(r, 0, 255);
                px[o + 3] = 255;
            }
        }

        PictureVersion++;
    }

    private static readonly (double, double, double) Reachable = (0x4E, 0x9A, 0x6B);
    private static readonly (double, double, double) StuckColour = (0xD9, 0x46, 0xEF);
    private static readonly (double, double, double) OutOfReach = (0x77, 0x77, 0x7D);
    private static readonly (double, double, double) Wall = (0x2E, 0x2E, 0x33);
    private static readonly (double, double, double) BlockColour = (0xE5, 0x48, 0x4D);
    private static readonly (double, double, double) MonsterBlockColour = (0xF5, 0xB5, 0x2A);

    /// <summary>
    /// For each cell, the lowest height a hero stands at within <paramref name="radius"/> cells (short.MaxValue
    /// where there is none): a blocking cell lower than a step above it is floor that flags make a wall of.
    /// </summary>
    private static short[] NearFloor(BgdaCollisionMap map, short[] stand, int radius)
    {
        int w = map.Width, h = map.Height;
        var row = new short[w * h];
        var result = new short[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var best = short.MaxValue;
            for (int k = Math.Max(0, x - radius), e = Math.Min(w - 1, x + radius); k <= e; k++)
            {
                var v = stand[y * w + k];
                if (v != BgdaCollisionMap.Outside && v < best) best = v;
            }

            row[y * w + x] = best;
        }

        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var best = short.MaxValue;
            for (int k = Math.Max(0, y - radius), e = Math.Min(h - 1, y + radius); k <= e; k++)
            {
                var v = row[k * w + x];
                if (v < best) best = v;
            }

            result[y * w + x] = best;
        }

        return result;
    }

    private static (double R, double G, double B) RampAt(double t)
    {
        if (t <= 0)
        {
            // Below the usual floors: darker the deeper.
            var k = Math.Clamp(1 + t * 0.8, 0.35, 1);
            return (Ramp[0].R * k, Ramp[0].G * k, Ramp[0].B * k);
        }

        if (t >= 1)
        {
            var k = Math.Clamp(1 + (t - 1) * 0.3, 1, 1.15);
            return (Ramp[^1].R * k, Ramp[^1].G * k, Ramp[^1].B * k);
        }

        for (var k = 1; k < Ramp.Length; k++)
        {
            if (t > Ramp[k].T) continue;
            var a = Ramp[k - 1];
            var c = Ramp[k];
            var f = (t - a.T) / (c.T - a.T);
            return (a.R + (c.R - a.R) * f, a.G + (c.G - a.G) * f, a.B + (c.B - a.B) * f);
        }

        return (Ramp[^1].R, Ramp[^1].G, Ramp[^1].B);
    }

    private static (double, double, double) Mix((double R, double G, double B) a, (double R, double G, double B) b, double f) =>
        (a.R + (b.R - a.R) * f, a.G + (b.G - a.G) * f, a.B + (b.B - a.B) * f);

    /// <summary>The colour the ramp gives a height, as #RRGGBB (for the legend).</summary>
    public string ColourOf(int height)
    {
        var (r, g, b) = RampAt((height - _typical.Low) / (double)Math.Max(1, _typical.High - _typical.Low));
        return string.Create(CultureInfo.InvariantCulture, $"#{(int)r:X2}{(int)g:X2}{(int)b:X2}");
    }
}

public enum CollisionMarkerKind
{
    Start,
    Exit,
    Object,
}

/// <summary>An object on the collision map, at picture pixel (X, Y).</summary>
public sealed record CollisionMarker(double X, double Y, CollisionMarkerKind Kind, string Label);

/// <summary>One place the heroes can fall into but not get out of, in the collision map's list.</summary>
public sealed class CollisionAreaItem
{
    public CollisionAreaItem(BgdaCollisionReach.Area area, BgdaCollisionMap map, CollisionMapModel owner)
    {
        Area = area;
        var (x, y) = map.CentreOf(area.SampleX, area.SampleY);
        X = x;
        Y = y;
        var w = (area.MaxX - area.MinX + 1) * BgdaWorldCollision.PatchUnits;
        var h = (area.MaxY - area.MinY + 1) * BgdaWorldCollision.PatchUnits;
        var depth = area.Rim - area.Floor;
        Title = depth >= BgdaWorldCollision.StepHeight ? $"A pit {depth} deep" : "A drop they can't climb back up";
        Detail = $"{w} × {h} units at {x:0}, {y:0} · floor {area.Floor}, the floor round it {area.Rim}";
        SelectCommand = new RelayCommand(() => owner.SelectArea(this));
        FillCommand = new RelayCommand(() => owner.Fill(this), () => owner.CanEdit);
    }

    public BgdaCollisionReach.Area Area { get; }

    /// <summary>World position of a cell in the middle of the area.</summary>
    public double X { get; }

    public double Y { get; }

    public string Title { get; }
    public string Detail { get; }
    public ICommand SelectCommand { get; }
    public ICommand FillCommand { get; }
}

/// <summary>A monster class in the Add monsters list.</summary>
public sealed class MonsterChoice
{
    public MonsterChoice(BgdaObjectClass c)
    {
        Class = c;
        Name = c.Name;
    }

    public BgdaObjectClass Class { get; }
    public string Name { get; }
    public override string ToString() => Name;
}

/// <summary>One finding of the level check, in the collision map's list.</summary>
public sealed class LevelIssueItem
{
    public LevelIssueItem(BgdaLevelIssue issue) => Issue = issue;

    public BgdaLevelIssue Issue { get; }
    public string Text => Issue.Text;
    public string KindText => Issue.Kind switch
    {
        BgdaLevelIssueKind.Problem => "Problem",
        BgdaLevelIssueKind.Warning => "Warning",
        _ => "Note",
    };

    /// <summary>The kind's colour, as #RRGGBB.</summary>
    public string KindColour => Issue.Kind switch
    {
        BgdaLevelIssueKind.Problem => "#E5484D",
        BgdaLevelIssueKind.Warning => "#F5A524",
        _ => "#8B8D98",
    };

    public string Topic => Issue.Topic;
    public bool HasPlace => Issue.HasPlace;
}
