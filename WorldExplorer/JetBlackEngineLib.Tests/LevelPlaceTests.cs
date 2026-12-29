using JetBlackEngineLib.Data.World;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>What the Level view leaves out of its 3D scene, and what a Ctrl+click selects.</summary>
public class LevelPlaceTests
{
    [TestCase(-719.2, 3117.3, 480.0, true)]
    [TestCase(100_000, -100_000, 0, true)]
    [TestCase(1.0314026E+22, 0, 0, false)]
    [TestCase(0, -100_001, 0, false)]
    [TestCase(0, 0, double.NaN, false)]
    [TestCase(double.PositiveInfinity, 0, 0, false)]
    public void IsPlace_TellsAPositionFromADamagedOne(double x, double y, double z, bool place) =>
        Assert.That(LevelObjects.IsPlace(x, y, z), Is.EqualTo(place));

    [Test]
    public void ADamagedPosition_IsSavedAsItIs()
    {
        var damaged = BitConverter.Int32BitsToSingle(0x640BC7F7);
        var objects = new[] { new ObjectData("Trigger", 0, new[] { damaged, -0f, 0 }, new List<string> { "w=-337", "t=disable_sewer_bugbea&?A" }) };
        var bytes = ObEncoder.Encode(objects, 0);
        var read = ObDecoder.Decode(bytes, 0, bytes.Length).Single();
        Assert.That(BitConverter.SingleToInt32Bits(read.Floats[0]), Is.EqualTo(0x640BC7F7));
        Assert.That(BitConverter.SingleToInt32Bits(read.Floats[1]), Is.EqualTo(int.MinValue));
        Assert.That(read.Properties, Is.EqualTo(objects[0].Properties));
    }

    private static readonly (bool SeeThrough, bool IsObject) Trigger = (true, true), Monster = (false, true), Floor = (false, false);

    /// <summary>The names of what a number of Ctrl+clicks on one place select, one after the other.</summary>
    private static int[] Clicks(int count, params (bool, bool)[] seen)
    {
        var picked = new List<int>();
        var selected = -1;
        for (var i = 0; i < count; i++) picked.Add(selected = PickOrder.Next(seen, selected, again: i > 0));
        return picked.ToArray();
    }

    [Test]
    public void AMonsterInATriggersBox_IsPickedFirst_ThenTheBox() =>
        Assert.That(Clicks(4, Trigger, Monster), Is.EqualTo(new[] { 1, 0, 1, 0 }));

    [Test]
    public void ATriggersBox_IsPickedBeforeTheFloorBehindIt() =>
        Assert.That(Clicks(4, Trigger, Trigger, Floor), Is.EqualTo(new[] { 0, 1, 2, 0 }));

    [Test]
    public void WithNoTriggerThere_ClickingAgainKeepsTheSelection()
    {
        Assert.That(Clicks(3, Monster), Is.EqualTo(new[] { 0, 0, 0 }));
        Assert.That(Clicks(3, Floor), Is.EqualTo(new[] { 0, 0, 0 }));
        Assert.That(Clicks(2), Is.EqualTo(new[] { -1, -1 }));
    }

    [Test]
    public void ClickingElsewhere_StartsAgain_WhateverIsSelected() =>
        Assert.That(PickOrder.Next(new[] { Trigger, Monster }, selected: 1, again: false), Is.EqualTo(1));
}
