// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/LevelText.cs
//
// The text a level's dialogue shows: the .uni files in the level's archive, one per language for each of its
// tables (tavern.lmp has act1.uni and tavern.uni, with act1_fr.uni, tavern_fr.uni and so on). The game loads
// its own language's files with the level, and GTEXT.LMP's, and finds a key in all of them; a key it can't
// find shows as "NF:" and the key. A dialogue's keys are nearly all in the level's own files (Fayed's
// "fayedBye" is in GTEXT).
//
// The level files are rewritten only when one of their texts changes, laid out as the game's own (see
// UniTextFile). Their characters must be ones the game's font draws: those of GTEXT and of the levels' own
// texts (which add *, the curly double quotes and Ü).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.Dialogue;

public sealed class LevelText
{
    /// <summary>The languages, English first: each file's name ends with the suffix before ".uni".</summary>
    public static readonly IReadOnlyList<(string Suffix, string Language)> Languages = new[]
    {
        ("", "English"), ("_fr", "French"), ("_ge", "German"), ("_it", "Italian"), ("_sp", "Spanish")
    };

    /// <summary>Every character the game's texts use: those its font draws.</summary>
    public const string Characters = GameText.TextCharacters + "*“”Ü";

    private readonly List<Table> _tables;
    private readonly Func<string, int, string?>? _gameText;

    private sealed class Table
    {
        public Table(string stem) => Stem = stem;
        public string Stem { get; }
        public readonly string?[] Entries = new string?[Languages.Count];
        public readonly UniTextFile?[] Files = new UniTextFile?[Languages.Count];
        public readonly bool[] Changed = new bool[Languages.Count];
    }

    private LevelText(List<Table> tables, string defaultStem, Func<string, int, string?>? gameText, List<string> problems)
    {
        _tables = tables;
        DefaultStem = defaultStem;
        _gameText = gameText;
        Problems = problems;
    }

    /// <summary>The level's tables (e.g. "act1", "tavern"), in archive order.</summary>
    public IReadOnlyList<string> Stems => _tables.Select(t => t.Stem).ToList();

    /// <summary>The table new texts go in: the one named after the level, else the first.</summary>
    public string DefaultStem { get; }

    /// <summary>Text files that couldn't be read.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// Reads the .uni files of <paramref name="archive"/> as they now are (pending edits included).
    /// <paramref name="gameText"/> finds a key in GTEXT.LMP (key, language), when it is at hand.
    /// </summary>
    public static LevelText Read(LmpFile archive, Func<string, int, string?>? gameText = null) =>
        FromFiles(archive.EffectiveEntryNames().Where(n => n.EndsWith(".uni", StringComparison.OrdinalIgnoreCase))
                .Select(n => (n, archive.GetEntryBytes(n) ?? Array.Empty<byte>())),
            Path.GetFileNameWithoutExtension(archive.Name), gameText);

    /// <summary>The text of the .uni files given (entry name, bytes), of the level <paramref name="level"/>.</summary>
    public static LevelText FromFiles(IEnumerable<(string Entry, byte[] Bytes)> files, string level,
        Func<string, int, string?>? gameText = null)
    {
        var tables = new List<Table>();
        var problems = new List<string>();
        foreach (var (name, bytes) in files)
        {
            var (stem, language) = Split(name);
            var table = tables.FirstOrDefault(t => string.Equals(t.Stem, stem, StringComparison.OrdinalIgnoreCase));
            if (table == null) tables.Add(table = new Table(stem));
            if (table.Entries[language] != null) continue;
            try
            {
                table.Files[language] = UniTextFile.Read(bytes);
                table.Entries[language] = name;
            }
            catch (InvalidDataException ex)
            {
                problems.Add($"{name}: {ex.Message}");
            }
        }

        var own = tables.FirstOrDefault(t => string.Equals(t.Stem, level, StringComparison.OrdinalIgnoreCase));
        return new LevelText(tables, (own ?? tables.FirstOrDefault())?.Stem ?? level, gameText, problems);
    }

    /// <summary>The table and language of a .uni file's name: "act1_fr.uni" is ("act1", 1).</summary>
    public static (string Stem, int Language) Split(string entryName)
    {
        var stem = Path.GetFileNameWithoutExtension(entryName);
        for (var i = 1; i < Languages.Count; i++)
        {
            if (stem.EndsWith(Languages[i].Suffix, StringComparison.OrdinalIgnoreCase))
                return (stem[..^Languages[i].Suffix.Length], i);
        }

        return (stem, 0);
    }

