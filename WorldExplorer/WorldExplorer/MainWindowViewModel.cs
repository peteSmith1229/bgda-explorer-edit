/*  Copyright (C) 2012 Ian Brown

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

using JetBlackEngineLib;
using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Equipment;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.Text;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WorldExplorer.Infrastructure;
using WorldExplorer.Logging;
using WorldExplorer.TreeView;

namespace WorldExplorer;

public class MainWindowViewModel : ObservableObject
{
    private const int MaxRecentFiles = 10;

    private string? _gobFile;
    private LevelViewModel _levelViewModel;
    private string? _logText;
    private string? _detailsTitle;
    private ModelViewModel _modelViewModel;
    private object? _selectedNode;
    private WriteableBitmap? _selectedNodeImage;
    private SkeletonViewModel _skeletonViewModel;
    private ViewOption? _selectedView;
    private OverviewModel? _overview;
    private bool _isBusy;
    private string? _busyText;
    private string _statusText = "Ready";
    private string _filterText = "";
    private GameOption _selectedGame;

    // Views the user picked by hand, remembered per kind of selection, so
    // e.g. browsing models while looking at their textures stays on Texture.
    private readonly Dictionary<NodeKind, ContentView> _preferredViews = new();

    /// <summary>Script and cutscene editors by entry, so each keeps its undo history while the file is open.</summary>
    private readonly Dictionary<(LmpFile Archive, string Entry), EntryEditorViewModel> _entryEditors = new();

    /// <summary>The animations the open file's cutscenes can use (read when a cutscene first needs them).</summary>
    private CutsceneAnimationCatalog? _cutsceneAnimations;

    private ScriptEditorViewModel? _scriptEditor;
    private CutsceneEditorViewModel? _cutsceneEditor;
    private DialogueEditorViewModel? _dialogueEditor;
    private TextEditorViewModel? _textEditor;
    private (World World, GameText? Text)? _gameText;
    private bool _updatingViews;

    /// <summary>Details shows the selected entry's hex dump (shown again when its length setting changes).</summary>
    private bool _showsHexDump;

    // Level decoding runs on a worker thread; the gate keeps two decodes from
    // sharing a level texture cache at the same time.
    private readonly SemaphoreSlim _decodeGate = new(1, 1);
    private readonly HashSet<WorldFileTreeViewModel> _decoding = new();
    private int _selectionVersion;

    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public MainWindowViewModel(MainWindow window)
    {
        MainWindow = window;

        // Create View Models
        _modelViewModel = new ModelViewModel(this);
        _skeletonViewModel = new SkeletonViewModel(this);
        _levelViewModel = new LevelViewModel(this);

        _selectedGame = GameOption.FromSettings();
        _filterTimer.Tick += (_, _) =>
        {
            _filterTimer.Stop();
            ApplyFilter();
        };

        LoadRecentFiles();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Core state
    // ─────────────────────────────────────────────────────────────────────────

    public MainWindow MainWindow { get; }

    public World? World { get; private set; }

    /// <summary>The explorer tree's root (a single node for the opened file).</summary>
    public ObservableCollection<TreeViewItemViewModel> RootNodes { get; } = new();

    public NotificationService Notifications { get; } = new();

    public bool IsFileOpen => World != null;

    public string? FilePath => World?.FilePath;

    public SkeletonViewModel TheSkeletonViewModel
    {
        get => _skeletonViewModel;
        set => SetProperty(ref _skeletonViewModel, value);
    }

    public ModelViewModel TheModelViewModel
    {
        get => _modelViewModel;
        set => SetProperty(ref _modelViewModel, value);
    }

    public LevelViewModel TheLevelViewModel
    {
        get => _levelViewModel;
        set => SetProperty(ref _levelViewModel, value);
    }

    /// <summary>The image shown by the Texture view.</summary>
    public WriteableBitmap? SelectedNodeImage
    {
        get => _selectedNodeImage;
        set
        {
            _selectedNodeImage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TextureInfo));
        }
    }

    /// <summary>"256 × 256" for the Texture view's toolbar.</summary>
    public string? TextureInfo => _selectedNodeImage == null
        ? null
        : $"{_selectedNodeImage.PixelWidth} × {_selectedNodeImage.PixelHeight} px";

    /// <summary>Text shown by the Details view (decoded data, logs, hex dumps).</summary>
    public string? LogText
    {
        get => _logText;
        set
        {
            _logText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DetailsLineCount));
        }
    }

    /// <summary>Heading for the Details view, e.g. "Script disassembly".</summary>
    public string? DetailsTitle
    {
        get => _detailsTitle;
        set => SetProperty(ref _detailsTitle, value);
    }

    public string DetailsLineCount
    {
        get
        {
            if (string.IsNullOrEmpty(_logText)) return "";
            var lines = 1;
            foreach (var c in _logText) if (c == '\n') lines++;
            return Plural.Of(lines, "line");
        }
    }

    public OverviewModel? Overview
    {
        get => _overview;
        private set => SetProperty(ref _overview, value);
    }

    /// <summary>The selected script's editor (null unless a script is selected), for the Script view.</summary>
    public ScriptEditorViewModel? ScriptEditor
    {
        get => _scriptEditor;
        private set => SetProperty(ref _scriptEditor, value);
    }

    /// <summary>The selected cutscene's editor (null unless a cutscene is selected), for the Cutscene view.</summary>
    public CutsceneEditorViewModel? CutsceneEditor
    {
        get => _cutsceneEditor;
        private set => SetProperty(ref _cutsceneEditor, value);
    }

    /// <summary>The selected dialogue tree's editor (null unless a .dbin is selected), for the Dialogue view.</summary>
    public DialogueEditorViewModel? DialogueEditor
    {
        get => _dialogueEditor;
        private set => SetProperty(ref _dialogueEditor, value);
    }

    /// <summary>The selected text table's editor (null unless a .uni is selected), for the Text view.</summary>
    public TextEditorViewModel? TextEditor
    {
        get => _textEditor;
        private set => SetProperty(ref _textEditor, value);
    }

    /// <summary>The editor of the selected script, cutscene, dialogue tree or text: Undo, Redo and Save go to it.</summary>
    public EntryEditorViewModel? ActiveEntryEditor =>
        (EntryEditorViewModel?)_scriptEditor ?? (EntryEditorViewModel?)_cutsceneEditor ??
        (EntryEditorViewModel?)_dialogueEditor ?? _textEditor;

    /// <summary>
    /// A key's text in GTEXT.LMP (key, language), read from the open file's folder or the data folder of the
    /// settings, once per open file; null when there is no GTEXT.LMP.
    /// </summary>
    internal Func<string, int, string?>? GameTextOfFile()
    {
        var world = World;
        if (world == null) return null;
        if (_gameText is not { } cached || !ReferenceEquals(cached.World, world))
        {
            GameText? text = null;
            foreach (var folder in new[] { world.DataPath, App.Settings.Get("Files.DataPath", "") ?? "" })
            {
                var path = folder.Length > 0 ? Path.Combine(folder, "GTEXT.LMP") : "";
                if (path.Length == 0 || !File.Exists(path)) continue;
                try
                {
                    text = GameText.Read(File.ReadAllBytes(path));
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // A missing or unreadable GTEXT only means its keys show as not found.
                }
            }

            _gameText = (world, text);
            cached = _gameText.Value;
        }

        if (cached.Text is not { } found) return null;
        return (key, language) => found.Get(key, language);
    }

    public object? SelectedNode
    {
        get => _selectedNode;
        set
        {
            _selectedNode = value;
            _selectionVersion++;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedTreeNode));

            LogText = null;
            DetailsTitle = null;
            _showsHexDump = false;
            ScriptEditor = null;
            CutsceneEditor = null;
            DialogueEditor = null;
            TextEditor = null;

            try
            {
                DispatchSelection(value);
            }
            catch (Exception ex)
            {
                ShowFailure($"Couldn't display {(value as TreeViewItemViewModel)?.Label ?? "the selection"}", ex,
                    replaceViews: true);
            }
        }
    }

    /// <summary>The selection as a tree node, for the content header.</summary>
    public TreeViewItemViewModel? SelectedTreeNode => _selectedNode as TreeViewItemViewModel;

    // ─────────────────────────────────────────────────────────────────────────
    // Views
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The views that make sense for the current selection.</summary>
    public ObservableCollection<ViewOption> AvailableViews { get; } = new();

    /// <summary>The view on screen. Bound two-way to the view switcher.</summary>
    public ViewOption? SelectedView
    {
        get => _selectedView;
        set
        {
            // The switcher momentarily pushes null while its items change.
            if (value == null || ReferenceEquals(value, _selectedView)) return;
            _selectedView = value;

            if (!_updatingViews && SelectedTreeNode != null)
            {
                _preferredViews[SelectedTreeNode.Kind] = value.Kind;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveView));
        }
    }

    public ContentView? ActiveView => _selectedView?.Kind;

    /// <summary>
    /// Offers <paramref name="views"/> (plus <paramref name="defaultView"/>)
    /// and shows the default — or the view the user last chose for this kind
    /// of item, when it is on offer.
    /// </summary>
    private void ShowViews(ContentView defaultView, params ContentView[] views) =>
        ShowViews(defaultView, usePreferred: true, views);

    /// <summary>The same; without <paramref name="usePreferred"/> the default is shown whatever the user last chose.</summary>
    private void ShowViews(ContentView defaultView, bool usePreferred, ContentView[] views)
    {
        var offered = new HashSet<ContentView>(views) { defaultView };
        var target = defaultView;
        if (usePreferred && SelectedTreeNode != null &&
            _preferredViews.TryGetValue(SelectedTreeNode.Kind, out var preferred) &&
            offered.Contains(preferred))
        {
            target = preferred;
        }

        _updatingViews = true;
        try
        {
            // The new ones go in, then one is selected, then the old ones go: cleared and filled again, the switcher
            // lost its highlight when the view selected was in the list both before and after.
            var ordered = ViewOption.All.Where(v => offered.Contains(v.Kind)).ToList();
            foreach (var option in ordered.Where(o => !AvailableViews.Contains(o)))
            {
                var at = ViewOption.All.TakeWhile(v => !ReferenceEquals(v, option)).Count(v => AvailableViews.Contains(v));
                AvailableViews.Insert(at, option);
            }

            _selectedView = null;   // force a change notification even if unchanged
            SelectedView = ViewOption.For(target);
            foreach (var option in AvailableViews.Where(v => !ordered.Contains(v)).ToList()) AvailableViews.Remove(option);
        }
        finally
        {
            _updatingViews = false;
        }
    }

    /// <summary>Adds <paramref name="view"/> to the offered views without changing the active one.</summary>
    private void OfferView(ContentView view)
    {
        if (AvailableViews.Any(v => v.Kind == view)) return;
        var current = ActiveView ?? view;
        ShowViews(current, AvailableViews.Select(v => v.Kind).Append(view).ToArray());
    }

    /// <summary>Switches to <paramref name="view"/> if it is offered for the selection.</summary>
    public bool TryShowView(ContentView view)
    {
        var option = AvailableViews.FirstOrDefault(v => v.Kind == view);
        if (option == null) return false;
        SelectedView = option;
        return true;
    }

    /// <summary>Shows text in the Details view and switches to it.</summary>
    public void ShowDetails(string text, string? title = null)
    {
        LogText = text;
        DetailsTitle = title;
        OfferView(ContentView.Details);
        TryShowView(ContentView.Details);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Status, busy state and errors
    // ─────────────────────────────────────────────────────────────────────────

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public string? BusyText
    {
        get => _busyText;
        private set => SetProperty(ref _busyText, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    private void SetBusy(string text)
    {
        BusyText = text;
        IsBusy = true;
        StatusText = text;
    }

    private void ClearBusy()
    {
        IsBusy = false;
        BusyText = null;

        // Work finished off the UI thread: refresh Save/Undo/… enablement now
        // rather than on the next input event.
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Reports a failure: a notification plus the full details in the Details
    /// view. <paramref name="replaceViews"/> drops the other views (used when
    /// the failure is about the current selection, so stale content from the
    /// previous item isn't left on offer).
    /// </summary>
    public void ShowFailure(string title, Exception ex, bool replaceViews = false)
    {
        // Reading a file with the wrong game's formats typically fails like this.
        var hint = ex is ArgumentException or IndexOutOfRangeException or EndOfStreamException
                       or InvalidDataException or OverflowException or FormatException
            ? $"If this file is from a game other than {_selectedGame.Name}, choose its game in the toolbar."
            : null;
        var details = $"{title}\n\n{ex.GetType().Name}: {ex.Message}\n\n" +
                      (hint == null ? "" : hint + "\n\n") + ex.StackTrace;

        LogText = details;
        DetailsTitle = "Error";
        if (replaceViews || AvailableViews.Count == 0)
        {
            ShowViews(ContentView.Details, ContentView.Details);
        }
        else
        {
            OfferView(ContentView.Details);
        }

        Notifications.Show(title, hint == null ? ex.Message : $"{ex.Message} {hint}", ToastKind.Error, "Show details",
            () => TryShowView(ContentView.Details));
        StatusText = title;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Game (engine version)
    // ─────────────────────────────────────────────────────────────────────────

    public IReadOnlyList<GameOption> Games => GameOption.All;

    /// <summary>
    /// The game whose formats are decoded. Changing it reloads the open file
    /// (after confirming if there are unsaved edits).
    /// </summary>
    public GameOption SelectedGame
    {
        get => _selectedGame;
        set
        {
            if (value == null || ReferenceEquals(value, _selectedGame)) return;
            if (!MainWindow.ConfirmGameChange(value))
            {
                // Revert the combo box once the current binding update finishes.
                MainWindow.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(SelectedGame)));
                return;
            }

            ApplyGame(value);
            if (World != null) _ = MainWindow.ReloadAsync();
        }
    }

    /// <summary>Shows the selection again if Details is showing its hex dump (after the dump's length setting changed).</summary>
    public void RefreshHexDump()
    {
        if (_showsHexDump) SelectedNode = _selectedNode;
    }

    /// <summary>Stores and announces a game change without reloading.</summary>
    public void ApplyGame(GameOption game)
    {
        _selectedGame = game;
        GameOption.SaveToSettings(game);
        App.SaveSettings();
        OnPropertyChanged(nameof(SelectedGame));
        OnPropertyChanged(nameof(AvailableTools));
        OnPropertyChanged(nameof(HasTools));
        OnPropertyChanged(nameof(NoToolsText));
        OnPropertyChanged(nameof(WindowTitle));
    }

    /// <summary>The decoders used for the selected game's files.</summary>
    public EngineVersion EngineVersion => _selectedGame.Version;

    /// <summary>
    /// The tools for the selected game. They are reverse-engineered per game,
    /// so a game without any (yet) gets none.
    /// </summary>
    public IReadOnlyList<GameTool> AvailableTools => GameTools.For(_selectedGame);

    public bool HasTools => AvailableTools.Count > 0;

    public string NoToolsText => $"No tools are available for {_selectedGame.Name} yet.";

    // ─────────────────────────────────────────────────────────────────────────
    // Unsaved changes / title
    // ─────────────────────────────────────────────────────────────────────────

    public bool HasUnsavedChanges => World?.HasUnsavedChanges() == true;

    public string UnsavedSummary
    {
        get
        {
            var count = World?.CountUnsavedEntries() ?? 0;
            return count switch
            {
                0 => HasUnsavedChanges ? "Unsaved changes" : "",
                1 => "1 unsaved change",
                _ => $"{count} unsaved changes"
            };
        }
    }

    public string WindowTitle
    {
        get
        {
            if (World == null) return "WorldExplorer";
            var dirty = HasUnsavedChanges ? "● " : "";
            return $"{dirty}{World.Name} — {_selectedGame.ShortName} — WorldExplorer";
        }
    }

    /// <summary>True when the loaded top-level archive has unsaved edits.</summary>
    public bool IsArchiveDirty => World?.WorldLmp is { } lmp && World.HasUnsavedChanges(lmp);

    /// <summary>
    /// Called after any edit or save: refreshes the title, the tree's change
    /// markers and the Overview page.
    /// </summary>
    public void NotifyIsArchiveDirty()
    {
        OnPropertyChanged(nameof(IsArchiveDirty));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(UnsavedSummary));
        OnPropertyChanged(nameof(WindowTitle));

        foreach (var root in RootNodes) root.RefreshState();
        ActiveEntryEditor?.RefreshSaved();

        if (ActiveView == ContentView.Overview && SelectedTreeNode != null)
        {
            Overview = BuildOverview(SelectedTreeNode);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Recent files
    // ─────────────────────────────────────────────────────────────────────────

    public ObservableCollection<RecentFile> RecentFiles { get; } = new();

    public bool HasRecentFiles => RecentFiles.Count > 0;

    /// <summary>The start page lists the most recent few; File ▸ Open Recent has them all.</summary>
    public IReadOnlyList<RecentFile> StartPageRecentFiles => RecentFiles.Take(StartPageRecentCount).ToList();

    private const int StartPageRecentCount = 5;

    private void LoadRecentFiles()
    {
        RecentFiles.Clear();
        foreach (var path in ReadRecentFilePaths())
        {
            RecentFiles.Add(new RecentFile(path));
        }
        OnPropertyChanged(nameof(HasRecentFiles));
        OnPropertyChanged(nameof(StartPageRecentFiles));
    }

    private static List<string> ReadRecentFilePaths()
    {
        var stored = App.Settings.Get("Files.RecentFiles", "") ?? "";
        // '|' can't appear in a Windows path; older versions used ','.
        var separator = stored.Contains('|') ? '|' : ',';
        return stored.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxRecentFiles)
            .ToList();
    }

    public void AddRecentFile(string file)
    {
        var list = ReadRecentFilePaths();
        list.RemoveAll(p => string.Equals(p, file, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, file);
        if (list.Count > MaxRecentFiles) list.RemoveRange(MaxRecentFiles, list.Count - MaxRecentFiles);

        App.Settings["Files.RecentFiles"] = string.Join("|", list);
        App.Settings["Files.LastLoadedFile"] = file;
        App.SaveSettings();
        LoadRecentFiles();
    }

    public void RemoveRecentFile(string file)
    {
        var list = ReadRecentFilePaths();
        list.RemoveAll(p => string.Equals(p, file, StringComparison.OrdinalIgnoreCase));
        App.Settings["Files.RecentFiles"] = string.Join("|", list);
        App.SaveSettings();
        LoadRecentFiles();
    }

    public void ClearRecentFiles()
    {
        App.Settings["Files.RecentFiles"] = "";
        App.SaveSettings();
        LoadRecentFiles();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Explorer filter
    // ─────────────────────────────────────────────────────────────────────────

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value ?? "")) return;
            OnPropertyChanged(nameof(IsFiltering));
            // Debounced so typing stays smooth on large archives.
            _filterTimer.Stop();
            _filterTimer.Start();
        }
    }

    public bool IsFiltering => _filterText.Length > 0;

    private void ApplyFilter()
    {
        var filter = _filterText.Trim();
        foreach (var root in RootNodes)
        {
            root.ApplyFilter(filter.Length == 0 ? null : filter);
        }

        FilterFoundNothing = filter.Length > 0 && RootNodes.Count > 0 && RootNodes.All(r => !r.IsVisible);
        OnPropertyChanged(nameof(FilterFoundNothing));
    }

    /// <summary>True while the filter hides everything, so that the explorer can say so instead of standing empty.</summary>
    public bool FilterFoundNothing { get; private set; }

    // ─────────────────────────────────────────────────────────────────────────
    // Opening / closing files
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Opens <paramref name="file"/>. Parsing runs on a worker thread so the
    /// window stays responsive (opening a BoS .DDF scans every CLP under the
    /// game's data folder). Returns false if the file couldn't be opened.
    /// </summary>
    public async Task<bool> LoadFileAsync(string file)
    {
        var name = Path.GetFileName(file);
        var folderPath = Path.GetDirectoryName(file) ?? Environment.CurrentDirectory;
        var world = new World(EngineVersion, folderPath, name);

        SetBusy($"Opening {name}…");
        var stopwatch = Stopwatch.StartNew();
        TreeViewItemViewModel root;
        try
        {
            await Task.Run(world.Load);
            root = WorldTreeViewModel.CreateRoot(world);
        }
        catch (Exception ex)
        {
            ClearBusy();
            StatusText = $"Couldn't open {name}";
            Notifications.Show($"Couldn't open {name}", DescribeLoadError(ex), ToastKind.Error);
            return false;
        }

        CloseFile();

        World = world;
        _gobFile = file;
        RootNodes.Add(root);
        root.IsExpanded = true;

        ClearBusy();
        StatusText = $"Opened {name} in {stopwatch.ElapsedMilliseconds:N0} ms";
        AddRecentFile(file);

        OnPropertyChanged(nameof(World));
        OnPropertyChanged(nameof(IsFileOpen));
        OnPropertyChanged(nameof(FilePath));
        NotifyIsArchiveDirty();

        root.IsSelected = true;
        return true;
    }

    private string DescribeLoadError(Exception ex) => ex switch
    {
        NotSupportedException => $"{ex.Message}. Supported files: .GOB, .LMP, .CLP, .DDF, .SDB, .YAK and .HDR.",
        FileNotFoundException fnf => $"File not found: {fnf.FileName ?? fnf.Message}",
        _ => $"{ex.Message}\n\nIs \"{_selectedGame.Name}\" the right game for this file? " +
             "Change it from the toolbar."
    };

    /// <summary>Closes the open file (unsaved edits are discarded — confirm first).</summary>
    public void CloseFile()
    {
        _filterTimer.Stop();
        _filterText = "";
        OnPropertyChanged(nameof(FilterText));
        OnPropertyChanged(nameof(IsFiltering));
        FilterFoundNothing = false;
        OnPropertyChanged(nameof(FilterFoundNothing));

        _selectedNode = null;
        _selectionVersion++;
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(SelectedTreeNode));

        _levelViewModel.SetWorld(null, null);
        _modelViewModel.AnimData = null;
        _modelViewModel.Texture = null;
        _modelViewModel.VifModel = null;
        _skeletonViewModel.AnimData = null;
        _entryModel = null;
        _modelBones.Clear();
        SelectedNodeImage = null;
        LogText = null;
        DetailsTitle = null;
        Overview = null;
        AvailableViews.Clear();
        _selectedView = null;
        OnPropertyChanged(nameof(SelectedView));
        OnPropertyChanged(nameof(ActiveView));

        RootNodes.Clear();
        World = null;
        _gobFile = null;
        _entryEditors.Clear();
        _cutsceneAnimations = null;
        _cutsceneLevel = null;
        _gameText = null;
        ScriptEditor = null;
        CutsceneEditor = null;
        DialogueEditor = null;
        TextEditor = null;

        OnPropertyChanged(nameof(World));
        OnPropertyChanged(nameof(IsFileOpen));
        OnPropertyChanged(nameof(FilePath));
        NotifyIsArchiveDirty();
    }

    /// <summary>The path of the open file, for reloading.</summary>
    public string? OpenFilePath => _gobFile;

    // ─────────────────────────────────────────────────────────────────────────
    // Selection dispatch
    // ─────────────────────────────────────────────────────────────────────────

    private void DispatchSelection(object? node)
    {
        // the model view's figure button (draw armour on its wearer) is for ARMOR.YAK pieces only
        _modelViewModel.CanShowWearer = node is YakChildTreeViewItem { YakFile.EngineVersion: EngineVersion.DarkAlliance };
        switch (node)
        {
            case null:
                Overview = null;
                AvailableViews.Clear();
                _selectedView = null;
                OnPropertyChanged(nameof(SelectedView));
                OnPropertyChanged(nameof(ActiveView));
                break;
            case LmpEntryTreeViewModel lmpEntry:
                OnLmpEntrySelected(lmpEntry);
                break;
            case WorldFileTreeViewModel worldFile:
                _ = OnWorldEntrySelectedAsync(worldFile);
                break;
            case WorldElementTreeViewModel element:
                OnWorldElementSelected(element);
                break;
            case YakChildTreeViewItem yakChild:
                OnYakChildElementSelected(yakChild);
                break;
            case HdrDatChildTreeViewItem hdrChild:
                OnHdrDatChildElementSelected(hdrChild);
                break;
            case SdbTreeViewModel sdbNode:
                OnSdbSelected(sdbNode);
                break;
            case DdfEntityTreeViewModel entityNode:
                OnDdfEntitySelected(entityNode);
                break;
            case DdfMissingAssetTreeViewModel missing:
                ShowDetails(
                    $"{missing.Label}\n\nThis asset (hash 0x{missing.Asset.Hash:X8}, role {missing.Asset.Role}) " +
                    "lives in an archive that isn't loaded. Open the archive that contains it to inspect it.",
                    "Missing asset");
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            case TreeViewItemViewModel container:
                Overview = BuildOverview(container);
                ShowViews(ContentView.Overview, ContentView.Overview);
                break;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Overview
    // ─────────────────────────────────────────────────────────────────────────

    private OverviewModel BuildOverview(TreeViewItemViewModel node)
    {
        var overview = new OverviewModel(node.Label, node.KindDescription, node.IconKey, node.IconBrushKey);

        switch (node)
        {
            case GobTreeViewModel when World?.WorldGob is { } gob:
            {
                overview.Facts.Add(new("Game", _selectedGame.Name));
                overview.Facts.Add(new("Location", World.FilePath));
                overview.Facts.Add(new("File size", FileSizeOnDisk(World.FilePath)));
                overview.Facts.Add(new("Archives", gob.Directory.Count.ToString("N0")));

                var entries = 0;
                var files = new List<(LmpFile Lmp, string Name, long Size)>();
                foreach (var lmp in gob.Directory.Values)
                {
                    if (lmp.Directory.Count == 0) lmp.ReadDirectory();
                    entries += lmp.Directory.Count;
                    files.AddRange(ArchiveFiles(lmp));
                }

                overview.Facts.Add(new("Entries", entries.ToString("N0")));
                AddContents(overview, files, showArchive: true);
                foreach (var (change, archive) in World.UnsavedArchiveListChanges())
                {
                    overview.PendingChanges.Add($"{change}   {archive} (archive)");
                }

                foreach (var lmp in gob.Directory.Values) AddPendingChanges(overview, lmp, prefixArchive: true);
                overview.Facts.Add(new("Level textures", World.WorldTex != null
                    ? $"{World.WorldTex.FileName} (companion .TEX)"
                    : $"Not found — put {CompanionTexName(World)} next to the GOB"));
                AddLevelBudget(overview, gob);
                overview.Note = "Click a file under Contents or in the Explorer to open it. In the Level view, Ctrl+click selects things.";
                break;
            }
            case LmpTreeViewModel lmpNode:
            {
                var lmp = lmpNode.LmpFileProperty;
                if (lmp.Directory.Count == 0) lmp.ReadDirectory();
                overview.Facts.Add(new("Entries", lmp.Directory.Count.ToString("N0")));
                overview.Facts.Add(new("Size",
                    FileSizeConverter.Format(lmp.Directory.Values.Sum(e => (long)e.Length))));
                if (lmpNode.Parent != null) overview.Facts.Add(new("Contained in", lmpNode.Location));
                else if (World != null) overview.Facts.Add(new("Location", World.FilePath));
                if (lmp is ClpFile) overview.Note = "CLP archives are hash-indexed and can be browsed but not edited.";
                AddContents(overview, ArchiveFiles(lmp), showArchive: false);
                AddPendingChanges(overview, lmp, prefixArchive: false);
                break;
            }
            case WorldTreeViewModel when World?.WorldDdf is { } ddf:
            {
                overview.Facts.Add(new("Game", _selectedGame.Name));
                overview.Facts.Add(new("Location", World.FilePath));
                overview.Facts.Add(new("Entities", ddf.Entities.Count.ToString("N0")));
                overview.Facts.Add(new("Archives indexed", World.LoadedClps.Count.ToString("N0")));
                overview.Facts.Add(new("Assets resolved", World.AssetIndex.Count.ToString("N0")));
                overview.Note = "Entities are grouped by category. Selecting one previews its meshes and " +
                                "shows its record in Details.";
                break;
            }
            case YakTreeViewModel yakNode:
            {
                var yak = yakNode.YakFile;
                if (yakNode.HasDummyChild) yakNode.ForceLoadChildren();
                if (World != null) overview.Facts.Add(new("Location", World.FilePath));
                overview.Facts.Add(new("Entries", yak.EntryCount.ToString("N0")));
                if (yak.EngineVersion == EngineVersion.DarkAlliance)
                {
                    overview.Facts.Add(new("Room for", Plural.Of(ArmorYakInfo.MaxEntries - yak.EntryCount, "more entry", "more entries")));
                    try
                    {
                        var problems = YakFile.Problems(yak.Write());
                        overview.Facts.Add(new("Checks", problems.Count == 0 ? "Fine for the game" : Plural.Of(problems.Count, "problem")));
                        foreach (var problem in problems.Take(5)) overview.Facts.Add(new("Problem", problem));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                    {
                        overview.Facts.Add(new("Checks", ex.Message));
                    }

                    if (yak.HasUnsavedChanges)
                    {
                        overview.PendingChanges.Add(Plural.Of(yak.CountUnsavedChanges(), "unsaved change"));
                    }

                    overview.Note = "Each entry is a piece of armour; an item's model picks it, and the next entry is its " +
                                    "enchanted look. Right-click a character's child to export or import its texture " +
                                    "(PNG) or shape (OBJ), recolour it, reshape it or choose the body parts it hides; " +
                                    "right-click an entry to copy it as a new look.";
                }

                break;
            }
            case DdfCategoryTreeViewModel category:
                overview.Facts.Add(new("Category code", category.CategoryCode.ToString()));
                overview.Facts.Add(new("Entities", category.Count.ToString("N0")));
                break;
            default:
            {
                if (node.HasDummyChild) node.ForceLoadChildren();
                overview.Facts.Add(new("Items", node.Children.Count.ToString("N0")));
                if (node.Parent != null) overview.Facts.Add(new("Contained in", node.Location));
                break;
            }
        }

        overview.Actions.AddRange(MainWindow.CreateOverviewActions(node));
        return overview;
    }

    /// <summary>
    /// Dark Alliance GOBs: the object-pool and memory budget (as it would be saved, pending
    /// edits included), with its headline numbers among the facts.
    /// </summary>
    private void AddLevelBudget(OverviewModel overview, GobFile gob)
    {
        if (!ReferenceEquals(_selectedGame, GameOption.DarkAlliance) || World == null) return;
        try
        {
            var budget = BgdaLevelBudget.Analyze(gob, World.DataPath, version: World.GameVersion);
            overview.Budget = LevelBudgetModel.From(budget);
            overview.Facts.Add(new("Game version", BgdaDisc.VersionName(World.GameVersion)));
            overview.Facts.Add(new("Monster slots", $"{budget.Medium.Used:N0} of {budget.Medium.Slots:N0} used " +
                                                    $"(768-byte pool) — room for about {budget.MonsterRoom:N0} more"));
            overview.Facts.Add(new("Memory after loading", budget.FreeAfterLoadBytes >= 0
                ? $"about {FileSizeConverter.Format(budget.FreeAfterLoadBytes)} free of {FileSizeConverter.Format(budget.Memory.HeapBytes)}"
                : $"about {FileSizeConverter.Format(-budget.FreeAfterLoadBytes)} short — the level can't load"));
            if (budget.LevelArchive != null && gob.Directory.TryGetValue(budget.LevelArchive, out var level) &&
                BgdaDisc.ScriptProblem(level, World.GameVersion) is { } problem)
            {
                overview.Facts.Add(new("Level script", problem));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            overview.Facts.Add(new("Level budget", $"Couldn't be worked out: {ex.Message}"));
        }
    }

    private static string FileSizeOnDisk(string path)
    {
        try
        {
            return FileSizeConverter.Format(new FileInfo(path).Length);
        }
        catch (Exception)
        {
            return "—";
        }
    }

    /// <summary>
    /// The Contents tree: <paramref name="files"/> grouped by kind (the largest group first), each file opening as
    /// it would from the explorer. <paramref name="showArchive"/> names each file's archive (a GOB's page).
    /// </summary>
    private void AddContents(OverviewModel overview, IEnumerable<(LmpFile Lmp, string Name, long Size)> files,
        bool showArchive)
    {
        var groups = files
            .GroupBy(f => NodeKinds.FromFileName(f.Name))
            .Select(g => (Kind: g.Key, Files: g.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderByDescending(g => g.Files.Count)
            .ThenBy(g => NodeKinds.Describe(g.Kind), StringComparer.Ordinal);

        foreach (var (kind, list) in groups)
        {
            var icon = NodeKinds.IconKey(kind);
            var brush = NodeKinds.BrushKey(kind);
            var rows = list.Select(f => new OverviewContentFile(f.Name, showArchive ? f.Lmp.Name : null,
                FileSizeConverter.Format(f.Size), icon, brush, () => MainWindow.RevealEntry(f.Lmp, f.Name))).ToList();
            overview.Contents.Add(new OverviewContentGroup(icon, brush, NodeKinds.Describe(kind),
                FileSizeConverter.Format(list.Sum(f => f.Size)), rows));
        }
    }

    /// <summary>An archive's entries as they will be saved (added ones in, deleted ones out), with their sizes.</summary>
    private static IEnumerable<(LmpFile Lmp, string Name, long Size)> ArchiveFiles(LmpFile lmp)
    {
        // a CLP archive can't be edited: the explorer lists its directory as it is
        if (lmp is ClpFile) return lmp.Directory.Select(e => (lmp, e.Key, (long)e.Value.Length));
        return lmp.EffectiveEntryNames().Select(name => (lmp, name, EntrySize(lmp, name)));
    }

    private static long EntrySize(LmpFile lmp, string name)
    {
        if (lmp.IsAdded(name) || lmp.PendingEdits.ContainsKey(name)) return lmp.GetEntryBytes(name)?.Length ?? 0;
        return lmp.Directory.TryGetValue(name, out var entry) ? entry.Length : 0;
    }

    private void AddPendingChanges(OverviewModel overview, LmpFile lmp, bool prefixArchive)
    {
        if (World == null || !World.HasUnsavedChanges(lmp)) return;
        var prefix = prefixArchive ? lmp.Name + " › " : "";

        foreach (var name in lmp.PendingEdits.Keys.Concat(lmp.PendingDeletions)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Where(n => World.IsEntryUnsaved(lmp, n)))
        {
            var verb = lmp.PendingDeletions.Contains(name) ? "Deleted" : "Modified";
            overview.PendingChanges.Add($"{verb}   {prefix}{name}");
        }

        foreach (var (name, _) in lmp.PendingAdditions)
        {
            overview.PendingChanges.Add($"Added   {prefix}{name}");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Entry bytes (honouring pending edits)
    // ─────────────────────────────────────────────────────────────────────────

    private readonly record struct EntryData(byte[] Data, int Offset, int Length)
    {
        public ReadOnlySpan<byte> Span => Data.AsSpan(Offset, Length);
    }

    /// <summary>
    /// The entry's current bytes: an imported texture or edited script shows
    /// what will be saved rather than the original file content.
    /// </summary>
    private static EntryData GetEntryData(LmpFile lmp, string label, LmpFile.EntryInfo entry)
    {
        if (lmp.PendingEdits.TryGetValue(label, out var pending)) return new EntryData(pending, 0, pending.Length);
        return new EntryData(lmp.FileData, entry.StartOffset, entry.Length);
    }

    private static EntryData GetEntryData(LmpFile lmp, LmpFile.EntryInfo entry)
    {
        if (lmp.PendingEdits.Count > 0)
        {
            foreach (var (label, info) in lmp.Directory)
            {
                if (ReferenceEquals(info, entry)) return GetEntryData(lmp, label, entry);
            }
        }
        return new EntryData(lmp.FileData, entry.StartOffset, entry.Length);
    }

    /// <summary>Decodes a texture and freezes it (shareable, and its material can be cached).</summary>
    private static WriteableBitmap? DecodeTexture(ReadOnlySpan<byte> data)
    {
        var bitmap = TexDecoder.Decode(data);
        if (bitmap is { IsFrozen: false, CanFreeze: true }) bitmap.Freeze();
        return bitmap;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // DDF entities
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Selecting a DDF entity:
    ///   - Renders all of its Mesh assets in the model viewport (each mesh
    ///     keeps its DDF-paired texture). Multi-mesh entities — most commonly
    ///     cat-0 characters with separate body and hair — show every part
    ///     instead of the first one only.
    ///   - Writes a structured record dump to the Details view so parameter-only
    ///     categories (cat 5 emitters, cat 9 AI, cat 10 lights, cat 11 beam
    ///     effects) and the per-entity floats on asset-bearing categories are
    ///     legible.
    ///   - Clears the viewport when nothing renderable is available, so the
    ///     previous entity's model doesn't linger.
    /// </summary>
    private void OnDdfEntitySelected(DdfEntityTreeViewModel entityNode, bool showViews = true)
    {
        if (World == null) return;
        var entity = entityNode.Entity;

        // Cat-8 (level/container) entities point at a per-level world-layout
        // file via their Other-role asset (type-5 slot). When we can find
        // those bytes in a loaded CLP, decode them with the BoS world decoder
        // and route to the Level view.
        if (entity.CategoryCode == 8 && showViews && TryRenderCat8World(entity))
        {
            return;
        }

        RenderEntityMeshes(entity, showViews);
    }

    private void RenderEntityMeshes(DdfFile.EntityRecord entity, bool showViews, string? extraLog = null)
    {
        if (World == null) return;

        // Collect every Mesh asset that resolves to a loaded CLP entry.
        // Cat 12 (debris) records list 4 interchangeable mesh variants; render
        // only the first to keep the view legible — the parser already pairs
        // every cat-12 mesh to the same texture, so picking any one looks the
        // same as picking the canonical first variant.
        var meshParts = new List<(Model vif, BitmapSource? texture)>();
        var renderedLabels = new List<string>();
        var firstMeshOnly = entity.CategoryCode == 12;
        var decodeErrors = new List<string>();
        foreach (var asset in entity.Assets)
        {
            if (asset.Role != DdfFile.AssetRole.Mesh) continue;
            if (!World.AssetIndex.TryGetValue(asset.Hash, out var loc)) continue;
            var clp = loc.Clp;
            if (!clp.Directory.TryGetValue(loc.EntryLabel, out var meshEntry)) continue;

            // Wrap per-asset decode so a single bad asset (e.g. a format the
            // current decoder doesn't recognize) lands in the log instead of
            // aborting the rest of the entity's meshes.
            try
            {
                BitmapSource? texture = null;
                // Same mesh hash can appear in multiple entities with
                // different paired textures (cyrus skins, bottle-cap
                // variants, etc.), so prefer the per-entity pairing the
                // DDF parser already recorded. The parser stores it in two
                // directions depending on category: cat-12 (debris) puts
                // the shared-texture hash on the mesh asset; other
                // categories put the mesh hash on the texture asset.
                LmpFile.EntryInfo? pairedTex = null;
                LmpFile pairedTexClp = clp;
                uint? entityPairedTexHash = asset.PairedHash;
                if (entityPairedTexHash == null)
                {
                    foreach (var other in entity.Assets)
                    {
                        if (other.Role != DdfFile.AssetRole.Texture) continue;
                        if (other.PairedHash != asset.Hash) continue;
                        entityPairedTexHash = other.Hash;
                        break;
                    }
                }
                if (entityPairedTexHash is uint pairedHash
                    && World.AssetIndex.TryGetValue(pairedHash, out var texLoc)
                    && texLoc.Clp.Directory.TryGetValue(texLoc.EntryLabel, out var texEntry))
                {
                    pairedTex = texEntry;
                    pairedTexClp = texLoc.Clp;
                }
                pairedTex ??= FindSiblingTex(clp, loc.EntryLabel);
                if (pairedTex != null)
                {
                    try
                    {
                        texture = DecodeTexture(GetEntryData(pairedTexClp, pairedTex).Span);
                    }
                    catch (Exception ex)
                    {
                        decodeErrors.Add($"  TEX decode of paired texture for {loc.EntryLabel} failed: {ex.GetType().Name}: {ex.Message}");
                    }
                }

                var uvW = texture?.PixelWidth ?? 256;
                var uvH = texture?.PixelHeight ?? 256;
                var vif = new Model(VifDecoder.Decode(
                    new StringLogger(),
                    GetEntryData(clp, loc.EntryLabel, meshEntry).Span,
                    uvW, uvH));

                meshParts.Add((vif, texture));
                renderedLabels.Add(loc.EntryLabel);
                if (firstMeshOnly) break;
            }
            catch (Exception ex)
            {
                decodeErrors.Add($"  VIF decode of {loc.EntryLabel} failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        var dump = DumpEntityRecord(entity);
        if (decodeErrors.Count > 0)
        {
            dump += "\nDecode errors:\n" + string.Join("\n", decodeErrors);
        }
        if (extraLog != null)
        {
            dump += "\n" + extraLog;
        }
        LogText = dump;
        DetailsTitle = "Entity record";

        if (meshParts.Count > 0)
        {
            // Show the first part's texture in the texture view as a hint.
            SelectedNodeImage = meshParts[0].texture as WriteableBitmap;
            _modelViewModel.SetCompositeModel(meshParts);
            MainWindow.SetViewportText(ContentView.Model, entity.Name,
                meshParts.Count > 1 ? $"{meshParts.Count} meshes: {string.Join(", ", renderedLabels)}" : "");
            RequestCameraReset(ContentView.Model);

            if (showViews)
            {
                var views = new List<ContentView> { ContentView.Model, ContentView.Details };
                if (SelectedNodeImage != null) views.Add(ContentView.Texture);
                ShowViews(ContentView.Model, views.ToArray());
            }
        }
        else
        {
            SelectedNodeImage = null;
            _modelViewModel.Texture = null;
            _modelViewModel.AnimData = null;
            _modelViewModel.VifModel = null;
            MainWindow.SetViewportText(ContentView.Model, entity.Name + " (no model)", "");
            if (showViews) ShowViews(ContentView.Details, ContentView.Details);
        }
    }

    /// <summary>
    /// Look up the BoS level texture atlas. Tries two strategies:
    ///   1. Hash "&lt;entity_name&gt;.tex" directly — covers BAR, T_GAZ, GARDEN,
    ///      etc. where the CLP and asset names match.
    ///   2. Fallback: locate the sibling "&lt;entity&gt;_T.CLP" archive and pick
    ///      its largest entry — covers cases where the CLP name is a short
    ///      code but the asset is the full word (WARE_1 → warehouse_1.tex,
    ///      TUTOR → tutorial.tex). The .tex is always the biggest of the 2–3
    ///      entries in a _T.CLP (they hold .tex / .hsh / .vat where .hsh is
    ///      always tiny and .vat is medium).
    /// </summary>
    private static WorldTexFile? LoadBosLevelTex(World world, string entityName)
    {
        var lowerName = entityName.Trim().ToLowerInvariant();

        var hash = BosNameTable.Hash(lowerName + ".tex");
        if (world.AssetIndex.TryGetValue(hash, out var loc)
            && loc.Clp.Directory.TryGetValue(loc.EntryLabel, out var entry))
        {
            var bytes = new byte[entry.Length];
            Buffer.BlockCopy(loc.Clp.FileData, entry.StartOffset, bytes, 0, entry.Length);
            return new WorldTexFile(world.EngineVersion, bytes, lowerName + ".tex");
        }

        var siblingName = entityName.Trim().ToUpperInvariant() + "_T.CLP";
        foreach (var clp in world.LoadedClps)
        {
            if (!string.Equals(clp.Name, siblingName, StringComparison.OrdinalIgnoreCase)) continue;
            // The .tex is always the biggest entry in a _T.CLP.
            string? bestKey = null;
            var bestSize = 0;
            foreach (var (key, info) in clp.Directory)
            {
                if (info.Length > bestSize) { bestSize = info.Length; bestKey = key; }
            }
            if (bestKey != null)
            {
                var info = clp.Directory[bestKey];
                var bytes = new byte[info.Length];
                Buffer.BlockCopy(clp.FileData, info.StartOffset, bytes, 0, info.Length);
                return new WorldTexFile(world.EngineVersion, bytes, bestKey);
            }
        }
        return null;
    }

    /// <summary>
    /// Decode a cat-8 entity's type-5 (Other-role) asset as a BoS world file
    /// and surface it in the Level view. Returns false if the entity has no
    /// usable Other reference — in which case the caller falls through to the
    /// regular mesh/log path.
    /// </summary>
    private bool TryRenderCat8World(DdfFile.EntityRecord entity)
    {
        if (World == null) return false;
        // The world-layout slot is the cat-8 type-5 reference. We attributed
        // it as AssetRole.Other in the DDF parser. There can be multiple
        // Other-role assets (types 5/6/7), so try each in turn.
        foreach (var asset in entity.Assets)
        {
            if (asset.Role != DdfFile.AssetRole.Other) continue;
            if (!World.AssetIndex.TryGetValue(asset.Hash, out var loc)) continue;
            if (!loc.Clp.Directory.TryGetValue(loc.EntryLabel, out var entry)) continue;

            var data = loc.Clp.FileData.AsSpan(entry.StartOffset, entry.Length);
            // Quick header sanity-check before paying the parse cost: a
            // real WorldFileHeader has a small NumberOfElements at +0
            // and an ElementArrayStart at +0x24 inside the file.
            if (data.Length < 0x68) continue;
            var ne = BitConverter.ToInt32(data.Slice(0, 4));
            var eas = BitConverter.ToInt32(data.Slice(0x24, 4));
            var wtoo = BitConverter.ToInt32(data.Slice(0x64, 4));
            if (ne <= 0 || ne > 8000 || eas < 100 || eas >= data.Length) continue;
            if (wtoo < 100 || wtoo >= data.Length) continue;

            // Derive the level texture atlas from the *archive* the world
            // file lives in (e.g. LAB_1B.CLP → lab_1b.tex / LAB_1B_T.CLP),
            // NOT from the entity SDB name. With our recursive SDB scan,
            // an entity like "Vault Lab 1, mutated" (which lives in
            // GTEXT.SDB) wins the SDB lookup race over the level ID
            // "LAB_1b" (in LAB_1B.SDB / GLOBAL.SDB), and the localized
            // display name doesn't match any CLP archive name. Falling
            // back to the CLP filename matches what the .world dispatch
            // does and finds the right atlas.
            var levelKey = Path.GetFileNameWithoutExtension(loc.Clp.Name);
            var bytes = data.ToArray();
            LogText = DumpEntityRecord(entity);
            DetailsTitle = "Entity record";
            _ = ShowPreviewWorldAsync(entity.Name, levelKey, bytes,
                onFailure: ex => RenderEntityMeshes(entity, showViews: true,
                    $"Cat-8 world decode failed for asset 0x{asset.Hash:X8}: {ex.GetType().Name}: {ex.Message}"));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Build a human-readable text dump of a DDF entity record: header info,
    /// asset list with names where known, and the populated float / int slots
    /// in the record body. Used as the Details preview when an entity is
    /// selected so parameter-only records (emitters, AI, lights, beam effects)
    /// are legible and asset-bearing entities also expose their gameplay
    /// stats.
    /// </summary>
    private string DumpEntityRecord(DdfFile.EntityRecord entity)
    {
        var sb = new StringBuilder();
        sb.AppendFormat("Entity: {0}\n", entity.Name);
        sb.AppendFormat("  SDB hash:      0x{0:X8}\n", entity.SdbHash);
        sb.AppendFormat("  Category:      {0}\n", entity.CategoryCode);
        sb.AppendFormat("  Record offset: 0x{0:X}\n", entity.RecordOffset);

        if (entity.Assets.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Assets:");
            foreach (var a in entity.Assets)
            {
                var name = BosNameTable.Get(a.Hash);
                var nameStr = name != null ? $"  '{name}'" : "";
                var pair = a.PairedHash.HasValue ? $"  paired→0x{a.PairedHash.Value:X8}" : "";
                sb.AppendFormat("  {0,-9} 0x{1:X8}{2}{3}\n", a.Role, a.Hash, nameStr, pair);
            }
        }

        var ddf = World?.WorldDdf;
        if (ddf != null && entity.RecordOffset + 0x14 <= ddf.FileData.Length)
        {
            var size = (int)BitConverter.ToUInt32(ddf.FileData, entity.RecordOffset + 0x10);
            size = Math.Min(size, ddf.FileData.Length - entity.RecordOffset);
            if (size > 0x14)
            {
                sb.AppendLine();
                sb.AppendFormat("Record body ({0} bytes total, showing non-zero u32/float pairs from +0x14):\n", size);
                for (var off = 0x14; off + 4 <= size; off += 4)
                {
                    var u = BitConverter.ToUInt32(ddf.FileData, entity.RecordOffset + off);
                    if (u == 0) continue;
                    var f = BitConverter.ToSingle(ddf.FileData, entity.RecordOffset + off);
                    var i = (int)u;
                    var floatStr = (Math.Abs(f) > 0.0001f && Math.Abs(f) < 1e10f) ? f.ToString("F4") : "—";
                    sb.AppendFormat("  +0x{0:X3}  u32=0x{1:X8} ({2,11})  float={3}\n", off, u, i, floatStr);
                }
            }
        }
        return sb.ToString();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Archive entries
    // ─────────────────────────────────────────────────────────────────────────

    private void OnLmpEntrySelected(LmpEntryTreeViewModel lmpEntry)
    {
        var lmpFile = lmpEntry.LmpFileProperty;
        EntryData data;
        if (lmpFile.Directory.TryGetValue(lmpEntry.Label, out var entry))
        {
            data = GetEntryData(lmpFile, lmpEntry.Label, entry);
        }
        else if (lmpFile.IsAdded(lmpEntry.Label) && lmpFile.GetEntryBytes(lmpEntry.Label) is { } added)
        {
            data = new EntryData(added, 0, added.Length); // added since the file was opened
        }
        else
        {
            ShowDetails($"{lmpEntry.Label}\n\nThis entry is no longer in the archive directory.", "Missing entry");
            ShowViews(ContentView.Details, ContentView.Details);
            return;
        }

        var ext = (Path.GetExtension(lmpEntry.Label) ?? "").ToLower();

        // Selecting an .anm directly under a DDF entity should preview the
        // clip on the entity's composite mesh, not on whatever model happened
        // to be loaded last (a sibling sub-mesh, a different entity, or
        // nothing — in which case the .anm path would otherwise fall through
        // to the skeleton-only view). Rebuild the composite first so the
        // subsequent AnimData assignment lands on the right meshes.
        if (ext == ".anm" && lmpEntry.Parent is DdfEntityTreeViewModel entityNode)
        {
            OnDdfEntitySelected(entityNode, showViews: false);
        }

        try
        {
            DispatchLmpEntry(lmpFile, data, lmpEntry, ext);
        }
        catch (Exception ex)
        {
            LogText = $"Failed to decode {lmpEntry.Label} as {ext}: {ex.GetType().Name}: {ex.Message}\n\n"
                      + HexDumpStart(data);
            DetailsTitle = "Decode failed";
            _showsHexDump = true;
            ShowViews(ContentView.Details, ContentView.Details);
        }
    }

    /// <summary>For a model of EQUIPMNT.LMP: where it's held and its effect points (null for other archives).</summary>
    private static string? HeldModelFacts(LmpFile lmp, ReadOnlySpan<byte> data)
    {
        if (lmp is ClpFile || !Path.GetFileNameWithoutExtension(lmp.Name).Equals("EQUIPMNT", StringComparison.OrdinalIgnoreCase)) return null;
        var vif = data.ToArray();
        if (ArmorModel.Problem(vif) != null) return null;
        var model = new ArmorModel(vif);
        return $"{HeldModel.Describe(vif)}\nModel: {model.VertexCount:N0} vertices in {model.Chunks.Count} chunks, VU program {model.Program}, " +
               $"{vif.Length:N0} bytes (EQUIPMNT.LMP stays in memory in every level).\n" +
               "Right-click it for Export Model as glTF, Import Model from glTF, Recolour, Reshape and Copy as a New Model.";
    }

    private static LmpFile.EntryInfo? FindSiblingTex(LmpFile lmp, string vifLabel)
    {
        // Strongest signal: ask the DDF for the specific texture hash that
        // shares this mesh's asset record. When an entity has several variants
        // (e.g. multiple Bottle Caps drops, each with its own mesh+texture),
        // each variant binds the right texture to the right mesh.
        if (lmp is ClpFile clp &&
            clp.TexturePairResolver != null &&
            clp.HashByLabel.TryGetValue(vifLabel, out var meshHash))
        {
            var paired = clp.TexturePairResolver(meshHash);
            if (paired.HasValue)
            {
                foreach (var (key, info) in lmp.Directory)
                {
                    if (!key.EndsWith(".tex")) continue;
                    if (clp.HashByLabel.TryGetValue(key, out var texHash) && texHash == paired.Value)
                    {
                        return info;
                    }
                }
            }
        }

        // Legacy BGDA naming convention — same basename, .tex extension.
        var legacy = Path.GetFileNameWithoutExtension(vifLabel) + ".tex";
        if (lmp.Directory.TryGetValue(legacy, out var byBasename)) return byBasename;

        // EQUIPMNT.LMP's set pickups (pk…_boot, _glov, _helm) share their set's pk…_acc.tex
        if (HeldTexture.NameFor(vifLabel, lmp.Directory.ContainsKey) is { } held && lmp.Directory.TryGetValue(held, out var heldTex))
            return heldTex;

        // Last resort: any .tex with the same entity-name token.
        var vifEntity = ExtractEntityToken(vifLabel);
        if (vifEntity == null) return null;
        foreach (var (key, info) in lmp.Directory)
        {
            if (!key.EndsWith(".tex")) continue;
            if (ExtractEntityToken(key) == vifEntity) return info;
        }
        return null;
    }

    private static string? ExtractEntityToken(string label)
    {
        var dot = label.LastIndexOf('.');
        return dot > 0 ? label.Substring(0, dot) : label;
    }

    private void OnSdbSelected(SdbTreeViewModel node)
    {
        var sdb = node.SdbFile;
        var sb = new StringBuilder();
        sb.AppendFormat("{0}\nString database — {1} records.\n", sdb.Name, sdb.Records.Count);
        sb.AppendLine();
        sb.AppendLine("  slot   stored hash   string");
        sb.AppendLine("  -----  -----------   ------------------------------------------------");
        foreach (var rec in sdb.Records)
        {
            var preview = rec.Text ?? "<missing string>";
            if (preview.Length > 96) preview = preview.Substring(0, 93) + "...";
            preview = preview.Replace('\r', ' ').Replace('\n', ' ');
            sb.AppendFormat("  {0,5}  0x{1:X8}    {2}\n", rec.Slot, rec.Hash, preview);
        }
        LogText = sb.ToString();
        DetailsTitle = "String table";
        ShowViews(ContentView.Details, ContentView.Details);
    }

    private static string DescribeVag(string label, byte[] data, int offset, int length)
    {
        var sb = new StringBuilder();
        sb.AppendLine(label);
        if (length < 0x40)
        {
            sb.AppendLine("VAG file is too short to read header.");
            return sb.ToString();
        }
        // VAG header is big-endian.
        var version = (data[offset + 4] << 24) | (data[offset + 5] << 16) | (data[offset + 6] << 8) | data[offset + 7];
        var dataSize = (data[offset + 0xC] << 24) | (data[offset + 0xD] << 16) | (data[offset + 0xE] << 8) | data[offset + 0xF];
        var sampleRate = (data[offset + 0x10] << 24) | (data[offset + 0x11] << 16) | (data[offset + 0x12] << 8) | data[offset + 0x13];
        var name = new StringBuilder();
        for (var i = 0; i < 16 && data[offset + 0x20 + i] != 0; i++) name.Append((char)data[offset + 0x20 + i]);
        sb.AppendFormat("VAG (PS2 ADPCM audio)\n");
        sb.AppendFormat("  Internal name: {0}\n", name);
        sb.AppendFormat("  Version:       0x{0:X8}\n", version);
        sb.AppendFormat("  Sample rate:   {0} Hz\n", sampleRate);
        sb.AppendFormat("  Data size:     {0} bytes ({1:F1} KB)\n", dataSize, dataSize / 1024.0);
        sb.AppendFormat("  File size:     {0} bytes\n", length);
        return sb.ToString();
    }

    private static string DescribeNameTable(string label, byte[] data, int offset, int length)
    {
        var sb = new StringBuilder();
        sb.AppendLine(label);
        sb.AppendFormat("32-byte name table, {0} records\n\n", length / 32);
        for (var i = 0; i < length; i += 32)
        {
            var name = new StringBuilder();
            for (var j = 0; j < 32 && i + j < length; j++)
            {
                var b = data[offset + i + j];
                if (b == 0) break;
                name.Append(b >= 0x20 && b < 0x7f ? (char)b : '.');
            }
            if (name.Length == 0) continue;
            sb.AppendFormat("  {0:D4}: {1}\n", i / 32, name);
        }
        return sb.ToString();
    }

    /// <summary>
    /// The start of an entry as a hex dump, as many bytes as the Hex dump
    /// length setting allows, after a line saying how much of the entry it is.
    /// </summary>
    private static string HexDumpStart(EntryData data)
    {
        var length = Math.Min(data.Length, App.HexDumpLengthSetting);
        var extent = length == data.Length
            ? $"All {data.Length:N0} bytes:"
            : $"First {length:N0} of {data.Length:N0} bytes (change how many in Settings):";
        return $"{extent}\n\n{HexDump(data.Data, data.Offset, length)}";
    }

    private static string HexDump(byte[] data, int offset, int length)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < length; i += 16)
        {
            sb.AppendFormat("{0:X8}: ", offset + i);
            for (var j = 0; j < 16 && i + j < length; j++)
            {
                sb.AppendFormat("{0:X2} ", data[offset + i + j]);
            }
            sb.Append(' ');
            for (var j = 0; j < 16 && i + j < length; j++)
            {
                var b = data[offset + i + j];
                sb.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    /// <summary>
    /// A level archive's objects as they will be saved: the Level view's own list when it holds that level (its edits
    /// reach the archive only when committed), else the archive's objects.ob. Null when it has none.
    /// </summary>
    private IReadOnlyList<ObjectData>? LevelObjectsOf(LmpFile lmpFile) =>
        ReferenceEquals(_levelViewModel.WorldNode?.LmpFileProperty, lmpFile)
            ? _levelViewModel.ObjectManager.Objects.ToList()
            : BgdaLevelObjects.Read(lmpFile);

    /// <summary>
    /// Adds objects to a level archive (the Code view's Talking prop template adds its PushTrigger): through the Level
    /// view, as one step it can undo, when it holds that level; otherwise into the archive's objects.ob, where the Level
    /// view finds them when it opens the level. Null when they were added, else why not.
    /// </summary>
    private string? AddObjectsToLevelOf(LmpFile lmpFile, IReadOnlyList<ObjectData> objects)
    {
        if (ReferenceEquals(_levelViewModel.WorldNode?.LmpFileProperty, lmpFile))
        {
            if (!_levelViewModel.IsEditable) return "the level can't be edited";
            _levelViewModel.AddObjectsToLevel(objects);
            return null;
        }

        if (!BgdaLevelObjects.Append(lmpFile, objects)) return $"{lmpFile.Name} has no objects.ob";
        MainWindow.UpdateTitle();
        return null;
    }

    /// <summary>
    /// The editor for a script or cutscene entry: the one already open for it
    /// while the entry still holds the bytes it last wrote (so its undo
    /// history survives switching away), otherwise a new one.
    /// </summary>
    private T GetEntryEditor<T>(LmpFile lmpFile, string entryName, Func<Action, T> create)
        where T : EntryEditorViewModel
    {
        if (_entryEditors.TryGetValue((lmpFile, entryName), out var cached) && cached is T editor && editor.IsCurrent)
        {
            editor.RefreshSaved();
            return editor;
        }

        T? created = null;
        created = create(() => OnEntryEdited(created!));
        _entryEditors[(lmpFile, entryName)] = created;
        return created;
    }

    /// <summary>
    /// The animations the open file's cutscenes can use: those of the GOB's archives and of the separate archive
    /// files (.lmp) in its folder and in the data folder of the settings, which hold the characters. Read once.
    /// </summary>
    private CutsceneAnimationCatalog CutsceneAnimationsOfFile()
    {
        if (_cutsceneAnimations != null) return _cutsceneAnimations;
        var world = World;
        if (world == null) return CutsceneAnimationCatalog.Empty;
        _cutsceneAnimations = CutsceneAnimationCatalog.Read(world.WorldGob,
            new[] { world.DataPath, App.Settings.Get("Files.DataPath", "") });
        return _cutsceneAnimations;
    }

    /// <summary>The level the last cutscene's preview was drawn in, when the Level view doesn't hold it: reading a large one takes a while.</summary>
    private (LmpFile Level, byte[] Bytes, DecodedWorld World)? _cutsceneLevel;

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<WorldData, ElementGeometryCache> _cutsceneGeometry = new();

    /// <summary>
    /// What the preview of a cutscene draws: the level the cutscene is in, as it is now. Its pieces and objects are the Level view's when that holds the
    /// level, with changes not saved yet; otherwise they are read from the archive.
    /// </summary>
    private async Task<CutsceneSet> CutsceneSetOf(LmpFile archive)
    {
        var world = World ?? throw new InvalidOperationException("no file is open");
        string? WorldEntryOf(LmpFile lmp)
        {
            lmp.EnsureDirectory();
            return lmp.EffectiveEntryNames().FirstOrDefault(n => n.EndsWith(".world", StringComparison.OrdinalIgnoreCase));
        }

        // a cutscene is in its level's own archive; one that isn't is played in the GOB's level
        var level = WorldEntryOf(archive) != null ? archive : world.WorldGob?.Directory.Values.FirstOrDefault(l => WorldEntryOf(l) != null) ?? archive;
        var objects = LevelObjectsOf(level);
        WorldData? data = null;
        var geometry = new ElementGeometryCache();
        if (ReferenceEquals(_levelViewModel.WorldNode?.LmpFileProperty, level) && _levelViewModel.WorldNode?.WorldData is { } open)
        {
            data = open;
            geometry = _cutsceneGeometry.GetValue(open, _ => new ElementGeometryCache());
        }
        else if (WorldEntryOf(level) is { } entry)
        {
            var bytes = level.PendingEdits.TryGetValue(entry, out var pending) ? pending : level.FileData;
            if (_cutsceneLevel is not { } last || !ReferenceEquals(last.Level, level) || !ReferenceEquals(last.Bytes, bytes))
            {
                var decoded = await DecodeWorldAsync(world, Path.GetFileNameWithoutExtension(level.Name), level.GetEntryBytes(entry)!);
                last = (level, bytes, decoded);
                _cutsceneLevel = last;
            }

            (data, geometry) = (last.World.Data, last.World.Geometry);
        }

        var elements = data?.WorldElements.Where(e => !e.IsDeleted).ToList();
        return await Task.Run(() => CutsceneSet.Make(world, level, objects, elements, data, geometry));
    }

    /// <summary>An entry editor changed its entry: update the title, tree markers and the Details text.</summary>
    private void OnEntryEdited(EntryEditorViewModel editor)
    {
        NotifyIsArchiveDirty();
        if (editor is ScriptEditorViewModel script)
        {
            ShowAddedEntry(script.Archive, script.SourceEntryName);
            ShowAddedEntry(script.Archive, script.OtherSourceEntryName);
        }

        if (!ReferenceEquals(editor, ActiveEntryEditor) || SelectedNode is not LmpEntryTreeViewModel) return;

        try
        {
            var bytes = editor.CurrentBytes();
            LogText = editor switch
            {
                CutsceneEditorViewModel => CutDecoder.Decode(bytes, 0, bytes.Length).Disassemble(),
                DialogueEditorViewModel dialogue => dialogue.Describe(),
                TextEditorViewModel text => text.Describe(),
                _ => ScrDecoder.Decode(bytes, 0, bytes.Length).Disassemble()
            };
        }
        catch (Exception ex)
        {
            LogText = $"Couldn't decode the edited entry: {ex.Message}";
        }
    }

    /// <summary>
    /// Lists an entry an editor added to an archive (the Code view's source), or stops listing it when undo took it
    /// back.
    /// </summary>
    private void ShowAddedEntry(LmpFile lmp, string entryName)
    {
        var node = RootNodes.OfType<LmpTreeViewModel>()
            .Concat(RootNodes.OfType<GobTreeViewModel>().SelectMany(g => g.Children.OfType<LmpTreeViewModel>()))
            .FirstOrDefault(n => ReferenceEquals(n.LmpFileProperty, lmp));

        if (node == null) return;
        if (lmp.FindDirectoryName(entryName) is { } listed)
        {
            // Already in the opened file: it can only have been taken out, or put back.
            node.Children.FirstOrDefault(c => c.Label == listed)?.RefreshState();
            return;
        }

        if (lmp.IsAdded(entryName)) node.ShowAddedEntry(entryName);
        else node.RemoveEntryNode(entryName);
    }

    /// <summary>
    /// The archive model the Model view shows. <c>Chosen</c>: the user selected it, rather than it being put up for an
    /// animation. Only holds while the Model view still has <c>Model</c>.
    /// </summary>
    private sealed record EntryModel(LmpFile Archive, string Name, Model Model, bool Chosen);

    private EntryModel? _entryModel;

    /// <summary>How many bones each model looked at uses (Model.CountBones), by its bytes: an edited model has new ones.</summary>
    private readonly Dictionary<(byte[] Data, int Offset), int> _modelBones = new();

    /// <summary>Most models decoded to find the one an animation is for (a DDF game's archive can hold hundreds).</summary>
    private const int MaxModelsTried = 24;

    /// <summary>Decodes a model of an archive with the texture that goes with it, and puts it in the Model view.</summary>
    private void ShowEntryModel(LmpFile lmpFile, string name, EntryData data, StringLogger log, bool chosen)
    {
        var pairedTex = FindSiblingTex(lmpFile, name);
        SelectedNodeImage = pairedTex != null ? DecodeTexture(GetEntryData(lmpFile, pairedTex).Span) : null;
        _modelViewModel.AnimData = null;
        _modelViewModel.VifModel = null;   // so the last model doesn't stay up if this one can't be decoded
        _modelViewModel.Texture = SelectedNodeImage;
        // VifDecoder divides UV coords by (textureDim * 16). With dim 0 we get
        // NaN UVs and WPF silently drops the geometry; fall back to 256 so the
        // Model viewer can paint with the checkerboard brush instead.
        Model model = new(VifDecoder.Decode(log, data.Span, SelectedNodeImage?.PixelWidth ?? 256,
            SelectedNodeImage?.PixelHeight ?? 256));
        _modelViewModel.VifModel = model;
        _entryModel = new EntryModel(lmpFile, name, model, chosen);
    }

    /// <summary>
    /// Puts the model an animation is for in the Model view: the one the user last selected if it is of the same archive
    /// and fits the animation's skeleton, else the likeliest of the archive (<see cref="AnimationModels"/>). Returns false
    /// when the archive has no model that fits.
    /// </summary>
    private bool ShowModelOf(LmpFile lmpFile, string animation, AnimData animData)
    {
        var shown = _entryModel is { } m && ReferenceEquals(m.Model, _modelViewModel.VifModel) &&
                    ReferenceEquals(m.Archive, lmpFile) ? m : null;
        if (shown is { Chosen: true } && AnimationModels.Fits(shown.Model.CountBones(), animData.NumBones)) return true;

        var entries = new Dictionary<string, EntryData>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in lmpFile.EffectiveEntryNames().Where(n => n.EndsWith(".vif", StringComparison.OrdinalIgnoreCase)))
        {
            if (lmpFile.Directory.TryGetValue(name, out var info)) entries[name] = GetEntryData(lmpFile, name, info);
            else if (lmpFile.GetEntryBytes(name) is { } added) entries[name] = new EntryData(added, 0, added.Length);
        }

        var candidates = AnimationModels
            .Likeliest(animation, entries.Select(e => (e.Key, e.Value.Length)).ToList())
            .Take(MaxModelsTried)
            .Select(name => new AnimationModels.Candidate(name, BonesOf(entries[name]), entries[name].Length))
            .ToList();
        if (AnimationModels.Pick(animation, animData.NumBones, candidates) is not { } best) return false;
        if (shown != null && string.Equals(shown.Name, best, StringComparison.OrdinalIgnoreCase)) return true;

        ShowEntryModel(lmpFile, best, entries[best], new StringLogger(), chosen: false);
        return true;
    }

    private int BonesOf(EntryData vif)
    {
        if (_modelBones.TryGetValue((vif.Data, vif.Offset), out var bones)) return bones;
        try
        {
            bones = new Model(VifDecoder.Decode(new StringLogger(), vif.Span, 256, 256)).CountBones();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            bones = 0;   // not a model it can read, so not one to show
        }

        return _modelBones[(vif.Data, vif.Offset)] = bones;
    }

    private void DispatchLmpEntry(LmpFile lmpFile, EntryData data, LmpEntryTreeViewModel lmpEntry, string ext)
    {
        switch (ext)
        {
            case ".tex":
            case ".etex":
            {
                SelectedNodeImage = DecodeTexture(data.Span);
                if (SelectedNodeImage == null)
                {
                    throw new InvalidDataException("The texture decoder didn't recognise this data.");
                }
                ShowViews(ContentView.Texture, ContentView.Texture);
                break;
            }
            case ".vif":
            {
                StringLogger log = new();
                ShowEntryModel(lmpFile, lmpEntry.Label, data, log, chosen: true);

                var decodeLog = log.ToString();
                var held = HeldModelFacts(lmpFile, data.Span);
                LogText = held != null ? held + (decodeLog.Length > 0 ? "\n\nDecoder log:\n" + decodeLog : "")
                    : decodeLog.Length > 0 ? decodeLog : null;
                DetailsTitle = held != null ? "Held model" : "Decoder log";

                MainWindow.SetViewportText(ContentView.Model, lmpEntry.Label, "");
                RequestCameraReset(ContentView.Model);

                var views = new List<ContentView> { ContentView.Model };
                if (SelectedNodeImage != null) views.Add(ContentView.Texture);
                if (LogText != null) views.Add(ContentView.Details);
                ShowViews(ContentView.Model, views.ToArray());
                break;
            }
            case ".anm":
            {
                var animData = AnmDecoder.Decode(World?.EngineVersion ?? EngineVersion, data.Span);
                _skeletonViewModel.AnimData = animData;
                LogText = animData.ToString();
                DetailsTitle = "Animation data";

                // A clip under a DDF entity plays on the entity's meshes (put up by OnLmpEntrySelected);
                // any other on a model of its own archive.
                var shownBefore = _modelViewModel.VifModel;
                var own = lmpEntry.Parent is DdfEntityTreeViewModel
                    ? _modelViewModel.VifModel is { } entity && AnimationModels.Fits(entity.CountBones(), animData.NumBones)
                    : ShowModelOf(lmpFile, lmpEntry.Label, animData);
                // An archive of clips alone: the model picked last from another archive of this file can still be
                // posed on the Model view, but isn't what is shown first, as it may not be the one they are for.
                var borrowed = !own && _entryModel is { Chosen: true } picked &&
                               ReferenceEquals(picked.Model, _modelViewModel.VifModel) &&
                               AnimationModels.Fits(picked.Model.CountBones(), animData.NumBones);
                if (own || borrowed)
                {
                    _modelViewModel.AnimData = animData;
                    var shown = _entryModel is { } entryModel && ReferenceEquals(entryModel.Model, _modelViewModel.VifModel)
                        ? entryModel : null;
                    MainWindow.SetViewportText(ContentView.Model, shown?.Name ?? lmpEntry.Parent?.Label,
                        lmpEntry.Label + (borrowed ? $" (the model is from {shown?.Archive.Name})" : ""));
                    if (!ReferenceEquals(shownBefore, _modelViewModel.VifModel)) RequestCameraReset(ContentView.Model);
                }
                else
                {
                    // Nothing it can move: don't leave another file's model up, bent by this one's bones.
                    _modelViewModel.AnimData = null;
                    _modelViewModel.Texture = null;
                    _modelViewModel.VifModel = null;
                }

                MainWindow.SetViewportText(ContentView.Skeleton, lmpEntry.Label, "");
                RequestCameraReset(ContentView.Skeleton);
                var animationViews = new List<ContentView> { ContentView.Skeleton, ContentView.Details };
                if (own || borrowed) animationViews.Add(ContentView.Model);
                ShowViews(own ? ContentView.Model : ContentView.Skeleton, usePreferred: !borrowed, animationViews.ToArray());
                break;
            }
            case ".ob":
            {
                var objects = ObDecoder.Decode(data.Data, data.Offset, data.Length);

                StringBuilder sb = new();
                foreach (var obj in objects)
                {
                    sb.AppendFormat("Name: {0}\n", obj.Name);
                    sb.AppendFormat("I6: {0}\n", obj.I6.ToString("X4"));
                    sb.AppendFormat("Floats: {0},{1},{2}\n", obj.Floats[0], obj.Floats[1], obj.Floats[2]);
                    foreach (var prop in obj.Properties)
                    {
                        sb.AppendFormat("Property: {0}\n", prop);
                    }

                    sb.Append('\n');
                }

                LogText = sb.ToString();
                DetailsTitle = $"Object list — {Plural.Of(objects.Count, "object")}";
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            }
            case ".scr":
            {
                DetailsTitle = "Script disassembly";
                try
                {
                    LogText = ScrDecoder.Decode(data.Data, data.Offset, data.Length).Disassemble();
                }
                catch (Exception ex) when (EngineVersion == EngineVersion.DarkAlliance && ex is not OutOfMemoryException)
                {
                    // The Script and Code views read the script their own way: a disassembly that fails doesn't keep them shut.
                    LogText = $"{lmpEntry.Label} couldn't be disassembled: {ex.GetType().Name}: {ex.Message}\n\n" + HexDumpStart(data);
                    DetailsTitle = "Couldn't disassemble the script";
                    _showsHexDump = true;
                }

                // The script format (and so the editor) is Dark Alliance's.
                if (EngineVersion == EngineVersion.DarkAlliance && World != null)
                {
                    ScriptEditor = GetEntryEditor(lmpFile, lmpEntry.Label, changed => new ScriptEditorViewModel(
                        World, lmpFile, lmpEntry.Label, GameTools.IsAvailable(GameTools.ScriptRewards, _selectedGame),
                        changed, GameTextOfFile(), () => LevelObjectsOf(lmpFile),
                        objects => AddObjectsToLevelOf(lmpFile, objects)));
                    // A level without a script (most have an empty script.scr) starts in the Code view.
                    ShowViews(data.Length == 0 ? ContentView.Code : ContentView.Script, ContentView.Script,
                        ContentView.Code, ContentView.Details);
                }
                else
                {
                    ShowViews(ContentView.Details, ContentView.Details);
                }

                break;
            }
            case ".bgs":
            {
                // The Code view's source of a level script (ntsc_script.bgs, or pal_script.bgs for the US game).
                var source = ScriptSource.Read(data.Span.ToArray());
                LogText = source != null
                    ? $"// The source the Code view compiled into {ScriptSource.ScriptEntryFor(lmpEntry.Label)}." +
                      " Edit it there: select the script and open the Code view.\n\n" + source.Text
                    : HexDump(data.Data, data.Offset, Math.Min(data.Length, 4096));
                DetailsTitle = "Script source";
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            }
            case ".cut":
            {
                var scene = CutDecoder.Decode(data.Data, data.Offset, data.Length);
                LogText = scene.Disassemble();
                DetailsTitle = "Cutscene";
                // The cutscene format (and so the editor) is Dark Alliance's.
                if (EngineVersion == EngineVersion.DarkAlliance && World != null)
                {
                    CutsceneEditor = GetEntryEditor(lmpFile, lmpEntry.Label,
                        changed => new CutsceneEditorViewModel(World, lmpFile, lmpEntry.Label, changed, CutsceneAnimationsOfFile, () => CutsceneSetOf(lmpFile)));
                    ShowViews(ContentView.Cutscene, ContentView.Cutscene, ContentView.Details);
                }
                else
                {
                    ShowViews(ContentView.Details, ContentView.Details);
                }

                break;
            }
            case ".dbin":
            {
                // The dialogue tree format (and so the editor) is Dark Alliance's.
                if (EngineVersion == EngineVersion.DarkAlliance && World != null)
                {
                    var editor = GetEntryEditor(lmpFile, lmpEntry.Label,
                        changed => new DialogueEditorViewModel(World, lmpFile, lmpEntry.Label, changed, GameTextOfFile()));
                    DialogueEditor = editor;
                    var described = editor.Describe();
                    LogText = described.Length > 0 ? described : HexDump(data.Data, data.Offset, Math.Min(data.Length, 4096));
                    DetailsTitle = "Dialogue tree";
                    ShowViews(ContentView.Dialogue, ContentView.Dialogue, ContentView.Details);
                }
                else
                {
                    LogText = HexDump(data.Data, data.Offset, Math.Min(data.Length, 4096));
                    DetailsTitle = "Dialogue tree";
                    ShowViews(ContentView.Details, ContentView.Details);
                }

                break;
            }
            case ".uni":
            {
                // A text table: every language's file of it opens the same editor (keyed by its English file).
                if (EngineVersion == EngineVersion.DarkAlliance && World != null)
                {
                    var english = TextEditorViewModel.EnglishEntryOf(lmpFile, lmpEntry.Label);
                    var editor = GetEntryEditor(lmpFile, english,
                        changed => new TextEditorViewModel(World, lmpFile, lmpEntry.Label, changed));
                    TextEditor = editor;
                    LogText = editor.Describe();
                    DetailsTitle = editor.IsGameText ? "Game text" : "Text table";
                    ShowViews(ContentView.Text, ContentView.Text, ContentView.Details);
                }
                else
                {
                    LogText = HexDump(data.Data, data.Offset, Math.Min(data.Length, 4096));
                    DetailsTitle = "Text";
                    ShowViews(ContentView.Details, ContentView.Details);
                }

                break;
            }
            case ".bin":
            {
                var dialog = DialogDecoder.Decode(data.Data, data.Offset, data.Length);
                StringBuilder sb = new();

                foreach (var obj in dialog)
                {
                    sb.AppendFormat("Name: {0}\n", obj.Name);
                    sb.AppendFormat("Start offset in VA File: 0x{0:x}\n", obj.StartOffsetInVAFile);
                    sb.AppendFormat("Length: 0x{0:x}\n", obj.Length);
                    sb.Append('\n');
                }

                LogText = sb.ToString();
                DetailsTitle = "Dialog table";
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            }
            case ".vag":
                LogText = DescribeVag(lmpEntry.Label, data.Data, data.Offset, data.Length);
                DetailsTitle = "Audio";
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            case ".names":
                LogText = DescribeNameTable(lmpEntry.Label, data.Data, data.Offset, data.Length);
                DetailsTitle = "Name table";
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            case ".adpcm":
                LogText = $"{lmpEntry.Label}\nRaw PS2 ADPCM stream (header-less VAG body).\n  {data.Length} bytes = {data.Length / 16} frames = {data.Length * 28 / 16} samples\n\n"
                          + HexDump(data.Data, data.Offset, Math.Min(data.Length, 128));
                DetailsTitle = "Audio";
                ShowViews(ContentView.Details, ContentView.Details);
                break;
            case ".world":
            {
                // A .world reached through a DDF entity (BoS): read-only preview.
                // Derive the texture atlas from the parent CLP's name. The
                // user typically opens e.g. "BAR.CLP" — the matching atlas is
                // "bar.tex" living in BAR_T.CLP, hashable via BosNameTable.
                var levelName = Path.GetFileNameWithoutExtension(lmpFile.Name);
                _ = ShowPreviewWorldAsync(lmpEntry.Label, levelName, data.Span.ToArray(),
                    onFailure: ex => ShowFailure($"Couldn't decode {lmpEntry.Label}", ex, replaceViews: true));
                break;
            }
            default:
                LogText = $"{lmpEntry.Label}\nNo decoder for extension '{ext}'. {HexDumpStart(data)}";
                DetailsTitle = "Hex dump";
                _showsHexDump = true;
                ShowViews(ContentView.Details, ContentView.Details);
                break;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Levels
    // ─────────────────────────────────────────────────────────────────────────

    private sealed record DecodedWorld(WorldData Data, ElementGeometryCache Geometry, string Summary);

    /// <summary>
    /// Decodes a level and builds its element geometry on a worker thread.
    /// Everything handed back is frozen, so the UI thread can use it directly.
    /// </summary>
    private async Task<DecodedWorld> DecodeWorldAsync(World world, string levelName, byte[] bytes)
    {
        await _decodeGate.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                WorldFileDecoder decoder = world.EngineVersion switch
                {
                    EngineVersion.ReturnToArms or EngineVersion.JusticeLeagueHeroes => new WorldFileV2Decoder(),
                    // BoS stores 80-byte element records (BGDA: 56), so it needs its own decoder.
                    EngineVersion.BrotherhoodOfSteel => new WorldFileV1BoSDecoder(),
                    _ => new WorldFileV1Decoder()
                };

                var texFile = world.WorldTex;
                if (world.EngineVersion == EngineVersion.BrotherhoodOfSteel)
                {
                    texFile = LoadBosLevelTex(world, levelName) ?? texFile;
                }

                var worldData = decoder.Decode(bytes, texFile);

                // Textures and mesh lists (Point3DCollection & co.) were created
                // on this worker thread: freeze them so the UI thread may use them
                // (and so texture materials can be cached).
                FreezeWorld(worldData, texFile);

                var geometry = ElementGeometryCache.BuildFor(worldData);
                return new DecodedWorld(worldData, geometry, LevelSummary.Describe(worldData));
            });
        }
        finally
        {
            _decodeGate.Release();
        }
    }

    /// <summary>Freezes a decoded level's pictures and meshes, so that another thread than the one that made them may use them.</summary>
    internal static void FreezeWorld(WorldData worldData, WorldTexFile? texFile)
    {
        texFile?.FreezeCachedBitmaps();
        foreach (var element in worldData.WorldElements)
        {
            if (element.Texture is { IsFrozen: false, CanFreeze: true } texture) texture.Freeze();
            FreezeMeshes(element.Model);
        }
    }

    private static void FreezeMeshes(Model? model)
    {
        if (model == null) return;
        foreach (var mesh in model.MeshList)
        {
            Freeze(mesh.Positions);
            Freeze(mesh.Normals);
            Freeze(mesh.TextureCoordinates);
            Freeze(mesh.TriangleIndices);
        }

        static void Freeze(object list)
        {
            if (list is System.Windows.Freezable { IsFrozen: false, CanFreeze: true } freezable) freezable.Freeze();
        }
    }

    private async Task OnWorldEntrySelectedAsync(WorldFileTreeViewModel node)
    {
        var world = World;
        if (world == null) return;

        // Already decoded this session: show it as-is. Re-decoding the original
        // bytes would discard in-memory edits and the undo history.
        if (node.WorldData != null)
        {
            ShowWorld(node, null, null);
            return;
        }

        if (!_decoding.Add(node)) return;   // a decode for this node is in flight

        var version = _selectionVersion;
        var lmpFile = node.LmpFileProperty;
        if (!lmpFile.Directory.TryGetValue(node.Label, out var entry))
        {
            _decoding.Remove(node);
            return;
        }

        // Decode the archive's original bytes: the level editor's commit path
        // (WorldElementPatcher) patches relative to them.
        var bytes = new byte[entry.Length];
        Buffer.BlockCopy(lmpFile.FileData, entry.StartOffset, bytes, 0, entry.Length);

        // Show an empty Level view under the progress overlay rather than the
        // previous item's content.
        _levelViewModel.SetWorld(null, null);
        ShowViews(ContentView.Level, ContentView.Level);
        SetBusy($"Decoding {node.Label}…");
        var stopwatch = Stopwatch.StartNew();
        DecodedWorld decoded;
        try
        {
            decoded = await DecodeWorldAsync(world, Path.GetFileNameWithoutExtension(lmpFile.Name), bytes);
        }
        catch (Exception ex)
        {
            ClearBusy();
            if (version == _selectionVersion)
            {
                ShowFailure($"Couldn't decode {node.Label}", ex, replaceViews: true);
            }
            return;
        }
        finally
        {
            _decoding.Remove(node);
        }

        ClearBusy();
        if (!ReferenceEquals(World, world)) return;   // file closed meanwhile

        node.WorldData = decoded.Data;
        node.ReloadChildren();
        StatusText = $"Decoded {node.Label} — {Plural.Of(decoded.Data.WorldElements.Count, "element")} in {stopwatch.ElapsedMilliseconds:N0} ms";

        // The user may have moved on while this ran; the level stays cached on
        // the node and appears instantly when they come back.
        if (!ReferenceEquals(_selectedNode, node) || version != _selectionVersion)
        {
            _pendingGeometry[node] = decoded.Geometry;
            return;
        }

        ShowWorld(node, decoded.Geometry, decoded.Summary);
    }

    // Geometry built for a level that finished decoding after the user moved on.
    private readonly Dictionary<WorldFileTreeViewModel, ElementGeometryCache> _pendingGeometry = new();

    private void ShowWorld(WorldFileTreeViewModel node, ElementGeometryCache? geometry, string? summary)
    {
        if (World == null || node.WorldData == null) return;

        if (geometry == null && _pendingGeometry.Remove(node, out var pending))
        {
            geometry = pending;
        }

        var alreadyShown = ReferenceEquals(_levelViewModel.WorldNode, node) &&
                           ReferenceEquals(_levelViewModel.WorldData, node.WorldData);
        if (!alreadyShown)
        {
            World.WorldData = node.WorldData;
            _levelViewModel.SetWorld(node, node.WorldData, geometry);
            RequestCameraReset(ContentView.Level);
        }

        WarnIfLevelTexturesMissing();
        LogText = summary ?? LevelSummary.Describe(node.WorldData);
        DetailsTitle = "Level data";
        MainWindow.SetViewportText(ContentView.Level, node.Label, LevelSummary.Count(node.WorldData));
        ShowViews(ContentView.Level, ContentView.Level, ContentView.Details);
    }

    private static string CompanionTexName(World world) => Path.GetFileNameWithoutExtension(world.Name) + ".TEX";

    // The file we last warned about, so the warning shows once per opened file.
    private World? _missingTexturesWarned;

    /// <summary>
    /// A GOB's level textures live in the .TEX file beside it. Without it every
    /// surface gets the placeholder pattern, which looks like a bug unless said.
    /// </summary>
    private void WarnIfLevelTexturesMissing()
    {
        var world = World;
        if (world?.WorldGob == null || world.WorldTex != null || ReferenceEquals(_missingTexturesWarned, world)) return;

        _missingTexturesWarned = world;
        Notifications.Warning("Level textures not found",
            $"{CompanionTexName(world)} isn't next to {world.Name}, so surfaces use a placeholder pattern.");
    }

    /// <summary>Decodes and shows a level that can't be edited (BoS DDF / cat-8 entity).</summary>
    private async Task ShowPreviewWorldAsync(string title, string levelName, byte[] bytes,
        Action<Exception> onFailure)
    {
        var world = World;
        if (world == null) return;
        var version = _selectionVersion;

        _levelViewModel.SetWorld(null, null);
        ShowViews(ContentView.Level, ContentView.Level, ContentView.Details);
        SetBusy($"Decoding {title}…");
        DecodedWorld decoded;
        try
        {
            decoded = await DecodeWorldAsync(world, levelName, bytes);
        }
        catch (Exception ex)
        {
            ClearBusy();
            if (version == _selectionVersion) onFailure(ex);
            return;
        }

        ClearBusy();
        if (version != _selectionVersion || !ReferenceEquals(World, world)) return;

        world.WorldData = decoded.Data;
        _levelViewModel.SetWorld(null, decoded.Data, decoded.Geometry);

        // Clear the model viewport so a previously-selected character mesh
        // doesn't overlap visually.
        _modelViewModel.VifModel = null;
        _modelViewModel.Texture = null;
        _modelViewModel.AnimData = null;
        SelectedNodeImage = null;

        LogText = string.IsNullOrEmpty(LogText) ? decoded.Summary : LogText + "\n" + decoded.Summary;
        DetailsTitle ??= "Level data";
        MainWindow.SetViewportText(ContentView.Level, title, Plural.Of(decoded.Data.WorldElements.Count, "element"));
        RequestCameraReset(ContentView.Level);
        ShowViews(ContentView.Level, ContentView.Level, ContentView.Details);
    }

    private void OnWorldElementSelected(WorldElementTreeViewModel worldElementModel)
    {
        // Make sure the Level view is showing this element's level (another
        // level may be on screen if several are expanded in the tree).
        if (worldElementModel.Parent is WorldFileTreeViewModel worldNode &&
            worldNode.WorldData != null &&
            !ReferenceEquals(_levelViewModel.WorldNode, worldNode))
        {
            World!.WorldData = worldNode.WorldData;
            _levelViewModel.SetWorld(worldNode, worldNode.WorldData, null);
            MainWindow.SetViewportText(ContentView.Level, worldNode.Label, LevelSummary.Count(worldNode.WorldData));
            RequestCameraReset(ContentView.Level);
        }

        // Keep the element's model available in the Model view (switch to the
        // Model view to inspect it in isolation).
        SelectedNodeImage = worldElementModel.WorldElement.Texture;
        _modelViewModel.Texture = SelectedNodeImage;
        _modelViewModel.AnimData = null;
        _modelViewModel.VifModel = worldElementModel.WorldElement.Model;
        MainWindow.SetViewportText(ContentView.Model, worldElementModel.Label, "");
        RequestCameraReset(ContentView.Model);

        // Drive the Level editor: selecting the element here makes its move +
        // rotate gizmos and the properties panel follow the tree (LevelView
        // observes these two properties). Clearing SelectedObject keeps the
        // selection unambiguous (object-vs-element).
        _levelViewModel.SelectedObject = null;
        _levelViewModel.SelectedElement = worldElementModel;

        // Show the Level view so the gizmo is on screen. We deliberately do NOT
        // reset its camera here — that would throw away the user's current
        // viewpoint on every tree click.
        MainWindow.SetViewportText(ContentView.Level, worldElementModel.Label, "");
        var views = new List<ContentView> { ContentView.Level };
        if (_modelViewModel.VifModel != null) views.Add(ContentView.Model);
        if (SelectedNodeImage != null) views.Add(ContentView.Texture);
        ShowViews(ContentView.Level, views.ToArray());
    }

    // ─────────────────────────────────────────────────────────────────────────
    // YAK / HDR-DAT children
    // ─────────────────────────────────────────────────────────────────────────

    private void OnYakChildElementSelected(YakChildTreeViewItem childEntry, bool resetCamera = true)
    {
        // The child as it is now, with any edit (Armour menu), not the bytes the file was opened with.
        var child = childEntry.Value;
        SelectedNodeImage = DecodeTexture(child.Tex);
        StringLogger log = new();
        _modelViewModel.Texture = SelectedNodeImage;
        _modelViewModel.AnimData = null;
        Model model = new(VifDecoder.Decode(
            log,
            child.Vif,
            SelectedNodeImage?.PixelWidth ?? 0,
            SelectedNodeImage?.PixelHeight ?? 0));

        string? facts = null;
        if (childEntry.YakFile.EngineVersion == EngineVersion.DarkAlliance)
        {
            // Armour: drawn on the character's own body and hair (the model view's figure button)
            ArmourScene.Wearer? wearer = null;
            string? problem = null;
            if (ArmourScene.ShowWearer) wearer = ArmourScene.Find(childEntry.ChildIndex, World?.DataPath, out problem);
            if (wearer != null)
            {
                var parts = new List<(Model, BitmapSource?)> { (model, SelectedNodeImage) };
                parts.AddRange(ArmourScene.Parts(wearer, childEntry.EntryIndex, child.Vif));
                _modelViewModel.SetCompositeModel(parts);
            }
            else
            {
                _modelViewModel.VifModel = model;
            }

            facts = ArmourFacts(childEntry) + "\n" + WhoMayWearLine(childEntry) + "\n" +
                    ArmourScene.Describe(wearer, childEntry.EntryIndex, problem, ArmourScene.ShowWearer) + ".";
        }
        else
        {
            _modelViewModel.VifModel = model;
        }

        ShowModelWithLog(log, childEntry.Label + " of " + (childEntry.Parent as YakTreeViewItem)?.Label, facts,
            resetCamera);
    }

    /// <summary>Draws the selected armour piece again (its wearer switched on or off), keeping the camera.</summary>
    internal void RefreshArmourModel()
    {
        if (SelectedNode is YakChildTreeViewItem child) OnYakChildElementSelected(child, resetCamera: false);
    }

    /// <summary>
    /// Who may wear the child's entry (ArmourWhoMayWear.DetailsLine): its items and their heroes, from the executable WorldExplorer
    /// remembers (or SLES_506.72 next to the game's data), read once and again only when it changes.
    /// </summary>
    private string WhoMayWearLine(YakChildTreeViewItem node)
    {
        var dataFolders = new[] { World?.DataPath, App.Settings.Get("Files.DataPath", "") };
        var path = LevelItemPropCheck.FindExecutable(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), dataFolders, out _);
        if (path == null)
        {
            return ArmourWhoMayWear.DetailsLine(null, null, "There's no executable to read it from: open yours in Executable Tuning, " +
                                                            "or keep SLES_506.72 (US: SLUS_200.35) next to the game's data.", null, node.EntryIndex, node.ChildIndex);
        }

        var (exe, error) = LevelItemPropCheck.LoadExecutable(path);
        if (exe == null)
            return ArmourWhoMayWear.DetailsLine(null, null, $"{path} can't be read: {error}", null, node.EntryIndex, node.ChildIndex);
        var names = LevelItemPropCheck.LoadNames(dataFolders.Append(Path.GetDirectoryName(path)));
        return ArmourWhoMayWear.DetailsLine(exe, Path.GetFileName(path), null, names, node.EntryIndex, node.ChildIndex);
    }

    /// <summary>What ARMOR.YAK says about the child: its slot and buffer, size, texture, model and hidden body parts.</summary>
    private static string ArmourFacts(YakChildTreeViewItem node)
    {
        var child = node.Value;
        var slot = ArmorYakInfo.SlotOf(node.EntryIndex);
        var capacity = ArmorYakInfo.Capacity(slot);
        var read = ArmorYakInfo.ReadSize(child.Length);
        var text = new StringBuilder();
        text.AppendLine($"Entry {node.EntryIndex}: {ArmorYakInfo.EntryName(node.EntryIndex)}, worn by the {ArmorYakInfo.Characters[node.ChildIndex].ToLowerInvariant()}");
        text.AppendLine(slot == ArmorSlot.Unknown
            ? $"Added entry: the item pointing at it decides the slot. {read:N0} bytes are read; the body buffer holds {capacity:N0}."
            : $"Slot: {slot.ToString().ToLowerInvariant()}. {read:N0} bytes are read into a {capacity:N0}-byte buffer" +
              (read > capacity ? " — TOO BIG: it would overwrite the next buffer." : "."));
        try
        {
            var m = new ArmorModel(child.Vif);
            var t = new ArmorTexture(child.Tex);
            text.AppendLine($"Model: {m.VertexCount:N0} vertices in {m.Chunks.Count} chunks, VU program {m.Program}" +
                            ((m.Flags & 0x10) != 0 ? " (metal)" : ""));
            text.AppendLine($"Texture: {t.Width}×{t.Height}, 256 colours" +
                            (t.Coverage().All(x => x) ? "" : "; only the parts the model uses are stored"));
            text.AppendLine($"Hides the wearer's: {ArmorYakInfo.MaskText(m.HiddenBodyParts, node.ChildIndex)}");
            text.AppendLine($"Enchant glow: {ArmorYakInfo.GlowText(m.Glows, node.EntryIndex)}.");
        }
        catch (ArgumentException ex)
        {
            text.AppendLine($"Couldn't read the child: {ex.Message}");
        }

        if (node.ChildIndex == 3)
        {
            text.AppendLine("Class 3: the game's file fills this child with copies of the dwarf's models.");
        }

        return text.ToString().TrimEnd();
    }

    private void OnHdrDatChildElementSelected(HdrDatChildTreeViewItem childEntry)
    {
        SelectedNodeImage = DecodeTexture(childEntry.CacheFile.FileData.AsSpan()[childEntry.Value.TexOffset..]);
        StringLogger log = new();
        _modelViewModel.Texture = SelectedNodeImage;
        _modelViewModel.AnimData = null;
        Model model = new(VifDecoder.Decode(
            log,
            childEntry.CacheFile.FileData.AsSpan()
                .Slice(childEntry.Value.VifOffset, childEntry.Value.VifLength),
            SelectedNodeImage?.PixelWidth ?? 0,
            SelectedNodeImage?.PixelHeight ?? 0));
        _modelViewModel.VifModel = model;

        ShowModelWithLog(log, childEntry.Label + " of " + (childEntry.Parent as HdrDatTreeViewItem)?.Label);
    }

    private void ShowModelWithLog(StringLogger log, string title, string? facts = null, bool resetCamera = true)
    {
        var decodeLog = log.ToString();
        LogText = facts != null
            ? decodeLog.Length > 0 ? facts + "\n\nDecoder log\n" + decodeLog : facts
            : decodeLog.Length > 0 ? decodeLog : null;
        DetailsTitle = facts != null ? "Armour" : "Decoder log";

        MainWindow.SetViewportText(ContentView.Model, title, "");
        if (resetCamera) RequestCameraReset(ContentView.Model);

        var views = new List<ContentView> { ContentView.Model };
        if (SelectedNodeImage != null) views.Add(ContentView.Texture);
        if (LogText != null) views.Add(ContentView.Details);
        ShowViews(ContentView.Model, views.ToArray());
    }

    private void RequestCameraReset(ContentView view) => MainWindow.RequestCameraReset(view);
}
