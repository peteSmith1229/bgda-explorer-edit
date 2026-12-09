using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Text;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>
/// The Text view: one text table (a .uni file and its translations, e.g. GTEXT.LMP's gtext.uni) with every key's
/// text in the five languages side by side. GTEXT holds the Quest Log's and the message boxes' texts. A changed
/// text is written straight into the archive's pending edits, all five language files as one undo step, and saved
/// with Ctrl+S.
/// </summary>
public sealed class TextEditorViewModel : EntryEditorViewModel
{
    /// <summary>The number setInfo puts where a text has %d, in the preview.</summary>
    public const int PreviewNumber = 12;

    private readonly string _stem;
    private readonly ListCollectionView _rowsView;
    private readonly Dictionary<string, TextRowViewModel> _rowsByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _originals = new(StringComparer.OrdinalIgnoreCase);
    private TextTable? _table;
    private TextTable? _savedTable;
    private Dictionary<string, byte[]>? _savedFiles;
    private string _filterText = "";
    private bool _onlyMissing;
    private bool _onlyChanged;
    private TextRowViewModel? _selectedRow;
    private int _previewLanguage;
    private string _newKey = "";
    private string _newText = "";
    private string? _addError;
    private string _questPrefix = "";
    private string? _questError;

    /// <param name="entryName">Any language's file of the table: the table is the same for all five.</param>
    public TextEditorViewModel(World world, LmpFile archive, string entryName, Action changed)
        : base(world, archive, EnglishEntryOf(archive, entryName), "text table", changed)
    {
        _stem = TextTable.Split(entryName).Stem;
        _rowsView = new ListCollectionView(Rows) { Filter = item => IsShown((TextRowViewModel)item) };
        ClearFilterCommand = new RelayCommand(() => FilterText = "");
        AddCommand = new RelayCommand(Add, () => !IsReadOnly && _table != null);
        AddQuestTextsCommand = new RelayCommand(AddQuestTexts, () => !IsReadOnly && _table != null);
        RemoveCommand = new RelayCommand(Remove, () => !IsReadOnly && _selectedRow != null);
        FillMissingCommand = new RelayCommand(FillMissing, () => !IsReadOnly && _selectedRow is { HasMissing: true });
        Initialize();
    }

