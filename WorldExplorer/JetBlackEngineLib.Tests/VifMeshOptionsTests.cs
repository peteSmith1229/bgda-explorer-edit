using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Which meshes the game draws of a model with a UserParamProp's animMask= (VifMeshOptions, as FUN_0013FEA0 works them out),
/// on a made-up model and, when Test_files has them, on TMAN2.LMP's bar patron and TMAN1.LMP's townsman. Confirmed in the game
/// (Pete, 2 Dec 2026): a bar patron with animMask=16385 wears the wide-brimmed hat; without animMask it has no hat or tankard.
/// </summary>
[TestFixture]
public class VifMeshOptionsTests
{
    /// <summary>A model of 5 meshes: 0-2 drawn by default; option 0 adds mesh 3, option 1 adds 4 and takes away 1.</summary>
    private static byte[] MadeUpModel(ushort flags = 3, ulong hidden = ~0b111UL, int signature = 0)
    {
        var d = new byte[0x1C0];
        BitConverter.TryWriteBytes(d.AsSpan(0, 4), signature);
        BitConverter.TryWriteBytes(d.AsSpan(0x08, 8), hidden);
        BitConverter.TryWriteBytes(d.AsSpan(0x10, 2), flags);
        d[0x12] = 5;
        d[0x21] = 0x08; // the table at 0x80, eight rows before the first mesh at 0x100
        for (var m = 0; m <= 5; m++) BitConverter.TryWriteBytes(d.AsSpan(0x28 + 4 * m, 4), 0x100 + 0x20 * m);
        void Row(int bit, ulong show, ulong hide)
        {
            BitConverter.TryWriteBytes(d.AsSpan(0x80 + 0x10 * bit, 8), show);
            BitConverter.TryWriteBytes(d.AsSpan(0x88 + 0x10 * bit, 8), hide);
        }

        Row(0, 1UL << 3, 0);
        Row(1, 1UL << 4, 1UL << 1);
        Row(3, 1UL << 40, 0); // names no mesh of the model: not an option
        return d;
    }

    private static ulong Meshes(params int[] meshes) => meshes.Aggregate(0UL, (all, m) => all | 1UL << m);

    [Test]
    public void TheDefaultIsTheComplementOfTheHeaderMask()
    {
        var options = VifMeshOptions.Read(MadeUpModel())!;
        Assert.That(options.MeshCount, Is.EqualTo(5));
        Assert.That(options.DefaultMeshes, Is.EqualTo(Meshes(0, 1, 2)));
        Assert.That(options.MeshesFor(0), Is.EqualTo(Meshes(0, 1, 2)));
        Assert.That(VifMeshOptions.Read(MadeUpModel(hidden: 0))!.DefaultMeshes, Is.EqualTo(Meshes(0, 1, 2, 3, 4)),
            "a model hiding nothing draws every mesh");
    }

