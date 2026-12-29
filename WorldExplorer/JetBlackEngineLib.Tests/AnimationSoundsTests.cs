using JetBlackEngineLib.Data.Animation;
using JetBlackEngineLib.Data.DataContainers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>An animation's sounds read and written (AnimationSounds.cs), on the animations of the levels in Test_files and on one made here.</summary>
[TestFixture]
public class AnimationSoundsTests
{
    private readonly List<(string Name, byte[] Bytes)> _anims = new();

    [OneTimeSetUp]
    public void ReadTheGamesFiles()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Test_files"))) dir = dir.Parent;
        if (dir == null) return;
        var seen = new HashSet<string>();
        foreach (var name in new[] { "TAVERN.GOB", "TOWN.GOB", "CELLAR1.GOB", "SEWER1.GOB", "MINECAMP.GOB", "MINE3.GOB" })
        {
            var path = Path.Combine(dir.FullName, "Test_files", name);
            if (!File.Exists(path)) continue;
            foreach (var lmp in new GobFile(EngineVersion.DarkAlliance, path).Directory.Values)
            {
                lmp.ReadDirectory();
                foreach (var entry in lmp.EffectiveEntryNames().Where(e => e.EndsWith(".anm")))
                    if (lmp.GetEntryBytes(entry) is { Length: > 0x60 } bytes && BgdaAnimation.Problem(bytes) == null && seen.Add(Convert.ToHexString(bytes))) _anims.Add((entry, bytes));
            }
        }
    }

    private static byte[] Silent()
    {
        var rest = new BgdaAnimation.Place[] { new(0, 0, 40) };
        var poses = Enumerable.Range(0, 31).Select(f => new[] { new BgdaAnimation.Pose(new BgdaAnimation.Place(f, 0, 0), BgdaAnimation.Turn.None) }).ToList();
        return new BgdaAnimation(new[] { 0 }, rest, poses).Write();
    }

    [Test]
    public void TheGamesSoundsComeBackTheSame()
    {
        if (_anims.Count == 0) Assert.Ignore("No levels were found in Test_files.");
        int with = 0, steps = 0;
        foreach (var (name, anm) in _anims)
        {
            Assert.That(AnimationSounds.Problem(anm), Is.Null, name);
            var sounds = AnimationSounds.Read(anm);
            Assert.That(sounds.Select(s => s.Frame), Is.EqualTo(BgdaAnimation.Sounds(anm)), name);
            if (sounds.Count == 0) continue;
            with++;
            steps += sounds.Count(s => s.Name == AnimationSounds.Step);
            Assert.That(AnimationSounds.Problem(sounds), Is.Null, name);
            // one more, and taken out again: the game's own file, but for up to three bytes its tool left behind after the names
            var more = AnimationSounds.Write(anm, sounds.Append(new AnimationSound(1, "bell", -6, 3, 9)).ToList());
            var read = AnimationSounds.Read(more);
            Assert.That(read.Count, Is.EqualTo(sounds.Count + 1), name);
            Assert.That(read.Count(s => s == new AnimationSound(1, "bell", -6, 3, 9)), Is.EqualTo(1), name);
            var back = AnimationSounds.Write(more, read.Where(s => s.Name != "bell").ToList());
            Assert.That(AnimationSounds.Read(back), Is.EqualTo(sounds), name);
            Assert.That(back.Length, Is.EqualTo(anm.Length), name);
            Assert.That(back.Zip(anm).Count(b => b.First != b.Second), Is.LessThanOrEqualTo(3), name);
            var (units, degrees) = BgdaAnimation.Read(more).FurthestFrom(BgdaAnimation.Read(anm));
            Assert.That(Math.Max(units, degrees), Is.LessThan(0.001), name);
        }

        TestContext.WriteLine($"{with} of {_anims.Count} animations have sounds; {steps} steps");
        Assert.That(steps, Is.GreaterThan(0));
        Assert.That(with, Is.GreaterThan(50));
    }

    [Test]
    public void SoundsGoIntoAMovementThatHadNone()
    {
        var anm = Silent();
        Assert.That(AnimationSounds.Read(anm), Is.Empty);
        var sounds = new[] { new AnimationSound(20, "shatter.vag", -10, 2, 1), new AnimationSound(0, "whoosh.vag"), new AnimationSound(20, "crash.vag", 0, -3, 1) };
        var made = AnimationSounds.Write(anm, sounds);
        Assert.That(made[0x3D], Is.EqualTo(2));   // without it the game ignores how loud they are
        Assert.That(AnimationSounds.Read(made), Is.EqualTo(new[] { sounds[1], sounds[0], sounds[2] }));
        Assert.That(made[0x60..anm.Length], Is.EqualTo(anm[0x60..]));
        Assert.That(BgdaAnimation.Read(made).Frames, Is.EqualTo(BgdaAnimation.Read(anm).Frames));
        var none = AnimationSounds.Write(made, Array.Empty<AnimationSound>());
        Assert.That(AnimationSounds.Read(none), Is.Empty);
        Assert.That(none.Length, Is.LessThan(made.Length));
    }

    [Test]
    public void WhatCantBeWrittenIsRefusedAndWhatWontBeHeardIsSaid()
    {
        foreach (var bad in new[]
                 {
                     new AnimationSound(0, " "), new AnimationSound(-1, "a"), new AnimationSound(0, "a", 20), new AnimationSound(0, "a", 0, 90), new AnimationSound(0, "a", 0, 0, 70000),
                     new AnimationSound(0, new string('a', 41))
                 })
            Assert.That(() => AnimationSounds.Write(Silent(), new[] { bad }), Throws.InstanceOf<InvalidDataException>(), bad.ToString());

        var notes = AnimationSounds.Notes(new[] { new AnimationSound(5, "Here"), new AnimationSound(40, "there.vag", 0, 0, 3) }, 30, new[] { "here.vag", "x.anm" });
        Assert.That(notes.Count, Is.EqualTo(3));
        Assert.That(notes[0], Does.StartWith("there.vag isn't in this archive."));
        Assert.That(notes[1], Does.StartWith("1 comes after the movement's last frame (29):"));
        Assert.That(notes[2], Does.StartWith("there.vag is alone in group 3"));
        Assert.That(AnimationSounds.Notes(new[] { new AnimationSound(5, "Here") }, 30, new[] { "here.vag" }), Is.Empty);
    }

    [Test]
    public void ARowIsReadAsItIsTyped()
    {
        var row = new AnimationSoundRow { Frame = " 12", Name = "bell.vag ", Loudness = "-6", Pitch = "", Group = "0" };
        Assert.That(row.Sound(), Is.EqualTo(new AnimationSound(12, "bell.vag", -6)));
        row.Pitch = "high";
        Assert.That(() => row.Sound(), Throws.InstanceOf<FormatException>().With.Message.Contains("the pitch of bell.vag"));
        Assert.That(new AnimationSoundRow(new AnimationSound(3, "a", -1, 2, 4)).Sound(), Is.EqualTo(new AnimationSound(3, "a", -1, 2, 4)));
    }
}
