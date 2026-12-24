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
/// The Code view: a level script's source in WorldExplorer's script language, compiled into the script.
/// Compiling is a step of the script's undo history (the script and its source together); the text being typed is
/// the view's own until then. Beside the code: the engine functions, the story flags, the level's own functions,
/// and templates that write code for common quest jobs.
/// </summary>
public sealed class ScriptCodeViewModel : ObservableObject
{
    private readonly ScriptEditorViewModel _owner;
    private readonly ListCollectionView _nativesView;
    private string _text = "";
    private string _storedText = "";
    private bool _hasBuild;
    private bool _storedIsCompiled = true;
    private string _status = "";
    private bool _statusIsError;
    private string _referenceFilter = "";
    private ScriptTemplate? _selectedTemplate;
    private string? _templateError;
    private int _caretLine = 1;
    private int _caretColumn = 1;

    public ScriptCodeViewModel(ScriptEditorViewModel owner)
    {
        _owner = owner;
        Natives = ScriptFunctions.All.Where(n => ScriptFunctions.IsIn(n.Name, owner.GameVersion))
            .Select(n => new ScriptNativeItem(n)).ToList();
        _nativesView = new ListCollectionView(Natives.ToList()) { Filter = item => Matches((ScriptNativeItem)item) };
        _nativesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ScriptNativeItem.Group)));
        var added = owner.AddedFlags();
        Flags = StoryFlags.ForPicking(added).Select(f => new StoryFlagItem(f, StoryFlags.Note(f, added))).ToList();

        CompileCommand = new RelayCommand(() => Compile(false), () => !IsReadOnly);
        CheckCommand = new RelayCommand(Check, () => !IsReadOnly);
        RemoveBuildCommand = new RelayCommand(RemoveBuild, () => !IsReadOnly && _hasBuild);
        InsertTemplateCommand = new RelayCommand(InsertTemplate, () => !IsReadOnly && _selectedTemplate != null);
        RevertTextCommand = new RelayCommand(() => Text = _storedText, () => IsModified);
        SelectedTemplate = Templates[0];
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The code
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The source being typed (as the box has it: its line ends aren't changed while typing).</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (!SetProperty(ref _text, value ?? "")) return;
            OnPropertyChanged(nameof(IsModified));
            OnPropertyChanged(nameof(NeedsCompiling));
            OnPropertyChanged(nameof(Title));
        }
    }

    /// <summary>The source differs from what was last compiled.</summary>
    public bool IsModified => _text.Replace("\r\n", "\n") != _storedText;

    /// <summary>"No code yet", "Compiled", "Changed since compiling", "Not compiled".</summary>
    public string Title => _storedText.Length == 0 && _text.Length == 0 ? "No code yet"
        : IsModified || !_storedIsCompiled ? _hasBuild ? "Changed since compiling" : "Not compiled"
        : _hasBuild ? "Compiled" : "Not compiled";

    /// <summary>The code differs from what is compiled into the script.</summary>
    public bool NeedsCompiling => IsModified || !_storedIsCompiled;

    /// <summary>Why the code can't be compiled into the script, or null.</summary>
    public string? ReadOnlyReason => _owner.CodeReadOnlyReason;

    public bool IsReadOnly => ReadOnlyReason != null;

    /// <summary>Where the source is kept.</summary>
    public string SourceNote =>
        _owner.SourceIsMisnamed
            ? $"The source is in {_owner.OtherSourceEntryName} in {_owner.Archive.Name}, a name the {VersionName} game keeps in " +
              $"memory. It moves to {_owner.SourceEntryName}, which takes no memory in the game, when you next compile."
            : $"The source is kept in {_owner.SourceEntryName} in {_owner.Archive.Name}. The {VersionName} game drops entries named " +
              $"{ScriptSource.EntryPrefix(_owner.GameVersion)}… when it loads the level, so the source takes no memory in the game.";

    private string VersionName => _owner.GameVersion == BgdaVersion.Us ? "US" : "EU";

    public ICommand CompileCommand { get; }
    public ICommand CheckCommand { get; }
    public ICommand RemoveBuildCommand { get; }
    public ICommand RevertTextCommand { get; }

    /// <summary>Errors and warnings of the last check or compile.</summary>
    public ObservableCollection<ScriptDiagnosticItem> Diagnostics { get; } = new();

    public bool HasDiagnostics => Diagnostics.Count > 0;

    /// <summary>What the last compile, check or template did.</summary>
    public string Status
    {
        get => _status;
        private set
        {
            if (SetProperty(ref _status, value)) OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => _status.Length > 0;

    public bool StatusIsError
    {
        get => _statusIsError;
        private set => SetProperty(ref _statusIsError, value);
    }

    /// <summary>"Ln 12, Col 5".</summary>
    public string CaretText => string.Create(CultureInfo.InvariantCulture, $"Ln {_caretLine}, Col {_caretColumn}");

    /// <summary>The view reports where the caret is.</summary>
    public void SetCaret(int line, int column)
    {
        _caretLine = line;
        _caretColumn = column;
        OnPropertyChanged(nameof(CaretText));
    }

    /// <summary>Asks the view to put the caret at a line and column (1-based) and show it.</summary>
    public event Action<int, int>? GoToRequested;

    /// <summary>Asks the view to insert text at the caret.</summary>
    public event Action<string>? InsertRequested;

    /// <summary>Asks the view to show the end of the code (after a template was added there).</summary>
    public event Action? EndRequested;

    /// <summary>Asks a yes/no question (title, message); null or false is no.</summary>
    public Func<string, string, bool>? Confirm { get; set; }

    public void GoTo(ScriptDiagnosticItem? item)
    {
        if (item != null) GoToRequested?.Invoke(item.Line, item.Column);
    }

    /// <summary>The script was read again (opened, compiled, undone, redone, reverted).</summary>
    internal void OnScriptLoaded()
    {
        var stored = _owner.StoredSource();
        var storedText = (stored?.Text ?? "").Replace("\r\n", "\n");
        var wasModified = IsModified;
        _hasBuild = stored is { HasBuild: true };
        _storedIsCompiled = stored?.TextIsCompiled ?? true;
        _storedText = storedText;
        // Text typed and not compiled stays; otherwise the view follows the source kept in the archive.
        if (!wasModified) _text = storedText;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsModified));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(NeedsCompiling));
        OnPropertyChanged(nameof(ReadOnlyReason));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(SourceNote));
        RefreshLevelFunctions(stored);
        CommandManager.InvalidateRequerySuggested();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Compiling
    // ─────────────────────────────────────────────────────────────────────────

    private void Compile(bool keepOldBuild)
    {
        if (IsReadOnly) return;
        ScriptBuildResult result;
        try
        {
            result = _owner.CompileSource(_text, keepOldBuild);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            SetStatus($"Couldn't compile: {ex.Message}", true);
            return;
        }

        ShowDiagnostics(result.Diagnostics);
        if (result.NeedsKeepingOldBuild)
        {
            var message = $"{result.Problem}\n\nCompiling now leaves the code compiled last time in the script, unused, " +
                          "and adds the new code after everything. Or cancel, and undo the change to the script first " +
                          "(the toolbar's Undo), so the new code can take the old one's place.\n\nCompile anyway?";
            if (Confirm?.Invoke("Compile into a changed script?", message) == true)
            {
                Compile(true);
                return;
            }

            SetStatus(result.Problem + " Nothing was compiled.", true);
            return;
        }

        if (!result.Succeeded)
        {
            var errors = result.Diagnostics.Count(d => !d.IsWarning);
            SetStatus(result.Problem ?? $"{Plural.Of(errors, "error")}: nothing was compiled. Double-click one to go to it.", true);
            if (result.Diagnostics.FirstOrDefault(d => !d.IsWarning) is { } first) GoToRequested?.Invoke(first.Line, first.Column);
            return;
        }

        var warnings = result.Diagnostics.Count(d => d.IsWarning);
        SetStatus(result.Summary + (warnings > 0 ? $" {Plural.Of(warnings, "warning")}." : "") +
                  " Save (Ctrl+S) to write it into the GOB; the toolbar's Undo takes the compile back.", false);
    }

    private void Check()
    {
        var result = _owner.CheckSource(_text);
        ShowDiagnostics(result.Diagnostics);
        if (result.Problem != null && !result.Succeeded && result.Compilation == null)
        {
            SetStatus(result.Problem, true);
            return;
        }

        var errors = result.Diagnostics.Count(d => !d.IsWarning);
        var warnings = result.Diagnostics.Count - errors;
        SetStatus(errors == 0
            ? warnings == 0 ? "No problems found." : $"No errors; {Plural.Of(warnings, "warning")}."
            : $"{Plural.Of(errors, "error")}{(warnings > 0 ? $" and {Plural.Of(warnings, "warning")}" : "")}.", errors > 0);
    }

    private void RemoveBuild()
    {
        if (Confirm?.Invoke("Take the compiled code out?",
                "The script goes back to how it was before the code was compiled into it: functions the code added are " +
                "taken out, and functions it replaced are the game's again. The source stays here.\n\nThe toolbar's Undo puts it back.") != true)
        {
            return;
        }

        var problem = _owner.RemoveBuild();
        SetStatus(problem ?? "The compiled code was taken out of the script; the source is kept.", problem != null);
    }

    private void ShowDiagnostics(IEnumerable<ScriptDiagnostic> diagnostics)
    {
        Diagnostics.Clear();
        foreach (var diagnostic in diagnostics) Diagnostics.Add(new ScriptDiagnosticItem(diagnostic));
        OnPropertyChanged(nameof(HasDiagnostics));
    }

    private void SetStatus(string status, bool isError)
    {
        Status = status;
        StatusIsError = isError;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Reference: engine functions, story flags, the level's functions
    // ─────────────────────────────────────────────────────────────────────────

    public IReadOnlyList<ScriptNativeItem> Natives { get; }

    /// <summary>The engine functions that match the filter, by group.</summary>
    public ICollectionView NativesView => _nativesView;

    public string ReferenceFilter
    {
        get => _referenceFilter;
        set
        {
            if (!SetProperty(ref _referenceFilter, value ?? "")) return;
            _nativesView.Refresh();
        }
    }

    private bool Matches(ScriptNativeItem item) =>
        _referenceFilter.Length == 0 ||
        item.Name.Contains(_referenceFilter, StringComparison.OrdinalIgnoreCase) ||
        item.Summary.Contains(_referenceFilter, StringComparison.OrdinalIgnoreCase) ||
        item.Group.Contains(_referenceFilter, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<StoryFlagItem> Flags { get; }

    /// <summary>The script's functions: the game's, and those the code adds or replaces.</summary>
    public ObservableCollection<LevelFunctionItem> LevelFunctions { get; } = new();

    private void RefreshLevelFunctions(ScriptSource? stored)
    {
        LevelFunctions.Clear();
        var bytes = _owner.CurrentBytes();
        if (bytes.Length == 0 || !ScriptImage.TryRead(bytes, out var image, out _)) return;
        foreach (var function in image!.Functions.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var note = stored is { HasBuild: true } && stored.AddedFunctions.Contains(function.Name) ? "your code"
                : stored is { HasBuild: true } && stored.ReplacedFunctions.ContainsKey(function.Name) ? "replaced by your code"
                : "";
            LevelFunctions.Add(new LevelFunctionItem(function.Name, note));
        }
    }

    /// <summary>Inserts a call to an engine function at the caret.</summary>
    public void InsertNative(ScriptNativeItem? item)
    {
        if (item == null || IsReadOnly) return;
        var arguments = item.Native.Parameters.Select(p => p.Kind == ScriptValueKind.Text ? "\"\"" : "0");
        InsertRequested?.Invoke($"{item.Name}({string.Join(", ", arguments)})");
    }

    /// <summary>Inserts a story flag's name, in quotes, at the caret.</summary>
    public void InsertFlag(StoryFlagItem? item)
    {
        if (item != null && !IsReadOnly) InsertRequested?.Invoke($"\"{item.Name}\"");
    }

    /// <summary>Inserts a call to one of the level's functions at the caret.</summary>
    public void InsertFunction(LevelFunctionItem? item)
    {
        if (item != null && !IsReadOnly) InsertRequested?.Invoke($"{item.Name}()");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Templates
    // ─────────────────────────────────────────────────────────────────────────

    public IReadOnlyList<ScriptTemplate> Templates => ScriptTemplates.All;

    public ScriptTemplate? SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            if (!SetProperty(ref _selectedTemplate, value)) return;
            TemplateFields.Clear();
            if (value != null)
            {
                var files = _owner.Archive.EffectiveEntryNames()
                    .Where(n => n.EndsWith(".dbin", StringComparison.OrdinalIgnoreCase)).ToList();
                var callNames = (_owner.LevelObjects() ?? Array.Empty<ObjectData>())
                    .Select(o => o.GetProperty("callName")).OfType<string>()
                    .Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                var added = _owner.AddedFlags();
                foreach (var templateField in value.Fields)
                    TemplateFields.Add(new TemplateFieldViewModel(templateField, files, callNames, added));
            }

            TemplateError = null;
        }
    }

    public ObservableCollection<TemplateFieldViewModel> TemplateFields { get; } = new();

    /// <summary>Why the template's fields can't be used, or null.</summary>
    public string? TemplateError
    {
        get => _templateError;
        private set => SetProperty(ref _templateError, value);
    }

    public ICommand InsertTemplateCommand { get; }

    private void InsertTemplate()
    {
        if (_selectedTemplate == null || IsReadOnly) return;
        var values = TemplateFields.ToDictionary(f => f.Field.Key, f => f.Value ?? "");
        TemplateError = _selectedTemplate.Check(values, _owner.AddedFlags());
        if (TemplateError != null) return;

        var gameFunctions = _owner.GameFunctionNames();
        var context = new ScriptTemplateContext
        {
            HasFunction = gameFunctions.Contains,
            Source = _text,
            Objects = _owner.LevelObjects(),
            Version = _owner.GameVersion
        };
        var code = _selectedTemplate.Generate(values, context);
        var levelEdit = _selectedTemplate.LevelEdit(values, context);
        var trimmed = _text.TrimEnd();
        Text = trimmed.Length == 0 ? code : trimmed + "\n\n" + code;
        EndRequested?.Invoke();

        // What the template adds to the level (Talking prop: the PushTrigger in front of the prop), and its notes.
        var status = $"Added the {_selectedTemplate.Title} template's code at the end.";
        var warn = levelEdit.Notes.Count > 0;
        if (levelEdit.ObjectsToAdd.Count > 0)
        {
            var what = string.Join("; ", levelEdit.ObjectsToAdd.Select(o =>
                $"{BgdaLevelCheck.Describe(o)} ({string.Join(" ", o.Properties)})"));
            var problem = _owner.AddLevelObjects(levelEdit.ObjectsToAdd);
            status += problem == null
                ? $" Added to the level: {what}. Move it in the Level view if the heroes can't stand there."
                : $" Couldn't add {what} to the level ({problem}): add it in the Level view.";
            warn |= problem != null;
        }

        foreach (var note in levelEdit.Notes) status += " " + note;
        SetStatus(status + " Read the code through, then compile (Ctrl+Shift+B).", warn);
    }
}

