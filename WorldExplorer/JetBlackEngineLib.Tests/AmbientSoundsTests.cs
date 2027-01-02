using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Tests;

/// <summary>What is heard in a level by itself (AmbientSounds.cs): read, written, and taken from another level with its clips.</summary>
[TestFixture]
public class AmbientSoundsTests
{
    private static readonly string TavernText = string.Join("\r\n", ";tavern", "", ";walla", "15-60", "171", "5", "tavern_walla1_l.vag", "tavern_walla2_l.vag", "", "",
        ";elf sprirt singing singles", "1-30", "256", "5", "elfsong_walla1_l.vag", "elfsong_walla2_l.vag");

    private static VoiceList List(params (string Name, int Sectors)[] clips)
    {
        var list = VoiceList.Empty();
        foreach (var (name, sectors) in clips) list.Add(name, sectors * VoiceList.Sector);
        return list;
    }

    private static byte[] Bank(int seed, int sectors) => Enumerable.Range(0, sectors * VoiceList.Sector).Select(i => (byte)(i * 31 + (i >> 11) * 7 + seed)).ToArray();

    [Test]
    public void TheGamesOwnTextIsRead()
    {
        var groups = AmbientSounds.Read(Encoding.Latin1.GetBytes(TavernText));
        Assert.That(groups.Count, Is.EqualTo(2));
        Assert.That((groups[0].Title, groups[0].From, groups[0].To, groups[0].Row, groups[0].Quieter), Is.EqualTo(("walla", 15, 60, 171, 5)));
        Assert.That((groups[1].Title, groups[1].From, groups[1].To, groups[1].Row, groups[1].Quieter), Is.EqualTo(("elf sprirt singing singles", 1, 30, 256, 5)));
        Assert.That(groups[1].Clips, Is.EqualTo(new[] { "elfsong_walla1_l.vag", "elfsong_walla2_l.vag" }));
        // what stands behind the end is the next file's
        Assert.That(AmbientSounds.Read(Encoding.Latin1.GetBytes(TavernText + "\0\r\n;more\r\n5\r\nx.vag")).Count, Is.EqualTo(2));
        Assert.That(AmbientSounds.Read(null), Is.Empty);
        Assert.That(AmbientSounds.Read(Encoding.Latin1.GetBytes(";towerh\r\n\r\n\r\n")), Is.Empty);
    }

    [Test]
    public void WhatIsWrittenReadsBack()
    {
        var groups = AmbientSounds.Read(Encoding.Latin1.GetBytes(TavernText)).Append(new AmbientGroup("", 7, 7, 0, 0, new[] { "drip.vag" })).ToList();
        var bytes = AmbientSounds.Write("inn", groups);
        Assert.That(bytes[^1], Is.EqualTo(0));
        var read = AmbientSounds.Read(bytes);
        Assert.That(read.Count, Is.EqualTo(3));
        for (var i = 0; i < 3; i++) Assert.That(read[i].SameAs(groups[i]), Is.True, groups[i].Title);
        Assert.That(AmbientSounds.Read(AmbientSounds.Write("inn", Array.Empty<AmbientGroup>())), Is.Empty);
    }

    [Test]
    public void WhatTheGameHasNoRoomForIsRefused()
    {
        var one = new AmbientGroup("a", 1, 2, 0, 5, new[] { "a.vag" });
        Assert.That(AmbientSounds.Problem(new[] { one }), Is.Null);
        Assert.That(AmbientSounds.Problem(new[] { one with { From = 115, To = 30 } }), Is.Null); // Crypt 1's own
        Assert.That(AmbientSounds.Problem(Enumerable.Repeat(one, 17).ToList()), Is.Not.Null);
        Assert.That(AmbientSounds.Problem(new[] { one with { Clips = Enumerable.Repeat("a.vag", 17).ToList() } }), Is.Not.Null);
        Assert.That(AmbientSounds.Problem(new[] { one with { Clips = Array.Empty<string>() } }), Is.Not.Null);
        Assert.That(AmbientSounds.Problem(new[] { one with { Clips = new[] { new string('a', 40) + ".vag" } } }), Is.Not.Null);
        Assert.That(AmbientSounds.Problem(new[] { one with { From = -1 } }), Is.Not.Null);
        Assert.That(AmbientSounds.Problem(new[] { one with { Title = "two\nlines" } }), Is.Not.Null);
        Assert.Throws<InvalidDataException>(() => AmbientSounds.Write("inn", new[] { one with { To = 4000 } }));
    }

