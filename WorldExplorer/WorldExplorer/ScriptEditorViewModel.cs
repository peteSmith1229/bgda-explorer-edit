using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>
/// The Script view: every call a script makes to the engine, with its
/// arguments. Changing a value writes the script straight into the archive's
/// pending edits, so the next save (Ctrl+S) puts it in the GOB, and adds a
/// step to this script's undo history. The Code view (<see cref="Code"/>)
/// compiles source into the same script, keeping the source in the level's
/// archive (<see cref="SourceEntryName"/>) as a step of the same history.
/// </summary>
public sealed class ScriptEditorViewModel : EntryEditorViewModel
{
    private readonly ListCollectionView _callsView;

    private const string CompiledNote = "Written by the Code view: change it there and compile again.";

    private readonly string? _entryReadOnlyReason;
    private readonly Func<string, int, string?>? _gameText;
    private readonly Func<IReadOnlyList<ObjectData>?>? _levelObjects;
    private readonly Func<IReadOnlyList<ObjectData>, string?>? _addLevelObjects;
    private EditableScript? _script;
    private bool _isEmpty;
    private byte[]? _nextScript;
    private byte[]? _nextSource;
    private Dictionary<(int Address, int Index), string>? _savedValues;
    private ScriptFunctionItem? _selectedFunction;
    private string _filterText = "";

    /// <param name="changed">Called after the entry's bytes change (title, tree markers, disassembly).</param>
    /// <param name="gameText">GTEXT's text of a key (key, language), to check the keys the code uses.</param>
    /// <param name="levelObjects">The level's objects as they will be saved (null when it has none), for the templates.</param>
    /// <param name="addLevelObjects">Adds objects to the level; null when added, else why not.</param>
    public ScriptEditorViewModel(World world, LmpFile archive, string entryName, bool showRewardTools, Action changed,
        Func<string, int, string?>? gameText = null, Func<IReadOnlyList<ObjectData>?>? levelObjects = null,
        Func<IReadOnlyList<ObjectData>, string?>? addLevelObjects = null)
        : base(world, archive, entryName, "script", changed)
    {
        ShowRewardTools = showRewardTools;
        _entryReadOnlyReason = ReadOnlyReason;
        _gameText = gameText;
        _levelObjects = levelObjects;
        _addLevelObjects = addLevelObjects;
        _callsView = new ListCollectionView(Calls) { Filter = item => IsShown((ScriptCallViewModel)item) };
        ClearFilterCommand = new RelayCommand(() => FilterText = "");
        Code = new ScriptCodeViewModel(this);
        Initialize();
    }

    /// <summary>The Code view: the script's source, compiled into it.</summary>
    public ScriptCodeViewModel Code { get; }

    /// <summary>The version of the game the level is for.</summary>
    internal BgdaVersion GameVersion => World.GameVersion;

    /// <summary>
    /// The archive entry the Code view keeps its source in: ntsc_script.bgs, or pal_script.bgs in a level for the US game (each game drops
    /// the other's entries).
    /// </summary>
    public string SourceEntryName => ScriptSource.EntryNameFor(EntryName, World.GameVersion);

    /// <summary>
    /// The entry the source would be in if the level were for the other version of the game, as in a level brought over from it. The source
    /// is read from there too, and moves to <see cref="SourceEntryName"/> when it is next written.
    /// </summary>
    internal string OtherSourceEntryName => ScriptSource.EntryNameFor(EntryName,
        World.GameVersion == BgdaVersion.Us ? BgdaVersion.Eu : BgdaVersion.Us);

    /// <summary>Why the Code view can't compile into this script, or null.</summary>
    internal string? CodeReadOnlyReason => _entryReadOnlyReason ??
                                           (_script == null && !_isEmpty ? ReadOnlyReason : null);

    /// <summary>The level's objects as they will be saved, or null when they aren't at hand.</summary>
    internal IReadOnlyList<ObjectData>? LevelObjects() => _levelObjects?.Invoke();

    /// <summary>Adds objects to the level: null when added, else why not.</summary>
    internal string? AddLevelObjects(IReadOnlyList<ObjectData> objects) =>
        _addLevelObjects == null ? "the level isn't open" : _addLevelObjects(objects);

