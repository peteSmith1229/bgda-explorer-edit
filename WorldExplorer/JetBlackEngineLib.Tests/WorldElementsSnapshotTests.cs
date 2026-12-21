using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Undo of a level's elements (<see cref="WorldElementsSnapshot"/>): moves, deletions and copies go back, and the
/// level is then saved exactly as before. The last test uses the stock TAVERN.GOB in Test_files (skipped without it).
/// </summary>
[TestFixture]
public class WorldElementsSnapshotTests
{
    private static List<WorldElement> Three() => Enumerable.Range(0, 3).Select(i => new WorldElement
    {
        ElementIndex = i, SourceIndex = i, OriginalIndex = i, Position = new Vector3D(i, 0, 0), CosAlpha = 1,
    }).ToList();

    [Test]
    public void ADeletedElementComesBack()
    {
        var elements = Three();
        var second = elements[1];
        var before = WorldElementsSnapshot.Capture(elements);

        second.IsDeleted = true;
        Assert.That(before.Restore(elements), Is.True, "the explorer's list has to be made again");
        Assert.That(second.IsDeleted, Is.False);
        Assert.That(ReferenceEquals(elements[1], second), Is.True, "the same element, not a copy");
    }

    [Test]
    public void RedoDeletesItAgain()
    {
        var elements = Three();
        var before = WorldElementsSnapshot.Capture(elements);
        elements[1].IsDeleted = true;
        var after = WorldElementsSnapshot.Capture(elements);

        before.Restore(elements);
        Assert.That(after.Restore(elements), Is.True);
        Assert.That(elements.Select(e => e.IsDeleted), Is.EqualTo(new[] { false, true, false }));
    }

    [Test]
    public void ACopyAddedAtTheEndGoes()
    {
        var elements = Three();
        var before = WorldElementsSnapshot.Capture(elements);
        var copy = elements[0].Clone();
        copy.ElementIndex = 3;
        elements.Add(copy);

        Assert.That(before.Restore(elements), Is.True);
        Assert.That(elements.Count, Is.EqualTo(3));
        Assert.That(elements.Contains(copy), Is.False);
    }

    [Test]
    public void ACopyInADeletedElementsSlotGivesItBack()
    {
        var elements = Three();
        var second = elements[1];
        var start = WorldElementsSnapshot.Capture(elements);
        second.IsDeleted = true;
        var deleted = WorldElementsSnapshot.Capture(elements);
        var copy = elements[0].Clone();
        copy.ElementIndex = copy.OriginalIndex = 1;
        elements[1] = copy;

        Assert.That(deleted.Restore(elements), Is.True);
        Assert.That(ReferenceEquals(elements[1], second), Is.True);
        Assert.That(second.IsDeleted, Is.True);
        Assert.That(start.Restore(elements), Is.True);
        Assert.That(second.IsDeleted, Is.False);
        Assert.That(second.OriginalIndex, Is.EqualTo(1));
    }

    [Test]
    public void AMoveGoesBackWithoutChangingWhichElementsThereAre()
    {
        var elements = Three();
        var before = WorldElementsSnapshot.Capture(elements);
        elements[2].Position = new Vector3D(50, 60, 70);
        elements[2].UsesRotFlags = true;
        elements[2].XyzRotFlags = 4;

        Assert.That(before.Restore(elements), Is.False);
        Assert.That(elements[2].Position.X, Is.EqualTo(2));
        Assert.That(elements[2].UsesRotFlags, Is.False);
        Assert.That(elements[2].XyzRotFlags, Is.EqualTo(0));
    }

    [Test]
    public void TheLevelIsSavedAsBeforeOnceEverythingIsUndone()
    {
        var world = BgdaWorldCollisionTests.World(BgdaWorldCollisionTests.TestFiles(), "TAVERN.GOB");
        var elements = BgdaWorldCollisionTests.Elements(world);
        var untouched = BgdaWorldCollisionTests.Save(world, elements, false, out _);
        var start = WorldElementsSnapshot.Capture(elements);

        var gone = elements.First(e => !e.IsDeleted);
        gone.IsDeleted = true;
        var copy = elements.Last(e => !e.IsDeleted).Clone();
        copy.Position += new Vector3D(2, 2, 0);
        copy.ElementIndex = elements.Count;
        elements.Add(copy);
        var edited = BgdaWorldCollisionTests.Save(world, elements, true, out _);
        Assert.That(edited.SequenceEqual(untouched), Is.False);

        Assert.That(start.Restore(elements), Is.True);
        var undone = BgdaWorldCollisionTests.Save(world, elements, false, out _);
        Assert.That(undone.SequenceEqual(untouched), Is.True);
    }
}
