using JetBlackEngineLib.Data.World;
using System;
using System.IO;
using System.Linq;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// What the Build Area window's buttons do (<see cref="AreaBuilderModel"/>), with the stock Tavern in Test_files as
/// the game's folder and a temporary work folder.
/// </summary>
[TestFixture]
public class AreaBuilderModelTests
{
    private string _work = "";
    private AreaBuilderModel _model = new();

    [SetUp]
    public void Folders()
    {
        var game = BgdaWorldCollisionTests.TestFiles();
        if (!File.Exists(Path.Combine(game, "TAVERN.GOB")) || !File.Exists(Path.Combine(game, "TAVERN.TEX"))) Assert.Ignore("TAVERN.GOB and TAVERN.TEX are not in Test_files.");
        _work = Path.Combine(Path.GetTempPath(), "we-area-" + Guid.NewGuid().ToString("N"));
        _model = new AreaBuilderModel { GameFolder = game, WorkFolder = _work };
    }

    [TearDown]
    public void Clean()
    {
        if (_work.Length > 0 && Directory.Exists(_work)) Directory.Delete(_work, true);
    }

    private BgdaArea Built(string level) =>
        BgdaArea.Open(level, File.ReadAllBytes(Path.Combine(_work, level.ToUpperInvariant() + ".GOB")), File.ReadAllBytes(Path.Combine(_work, level.ToUpperInvariant() + ".TEX")));

    [Test]
    public void PieceNumbersAreReadAsTyped()
    {
        Assert.That(AreaBuilderModel.Pieces("10, 11 16-18;29"), Is.EqualTo(new[] { 10, 11, 16, 17, 18, 29 }));
        Assert.That(AreaBuilderModel.Pieces("5,5,5"), Is.EqualTo(new[] { 5 }));
        Assert.That(AreaBuilderModel.Pieces("", true), Is.Empty);
        Assert.That(() => AreaBuilderModel.Pieces(""), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => AreaBuilderModel.Pieces("bed"), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => AreaBuilderModel.Pieces("18-16"), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => AreaBuilderModel.Pieces("-5"), Throws.InstanceOf<AreaBuilderException>());
    }

