using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// An element showing another copy's texture (<see cref="BgdaWorldTextures"/>), on the stock CELLAR1.GOB in
/// Test_files (skipped when it is not there). That copies of a model have textures of one size was checked
/// against CELLAR1.TEX and SMLCAVE4.TEX separately; the .tex files are not needed here.
/// </summary>
[TestFixture]
public class BgdaWorldTexturesTests
{
    private byte[] _world = Array.Empty<byte>();

    [OneTimeSetUp]
    public void ReadCellar() =>
        _world = BgdaWorldCollisionTests.World(BgdaWorldCollisionTests.TestFiles(), "CELLAR1.GOB");

    private List<WorldElement> Elements() => BgdaWorldCollisionTests.Elements(_world);

    private int Field(byte[] world, int element, int at) =>
        BitConverter.ToInt32(world, BitConverter.ToInt32(world, 0x24) + element * 0x38 + at);

    [Test]
    public void Donors_AreOtherCopiesInTheSameTextureCell()
    {
        var elements = Elements();
        var withDonors = 0;
        foreach (var element in elements)
        {
            var donors = BgdaWorldTextures.Donors(elements, element);
            if (donors.Count > 0) withDonors++;
            foreach (var donor in donors)
            {
                Assert.That(donor.DataInfo!.VifDataOffset, Is.EqualTo(element.DataInfo!.VifDataOffset));
                Assert.That((donor.DataInfo.TextureMod, donor.DataInfo.TextureDiv),
                    Is.EqualTo((element.DataInfo.TextureMod, element.DataInfo.TextureDiv)));
                Assert.That(donor.DataInfo.TextureNumber != element.DataInfo.TextureNumber, Is.True);
                Assert.That(donor.IsDeleted, Is.False);
            }

            // One donor for each different texture, nearest first.
            Assert.That(donors.Select(d => d.DataInfo!.TextureNumber).Distinct().Count(), Is.EqualTo(donors.Count));
            var distances = donors.Select(d => BgdaWorldTextures.Distance(element, d)).ToList();
            Assert.That(distances, Is.EqualTo(distances.OrderBy(d => d).ToList()));
        }

        // Counted separately in Python from the stock level: 320 of its 1,274 elements have a donor.
        Assert.That(withDonors, Is.EqualTo(320));
    }

    [Test]
    public void Borrow_ChangesOnlyTheTextureNumberInTheSavedLevel()
    {
        var elements = Elements();
        var element = elements.First(e => BgdaWorldTextures.Donors(elements, e).Count > 1);
        var donor = BgdaWorldTextures.Donors(elements, element)[0];
        var own = element.DataInfo!.TextureNumber;

        Assert.That(BgdaWorldTextures.Borrow(element, donor), Is.True);
        Assert.That(BgdaWorldTextures.HasBorrowed(element), Is.True);
        Assert.That(element.DataInfo!.TextureNumber, Is.EqualTo(donor.DataInfo!.TextureNumber));
        Assert.That(ReferenceEquals(element.DataInfo, donor.DataInfo), Is.False, "copies share a DataInfo");

        var saved = BgdaWorldCollisionTests.Save(_world, elements, false, out var report);
        Assert.That(report.Changed, Is.False, "a texture is not layout");
        Assert.That(saved.Length, Is.EqualTo(_world.Length));
        var differing = Enumerable.Range(0, saved.Length).Where(i => saved[i] != _world[i]).ToList();
        var at = BitConverter.ToInt32(_world, 0x24) + element.ElementIndex * 0x38 + 0x24;
        Assert.That(differing.All(i => i >= at && i < at + 4), Is.True);
        Assert.That(differing.Count, Is.GreaterThan(0));
        Assert.That(Field(saved, element.ElementIndex, 0x24), Is.EqualTo(donor.DataInfo.TextureNumber));
        Assert.That(Field(saved, donor.ElementIndex, 0x24), Is.EqualTo(donor.DataInfo.TextureNumber));

        // The donor that lent is no longer offered; the others still are.
        Assert.That(BgdaWorldTextures.Donors(elements, element).Any(d => ReferenceEquals(d, donor)), Is.False);

        // Giving it back saves the stock level again, byte for byte.
        Assert.That(BgdaWorldTextures.GiveBack(element), Is.True);
        Assert.That(BgdaWorldTextures.HasBorrowed(element), Is.False);
        Assert.That(element.DataInfo!.TextureNumber, Is.EqualTo(own));
        Assert.That(BgdaWorldCollisionTests.Save(_world, elements, false, out _).AsSpan().SequenceEqual(_world),
            Is.True);
    }

