// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/WorldExplorer/ConversationCopyModel.cs
//
// What the Copy a Conversation window (ConversationCopyWindow) shows: the levels to take conversations from, those of the one picked, and
// what taking the ticked ones brings (JetBlackEngineLib's ConversationCopy). No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Scripting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WorldExplorer;

/// <summary>A level's GOB to take conversations from.</summary>
public sealed record ConversationSourceFile(string Path, string Text)
{
    public override string ToString() => Text;
}

/// <summary>A conversation of the level picked.</summary>
public sealed class ConversationRow
{
    internal ConversationRow(string file, string title, string line)
    {
        File = file;
        Title = title;
        Line = line;
    }

    /// <summary>The dialogue tree's file name.</summary>
    public string File { get; }

    /// <summary>"Ipswitch · 18 lines, 18 with a voice (uncle.dbin)".</summary>
    public string Title { get; }

    /// <summary>Its first line's text, in English.</summary>
    public string Line { get; }

    public bool Take { get; set; }
}

public sealed class ConversationCopyModel
{
    private readonly ConversationLevel _to;
    private readonly Func<string, int, string?>? _gameText;
    private ConversationLevel? _from;

    /// <param name="to">The open level.</param>
    /// <param name="openGob">Its GOB's path: it isn't offered as a level to take from.</param>
    /// <param name="folders">Where to look for the others (the open file's folder, the game's data folder).</param>
    /// <param name="gameText">Finds a key in GTEXT.LMP, when it is at hand.</param>
    public ConversationCopyModel(ConversationLevel to, string openGob, IEnumerable<string?> folders, Func<string, int, string?>? gameText)
    {
        _to = to;
        _gameText = gameText;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(openGob) };
        var found = new List<ConversationSourceFile>();
        foreach (var folder in folders.Where(f => !string.IsNullOrEmpty(f) && Directory.Exists(f)))
        {
            foreach (var path in Directory.EnumerateFiles(folder!).Where(f => Path.GetExtension(f).Equals(".gob", StringComparison.OrdinalIgnoreCase))
                         .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (seen.Add(Path.GetFullPath(path)))
                    found.Add(new ConversationSourceFile(path, $"{Path.GetFileNameWithoutExtension(path).ToUpperInvariant()}   ({Path.GetDirectoryName(Path.GetFullPath(path))})"));
            }
        }