    /// <summary>True when the level has text files to put new texts in.</summary>
    public bool CanAdd => _tables.Any(t => t.Files.All(f => f != null));

    /// <summary>The text of <paramref name="key"/> in a language: the level's first, else GTEXT's, else null.</summary>
    public string? Get(string key, int language)
    {
        if (key.Length == 0) return null;
        foreach (var table in _tables)
        {
            if (table.Files[language]?.Get(key) is { } text) return text;
        }

        return _gameText?.Invoke(key, language);
    }

    /// <summary>The level table that has <paramref name="key"/> (in any language), or null.</summary>
    public string? TableOf(string key) =>
        _tables.FirstOrDefault(t => t.Files.Any(f => f?.Get(key) != null))?.Stem;

    /// <summary>True when the key's text comes from GTEXT.LMP rather than the level.</summary>
    public bool IsGameText(string key) => TableOf(key) == null && _gameText?.Invoke(key, 0) != null;

    /// <summary>
    /// Sets the text of <paramref name="key"/> in one language, in the table that has the key (else the default
    /// one). Throws <see cref="ArgumentException"/> when the key or text can't be used, or the table has no file
    /// for that language.
    /// </summary>
    public void Set(string key, int language, string text)
    {
        if (CheckKey(key) is { } keyProblem) throw new ArgumentException(keyProblem);
        if (CheckText(text) is { } textProblem) throw new ArgumentException(textProblem);
        var stem = TableOf(key) ?? DefaultStem;
        var table = _tables.FirstOrDefault(t => t.Stem == stem)
                    ?? throw new ArgumentException("The level has no text files to put the text in.");
        var file = table.Files[language]
                   ?? throw new ArgumentException($"The level has no {Languages[language].Language} file for {stem}.");
        if (file.Get(key) == text) return;
        file.Set(key, text);
        table.Changed[language] = true;
    }

    /// <summary>Sets a new key's text in every language at once (missing languages get the English text).</summary>
    public void SetAll(string key, IReadOnlyList<string?> texts)
    {
        var english = texts.FirstOrDefault() ?? "";
        for (var i = 0; i < Languages.Count; i++)
        {
            var text = i < texts.Count && !string.IsNullOrEmpty(texts[i]) ? texts[i]! : english;
            Set(key, i, text);
        }
    }

    /// <summary>The text files changed since they were read: (entry name, new bytes).</summary>
    public IEnumerable<(string Entry, byte[] Bytes)> ChangedFiles()
    {
        foreach (var table in _tables)
        {
            for (var i = 0; i < Languages.Count; i++)
            {
                if (table.Changed[i]) yield return (table.Entries[i]!, table.Files[i]!.ToArray());
            }
        }
    }

    /// <summary>The level's text file names, every language: the entries this text can change.</summary>
    public IEnumerable<string> EntryNames() => _tables.SelectMany(t => t.Entries).OfType<string>();

    /// <summary>A key no table has yet: <paramref name="prefix"/> followed by the first free number.</summary>
    public string NewKey(string prefix)
    {
        prefix = new string(prefix.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        if (prefix.Length == 0 || char.IsDigit(prefix[0])) prefix = "line_" + prefix;
        prefix = prefix[..Math.Min(prefix.Length, DialogueTree.MaxKeyLength - 4)];
        if (!prefix.EndsWith('_')) prefix += "_";
        for (var n = 1; ; n++)
        {
            var key = prefix + n;
            if (TableOf(key) == null && _gameText?.Invoke(key, 0) == null) return key;
        }
    }

    /// <summary>Why <paramref name="key"/> can't be a text key, or null when it can.</summary>
    public static string? CheckKey(string key)
    {
        if (key.Length == 0) return "Enter a text key.";
        if (key.Length > DialogueTree.MaxKeyLength) return $"Text keys can be up to {DialogueTree.MaxKeyLength} characters.";
        if (!DialogueAction.IsName(key)) return "Text keys can have letters, digits and _ only.";
        return null;
    }

    /// <summary>Why <paramref name="text"/> can't be shown by the game, or null when it can.</summary>
    public static string? CheckText(string text)
    {
        var bad = text.Where(c => !Characters.Contains(c)).Distinct().ToList();
        if (bad.Count == 0) return null;
        return "The game's font has no " + string.Join(" ", bad.Select(c => c == '\n' ? "line break" : $"\"{c}\"")) +
               ". Use letters, digits, spaces and the punctuation and accented letters of the game's own texts.";
    }
}
