using JetBlackEngineLib.Data.Executable;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Armour Softens Blows (BgdaExecutable.ArmourSoftens.cs) on the stock executable in Test_files (skipped when it is not there): what
/// WorldExplorer writes is what armourclass.py writes, whose whole function was run beside the game's own on 18,000 hits; taking it out
/// gives the game's bytes back; and it goes with every other patch, whichever goes in first.
/// </summary>
[TestFixture]
public class BgdaArmourSoftensTests
{
    private const string StockWithItMd5 = "878727ec0fa5fef3bd0518b7eace2f2f";

    private byte[] _stock = Array.Empty<byte>();
    private byte[]? _us;

    [OneTimeSetUp]
    public void FindStockExecutables()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        _stock = File.ReadAllBytes(Path.Combine(dir!.FullName, "Test_files", "SLES_506.72"));
        if (Md5(_stock) != "34874fe1aaed80fe52ad3911a7f304aa") Assert.Ignore("Test_files/SLES_506.72 isn't the stock executable.");
        var us = Path.Combine(dir.FullName, "Test_files", "SLUS_200.35");
        if (File.Exists(us)) _us = File.ReadAllBytes(us);
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private BgdaExecutable Stock() => BgdaExecutable.FromBytes((byte[])_stock.Clone(), "SLES_506.72");

    private static BgdaExecutable Reopen(BgdaExecutable exe) => BgdaExecutable.FromBytes(exe.ToArray(), "SLES_506.72");

    [Test]
    public void ItWritesWhatWasTestedAndComesOutWhole()
    {
        var exe = Stock();
        Assert.That(exe.GetArmourSoftensState(), Is.EqualTo(ArmourSoftensState.Off));
        Assert.That(exe.GetArmourHalf(), Is.Null);
        exe.SetArmourSoftens(BgdaExecutable.ArmourHalfDefault);
        Assert.That(Md5(exe.ToArray()), Is.EqualTo(StockWithItMd5));

        var again = Reopen(exe);
        Assert.That(again.GetArmourSoftensState(), Is.EqualTo(ArmourSoftensState.On));
        Assert.That(again.GetArmourHalf(), Is.EqualTo(200));
        again.SetArmourSoftens(200);   // in already: nothing changes
        Assert.That(Md5(again.ToArray()), Is.EqualTo(StockWithItMd5));
        again.SetArmourSoftens(null);
        Assert.That(again.ToArray(), Is.EqualTo(_stock));
        again.SetArmourSoftens(null);
        Assert.That(again.ToArray(), Is.EqualTo(_stock));
    }

    [Test]
    public void OnlyTheNumberChangesWithTheSetting()
    {
        var usual = Stock();
        usual.SetArmourSoftens(200);
        foreach (var half in new[] { BgdaExecutable.ArmourHalfMin, 120, 350, BgdaExecutable.ArmourHalfMax })
        {
            var exe = Reopen(usual);
            exe.SetArmourSoftens(half);
            Assert.That(Reopen(exe).GetArmourHalf(), Is.EqualTo(half));
            var (a, b) = (usual.ToArray(), exe.ToArray());
            Assert.That(Enumerable.Range(0, a.Length).Where(i => a[i] != b[i]).All(i => i is 0x166430 - 0xFF000 or 0x166431 - 0xFF000), Is.True);
            exe.SetArmourSoftens(null);
            Assert.That(exe.ToArray(), Is.EqualTo(_stock));
        }

        foreach (var half in new[] { -1, 0, BgdaExecutable.ArmourHalfMin - 1, BgdaExecutable.ArmourHalfMax + 1, 70000 })
        {
            var exe = Stock();
            Assert.Throws<ArgumentOutOfRangeException>(() => exe.SetArmourSoftens(half));
            Assert.That(exe.ToArray(), Is.EqualTo(_stock));
        }
    }

    /// <summary>It stays inside the function and off the words the feats patch checks there.</summary>
    [Test]
    public void NothingElseChanges()
    {
        var exe = Stock();
        exe.SetArmourSoftens(200);
        var with = exe.ToArray();
        var changed = Enumerable.Range(0, _stock.Length).Where(i => _stock[i] != with[i]).Select(i => (i & ~3) + 0xFF000).Distinct().ToList();
        Assert.That(changed.All(va => va == ArmourSoftensPatch.KindVa || va is >= ArmourSoftensPatch.Va and < 0x001664C8), Is.True);
        Assert.That(FeatPatch.Checks.Where(c => c.Va is >= 0x001663F8 and < 0x00166598).Select(c => c.Va), Is.All.GreaterThanOrEqualTo(0x001664C8));
    }

