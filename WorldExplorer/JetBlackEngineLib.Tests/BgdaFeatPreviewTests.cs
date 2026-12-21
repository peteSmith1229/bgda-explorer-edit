using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The new feats' "Next Level" lines (BgdaExecutable.FeatPreview.cs) on the stock PAL executable in Test_files (skipped when it is
/// not present): they come and go with the spells, change nothing else, reach a file whose spells were put in before them, and
/// leave a function that isn't the game's alone. What they draw is run1.py's (the game's own code, run beside ours).
/// </summary>
[TestFixture]
public class BgdaFeatPreviewTests
{
    private const int FileOffset = 0xFF000;
    private string _stockPath = "";
    private string _workDir = "";

    /// <summary><paramref name="data"/> with the game's "Next Level" function back where ours is: what featpatch.py, which doesn't
    /// have it, writes.</summary>
    internal static byte[] WithoutPreview(byte[] data)
    {
        var at = FeatPreviewPatch.Va - FileOffset;
        var ours = Convert.FromBase64String(FeatPreviewPatch.PatchedBase64);
        if (data.Length < at + ours.Length || !data.AsSpan(at, ours.Length).SequenceEqual(ours)) return data;
        var copy = (byte[])data.Clone();
        Convert.FromBase64String(FeatPreviewPatch.GameBase64).CopyTo(copy, at);
        BitConverter.GetBytes(FeatPreviewPatch.CallerGame).CopyTo(copy, FeatPreviewPatch.CallerVa - FileOffset);
        return copy;
    }

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        _stockPath = Path.Combine(dir!.FullName, "Test_files", "SLES_506.72");
        _workDir = Path.Combine(Path.GetTempPath(), "BgdaFeatPreviewTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [OneTimeTearDown]
    public void RemoveWorkDirectory()
    {
        if (_workDir.Length > 0 && Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private static Dictionary<BorrowedSpell, BorrowedSpellSettings> Of(params BorrowedSpell[] spells) =>
        spells.ToDictionary(s => s, s => BorrowedSpells.Info(s).Default);

    private byte[] Bytes(BgdaExecutable exe)
    {
        var path = Path.Combine(_workDir, "saved");
        exe.Save(path);
        return File.ReadAllBytes(path);
    }

    private BgdaExecutable From(byte[] bytes)
    {
        var path = Path.Combine(_workDir, Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(path, bytes);
        return BgdaExecutable.Open(path);
    }

    [Test]
    public void TheLines_ComeAndGoWithTheSpells()
    {
        var stock = File.ReadAllBytes(_stockPath);
        var exe = BgdaExecutable.Open(_stockPath);
        Assert.That(exe.GetFeatPreviewState(), Is.EqualTo(FeatPreviewState.Off));
        Assert.That(exe.NeedsFeatPreview, Is.False, "no new feats: nothing to add");
        exe.SetBorrowedSpells(Of(BorrowedSpell.Shatter));
        Assert.That(exe.GetFeatPreviewState(), Is.EqualTo(FeatPreviewState.On));
        Assert.That(exe.NeedsFeatPreview, Is.False);
        exe.SetBorrowedSpells(new Dictionary<BorrowedSpell, BorrowedSpellSettings>(), BgdaExecutable.EnemyAiParts);
        Assert.That(exe.GetFeatPreviewState(), Is.EqualTo(FeatPreviewState.Off), "Improved Enemy AI alone doesn't need them");
        exe.SetBorrowedSpells(Of(BorrowedSpells.All.ToArray()));
        exe.RemoveBorrowedSpells();
        Assert.That(Bytes(exe).SequenceEqual(stock), Is.True, "taken out: the game's file, byte for byte");
    }

    [Test]
    public void AFileWithTheSpellsAlready_GetsThem_AndNothingElseChanges()
    {
        var exe = BgdaExecutable.Open(_stockPath);
        exe.SetBorrowedSpells(Of(BorrowedSpells.All.ToArray()), BgdaExecutable.EnemyAiParts);
        var with = Bytes(exe);
        var without = WithoutPreview(with);
        Assert.That(without.SequenceEqual(with), Is.False);

        var old = From(without);
        Assert.That(old.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.On), "still the current feats patch");
        Assert.That(old.NeedsFeatPreview, Is.True);
        old.SetBorrowedSpells(old.GetBorrowedSpells(), old.GetEnemyAi());
        Assert.That(old.NeedsFeatPreview, Is.False);
        Assert.That(Bytes(old).SequenceEqual(with), Is.True);

        var changed = Enumerable.Range(0, with.Length).Where(i => with[i] != without[i]).Select(i => i + FileOffset).ToList();
        Assert.That(changed.All(va => va >= FeatPreviewPatch.Va && va < FeatPreviewPatch.Va + FeatPreviewPatch.Size ||
                                      va >= FeatPreviewPatch.CallerVa && va < FeatPreviewPatch.CallerVa + 4), Is.True);
    }

    [Test]
    public void AFunctionThatIsntTheGames_IsLeftAlone()
    {
        var bytes = File.ReadAllBytes(_stockPath);
        bytes[FeatPreviewPatch.Va - FileOffset + 0x100] ^= 1;
        var exe = From(bytes);
        Assert.That(exe.GetFeatPreviewState(), Is.EqualTo(FeatPreviewState.Unrecognized));
        exe.SetBorrowedSpells(Of(BorrowedSpell.Shatter));
        Assert.That(exe.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.On));
        Assert.That(exe.NeedsFeatPreview, Is.False);
        exe.RemoveBorrowedSpells();
        Assert.That(Bytes(exe).SequenceEqual(bytes), Is.True);
    }
}
