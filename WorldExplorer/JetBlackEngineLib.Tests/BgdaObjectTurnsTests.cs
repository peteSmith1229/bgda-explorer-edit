using JetBlackEngineLib.Data.World;
using NUnit.Framework;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>Which way round an object's model is drawn, against what each class's own draw routine does in the game (turnrule.py).</summary>
public class BgdaObjectTurnsTests
{
    [TestCase("Karne", 0, 90)]
    [TestCase("Karne", 22.5, 112.5)]
    [TestCase("UserParamProp", 90, 180)]
    [TestCase("Barrel", 270, 360)]
    [TestCase("Chest", 22.5, 112.5)]
    [TestCase("BTube", 22.5, 112.5)]
    [TestCase("Watcher", 22.5, 112.5)]
    [TestCase("RollDoor", 22.5, 202.5)]
    [TestCase("Lever", 22.5, 22.5)]
    [TestCase("SaveCrystal", 67.5, 67.5)]
    [TestCase("CemetaryWall", 22.5, 22.5)]
    [TestCase("Orb", 22.5, 90)]
    [TestCase("CryptPall", 67.5, 90)]
    public void AModel_IsTurnedAsTheGameTurnsIt(string name, double facing, double drawn) =>
        Assert.That(BgdaObjectTurns.Drawn(name, facing), Is.EqualTo(drawn));

    [Test]
    public void MostModels_AreAQuarterTurnFurtherRoundThanTheyFace()
    {
        var quarter = BgdaObjectModels.ByClass.Keys.Count(n => BgdaObjectTurns.Drawn(n, 22.5) == 112.5);
        var asTheyFace = BgdaObjectModels.ByClass.Keys.Count(n => BgdaObjectTurns.Drawn(n, 22.5) == 22.5);

        // 112 of the game's, and the small brown rat, which faces wherever it likes; 17 as they face, and the two metal crates
        Assert.That(quarter, Is.EqualTo(113));
        Assert.That(asTheyFace, Is.EqualTo(19));
        Assert.That(BgdaObjectModels.ByClass, Has.Count.EqualTo(quarter + asTheyFace + 3), "and the roll door, the orb and the palls");
    }

    [Test]
    public void AnObjectAddedWithAFacing_KeepsIt_HoweverItIsDrawn()
    {
        for (var step = 0; step < 16; step++)
        {
            var facing = step * LevelObjects.FacingStep;
            var added = LevelObjects.Create("Barrel", 1, 2, 3, facing, new string[0]);
            Assert.That(added.I6, Is.EqualTo(unchecked((short)(step << 12))));
            Assert.That(LevelObjects.FacingOf(added.I6), Is.EqualTo(facing));
        }
    }
}
