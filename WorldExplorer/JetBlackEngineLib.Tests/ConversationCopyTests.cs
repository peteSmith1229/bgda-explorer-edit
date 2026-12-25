using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Voice lists and banks (VoiceBanks.cs), and conversations taken to another level (ConversationCopy.cs): on made-up levels, and on the disc's
/// TAVERN.GOB when it is in Test_files.
/// </summary>
[TestFixture]
public class ConversationCopyTests
{
    private string _dir = "";

    [SetUp]
    public void MakeFolder() => Directory.CreateDirectory(_dir = Path.Combine(Path.GetTempPath(), "ConversationCopyTests-" + Guid.NewGuid().ToString("N")));

    [TearDown]
    public void RemoveFolder() => Directory.Delete(_dir, recursive: true);

    /// <summary>A bank whose every byte says where it is, so a clip shows where it was taken from.</summary>
    private static byte ByteAt(int bank, long at) => (byte)(at * 31 + (at >> 11) * 7 + bank * 101 + 1);

    private static byte[] Bank(int bank, long length) => Enumerable.Range(0, (int)length).Select(i => ByteAt(bank, i)).ToArray();

    private static VoiceList List(params (string Name, int Sectors)[] clips)
    {
        var list = VoiceList.Empty();
        foreach (var (name, sectors) in clips) list.Add(name, sectors * VoiceList.Sector);
        return list;
    }

    private static byte[] Uni(params (string, string)[] texts) => new UniTextFile(texts.ToList()).ToArray();

    private static readonly string[] Suffixes = LevelText.Languages.Select(l => l.Suffix).ToArray();

    /// <summary>A level with a conversation of two lines, whose second has a reply that runs a function.</summary>
    private static ConversationLevel Inn(Func<string, Stream?>? banks = null)
    {
        var tree = DialogueTree.Create("bob_1");
        tree.Nodes[0].Voice = "bob01.vag";
        tree.Nodes[0].Face = "bob01.anm";
        tree.Nodes.Add(new DialogueNode { TextKey = "bob_2", Voice = "bob02.vag", Face = "bobown.anm" });
        tree.Nodes[1].Replies.Add(new DialogueReply { TextKey = "bye", Condition = "@quest", Action = "bob_pays", Next = -1 });
        var files = new List<(string, byte[])> { ("bob.dbin", tree.ToArray()) };
        for (var l = 0; l < 5; l++)
        {
            files.Add(($"inn{Suffixes[l]}.uni", Uni(("other", "x"), ("bob_1", "Hello" + l), ("bob_2", "Two" + l), ("bye", "Bye" + l))));
            // the languages' clips are of different lengths
            files.Add((VoiceList.Languages[l].Entry, List(("music.vag", 3), ("bob01.anm", 2), ("bob01.vag", 1 + l), ("sue.vag", 1), ("bob02.vag", 4)).ToArray()));
        }

        return new ConversationLevel("inn", files, banks ?? (e => new MemoryStream(Bank(BankOf(e), 40 * VoiceList.Sector))));
    }

    private static int BankOf(string extension) => VoiceList.Languages.ToList().FindIndex(l => l.Extension == extension);

    private static byte[] Get(ConversationCopy plan, string entry) => plan.Files.Single(f => f.Entry == entry).Bytes;

    [Test]
    public void AListReadsBackAndGrowsAtItsEnd()
    {
        var bytes = List(("a.vag", 2), ("b.anm", 1)).ToArray();
        bytes[10] = 0x5A; // leftovers after a name, as the game's files have
        var list = VoiceList.Read(bytes);
        Assert.That(list.ToArray(), Is.EqualTo(bytes));
        Assert.That(list.Clips.Select(c => (c.Name, c.Start, c.Length)), Is.EqualTo(new[] { ("a.vag", 0L, 4096), ("b.anm", 4096L, 2048) }));
        Assert.That(list.End, Is.EqualTo(6144));
        Assert.That(list.Add("c.vag", 2048).Start, Is.EqualTo(6144));
        var grown = list.ToArray();
        Assert.That(grown.Length, Is.EqualTo(bytes.Length + VoiceList.EntrySize));
        Assert.That(grown[..(2 * VoiceList.EntrySize)], Is.EqualTo(bytes[..(2 * VoiceList.EntrySize)]), "what was there stays as it was");
        Assert.That(VoiceList.Read(grown).End, Is.EqualTo(8192));
        Assert.Throws<ArgumentException>(() => list.Add("c.vag", 2048));
        Assert.Throws<ArgumentException>(() => list.Add("d.vag", 1000));
        Assert.Throws<InvalidDataException>(() => VoiceList.Read(new byte[100]));
        Assert.That(VoiceList.Read(Array.Empty<byte>()).Clips, Is.Empty);
    }