    /// <summary>The English file of the table <paramref name="entryName"/> belongs to (the editor's own entry).</summary>
    public static string EnglishEntryOf(LmpFile archive, string entryName)
    {
        var stem = TextTable.Split(entryName).Stem;
        return archive.EffectiveEntryNames().FirstOrDefault(n =>
                   n.EndsWith(".uni", StringComparison.OrdinalIgnoreCase) &&
                   TextTable.Split(n) is var (s, language) && language == 0 &&
                   string.Equals(s, stem, StringComparison.OrdinalIgnoreCase))
               ?? entryName;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The table
    // ─────────────────────────────────────────────────────────────────────────

    public ObservableCollection<TextRowViewModel> Rows { get; } = new();

    /// <summary>The rows the filter and the Missing/Changed switches show.</summary>
    public ICollectionView RowsView => _rowsView;

    public IReadOnlyList<string> LanguageNames { get; } = TextTable.Languages.Select(l => l.Language).ToList();

    /// <summary>"gtext" (GTEXT.LMP), "tavern".</summary>
    public string Stem => _stem;

    /// <summary>The table is GTEXT: every level has its texts (the Quest Log's, the message boxes').</summary>
    public bool IsGameText => string.Equals(_stem, "gtext", StringComparison.OrdinalIgnoreCase);

    public string Heading => IsGameText ? "Game text (GTEXT)" : $"Text: {_stem}";

    public string About => IsGameText
        ? "The text every level has: the Quest Log (addQuest), message boxes (addHelpMessage), counters (setInfo, %d is " +
          "the number), item names and the interface. \\n in a text is a line break."
        : $"This level's text table {_stem}: dialogue lines and other texts the level shows. Quest and message texts " +
          "belong in GTEXT.LMP, so the Quest Log can show them in every level.";

    /// <summary>"847 keys · 3 missing a language · 2 changed".</summary>
    public string Summary
    {
        get
        {
            if (_table == null) return "";
            var parts = new List<string> { Plural.Of(Rows.Count, "key") };
            var missing = Rows.Count(r => r.HasMissing);
            if (missing > 0) parts.Add($"{missing} missing a language");
            var changed = Rows.Count(r => r.IsModified);
            if (changed > 0) parts.Add($"{changed} changed");
            var shown = Rows.Count(IsShown);
            if (shown != Rows.Count) parts.Add($"{shown} shown");
            return string.Join(" · ", parts);
        }
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value ?? "")) return;
            RefreshView();
        }
    }

    public ICommand ClearFilterCommand { get; }

    /// <summary>Show only keys a language lacks (they show "NF:" in that language).</summary>
    public bool OnlyMissing
    {
        get => _onlyMissing;
        set
        {
            if (!SetProperty(ref _onlyMissing, value)) return;
            RefreshView();
        }
    }

    /// <summary>Show only keys changed since the file was saved.</summary>
    public bool OnlyChanged
    {
        get => _onlyChanged;
        set
        {
            if (!SetProperty(ref _onlyChanged, value)) return;
            RefreshView();
        }
    }

    private bool IsShown(TextRowViewModel row)
    {
        if (_onlyMissing && !row.HasMissing) return false;
        if (_onlyChanged && !row.IsModified) return false;
        if (_filterText.Length == 0) return true;
        return row.Key.Contains(_filterText, StringComparison.OrdinalIgnoreCase) ||
               row.Cells.Any(c => c.Value.Contains(_filterText, StringComparison.OrdinalIgnoreCase));
    }

    private void RefreshView()
    {
        _rowsView.Refresh();
        OnPropertyChanged(nameof(Summary));
    }

    public TextRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (!SetProperty(ref _selectedRow, value)) return;
            RefreshPreview();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Asks the view to show a row (after undo, redo or adding).</summary>
    public event Action<TextRowViewModel>? RevealRequested;

    // ─────────────────────────────────────────────────────────────────────────
    // Editing
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>A text box is shown with line breaks as \n.</summary>
    public static string Shown(string? text) => text?.Replace("\n", "\\n") ?? "";

    /// <summary>What was typed, with \n made a line break again.</summary>
    public static string Typed(string draft) => draft.Replace("\r\n", "\n").Replace("\\n", "\n");

    internal void Commit(TextCellViewModel cell)
    {
        if (_table == null || IsReadOnly) return;
        if (cell.Draft == cell.Value)
        {
            cell.ClearError();
            return;
        }

        var text = Typed(cell.Draft);
        if (text.Length == 0)
        {
            cell.SetError(cell.Value.Length == 0
                ? "Type the text to give this language the key."
                : "Enter the text. To take the key out of every language, use Remove.");
            return;
        }

        if (TextTable.CheckText(text) is { } problem)
        {
            cell.SetError(problem);
            return;
        }

        try
        {
            Apply(cell, () => _table.Set(cell.Row.Key, cell.Language, text));
            SyncRows();
        }
        catch (ArgumentException ex)
        {
            cell.SetError(ex.Message);
        }
    }

    /// <summary>The key a new text gets.</summary>
    public string NewKey
    {
        get => _newKey;
        set
        {
            if (SetProperty(ref _newKey, value ?? "")) AddError = null;
        }
    }

    /// <summary>The new key's English text (the other languages get it too, to translate).</summary>
    public string NewText
    {
        get => _newText;
        set
        {
            if (SetProperty(ref _newText, value ?? "")) AddError = null;
        }
    }

    public string? AddError
    {
        get => _addError;
        private set => SetProperty(ref _addError, value);
    }

    public ICommand AddCommand { get; }

    private void Add()
    {
        if (_table == null) return;
        var key = _newKey.Trim();
        var text = Typed(_newText);
        AddError = TextTable.CheckKey(key) ?? (_table.Find(key) != null ? $"{_stem} already has {key}." : null) ??
                   TextTable.CheckText(text);
        if (AddError != null) return;
        try
        {
            Apply(key, () => _table.Add(key, new[] { text }));
        }
        catch (ArgumentException ex)
        {
            AddError = ex.Message;
            return;
        }

        SyncRows();
        NewKey = "";
        NewText = "";
        Show(key);
    }

    /// <summary>A quest's name for its texts, e.g. "Shells": ShellsQuestTitle, ShellsQuestBody and the others.</summary>
    public string QuestPrefix
    {
        get => _questPrefix;
        set
        {
            if (SetProperty(ref _questPrefix, value ?? "")) QuestError = null;
        }
    }

    public string? QuestError
    {
        get => _questError;
        private set => SetProperty(ref _questError, value);
    }

    public ICommand AddQuestTextsCommand { get; }

    /// <summary>Adds a quest's texts (those that don't exist yet), in every language, to fill in.</summary>
    private void AddQuestTexts()
    {
        if (_table == null) return;
        var prefix = _questPrefix.Trim();
        if (prefix.Length == 0 || !char.IsAsciiLetter(prefix[0]) || !prefix.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            QuestError = "Name the quest with letters and digits, e.g. Shells.";
            return;
        }

        var texts = TextTable.QuestTexts(prefix).Where(t => _table.Find(t.Key) == null).ToList();
        if (texts.Count == 0)
        {
            QuestError = $"{_stem} has all of {prefix}'s quest texts already.";
            return;
        }

        if (TextTable.QuestTexts(prefix).Any(t => TextTable.CheckKey(t.Key) != null))
        {
            QuestError = $"{prefix} is too long for its keys (up to {TextTable.MaxKeyLength} characters each).";
            return;
        }

        try
        {
            Apply(texts[0].Key, () =>
            {
                foreach (var (key, text, _) in texts) _table.Add(key, new[] { text });
            });
        }
        catch (ArgumentException ex)
        {
            QuestError = ex.Message;
            return;
        }

        SyncRows();
        QuestPrefix = "";
        FilterText = prefix;
        Show(texts[0].Key);
    }

    public ICommand RemoveCommand { get; }

    private void Remove()
    {
        if (_table == null || _selectedRow == null) return;
        var key = _selectedRow.Key;
        var index = Rows.IndexOf(_selectedRow);
        Apply(key, () => _table.Remove(key));
        SyncRows();
        SelectedRow = Rows.Count == 0 ? null : Rows[Math.Clamp(index, 0, Rows.Count - 1)];
    }

    public ICommand FillMissingCommand { get; }

    /// <summary>Gives the languages that lack the selected key its English text.</summary>
    private void FillMissing()
    {
        if (_table == null || _selectedRow == null) return;
        var key = _selectedRow.Key;
        Apply(key, () => _table.FillMissing(key));
        SyncRows();
    }

    private void Show(string key)
    {
        if (!_rowsByKey.TryGetValue(key, out var row)) return;
        if (!IsShown(row))
        {
            _onlyMissing = _onlyChanged = false;
            OnPropertyChanged(nameof(OnlyMissing));
            OnPropertyChanged(nameof(OnlyChanged));
            if (!IsShown(row)) _filterText = "";
            OnPropertyChanged(nameof(FilterText));
            RefreshView();
        }

        SelectedRow = row;
        RevealRequested?.Invoke(row);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Preview
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The language the preview shows.</summary>
    public int PreviewLanguage
    {
        get => _previewLanguage;
        set
        {
            if (SetProperty(ref _previewLanguage, Math.Clamp(value, 0, TextTable.Languages.Count - 1))) RefreshPreview();
        }
    }

    /// <summary>The title shown above the text: the pair of a ...Title / ...Body (or ...Info) key, else none.</summary>
    public string PreviewTitle { get; private set; } = "";

    public string PreviewBody { get; private set; } = "";

    public bool HasPreview => PreviewBody.Length > 0 || PreviewTitle.Length > 0;

    /// <summary>What the preview shows: "As the Quest Log shows RatQuestTitle with RatQuestBody".</summary>
    public string PreviewCaption { get; private set; } = "";

    private void RefreshPreview()
    {
        PreviewTitle = PreviewBody = PreviewCaption = "";
        if (_table != null && _selectedRow != null)
        {
            var key = _selectedRow.Key;
            var (titleKey, bodyKey) = PairOf(key);
            string Text(string? k) => k == null ? "" : (_table.Get(k, _previewLanguage) ?? (k.Length > 0 ? $"NF:{k[..Math.Min(16, k.Length)]}" : ""))
                .Replace("%d", PreviewNumber.ToString(CultureInfo.InvariantCulture));
            PreviewTitle = Text(titleKey);
            PreviewBody = Text(bodyKey);
            PreviewCaption = titleKey != null && bodyKey != null
                ? $"{titleKey} with {bodyKey}{(key.Contains("Quest", StringComparison.Ordinal) ? ", as the Quest Log and its message show them" : ", as a message box shows them")}"
                : key.Contains("%d", StringComparison.Ordinal) || _table.Get(key, 0)?.Contains("%d", StringComparison.Ordinal) == true
                    ? $"{key}, with {PreviewNumber} where %d is (setInfo)"
                    : key;
        }

        OnPropertyChanged(nameof(PreviewTitle));
        OnPropertyChanged(nameof(PreviewBody));
        OnPropertyChanged(nameof(PreviewCaption));
        OnPropertyChanged(nameof(HasPreview));
    }

    /// <summary>A title key and its text key: XTitle with XBody or XInfo, either way round; else just the key.</summary>
    private (string? Title, string? Body) PairOf(string key)
    {
        if (_table == null) return (null, key);
        foreach (var (title, body) in new[] { ("Title", "Body"), ("Title", "Info") })
        {
            if (key.EndsWith(title, StringComparison.Ordinal))
            {
                var other = key[..^title.Length] + body;
                if (_table.Find(other) != null) return (key, other);
            }

            if (key.EndsWith(body, StringComparison.Ordinal))
            {
                var other = key[..^body.Length] + title;
                if (_table.Find(other) != null) return (other, key);
            }
        }

        return (null, key);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Reading and writing
    // ─────────────────────────────────────────────────────────────────────────

    protected override bool IsLoaded => _table != null;

    protected override IEnumerable<EditValueViewModel> Values => Rows.SelectMany(r => r.Cells);

    protected override IEnumerable<string> CompanionEntries =>
        _table?.EntryNames.OfType<string>().Where(e => !string.Equals(e, EntryName, StringComparison.OrdinalIgnoreCase))
        ?? Enumerable.Empty<string>();

    protected override void Load(byte[] bytes)
    {
        try
        {
            _table = TextTable.Read(Archive, _stem);
        }
        catch (InvalidDataException ex)
        {
            _table = null;
            Rows.Clear();
            _rowsByKey.Clear();
            ReadOnlyReason = $"This text can't be edited: {ex.Message}";
            OnPropertyChanged(nameof(Summary));
            return;
        }

        SyncRows();
    }

    /// <summary>The English file: its new bytes when English changed, else as it is.</summary>
    protected override byte[] Serialize() =>
        _table!.ChangedFiles().FirstOrDefault(f => string.Equals(f.Entry, EntryName, StringComparison.OrdinalIgnoreCase)).Bytes
        ?? CurrentBytes();

    /// <summary>The other languages' files that changed.</summary>
    protected override IEnumerable<(string Entry, byte[] Bytes)> SerializeCompanions() =>
        _table?.ChangedFiles().Where(f => !string.Equals(f.Entry, EntryName, StringComparison.OrdinalIgnoreCase))
        ?? Enumerable.Empty<(string, byte[])>();

    protected override void ReadSaved(byte[] saved)
    {
        if (_table == null) return;
        var files = _table.EntryNames.OfType<string>().ToDictionary(e => e,
            e => string.Equals(e, EntryName, StringComparison.OrdinalIgnoreCase) ? saved : SavedBytes(e));
        if (_savedFiles != null && _savedTable != null && files.Count == _savedFiles.Count &&
            files.All(f => _savedFiles.TryGetValue(f.Key, out var b) && ReferenceEquals(b, f.Value)))
        {
            return;
        }

        _savedFiles = files;
        try
        {
            _savedTable = TextTable.FromFiles(_stem, files.Select(f => (f.Key, f.Value)));
        }
        catch (InvalidDataException)
        {
            _savedTable = null;
        }
    }

    private byte[] SavedBytes(string entry)
    {
        if (World.TryGetSavedEdit(Archive, entry, out var saved)) return saved;
        if (!Archive.Directory.TryGetValue(entry, out var info)) return Array.Empty<byte>();
        if (!_originals.TryGetValue(entry, out var original))
        {
            original = Archive.FileData.AsSpan(info.StartOffset, info.Length).ToArray();
            _originals[entry] = original;
        }

        return original;
    }

    protected override int MarkChanges()
    {
        var changed = 0;
        foreach (var row in Rows)
        {
            var savedRow = _savedTable?.Find(row.Key);
            row.IsNew = _savedTable != null && savedRow == null;
            foreach (var cell in row.Cells)
            {
                var savedText = savedRow?.Texts[cell.Language];
                cell.SetSaved(_savedTable == null || savedText == cell.Text ? null : Shown(savedText));
            }

            row.RefreshModified();
            if (row.IsModified) changed++;
        }

        if (_savedTable != null) changed += _savedTable.Rows.Count(r => !_rowsByKey.ContainsKey(r.Key));
        OnPropertyChanged(nameof(Summary));
        return changed;
    }

    /// <summary>The rows follow an edit before its change marks are worked out.</summary>
    protected override void OnEdited()
    {
        SyncRows();
        base.OnEdited();
    }

    protected override object? FirstChange() => Rows.FirstOrDefault(r => r.IsModified)?.Key;

    protected override void Reveal(object? focus)
    {
        var key = focus switch
        {
            TextCellViewModel cell => cell.Row.Key,
            string k => k,
            _ => null
        };
        if (key != null) Show(key);
    }

    /// <summary>The rows follow the table: kept by key (with their boxes), added, removed, in the table's order.</summary>
    private void SyncRows()
    {
        if (_table == null) return;
        var keys = new HashSet<string>(_table.Rows.Select(r => r.Key), StringComparer.Ordinal);
        foreach (var gone in _rowsByKey.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            Rows.Remove(_rowsByKey[gone]);
            _rowsByKey.Remove(gone);
        }

        for (var i = 0; i < _table.Rows.Count; i++)
        {
            var model = _table.Rows[i];
            if (!_rowsByKey.TryGetValue(model.Key, out var row))
            {
                row = new TextRowViewModel(this, model.Key);
                foreach (var cell in row.Cells) Track(cell);
                _rowsByKey[model.Key] = row;
                Rows.Insert(Math.Min(i, Rows.Count), row);
            }
            else if (i < Rows.Count && !ReferenceEquals(Rows[i], row))
            {
                Rows.Move(Rows.IndexOf(row), i);
            }

            row.Update(model, _table);
        }

        if (_selectedRow != null && !_rowsByKey.ContainsKey(_selectedRow.Key)) SelectedRow = null;
        RefreshView();
        RefreshPreview();
    }

    /// <summary>The table as plain text for Details: key, then each language's text.</summary>
    public string Describe()
    {
        if (_table == null) return "";
        var lines = new System.Text.StringBuilder();
        lines.Append(CultureInfo.InvariantCulture, $"{_stem}: {Plural.Of(_table.Rows.Count, "key")}, files ")
            .Append(string.Join(", ", _table.EntryNames.OfType<string>())).Append("\n\n");
        foreach (var row in _table.Rows)
        {
            lines.Append(row.Key).Append('\n');
            for (var i = 0; i < TextTable.Languages.Count; i++)
            {
                lines.Append("  ").Append(TextTable.Languages[i].Language.PadRight(8)).Append(' ')
                    .Append(row.Texts[i] == null ? "(missing)" : Shown(row.Texts[i])).Append('\n');
            }
        }

        return lines.ToString();
    }
}

/// <summary>A key of the table and its five texts.</summary>
public sealed class TextRowViewModel : ObservableObject
{
    private bool _isModified;
    private bool _isNew;

    public TextRowViewModel(TextEditorViewModel owner, string key)
    {
        Key = key;
        Cells = Enumerable.Range(0, TextTable.Languages.Count).Select(i => new TextCellViewModel(owner, this, i)).ToArray();
    }

    public string Key { get; }

    /// <summary>English, French, German, Italian, Spanish.</summary>
    public TextCellViewModel[] Cells { get; }

    public bool HasMissing { get; private set; }
    public bool HasDuplicate { get; private set; }

    /// <summary>"Missing in French and Italian: they show NF:key."</summary>
    public string Notes { get; private set; } = "";

    public bool HasNotes => Notes.Length > 0;

    /// <summary>Changed since the file was saved (a text, or the key is new).</summary>
    public bool IsModified => _isModified;

    public bool IsNew
    {
        get => _isNew;
        internal set => _isNew = value;
    }

    internal void RefreshModified()
    {
        var modified = _isNew || Cells.Any(c => c.IsModified);
        if (_isModified == modified) return;
        _isModified = modified;
        OnPropertyChanged(nameof(IsModified));
    }

    internal void Update(TextRow model, TextTable table)
    {
        for (var i = 0; i < Cells.Length; i++) Cells[i].SetText(model.Texts[i], table.HasLanguage(i));
        HasMissing = Enumerable.Range(0, Cells.Length).Any(i => table.HasLanguage(i) && model.Texts[i] == null);
        HasDuplicate = model.HasDuplicate;
        var notes = new List<string>();
        var missing = Enumerable.Range(0, Cells.Length).Where(i => table.HasLanguage(i) && model.Texts[i] == null)
            .Select(i => TextTable.Languages[i].Language).ToList();
        if (missing.Count > 0) notes.Add($"Missing in {string.Join(", ", missing)}: the game shows NF:{Key[..Math.Min(16, Key.Length)]} there.");
        if (model.HasDuplicate) notes.Add("A language has this key twice: the game shows the first, which is the one here.");
        Notes = string.Join(" ", notes);
        OnPropertyChanged(nameof(HasMissing));
        OnPropertyChanged(nameof(HasDuplicate));
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(HasNotes));
    }
}