    [Test]
    public void OptionsApplyBitZeroFirst()
    {
        var options = VifMeshOptions.Read(MadeUpModel())!;
        Assert.That(options.TakesOptions, Is.True);
        Assert.That(options.Options.Select(o => o.Bit), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(options.MeshesFor(1), Is.EqualTo(Meshes(0, 1, 2, 3)));
        Assert.That(options.MeshesFor(2), Is.EqualTo(Meshes(0, 2, 4)));
        Assert.That(options.MeshesFor(3), Is.EqualTo(Meshes(0, 2, 3, 4)));
        Assert.That(options.MeshesFor(8), Is.EqualTo(Meshes(0, 1, 2)), "a row naming no mesh of the model draws none of it");
        Assert.That(options.UnknownBits(1 | 8 | 16), Is.EqualTo(8u | 16u));
    }

    [Test]
    public void WithoutTheOptionsFlagTheDefaultIsAlwaysDrawn()
    {
        var options = VifMeshOptions.Read(MadeUpModel(flags: 1))!;
        Assert.That(options.TakesOptions, Is.False);
        Assert.That(options.Options, Is.Empty);
        Assert.That(options.MeshesFor(3), Is.EqualTo(Meshes(0, 1, 2)));
        Assert.That(options.UnknownBits(3), Is.EqualTo(3u));
    }

    [Test]
    public void OtherLayoutsAreNotRead()
    {
        Assert.That(VifMeshOptions.Read(MadeUpModel(signature: 0x30332E31)), Is.Null, "the \"1.30\" models");
        var none = MadeUpModel();
        none[0x12] = 0;
        Assert.That(VifMeshOptions.Read(none), Is.Null, "no meshes");
        var backwards = MadeUpModel();
        BitConverter.TryWriteBytes(backwards.AsSpan(0x2C, 4), 0xF0);
        Assert.That(VifMeshOptions.Read(backwards), Is.Null, "mesh offsets out of order");
        Assert.That(VifMeshOptions.Read(new byte[0x20]), Is.Null, "too short");
    }

    [Test]
    public void AnUnknownModelsOptionsAreDescribedByMesh()
    {
        var options = VifMeshOptions.Read(MadeUpModel(), "made-up.vif")!;
        Assert.That(options.Options[0].Name, Is.Null);
        Assert.That(options.Describe(options.Options[0]), Is.EqualTo("adds mesh 3"));
        Assert.That(options.Describe(options.Options[1]), Is.EqualTo("adds mesh 4, takes away mesh 1"));
        Assert.That(options.DescribeMeshes(Meshes(0, 1, 2)), Is.EqualTo("meshes 0, 1 and 2"));
        Assert.That(options.MeshName(3), Is.EqualTo("mesh 3"));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The game's models (Test_files/TMAN2.LMP and TMAN1.LMP)
    // ─────────────────────────────────────────────────────────────────────────

    private static byte[]? ModelFrom(string archive, string model)
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", archive))) dir = dir.Parent;
        if (dir == null) return null;
        var data = File.ReadAllBytes(Path.Combine(dir.FullName, "Test_files", archive));
        var lmp = new LmpFile(EngineVersion.DarkAlliance, archive.ToLowerInvariant(), data, 0, data.Length);
        lmp.ReadDirectory();
        var entry = lmp.FindFile(model);
        return entry == null ? null : data.AsSpan(entry.StartOffset, entry.Length).ToArray();
    }

    [Test]
    public void TheBarPatronHasATankardHatsAndHair()
    {
        var vif = ModelFrom("TMAN2.LMP", "barpatron.vif");
        if (vif == null) Assert.Ignore("Test_files/TMAN2.LMP was not found.");
        var options = VifMeshOptions.Read(vif!, "barpatron.vif")!;
        Assert.That(options.MeshCount, Is.EqualTo(20));
        Assert.That(options.DefaultMeshes, Is.EqualTo(Meshes(0, 1, 2)), "no tankard or hat without animMask");
        Assert.That(options.Options.Select(o => o.Bit), Is.EqualTo(Enumerable.Range(0, 17).ToArray()));
        Assert.That(options.Options[0].Name, Is.EqualTo("tankard"));
        Assert.That(options.Options[14].Name, Is.EqualTo("wide-brimmed hat"));
        Assert.That(options.Options[14].Value, Is.EqualTo(16384u));
        Assert.That(options.Options[3].Name, Is.EqualTo("beard (set 1)"));

        // what Pete saw in the game
        Assert.That(options.MeshesFor(16385), Is.EqualTo(Meshes(0, 2, 16, 19)));
        Assert.That(options.DescribeMeshes(options.MeshesFor(16385)),
            Is.EqualTo("the body, the back of the head, the wide-brimmed hat and the tankard"));
        Assert.That(options.MeshesFor(1 + 8 + 16384), Is.EqualTo(Meshes(0, 2, 5, 16, 19)));
        Assert.That(options.MeshesFor(8192 + 16384), Is.EqualTo(Meshes(0, 2, 16)), "a later hat takes the earlier one off");
        Assert.That(options.MeshesFor(2 + 4), Is.EqualTo(Meshes(0, 4)), "long hair takes short hair's place");
        Assert.That(options.UnknownBits(1u << 20), Is.EqualTo(1u << 20));
    }

    [Test]
    public void TheTownsmanHasTwoMoreBodies()
    {
        var vif = ModelFrom("TMAN1.LMP", "man1.vif");
        if (vif == null) Assert.Ignore("Test_files/TMAN1.LMP was not found.");
        var options = VifMeshOptions.Read(vif!, "man1.vif")!;
        Assert.That(options.MeshCount, Is.EqualTo(25));
        Assert.That(options.Options.Select(o => o.Name).Take(3), Is.EqualTo(new[] { "second body", "third body", "short hair (set 1)" }));
        Assert.That(options.Options[15].Name, Is.EqualTo("wide-brimmed hat"));
        Assert.That(options.MeshesFor(1), Is.EqualTo(Meshes(19, 20, 21)));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The property (LevelObjects)
    // ─────────────────────────────────────────────────────────────────────────

    [Test]
    public void AnimMaskIsReadAsTheGameReadsIt()
    {
        Assert.That(LevelObjects.AnimMaskValue(new[] { "lump=tman2.lmp", "animMask=16385" }), Is.EqualTo(16385u));
        Assert.That(LevelObjects.AnimMaskValue(new[] { "lump=tman2.lmp" }), Is.Null);
        Assert.That(LevelObjects.AnimMaskValue(new[] { "animMask=1", "animMask=2" }), Is.EqualTo(1u), "the first counts");
        Assert.That(LevelObjects.AnimMaskValue(new[] { "animMask=-1" }), Is.EqualTo(uint.MaxValue));
        Assert.That(LevelObjects.AnimMaskValue(new[] { "animMask=12abc" }), Is.EqualTo(12u));
        Assert.That(LevelObjects.AnimMaskValue(new[] { "animmask=5" }), Is.Null, "the name is matched exactly");
    }

    [Test]
    public void AnimMaskTheGameWouldNotReadIsNamed()
    {
        Assert.That(LevelObjects.AnimMaskUnread(new[] { "animMask=16385" }), Is.Empty);
        Assert.That(LevelObjects.AnimMaskUnread(new[] { "animMask=1", "animMask=2" }), Has.Some.Contains("Only the first"));
        Assert.That(LevelObjects.AnimMaskUnread(new[] { "animmask=1" }), Has.Some.Contains("exactly"));
        Assert.That(LevelObjects.AnimMaskUnread(new[] { "animMask=hat" }), Has.Some.Contains("no number"));
    }

    [Test]
    public void AModelPropCarriesItsAnimMask()
    {
        var with = LevelObjects.ModelPropProperties("tman2.lmp", "barpatron.vif", "bp_costume3.tex", "bp_drinking1.anm", false, 16385);
        Assert.That(with[^1], Is.EqualTo("animMask=16385"));
        var without = LevelObjects.ModelPropProperties("tman2.lmp", "barpatron.vif", "bp_costume3.tex", "bp_drinking1.anm", false);
        Assert.That(without.Any(p => p.StartsWith("animMask", StringComparison.Ordinal)), Is.False);
    }
}