    [Test]
    public void AConversationComesWithItsTextsVoicesAndAnimations()
    {
        var home = new ConversationLevel("home", new[] { ("dialog.bin", VoiceList.Empty().ToArray()), ("objects.ob", new byte[4]) }, _ => null);
        var plan = ConversationCopy.Plan(Inn(), home, new[] { "bob.dbin" });
        Assert.That((plan.Trees, plan.Lines, plan.Texts, plan.Voices, plan.Animations), Is.EqualTo((1, 2, 3, 2, 1)));
        Assert.That(plan.Files.Select(f => f.Entry), Is.EquivalentTo(new[] { "bob.dbin" }.Concat(Suffixes.Select(s => $"home{s}.uni")).Concat(VoiceList.Languages.Select(l => l.Entry))));
        for (var l = 0; l < 5; l++)
        {
            var text = UniTextFile.Read(Get(plan, $"home{Suffixes[l]}.uni"));
            Assert.That(text.Entries, Is.EqualTo(new[] { ("bob_1", "Hello" + l), ("bob_2", "Two" + l), ("bye", "Bye" + l) }));
            var list = VoiceList.Read(Get(plan, VoiceList.Languages[l].Entry));
            Assert.That(list.Clips.Select(c => (c.Name, c.Length / VoiceList.Sector)), Is.EqualTo(new[] { ("bob01.anm", 2), ("bob01.vag", 1 + l), ("bob02.vag", 4) }));
            foreach (var (_, clip, bytes) in plan.Clips.Where(c => c.Extension == VoiceList.Languages[l].Extension))
            {
                var was = clip.Name switch { "bob01.anm" => 3, "bob01.vag" => 5, _ => 7 + l };
                Assert.That(bytes[0], Is.EqualTo(ByteAt(l, was * VoiceList.Sector)), clip.Name);
                Assert.That(bytes[^1], Is.EqualTo(ByteAt(l, was * VoiceList.Sector + bytes.Length - 1)), clip.Name);
            }
        }

        Assert.That(plan.Notes.Count, Is.EqualTo(2));
        Assert.That(plan.Notes[0], Does.Contain("bobown.anm"));
        Assert.That(plan.Notes[1], Does.Contain("bob_pays"));
    }

    [Test]
    public void WhatTheLevelHasAlreadyStaysAndOtherTextsUnderAKeyAreKept()
    {
        var files = new List<(string, byte[])>();
        for (var l = 0; l < 5; l++)
        {
            files.Add(($"home{Suffixes[l]}.uni", Uni(("bob_1", "Hello" + l), ("bye", "Get out" + l))));
            files.Add((VoiceList.Languages[l].Entry, List(("sue.vag", 1), ("bob02.vag", 4)).ToArray()));
        }

        var plan = ConversationCopy.Plan(Inn(), new ConversationLevel("home", files, _ => null), new[] { "bob.dbin" });
        Assert.That(plan.Renamed, Is.EqualTo(new[] { ("bye", "bye_1") }));
        Assert.That(plan.Texts, Is.EqualTo(2));
        Assert.That((plan.Voices, plan.Animations), Is.EqualTo((1, 1)), "bob02.vag was there");
        var tree = DialogueTree.Read(Get(plan, "bob.dbin"));
        Assert.That(tree.Nodes[0].TextKey, Is.EqualTo("bob_1"));
        Assert.That(tree.Nodes[1].Replies[0].TextKey, Is.EqualTo("bye_1"));
        var french = UniTextFile.Read(Get(plan, "home_fr.uni"));
        Assert.That((french.Get("bye"), french.Get("bye_1"), french.Get("bob_2")), Is.EqualTo(("Get out1", "Bye1", "Two1")));

        // again: nothing left to do
        var after = files.Select(f => (f.Item1, plan.Files.Where(p => p.Entry == f.Item1).Select(p => p.Bytes).FirstOrDefault() ?? f.Item2)).Append(("bob.dbin", Get(plan, "bob.dbin")));
        var again = ConversationCopy.Plan(new ConversationLevel("inn", Inn().Files.Select(f => f.Name == "bob.dbin" ? ("bob.dbin", Get(plan, "bob.dbin")) : f), Inn().OpenBank),
            new ConversationLevel("home", after, _ => null), new[] { "bob.dbin" });
        Assert.That(again.Files, Is.Empty);
        Assert.That(again.Clips, Is.Empty);
    }