/// <summary>An error or warning in the Code view's list.</summary>
public sealed class ScriptDiagnosticItem
{
    public ScriptDiagnosticItem(ScriptDiagnostic diagnostic) => Diagnostic = diagnostic;

    public ScriptDiagnostic Diagnostic { get; }
    public int Line => Diagnostic.Line;
    public int Column => Diagnostic.Column;
    public bool IsWarning => Diagnostic.IsWarning;
    public string Message => Diagnostic.Message;
    public string Where => string.Create(CultureInfo.InvariantCulture, $"Line {Line}, col {Column}");
}

/// <summary>An engine function in the Code view's reference list.</summary>
public sealed class ScriptNativeItem
{
    public ScriptNativeItem(ScriptNative native) => Native = native;

    public ScriptNative Native { get; }
    public string Name => Native.Name;
    public string Group => Native.Group;
    public string Signature => Native.Signature;
    public string Summary => Native.Summary;

    public string ToolTip =>
        $"{Native.Signature}\nReturns: {Native.Returns}\n\n{Native.Summary}" +
        (Native.IsChecked ? "" : "\n\nIts values haven't been worked out: use it as the game's scripts do.") +
        "\n\nDouble-click to insert a call.";
}

/// <summary>A story flag in the Code view's list.</summary>
public sealed record StoryFlagItem(string Name, string Note)
{
    public bool HasNote => Note.Length > 0;
}