/// <summary>A key's text in one language: a box that applies on Enter or when left.</summary>
public sealed class TextCellViewModel : EditValueViewModel
{
    private readonly TextEditorViewModel _owner;
    private string? _text;
    private bool _hasFile = true;

    public TextCellViewModel(TextEditorViewModel owner, TextRowViewModel row, int language)
    {
        _owner = owner;
        Row = row;
        Language = language;
    }

    public TextRowViewModel Row { get; }
    public int Language { get; }

    /// <summary>The text (null when this language lacks the key).</summary>
    public string? Text => _text;

    public bool IsMissing => _text == null && _hasFile;

    public override string Name => TextTable.Languages[Language].Language;
    public override string Context => Row.Key;
    public override string Value => TextEditorViewModel.Shown(_text);
    public override bool IsEditable => !_owner.IsReadOnly && _hasFile;

    internal void SetText(string? text, bool hasFile)
    {
        if (_text == text && _hasFile == hasFile) return;
        _text = text;
        _hasFile = hasFile;
        OnPropertyChanged(nameof(IsMissing));
        Refresh();
    }

    protected override IEnumerable<string> Describe()
    {
        yield return $"{Row.Key} in {Name}" + (IsMissing ? ": missing, so the game shows NF:" + Row.Key[..Math.Min(16, Row.Key.Length)] : "");
        yield return "\\n is a line break.";
    }

    public override void Commit() => _owner.Commit(this);
}