    [Test]
    public void ALanguageWithoutABankIsLeftToTheEnglishOne()
    {
        var plan = ConversationCopy.Plan(Inn(e => e == ".VAT" ? new MemoryStream(Bank(0, 40 * VoiceList.Sector)) : null),
            new ConversationLevel("home", new[] { ("dialog.bin", VoiceList.Empty().ToArray()) }, _ => null), new[] { "bob.dbin" });
        Assert.That(plan.Clips.Select(c => c.Extension).Distinct(), Is.EqualTo(new[] { ".VAT" }));
        Assert.That(plan.Files.Select(f => f.Entry), Does.Not.Contain("f_dialog.bin"));
        Assert.That(plan.Notes[0], Does.Contain("INN.VBF (French)").And.Contain("reads the English ones"));
        Assert.Throws<InvalidDataException>(() => ConversationCopy.Plan(Inn(_ => new MemoryStream(new byte[2048])),
            new ConversationLevel("home", new[] { ("dialog.bin", VoiceList.Empty().ToArray()) }, _ => null), new[] { "bob.dbin" }));
    }

    [Test]
    public void SavingWritesTheBanksBesideTheGob()
    {
        var gob = Path.Combine(_dir, "HOME.GOB");
        var own = Bank(9, 5 * VoiceList.Sector);
        File.WriteAllBytes(Path.Combine(_dir, "HOME.VAT"), own);
        var before = List(("sue.vag", 5));
        var list = VoiceList.Read(before.ToArray());
        var pending = new PendingVoices();
        var bytes = Bank(3, 2 * VoiceList.Sector);
        pending.Add(".VAT", list.Add("bob.vag", bytes.Length), bytes);
        byte[]? Lists(byte[] english, string entry) => entry == "dialog.bin" ? english : null;

        // undone: nothing to write
        Assert.That(pending.ToWrite(e => Lists(before.ToArray(), e)), Is.Empty);
        Assert.That(pending.Write(e => Lists(before.ToArray(), e), gob, gob), Is.Empty);

        // in place, twice
        for (var i = 0; i < 2; i++)
        {
            Assert.That(pending.Write(e => Lists(list.ToArray(), e), gob, gob), Is.EqualTo(new[] { Path.Combine(_dir, "HOME.VAT") }));
            Assert.That(File.ReadAllBytes(Path.Combine(_dir, "HOME.VAT")), Is.EqualTo(own.Concat(bytes).ToArray()));
        }

        // somewhere else, under another name
        var other = Path.Combine(_dir, "mod", "HOME2.GOB");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        pending.Write(e => Lists(list.ToArray(), e), gob, other);
        Assert.That(File.ReadAllBytes(Path.Combine(_dir, "mod", "HOME2.VAT")), Is.EqualTo(own.Concat(bytes).ToArray()));
        Assert.That(Directory.GetFiles(Path.Combine(_dir, "mod")).Length, Is.EqualTo(1));

        // the level's own bank is missing or another level's
        File.Delete(Path.Combine(_dir, "HOME.VAT"));
        Assert.Throws<IOException>(() => pending.Write(e => Lists(list.ToArray(), e), gob, gob));
        File.WriteAllBytes(Path.Combine(_dir, "HOME.VAT"), new byte[100]);
        Assert.Throws<IOException>(() => pending.Write(e => Lists(list.ToArray(), e), gob, gob));
        Assert.That(new FileInfo(Path.Combine(_dir, "HOME.VAT")).Length, Is.EqualTo(100));
    }

    /// <summary>The Tavern's own conversations, taken to a level with nothing: every line keeps its texts, its voice and its animation.</summary>
    [Test]
    public void TheTavernsPeopleCanMoveOut()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "TAVERN.GOB"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");
        var gob = new GobFile(EngineVersion.DarkAlliance, Path.Combine(dir!.FullName, "Test_files", "TAVERN.GOB"));
        var lmp = gob.Directory["tavern.lmp"];
        lmp.ReadDirectory();
        var files = lmp.EffectiveEntryNames().Select(n => (n, lmp.GetEntryBytes(n)!)).ToList();
        var tavern = new ConversationLevel("tavern", files, e => new Everywhere(BankOf(e)));
        foreach (var (entry, _, _) in VoiceList.Languages)
        {
            var bytes = tavern.File(entry)!;
            Assert.That(VoiceList.Read(bytes).ToArray(), Is.EqualTo(bytes), entry);
        }

