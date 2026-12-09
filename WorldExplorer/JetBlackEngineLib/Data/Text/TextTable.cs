// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Text/TextTable.cs
//
// One text table of an archive in all five languages: gtext.uni, gtext_fr.uni, gtext_ge.uni, gtext_it.uni and
// gtext_sp.uni in GTEXT.LMP, or a level's tavern.uni and its translations. The Text view edits a table a key at a
// time, every language side by side.
//
// GTEXT holds the quest and message texts: addQuest's title and description, addHelpMessage's title and message,
// setInfo's "%d rats remain". The Quest Log shows a quest in every level, so its texts must be in GTEXT, which the
// game keeps loaded; a level's own .uni files are only there while the level is. Message texts can have line
// breaks (the rewards list of "GarikReward"); setInfo puts its number where the text has %d.
//
// A language file that doesn't change is written back as it was, byte for byte.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBlackEngineLib.Data.DataContainers;

namespace JetBlackEngineLib.Data.Text;

/// <summary>A key of a <see cref="TextTable"/> and its text in each language (null where a language lacks it).</summary>
public sealed class TextRow
{
    internal TextRow(string key, string?[] texts)
    {
        Key = key;
        Texts = texts;
    }

    public string Key { get; }

    /// <summary>The text in each language, English first; null where that language's file lacks the key.</summary>
    public string?[] Texts { get; }

    /// <summary>A language's file has the key twice: the game shows the first, which is the one here.</summary>
    public bool HasDuplicate { get; internal set; }

    public bool IsComplete => Texts.All(t => t != null);
}

/// <summary>One text table (a .uni file and its translations) of an archive.</summary>
public sealed class TextTable
{
    /// <summary>The languages, English first, with the suffix their file names end with before ".uni".</summary>
    public static readonly IReadOnlyList<(string Suffix, string Language)> Languages =
        new[] { ("", "English"), ("_fr", "French"), ("_ge", "German"), ("_it", "Italian"), ("_sp", "Spanish") };

    /// <summary>Longest key for a new text: the game's own keys are up to 29 characters.</summary>
    public const int MaxKeyLength = 31;

    /// <summary>The characters a text can have: those the game's font draws, and line breaks.</summary>
    public const string Characters = GameText.TextCharacters + "*“”Ü\n";

    private readonly UniTextFile?[] _files;
    private readonly byte[]?[] _original;
    private readonly bool[] _changed;
    private readonly List<TextRow> _rows = new();

    private TextTable(string stem, string?[] entries, UniTextFile?[] files, byte[]?[] original)
    {
        Stem = stem;
        EntryNames = entries;
        _files = files;
        _original = original;
        _changed = new bool[Languages.Count];
        BuildRows();
    }

    /// <summary>The table's name: "gtext", "tavern", "act1".</summary>
    public string Stem { get; }

    /// <summary>Each language's entry ("gtext_fr.uni"), or null when the archive has no file for it.</summary>
    public IReadOnlyList<string?> EntryNames { get; }

    /// <summary>The keys: in the English file's order, then keys only other languages have.</summary>
    public IReadOnlyList<TextRow> Rows => _rows;

    /// <summary>The table is GTEXT, the text every level has (quest and message texts).</summary>
    public bool IsGameText => string.Equals(Stem, "gtext", StringComparison.OrdinalIgnoreCase);

    /// <summary>The tables of an archive (stems of its .uni files), in archive order.</summary>
    public static IReadOnlyList<string> TablesOf(LmpFile archive) => archive.EffectiveEntryNames()
        .Where(n => n.EndsWith(".uni", StringComparison.OrdinalIgnoreCase))
        .Select(n => Split(n).Stem)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>The table and language of a .uni file's name: "gtext_fr.uni" is ("gtext", 1).</summary>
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

    /// <summary>Reads table <paramref name="stem"/> of <paramref name="archive"/> as it now is (pending edits included).</summary>
    public static TextTable Read(LmpFile archive, string stem) => FromFiles(stem, archive.EffectiveEntryNames()
        .Where(n => n.EndsWith(".uni", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Split(n).Stem, stem, StringComparison.OrdinalIgnoreCase))
        .Select(n => (n, archive.GetEntryBytes(n) ?? Array.Empty<byte>())));

