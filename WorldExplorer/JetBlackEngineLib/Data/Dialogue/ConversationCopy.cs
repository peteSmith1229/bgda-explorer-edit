// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Dialogue/ConversationCopy.cs
//
// Takes conversations from one level to another, for a character who moves: each dialogue tree (.dbin) with the texts of its lines and replies
// in the five languages, its voices and its talking animations.
//
//   texts    go in the level's own .uni files, under the same keys. A key the level has with another text gets a new name, in the tree too.
//            Texts that come from GTEXT.LMP are in every level already.
//   voices   and animations go at the end of the level's voice lists and banks (VoiceBanks.cs), each language's own. An animation in none of the
//            banks is in the speaker's archive, which has to come to the level with him.
//
// What can't come along is said: the script functions that start the conversation or that its replies run are the level script's.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBlackEngineLib.Data.Scripting;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>A level's archive as the copier needs it: its files by name, and its voice banks.</summary>
public sealed class ConversationLevel
{
    /// <param name="name">The level's name ("tavern").</param>
    /// <param name="files">The files of the level's own archive (tavern.lmp), pending edits included, in its order.</param>
    /// <param name="openBank">Opens the bank with an extension of <see cref="VoiceList.Languages"/>, or null when there is none.</param>
    public ConversationLevel(string name, IEnumerable<(string Name, byte[] Bytes)> files, Func<string, Stream?> openBank)
    {
        Name = name;
        Files = files.ToList();
        OpenBank = openBank;
    }

    public string Name { get; }
    public IReadOnlyList<(string Name, byte[] Bytes)> Files { get; }
    public Func<string, Stream?> OpenBank { get; }

    public byte[]? File(string name) => Files.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)).Bytes;

    /// <summary>The level's dialogue trees, by file name.</summary>
    public IReadOnlyList<string> Trees => Files.Select(f => f.Name).Where(n => n.EndsWith(".dbin", StringComparison.OrdinalIgnoreCase))
        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    internal LevelText Text(Func<string, int, string?>? gameText) =>
        LevelText.FromFiles(Files.Where(f => f.Name.EndsWith(".uni", StringComparison.OrdinalIgnoreCase)), Name, gameText);
}

/// <summary>What copying conversations does to the level they go to (<see cref="Plan"/>); nothing is changed until the caller does.</summary>
public sealed class ConversationCopy
{
    private ConversationCopy() { }

    /// <summary>The level's files that change or are new, by entry name.</summary>
    public List<(string Entry, byte[] Bytes)> Files { get; } = new();

    /// <summary>The clips that go in the level's banks when it is saved.</summary>
    public List<(string Extension, VoiceClip Clip, byte[] Bytes)> Clips { get; } = new();

    /// <summary>The trees taken, the lines in them, and the texts added (a key counts once, whatever the number of languages).</summary>
    public int Trees { get; private set; }

    public int Lines { get; private set; }
    public int Texts { get; private set; }

    /// <summary>The voices and the animations added, in English.</summary>
    public int Voices => Clips.Count(c => c.Extension == VoiceList.Languages[0].Extension && c.Clip.IsVoice);

    public int Animations => Clips.Count(c => c.Extension == VoiceList.Languages[0].Extension && !c.Clip.IsVoice);

    /// <summary>The most bytes a language's bank gains.</summary>
    public long BankBytes => Clips.GroupBy(c => c.Extension).Select(g => g.Sum(c => (long)c.Clip.Length)).DefaultIfEmpty(0).Max();

    /// <summary>Keys that got another name, as the level has the old one with another text.</summary>
    public List<(string Old, string New)> Renamed { get; } = new();

    /// <summary>What the caller should know: what is missing, what is left to do.</summary>
    public List<string> Notes { get; } = new();

