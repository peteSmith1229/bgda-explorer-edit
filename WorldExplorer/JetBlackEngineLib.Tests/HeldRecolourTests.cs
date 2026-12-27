using JetBlackEngineLib.Data.Appearance;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Equipment;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// Recolouring held equipment by part, in its 16 colours. Test_files/EQUIPMNT.LMP may be the game's own file or one with other
/// models: what is true of every model is checked on all it has. Skipped when it is not there.
/// </summary>
[TestFixture]
public class HeldRecolourTests
{
    private LmpFile? _equipment;

    [OneTimeSetUp]
    public void FindEquipment()
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "Test_files", "EQUIPMNT.LMP");
            if (!File.Exists(path)) continue;
            var bytes = File.ReadAllBytes(path);
            _equipment = new LmpFile(EngineVersion.DarkAlliance, "EQUIPMNT.LMP", bytes, 0, bytes.Length);
            _equipment.ReadDirectory();
            return;
        }
    }

    private LmpFile Equipment()
    {
        if (_equipment == null) Assert.Ignore("Test_files/EQUIPMNT.LMP was not found above the test directory.");
        return _equipment!;
    }

    private AppearanceEditor Open(string model, out byte[] tex)
    {
        tex = Equipment().GetEntryBytes(HeldTexture.NameFor(model, Equipment().HasEntry)!);
        return new AppearanceEditor(Equipment().GetEntryBytes(model), tex);
    }

    private List<string> Models() => Equipment().Directory.Keys.Where(n => n.EndsWith(".vif", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();

    private static AreaChange Painted(AreaGradient original, byte r, byte g, byte b) => new AreaEdit(original).With(original.Around((r, g, b))).ToChange();

    [Test]
    public void EveryModelHasPartsThatCoverIt()
    {
        foreach (var name in Models())
        {
            var editor = Open(name, out _);
            Assert.That(editor.Colours, Is.EqualTo(16), name);
            Assert.That(editor.Areas.Areas, Is.Not.Empty, name);
            Assert.That(editor.Areas.Areas.Sum(a => a.Texels), Is.EqualTo(editor.Areas.AreaOf.Count(a => a >= 0)), name);
            Assert.That(editor.Areas.Areas.Any(a => a.IsSkin || a.IsHair), Is.False, $"{name}: a thing has no head");
        }
    }

    [Test]
    public void NothingChangedGivesTheSameBytes()
    {
        var editor = Open("long_sword1.vif", out var tex);
        Assert.That(editor.Apply(new Dictionary<int, AreaChange>()).Texture, Is.EqualTo(tex));
    }

    [Test]
    public void APartTakesItsNewColourAndTheOthersHardlyMove()
    {
        var far = new List<double>();
        var moved = new List<double>();
        foreach (var name in Models())
        {
            var editor = Open(name, out var tex);
            var before = new HeldTexture(tex);
            var (oldPalette, oldPixels) = (before.Palette, before.GetIndices());
            for (var part = 0; part < editor.Areas.Areas.Count; part++)
            {
                if (editor.Areas.Areas[part].Share < 0.05) continue;
                var (made, report) = editor.Apply(new Dictionary<int, AreaChange> { [part] = Painted(editor.GradientOf(part), 30, 60, 160) });
                Assert.That(made.Length, Is.EqualTo(tex.Length), name);
                var after = new HeldTexture(made);
                var (palette, pixels) = (after.Palette, after.GetIndices());
                Assert.That(made[..before.PaletteOffset], Is.EqualTo(tex[..before.PaletteOffset]), $"{name}: the header stays");

                double r = 0, g = 0, b = 0, shift = 0;
                int changed = 0, kept = 0, most = 0;
                for (var i = 0; i < pixels.Length; i++)
                {
                    var (o, n) = (4 * oldPixels[i], 4 * pixels[i]);
                    if (editor.Areas.AreaOf[i] == part)
                    {
                        r += palette[n];
                        g += palette[n + 1];
                        b += palette[n + 2];
                        changed++;
                    }
                    else if (editor.Areas.AreaOf[i] >= 0)
                    {
                        var step = Enumerable.Range(0, 3).Max(k => Math.Abs(palette[n + k] - oldPalette[o + k]));
                        most = Math.Max(most, step);
                        shift += step;
                        kept++;
                    }
                }

                far.Add(new[] { r / changed - 30, g / changed - 60, b / changed - 160 }.Max(Math.Abs));
                if (kept > 0) moved.Add(shift / kept);
                Assert.That(most, Is.LessThanOrEqualTo(report.KeptShift), $"{name}: no further than reported");
            }
        }

        far.Sort();
        moved.Sort();
        Assert.That(far[far.Count / 2], Is.LessThan(4), "on most parts, the colour that was picked");
        Assert.That(far[far.Count * 9 / 10], Is.LessThan(12), "on nearly all, near it");
        Assert.That(moved[moved.Count / 2], Is.LessThan(2), "the rest hardly moves");
        Assert.That(moved[^1], Is.LessThan(12), "nor on the fullest texture");
    }

    [Test]
    public void AChangedBladeKeepsItsShades()
    {
        // the game's textures use all 16: the blade's new colours have to come from sharing
        var editor = Open("long_sword2.vif", out _);
        var made = new HeldTexture(editor.Apply(new Dictionary<int, AreaChange> { [0] = Painted(editor.GradientOf(0), 30, 60, 160) }).Texture);
        var pixels = made.GetIndices();
        Assert.That(Enumerable.Range(0, pixels.Length).Where(i => editor.Areas.AreaOf[i] == 0).Select(i => pixels[i]).Distinct().Count(), Is.GreaterThanOrEqualTo(3));
    }

    [Test]
    public void ALineOnePixelWideIsAPartOfItsOwn()
    {
        // a red field with a gold diagonal
        var held = new HeldTexture(Equipment().GetEntryBytes("shield1.tex"));
        var palette = new byte[64];
        for (var e = 0; e < 16; e++) (palette[4 * e], palette[4 * e + 1], palette[4 * e + 2], palette[4 * e + 3]) = e == 1 ? ((byte)200, (byte)160, (byte)60, (byte)20) : ((byte)110, (byte)20, (byte)14, (byte)10);
        var pixels = Enumerable.Range(0, held.Width * held.Height).Select(i => (byte)(i % held.Width == i / held.Width ? 1 : 0)).ToArray();
        var drawn = new AppearanceEditor(Equipment().GetEntryBytes("shield1.vif"), held.With(palette, pixels));
        var gold = drawn.Areas.AreaOf.Where((a, i) => a >= 0 && pixels[i] == 1).Distinct().ToList();
        var red = drawn.Areas.AreaOf.Where((a, i) => a >= 0 && pixels[i] == 0).Distinct().ToList();
        Assert.That(gold, Has.Count.EqualTo(1));
        Assert.That(red, Does.Not.Contain(gold[0]));
    }

    [TestCase("potionmana.tex", "potion.vif")]
    [TestCase("potiononyx.tex", "potion.vif")]
    [TestCase("potionmanalarge.tex", "potionlarge.vif")]
    [TestCase("potionmanamed.tex", "potionmed.vif")]
    [TestCase("axe1.tex", "axe1.vif")]
    [TestCase("long_sword1_2.tex", "long_sword1.vif")]
    public void ATextureGoesOnTheModelItIsFor(string texture, string model)
    {
        var names = Equipment().Directory.Keys.Append(texture).Distinct().ToList();
        (int, int)? Size(string name)
        {
            var bytes = Equipment().GetEntryBytes(name == "long_sword1_2.tex" ? "long_sword1.tex" : name);
            return (BitConverter.ToUInt16(bytes, 0), BitConverter.ToUInt16(bytes, 2));
        }

        Assert.That(AppearanceFiles.For(texture, names, Size)!.Model, Is.EqualTo(model));
    }
}
