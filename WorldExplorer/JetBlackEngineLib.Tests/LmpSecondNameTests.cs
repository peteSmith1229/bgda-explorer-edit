using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// A second name for a file of an archive (LmpFile.AddSecondName): kept once, as the game's own archives keep such files, and
/// taken by the game for the file it has already set up.
/// </summary>
[TestFixture]
public class LmpSecondNameTests
{
    private static readonly byte[] Model = Enumerable.Range(0, 700).Select(i => (byte)(i * 7)).ToArray();
    private static readonly byte[] Other = Enumerable.Range(0, 300).Select(i => (byte)(i * 3 + 1)).ToArray();

    private static LmpFile Open(byte[] data)
    {
        var lmp = new LmpFile(EngineVersion.DarkAlliance, "thief1.lmp", data, 0, data.Length);
        lmp.ReadDirectory();
        return lmp;
    }

    private static LmpFile Archive() => Open(LmpWriter.PackEntries(EngineVersion.DarkAlliance, new (string, byte[])[] { ("finn.tex", Other), ("finn.vif", Model) }));

    private static int StartOf(byte[] packed, string name) => GameArchive.ReadDirectory(packed).Single(e => e.Name == name).Offset;

    private static void SameFile(byte[] packed, params string[] names)
    {
        Assert.That(GameArchive.Problem(packed), Is.Null);
        Assert.That(names.Select(n => StartOf(packed, n)).Distinct().Count(), Is.EqualTo(1), string.Join(", ", names));
        foreach (var name in names) Assert.That(Open(packed).GetEntryBytes(name), Is.EqualTo(Model), name);
    }

    [Test]
    public void TheFileIsKeptOnce_AndFoundUnderBothNames()
    {
        var lmp = Archive();
        lmp.AddSecondName("finn.vif", "thief_1.vif");
        lmp.AddSecondName("thief_1.vif", "lowthief_1.vif");          // a second name of a second name
        Assert.That(lmp.SecondNameOf("lowthief_1.vif"), Is.EqualTo("finn.vif"));

        var packed = LmpWriter.Pack(lmp);
        SameFile(packed, "finn.vif", "lowthief_1.vif", "thief_1.vif");
        Assert.That(packed.Length, Is.LessThan(4 + 4 * 64 + 128 + Model.Length + Other.Length + 256), "one copy");
        Assert.That(GameArchive.FilesOfTheirOwn(GameArchive.ReadDirectory(packed)), Is.EqualTo(new[] { 0, 1 }), "the game sets up the two files, not the names");

        var again = Open(packed);
        again.AddEntry("walk.anm", Other);
        SameFile(LmpWriter.Pack(again), "finn.vif", "lowthief_1.vif", "thief_1.vif");
    }

    /// <summary>Leaving a level, the game takes its texts out of a table file by file, and searches for ever for a key that is gone already.</summary>
    [Test]
    public void TextsAreNeverShared()
    {
        var lmp = Open(LmpWriter.PackEntries(EngineVersion.DarkAlliance, new (string, byte[])[] { ("act2.uni", Model), ("finn.vif", Model) }));
        lmp.AddSecondName("act2.uni", "act2_fr.uni");
        lmp.AddSecondName("finn.vif", "thief_1.vif");
        var packed = LmpWriter.Pack(lmp);
        Assert.That(GameArchive.Problem(packed), Is.Null);
        Assert.That(StartOf(packed, "act2_fr.uni"), Is.Not.EqualTo(StartOf(packed, "act2.uni")));
        Assert.That(Open(packed).GetEntryBytes("act2_fr.uni"), Is.EqualTo(Model));
        SameFile(packed, "finn.vif", "thief_1.vif");

        // an archive that came with the fault (two names, one start) is put right when it is saved
        var broken = packed.ToArray();
        var second = Enumerable.Range(0, 4).Single(i => System.Text.Encoding.ASCII.GetString(broken, 4 + (64 * i), 11) == "act2_fr.uni");
        BitConverter.GetBytes(StartOf(packed, "act2.uni")).CopyTo(broken, 4 + (64 * second) + 56);
        var mended = Open(broken);
        mended.AddEntry("walk.anm", Other);
        packed = LmpWriter.Pack(mended);
        Assert.That(StartOf(packed, "act2_fr.uni"), Is.Not.EqualTo(StartOf(packed, "act2.uni")));
        Assert.That(Open(packed).GetEntryBytes("act2_fr.uni"), Is.EqualTo(Model));
    }

    [Test]
    public void OfAFileThatIsNewItself()
    {
        var lmp = Archive();
        lmp.AddEntry("bram.vif", Model);
        lmp.AddSecondName("bram.vif", "a.vif");
        lmp.AddSecondName("bram.vif", "thv3.vif");
        var packed = LmpWriter.Pack(lmp);
        SameFile(packed, "a.vif", "bram.vif", "thv3.vif");
        Assert.That(StartOf(packed, "finn.vif"), Is.Not.EqualTo(StartOf(packed, "bram.vif")), "a file that only looks the same stays a file of its own");
    }

    [Test]
    public void OfAFileThatHasBeenReplaced()
    {
        var lmp = Archive();
        lmp.ReplaceEntry("finn.tex", Model);
        lmp.AddSecondName("finn.tex", "thief_1.tex");
        SameFile(LmpWriter.Pack(lmp), "finn.tex", "thief_1.tex");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OnceOneIsReplaced_TheyAreTwoFiles(bool theSecond)
    {
        var lmp = Archive();
        lmp.AddSecondName("finn.vif", "thief_1.vif");
        lmp.ReplaceEntry(theSecond ? "thief_1.vif" : "finn.vif", Other);
        Assert.That(lmp.SecondNameOf("thief_1.vif"), Is.Null);

        var packed = LmpWriter.Pack(lmp);
        Assert.That(GameArchive.Problem(packed), Is.Null);
        Assert.That(Open(packed).GetEntryBytes("thief_1.vif"), Is.EqualTo(theSecond ? Other : Model));
        Assert.That(Open(packed).GetEntryBytes("finn.vif"), Is.EqualTo(theSecond ? Model : Other));
    }

    [Test]
    public void TheFirstNameCanGo()
    {
        var lmp = Archive();
        lmp.AddSecondName("finn.vif", "thief_1.vif");
        lmp.DeleteEntry("finn.vif");
        var packed = LmpWriter.Pack(lmp);
        Assert.That(GameArchive.ReadDirectory(packed).Select(e => e.Name), Is.EqualTo(new[] { "finn.tex", "thief_1.vif" }));
        Assert.That(Open(packed).GetEntryBytes("thief_1.vif"), Is.EqualTo(Model));
    }

    [Test]
    public void ANameThatIsTaken_OrAFileThatIsNotThere()
    {
        var lmp = Archive();
        Assert.Throws<ArgumentException>(() => lmp.AddSecondName("finn.vif", "FINN.tex"));
        Assert.Throws<ArgumentException>(() => lmp.AddSecondName("wren.vif", "thief_2.vif"));
        lmp.AddSecondName("finn.vif", "thief_1.vif");
        lmp.DeleteEntry("thief_1.vif");
        Assert.That(lmp.IsDirty, Is.False, "taken back, the archive is as it was");
        Assert.That(LmpWriter.Pack(lmp), Is.EqualTo(Archive().GetRawData()));
    }
}