    /// <summary>
    /// What it takes to have <paramref name="trees"/> of <paramref name="from"/> in <paramref name="to"/>. <paramref name="gameText"/> finds a key in
    /// GTEXT.LMP (key, language), when it is at hand. Throws <see cref="InvalidDataException"/> when a file can't be read, and
    /// <see cref="ArgumentException"/> when a text can't go in.
    /// </summary>
    public static ConversationCopy Plan(ConversationLevel from, ConversationLevel to, IReadOnlyCollection<string> trees, Func<string, int, string?>? gameText = null)
    {
        var plan = new ConversationCopy();
        var source = from.Text(gameText);
        var newTextFiles = new List<(string Name, byte[] Bytes)>();
        var text = to.Text(gameText);
        if (!text.CanAdd)
        {
            // a level without text files of its own gets them, one a language
            foreach (var (suffix, _) in LevelText.Languages)
            {
                var name = to.Name + suffix + ".uni";
                if (to.File(name) == null) newTextFiles.Add((name, new UniTextFile(new List<(string Key, string Text)>()).ToArray()));
            }

            text = LevelText.FromFiles(to.Files.Where(f => f.Name.EndsWith(".uni", StringComparison.OrdinalIgnoreCase)).Concat(newTextFiles), to.Name, gameText);
        }

        var script = to.File("script.scr") is { Length: > 0 } scr && ScriptImage.TryRead(scr, out var image, out _) ? image : null;
        var functions = script?.Functions.Select(f => f.Name).ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>();
        var needed = new SortedSet<string>(StringComparer.Ordinal);
        var clips = new List<string>();
        var ownArchive = new SortedSet<string>(StringComparer.Ordinal);
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in trees)
        {
            var bytes = from.File(file) ?? throw new ArgumentException($"{from.Name} has no {file}.");
            var tree = DialogueTree.Read(bytes);
            plan.Trees++;
            plan.Lines += tree.Nodes.Count;

            // the texts, under their own keys where they can be
            var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in tree.TextKeys())
            {
                if (source.TableOf(key) == null)
                {
                    if (gameText?.Invoke(key, 0) == null) plan.Notes.Add($"{file}: {key} has no text in {from.Name}'s own files" + (gameText == null ? " (it may be GTEXT.LMP's)." : " or in GTEXT.LMP."));
                    continue;
                }

                var texts = Enumerable.Range(0, LevelText.Languages.Count).Select(l => source.Get(key, l)).ToList();
                var name = key;
                if (text.TableOf(key) != null)
                {
                    if (Enumerable.Range(0, texts.Count).All(l => texts[l] == null || text.Get(key, l) == texts[l])) continue; // there already
                    name = text.NewKey(key);
                    renamed[key] = name;
                    plan.Renamed.Add((key, name));
                }

                text.SetAll(name, texts);
                plan.Texts++;
            }

            foreach (var node in tree.Nodes)
            {
                if (renamed.TryGetValue(node.TextKey, out var line)) node.TextKey = line;
                foreach (var reply in node.Replies)
                {
                    if (renamed.TryGetValue(reply.TextKey, out var own)) reply.TextKey = own;
                    foreach (var run in new[] { DialogueAction.Parse(reply.Condition), DialogueAction.Parse(reply.Action) })
                        if (run.Kind == DialogueActionKind.Function && !functions.Contains(run.Name)) needed.Add(run.Name);
                }

                foreach (var clip in new[] { node.Face, node.Voice })
                    if (clip.Length > 0 && added.Add(clip)) clips.Add(clip);
            }

            var made = tree.ToArray();
            if (to.File(file) is { } there)
            {
                if (there.AsSpan().SequenceEqual(made)) continue;
                plan.Notes.Add($"{to.Name} has a {file} already: it is replaced.");
            }

