using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.World;
using System;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>The automap's .tex (<see cref="BgdaAutomapTex"/>), on every stock GOB in Test_files.</summary>
[TestFixture]
public class BgdaAutomapTexTests
{
    [Test]
    public void EveryStockMap_ComesBackByteForByte()
    {
        int plain = 0, big = 0;
        foreach (var path in Directory.GetFiles(BgdaWorldCollisionTests.TestFiles(), "*.GOB"))
        {
            var gob = new GobFile(EngineVersion.DarkAlliance, path);
            foreach (var lmp in gob.Directory.Values)
            {
                lmp.ReadDirectory();
                foreach (var name in lmp.Directory.Keys.Where(n => n.EndsWith(".world", StringComparison.OrdinalIgnoreCase)))
                {
                    var world = lmp.GetEntryBytes(name)!;
                    var at = BitConverter.ToInt32(world, 0x6C);
                    if (at == 0) continue;
                    var stock = world.AsSpan(at, BgdaAutomapTex.LengthAt(world, at)).ToArray();
                    var (index, width, height, palette) = BgdaAutomapTex.Decode(world, at);
                    var ours = BgdaAutomapTex.For(BgdaAutomapTex.Encode(index, width, height, palette), at);
                    Assert.That(ours, Is.EqualTo(stock), $"{Path.GetFileName(path)}: {width} x {height}");
                    if (index.Length > 0x40000) big++;
                    else plain++;
                }
            }
        }

        if (plain + big == 0) Assert.Ignore("No level with a map in Test_files.");
        TestContext.WriteLine($"{plain} small maps and {big} big ones");
    }

    [Test]
    public void AMapTooBigForTheGame_IsRefused() =>
        Assert.That(() => BgdaAutomapTex.Encode(new byte[1100 * 10], 1100, 10, Enumerable.Repeat(new byte[4], 16).ToArray()), Throws.ArgumentException);
}