    [Test]
    public void Borrow_Twice_StillRemembersItsOwn()
    {
        var elements = Elements();
        var element = elements.First(e => BgdaWorldTextures.Donors(elements, e).Count > 1);
        var own = element.DataInfo!;
        var donors = BgdaWorldTextures.Donors(elements, element);

        BgdaWorldTextures.Borrow(element, donors[0]);
        BgdaWorldTextures.Borrow(element, donors[1]);
        Assert.That(element.DataInfo!.TextureNumber, Is.EqualTo(donors[1].DataInfo!.TextureNumber));
        Assert.That(ReferenceEquals(element.OwnDataInfo, own), Is.True);

        BgdaWorldTextures.GiveBack(element);
        Assert.That(ReferenceEquals(element.DataInfo, own), Is.True);
        Assert.That(BgdaWorldTextures.GiveBack(element), Is.False);
    }

    [Test]
    public void Borrow_RefusesAnotherModelOrAnotherCell()
    {
        var elements = Elements();
        var element = elements.First(e => !e.IsDeleted);
        var otherModel = elements.First(e => !e.IsDeleted &&
                                             e.DataInfo!.VifDataOffset != element.DataInfo!.VifDataOffset);
        var otherCell = elements.FirstOrDefault(e => !e.IsDeleted &&
            e.DataInfo!.VifDataOffset == element.DataInfo!.VifDataOffset &&
            (e.DataInfo.TextureMod, e.DataInfo.TextureDiv) != (element.DataInfo.TextureMod, element.DataInfo.TextureDiv));
        var before = element.DataInfo;

        Assert.That(BgdaWorldTextures.Borrow(element, otherModel), Is.False);
        Assert.That(BgdaWorldTextures.Borrow(element, element), Is.False);
        if (otherCell != null) Assert.That(BgdaWorldTextures.Borrow(element, otherCell), Is.False);
        Assert.That(ReferenceEquals(element.DataInfo, before), Is.True);
        Assert.That(BgdaWorldTextures.HasBorrowed(element), Is.False);
    }

    [Test]
    public void CopyOfAnElementThatBorrowed_ShowsTheBorrowedTexture_InTheSavedLevel()
    {
        var elements = Elements();
        var element = elements.First(e => BgdaWorldTextures.Donors(elements, e).Count > 0);
        var donor = BgdaWorldTextures.Donors(elements, element)[0];
        BgdaWorldTextures.Borrow(element, donor);
        var copy = element.Clone();
        copy.ElementIndex = elements.Count;
        elements.Add(copy);

        var saved = BgdaWorldCollisionTests.Save(_world, elements, true, out _);

        Assert.That(Field(saved, element.ElementIndex, 0x24), Is.EqualTo(donor.DataInfo!.TextureNumber));
        Assert.That(Field(saved, elements.Count - 1, 0x24), Is.EqualTo(donor.DataInfo.TextureNumber));
        // The cell is the element's own, as before.
        Assert.That(BitConverter.ToInt16(saved, BitConverter.ToInt32(saved, 0x24) + element.ElementIndex * 0x38 + 0x28),
            Is.EqualTo(BitConverter.ToInt16(_world, BitConverter.ToInt32(_world, 0x24) + element.ElementIndex * 0x38 + 0x28)));
    }
}