    [Test]
    public void TheClipsOfAnotherLevelComeAlongInEveryLanguage()
    {
        var files = VoiceList.Languages.Select((l, i) => (l.Entry, List(("tavern_walla1_l.vag", 1), ("bob.vag", 2 + i), ("elfsong_walla1_l.vag", 3), ("elfsong_walla2_l.vag", 1)).ToArray()))
            .Append((AmbientSounds.FileName, Encoding.Latin1.GetBytes(TavernText)));
        int Of(string extension) => VoiceList.Languages.ToList().FindIndex(l => l.Extension == extension);
        var tavern = new ConversationLevel("tavern", files, e => new MemoryStream(Bank(Of(e), 40)));
        var home = new ConversationLevel("home", new[] { ("dialog.bin", List(("sue.vag", 2), ("elfsong_walla2_l.vag", 1)).ToArray()) }, _ => null);
        var song = AmbientSounds.Read(tavern.File(AmbientSounds.FileName)).Skip(1).ToList();
        var take = AmbientSounds.Take(tavern, home, song);
        Assert.That(take.Notes, Is.Empty);
        Assert.That(take.Files.Select(f => f.Entry), Is.EqualTo(new[] { AmbientSounds.FileName }.Concat(VoiceList.Languages.Select(l => l.Entry))));
        Assert.That(AmbientSounds.Read(take.Files[0].Bytes).Single().SameAs(song[0]), Is.True);
        for (var i = 0; i < 5; i++)
        {
            var list = VoiceList.Read(take.Files[i + 1].Bytes);
            Assert.That(list.Clips.Select(c => c.Name), Is.EqualTo(i == 0 ? new[] { "sue.vag", "elfsong_walla2_l.vag", "elfsong_walla1_l.vag" } : new[] { "elfsong_walla1_l.vag", "elfsong_walla2_l.vag" }));
            var clip = take.Clips.Single(c => c.Extension == VoiceList.Languages[i].Extension && c.Clip.Name == "elfsong_walla1_l.vag");
            Assert.That(clip.Bytes, Is.EqualTo(Bank(i, 40).Skip((3 + i) * VoiceList.Sector).Take(3 * VoiceList.Sector).ToArray()));
            Assert.That(list.Find(clip.Clip.Name), Is.EqualTo(clip.Clip));
        }

        // without the banks, and without the other level
        var none = AmbientSounds.Take(new ConversationLevel("tavern", tavern.Files, _ => null), home, song);
        Assert.That(none.Notes.Count, Is.EqualTo(2));
        Assert.That(none.Files.Count, Is.EqualTo(1));
        Assert.That(AmbientSounds.Take(null, home, song).Notes.Single(), Does.Contain("elfsong_walla1_l.vag"));
    }

    [Test]
    public void TheSameSoundsAgain_ChangeNothing()
    {
        var level = new ConversationLevel("tavern", new[] { (AmbientSounds.FileName, Encoding.Latin1.GetBytes(TavernText)) }, _ => null);
        var groups = AmbientSounds.Read(level.File(AmbientSounds.FileName)).ToList();
        Assert.That(AmbientSounds.Take(null, level, groups).Files, Is.Empty, "the game's own text stays as it is, comments and all");
        Assert.That(AmbientSounds.Take(null, level, groups.Select(g => g with { To = g.To + 1 }).ToList()).Files.Count, Is.EqualTo(1));
        Assert.That(AmbientSounds.Take(null, level, groups.Take(1).ToList()).Files.Count, Is.EqualTo(1));
        Assert.That(AmbientSounds.Take(null, new ConversationLevel("inn", Array.Empty<(string, byte[])>(), _ => null), Array.Empty<AmbientGroup>()).Files, Is.Empty);
    }