/// <summary>One of the script's functions in the Code view's list.</summary>
public sealed record LevelFunctionItem(string Name, string Note)
{
    public bool HasNote => Note.Length > 0;
}

/// <summary>A field of the selected template.</summary>
public sealed class TemplateFieldViewModel : ObservableObject
{
    private string _value;

    /// <param name="callNames">The level's callNames, offered for a callName field.</param>
    /// <param name="addedFlags">The story flags the executable adds (More story flags), offered first for a flag field.</param>
    public TemplateFieldViewModel(ScriptTemplateField field, IReadOnlyList<string> dialogueFiles,
        IReadOnlyList<string>? callNames = null, IReadOnlyList<string>? addedFlags = null)
    {
        Field = field;
        _value = field.Default;
        Suggestions = field.Kind switch
        {
            ScriptTemplateFieldKind.Flag => (field.Optional ? new[] { "" } : Array.Empty<string>())
                .Concat(StoryFlags.ForPicking(addedFlags)).ToList(),
            ScriptTemplateFieldKind.DialogueFile => dialogueFiles,
            ScriptTemplateFieldKind.CallName => callNames ?? Array.Empty<string>(),
            _ => Array.Empty<string>()
        };
    }

    public ScriptTemplateField Field { get; }
    public string Label => Field.Label + (Field.Optional ? " (optional)" : "");
    public string Help => Field.Help;
    public IReadOnlyList<string> Suggestions { get; }
    public bool HasSuggestions => Suggestions.Count > 0;

    public string Value
    {
        get => _value;
        set => SetProperty(ref _value, value ?? "");
    }
}
