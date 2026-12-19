// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/DialogueEditorViewModel.cs
//
// The Dialogue view's editor: a dialogue tree (.dbin) as a graph of lines (nodes) and the replies that join
// them, with each line's and reply's text in the level's five languages. Every change is one undoable step that
// writes the tree, and the level's text files it changed, into the archive's pending edits (Ctrl+S saves them
// into the GOB). Where the boxes sit on the graph is the editor's own: it is kept in the settings, per tree.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.Text;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

public sealed class DialogueEditorViewModel : EntryEditorViewModel
{
    // The boxes' sizes on the graph (the view's templates use the same numbers).
    public const double NodeWidth = 260;
    public const double HeaderHeight = 28;
    public const double LineHeight = 44;
    public const double ReplyHeight = 24;
    public const double FooterHeight = 8;
    private const double ColumnGap = 110, RowGap = 26, Margin = 40;

    private const string NewLineText = "(new line)";
    private const string NewReplyText = "(new reply)";

    private readonly Func<string, int, string?>? _gameText;
    private readonly List<Point?> _positions = new();
    private readonly string _layoutSetting;

    private DialogueTree? _tree;
    private LevelText? _text;
    private DialogueTree? _savedTree;
    private LevelText? _savedText;
    private Dictionary<string, byte[]>? _savedTextFiles;
    private EditableScript? _script;
    private IReadOnlyList<DialogueStart> _starts = Array.Empty<DialogueStart>();
    private DialogueNodeViewModel? _selectedNode;
    private DialogueReplyViewModel? _selectedReply;
    private int _language;
    private double _zoom = 1;
    private bool _showPreview;
    private DialogueActionKind _conditionKind;
    private DialogueActionKind _actionKind;