    [Test]
    public void AGroupWithOneClip_IsHeardOnce()
    {
        var two = new AmbientGroup("song", 1, 30, 0, 5, new[] { "a.vag", "b.vag" });
        var one = two with { Title = "bell", Clips = new[] { "a.vag" } };
        var twice = two with { Title = "drip", Clips = new[] { "a.vag", "a.vag" } };
        Assert.That(AmbientSounds.HeardOnce(new[] { two, one, twice }).Select(g => g.Title), Is.EqualTo(new[] { "bell", "drip" }));
        Assert.That(AmbientSounds.NameOf(one), Does.Contain("bell"));
        Assert.That(AmbientSounds.NameOf(one with { Title = "" }), Does.Contain("a.vag"));
    }

    [Test]
    public void AClipIsListenedTo_FromTheBank_OrFromWhatWaitsToBeSaved()
    {
        var list = List(("a.vag", 1), ("b.vag", 2));
        var bank = Bank(0, 3);
        var level = new ConversationLevel("inn", new[] { ("dialog.bin", list.ToArray()) }, e => e == ".VAT" ? new MemoryStream(bank) : null);
        Assert.That(AmbientSounds.Clip(level, "b.vag"), Is.EqualTo(bank.Skip(VoiceList.Sector).ToArray()));
        Assert.That(AmbientSounds.Clip(level, "b.vag", (_, clip) => clip.Name == "b.vag" ? new byte[] { 7 } : null), Is.EqualTo(new byte[] { 7 }));
        Assert.That(AmbientSounds.Clip(level, "c.vag"), Is.Null, "not in the list");
        Assert.That(AmbientSounds.Clip(new ConversationLevel("inn", level.Files, _ => null), "a.vag"), Is.Null, "no bank");
        Assert.That(AmbientSounds.Clip(new ConversationLevel("inn", level.Files, _ => new MemoryStream(bank, 0, 100)), "a.vag"), Is.Null, "another level's bank");
        Assert.That(AmbientSounds.Clip(new ConversationLevel("inn", Array.Empty<(string, byte[])>(), _ => null), "a.vag"), Is.Null, "no list");
    }

    /// <summary>Every level of the disc that is in Test_files: read, written and read again.</summary>
    [Test]
    public void TheDiscsLevelsReadBack()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Test_files"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files was not found above the test directory.");
        var seen = 0;
        foreach (var path in Directory.GetFiles(Path.Combine(dir!.FullName, "Test_files"), "*.GOB"))
        {
            var gob = new GobFile(EngineVersion.DarkAlliance, path);
            var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (!gob.Directory.TryGetValue(name + ".lmp", out var lmp)) continue;
            lmp.ReadDirectory();
            if (!lmp.HasEntry(AmbientSounds.FileName)) continue;
            var groups = AmbientSounds.Read(lmp.GetEntryBytes(AmbientSounds.FileName));
            Assert.That(AmbientSounds.Problem(groups), Is.Null, name);
            Assert.That(AmbientSounds.HeardOnce(groups), Is.Empty, name);
            var again = AmbientSounds.Read(AmbientSounds.Write(name, groups));
            Assert.That(again.Count, Is.EqualTo(groups.Count), name);
            for (var i = 0; i < groups.Count; i++) Assert.That(again[i].SameAs(groups[i]), Is.True, $"{name}: {groups[i].Title}");
            seen += groups.Count;
        }

        if (seen == 0) Assert.Ignore("No level with ambient sounds is in Test_files.");
        TestContext.WriteLine($"{seen} groups");
    }
}