        Sources = found;
    }

    /// <summary>The level conversations go to ("tavern2").</summary>
    public string LevelName => _to.Name;

    public List<ConversationSourceFile> Sources { get; }

    /// <summary>The level to start with: the Tavern, where most of the game's conversations are, else the first.</summary>
    public ConversationSourceFile? First => Sources.FirstOrDefault(s => Path.GetFileNameWithoutExtension(s.Path).Equals("tavern", StringComparison.OrdinalIgnoreCase)) ?? Sources.FirstOrDefault();

    public IReadOnlyList<ConversationRow> Rows { get; private set; } = Array.Empty<ConversationRow>();

    /// <summary>Why the level picked can't be used, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>What taking the ticked conversations does; null when none is ticked or it can't be done.</summary>
    public ConversationCopy? Plan { get; private set; }

    /// <summary>Adds a GOB from anywhere to the list.</summary>
    public ConversationSourceFile AddSource(string path)
    {
        if (Sources.FirstOrDefault(s => string.Equals(Path.GetFullPath(s.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) is { } there) return there;
        var source = new ConversationSourceFile(path, $"{Path.GetFileNameWithoutExtension(path).ToUpperInvariant()}   ({Path.GetDirectoryName(Path.GetFullPath(path))})");
        Sources.Insert(0, source);
        return source;
    }

    /// <summary>Reads the level's conversations.</summary>
    public void Pick(ConversationSourceFile? source)
    {
        Rows = Array.Empty<ConversationRow>();
        Problem = null;
        Plan = null;
        _from = null;
        if (source == null) return;
        try
        {
            _from = Open(new GobFile(EngineVersion.DarkAlliance, source.Path), source.Path);
            Rows = Describe(_from);
            if (Rows.Count == 0) Problem = $"{_from.Name} has no conversations.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            Problem = $"{Path.GetFileName(source.Path)} can't be read: {ex.Message}";
        }
    }

    /// <summary>A level's own archive in <paramref name="gob"/>, with its banks beside the file.</summary>
    /// <exception cref="InvalidDataException">The GOB has no archive of the level's name.</exception>
    public static ConversationLevel Open(GobFile gob, string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        var lmp = LevelArchive(gob, path) ?? throw new InvalidDataException($"it has no {name}.lmp, a level's own archive.");
        return new ConversationLevel(name, lmp.EffectiveEntryNames().Select(n => (n, lmp.GetEntryBytes(n) ?? Array.Empty<byte>())),
            extension => PendingVoices.BankBeside(path, extension) is { } bank ? File.OpenRead(bank) : null);
    }

    /// <summary>The archive named after the level, which holds its dialogue: tavern.lmp in TAVERN.GOB.</summary>
    public static LmpFile? LevelArchive(GobFile gob, string path)
    {
        var name = Path.GetFileNameWithoutExtension(path) + ".lmp";
        var lmp = gob.Directory.Values.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        lmp?.EnsureDirectory();
        return lmp;
    }

    private static List<ConversationRow> Describe(ConversationLevel level)
    {
        var text = LevelText.FromFiles(level.Files.Where(f => f.Name.EndsWith(".uni", StringComparison.OrdinalIgnoreCase)), level.Name);
        var script = level.File("script.scr") is { Length: > 0 } scr && EditableScript.TryLoad(scr, out var loaded, out _) ? loaded : null;
        var rows = new List<ConversationRow>();
        foreach (var file in level.Trees)
        {
            DialogueTree tree;
            try
            {
                tree = DialogueTree.Read(level.File(file)!);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            var speakers = script == null ? new List<string>() : DialogueStarts.Find(script, file).Select(s => s.Speaker).Where(s => s != "?").Distinct().ToList();
            var voices = tree.Nodes.Count(n => n.Voice.Length > 0);
            var line = tree.Nodes.Select(n => text.Get(n.TextKey, 0)).FirstOrDefault(t => !string.IsNullOrEmpty(t)) ?? "";
            rows.Add(new ConversationRow(file,
                $"{(speakers.Count > 0 ? string.Join(", ", speakers) : Path.GetFileNameWithoutExtension(file))}  ·  {Count(tree.Nodes.Count, "line")}, " +
                $"{(voices == tree.Nodes.Count ? "all voiced" : voices == 0 ? "no voices" : $"{voices} voiced")}  ({file})", line));
        }

        return rows;
    }

    /// <summary>Works out what the ticked conversations bring, for <see cref="Plan"/> and <see cref="Summary"/>.</summary>
    public void Update()
    {
        Plan = null;
        if (_from == null || Rows.Count == 0) return;
        Problem = null;
        if (!Rows.Any(r => r.Take)) return;
        try
        {
            Plan = ConversationCopy.Plan(_from, _to, Rows.Where(r => r.Take).Select(r => r.File).ToList(), _gameText);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Problem = ex.Message;
        }
    }

    /// <summary>What the ticked conversations bring, in a sentence or two.</summary>
    public string Summary
    {
        get
        {
            if (Problem != null) return Problem;
            if (Plan is not { } plan) return "Tick the conversations to copy.";
            if (plan.Files.Count == 0) return $"{LevelName} has all of it already.";
            var text = $"Copies {Count(plan.Lines, "line")} with {Count(plan.Texts, "text")} in five languages, {Count(plan.Voices, "voice")} and " +
                       $"{Count(plan.Animations, "talking animation")}.";
            if (plan.Clips.Count > 0)
            {
                var banks = VoiceList.Languages.Where(l => plan.Clips.Any(c => c.Extension == l.Extension)).Select(l => l.Extension).ToList();
                text += $" The voices go in {LevelName.ToUpperInvariant()}{string.Join(", ", banks)} beside the GOB when you save it (about {plan.BankBytes / 1048576.0:0.0} MB each): " +
                        "put those files on the disc with it.";
            }

            if (plan.Renamed.Count > 0)
                text += $" {LevelName} uses {Count(plan.Renamed.Count, "of the text keys", "of the text keys")} for something else, so {(plan.Renamed.Count == 1 ? "it gets" : "they get")} a new name.";
            return text;
        }
    }

    /// <summary>What to know about it, one a line.</summary>
    public IReadOnlyList<string> Notes => (IReadOnlyList<string>?)Plan?.Notes ?? Array.Empty<string>();

    private static string Count(int n, string one, string? many = null) => $"{n:N0} {(n == 1 ? one : many ?? one + "s")}";
}