    /// <summary>The source kept in the archive (null when there is none).</summary>
    internal ScriptSource? StoredSource() => ScriptSource.Read(Archive.GetEntryBytes(SourceEntryName)) ??
                                             ScriptSource.Read(Archive.GetEntryBytes(OtherSourceEntryName));

    /// <summary>The source is still where the other version of the game would have it, so this one keeps it in memory.</summary>
    internal bool SourceIsMisnamed => Archive.GetEntryBytes(SourceEntryName) == null &&
                                      ScriptSource.Read(Archive.GetEntryBytes(OtherSourceEntryName)) != null;

    /// <summary>Show the Edit Script Rewards / Insert Reward buttons (they exist for the selected game).</summary>
    public bool ShowRewardTools { get; }

    /// <summary>Every call, in code order.</summary>
    public ObservableCollection<ScriptCallViewModel> Calls { get; } = new();

    /// <summary>The calls in the selected function that match the filter.</summary>
    public ICollectionView CallsView => _callsView;

    public ObservableCollection<ScriptFunctionItem> Functions { get; } = new();

    public ScriptFunctionItem? SelectedFunction
    {
        get => _selectedFunction;
        set
        {
            if (!SetProperty(ref _selectedFunction, value)) return;
            RefreshView();
        }
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value ?? "")) return;
            OnPropertyChanged(nameof(IsFiltering));
            RefreshView();
        }
    }

    public bool IsFiltering => _filterText.Length > 0;

    public ICommand ClearFilterCommand { get; }

    /// <summary>"265 calls in 34 functions".</summary>
    public string Summary => _script == null
        ? ""
        : $"{Plural.Of(_script.Calls.Count, "call")} in {Plural.Of(_script.Functions.Count, "function")}";

    /// <summary>Shown when no calls are listed.</summary>
    public string EmptyText
    {
        get
        {
            if (_script == null) return "";
            var scope = _selectedFunction?.Name != null ? $" in {_selectedFunction.Title}" : "";
            if (IsFiltering) return $"No calls{scope} match \u201c{_filterText}\u201d.";
            return scope.Length > 0 ? "This function doesn't call the engine." : "This script doesn't call the engine.";
        }
    }

    public bool IsEmpty => _callsView.IsEmpty;

    /// <summary>Asks the view to bring a call into view (after undo or redo).</summary>
    public event Action<ScriptCallViewModel>? RevealRequested;

    protected override bool IsLoaded => _script != null || _isEmpty;

    protected override IEnumerable<EditValueViewModel> Values => Calls.SelectMany(c => c.Arguments);

    // ─────────────────────────────────────────────────────────────────────────
    // Editing
    // ─────────────────────────────────────────────────────────────────────────

    internal void Commit(ScriptArgumentViewModel item)
    {
        if (_script == null || IsReadOnly || !item.IsEditable) return;
        var draft = item.Draft;
        if (draft == item.Value)
        {
            item.ClearError();
            return;
        }

        var argument = item.Argument;
        try
        {
            if (argument.Kind == ScriptValueKind.Number)
            {
                if (!NumberText.TryParseInteger(draft, out var number))
                {
                    item.SetError("Enter a whole number, such as 250, -1 or 0xFA.");
                    return;
                }

                if (number == argument.Value)
                {
                    item.Refresh(); // "0x10" for 16: same value, show it the usual way
                    return;
                }

                Apply(item, () => _script.SetNumber(argument, number));
            }
            else
            {
                var problem = EditableScript.CheckText(draft);
                if (problem != null)
                {
                    item.SetError(problem);
                    return;
                }

                Apply(item, () => _script.SetText(argument, draft));
            }

            item.Refresh();
            UpdateTextRoom();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            item.SetError(ex.Message);
        }
    }

    protected override byte[] Serialize() => _nextScript ?? _script!.ToArray();

    protected override IEnumerable<string> CompanionEntries => new[] { SourceEntryName, OtherSourceEntryName };

    protected override IEnumerable<string> ObsoleteCompanions => new[] { OtherSourceEntryName };

    protected override IEnumerable<(string Entry, byte[] Bytes)> SerializeCompanions() =>
        _nextSource != null ? new[] { (SourceEntryName, _nextSource) } : Array.Empty<(string, byte[])>();

    // ─────────────────────────────────────────────────────────────────────────
    // Compiling (the Code view)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>What the compiler checks against this level: its dialogue files and text keys.</summary>
    private ScriptCompileOptions CompileOptions()
    {
        LevelText? text = null;
        try
        {
            text = LevelText.Read(Archive, _gameText);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Without the level's text, keys aren't checked.
        }

        return new ScriptCompileOptions
        {
            Version = World.GameVersion,
            FileExists = Archive.HasEntry,
            TextExists = text == null ? null : key => text.Get(key, 0) != null || text.IsGameText(key),
            AddedFlags = AddedFlags()
        };
    }

    /// <summary>
    /// The story flags the executable adds (More story flags), from the one the level view checks objects against; null when there is
    /// no executable to say.
    /// </summary>
    internal IReadOnlyList<string>? AddedFlags() =>
        LevelStoryFlags.Added(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), new[] { World.DataPath, App.Settings.Get("Files.DataPath", "") });

    /// <summary>Checks <paramref name="source"/> against the script without changing anything.</summary>
    internal ScriptBuildResult CheckSource(string source) =>
        ScriptBuild.Build(CurrentBytes(), source, StoredSource(), CompileOptions(), keepOldBuild: true);

    /// <summary>
    /// Compiles <paramref name="source"/> into the script, replacing the last build, and keeps the source in the
    /// archive: one undoable step.
    /// </summary>
    internal ScriptBuildResult CompileSource(string source, bool keepOldBuild)
    {
        var result = ScriptBuild.Build(CurrentBytes(), source, StoredSource(), CompileOptions(), keepOldBuild);
        if (result.Succeeded && CodeReadOnlyReason == null) Write(result.Script!, result.SourceEntry!);
        return result;
    }

    /// <summary>
    /// Takes the compiled code out of the script (the source stays in the archive); null when it was taken out,
    /// else why it can't be.
    /// </summary>
    internal string? RemoveBuild()
    {
        var stored = StoredSource();
        if (stored is not { HasBuild: true }) return "The script has no compiled code.";
        var script = ScriptBuild.Remove(CurrentBytes(), stored, out var problem);
        if (script == null || problem != null)
        {
            return (problem ?? "The script can't be read.") + " Undo that change first.";
        }

        Write(script, new ScriptSource { Text = stored.Text }.ToArray());
        return null;
    }

    private void Write(byte[] script, byte[] source)
    {
        _nextScript = script;
        _nextSource = source;
        try
        {
            Apply(Code, () => { });
        }
        finally
        {
            _nextScript = null;
            _nextSource = null;
        }

        Load(CurrentBytes());
        RefreshSaved();
    }

    /// <summary>Code typed and not compiled is kept in the archive with the file (not compiled) when it is saved.</summary>
    protected override void OnCommitAll()
    {
        if (!Code.IsModified || CodeReadOnlyReason != null) return;
        var stored = StoredSource() ?? new ScriptSource();
        ApplyCompanions(Code, new[] { (SourceEntryName, stored.WithUncompiledText(Code.Text.Replace("\r\n", "\n")).ToArray()) });
        Code.OnScriptLoaded();
    }

    /// <summary>The game's own functions of the script (not those the source added), for templates.</summary>
    internal IReadOnlyList<string> GameFunctionNames()
    {
        var bytes = CurrentBytes();
        if (bytes.Length == 0 || !ScriptImage.TryRead(bytes, out var image, out _)) return Array.Empty<string>();
        var added = StoredSource()?.AddedFunctions ?? new List<string>();
        return image!.Functions.Select(f => f.Name).Where(n => !added.Contains(n)).ToList();
    }

    protected override object? FirstChange() => Calls.SelectMany(c => c.Arguments).FirstOrDefault(a => a.IsModified);

    protected override void Reveal(object? focus)
    {
        if (focus is ScriptCodeViewModel) return; // a compile: the Code view shows the source it put back
        var call = focus is ScriptArgumentViewModel argument
            ? Calls.FirstOrDefault(c => c.Arguments.Contains(argument))
            : null;
        if (call != null) RevealRequested?.Invoke(call);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // State
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Reads <paramref name="bytes"/>, keeping the rows when the calls are the same ones.</summary>
    protected override void Load(byte[] bytes)
    {
        _isEmpty = bytes.Length == 0;
        if (!EditableScript.TryLoad(bytes, out var script, out var error))
        {
            _script = null;
            Calls.Clear();
            Functions.Clear();
            ReadOnlyReason = _entryReadOnlyReason ?? (_isEmpty
                ? "This level has no script yet. Write one in the Code view: compiling it makes the script."
                : $"This script can't be edited: {error} Its disassembly is in Details.");
            RefreshView();
            OnPropertyChanged(nameof(Summary));
            Code.OnScriptLoaded();
            return;
        }

        // The Code view's compiled functions are changed in their source.
        if (StoredSource() is { HasBuild: true } stored)
        {
            script.Protect(stored.BaseCode, stored.BaseCode + stored.BuildCode, CompiledNote);
        }

        ReadOnlyReason = _entryReadOnlyReason;

        var sameCalls = _script != null && _script.Calls.Count == script.Calls.Count &&
                        _script.Calls.Zip(script.Calls).All(p => p.First.Address == p.Second.Address &&
                                                                 p.First.Arguments.Count == p.Second.Arguments.Count);
        _script = script;
        if (sameCalls)
        {
            for (var i = 0; i < Calls.Count; i++) Calls[i].Rebind(script.Calls[i]);
        }
        else
        {
            Calls.Clear();
            foreach (var call in script.Calls)
            {
                var row = new ScriptCallViewModel(this, call);
                foreach (var argument in row.Arguments) Track(argument);
                Calls.Add(row);
            }

            BuildFunctions(script);
        }

        OnPropertyChanged(nameof(IsReadOnly));
        foreach (var argument in Calls.SelectMany(c => c.Arguments)) argument.Refresh();
        UpdateTextRoom();
        RefreshView();
        OnPropertyChanged(nameof(Summary));
        Code.OnScriptLoaded();
    }

    private void BuildFunctions(EditableScript script)
    {
        var counts = script.Calls.GroupBy(c => c.Function).ToDictionary(g => g.Key, g => g.Count());
        Functions.Clear();
        Functions.Add(new ScriptFunctionItem(null, "All functions", script.Calls.Count));
        foreach (var name in script.Functions.Distinct())
        {
            Functions.Add(new ScriptFunctionItem(name, name, counts.GetValueOrDefault(name)));
        }

        if (counts.ContainsKey(""))
        {
            Functions.Insert(1, new ScriptFunctionItem("", ScriptCallViewModel.TopLevel, counts[""]));
        }

        _selectedFunction = Functions[0];
        OnPropertyChanged(nameof(SelectedFunction));
    }

    /// <summary>Tells text arguments how much they can grow in place.</summary>
    private void UpdateTextRoom()
    {
        if (_script == null) return;
        foreach (var argument in Calls.SelectMany(c => c.Arguments))
        {
            if (argument.IsText) argument.SetRoom(_script.InPlaceLength(argument.Argument));
        }
    }

    protected override void ReadSaved(byte[] saved)
    {
        _savedValues = null; // the saved script can't be read: nothing to compare with
        if (!EditableScript.TryLoad(saved, out var script, out _)) return;

        _savedValues = new Dictionary<(int, int), string>();
        foreach (var argument in script.Calls.SelectMany(c => c.Arguments))
        {
            if (argument.Kind != ScriptValueKind.Computed)
            {
                _savedValues[(argument.Call.Address, argument.Index)] = ScriptArgumentViewModel.Format(argument);
            }
        }
    }

    protected override int MarkChanges()
    {
        var changes = 0;
        foreach (var argument in Calls.SelectMany(c => c.Arguments))
        {
            if (argument.IsComputed || _savedValues == null)
            {
                argument.SetSaved(null);
                continue;
            }

            // A value the saved script doesn't have at all shows as changed from "(none)".
            var saved = _savedValues.GetValueOrDefault((argument.Argument.Call.Address, argument.Argument.Index), "");
            argument.SetSaved(saved != argument.Value ? saved : null);
            if (argument.IsModified) changes++;
        }

        return changes;
    }

    private bool IsShown(ScriptCallViewModel call) =>
        (_selectedFunction?.Name == null || call.Call.Function == _selectedFunction.Name) &&
        (_filterText.Length == 0 || call.Matches(_filterText));

    private void RefreshView()
    {
        _callsView.Refresh();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }
}

