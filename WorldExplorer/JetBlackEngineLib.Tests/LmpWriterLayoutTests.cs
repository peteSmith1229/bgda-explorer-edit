using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Every file in an archive LmpWriter packs starts past the file before it, as the game needs: when it loads an
/// archive (FUN_001390E8) an entry whose file doesn't start past every earlier one is taken for a second name of an
/// earlier file and never set up. An empty file (the empty script.scr of Town, Windwalk, the Towers...) still takes
/// a 0x80 slot, as in the game's own archives; packed at the same offset, the .world after it was never set up and
/// the level hung on its loading screen.
/// </summary>
[TestFixture]
public class LmpWriterLayoutTests
{
    private static byte[] Pack(params (string Name, int Length)[] files) =>
        LmpWriter.PackEntries(EngineVersion.DarkAlliance,
            files.Select((f, i) => (f.Name, Enumerable.Repeat((byte)(i + 1), f.Length).ToArray())).ToList());

    [Test]
    public void AnEmptyFile_TakesASlotOfItsOwn()
    {
        // The end of Town's archive with the WaterSpout edit: objects.ob, s_dialog.bin, an empty script.scr, town.world.
        var packed = Pack(("objects.ob", 3923), ("s_dialog.bin", 3060), ("script.scr", 0), ("town.world", 5000));
        var entries = GameArchive.ReadDirectory(packed);
        var script = entries.Single(e => e.Name == "script.scr");
        var world = entries.Single(e => e.Name == "town.world");

        Assert.That(script.Length, Is.Zero);
        Assert.That(world.Offset, Is.EqualTo(script.Offset + GameArchive.Alignment), "the game's archives leave 0x80 for an empty file");
        Assert.That(GameArchive.FilesOfTheirOwn(entries), Is.EqualTo(Enumerable.Range(0, entries.Count)), "the game sets up every file");
        Assert.That(GameArchive.Problem(packed), Is.Null);
    }

    [Test]
    public void AFileEndingOnA0x80Boundary_IsFollowedDirectly()
    {
        var packed = Pack(("a.bin", 0x80), ("b.bin", 1));
        var entries = GameArchive.ReadDirectory(packed);

        Assert.That(entries[1].Offset, Is.EqualTo(entries[0].Offset + 0x80), "no gap after a file that fills its slots");
        Assert.That(GameArchive.Problem(packed), Is.Null);
    }

    [Test]
    public void AnEmptyFileAtTheEnd_EndsTheArchive()
    {
        var packed = Pack(("a.bin", 5), ("z.scr", 0));
        var entries = GameArchive.ReadDirectory(packed);

        Assert.That(entries[1].Offset, Is.GreaterThan(entries[0].Offset));
        Assert.That(entries[1].Offset, Is.EqualTo(packed.Length));
        Assert.That(GameArchive.Problem(packed), Is.Null);
    }

    [Test]
    public void AnEmptyFile_CanBeInsertedAndTakenOut()
    {
        var packed = Pack(("a.bin", 5), ("c.bin", 7));
        var with = GameArchive.Insert(packed, "b.scr", Array.Empty<byte>());
        var entries = GameArchive.ReadDirectory(with);

        Assert.That(entries.Select(e => e.Name), Is.EqualTo(new[] { "a.bin", "b.scr", "c.bin" }));
        Assert.That(entries[2].Offset, Is.EqualTo(entries[1].Offset + GameArchive.Alignment));
        Assert.That(GameArchive.Problem(with), Is.Null);
        Assert.That(GameArchive.Remove(with, "b.scr"), Is.EqualTo(packed));
    }
}