    /// <summary>
    /// The table <paramref name="stem"/> from its files (entry name, bytes). Throws <see cref="InvalidDataException"/>
    /// when one can't be read.
    /// </summary>
    public static TextTable FromFiles(string stem, IEnumerable<(string Entry, byte[] Bytes)> files)
    {
        var entries = new string?[Languages.Count];
        var parsed = new UniTextFile?[Languages.Count];
        var original = new byte[]?[Languages.Count];
        foreach (var (name, bytes) in files)
        {
            var (_, language) = Split(name);
            if (entries[language] != null) continue;
            try
            {
                parsed[language] = UniTextFile.Read(bytes);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException($"{name}: {ex.Message}");
            }

            entries[language] = name;
            original[language] = bytes;
        }

        return new TextTable(stem, entries, parsed, original);
    }

    private void BuildRows()
    {
        _rows.Clear();
        var index = new Dictionary<string, TextRow>(StringComparer.Ordinal);
        for (var language = 0; language < Languages.Count; language++)
        {
            if (_files[language] is not { } file) continue;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, text) in file.Entries)
            {
                if (!index.TryGetValue(key, out var row))
                {
                    row = new TextRow(key, new string?[Languages.Count]);
                    index[key] = row;
                    _rows.Add(row);
                }

                if (!seen.Add(key))
                {
                    row.HasDuplicate = true;
                    continue;
                }

                row.Texts[language] = text;
            }
        }
    }

    /// <summary>The row of <paramref name="key"/>, or null.</summary>
    public TextRow? Find(string key) => _rows.FirstOrDefault(r => r.Key == key);

    /// <summary>The text of <paramref name="key"/> in a language, or null.</summary>
    public string? Get(string key, int language) => Find(key)?.Texts[language];

    /// <summary>True when the archive has this language's file.</summary>
    public bool HasLanguage(int language) => _files[language] != null;

    /// <summary>
    /// Sets the text of <paramref name="key"/> in one language (the first entry with the key changes, or one is added
    /// at the end of that language's file). Throws <see cref="ArgumentException"/> when it can't be used.
    /// </summary>
    public void Set(string key, int language, string text)
    {
        if (CheckText(text) is { } problem) throw new ArgumentException(problem);
        var file = _files[language] ?? throw new ArgumentException(
            $"The archive has no {Languages[language].Language} file for {Stem}.");
        if (file.Get(key) == text) return;
        if (file.Get(key) == null && CheckKey(key, isNew: Find(key) == null) is { } keyProblem)
        {
            throw new ArgumentException(keyProblem);
        }

        file.Set(key, text);
        _changed[language] = true;
        BuildRows();
    }

    /// <summary>
    /// Adds a new key with its text in every language: a language left empty (or null) gets the English text, so no
    /// language shows "NF:". Throws <see cref="ArgumentException"/> when the key or a text can't be used.
    /// </summary>
    public void Add(string key, IReadOnlyList<string?> texts)
    {
        if (CheckKey(key, isNew: true) is { } keyProblem) throw new ArgumentException(keyProblem);
        if (Find(key) != null) throw new ArgumentException($"{Stem} already has {key}.");
        var english = texts.Count > 0 ? texts[0] : null;
        if (string.IsNullOrEmpty(english)) throw new ArgumentException("Enter the English text.");
        for (var language = 0; language < Languages.Count; language++)
        {
            if (_files[language] == null) continue;
            var text = language < texts.Count && !string.IsNullOrEmpty(texts[language]) ? texts[language]! : english;
            if (CheckText(text) is { } problem) throw new ArgumentException($"{Languages[language].Language}: {problem}");
        }

        for (var language = 0; language < Languages.Count; language++)
        {
            if (_files[language] is not { } file) continue;
            var text = language < texts.Count && !string.IsNullOrEmpty(texts[language]) ? texts[language]! : english;
            file.Set(key, text);
            _changed[language] = true;
        }

        BuildRows();
    }

    /// <summary>Gives every language that lacks <paramref name="key"/> the English text; how many were filled.</summary>
    public int FillMissing(string key)
    {
        var row = Find(key);
        if (row?.Texts[0] is not { } english) return 0;
        var filled = 0;
        for (var language = 1; language < Languages.Count; language++)
        {
            if (row.Texts[language] != null || _files[language] is not { } file) continue;
            file.Set(key, english);
            _changed[language] = true;
            filled++;
        }

        if (filled > 0) BuildRows();
        return filled;
    }

    /// <summary>Takes <paramref name="key"/> out of every language (every entry with it); true when there was one.</summary>
    public bool Remove(string key)
    {
        var removed = false;
        for (var language = 0; language < Languages.Count; language++)
        {
            if (_files[language] is not { } file || file.Entries.RemoveAll(e => e.Key == key) == 0) continue;
            _changed[language] = true;
            removed = true;
        }

        if (removed) BuildRows();
        return removed;
    }

    /// <summary>The bytes of each language's file (unchanged ones as they were read): (entry name, bytes).</summary>
    public IEnumerable<(string Entry, byte[] Bytes)> Files()
    {
        for (var language = 0; language < Languages.Count; language++)
        {
            if (EntryNames[language] is not { } entry) continue;
            yield return (entry, _changed[language] ? _files[language]!.ToArray() : _original[language]!);
        }
    }

    /// <summary>The files of the languages changed since the table was read: (entry name, new bytes).</summary>
    public IEnumerable<(string Entry, byte[] Bytes)> ChangedFiles()
    {
        for (var language = 0; language < Languages.Count; language++)
        {
            if (_changed[language] && EntryNames[language] is { } entry) yield return (entry, _files[language]!.ToArray());
        }
    }

    /// <summary>True when a language's text was changed since the table was read.</summary>
    public bool Changed => _changed.Any(c => c);

    /// <summary>Why <paramref name="key"/> can't be a new key, or null when it can.</summary>
    public static string? CheckKey(string key, bool isNew = true)
    {
        if (key.Length == 0) return "Enter a key.";
        if (!isNew) return null;
        if (key.Length > MaxKeyLength) return $"Keys can be up to {MaxKeyLength} characters.";
        if (!key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) return "Keys can have letters, digits and _ only.";
        return null;
    }

    /// <summary>Why <paramref name="text"/> can't be shown by the game, or null when it can.</summary>
    public static string? CheckText(string text)
    {
        if (text.Length == 0) return "Enter the text.";
        var bad = text.Where(c => !Characters.Contains(c)).Distinct().ToList();
        if (bad.Count == 0) return null;
        return "The game's font has no " + string.Join(" ", bad.Select(c => $"\"{c}\"")) +
               ". Use letters, digits, spaces and the punctuation and accented letters of the game's own texts.";
    }

    /// <summary>
    /// The keys of a quest's texts, as the Code view's templates use them: the Quest Log's title and description,
    /// the "N left" text, the done message's title and text, and the reward message.
    /// </summary>
    public static IReadOnlyList<(string Key, string Text, string What)> QuestTexts(string prefix) => new[]
    {
        (prefix + "QuestTitle", "New Quest", "The quest's title in the Quest Log (addQuest, removeQuest)"),
        (prefix + "QuestBody", "What the heroes have to do, and for whom.", "Its description in the Quest Log (addQuest)"),
        (prefix + "LeftMany", "%d left", "How many are left; %d is the number (setInfo)"),
        (prefix + "DoneTitle", "Quest Completed", "The done message's title (addHelpMessage)"),
        (prefix + "DoneInfo", "Return for your reward.", "The done message (addHelpMessage)"),
        (prefix + "Reward", "You get 2,500 gold coins.\nYou gain 3,000 experience.", "The reward message, under \"Reward\" (addHelpMessage)")
    };
}
