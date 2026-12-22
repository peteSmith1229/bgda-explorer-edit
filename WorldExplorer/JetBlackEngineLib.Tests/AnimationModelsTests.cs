using JetBlackEngineLib.Data.Animation;
using System.Linq;
using Candidate = JetBlackEngineLib.Data.Animation.AnimationModels.Candidate;

namespace JetBlackEngineLib.Tests;

/// <summary>Which model an animation is shown on, with the names and sizes the game's archives have.</summary>
[TestFixture]
public class AnimationModelsTests
{
    [Test]
    public void TheCharacterNotItsHairOrItsDistantModel()
    {
        // bartley.lmp: the shopkeeper's body, belt and hair, and the model drawn from far away
        var models = new[]
        {
            new Candidate("belt.vif", 12, 14784), new Candidate("hair1.vif", 20, 4976), new Candidate("hair2.vif", 20, 2896),
            new Candidate("lowkeeper.vif", 58, 51216), new Candidate("shopkeep1.vif", 58, 288704)
        };
        Assert.That(AnimationModels.Pick("bart01.anm", 60, models), Is.EqualTo("shopkeep1.vif"));
        Assert.That(AnimationModels.Pick("idle1.anm", 60, models), Is.EqualTo("shopkeep1.vif"));
    }

    [Test]
    public void ANameThatBeginsAlikeWins()
    {
        var models = new[] { new Candidate("rat_ambient_brown.vif", 20, 4848), new Candidate("cat.vif", 21, 90000) };
        Assert.That(AnimationModels.Pick("rat_ambient_run.anm", 21, models), Is.EqualTo("rat_ambient_brown.vif"));
    }

    [Test]
    public void AModelWithMoreBonesThanTheAnimationIsNotUsed()
    {
        var models = new[] { new Candidate("giant.vif", 64, 300000), new Candidate("boy.vif", 53, 1000) };
        Assert.That(AnimationModels.Pick("walk.anm", 53, models), Is.EqualTo("boy.vif"));
        Assert.That(AnimationModels.Pick("walk.anm", 64, models), Is.EqualTo("giant.vif"));
        Assert.That(AnimationModels.Pick("walk.anm", 20, models), Is.Null);
    }

    [Test]
    public void AModelWithNoBonesCantBePosed()
    {
        Assert.That(AnimationModels.Pick("book.anm", 2, new[] { new Candidate("book.vif", 0, 5328) }), Is.Null);
        Assert.That(AnimationModels.Pick("book.anm", 2, new Candidate[0]), Is.Null);
    }

    [Test]
    public void ADistantModelIsUsedWhenItIsTheOnlyOne()
    {
        Assert.That(AnimationModels.Pick("walk.anm", 64, new[] { new Candidate("lowgarik.vif", 60, 43840) }), Is.EqualTo("lowgarik.vif"));
    }

    [Test]
    public void TheLikeliestAreTriedFirst()
    {
        var order = AnimationModels.Likeliest("bartender_talk.anm", new[] { ("lowbartender.vif", 40192), ("mug.vif", 900), ("bartender.vif", 276864) }).ToList();
        Assert.That(order, Is.EqualTo(new[] { "bartender.vif", "mug.vif", "lowbartender.vif" }));
    }
}