/// <summary>An entry in the Script view's function list.</summary>
public sealed class ScriptFunctionItem
{
    public ScriptFunctionItem(string? name, string title, int callCount)
    {
        Name = name;
        Title = title;
        CallCount = callCount;
    }

    /// <summary>The function's name; null for "All functions".</summary>
    public string? Name { get; }

    public string Title { get; }
    public int CallCount { get; }
}

/// <summary>A row of the Script view: one engine call.</summary>
public sealed class ScriptCallViewModel : ObservableObject
{
    public const string TopLevel = "(top level)";

    public ScriptCallViewModel(ScriptEditorViewModel owner, ScriptCall call)
    {
        Call = call;
        Arguments = call.Arguments.Select(a => new ScriptArgumentViewModel(owner, a)).ToList();
    }

    public ScriptCall Call { get; private set; }

    public string Name => Call.Name;
    public string Function => Call.Function.Length > 0 ? Call.Function : TopLevel;
    public string Address => $"0x{Call.Address:X4}";
    public IReadOnlyList<ScriptArgumentViewModel> Arguments { get; }
    public bool HasArguments => Arguments.Count > 0;

    /// <summary>Why the call's values can't be changed, when they can't.</summary>
    public string? Note => Call.Note;

    public string ToolTip =>
        $"{Call.Name}({string.Join(", ", Arguments.Select(a => a.Name))})\nIn {Function}, at {Address}" +
        (Call.Note != null ? "\n\n" + Call.Note : "");