    [Test]
    public void AnAreaIsBuiltStepByStepInTheWorkFolderAndTheGameFolderIsLeftAlone()
    {
        var game = _model.GameFolder;
        var stock = File.ReadAllBytes(Path.Combine(game, "TAVERN.GOB"));

        // a new area: the Tavern's building
        var text = _model.NewCopy("Inn2", "tavern", false);
        Assert.That(text, Does.Contain("New area inn2").And.Contain("INN2.GOB").And.Contain("folder listing"));
        Assert.That(_model.Find("inn2")!.Value.Gob, Does.StartWith(_work));
        Assert.That(_model.Find("tavern")!.Value.Gob, Does.StartWith(game));
        Assert.That(Built("inn2").World.Elements, Has.Count.EqualTo(152));
        Assert.That(() => _model.NewCopy("inn2", "tavern", false), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("already"));
        Assert.That(() => _model.NewCopy("tavern", "tavern", false), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => _model.NewCopy("inn3", "nosuch", false), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("NOSUCH.GOB"));
        Assert.That(() => _model.NewCopy("Inn Two", "tavern", false), Throws.InstanceOf<AreaBuilderException>());

        // pieces out, pieces in
        text = _model.TakeOut("inn2", "52, 121, 122, 54", true);
        Assert.That(text, Does.Contain("4 pieces").And.Contain("INN2.GOB.bak"));
        Assert.That(Built("inn2").World.Elements, Has.Count.EqualTo(148));
        text = _model.SetDown("inn2", "tavern", "52,121,122,54", "60", "-150", "", 1, BgdaPieceCollision.Shape, true);
        Assert.That(text, Does.Contain("as pieces 148 to 151").And.Contain("collision cells stop a hero"));
        Assert.That(text, Does.Not.Contain("colours ×"), "the Tavern's own pieces need no tint in a copy of the Tavern");
        Assert.That(text, Does.Not.Contain("INN2.GOB.bak"), "the file as it first was is kept once");
        Assert.That(Built("inn2").World.Elements, Has.Count.EqualTo(152));
        Assert.That(() => _model.SetDown("inn2", "tavern", "999", "0", "0", "", 0, BgdaPieceCollision.None, false), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("no piece 999"));
        Assert.That(() => _model.SetDown("inn2", "tavern", "52", "left", "0", "", 0, BgdaPieceCollision.None, false), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("isn't a number"));

        // a hole
        text = _model.CutHole("inn2", "-190", "-160", "-100", "-60", "-1", "1", "", true);
        Assert.That(text, Does.Contain("31 triangles switched off in 3 pieces").And.Contain("573 collision cells"));
        Assert.That(_model.CutHole("inn2", "5000", "5000", "5010", "5010", "-1", "1", "", true), Does.Contain("nothing was cut"));

        // the way to the Tavern and back: the Tavern is changed as a copy in the work folder
        var here = new AreaBuilderDoorFields { TriggerX = "0", TriggerY = "20", ArriveX = "0", ArriveY = "70", Icon = "south", PromptKey = "BackToTavern" };
        here.Prompts[0] = "Back To The Tavern";
        var there = new AreaBuilderDoorFields { TriggerX = "-162", TriggerY = "-194", ArriveX = "-150", ArriveY = "-160", Facing = "90", Icon = "up", PromptKey = "UpToRooms" };
        there.Prompts[0] = "Upstairs To The Guest Rooms";
        text = _model.Join("inn2", here, "tavern", there);
        Assert.That(text, Does.Contain("action=+tavern ").And.Contain("action=+inn2 ").And.Contain("TAVERN.GOB").And.Contain("TAVERN.TEX"));
        Assert.That(_model.Find("tavern")!.Value.Gob, Does.StartWith(_work));
        Assert.That(File.ReadAllBytes(Path.Combine(game, "TAVERN.GOB")), Is.EqualTo(stock), "the game's own file is as it was");
        var objects = BgdaAreaDoor.Objects(File.ReadAllBytes(Path.Combine(_work, "TAVERN.GOB")), "tavern");
        Assert.That(objects[^2].Properties, Does.Contain("action=+inn2"));
        Assert.That(objects[^1].I6, Is.EqualTo((short)16384));
        Assert.That(() => _model.Join("inn2", here, "tavern", there), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("already has a way"));
        here.ArriveX = "5000";
        Assert.That(() => _model.Join("inn2", here, "cellar9", there), Throws.InstanceOf<AreaBuilderException>());

        // everything written is listed, each file once
        Assert.That(_model.Written.Select(Path.GetFileName), Is.EquivalentTo(new[] { "INN2.GOB", "INN2.TEX", "TAVERN.GOB", "TAVERN.TEX" }));
    }

    [Test]
    public void AnEmptyFloorIsLaidFurnishedAndItsShadowsPainted()
    {
        Assert.That(_model.FloorPieces("tavern"), Does.Contain("piece 74").And.Contain("piece 57"));
        var text = _model.NewEmpty("hall1", "tavern", "74", "8", "6");
        Assert.That(text, Does.Contain("512 × 384 units"));
        Assert.That(() => _model.NewEmpty("hall2", "tavern", "42", "8", "6"), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => _model.NewEmpty("hall2", "tavern", "74", "0", "6"), Throws.InstanceOf<AreaBuilderException>());
        _model.SetDown("hall1", "tavern", "52,121,122,54", "0", "0", "0", 0, BgdaPieceCollision.Shape, true);
        text = _model.RepaintFloor("hall1", "tavern", true, true, true, "");
        Assert.That(text, Does.Contain("4 pieces are new").And.Contain("floor pictures changed").And.Contain("HALL1.TEX"));
        Assert.That(Built("hall1").World.Elements, Has.Count.EqualTo(52));
        Assert.That(() => _model.RepaintFloor("hall1", "hall1", true, true, true, ""), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => _model.RepaintFloor("hall1", "tavern", true, true, true, "wide"), Throws.InstanceOf<AreaBuilderException>());
    }
}
