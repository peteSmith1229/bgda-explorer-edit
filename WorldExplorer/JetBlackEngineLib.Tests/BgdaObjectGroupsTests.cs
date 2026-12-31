using JetBlackEngineLib.Data.World;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// The groups Add Object… lists the object classes in (BgdaObjectGroups) and how the game's levels use each class
/// (BgdaObjectUsage, generated from the stock disc's level GOBs).
/// </summary>
[TestFixture]
public class BgdaObjectGroupsTests
{
    [Test]
    public void EveryClassHasAGroupAndALine()
    {
        foreach (var c in BgdaObjectClasses.All.Concat(BgdaAddedClasses.All))
        {
            var line = BgdaObjectGroups.Description(c.Name);
            Assert.That(line, Is.Not.Empty, c.Name);
            Assert.That(line, Does.EndWith("."), c.Name);
        }

        foreach (var group in BgdaObjectGroups.All)
        {
            Assert.That(BgdaObjectClasses.All.Any(c => BgdaObjectGroups.Of(c.Name) == group), Is.True, BgdaObjectGroups.Name(group));
            Assert.That(BgdaObjectGroups.Name(group), Is.Not.Empty);
            Assert.That(BgdaObjectGroups.Summary(group), Does.EndWith("."));
        }

        Assert.That(BgdaObjectGroups.All.Select(BgdaObjectGroups.Name).Distinct().Count(), Is.EqualTo(BgdaObjectGroups.All.Count));
        Assert.That(BgdaObjectGroups.Description("NoSuchClass"), Is.Empty);
    }

    [Test]
    public void ContainersAreChestsBarrelsCratesPotsJarsAndUrns()
    {
        var containers = BgdaObjectClasses.All.Where(c => BgdaObjectGroups.Of(c.Name) == BgdaObjectGroup.Containers)
            .Select(c => c.Name).ToHashSet();
        foreach (var name in new[]
                 {
                     "Chest", "Chest2", "Chest3", "OnyxChest", "IceChestLarge", "Barrel", "SnowBarrel", "IceBarrel", "OnyxBarrel",
                     "HRBarrel", "PowderKeg", "Crate", "SnowCrate", "IceCrate", "OnyxCrateLarge", "HRCratea", "PotA1", "OnyxPotD",
                     "Stonejar", "UrnGold", "Basket", "WeaponRack"
                 })
        {
            Assert.That(containers, Does.Contain(name));
        }

        // every 116-byte object with a model of its own is one of the game's breakable containers
        foreach (var c in BgdaObjectClasses.All.Where(c => c.Size == 116 && c.Archive != null))
            Assert.That(BgdaObjectGroups.Of(c.Name), Is.EqualTo(BgdaObjectGroup.Containers), c.Name);
        // the metal crates are PushPhysicsProps (vtable 0x00306300), pushed rather than smashed
        Assert.That(BgdaObjectGroups.Of("MetalCrateLrg"), Is.EqualTo(BgdaObjectGroup.DoorsAndSwitches));
    }

    [Test]
    public void KindsFollowTheFactory()
    {
        var bosses = BgdaObjectClasses.All.Where(c => BgdaObjectGroups.Of(c.Name) == BgdaObjectGroup.Bosses).Select(c => c.Name);
        Assert.That(bosses, Is.EquivalentTo(new[] { "Beholder", "Dragon", "Eldrith", "Karne", "Lilivarra", "Sessth" }));
        foreach (var c in BgdaObjectClasses.All)
        {
            var group = BgdaObjectGroups.Of(c.Name);
            switch (c.Kind)
            {
                case BgdaObjectKind.Monster:
                    Assert.That(group is BgdaObjectGroup.Monsters or BgdaObjectGroup.Bosses, Is.True, c.Name);
                    break;
                case BgdaObjectKind.Npc:
                    Assert.That(group, Is.EqualTo(BgdaObjectGroup.Characters), c.Name);
                    break;
                case BgdaObjectKind.Ambient:
                    Assert.That(group, Is.EqualTo(BgdaObjectGroup.Animals), c.Name);
                    break;
                case BgdaObjectKind.Light:
                    Assert.That(group, Is.EqualTo(BgdaObjectGroup.LightsAndFire), c.Name);
                    break;
                case BgdaObjectKind.PlayerStart:
                    Assert.That(group, Is.EqualTo(BgdaObjectGroup.LevelLogic), c.Name);
                    break;
                default:
                    Assert.That(group is BgdaObjectGroup.Characters or BgdaObjectGroup.Monsters or BgdaObjectGroup.Bosses
                        or BgdaObjectGroup.Animals, Is.False, c.Name);
                    break;
            }
        }
    }

    [Test]
    public void TheLevelsUse()
    {
        Assert.That(BgdaObjectUsage.LevelCount, Is.EqualTo(49));
        foreach (var name in BgdaObjectUsage.ByClass.Keys)
            Assert.That(BgdaObjectClasses.Find(name) ?? BgdaAddedClasses.Find(name), Is.Not.Null, name);
        Assert.That(BgdaObjectUsage.ByClass.Count, Is.EqualTo(164), "163 of the game's classes, and spittingFish");

        var chest = BgdaObjectUsage.ByClass["Chest"];
        Assert.That(chest.Objects, Is.EqualTo(114));
        Assert.That(chest.Levels, Has.Count.EqualTo(18));
        Assert.That(chest.Levels[0], Is.EqualTo("GAUNTLET"), "the most first");
        Assert.That(chest.Properties.Take(4), Is.EqualTo(new[] { "gold=1", "potions=3", "item=leshealingpotion", "random=1" }));
        Assert.That(BgdaObjectUsage.ByClass["charAmbient_Light"].Levels, Has.Count.EqualTo(49), "every level has one");
        Assert.That(BgdaObjectUsage.ByClass["Player1"].Levels, Has.Count.EqualTo(48));
        Assert.That(BgdaObjectUsage.ByClass.ContainsKey("Cat"), Is.False);

        var fish = BgdaObjectUsage.ByClass[LevelObjects.FishClass];
        Assert.That(fish.Objects, Is.EqualTo(8));
        Assert.That(fish.Levels, Is.EquivalentTo(new[] { "CUTTOWN", "TOWN" }));

        // every class no level uses says so in its line, and every class one uses doesn't
        foreach (var c in BgdaObjectClasses.All.Concat(BgdaAddedClasses.All))
        {
            var says = BgdaObjectGroups.Description(c.Name).Contains("No level uses it.");
            Assert.That(says, Is.EqualTo(!BgdaObjectUsage.ByClass.ContainsKey(c.Name)), c.Name);
        }
    }

    [Test]
    public void TheUsageSentence()
    {
        Assert.That(BgdaObjectGroups.UsageText("Chest"), Is.EqualTo(
            "The game's levels have 114, in 18 levels (GAUNTLET, SEWER1, THIEVES1 and 15 more). Their properties: gold=1, potions=3, " +
            "item=leshealingpotion, random=1, action=!*triggerParam5, bomb=1."));
        Assert.That(BgdaObjectGroups.UsageText("Beholder"), Does.StartWith("The game's levels have one (BTHRONE). Their properties: callName=Xantam"));
        Assert.That(BgdaObjectGroups.UsageText("Bulette"), Is.EqualTo("The game's levels have 33, in one level (BOG1). Their properties: type=1."));
        Assert.That(BgdaObjectGroups.UsageText("Cat"), Is.EqualTo("None of the game's levels has one."));
    }
}