        var home = new ConversationLevel("tavern2", new[] { ("dialog.bin", new byte[68]) }, _ => null);
        var plan = ConversationCopy.Plan(tavern, home, new[] { "uncle.dbin", "hoochie.dbin", "cguard.dbin" });
        Assert.That((plan.Trees, plan.Lines, plan.Texts, plan.Voices, plan.Animations), Is.EqualTo((3, 54, 90, 54, 45)));
        Assert.That(plan.Renamed, Is.Empty);
        for (var l = 0; l < 5; l++)
        {
            var was = VoiceList.Read(tavern.File(VoiceList.Languages[l].Entry)!);
            var now = VoiceList.Read(Get(plan, VoiceList.Languages[l].Entry));
            Assert.That(now.Clips.Count, Is.EqualTo(99));
            foreach (var clip in now.Clips)
            {
                var from = was.Find(clip.Name)!;
                Assert.That(clip.Length, Is.EqualTo(from.Length));
                var bytes = plan.Clips.Single(c => c.Extension == VoiceList.Languages[l].Extension && c.Clip == clip).Bytes;
                Assert.That((bytes[0], bytes[^1]), Is.EqualTo((ByteAt(l, from.Start), ByteAt(l, from.Start + from.Length - 1))), clip.Name);
            }
        }

        foreach (var name in new[] { "uncle.dbin", "hoochie.dbin", "cguard.dbin" }) Assert.That(Get(plan, name), Is.EqualTo(tavern.File(name)), name);
        Assert.That(plan.Notes.Any(n => n.Contains("introanim.anm")), Is.True, "Keaira's is in her own archive");
        Assert.That(plan.Notes.Any(n => n.Contains("script functions")), Is.True);
    }

    /// <summary>What the window goes by: the levels found, their conversations, and what the ticked ones bring.</summary>
    [Test]
    public void TheWindowsModelListsConversationsAndSumsThemUp()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "TAVERN.GOB"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/TAVERN.GOB was not found above the test directory.");
        var game = Path.Combine(dir!.FullName, "Test_files");
        File.Copy(Path.Combine(game, "TAVERN.GOB"), Path.Combine(_dir, "TAVERN.GOB"));
        File.WriteAllBytes(Path.Combine(_dir, "BROKEN.GOB"), new byte[] { 1, 2, 3 });
        var open = Path.Combine(_dir, "TAVERN2.GOB");
        File.WriteAllBytes(open, Array.Empty<byte>());
        var home = new ConversationLevel("tavern2", new[] { ("dialog.bin", new byte[68]) }, _ => null);
        var model = new ConversationCopyModel(home, open, new[] { _dir, null, "", _dir }, null);
        Assert.That(model.Sources.Select(s => Path.GetFileName(s.Path)), Is.EqualTo(new[] { "BROKEN.GOB", "TAVERN.GOB" }));
        Assert.That(Path.GetFileName(model.First!.Path), Is.EqualTo("TAVERN.GOB"));

        model.Pick(model.Sources[0]);
        Assert.That(model.Rows, Is.Empty);
        Assert.That(model.Summary, Does.StartWith("BROKEN.GOB can't be read"));

        model.Pick(model.First);
        Assert.That(model.Rows.Count, Is.EqualTo(9));
        var uncle = model.Rows.Single(r => r.File == "uncle.dbin");
        Assert.That(uncle.Title, Is.EqualTo("Ipswitch  ·  18 lines, all voiced  (uncle.dbin)"));
        Assert.That(uncle.Line, Is.Not.Empty);
        Assert.That(model.Summary, Is.EqualTo("Tick the conversations to copy."));
        uncle.Take = true;
        model.Update();
        Assert.That(model.Plan!.Files.Count, Is.EqualTo(6), "the tree and five text files: there are no banks here");
        Assert.That(model.Summary, Does.StartWith("Copies 18 lines with ").And.Contain("0 voices"));
        Assert.That(model.Notes.Any(n => n.Contains("TAVERN.VAT (English)")), Is.True);
        uncle.Take = false;
        model.Update();
        Assert.That(model.Plan, Is.Null);

        var added = model.AddSource(Path.Combine(game, "TAVERN.GOB"));
        Assert.That(model.Sources[0], Is.EqualTo(added));
        Assert.That(model.AddSource(model.First!.Path), Is.SameAs(model.First));
    }

    /// <summary>A bank as long as any, each byte saying where it is.</summary>
    private sealed class Everywhere : Stream
    {
        private readonly int _bank;
        public Everywhere(int bank) => _bank = bank;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => uint.MaxValue;
        public override long Position { get; set; }
        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            for (var i = 0; i < count; i++) buffer[offset + i] = ByteAt(_bank, Position + i);
            Position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin) => Position = offset;
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