            plan.Files.Add((to.Files.Select(f => f.Name).FirstOrDefault(n => string.Equals(n, file, StringComparison.OrdinalIgnoreCase)) ?? file, made));
        }

        var changed = text.ChangedFiles().ToList();
        foreach (var made in newTextFiles.Where(n => changed.All(c => c.Entry != n.Name))) changed.Add((made.Name, made.Bytes));
        plan.Files.AddRange(changed);

        // the clips, in the order the source's list has them, a language at a time
        if (from.File(VoiceList.Languages[0].Entry) is { } english)
        {
            var fromList = ReadList(english, from.Name, VoiceList.Languages[0].Entry);
            var list = to.File(VoiceList.Languages[0].Entry) is { } toBytes ? ReadList(toBytes, to.Name, VoiceList.Languages[0].Entry) : VoiceList.Empty();
            foreach (var clip in clips.Where(c => fromList.Find(c) == null && list.Find(c) == null))
            {
                if (clip.EndsWith(".anm", StringComparison.OrdinalIgnoreCase)) ownArchive.Add(clip);
                else plan.Notes.Add($"{clip}, a voice, isn't in {from.Name}'s list: the line is silent there too.");
            }
        }

        var noBank = TakeClips(from, to, added, plan.Clips, plan.Files);
        if (noBank.Count > 0)
            plan.Notes.Add($"No {string.Join(", ", noBank)} beside {from.Name}'s GOB, so those voices aren't taken." +
                           (noBank.Any(b => b.Contains(VoiceList.Languages[0].Extension)) ? "" : " The game reads the English ones in a language whose bank isn't on the disc."));
        if (ownArchive.Count > 0)
            plan.Notes.Add($"{Some(ownArchive)} {(ownArchive.Count == 1 ? "isn't" : "aren't")} in the voice banks: the game takes {(ownArchive.Count == 1 ? "it" : "them")} from the speaker's own archive, if it has {(ownArchive.Count == 1 ? "it" : "them")}.");
        if (needed.Count > 0)
            plan.Notes.Add($"The replies run script functions {to.Name}'s script doesn't have: {string.Join(", ", needed)}. Write them in the Code view.");
        return plan;
    }

    /// <summary>
    /// Clips of <paramref name="from"/>'s banks for the end of <paramref name="to"/>'s, those it doesn't have yet: what to put in the banks goes in
    /// <paramref name="clips"/>, the lists that say so in <paramref name="files"/>. Gives the banks that aren't there.
    /// </summary>
    internal static List<string> TakeClips(ConversationLevel from, ConversationLevel to, IReadOnlySet<string> names,
        List<(string Extension, VoiceClip Clip, byte[] Bytes)> clips, List<(string Entry, byte[] Bytes)> files)
    {
        var noBank = new List<string>();
        foreach (var (entry, extension, language) in VoiceList.Languages)
        {
            if (from.File(entry) is not { } fromBytes) continue;
            var fromList = ReadList(fromBytes, from.Name, entry);
            var list = to.File(entry) is { } toBytes ? ReadList(toBytes, to.Name, entry) : VoiceList.Empty();
            var wanted = fromList.Clips.Where(c => names.Contains(c.Name) && list.Find(c.Name) == null).ToList();
            if (wanted.Count == 0) continue;
            using var bank = from.OpenBank(extension);
            if (bank == null)
            {
                noBank.Add($"{from.Name.ToUpperInvariant()}{extension} ({language})");
                continue;
            }

            foreach (var clip in wanted)
            {
                if (list.Find(clip.Name) != null) continue; // (twice in the source's list)
                var bytes = new byte[clip.Length];
                bank.Position = clip.Start;
                try
                {
                    bank.ReadExactly(bytes);
                }
                catch (EndOfStreamException)
                {
                    throw new InvalidDataException($"{from.Name.ToUpperInvariant()}{extension} ends before {clip.Name}: it isn't this level's.");
                }

                clips.Add((extension, list.Add(clip.Name, clip.Length), bytes));
            }

            files.Add((entry, list.ToArray()));
        }

        return noBank;
    }

    private static VoiceList ReadList(byte[] bytes, string level, string entry)
    {
        try
        {
            return VoiceList.Read(bytes);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"{level}'s {entry} can't be read. {ex.Message}");
        }
    }

    private static string Some(IReadOnlyCollection<string> names) =>
        names.Count <= 4 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";
}
