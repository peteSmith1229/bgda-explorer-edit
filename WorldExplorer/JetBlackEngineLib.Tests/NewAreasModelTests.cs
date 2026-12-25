using JetBlackEngineLib.Data.Executable;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using WorldExplorer;

namespace JetBlackEngineLib.Tests;

/// <summary>
/// What Executable Tuning's New Areas tab does (<see cref="NewAreasModel"/>), on the stock PAL executable in Test_files: an area level for a new
/// level, and saved state for one in Act 1 or 2 with room from the act's own levels, by hand and with Find the room; what each says, and that saving
/// (Read, then Apply) writes what levelrows.py and actlists.py write. And the library's part behind it (BgdaExecutable.ActListsRoom.cs).
/// </summary>
[TestFixture]
public class NewAreasModelTests
{
    private byte[] _stock = Array.Empty<byte>();

    [OneTimeSetUp]
    public void FindStockExecutable()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Test_files", "SLES_506.72"))) dir = dir.Parent;
        if (dir == null) Assert.Ignore("Test_files/SLES_506.72 was not found above the test directory.");
        _stock = File.ReadAllBytes(Path.Combine(dir!.FullName, "Test_files", "SLES_506.72"));
        if (Md5(_stock) != "34874fe1aaed80fe52ad3911a7f304aa") Assert.Ignore("Test_files/SLES_506.72 isn't the stock executable.");
    }

    private static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    private BgdaExecutable Stock() => BgdaExecutable.FromBytes((byte[])_stock.Clone(), "x");

    private static GameLevelRow Row(NewAreasModel m, string name) => m.RoomRows.Single(r => r.Name == name);

    private static string Save(BgdaExecutable exe, NewAreasModel m)
    {
        m.Apply(m.Read());
        m.Reload();
        return Md5(exe.ToArray());
    }

    private static SavedStateRow AddSaved(NewAreasModel m, int act, string name, string block)
    {
        var row = m.AddSaved()!;
        (row.Act, row.Name, row.BlockText) = (act, name, block);
        return row;
    }

    // ─────────────────────────────── the area level ───────────────────────────────

    [Test]
    public void AnAreaLevelIsTypedBesideTheRow()
    {
        var exe = Stock();
        var m = new NewAreasModel(exe);
        var house = m.AddLevel()!;
        (house.Name, house.ActValue, house.Friendly) = ("dwarfhse", 2, true);
        var docks = m.AddLevel()!;
        (docks.Name, docks.ActValue) = ("docks1", 1);
        Assert.That((docks.AreaLevelText, docks.CanEditFlags), Is.EqualTo(("1", true)), "the default row's");
        docks.Row = "thieves2";
        Assert.That(docks.AreaLevelText, Is.EqualTo("7"), "it follows the row until something is typed");
        docks.Row = "default";
        docks.AreaLevelText = "6";
        Assert.That(docks.Setting, Is.EqualTo(LevelRowSetting.OwnRow("docks1", "default", 0x00080000, 6)));
        Assert.That(docks.Note, Does.Contain("hostile, Act 1, area level 6."));
        foreach (var bad in new[] { "", "0", "31", "x", "-3", "1e1" })
        {
            docks.AreaLevelText = bad;
            Assert.That(docks.Problem, Does.Contain("a number from 1 to 30"), $"\"{bad}\"");
            Assert.That(Assert.Throws<ArgumentException>(() => m.Read())!.Message, Does.StartWith("New Areas tab, level settings, row 2 (\"docks1\"):"));
        }

        docks.AreaLevelText = " 7,5 ";
        Assert.That((docks.Problem, docks.Setting.Level), Is.EqualTo(((string?)null, (float?)7.5f)));
        docks.AreaLevelText = "1.0";
        Assert.That(docks.Setting.Level, Is.Null, "the row's own");
        docks.AreaLevelText = "6";
        Assert.That(Save(exe, m), Is.EqualTo("c6954c7f8642995837bb505e2b65ca96"), "levelrows.py's file");
        Assert.That(m.Levels.Select(l => (l.Name, l.AreaLevelText, l.IsEdited)), Is.EqualTo(new[] { ("dwarfhse", "1", false), ("docks1", "6", false) }));
        Assert.That(m.Changed, Is.False);

        // a level that uses a row as it is shows that row's, and can't be given another
        var same = m.Levels[1];
        (same.Kind, same.Row) = ("use", "crypt1");
        same.AreaLevelText = "9";
        Assert.That((same.AreaLevelText, same.Setting.Level, same.CanEditFlags), Is.EqualTo(("4", (float?)null, false)));
        Assert.That(same.Note, Does.StartWith("Uses the crypt1 row as it is: hostile, Act 1, area level 4."));
        Assert.That(NewAreasModel.AreaLevelTip, Does.Contain("Act 1 cellar 1, sewer1 2, sewer2 3, crypt1 4, crypt2 5, thieves1 6, thieves2 7, thieves3 8, bthrone 1; Act 2 windwalk 1,")
            .And.Contain("; Act 3 chapel 1, swamp1 2,").And.EndWith("towert 15."));
    }

    // ─────────────────────────────── room in Acts 1 and 2 ───────────────────────────────

    [Test]
    public void ActOneGivesTheDocksTheirRoomByHand()
    {
        var exe = Stock();
        var m = new NewAreasModel(exe);
        Assert.That(m.RoomStatus, Is.EqualTo("Act 1 is as the game has it: full, at 202,112 bytes."));
        Assert.That((m.RoomAct, m.RoomRows.Count, m.CanFindRoom, m.CanGiveBack, m.SavedCaution), Is.EqualTo((1, 11, false, false, (string?)null)));
        var docks = AddSaved(m, 1, "docks1", "18,432");
        AddSaved(m, 3, "shells1", "6656");
        Assert.That(m.RoomStatus, Does.StartWith("Act 1 is 18,432 bytes over"));
        Assert.That(docks.Problem, Is.EqualTo("Act 1's blocks would come to 220,544 bytes, 18,432 over the 202,112 the game allows. The act's own levels have to give them: see Room in Acts 1 and 2, below."));
        Assert.That(Assert.Throws<ArgumentException>(() => m.Read())!.Message, Does.Contain("saved state, row 1 (\"docks1\")"));
        foreach (var (name, block) in new[] { ("crypt1", "19328"), ("crypt2", "13,312"), ("thieves3", "8576") }) Row(m, name).BlockText = block;
        Assert.That(m.RoomStatus, Does.StartWith("Act 1 is 1,280 bytes over"));
        Row(m, "town").BlockText = "9000";
        Assert.That(Row(m, "town").Problem, Does.Contain("multiple of 128"));
        Assert.That(m.CanFindRoom, Is.False, "not while a block is wrong");
        Assert.That(Assert.Throws<ArgumentException>(() => m.Read())!.Message, Does.Contain("New Areas tab, room in Act 1, town: "));
        Row(m, "town").BlockText = "9856";
        Assert.That((m.RoomStatus, docks.Problem, m.CanFindRoom, m.CanGiveBack), Is.EqualTo(("Act 1 comes to 202,112 bytes, as it should.", (string?)null, false, true)));
        Assert.That((Row(m, "crypt1").GivenText, Row(m, "crypt1").RoomText, Row(m, "crypt1").UsedText, Row(m, "crypt1").Note), Is.EqualTo(("6,784", "18,200", "14,196", "Little to spare: after a thorough playthrough the game may drop some loot and bodies there.")));
        Assert.That((Row(m, "crypt2").Note, Row(m, "cellar1").GivenText, Row(m, "bthrone").UsedText), Is.EqualTo(("", "", "not measured")));
        Assert.That(m.SavedStatus, Is.EqualTo("Saving writes 2 levels, with room from 4 of the game's own."));
        Assert.That(m.SavedCaution, Is.Null, "a game saved before goes on as it was");
        Assert.That(m.ActTable[0], Is.EqualTo(new ActBudgetLine("Act 1", "12", "202,112", "0", "8")));
        Assert.That(Save(exe, m), Is.EqualTo("1cf48526a74034a5869b445894672dfd"), "actlists.py's file");

        // read back: the same rows, nothing to save
        Assert.That((m.Changed, Row(m, "crypt1").BlockText, Row(m, "crypt1").GameBlockText), Is.EqualTo((false, "19,328", "26,112")));
        Assert.That(m.SavedStateText, Does.Contain("2 levels added to the act lists (docks1 in Act 1, shells1 in Act 3), with room taken from town, crypt1, crypt2, thieves3."));

        // taking the docks out again gives their room out twice in a game that has been there
        m.SelectedSaved = m.Saved[0];
        m.RemoveSaved();
        Assert.That(m.RoomStatus, Does.StartWith("Act 1 has 18,432 bytes left"));
        Assert.That(m.SavedCaution, Is.Null, "with the levels still small there's no danger");
        m.GiveBack();
        Assert.That(m.RoomStatus, Is.EqualTo("Act 1 is as the game has it: full, at 202,112 bytes."));
        Assert.That(m.SavedCaution, Does.Contain("a game that has been in docks1").And.Contain("up to 18,432 bytes past the end").And.EndWith("load a save from before docks1 was entered."));
        Assert.That(Save(exe, m), Is.EqualTo("d3da3e14a11485510b418ec8f7c1c898"), "acts1's file again");
        Assert.That(m.SavedCaution, Is.Null);
    }

    [Test]
    public void FindTheRoomTakesItFromTheLevelsThatNeedItLeast()
    {
        var exe = Stock();
        var m = new NewAreasModel(exe);
        AddSaved(m, 1, "docks1", "18432");
        Assert.That(m.CanFindRoom, Is.True);
        m.FindRoom();
        Assert.That(m.RoomRows.Where(r => r.GivenText != "").Select(r => (r.Name, r.BlockText)), Is.EqualTo(new[] { ("town", "8,960"), ("crypt1", "21,504"), ("crypt2", "12,544"), ("thieves2", "17,024"), ("thieves3", "8,192") }));
        Assert.That(m.RoomRows.All(r => r.Problem == null && r.Note == ""), Is.True, "every level keeps well over what it used");
        Assert.That((m.RoomStatus, m.CanFindRoom), Is.EqualTo(("Act 1 comes to 202,112 bytes, as it should.", false)));
        Save(exe, m);
        Assert.That(exe.GetActLists()[0].Sum, Is.EqualTo(202112));

        // Act 2 can spare less
        m.RoomAct = 2;
        Assert.That((m.RoomRows.Count, m.CanFindRoom, m.CanGiveBack), Is.EqualTo((19, false, false)));
        AddSaved(m, 2, "icy", "12,800");
        m.FindRoom();
        Assert.That(m.RoomStatus, Is.EqualTo("Act 2's own levels can spare only 8,832 bytes more, so it is still 3,968 over. Give the new level less, or take more by hand from levels you know have room."));
        m.FindRoom();
        Assert.That(m.RoomStatus, Does.StartWith("Act 2's own levels can spare nothing more, so it is still 3,968 over."));
        m.Saved[1].BlockText = "8832";
        Assert.That(m.RoomStatus, Is.EqualTo("Act 2 comes to 202,112 bytes, as it should."));
        Save(exe, m);
        Assert.That(m.RoomAct, Is.EqualTo(1), "the first act with something to show");
        Assert.That(exe.GetActListsSettings().Resized.Count(l => l.Act == 2), Is.EqualTo(5));

        // less room than a level used
        Row(m, "crypt2").BlockText = "8,960";
        Assert.That(Row(m, "crypt2").Note, Does.StartWith("Too small:"));
        Row(m, "bthrone").BlockText = "8,192";
        Assert.That(Row(m, "bthrone").Note, Does.StartWith("Not measured"));
        Row(m, "town").BlockText = "12,800";
        Assert.That(Row(m, "town").Problem, Does.Contain("can only be made smaller"));
    }

    [Test]
    public void TheCarefulBlocksAreWellOverWhatWasMeasured()
    {
        foreach (var act in new[] { 1, 2 })
        {
            foreach (var level in BgdaExecutable.ActListsStockLevels(act))
            {
                var used = BgdaExecutable.ActListsMeasuredUse(level.Name);
                Assert.That(used == null, Is.EqualTo(level.Name is "bthrone" or "smlcave1" or "burnfrst"), level.Name);
                if (used == null) continue;
                Assert.That(level.Block - BgdaExecutable.ActListsBlockOverhead, Is.GreaterThan(used.Value), level.Name + ": it was measured in the game's own block");
                var careful = BgdaExecutable.ActListsCarefulBlock(level.Name)!.Value;
                Assert.That(careful % 128, Is.EqualTo(0));
                Assert.That(careful, Is.GreaterThanOrEqualTo(Math.Max(2176, (int)(used.Value * (level.Name is "town" or "tavern" or "minecamp" ? 1.5 : 1.3)) + 1128)), level.Name);
            }
        }
    }

    // ─────────────────────────────── games that are saved already ───────────────────────────────

    /// <summary>
    /// The storing function as it was run in the emulator (test_acts2.py's model): a level stored before keeps its block; a new one goes after them with its
    /// list's; the patch's function leaves an added one out when a stored one has another block than its list says.
    /// </summary>
    private static long Play(Random r, ActListsSettings before, ActListsSettings after, int act)
    {
        static List<(string Name, int Block, bool Added)> List(ActListsSettings s, int act) =>
            BgdaExecutable.ActListsStockLevels(act).Select(l => (l.Name, s.Resized.FirstOrDefault(x => x.Name == l.Name)?.Block ?? l.Block, false))
                .Concat(s.Levels.Where(l => l.Act == act).Select(l => (l.Name, l.Block, true))).ToList();
        var stored = new List<(string Name, int Block)>();
        foreach (var (s, all) in new[] { (before, false), (after, true) })
        {
            var guards = s.Resized.Count > 0 || s.Levels.Any(l => l.Act <= 2);
            var list = List(s, act);
            var visits = list.OrderBy(_ => r.Next()).Take(all ? list.Count : r.Next(list.Count + 1));
            foreach (var (name, block, added) in visits)
            {
                if (stored.Any(x => x.Name == name)) continue;
                if (guards && added && stored.Any(x => list.Any(l => l.Name == x.Name && l.Block != x.Block))) continue;
                stored.Add((name, block));
            }
        }

        return Math.Max(0, stored.Sum(x => (long)x.Block) - 202112);
    }

    [Test]
    public void ItKnowsHowFarASavedGameCanOverrun()
    {
        var r = new Random(12);
        ActListsSettings Some()
        {
            var levels = new List<ActListLevel>();
            var resized = new List<ActListLevel>();
            foreach (var act in new[] { 1, 2 })
            {
                var free = 0;
                foreach (var l in BgdaExecutable.ActListsStockLevels(act).Where(l => l.Block > 4096 && r.Next(4) == 0))
                {
                    var given = 128 * r.Next(1, (l.Block - 2176) / 128);
                    resized.Add(l with { Block = l.Block - given });
                    free += given;
                }

                foreach (var name in new[] { $"new{act}", $"more{act}" }.Where(_ => r.Next(2) == 0))
                {
                    if (free < 2176) continue;
                    var block = 128 * r.Next(17, free / 128 + 1);
                    levels.Add(new ActListLevel(act, name, block));
                    free -= block;
                }
            }

            if (r.Next(2) == 0) levels.Add(new ActListLevel(3, r.Next(2) == 0 ? "shells1" : "shells2", 128 * r.Next(17, 53)));
            return r.Next(4) == 0 ? new ActListsSettings(false, levels.Where(l => l.Act == 3).ToList()) : new ActListsSettings(false, levels) { Resized = resized };
        }

        var (safe, unsafeOnes, reached) = (0, 0, 0);
        for (var i = 0; i < 400; i++)
        {
            var (before, after) = (Some(), Some());
            foreach (var act in new[] { 1, 2, 3 })
            {
                var says = BgdaExecutable.ActListsSavedGamesOverrun(before, after, act);
                var played = Enumerable.Range(0, 60).Max(_ => Play(r, before, after, act));
                Assert.That(played, Is.LessThanOrEqualTo(says), $"{i}: act {act}");
                if (says == 0) safe++;
                else unsafeOnes++;
                if (says > 0 && played > 0) reached++;
            }
        }

        Assert.That((safe > 100, unsafeOnes > 100, reached > unsafeOnes * 3 / 4), Is.EqualTo((true, true, true)), $"{safe} safe, {unsafeOnes} not, {reached} of them reached");
        // putting it in is always safe for the games there are
        Assert.That(Enumerable.Range(0, 100).All(_ => new[] { 1, 2, 3 }.All(act => BgdaExecutable.ActListsSavedGamesOverrun(ActListsSettings.None, Some(), act) == 0)), Is.True);
    }
}
