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
        Assert.That(_model.LeaveOutUnseen("inn2"), Does.Contain("Every block shows on some piece; nothing was written."));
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
        Assert.That(_model.LayCloser("inn2"), Does.Contain("The pictures of inn2 needed").And.Contain("128 KB of memory").Or.Contain("256 KB of memory"));
        Assert.That(_model.LayCloser("inn2"), Does.Contain("can't be laid any closer; nothing was written."));

        // everything written is listed, each file once
        Assert.That(_model.Written.Select(Path.GetFileName), Is.EquivalentTo(new[] { "INN2.GOB", "INN2.TEX", "TAVERN.GOB", "TAVERN.TEX" }));
    }

    [Test]
    public void PieceNumbersAreWrittenAsTheyAreRead()
    {
        Assert.That(AreaBuilderModel.PieceText(new[] { 18, 10, 11, 16, 17, 16 }), Is.EqualTo("10, 11, 16-18"));
        Assert.That(AreaBuilderModel.PieceText(Array.Empty<int>()), Is.Empty);
        Assert.That(AreaBuilderModel.Pieces(AreaBuilderModel.PieceText(new[] { 1, 2, 3, 7, 9, 10 })), Is.EqualTo(new[] { 1, 2, 3, 7, 9, 10 }));
    }

    [Test]
    public void TheLevelsOfBothFoldersAreListedAndNamesChecked()
    {
        Assert.That(_model.Levels(), Does.Contain(new AreaBuilderLevel("tavern", false)));
        Assert.That(_model.NameProblem("tavern"), Does.Contain("already"));
        Assert.That(_model.NameProblem("Inn Two"), Is.Not.Null);
        Assert.That(_model.NameProblem("Inn2"), Is.Null);
        _model.NewCopy("inn2", "tavern", false);
        Assert.That(_model.Levels()[0], Is.EqualTo(new AreaBuilderLevel("inn2", true)), "one's own levels come first");
        Assert.That(_model.NameProblem("inn2"), Does.Contain("already"));

        // one that is in both folders is listed once, as one's own
        File.Copy(Path.Combine(_work, "INN2.GOB"), Path.Combine(_work, "TAVERN.GOB"));
        File.Copy(Path.Combine(_work, "INN2.TEX"), Path.Combine(_work, "TAVERN.TEX"));
        Assert.That(_model.Levels().Where(l => l.Name == "tavern"), Is.EqualTo(new[] { new AreaBuilderLevel("tavern", true) }));
    }

    [Test]
    public void EachStepCanBeUndone()
    {
        Assert.That(_model.UndoName, Is.Null);
        Assert.That(() => _model.Undo(), Throws.InstanceOf<AreaBuilderException>());
        _model.Do("make inn2", () => _model.NewCopy("inn2", "tavern", false));
        var gob = File.ReadAllBytes(Path.Combine(_work, "INN2.GOB"));
        var tex = File.ReadAllBytes(Path.Combine(_work, "INN2.TEX"));
        _model.Do("take out", () => _model.TakeOut("inn2", "52, 121, 122, 54", true));
        _model.Do("add", () => _model.SetDown("inn2", "tavern", "52,121,122,54", "60", "-150", "", 1, BgdaPieceCollision.Shape, true));
        Assert.That(Built("inn2").World.Elements, Has.Count.EqualTo(152));

        // a step that couldn't be done leaves nothing to undo
        Assert.That(() => _model.Do("fail", () => _model.TakeOut("inn2", "999", true)), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(_model.UndoName, Is.EqualTo("add"));

        Assert.That(_model.Undo(), Does.Contain("Undone: add"));
        Assert.That(Built("inn2").World.Elements, Has.Count.EqualTo(148));
        _model.Undo();
        Assert.That(File.ReadAllBytes(Path.Combine(_work, "INN2.GOB")), Is.EqualTo(gob));
        Assert.That(File.ReadAllBytes(Path.Combine(_work, "INN2.TEX")), Is.EqualTo(tex));

        // changed by something else since: left alone
        File.WriteAllBytes(Path.Combine(_work, "INN2.TEX"), new byte[] { 1 });
        Assert.That(() => _model.Undo(), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("something else"));
        Assert.That(File.Exists(Path.Combine(_work, "INN2.GOB")), Is.True);

        // undoing the first step takes away the files it made
        File.WriteAllBytes(Path.Combine(_work, "INN2.TEX"), tex);
        _model.Undo();
        Assert.That(_model.Find("inn2"), Is.Null);
        Assert.That(_model.Written, Is.Empty);
        Assert.That(_model.UndoName, Is.Null);
    }

    [Test]
    public void APieceIsHungOnAHingeAndTheScriptsLineIsGiven()
    {
        _model.Do("make inn4", () => _model.NewCopy("inn4", "tavern", false));
        var b = Built("inn4").World.Elements[16].Bounds;
        string X(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string x = X(b[0]), y = X((b[1] + b[4]) / 2.0);
        var gob = File.ReadAllBytes(Path.Combine(_work, "INN4.GOB"));
        Assert.That(() => _model.MakeDoor("inn4", "16, 17", x, y, false, null, ""), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("one piece"));
        Assert.That(() => _model.MakeDoor("inn4", "16", x, "", false, null, ""), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => _model.MakeDoor("inn4", "16", x, y, false, "the case", ""), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("letters"));
        Assert.That(() => _model.MakeDoor("inn4", "7", x, y, false, null, ""), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("already"));
        Assert.That(File.ReadAllBytes(Path.Combine(_work, "INN4.GOB")), Is.EqualTo(gob), "nothing is written when it can't be done");

        var text = _model.Do("swing", () => _model.MakeDoor("inn4", "16", x, y, true, " Case ", "none"));
        Assert.That(text, Does.Contain("callScript(\"*Case\", 0);").And.Contain("towards player 1"));
        Assert.That(Built("inn4").World.Doors, Has.Count.EqualTo(2));
        Assert.That(Built("inn4").Objects[^1].Properties, Is.EqualTo(new[] { "callName=Case", "sound=none" }));
        Assert.That(() => _model.MakeDoor("inn4", "17", X(Built("inn4").World.Elements[17].Bounds[0]), X(Built("inn4").World.Elements[17].Bounds[1]), false, "case", ""),
            Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("already has something"));
        _model.Undo();
        Assert.That(File.ReadAllBytes(Path.Combine(_work, "INN4.GOB")), Is.EqualTo(gob));
        Assert.That(_model.MakeDoor("inn4", "16", x, y, false, null, ""), Does.Contain("Heroes open it").And.Contain("away from player 1"));
        Assert.That(Built("inn4").Objects[^1].Properties, Is.Empty);
    }

    [Test]
    public void PiecesTheScriptTakesAwayAreNamedAndTheLineIsGiven()
    {
        _model.Do("make inn4", () => _model.NewCopy("inn4", "tavern", false));
        var gob = File.ReadAllBytes(Path.Combine(_work, "INN4.GOB"));
        Assert.That(() => _model.MakeVanish("inn4", "", "Glass", false), Throws.InstanceOf<AreaBuilderException>());
        Assert.That(() => _model.MakeVanish("inn4", "16", "", false), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("letters"));
        Assert.That(() => _model.MakeVanish("inn4", "16, 7", "Glass", false), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("already"));
        Assert.That(File.ReadAllBytes(Path.Combine(_work, "INN4.GOB")), Is.EqualTo(gob), "nothing is written when it can't be done");

        var count = Built("inn4").World.Elements.Count;
        var text = _model.Do("vanish", () => _model.MakeVanish("inn4", "16, 43", " Glass ", false));
        Assert.That(text, Does.Contain("callScript(\"*Glass\", 0);").And.Contain($"{count - 2} to {count - 1}").And.Contain("stays as it is"));
        Assert.That(Built("inn4").Objects[^1].Properties, Is.EqualTo(new[] { "callName=Glass", "sound=none" }));
        Assert.That(() => _model.MakeVanish("inn4", "17", "glass", true), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("already has something"));
        _model.Undo();
        Assert.That(File.ReadAllBytes(Path.Combine(_work, "INN4.GOB")), Is.EqualTo(gob));
    }

    [Test]
    public void WhatAHoleTakesIsKnownBeforeItIsCut()
    {
        var (name, gob, tex) = _model.Load("tavern");
        var area = BgdaArea.Open(name, gob, tex);
        var corners = area.HoleTriangles(-100, -60, -190, -160, 1, -1);
        Assert.That(corners, Has.Count.EqualTo(31 * 3));
        Assert.That(corners.All(c => c.X is >= -190.1 and <= -99.9 && c.Y is >= -160.1 and <= -59.9 && c.Z is >= -1.1 and <= 1.1), Is.True);
        Assert.That(area.CutHole(-190, -160, -100, -60, -1, 1).Triangles, Is.EqualTo(31), "looking changed nothing, and cutting takes the same ones");
        Assert.That(area.HoleTriangles(-190, -160, -100, -60, -1, 1), Is.Empty);

        // a box too small for any triangle grows to the ones it covers a part of, and no further than those
        Assert.That(area.HoleTriangles(-60, -130, -50, -120, -1, 1), Is.Empty);
        var fit = area.FitHole(-60, -130, -50, -120, -1, 1);
        Assert.That(fit.X0 <= -60 && fit.Y0 <= -130 && fit.X1 >= -50 && fit.Y1 >= -120, Is.True);
        Assert.That(fit.X1 - fit.X0, Is.LessThan(140));
        Assert.That(area.HoleTriangles(fit.X0, fit.Y0, fit.X1, fit.Y1, -1, 1), Is.Not.Empty);
    }

    [Test]
    public void WhatStandsOnAPieceIsFoundWithIt()
    {
        var (name, gob, tex) = _model.Load("tavern");
        var area = BgdaArea.Open(name, gob, tex);
        Assert.That(area.StandingOn(new[] { 71 }), Is.EqualTo(new[] { 69 }), "the candle on the table, and neither its bench nor the floor");
        Assert.That(area.StandingOn(Array.Empty<int>()), Is.Empty);
        Assert.That(area.StandingOn(new[] { 70 }), Does.Contain(3).And.Contain(4), "the bar, and what is built on it");
        Assert.That(area.StandingOn(new[] { 12, 13, 30, 92 }), Is.Empty, "blocks of the building don't bring the bar and its bottles");
    }

    [Test]
    public void ADoorsSideSaysWhatIsMissingAndFacesAwayFromIt()
    {
        var door = new AreaBuilderDoor();
        Assert.That(door.Missing, Does.Contain("door is"));
        (door.DoorX, door.DoorY) = ("-162", "-194.5");
        Assert.That(door.Missing, Does.Contain("arrive"));
        (door.ArriveX, door.ArriveY) = ("-162", "-130");
        Assert.That(door.FacingDegrees, Is.EqualTo(90).Within(0.01), "straight up the map from the door");
        door.ArriveX = "-226.5";
        Assert.That(door.FacingDegrees, Is.EqualTo(135).Within(0.01));
        door.Facing = "270";
        Assert.That(door.FacingDegrees, Is.EqualTo(270));
        Assert.That(door.Missing, Does.Contain("prompt"));
        door.English = "Go upstairs";
        Assert.That(door.Missing, Is.Null);
        var fields = door.ToFields("Rooms2");
        Assert.That(fields.PromptKey, Is.EqualTo("ToRooms2"));
        Assert.That(fields.Facing, Is.EqualTo("270"));
        Assert.That(fields.Prompts[0], Is.EqualTo("Go upstairs"));
        door.Key = " Up ";
        Assert.That(door.ToFields("rooms2").PromptKey, Is.EqualTo("Up"));
    }

    [Test]
    public void AnEmptyFloorIsLaidFurnishedAndItsShadowsPainted()
    {
        var (name, gob, tex) = _model.Load("tavern");
        Assert.That(AreaBuilderModel.FloorPieces(BgdaArea.Open(name, gob, tex)).Select(p => p.Element), Does.Contain(74).And.Contain(57));
        var planned = _model.PreviewEmpty("newfloor", "tavern", 74, 8, 6);
        Assert.That(BgdaArea.Open("newfloor", planned.Gob, planned.Tex).World.Elements, Has.Count.EqualTo(48));
        Assert.That(Directory.Exists(_work), Is.False, "looking at the floor first writes nothing");
        Assert.That(() => _model.PreviewEmpty("newfloor", "tavern", 42, 8, 6), Throws.InstanceOf<AreaBuilderException>());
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

    /// <summary>Pieces out to a file and back: listed like a level, picked, set down; the game's textures kept, or pictures of their own brought.</summary>
    [Test]
    public void PiecesGoToAFileAndComeBackAsALevelToPickFrom()
    {
        _model.NewEmpty("hall1", "tavern", "74", "8", "6");
        var file = _model.ExportPieces("tavern", "52,121,122,54");
        var path = Path.Combine(_work, "My Bed-01.glb");
        File.WriteAllBytes(path, file);
        var text = _model.ImportPieces(path, "hall1", BgdaPieceGltfTests.Decode, out var name);
        Assert.That(name, Is.EqualTo("mybed01"));
        Assert.That(text, Does.Contain("4 pieces").And.Contain("the texture of tavern #52"));
        Assert.That(_model.PieceFiles().Single().Where, Is.EqualTo("a file"));
        Assert.That(_model.Levels().Select(l => l.Name), Does.Not.Contain("mybed01"));
        Assert.That(_model.EveryPiece(name), Is.EqualTo("0-3"));
        Assert.That(File.Exists(Path.Combine(_work, "MYBED01.GOB")), Is.False, "it is only in memory");

        // the same bytes of picture as the Tavern's own, and the bed as wide as it was
        var tavern = BgdaArea.Open("tavern", _model.Load("tavern").Gob, _model.Load("tavern").Tex);
        _model.SetDown("hall1", name, "0-3", "0", "0", "0", 0, BgdaPieceCollision.Shape, true);
        var hall = Built("hall1");
        Assert.That(hall.World.Elements, Has.Count.EqualTo(52));
        var (was, now) = (tavern.World.Elements[52], hall.World.Elements[48]);
        Assert.That(now.Bounds[3] - now.Bounds[0], Is.EqualTo(was.Bounds[3] - was.Bounds[0]).Within(0.26));
        var (a, b) = (tavern.Textures[was], hall.Textures[now]);
        Assert.That(BgdaWorldTex.Picture(b.Chunk, b.Texture, out _).AsSpan().SequenceEqual(BgdaWorldTex.Picture(a.Chunk, a.Texture, out _)), Is.True);

        // a material with a name of its own; the same file again replaces what was read from it
        var latin = System.Text.Encoding.Latin1;
        File.WriteAllBytes(path, latin.GetBytes(latin.GetString(file).Replace("\"tavern #52\"", "\"my_oak_ 01\"")));
        text = _model.ImportPieces(path, "hall1", BgdaPieceGltfTests.Decode, out var again);
        Assert.That(again, Is.EqualTo(name));
        Assert.That(text, Does.Contain("its own picture"));
        Assert.That(_model.PieceFiles(), Has.Count.EqualTo(1));
        _model.SetDown("hall1", name, "0", "100", "0", "0", 1, BgdaPieceCollision.None, true);
        Assert.That(Built("hall1").World.Elements, Has.Count.EqualTo(53));

        // the ground a piece has in its own level: the Tavern has one record for all of it, a file has none
        Assert.That(_model.SetDown("hall1", "tavern", "52,121,122,54", "0", "100", "0", 0, BgdaPieceCollision.OwnLevel, true), Does.Contain("the ground as it is in tavern: 1 record,"));
        Assert.That(_model.SetDown("hall1", name, "0", "-100", "0", "0", 0, BgdaPieceCollision.OwnLevel, true), Does.Contain("has no ground of its own there"));

        File.WriteAllBytes(path, new byte[40]);
        Assert.That(() => _model.ImportPieces(path, "hall1", BgdaPieceGltfTests.Decode, out _), Throws.InstanceOf<AreaBuilderException>().With.Message.Contains("My Bed-01.glb"));
        Assert.That(() => _model.ExportPieces("tavern", "999"), Throws.InstanceOf<AreaBuilderException>());
    }
}