    internal void Rebind(ScriptCall call)
    {
        Call = call;
        for (var i = 0; i < Arguments.Count; i++) Arguments[i].Rebind(call.Arguments[i]);
    }

    internal bool Matches(string filter) =>
        Call.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
        Function.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
        Arguments.Any(a => a.Value.Contains(filter, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One argument of a call in the Script view, with the text being typed into it.</summary>
public sealed class ScriptArgumentViewModel : EditValueViewModel
{
    private readonly ScriptEditorViewModel _owner;
    private int _room;

    public ScriptArgumentViewModel(ScriptEditorViewModel owner, ScriptArgument argument)
    {
        _owner = owner;
        Argument = argument;
        Refresh();
    }

    public ScriptArgument Argument { get; private set; }

    public override string Name => Argument.Name;
    public override string Context => Argument.Call.Name;
    public bool IsText => Argument.Kind == ScriptValueKind.Text;
    public bool IsComputed => Argument.Kind == ScriptValueKind.Computed;
    public override bool IsEditable => Argument.IsEditable && !_owner.IsReadOnly;

    /// <summary>The value in the script, as it is typed: 750, fx.lmp, (variable).</summary>
    public override string Value => Format(Argument);

    protected override IEnumerable<string> Describe()
    {
        if (IsComputed)
        {
            yield return (Argument.Source == "computed"
                ? "Worked out when the script runs"
                : $"Read from a {Argument.Source} when the script runs") + ", so there's no fixed value to edit.";
        }
        else if (!IsEditable)
        {
            yield return Argument.Call.Note ?? "Read-only.";
        }
        else if (IsText)
        {
            yield return _room > 0
                ? $"Text. Up to {_room} characters fit in place; longer text is added to the end of the " +
                  "script's data."
                : "Text. Other code may share this text, so a change is stored as new text for this call only.";
            if (_room > 0 && Draft.Length > _room && Draft != Value)
            {
                yield return "This text is longer, so it will be added to the end of the script's data.";
            }
        }
        else
        {
            yield return "Whole number. Hexadecimal such as 0x1F works too.";
        }
    }

    public override void Commit() => _owner.Commit(this);

    internal static string Format(ScriptArgument argument) => argument.Kind switch
    {
        ScriptValueKind.Text => argument.Text ?? "",
        ScriptValueKind.Computed => $"({argument.Source})",
        _ => argument.Value.ToString(CultureInfo.InvariantCulture)
    };

    internal void Rebind(ScriptArgument argument) => Argument = argument;

    internal void SetRoom(int room)
    {
        if (_room == room) return;
        _room = room;
        RefreshToolTip();
    }
}
