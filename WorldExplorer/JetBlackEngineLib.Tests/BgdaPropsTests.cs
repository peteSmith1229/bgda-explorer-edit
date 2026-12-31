using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The two patches for background characters (BgdaExecutable.Props.cs) on the stock executables in Test_files (skipped when they are not
/// there): what WorldExplorer writes is what propawake.py and propswitch2.py write, as played in the game on 25 December 2026; taking them
/// out gives the game's bytes back; they work with every other patch, whichever goes in first; and what other patches have where Detailed
/// Background Characters goes is moved round it.
/// </summary>
[TestFixture]
public class BgdaPropsTests
{
    private const string StockModelsMd5 = "dab3abd6d0bd7d1ee39c7af14b7677ab", StockAwakeMd5 = "bca9ff82a1bca6e820840c6131370d00",
        StockBothMd5 = "fec4d471e5058cde63c06b1f35f59d70";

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

    private static bool Holds(byte[] file, int va, uint word) => BitConverter.ToUInt32(file, va - 0xFF000) == word;

    [Test]
    public void TheyWriteWhatWasPlayedInTheGame()
    {
        var exe = Stock();
        Assert.That(exe.GetPropsAwakeState(), Is.EqualTo(PropsPatchState.Off));
        Assert.That(exe.GetPropModelsState(), Is.EqualTo(PropsPatchState.Off));
        Assert.That(exe.PropModelsCantGoIn(), Is.Null);
        exe.SetPropModels(true);
        Assert.That(Md5(exe.ToArray()), Is.EqualTo(StockModelsMd5));
        exe.SetPropsAwake(true);
        Assert.That(Md5(exe.ToArray()), Is.EqualTo(StockBothMd5));
        var again = Reopen(exe);
        Assert.That(again.GetPropsAwakeState(), Is.EqualTo(PropsPatchState.On));
        Assert.That(again.GetPropModelsState(), Is.EqualTo(PropsPatchState.On));
        again.SetPropModels(true);   // in already: nothing changes
        Assert.That(Md5(again.ToArray()), Is.EqualTo(StockBothMd5));
        again.SetPropModels(false);
        Assert.That(Md5(again.ToArray()), Is.EqualTo(StockAwakeMd5));
        again.SetPropsAwake(false);
        Assert.That(again.ToArray(), Is.EqualTo(_stock));
    }

    [Test]
    public void ItsPlacesAreWholeStretchesNoOtherPatchHasForItself()
    {
        foreach (var (start, third, words) in PropModelsPatch.Stretches)
        {
            var end = third ? Pool3.Stretches.Single(s => s.Start == start).End : BgdaExecutable.Pool4End(start);
            Assert.That(start + 4 * words.Length, Is.EqualTo(end), $"0x{start:X8}");
        }

        var others = ShadowPatch.Stretches.Select(s => s.Start).Concat(SpiderPatch.Stretches.Select(s => s.Start))
            .Concat(ChampionPatch.Stretches.Select(s => s.Start)).Concat(WyrmlingPatch.Stretches.Select(s => s.Start)).ToHashSet();
        Assert.That(PropModelsPatch.Stretches.Where(s => others.Contains(s.Start)), Is.Empty);
        Assert.That((BgdaExecutable.PropModelsPool3Bytes, BgdaExecutable.PropModelsPool4Bytes), Is.EqualTo((144, 136)));
    }

    [Test]
    public void SomethingElseInItsPlacesIsLeftAlone()
    {
        foreach (var (start, _, _) in PropModelsPatch.Stretches)
        {
            var bytes = (byte[])_stock.Clone();
            BitConverter.GetBytes(0x12345678u).CopyTo(bytes, start - 0xFF000 + 4);
            var exe = BgdaExecutable.FromBytes(bytes, "SLES_506.72");
            Assert.That(exe.PropModelsCantGoIn(), Does.Contain($"0x{start:X8}"));
            Assert.Throws<InvalidOperationException>(() => exe.SetPropModels(true));
            Assert.That(exe.ToArray(), Is.EqualTo(bytes));
        }

        foreach (var va in PropModelsPatch.Hooks.Select(h => h.Va).Append(PropsAwakePatch.Va))
        {
            var bytes = (byte[])_stock.Clone();
            BitConverter.GetBytes(0x12345678u).CopyTo(bytes, va - 0xFF000);
            var exe = BgdaExecutable.FromBytes(bytes, "SLES_506.72");
            var awake = va == PropsAwakePatch.Va;
            Assert.That(awake ? exe.GetPropsAwakeState() : exe.GetPropModelsState(), Is.EqualTo(PropsPatchState.Unrecognized), $"0x{va:X8}");
            Assert.Throws<InvalidOperationException>(() => { if (awake) exe.SetPropsAwake(true); else exe.SetPropModels(true); });
        }
    }

    [Test]
    public void ATestBuildsTripwiresCountAsFree()
    {
        var bytes = (byte[])_stock.Clone();
        foreach (var (start, third, _) in PropModelsPatch.Stretches)
            (third ? BgdaExecutable.Pool3Tripwire(start) : BgdaExecutable.Pool4Tripwire(start)).CopyTo(bytes, start - 0xFF000);
        var exe = BgdaExecutable.FromBytes(bytes, "SLES_506.72");
        exe.SetPropModels(true);
        Assert.That(Md5(exe.ToArray()), Is.EqualTo(StockModelsMd5));
    }

    /// <summary>Extra shop items: many of them have names as far up the fourth pool as the patch's stretches (without the Shadows).</summary>
    private static ShopExtrasSettings Shops(bool many)
    {
        var s = new ShopExtrasSettings { FreshEachVisit = true };
        s.Items[ShopStock.Bartley] = Enumerable.Range(0, many ? 40 : 10).Select(i => $"longsword+{1 + i % 5}" + (many ? "+masterwork+fire+ice+shock+keen" : ""))
            .Concat(Enumerable.Range(0, many ? 40 : 10).Select(i => $"chainmail+{1 + i % 3}")).ToList();
        s.Items[ShopStock.Sleyvas] = Enumerable.Range(0, many ? 30 : 5).Select(i => $"amulet+intelligence+{1 + i % 4}").ToList();
        return s;
    }

    private static List<LevelRowSetting> Rows() => new()
    {
        LevelRowSetting.OwnRow("dwarfhse", "default", 0x00100020), LevelRowSetting.OwnRow("aaaaaaaa", "default", 0x00080000, 6f),
        LevelRowSetting.OwnRow("bbbbbbbb", "default", 0x00080020), LevelRowSetting.UsingRow("cccccccc", "tavern"),
        LevelRowSetting.UsingRow("dddddddd", "tavern"), LevelRowSetting.UsingRow("eeeeeeee", "town")
    };

    private static ActListsSettings Acts() => new(true, new[] { new ActListLevel(4, "aaaaaaaa", 2176), new ActListLevel(4, "bbbbbbbb", 2176) });

    [Test]
    public void WhatOtherPatchesHaveInItsPlacesMovesRoundIt()
    {
        foreach (var three in new[] { false, true })
        {
            var exe = Stock();
            if (three) exe.EnableThreePlayers();
            exe.SetLevelRows(Rows());
            exe.SetActLists(Acts());
            exe.SetShopExtras(Shops(true));
            var before = exe.ToArray();
            var starts = PropModelsPatch.Stretches.Select(s => s.Start).ToList();
            Assert.That(exe.ShopExtrasStretches().Intersect(starts), Is.Not.Empty, "the shops' names were meant to be in its way");
            Assert.That(exe.PropModelsMoves, Is.Not.Empty);
            Assert.That(exe.PropModelsCantGoIn(), Is.Null);
            exe.SetPropModels(true);

            var back = Reopen(exe);
            Assert.That(back.GetPropModelsState(out var detail), Is.EqualTo(PropsPatchState.On), detail);
            Assert.That(back.GetShopExtras().SameAs(Shops(true)), Is.True);
            Assert.That(back.GetLevelRowSettings(), Is.EqualTo(Rows()));
            Assert.That(back.GetActListsSettings().Levels, Is.EqualTo(Acts().Levels));
            foreach (var used in back.ShopExtrasStretches().Concat(back.ActListsStretches()).Concat(back.LevelRowsStretches()))
                Assert.That(starts, Does.Not.Contain(used), $"0x{used:X8}");

            // the same as putting it in first
            var first = Stock();
            if (three) first.EnableThreePlayers();
            first.SetPropModels(true);
            first.SetLevelRows(Rows());
            first.SetActLists(Acts());
            first.SetShopExtras(Shops(true));
            Assert.That(first.GetPropModelsState(), Is.EqualTo(PropsPatchState.On));
            Assert.That(first.GetShopExtras().SameAs(Shops(true)), Is.True);

            // out, and everything else out: the file it was
            foreach (var file in new[] { back, first })
            {
                file.SetPropModels(false);
                file.RemoveShopExtras();
                file.RemoveActLists();
                file.RemoveLevelRows();
                if (three) file.DisableThreePlayers();
                Assert.That(file.ToArray(), Is.EqualTo(_stock));
            }

            Assert.That(before, Is.Not.EqualTo(_stock));
        }
    }

    [Test]
    public void EveryOtherPatchGoesInAndOutRoundThem()
    {
        var steps = new (string Name, Action<BgdaExecutable, bool> Set)[]
        {
            ("three players", (e, on) => { if (on) e.EnableThreePlayers(); else e.DisableThreePlayers(); }),
            ("spells", (e, on) => { if (on) e.SetBorrowedSpells(BorrowedSpells.All.ToDictionary(s => s, s => BorrowedSpells.Info(s).Default), BgdaExecutable.EnemyAiParts); else e.RemoveBorrowedSpells(); }),
            ("cats", (e, on) => e.SetFriendlyCats(on)), ("fish", (e, on) => e.SetSpittingFish(on)), ("beholders", (e, on) => e.SetMiniBeholders(on)), ("spiders", (e, on) => e.SetSpiders(on)),
            ("champions", (e, on) => e.SetChampions(on)), ("shadows", (e, on) => e.SetShadows(on)), ("wyrmlings", (e, on) => e.SetWyrmlings(on)),
            ("flags", (e, on) => { if (on) e.SetMoreFlags(Enumerable.Range(1, 45).Select(i => $"quest{i:00}").ToList()); else e.RemoveMoreFlags(); }),
            ("rows", (e, on) => { if (on) e.SetLevelRows(Rows()); else e.RemoveLevelRows(); }),
            ("acts", (e, on) => { if (on) e.SetActLists(Acts()); else e.RemoveActLists(); }),
            ("shops", (e, on) => { if (on) e.SetShopExtras(Shops(false)); else e.RemoveShopExtras(); })
        };
        var exe = Stock();
        exe.SetPropsAwake(true);
        exe.SetPropModels(true);
        foreach (var (name, set) in steps)
        {
            set(exe, true);
            Assert.That((exe.GetPropsAwakeState(), exe.GetPropModelsState()), Is.EqualTo((PropsPatchState.On, PropsPatchState.On)), name + " in");
        }

        Assert.That(Reopen(exe).GetPropModelsState(), Is.EqualTo(PropsPatchState.On));
        foreach (var (name, set) in steps.Reverse())
        {
            set(exe, false);
            Assert.That((exe.GetPropsAwakeState(), exe.GetPropModelsState()), Is.EqualTo((PropsPatchState.On, PropsPatchState.On)), name + " out");
        }

        Assert.That(Md5(exe.ToArray()), Is.EqualTo(StockBothMd5));
    }

    [Test]
    public void OnTheUsVersionOnlyTheOneNumberIsWritten()
    {
        if (_us == null) Assert.Ignore("Test_files/SLUS_200.35 was not found.");
        var exe = BgdaExecutable.FromBytes((byte[])_us!.Clone(), "SLUS_200.35");
        var saved = exe.ToArray();
        Assert.That(exe.GetPropModelsState(out var why), Is.EqualTo(PropsPatchState.Unrecognized));
        Assert.That(why, Does.EndWith("for the US version (SLUS_200.35) yet."));
        Assert.That(exe.GetPropsAwakeState(), Is.EqualTo(PropsPatchState.Off));
        exe.SetPropsAwake(true);
        var with = exe.ToArray();
        Assert.That(Holds(_us, 0x0012B5F0, PropsAwakePatch.Game), Is.True);
        Assert.That(Holds(with, 0x0012B5F0, PropsAwakePatch.Patched), Is.True);
        Assert.That(BgdaExecutable.FromBytes(with, "SLUS_200.35").GetPropsAwakeState(), Is.EqualTo(PropsPatchState.On));
        exe.SetPropsAwake(false);
        Assert.That(exe.ToArray(), Is.EqualTo(saved));
    }

    [Test]
    public void PatchNotesNameThem()
    {
        var exe = Stock();
        exe.SetPropsAwake(true);
        exe.SetPropModels(true);
        var notes = BgdaPatchNotes.Compare(Stock(), exe).Features.Where(f => f.OnAfter).Select(f => f.Name).ToList();
        Assert.That(notes, Is.EquivalentTo(new[] { BgdaExecutable.PropsAwakeCardName, BgdaExecutable.PropModelsCardName }));
    }
}