    /// <param name="gameText">Finds a key in GTEXT.LMP (key, language), when it is at hand.</param>
    public DialogueEditorViewModel(World world, LmpFile archive, string entryName, Action changed,
        Func<string, int, string?>? gameText)
        : base(world, archive, entryName, "dialogue tree", changed)
    {
        _gameText = gameText;
        _layoutSetting = "DialogueLayout." + SettingName(Path.GetFileNameWithoutExtension(archive.Name)) + "_" +
                         SettingName(Path.GetFileNameWithoutExtension(entryName));

        AddNodeCommand = new RelayCommand(p => AddNode(p as Point?), _ => CanEdit);
        DeleteNodeCommand = new RelayCommand(p => DeleteNode(NodeOf(p)), p => CanEdit && NodeOf(p) != null && _tree!.Nodes.Count > 1);
        AddReplyCommand = new RelayCommand(p => AddReply(NodeOf(p)), p => CanEdit && NodeOf(p) is { } n && n.Replies.Count < DialogueTree.MaxReplies);
        DeleteReplyCommand = new RelayCommand(p => DeleteReply(ReplyOf(p)), p => CanEdit && ReplyOf(p) != null);
        MoveReplyUpCommand = new RelayCommand(p => MoveReply(ReplyOf(p), -1), p => CanEdit && ReplyOf(p) is { Index: > 0 });
        MoveReplyDownCommand = new RelayCommand(p => MoveReply(ReplyOf(p), 1),
            p => CanEdit && ReplyOf(p) is { } r && r.Index < r.Node.Replies.Count - 1);
        DuplicateNodeCommand = new RelayCommand(p => DuplicateNode(NodeOf(p)),
            p => CanEdit && NodeOf(p) != null && _tree!.Nodes.Count < DialogueTree.MaxNodes);
        ArrangeCommand = new RelayCommand(Arrange, () => _tree != null);
        PreviewFromCommand = new RelayCommand(p => PreviewFrom(NodeOf(p)), p => NodeOf(p) != null);
        ZoomInCommand = new RelayCommand(() => Zoom *= 1.2);
        ZoomOutCommand = new RelayCommand(() => Zoom /= 1.2);
        ZoomResetCommand = new RelayCommand(() => Zoom = 1);

        // A tree added since the file was opened (New Dialogue Tree…) can be edited straight away: its undo steps
        // keep its added bytes.
        if (archive.IsAdded(entryName) && archive is not ClpFile) ReadOnlyReason = null;

        Preview = new DialoguePreviewViewModel(this);
        Initialize();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The graph
    // ─────────────────────────────────────────────────────────────────────────

    public ObservableCollection<DialogueNodeViewModel> Nodes { get; } = new();
    public ObservableCollection<DialogueLinkViewModel> Links { get; } = new();

    public double CanvasWidth { get; private set; } = 800;
    public double CanvasHeight { get; private set; } = 600;

    public double Zoom
    {
        get => _zoom;
        set => SetProperty(ref _zoom, Math.Clamp(value, 0.25, 2.5));
    }

    /// <summary>The language the graph and the preview show (0 = English).</summary>
    public int Language
    {
        get => _language;
        set
        {
            if (!SetProperty(ref _language, Math.Clamp(value, 0, LevelText.Languages.Count - 1))) return;
            foreach (var node in Nodes) node.RefreshText();
            Preview.Refresh();
        }
    }

    public IReadOnlyList<string> LanguageNames { get; } = LevelText.Languages.Select(l => l.Language).ToList();

    public DialogueNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(_selectedNode, value) && _selectedReply == null) return;
            if (_selectedNode != null) _selectedNode.IsSelected = false;
            _selectedNode = value;
            if (_selectedNode != null) _selectedNode.IsSelected = true;
            SetSelectedReply(null);
            OnSelectionChanged();
        }
    }

    public DialogueReplyViewModel? SelectedReply
    {
        get => _selectedReply;
        set
        {
            if (ReferenceEquals(_selectedReply, value)) return;
            if (value != null && !ReferenceEquals(_selectedNode, value.Node))
            {
                if (_selectedNode != null) _selectedNode.IsSelected = false;
                _selectedNode = value.Node;
                _selectedNode.IsSelected = true;
            }

            SetSelectedReply(value);
            OnSelectionChanged();
        }
    }

    private void SetSelectedReply(DialogueReplyViewModel? reply)
    {
        if (_selectedReply != null) _selectedReply.IsSelected = false;
        _selectedReply = reply;
        if (_selectedReply != null) _selectedReply.IsSelected = true;
    }

    public bool ShowNodeDetails => _selectedNode != null && _selectedReply == null;
    public bool ShowReplyDetails => _selectedReply != null;
    public bool ShowTreeDetails => _selectedNode == null;

    public ICommand AddNodeCommand { get; }
    public ICommand DeleteNodeCommand { get; }
    public ICommand AddReplyCommand { get; }
    public ICommand DeleteReplyCommand { get; }
    public ICommand MoveReplyUpCommand { get; }
    public ICommand MoveReplyDownCommand { get; }
    public ICommand DuplicateNodeCommand { get; }
    public ICommand ArrangeCommand { get; }
    public ICommand PreviewFromCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ZoomResetCommand { get; }

    private bool CanEdit => !IsReadOnly && _tree != null;

    private DialogueNodeViewModel? NodeOf(object? parameter) => parameter switch
    {
        DialogueNodeViewModel node => node,
        DialogueReplyViewModel reply => reply.Node,
        _ => _selectedNode
    };

    private DialogueReplyViewModel? ReplyOf(object? parameter) => parameter as DialogueReplyViewModel ?? _selectedReply;

    // ─────────────────────────────────────────────────────────────────────────
    // Summary, problems, starts
    // ─────────────────────────────────────────────────────────────────────────

    public string Summary => _tree == null
        ? ""
        : $"{Plural.Of(_tree.Nodes.Count, "line")} · {Plural.Of(_tree.Nodes.Sum(n => n.Replies.Count), "reply", "replies")}";

    /// <summary>The script calls that start this tree, one per line of text.</summary>
    public string StartsText => _starts.Count == 0
        ? "No call in the level's script starts this tree (another level's script may)."
        : string.Join("\n", _starts.Select(s => s.Describe()));

    /// <summary>What may go wrong in the game, one per line (empty when nothing).</summary>
    public string ProblemsText { get; private set; } = "";

    public bool HasProblems => ProblemsText.Length > 0;

    public string ProblemsSummary { get; private set; } = "";

    /// <summary>The level's text tables, e.g. "act1, tavern (new texts go in tavern)".</summary>
    public string TextTablesText => _text == null || _text.Stems.Count == 0
        ? "This level has no text files: lines can't be given text here."
        : $"Text files: {string.Join(", ", _text.Stems)} (new texts go in {_text.DefaultStem}, in all five languages)";

    private void RefreshProblems()
    {
        var lines = new List<string>();
        if (_tree != null && _text != null)
        {
            lines.AddRange(_tree.Errors());
            lines.AddRange(_tree.Warnings());
            foreach (var key in _tree.TextKeys().Where(k => Enumerable.Range(0, LevelText.Languages.Count).All(l => _text.Get(k, l) == null)))
                lines.Add($"\"{key}\" isn't in the level's text: the game shows \"NF:{key}\".");
            var added = AddedFlags();
            foreach (var (node, reply, isCondition, action) in Expressions())
            {
                var where = $"Node {node}, reply {reply + 1}";
                if (action.UsesFlag && !StoryFlags.IsFlag(action.Name, added))
                    lines.Add($"{where}: {action.Name} isn't one of the game's story flags" +
                              (added is { Count: > 0 } ? " or the executable's added ones" : "") +
                              $": it {(isCondition ? "always reads as clear" : "can't be set")}." +
                              (StoryFlags.SameButCapitals(action.Name, added) is { } other ? $" The game compares names exactly: did you mean {other}?"
                                  : added == null ? " (No executable was at hand to say which flags it adds.)" : ""));
                else if (action.UsesFlag && isCondition && action.Name == StoryFlags.LostOnLoad)
                    lines.Add($"{where}: {action.Name} never survives a save and load (the game's table has it twice), so after a load it reads as clear.");
                if (action.Kind == DialogueActionKind.Function && _script != null && !_script.Functions.Contains(action.Name))
                    lines.Add($"{where}: the level's script has no function {action.Name}.");
                if (action.Problem(isCondition) is { } problem && action.Kind != DialogueActionKind.Other)
                    lines.Add($"{where}: {problem}");
            }

            var starts = _starts.Where(s => s.Node is { }).Select(s => s.Node!.Value).ToList();
            if (_starts.Count > 0 && _starts.All(s => s.Node is { }))
            {
                var reached = _tree.Reachable(starts);
                var unreached = Enumerable.Range(0, _tree.Nodes.Count).Where(i => !reached.Contains(i)).ToList();
                if (unreached.Count > 0)
                    lines.Add($"Nothing starts or leads to {(unreached.Count == 1 ? "node" : "nodes")} {string.Join(", ", unreached)} (from this level's script).");
            }
        }

        ProblemsText = string.Join("\n", lines);
        ProblemsSummary = lines.Count == 0 ? "" : Plural.Of(lines.Count, "thing") + " to check";
        OnPropertyChanged(nameof(ProblemsText));
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(ProblemsSummary));
    }

    private IEnumerable<(int Node, int Reply, bool IsCondition, DialogueAction Action)> Expressions()
    {
        if (_tree == null) yield break;
        for (var i = 0; i < _tree.Nodes.Count; i++)
        {
            var replies = _tree.Nodes[i].Replies;
            for (var r = 0; r < replies.Count; r++)
            {
                if (replies[r].Condition.Length > 0) yield return (i, r, true, DialogueAction.Parse(replies[r].Condition));
                if (replies[r].Action.Length > 0) yield return (i, r, false, DialogueAction.Parse(replies[r].Action));
            }
        }
    }

    /// <summary>The level script's functions (for conditions and actions).</summary>
    public IReadOnlyList<string> ScriptFunctions => _script?.Functions.Where(f => f.Length > 0).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
                                                    ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>The script calls starting the tree at <paramref name="node"/>.</summary>
    internal IReadOnlyList<DialogueStart> StartsAt(int node) => _starts.Where(s => s.Node == node).ToList();

    internal bool IsReached(int node) =>
        _tree != null && (_starts.Any(s => s.Node == node || s.Node == null) || _tree.LinksTo(node).Any());

    // ─────────────────────────────────────────────────────────────────────────
    // Text
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The text of <paramref name="key"/> in <paramref name="language"/>, or null.</summary>
    internal string? TextOf(string key, int language) => _text?.Get(key, language);

    /// <summary>How the graph shows <paramref name="key"/>'s text in the chosen language.</summary>
    internal string ShowText(string key)
    {
        if (key.Length == 0) return "(no text key)";
        return TextOf(key, _language) ?? TextOf(key, 0) ?? $"NF:{key}";
    }

    /// <summary>How many lines and replies of the tree use <paramref name="key"/>.</summary>
    internal int UsesOf(string key) => _tree == null
        ? 0
        : _tree.Nodes.Count(n => n.TextKey == key) + _tree.Nodes.SelectMany(n => n.Replies).Count(r => r.TextKey == key);

    // ─────────────────────────────────────────────────────────────────────────
    // Details: the selected line or reply
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The selected line's key, voice and face.</summary>
    public IReadOnlyList<DialogueValueViewModel> NodeValues { get; private set; } = Array.Empty<DialogueValueViewModel>();

    /// <summary>The selected line's (or reply's) text, one box per language.</summary>
    public IReadOnlyList<DialogueValueViewModel> TextValues { get; private set; } = Array.Empty<DialogueValueViewModel>();

    /// <summary>The selected reply's key.</summary>
    public IReadOnlyList<DialogueValueViewModel> ReplyValues { get; private set; } = Array.Empty<DialogueValueViewModel>();

    /// <summary>The name (and message) boxes of the selected reply's condition and action.</summary>
    public DialogueValueViewModel? ConditionName { get; private set; }
    public DialogueValueViewModel? ActionName { get; private set; }
    public DialogueValueViewModel? ActionMessage { get; private set; }

    public string SharedTextNote { get; private set; } = "";

    public IReadOnlyList<DialogueChoice> ConditionKinds { get; } =
        DialogueAction.ConditionKinds.Select(k => new DialogueChoice((int)k, DialogueAction.KindTitle(k, true))).ToList();

    public IReadOnlyList<DialogueChoice> ActionKinds { get; } =
        DialogueAction.ActionKinds.Select(k => new DialogueChoice((int)k, DialogueAction.KindTitle(k, false))).ToList();

    /// <summary>The kind of the selected reply's condition (a new kind waits for its name before it is written).</summary>
    public int ConditionKind
    {
        get => (int)_conditionKind;
        set => ChooseKind(true, (DialogueActionKind)value);
    }

    public int ActionKind
    {
        get => (int)_actionKind;
        set => ChooseKind(false, (DialogueActionKind)value);
    }

    public bool ConditionHasName => _conditionKind is not (DialogueActionKind.None or DialogueActionKind.Other);
    public bool ActionHasName => _actionKind is not (DialogueActionKind.None or DialogueActionKind.Other);
    public bool ActionHasMessage => _actionKind == DialogueActionKind.Message;
    public string ConditionNameLabel => DialogueAction.NameLabel(_conditionKind);
    public string ActionNameLabel => DialogueAction.NameLabel(_actionKind);

    /// <summary>A condition or action the editor's lists don't offer (shown as typed).</summary>
    public string ConditionOther => _selectedReply != null && _conditionKind == DialogueActionKind.Other ? _selectedReply.Model.Condition : "";
    public string ActionOther => _selectedReply != null && _actionKind == DialogueActionKind.Other ? _selectedReply.Model.Action : "";

    /// <summary>Where the selected reply leads: "end" and every line.</summary>
    public IReadOnlyList<DialogueChoice> NextChoices { get; private set; } = Array.Empty<DialogueChoice>();

    public int SelectedNext
    {
        get => _selectedReply?.Model.Next ?? -1;
        set
        {
            if (_selectedReply == null || value == _selectedReply.Model.Next || !CanEdit) return;
            Link(_selectedReply, value);
        }
    }

    public bool SelectedIsAutoLink
    {
        get => _selectedReply?.Model.IsAutoLink == true;
        set
        {
            if (_selectedReply == null || value == _selectedReply.Model.IsAutoLink || !CanEdit) return;
            var reply = _selectedReply;
            Edit(reply, () =>
            {
                reply.Model.TextKey = value ? DialogueTree.AutoLinkKey : NewReplyKey(reply.Node.Model);
                if (!value) _text!.SetAll(reply.Model.TextKey, new[] { NewReplyText });
            });
        }
    }

    /// <summary>The selected line's place: who starts it, and which replies lead to it.</summary>
    public string NodeLinksText { get; private set; } = "";

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(SelectedReply));
        OnPropertyChanged(nameof(ShowNodeDetails));
        OnPropertyChanged(nameof(ShowReplyDetails));
        OnPropertyChanged(nameof(ShowTreeDetails));
        foreach (var link in Links) link.RefreshSelection();
        BuildDetails();
    }

    private void BuildDetails()
    {
        var node = _selectedNode;
        var reply = _selectedReply;
        NodeValues = Array.Empty<DialogueValueViewModel>();
        ReplyValues = Array.Empty<DialogueValueViewModel>();
        TextValues = Array.Empty<DialogueValueViewModel>();
        ConditionName = ActionName = ActionMessage = null;
        SharedTextNote = "";
        NodeLinksText = "";

        if (reply != null)
        {
            var r = reply;
            ReplyValues = new[]
            {
                Value("Text key", () => $"Node {r.Node.Index}, reply {r.Index + 1}",
                    "The name of the reply's text in the level's text files (up to 15 letters, digits and _). Type a key the level " +
                    "already has to use its text, or a new one to give the reply new text.",
                    () => r.Model.TextKey, draft => SetReplyKey(r, draft), 170)
            };
            if (!r.Model.IsAutoLink) TextValues = TextBoxes(() => r.Model.TextKey, () => $"Node {r.Node.Index}, reply {r.Index + 1}");
            _conditionKind = DialogueAction.Parse(r.Model.Condition).Kind;
            _actionKind = DialogueAction.Parse(r.Model.Action).Kind;
            ConditionName = Value("Condition", () => $"Node {r.Node.Index}, reply {r.Index + 1}",
                "What the condition tests: a story flag (a free one is listed first) or a function of the level's script that " +
                "returns 0 for no.",
                () => NameFor(r.Model.Condition, _conditionKind), draft => SetExpression(r, true, draft, null), 190,
                () => NameChoices(_conditionKind));
            ActionName = Value("Action", () => $"Node {r.Node.Index}, reply {r.Index + 1}",
                "What the action uses: a story flag, a function of the level's script, a level, a cutscene, the callName " +
                "of objects to switch, or a message box's title key.",
                () => NameFor(r.Model.Action, _actionKind), draft => SetExpression(r, false, draft, null), 190,
                () => NameChoices(_actionKind));
            ActionMessage = Value("Message key", () => $"Node {r.Node.Index}, reply {r.Index + 1}",
                "The text key of the message box's message.",
                () => DialogueAction.Parse(r.Model.Action) is { Kind: DialogueActionKind.Message } m ? m.Message : "",
                draft => SetExpression(r, false, null, draft), 190);
            NextChoices = new[] { new DialogueChoice(-1, "End the conversation") }
                .Concat(Nodes.Select(n => new DialogueChoice(n.Index, $"Line {n.Index}: {Trim(ShowText(n.Model.TextKey), 50)}")))
                .ToList();
            if (!r.Model.IsAutoLink && UsesOf(r.Model.TextKey) > 1)
                SharedTextNote = $"{UsesOf(r.Model.TextKey)} lines and replies of this tree use this text: changing it changes them all.";
        }
        else if (node != null)
        {
            var n = node;
            NodeValues = new[]
            {
                Value("Text key", () => $"Line {n.Index}",
                    "The name of the line's text in the level's text files (up to 15 letters, digits and _). Type a key the level " +
                    "already has to use its text, or a new one to give the line new text.",
                    () => n.Model.TextKey, draft => SetNodeKey(n, draft), 170),
                Value("Voice", () => $"Line {n.Index}",
                    "The voice clip (.vag) played with the line, e.g. lort02.vag. Leave it empty for a silent line: the text stays " +
                    "until a reply is chosen.",
                    () => n.Model.Voice, draft => SetNodeField(n, draft, DialogueTree.MaxVoiceLength, (m, v) => m.Voice = v), 170),
                Value("Face", () => $"Line {n.Index}",
                    "The face animation (.anm) the speaker plays with the line, e.g. lort02.anm. Leave it empty for none.",
                    () => n.Model.Face, draft => SetNodeField(n, draft, DialogueTree.MaxFaceLength, (m, v) => m.Face = v), 170)
            };
            TextValues = TextBoxes(() => n.Model.TextKey, () => $"Line {n.Index}");
            if (UsesOf(n.Model.TextKey) > 1)
                SharedTextNote = $"{UsesOf(n.Model.TextKey)} lines and replies of this tree use this text: changing it changes them all.";
            var links = new List<string>();
            links.AddRange(StartsAt(n.Index).Select(s => "Started by " + s.Describe()));
            links.AddRange(_tree!.LinksTo(n.Index).Select(l => $"Reply {l.Reply + 1} of line {l.Node} leads here"));
            NodeLinksText = links.Count == 0 ? "Nothing starts or leads to this line." : string.Join("\n", links);
        }

        OnPropertyChanged(nameof(NodeValues));
        OnPropertyChanged(nameof(ReplyValues));
        OnPropertyChanged(nameof(TextValues));
        OnPropertyChanged(nameof(ConditionName));
        OnPropertyChanged(nameof(ActionName));
        OnPropertyChanged(nameof(ActionMessage));
        OnPropertyChanged(nameof(NextChoices));
        OnPropertyChanged(nameof(SelectedNext));
        OnPropertyChanged(nameof(SelectedIsAutoLink));
        OnPropertyChanged(nameof(SharedTextNote));
        OnPropertyChanged(nameof(NodeLinksText));
        RefreshKinds();
        RefreshSaved();
    }

    private void RefreshKinds()
    {
        OnPropertyChanged(nameof(ConditionKind));
        OnPropertyChanged(nameof(ActionKind));
        OnPropertyChanged(nameof(ConditionHasName));
        OnPropertyChanged(nameof(ActionHasName));
        OnPropertyChanged(nameof(ActionHasMessage));
        OnPropertyChanged(nameof(ConditionNameLabel));
        OnPropertyChanged(nameof(ActionNameLabel));
        OnPropertyChanged(nameof(ConditionOther));
        OnPropertyChanged(nameof(ActionOther));
        ConditionName?.RefreshChoices();
        ActionName?.RefreshChoices();
    }

    private IReadOnlyList<DialogueValueViewModel> TextBoxes(Func<string> key, Func<string> context) =>
        Enumerable.Range(0, LevelText.Languages.Count).Select(language => Value(
            LevelText.Languages[language].Language, context,
            $"The text in {LevelText.Languages[language].Language}. The game's font has letters, digits, spaces, the usual " +
            "punctuation and the accented letters of its own texts.",
            () => TextOf(key(), language) ?? "", draft => SetText(key(), language, draft), 0)).ToList();

    private DialogueValueViewModel Value(string name, Func<string> context, string description, Func<string> read,
        Func<string, string?> apply, double width, Func<IReadOnlyList<string>>? choices = null)
    {
        var value = new DialogueValueViewModel(this, name, context, description, read, apply, width, choices);
        Track(value);
        return value;
    }

    /// <summary>The name in <paramref name="text"/> when it suits <paramref name="kind"/> (a flag for a flag kind…), else "".</summary>
    private static string NameFor(string text, DialogueActionKind kind)
    {
        var current = DialogueAction.Parse(text);
        return current.Kind == kind || current.UsesFlag && DialogueAction.IsFlagKind(kind) ? current.Name : "";
    }

    /// <summary>
    /// The story flags the executable adds (More story flags), from the one the level view checks objects against; null when there is
    /// no executable to say.
    /// </summary>
    internal IReadOnlyList<string>? AddedFlags() =>
        LevelStoryFlags.Added(App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""), new[] { World.DataPath, App.Settings.Get("Files.DataPath", "") });

    private IReadOnlyList<string> NameChoices(DialogueActionKind kind) => kind switch
    {
        _ when DialogueAction.IsFlagKind(kind) => StoryFlags.ForPicking(AddedFlags()).ToList(),
        DialogueActionKind.Function => ScriptFunctions,
        _ => Array.Empty<string>()
    };

    protected override IEnumerable<EditValueViewModel> Values =>
        NodeValues.Concat(ReplyValues).Concat(TextValues)
            .Concat(new[] { ConditionName, ActionName, ActionMessage }.OfType<DialogueValueViewModel>());

    // ─────────────────────────────────────────────────────────────────────────
    // Edits
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Applies a value box's draft (an undoable step) or shows why it can't be.</summary>
    internal void Commit(DialogueValueViewModel value, Func<string, string?> apply)
    {
        if (_tree == null || IsReadOnly) return;
        if (value.Draft == value.Value)
        {
            value.ClearError();
            return;
        }

        try
        {
            var problem = apply(value.Draft);
            if (problem != null)
            {
                value.SetError(problem);
                return;
            }

            value.Refresh();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            value.SetError(ex.Message);
        }
    }

    /// <summary>One undoable step, after which the graph and the details are rebuilt.</summary>
    private void Edit(object? focus, Action edit)
    {
        var keep = (_selectedNode?.Index, _selectedReply?.Index);
        Apply(focus, edit);
        Rebuild(keep.Item1, keep.Item2);
    }

    private string? SetText(string key, int language, string text)
    {
        if (key.Length == 0) return "Give the line a text key first.";
        if (_text == null || !_text.CanAdd) return "This level has no text files to put the text in.";
        if (LevelText.CheckText(text) is { } problem) return problem;
        Edit(null, () => _text.Set(key, language, text));
        return null;
    }

    private string? SetNodeKey(DialogueNodeViewModel node, string key)
    {
        if (LevelText.CheckKey(key) is { } problem) return problem;
        Edit(node.Index, () =>
        {
            var isNew = _text!.TableOf(key) == null && _text.Get(key, 0) == null;
            node.Model.TextKey = key;
            if (isNew && _text.CanAdd) _text.SetAll(key, new[] { NewLineText });
        });
        return null;
    }

    private string? SetReplyKey(DialogueReplyViewModel reply, string key)
    {
        if (key != DialogueTree.AutoLinkKey && LevelText.CheckKey(key) is { } problem) return problem;
        Edit(reply, () =>
        {
            var isNew = key != DialogueTree.AutoLinkKey && _text!.TableOf(key) == null && _text.Get(key, 0) == null;
            reply.Model.TextKey = key;
            if (isNew && _text!.CanAdd) _text.SetAll(key, new[] { NewReplyText });
        });
        return null;
    }

    private string? SetNodeField(DialogueNodeViewModel node, string text, int maxLength, Action<DialogueNode, string> set)
    {
        text = text.Trim();
        if (DialogueTree.CheckFieldText(text, maxLength) is { } problem) return $"Use {problem}.";
        Edit(node.Index, () => set(node.Model, text));
        return null;
    }

    private void ChooseKind(bool condition, DialogueActionKind kind)
    {
        if (_selectedReply == null || !CanEdit) return;
        var reply = _selectedReply;
        var current = DialogueAction.Parse(condition ? reply.Model.Condition : reply.Model.Action);
        if (condition) _conditionKind = kind;
        else _actionKind = kind;

        // A kind that needs a name waits for it, unless the current name fits (a flag test turned round).
        var name = DialogueAction.IsFlagKind(kind) == current.UsesFlag || kind == current.Kind ? current.Name : "";
        if (kind == DialogueActionKind.None || name.Length > 0 && kind != DialogueActionKind.Other)
        {
            var expression = new DialogueAction(kind, name, kind == DialogueActionKind.Message ? current.Message : "");
            if (expression.Problem(condition) == null) WriteExpression(reply, condition, expression);
        }

        RefreshKinds();
        (condition ? ConditionName : ActionName)?.Refresh();
        if (!condition) ActionMessage?.Refresh();
    }

    private string? SetExpression(DialogueReplyViewModel reply, bool condition, string? name, string? message)
    {
        var kind = condition ? _conditionKind : _actionKind;
        var current = DialogueAction.Parse(condition ? reply.Model.Condition : reply.Model.Action);
        var expression = new DialogueAction(kind, (name ?? (current.Kind == kind ? current.Name : "")).Trim(),
            (message ?? (current.Kind == kind ? current.Message : "")).Trim());
        if (kind == DialogueActionKind.Message && expression.Message.Length == 0 && name != null)
        {
            // The title is in; the message key comes next.
            expression = expression with { Message = expression.Name };
        }

        if (expression.Problem(condition) is { } problem) return problem;
        WriteExpression(reply, condition, expression);
        return null;
    }

    private void WriteExpression(DialogueReplyViewModel reply, bool condition, DialogueAction expression)
    {
        var text = expression.Text;
        if ((condition ? reply.Model.Condition : reply.Model.Action) == text) return;
        Edit(reply, () =>
        {
            if (condition) reply.Model.Condition = text;
            else reply.Model.Action = text;
        });
    }

    /// <summary>Makes <paramref name="reply"/> lead to node <paramref name="target"/> (-1: end the conversation).</summary>
    internal void Link(DialogueReplyViewModel reply, int target)
    {
        if (!CanEdit || target < -1 || target >= _tree!.Nodes.Count || reply.Model.Next == target) return;
        Edit(reply, () => reply.Model.Next = target);
    }

    /// <summary>Adds a line at <paramref name="at"/> (canvas position; null: beside the selection) and selects it.</summary>
    internal void AddNode(Point? at, DialogueReplyViewModel? from = null)
    {
        if (!CanEdit || _tree!.Nodes.Count >= DialogueTree.MaxNodes) return;
        var position = at ?? NewNodeSpot();
        Edit(null, () =>
        {
            var key = _text!.CanAdd ? _text.NewKey(KeyPrefix()) : "";
            if (key.Length > 0) _text.SetAll(key, new[] { NewLineText });
            var index = _tree.AddNode(new DialogueNode { TextKey = key });
            SetPosition(index, position);
            if (from != null) from.Model.Next = index;
        });
        SelectedNode = Nodes[^1];
        SaveLayout();
    }

    private void DuplicateNode(DialogueNodeViewModel? node)
    {
        if (node == null || !CanEdit) return;
        var source = node;
        Edit(null, () =>
        {
            var index = _tree!.AddNode(source.Model.Clone());
            SetPosition(index, new Point(source.X + 30, source.Y + source.Height + RowGap));
        });
        SelectedNode = Nodes[^1];
        SaveLayout();
    }

    private void DeleteNode(DialogueNodeViewModel? node)
    {
        if (node == null || !CanEdit || _tree!.Nodes.Count <= 1) return;
        var index = node.Index;
        Edit(null, () =>
        {
            _tree.RemoveNode(index);
            if (index < _positions.Count) _positions.RemoveAt(index);
        });
        SelectedNode = null;
        SaveLayout();
    }

    private void AddReply(DialogueNodeViewModel? node)
    {
        if (node == null || !CanEdit || node.Model.Replies.Count >= DialogueTree.MaxReplies) return;
        var target = node;
        Edit(target.Index, () =>
        {
            var key = _text!.CanAdd ? NewReplyKey(target.Model) : "";
            if (key.Length > 0) _text.SetAll(key, new[] { NewReplyText });
            target.Model.Replies.Add(new DialogueReply { TextKey = key });
        });
        SelectedReply = Nodes[target.Index].Replies[^1];
    }

    private void DeleteReply(DialogueReplyViewModel? reply)
    {
        if (reply == null || !CanEdit) return;
        var (node, index) = (reply.Node.Index, reply.Index);
        Edit(node, () => _tree!.Nodes[node].Replies.RemoveAt(index));
        SelectedNode = Nodes[node];
    }

    private void MoveReply(DialogueReplyViewModel? reply, int by)
    {
        if (reply == null || !CanEdit) return;
        var (node, index) = (reply.Node.Index, reply.Index);
        var to = index + by;
        var replies = _tree!.Nodes[node].Replies;
        if (to < 0 || to >= replies.Count) return;
        Edit(node, () =>
        {
            var moved = replies[index];
            replies.RemoveAt(index);
            replies.Insert(to, moved);
        });
        SelectedReply = Nodes[node].Replies[to];
    }

    /// <summary>A reply key after its line's: "lort_3" gives "lort_3_o1", or a numbered key when that won't fit.</summary>
    private string NewReplyKey(DialogueNode node)
    {
        for (var n = 1; n <= DialogueTree.MaxReplies; n++)
        {
            var key = $"{node.TextKey}_o{n}";
            if (node.TextKey.Length > 0 && LevelText.CheckKey(key) == null && _text!.TableOf(key) == null &&
                _text.Get(key, 0) == null && UsesOf(key) == 0)
                return key;
        }

        return _text!.NewKey(KeyPrefix() + "_o");
    }

    /// <summary>New keys start with the tree's name: "lortimer.dbin" gives "lortimer_".</summary>
    private string KeyPrefix()
    {
        var stem = new string(Path.GetFileNameWithoutExtension(EntryName).Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        return stem.Length == 0 ? "line" : stem[..Math.Min(stem.Length, 8)];
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Layout (the editor's own, kept in the settings)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Moves a box (not an edit of the tree; kept in the settings when the drag ends).</summary>
    internal void MoveNode(DialogueNodeViewModel node, double x, double y)
    {
        node.SetPosition(Math.Max(0, x), Math.Max(0, y));
        SetPosition(node.Index, new Point(node.X, node.Y));
        foreach (var link in Links.Where(l => ReferenceEquals(l.From.Node, node) || ReferenceEquals(l.To, node))) link.Refresh();
        UpdateCanvasSize();
    }

    internal void SaveLayout()
    {
        if (_tree == null) return;
        var text = string.Join(";", Enumerable.Range(0, _tree.Nodes.Count).Select(i =>
            _positions.ElementAtOrDefault(i) is { } p ? FormattableString.Invariant($"{p.X:0},{p.Y:0}") : ""));
        App.Settings[_layoutSetting] = text;
    }

    private void LoadLayout()
    {
        _positions.Clear();
        var text = App.Settings.Get(_layoutSetting, "", addIfMissing: false) ?? "";
        foreach (var part in text.Split(';'))
        {
            var xy = part.Split(',');
            _positions.Add(xy.Length == 2 &&
                           double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                           double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                ? new Point(x, y)
                : null);
        }
    }

    private void SetPosition(int index, Point position)
    {
        while (_positions.Count <= index) _positions.Add(null);
        _positions[index] = position;
    }

    private Point NewNodeSpot()
    {
        if (_selectedNode != null) return new Point(_selectedNode.X + NodeWidth + ColumnGap, _selectedNode.Y);
        var right = Nodes.Count == 0 ? Margin : Nodes.Max(n => n.X) + NodeWidth + ColumnGap;
        return new Point(right, Margin);
    }

    /// <summary>Lays the lines out in columns: where they start, then each column the lines one reply further on.</summary>
    private void Arrange()
    {
        if (_tree == null) return;
        _positions.Clear();
        AutoLayout(Enumerable.Range(0, _tree.Nodes.Count).ToHashSet());
        Rebuild(_selectedNode?.Index, _selectedReply?.Index);
        SaveLayout();
    }

    /// <summary>Gives the <paramref name="unplaced"/> lines a place, in columns by how many replies they are from a start.</summary>
    private void AutoLayout(HashSet<int> unplaced)
    {
        if (_tree == null || unplaced.Count == 0) return;
        var column = new Dictionary<int, int>();
        var order = new List<int>();
        var starts = _starts.Where(s => s.Node is { } n && n >= 0 && n < _tree.Nodes.Count).Select(s => s.Node!.Value)
            .Concat(Enumerable.Range(0, _tree.Nodes.Count).Where(i => !_tree.LinksTo(i).Any()))
            .Concat(Enumerable.Range(0, _tree.Nodes.Count)).Distinct();
        foreach (var start in starts)
        {
            if (column.ContainsKey(start)) continue;
            var queue = new Queue<int>();
            column[start] = 0;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                order.Add(at);
                foreach (var next in _tree.Nodes[at].Replies.Select(r => r.Next).Where(n => n >= 0 && n < _tree.Nodes.Count))
                {
                    if (column.ContainsKey(next)) continue;
                    column[next] = column[at] + 1;
                    queue.Enqueue(next);
                }
            }
        }

        var placedRight = _positions.Where((p, i) => p != null && !unplaced.Contains(i)).Select(p => p!.Value.X + NodeWidth + ColumnGap)
            .DefaultIfEmpty(Margin).Max();
        var left = unplaced.Count == _tree.Nodes.Count ? Margin : placedRight;
        var bottoms = new Dictionary<int, double>();
        foreach (var index in order.Where(unplaced.Contains))
        {
            var c = column[index];
            var y = bottoms.GetValueOrDefault(c, Margin);
            SetPosition(index, new Point(left + c * (NodeWidth + ColumnGap), y));
            bottoms[c] = y + NodeHeight(_tree.Nodes[index]) + RowGap;
        }
    }

    public static double NodeHeight(DialogueNode node) =>
        HeaderHeight + LineHeight + node.Replies.Count * ReplyHeight + FooterHeight;

    private void UpdateCanvasSize()
    {
        CanvasWidth = Nodes.Count == 0 ? 800 : Math.Max(800, Nodes.Max(n => n.X + NodeWidth) + 300);
        CanvasHeight = Nodes.Count == 0 ? 600 : Math.Max(600, Nodes.Max(n => n.Y + n.Height) + 300);
        OnPropertyChanged(nameof(CanvasWidth));
        OnPropertyChanged(nameof(CanvasHeight));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Reading and writing
    // ─────────────────────────────────────────────────────────────────────────

    protected override bool IsLoaded => _tree != null;

    protected override IEnumerable<string> CompanionEntries => _text?.EntryNames() ?? Enumerable.Empty<string>();

    protected override void Load(byte[] bytes)
    {
        _text = LevelText.Read(Archive, _gameText);
        var script = Archive.GetEntryBytes("script.scr");
        _script = script != null && EditableScript.TryLoad(script, out var loaded, out _) ? loaded : null;
        _starts = _script != null ? DialogueStarts.Find(_script, EntryName) : Array.Empty<DialogueStart>();

        try
        {
            _tree = DialogueTree.Read(bytes);
        }
        catch (InvalidDataException ex)
        {
            _tree = null;
            Nodes.Clear();
            Links.Clear();
            ReadOnlyReason = $"This dialogue tree can't be edited: {ex.Message} Its contents are in Details.";
            OnPropertyChanged(nameof(Summary));
            return;
        }

        if (_positions.Count == 0) LoadLayout();
        Rebuild(_selectedNode?.Index, _selectedReply?.Index);
        OnPropertyChanged(nameof(StartsText));
        OnPropertyChanged(nameof(TextTablesText));
        OnPropertyChanged(nameof(ScriptFunctions));
    }

    protected override byte[] Serialize() => _tree!.ToArray();

    protected override IEnumerable<(string Entry, byte[] Bytes)> SerializeCompanions() =>
        _text?.ChangedFiles() ?? Enumerable.Empty<(string, byte[])>();

    protected override void ReadSaved(byte[] saved)
    {
        try { _savedTree = DialogueTree.Read(saved); }
        catch (InvalidDataException) { _savedTree = null; }
    }

    protected override int MarkChanges()
    {
        if (_tree == null) return 0;
        var savedText = SavedText();
        var changes = 0;
        foreach (var node in Nodes)
        {
            var saved = _savedTree != null && node.Index < _savedTree.Nodes.Count ? _savedTree.Nodes[node.Index] : null;
            var textChanged = savedText != null && TextChanged(node.Model.TextKey, savedText);
            var modified = saved == null || !SameNode(saved, node.Model) || textChanged ||
                           node.Model.Replies.Any(r => savedText != null && !r.IsAutoLink && TextChanged(r.TextKey, savedText));
            node.IsModified = modified;
            if (modified) changes++;
        }

        if (_savedTree != null && _savedTree.Nodes.Count > _tree.Nodes.Count) changes += _savedTree.Nodes.Count - _tree.Nodes.Count;
        foreach (var value in Values)
        {
            value.SetSaved(null);
        }

        return changes;
    }

    private bool TextChanged(string key, LevelText saved) =>
        key.Length > 0 && Enumerable.Range(0, LevelText.Languages.Count).Any(l => saved.Get(key, l) != _text!.Get(key, l));

    private static bool SameNode(DialogueNode a, DialogueNode b) =>
        a.TextKey == b.TextKey && a.Voice == b.Voice && a.Face == b.Face && a.Replies.Count == b.Replies.Count &&
        a.Replies.Zip(b.Replies).All(p => p.First.TextKey == p.Second.TextKey && p.First.Condition == p.Second.Condition &&
                                          p.First.Action == p.Second.Action && p.First.Next == p.Second.Next);

    /// <summary>The level's text as last saved (read again only when a save changed it).</summary>
    private LevelText? SavedText()
    {
        if (_text == null) return null;
        var files = _text.EntryNames().ToDictionary(e => e, SavedBytes);
        if (_savedTextFiles != null && _savedText != null && files.Count == _savedTextFiles.Count &&
            files.All(f => _savedTextFiles.TryGetValue(f.Key, out var b) && ReferenceEquals(b, f.Value)))
            return _savedText;
        _savedTextFiles = files;
        _savedText = LevelText.FromFiles(files.Select(f => (f.Key, f.Value)), Path.GetFileNameWithoutExtension(Archive.Name));
        return _savedText;
    }

    private byte[] SavedBytes(string entry)
    {
        if (World.TryGetSavedEdit(Archive, entry, out var saved)) return saved;
        if (Archive.Directory.TryGetValue(entry, out var info))
        {
            _originals.TryGetValue(entry, out var original);
            if (original == null)
            {
                original = Archive.FileData.AsSpan(info.StartOffset, info.Length).ToArray();
                _originals[entry] = original;
            }

            return original;
        }

        return Array.Empty<byte>();
    }

    private readonly Dictionary<string, byte[]> _originals = new();

    protected override object? FirstChange() => Nodes.FirstOrDefault(n => n.IsModified)?.Index;

    protected override void Reveal(object? focus)
    {
        switch (focus)
        {
            case int node when node >= 0 && node < Nodes.Count:
                SelectedNode = Nodes[node];
                RevealRequested?.Invoke(Nodes[node]);
                break;
        }
    }

    /// <summary>Raised to bring a line into view (after undo, redo or a search).</summary>
    public event Action<DialogueNodeViewModel>? RevealRequested;

    /// <summary>Re-reads the tree into the graph, keeping the selection where it can.</summary>
    private void Rebuild(int? selectedNode, int? selectedReply)
    {
        if (_tree == null) return;
        var unplaced = Enumerable.Range(0, _tree.Nodes.Count)
            .Where(i => i >= _positions.Count || _positions[i] == null).ToHashSet();
        AutoLayout(unplaced);
        while (_positions.Count > _tree.Nodes.Count) _positions.RemoveAt(_positions.Count - 1);

        _selectedNode = null;
        _selectedReply = null;
        Nodes.Clear();
        for (var i = 0; i < _tree.Nodes.Count; i++)
        {
            var p = _positions[i] ?? new Point(Margin, Margin);
            Nodes.Add(new DialogueNodeViewModel(this, i, _tree.Nodes[i], p.X, p.Y));
        }

        Links.Clear();
        foreach (var reply in Nodes.SelectMany(n => n.Replies))
        {
            if (reply.Model.Next >= 0 && reply.Model.Next < Nodes.Count) Links.Add(new DialogueLinkViewModel(this, reply, Nodes[reply.Model.Next]));
        }

        if (selectedNode is { } n && n < Nodes.Count)
        {
            _selectedNode = Nodes[n];
            _selectedNode.IsSelected = true;
            if (selectedReply is { } r && r < _selectedNode.Replies.Count)
            {
                _selectedReply = _selectedNode.Replies[r];
                _selectedReply.IsSelected = true;
            }
        }

        UpdateCanvasSize();
        RefreshProblems();
        OnPropertyChanged(nameof(Summary));
        OnSelectionChanged();
        Preview.TreeChanged();
    }

    /// <summary>The tree as text, for the Details view.</summary>
    public string Describe() => _tree?.Describe(k => TextOf(k, 0)) ?? "";

    // ─────────────────────────────────────────────────────────────────────────
    // Preview
    // ─────────────────────────────────────────────────────────────────────────

    public DialoguePreviewViewModel Preview { get; }

    public bool ShowPreview
    {
        get => _showPreview;
        set => SetProperty(ref _showPreview, value);
    }

    internal DialogueTree? Tree => _tree;
    internal IReadOnlyList<DialogueStart> Starts => _starts;

    private void PreviewFrom(DialogueNodeViewModel? node)
    {
        if (node == null) return;
        ShowPreview = true;
        Preview.StartAt(node.Index);
    }

    /// <summary>Selects and shows a line (from the preview).</summary>
    internal void Show(int node)
    {
        if (node < 0 || node >= Nodes.Count) return;
        SelectedNode = Nodes[node];
        RevealRequested?.Invoke(Nodes[node]);
    }

    private static string Trim(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    private static string SettingName(string text) =>
        new(text.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
}

// ═════════════════════════════════════════════════════════════════════════════
// Graph items
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>A line on the graph: its box, its text and its replies.</summary>
public sealed class DialogueNodeViewModel : ObservableObject
{
    private readonly DialogueEditorViewModel _owner;
    private bool _isSelected;
    private bool _isModified;

    public DialogueNodeViewModel(DialogueEditorViewModel owner, int index, DialogueNode model, double x, double y)
    {
        _owner = owner;
        Index = index;
        Model = model;
        X = x;
        Y = y;
        Replies = new ObservableCollection<DialogueReplyViewModel>(
            model.Replies.Select((r, i) => new DialogueReplyViewModel(owner, this, i, r)));
        var starts = owner.StartsAt(index);
        IsStart = starts.Count > 0;
        StartNote = IsStart ? string.Join("\n", starts.Select(s => "Started by " + s.Describe())) : "";
        IsUnreached = !owner.IsReached(index);
    }

    public int Index { get; }
    public DialogueNode Model { get; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Width => DialogueEditorViewModel.NodeWidth;
    public double Height => DialogueEditorViewModel.NodeHeight(Model);

    public ObservableCollection<DialogueReplyViewModel> Replies { get; }

    public string Title => $"Line {Index}";
    public string Key => Model.TextKey.Length > 0 ? Model.TextKey : "(no key)";
    public string Text => _owner.ShowText(Model.TextKey);
    public bool HasVoice => Model.Voice.Length > 0;
    public string VoiceNote => HasVoice ? $"Voice: {Model.Voice}" + (Model.Face.Length > 0 ? $"\nFace: {Model.Face}" : "") : "Silent";
    public bool IsStart { get; }
    public string StartNote { get; }
    public bool IsUnreached { get; }
    public bool HasNoReplies => Model.Replies.Count == 0;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsModified
    {
        get => _isModified;
        set => SetProperty(ref _isModified, value);
    }

    internal void SetPosition(double x, double y)
    {
        X = x;
        Y = y;
        OnPropertyChanged(nameof(X));
        OnPropertyChanged(nameof(Y));
        foreach (var reply in Replies) reply.RefreshPort();
    }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(Text));
        foreach (var reply in Replies) reply.RefreshText();
    }
}

/// <summary>A reply row in a line's box, with its port (where its link leaves).</summary>
public sealed class DialogueReplyViewModel : ObservableObject
{
    private readonly DialogueEditorViewModel _owner;
    private bool _isSelected;

    public DialogueReplyViewModel(DialogueEditorViewModel owner, DialogueNodeViewModel node, int index, DialogueReply model)
    {
        _owner = owner;
        Node = node;
        Index = index;
        Model = model;
    }

    public DialogueNodeViewModel Node { get; }
    public int Index { get; }
    public DialogueReply Model { get; }
    public string Title => $"Line {Node.Index}, reply {Index + 1}";

    public string Text => Model.IsAutoLink ? "(goes on by itself)" : _owner.ShowText(Model.TextKey);
    public bool IsAutoLink => Model.IsAutoLink;
    public bool HasCondition => Model.Condition.Length > 0;
    public bool HasAction => Model.Action.Length > 0;
    public string ConditionText => DialogueAction.Parse(Model.Condition).Describe();
    public string ActionText => DialogueAction.Parse(Model.Action).Describe();
    public bool Ends => Model.Next < 0;
    public string NextText => Model.Next < 0 ? "end" : $"→ {Model.Next}";

    public string ToolTip =>
        (Model.IsAutoLink ? "Goes on by itself, without being shown" : $"{Model.TextKey}: {_owner.ShowText(Model.TextKey)}") +
        (HasCondition ? $"\nShown {ConditionText} ({Model.Condition})" : "") +
        (HasAction ? $"\nWhen chosen: {ActionText} ({Model.Action})" : "") +
        (Model.Next < 0 ? "\nEnds the conversation" : $"\nLeads to line {Model.Next}") +
        "\nDrag the dot to another line to link it there, or to empty space for a new line.";

    /// <summary>Where the link leaves the box (canvas coordinates).</summary>
    public double PortX => Node.X + DialogueEditorViewModel.NodeWidth;
    public double PortY => Node.Y + DialogueEditorViewModel.HeaderHeight + DialogueEditorViewModel.LineHeight +
                           (Index + 0.5) * DialogueEditorViewModel.ReplyHeight;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    internal void RefreshPort()
    {
        OnPropertyChanged(nameof(PortX));
        OnPropertyChanged(nameof(PortY));
    }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(ToolTip));
    }
}

/// <summary>An arrow from a reply to the line it leads to.</summary>
public sealed class DialogueLinkViewModel : ObservableObject
{
    private readonly DialogueEditorViewModel _owner;

    public DialogueLinkViewModel(DialogueEditorViewModel owner, DialogueReplyViewModel from, DialogueNodeViewModel to)
    {
        _owner = owner;
        From = from;
        To = to;
        Refresh();
    }

    public DialogueReplyViewModel From { get; }
    public DialogueNodeViewModel To { get; }
    public bool IsAutoLink => From.Model.IsAutoLink;
    public Geometry Curve { get; private set; } = Geometry.Empty;
    public Geometry Head { get; private set; } = Geometry.Empty;

    /// <summary>True when the link touches the selected line or reply.</summary>
    public bool IsHighlighted => ReferenceEquals(_owner.SelectedReply, From) ||
                                 _owner.SelectedReply == null && (ReferenceEquals(_owner.SelectedNode, From.Node) ||
                                                                  ReferenceEquals(_owner.SelectedNode, To));

    internal void RefreshSelection() => OnPropertyChanged(nameof(IsHighlighted));

    internal void Refresh()
    {
        var (x1, y1) = (From.PortX + 6, From.PortY);
        var (x2, y2) = (To.X - 2, To.Y + DialogueEditorViewModel.HeaderHeight / 2);
        var reach = Math.Max(50, Math.Abs(x2 - x1) / 2);
        if (x2 < x1 + 20) reach = Math.Max(reach, 120); // a link back to the left loops round
        var curve = new PathGeometry(new[]
        {
            new PathFigure(new Point(x1, y1), new PathSegment[]
            {
                new BezierSegment(new Point(x1 + reach, y1), new Point(x2 - reach, y2), new Point(x2, y2), true)
            }, false)
        });
        curve.Freeze();
        var head = new PathGeometry(new[]
        {
            new PathFigure(new Point(x2, y2), new PathSegment[]
            {
                new LineSegment(new Point(x2 - 9, y2 - 5), true),
                new LineSegment(new Point(x2 - 9, y2 + 5), true)
            }, true)
        });
        head.Freeze();
        Curve = curve;
        Head = head;
        OnPropertyChanged(nameof(Curve));
        OnPropertyChanged(nameof(Head));
    }
}

/// <summary>An item of a list: the value it stands for and what it shows.</summary>
public sealed record DialogueChoice(int Value, string Title)
{
    public override string ToString() => Title;
}

/// <summary>A box of the details panel (a text, a key, a voice clip, a condition's flag…).</summary>
public sealed class DialogueValueViewModel : EditValueViewModel
{
    private readonly DialogueEditorViewModel _owner;
    private readonly string _name;
    private readonly Func<string> _context;
    private readonly string _description;
    private readonly Func<string> _read;
    private readonly Func<string, string?> _apply;
    private readonly Func<IReadOnlyList<string>>? _choices;

    public DialogueValueViewModel(DialogueEditorViewModel owner, string name, Func<string> context, string description,
        Func<string> read, Func<string, string?> apply, double width, Func<IReadOnlyList<string>>? choices)
    {
        _owner = owner;
        _name = name;
        _context = context;
        _description = description;
        _read = read;
        _apply = apply;
        _choices = choices;
        BoxWidth = width;
        Refresh();
    }

    public override string Name => _name;
    public override string Context => _context();
    public override string Value => _read();
    public override bool IsEditable => !_owner.IsReadOnly;

    /// <summary>The box's width; 0 stretches it.</summary>
    public double BoxWidth { get; }

    public IReadOnlyList<string>? Choices => _choices?.Invoke();
    public bool HasChoices => _choices != null;

    /// <summary>Notes the list for a choice, e.g. "free" for a story flag no other quest uses, "added" for one the executable adds.</summary>
    public string Note(string choice) => StoryFlags.Note(choice, _owner.AddedFlags());

    internal void RefreshChoices() => OnPropertyChanged(nameof(Choices));

    protected override IEnumerable<string> Describe()
    {
        yield return _description;
    }

    public override void Commit() => _owner.Commit(this, _apply);
}

// ═════════════════════════════════════════════════════════════════════════════
// Preview
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>Plays the tree as the game would, with story flags and functions that can be switched.</summary>
public sealed class DialoguePreviewViewModel : ObservableObject
{
    private readonly DialogueEditorViewModel _owner;
    private DialoguePlayer? _player;
    private DialogueStep? _step;
    private int _startNode;

    public DialoguePreviewViewModel(DialogueEditorViewModel owner)
    {
        _owner = owner;
        RestartCommand = new RelayCommand(() => StartAt(_startNode), () => _owner.Tree != null);
        ChooseCommand = new RelayCommand(p => Choose(p as PreviewReply), p => p is PreviewReply);
    }

    public ObservableCollection<PreviewLine> Lines { get; } = new();
    public ObservableCollection<PreviewReply> Replies { get; } = new();
    public ObservableCollection<PreviewToggle> Flags { get; } = new();
    public ObservableCollection<PreviewToggle> Functions { get; } = new();

    public IReadOnlyList<DialogueChoice> StartChoices { get; private set; } = Array.Empty<DialogueChoice>();

    public int StartNode
    {
        get => _startNode;
        set => StartAt(value);
    }

    public string Status { get; private set; } = "";
    public bool HasFlags => Flags.Count > 0;
    public bool HasFunctions => Functions.Count > 0;

    public ICommand RestartCommand { get; }
    public ICommand ChooseCommand { get; }

    /// <summary>The tree changed: offer its starts again and play from the same line.</summary>
    internal void TreeChanged()
    {
        var tree = _owner.Tree;
        if (tree == null) return;
        var starts = _owner.Starts.Where(s => s.Node is { } n && n < tree.Nodes.Count).Select(s => s.Node!.Value).Distinct().ToList();
        StartChoices = starts.Select(n => new DialogueChoice(n, $"Line {n} (the script starts here)"))
            .Concat(Enumerable.Range(0, tree.Nodes.Count).Where(n => !starts.Contains(n)).Select(n => new DialogueChoice(n, $"Line {n}")))
            .ToList();
        OnPropertyChanged(nameof(StartChoices));

        var flags = new List<string>();
        var functions = new List<string>();
        foreach (var reply in tree.Nodes.SelectMany(n => n.Replies))
        {
            var condition = DialogueAction.Parse(reply.Condition);
            var action = DialogueAction.Parse(reply.Action);
            if (condition.UsesFlag) flags.Add(condition.Name);
            if (action.UsesFlag) flags.Add(action.Name);
            if (condition.Kind == DialogueActionKind.Function) functions.Add(condition.Name);
        }

        Sync(Flags, flags.Distinct().ToList(), false);
        Sync(Functions, functions.Distinct().ToList(), true);
        OnPropertyChanged(nameof(HasFlags));
        OnPropertyChanged(nameof(HasFunctions));
        if (_startNode >= tree.Nodes.Count) _startNode = starts.FirstOrDefault();
        if (_step == null) _startNode = starts.Count > 0 ? starts[0] : 0;
        StartAt(_startNode, false);
    }

    private void Sync(ObservableCollection<PreviewToggle> toggles, IReadOnlyList<string> names, bool defaultOn)
    {
        var old = toggles.ToDictionary(t => t.Name, t => t.IsOn);
        toggles.Clear();
        foreach (var name in names)
        {
            toggles.Add(new PreviewToggle(this, name, old.GetValueOrDefault(name, defaultOn)));
        }
    }

    /// <summary>
    /// Starts the conversation at <paramref name="node"/>, with the flags as they are ticked; <paramref name="reveal"/>
    /// selects the line it gets to in the graph.
    /// </summary>
    internal void StartAt(int node, bool reveal = true)
    {
        var tree = _owner.Tree;
        if (tree == null || tree.Nodes.Count == 0) return;
        _startNode = Math.Clamp(node, 0, tree.Nodes.Count - 1);
        OnPropertyChanged(nameof(StartNode));
        _player = new DialoguePlayer(tree);
        foreach (var flag in Flags) _player.Flags[flag.Name] = flag.IsOn;
        foreach (var function in Functions) _player.Functions[function.Name] = function.IsOn;
        Lines.Clear();
        Show(_player.Start(_startNode), reveal);
    }

    private void Choose(PreviewReply? reply)
    {
        if (reply == null || _player == null || _step == null || _step.Ended) return;
        Lines.Add(new PreviewLine(_owner, -1, "» " + reply.Text, true));
        Show(_player.Choose(_step, reply.Index), true);
        // Flags the action set are ticked, so a restart begins from here.
        foreach (var flag in Flags)
        {
            if (_player.Flags.TryGetValue(flag.Name, out var on)) flag.SetQuietly(on);
        }
    }

    private void Show(DialogueStep step, bool reveal)
    {
        _step = step;
        foreach (var effect in step.Effects) Lines.Add(new PreviewLine(_owner, -1, "(" + effect + ")", true));
        foreach (var node in step.Lines)
        {
            Lines.Add(new PreviewLine(_owner, node, _owner.ShowText(_owner.Tree!.Nodes[node].TextKey), false));
        }

        Replies.Clear();
        if (!step.Ended)
        {
            var tree = _owner.Tree!;
            foreach (var index in step.Replies)
            {
                Replies.Add(new PreviewReply(index, _owner.ShowText(tree.Nodes[step.Node].Replies[index].TextKey)));
            }
        }

        Status = step.Ended ? "The conversation ends." : $"{Plural.Of(step.Replies.Count, "reply", "replies")} to choose from";
        OnPropertyChanged(nameof(Status));
        if (reveal && step.Lines.Count > 0) _owner.Show(step.Lines[^1]);
    }

    internal void Refresh() => StartAt(_startNode, false);

    internal void ToggleChanged() => StartAt(_startNode);
}

public sealed class PreviewLine
{
    private readonly DialogueEditorViewModel _owner;

    public PreviewLine(DialogueEditorViewModel owner, int node, string text, bool isNote)
    {
        _owner = owner;
        Node = node;
        Text = text;
        IsNote = isNote;
        ShowCommand = new RelayCommand(() => _owner.Show(Node), () => Node >= 0);
    }

    public int Node { get; }
    public string Text { get; }
    public bool IsNote { get; }
    public string Label => Node >= 0 ? $"{Node}" : "";
    public ICommand ShowCommand { get; }
}

public sealed record PreviewReply(int Index, string Text);

/// <summary>A story flag or script function the preview can switch.</summary>
public sealed class PreviewToggle : ObservableObject
{
    private readonly DialoguePreviewViewModel _owner;
    private bool _isOn;

    public PreviewToggle(DialoguePreviewViewModel owner, string name, bool isOn)
    {
        _owner = owner;
        Name = name;
        _isOn = isOn;
    }

    public string Name { get; }

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (!SetProperty(ref _isOn, value)) return;
            _owner.ToggleChanged();
        }
    }

    internal void SetQuietly(bool on)
    {
        if (_isOn == on) return;
        _isOn = on;
        OnPropertyChanged(nameof(IsOn));
    }
}