    [Test]
    public void SomethingElseInItsPlaceIsLeftAlone()
    {
        foreach (var on in new[] { false, true })
        {
            var exe = Stock();
            if (on) exe.SetArmourSoftens(200);
            var whole = exe.ToArray();
            foreach (var va in Enumerable.Range(0, ArmourSoftensPatch.Game.Length).Select(i => ArmourSoftensPatch.Va + 4 * i).Append(ArmourSoftensPatch.KindVa))
            {
                var bytes = (byte[])whole.Clone();
                BitConverter.GetBytes(0x12345678u).CopyTo(bytes, va - 0xFF000);
                var other = BgdaExecutable.FromBytes(bytes, "SLES_506.72");
                Assert.That(other.GetArmourSoftensState(out var detail), Is.EqualTo(ArmourSoftensState.Unrecognized), $"0x{va:X8}");
                Assert.That(detail, Does.Contain("leaves it alone"));
                Assert.That(other.GetArmourHalf(), Is.Null);
                Assert.Throws<InvalidOperationException>(() => other.SetArmourSoftens(200));
                Assert.Throws<InvalidOperationException>(() => other.SetArmourSoftens(null));
                Assert.That(other.ToArray(), Is.EqualTo(bytes));
            }
        }
    }

    // what the changed function did in the emulator: damage, armour class, what was left
    [TestCase(50, 0, 50)]
    [TestCase(50, 12, 48)]
    [TestCase(50, 50, 40)]
    [TestCase(50, 100, 34)]
    [TestCase(50, 200, 25)]
    [TestCase(1, 9999, 1)]
    [TestCase(0, 200, 0)]
    [TestCase(999, 400, 333)]
    [TestCase(7, 75, 6)]
    public void WhatABlowCosts(int damage, int armourClass, int cost) =>
        Assert.That(BgdaExecutable.SoftenedBlow(damage, armourClass), Is.EqualTo(cost));

    [Test]
    public void MoreArmourNeverCostsMore()
    {
        foreach (var half in new[] { 50, 200, 2000 })
        foreach (var damage in new[] { 1, 9, 50, 300 })
        {
            var costs = Enumerable.Range(0, 1000).Select(ac => BgdaExecutable.SoftenedBlow(damage, ac, half)).ToList();
            Assert.That(costs[0], Is.EqualTo(damage));
            Assert.That(costs, Is.Ordered.Descending);
            Assert.That(costs[^1], Is.GreaterThanOrEqualTo(1));
            Assert.That(costs[half < 1000 ? half : 0], Is.EqualTo(half < 1000 ? (damage + 1) / 2 : damage));
        }
    }

    [Test]
    public void ItGoesWithTheOtherPatchesInAnyOrder()
    {
        void Others(BgdaExecutable exe)
        {
            exe.EnableThreePlayers();
            exe.SetBorrowedSpells(BorrowedSpells.All.ToDictionary(s => s, s => BorrowedSpells.Info(s).Default), FeatPatch.EnemyAiParts);
            exe.SetMiniBeholders(true);
            exe.SetSpiders(true);
            exe.SetChampions(true);
            exe.SetShadows(true);
            exe.SetWyrmlings(true);
            exe.SetPropsAwake(true);
            exe.SetPropModels(true);
        }

        var first = Stock();
        first.SetArmourSoftens(200);
        Others(first);
        var last = Stock();
        Others(last);
        var without = last.ToArray();
        last.SetArmourSoftens(200);
        Assert.That(first.ToArray(), Is.EqualTo(last.ToArray()));
        var again = Reopen(last);
        Assert.That(again.GetArmourSoftensState(), Is.EqualTo(ArmourSoftensState.On));
        Assert.That(again.GetBorrowedSpellsState(), Is.EqualTo(BorrowedSpellsState.On));
        again.SetArmourSoftens(null);
        Assert.That(again.ToArray(), Is.EqualTo(without));
    }

    [Test]
    public void ThePatchNotesSayIt()
    {
        var exe = Stock();
        exe.SetArmourSoftens(150);
        var feature = BgdaPatchNotes.Compare(Stock(), exe).Features.Single();
        Assert.That((feature.Name, feature.Before, feature.After, feature.OnAfter),
            Is.EqualTo((BgdaExecutable.ArmourSoftensCardName, "off", "on (armour class 150 halves a blow)", true)));
    }

    [Test]
    public void TheUsVersionIsLeftAlone()
    {
        if (_us == null) Assert.Ignore("Test_files/SLUS_200.35 was not found.");
        var exe = BgdaExecutable.FromBytes((byte[])_us!.Clone(), "SLUS_200.35");
        Assert.That(exe.GetArmourSoftensState(out var detail), Is.EqualTo(ArmourSoftensState.Unrecognized));
        Assert.That(detail, Does.Contain("US version"));
        Assert.Throws<InvalidOperationException>(() => exe.SetArmourSoftens(200));
    }
}
