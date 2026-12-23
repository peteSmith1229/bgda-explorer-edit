// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/NewAreasModel.cs
//
// The New Areas tab of Executable Tuning (Views/NewAreasView.xaml): what a new level (a GOB added to the disc) needs from the
// executable, in two groups, each a patch of its own (BgdaExecutable.LevelRows.cs, BgdaExecutable.ActLists.cs; levelrows.py "rows1"
// and actlists.py "acts1", both played in the game on 14 December 2026).
//   - Level settings: a settings row for the level's name (friendly area, which act it counts as, no Recall), as its own row (a copy
//     of the default row or of a stock row, with the flags word replaced) or as the same as a stock row. One row (LevelSettingsRow)
//     a level; the flags boxes (Friendly, Act, No Recall) and the hex word stay in step.
//   - Saved state: the level goes into an act's list, so the game keeps its state between visits and in the save, with a block in
//     bytes (SavedStateRow); an act table (ActBudgetLine) that follows the edits; and the fallback that gives a level the game has no
//     name for its own name on the save/load screen.
// A group whose bytes read as Unrecognized (something else is where the patch goes) is shown as such, can't be edited, and is left alone
// when saving. The same name may be in both groups; not twice in one. Every text the tab shows is here. No WPF types, so it runs in
// tests (tools/areacheck).
//
// Saving (ExecutableEditorWindow.SaveAs_Click): Read checks both groups before the file name is asked for (throws ArgumentException
// naming the row and the reason) and says what to write; Apply writes it once the file name is chosen, after every other tab's patch
// (the level settings go in 15 stretches of pool 3 that no other patch uses; the act lists in one of three stretches of pool 4 that
// More shop items' texts may also take, each skipping a stretch the other holds, so going last means the act lists are placed in what the
// other tabs have left, and nothing written after them can find their stretches taken); Reload afterwards. Apply writes both groups or
// neither. A group is written only when it changed.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JetBlackEngineLib.Data.Executable;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

/// <summary>A choice in a list on the tab (a stock row, how a level uses it): the value it sets and what it reads.</summary>
public sealed record NewAreasChoice(string Value, string Text);

/// <summary>An act in a list on the tab: 1-3 (a level's settings) or 1-4 (saved state).</summary>
public sealed record NewAreasActChoice(int Value, string Text);

/// <summary>One line of the act table: what an act would hold with the edits, as text.</summary>
public sealed record ActBudgetLine(string Act, string Levels, string Sum, string RoomLeft, string SlotsLeft);

/// <summary>What <see cref="NewAreasModel.Read"/> found to write: null for a group that is to be left as it is.</summary>
public sealed record NewAreasPlan(IReadOnlyList<LevelRowSetting>? Levels, ActListsSettings? Acts)
{
    public bool IsEmpty => Levels == null && Acts == null;
}

/// <summary>One level of the Level settings grid.</summary>
public sealed class LevelSettingsRow : ObservableObject
{
    private readonly NewAreasModel _owner;
    private readonly LevelRowSetting? _loaded;
    private string _name;
    private bool _uses;
    private string _row;
    private uint _flags;
    private string? _hexText;
    private bool _hexBad;

    internal LevelSettingsRow(NewAreasModel owner, LevelRowSetting? loaded)
    {
        _owner = owner;
        _loaded = loaded;
        _name = loaded?.Name ?? "";
        _uses = loaded != null && !loaded.IsOwn;
        _row = loaded?.Use ?? loaded?.Base ?? "default";
        _flags = loaded is { IsOwn: true } ? loaded.Flags : BgdaExecutable.LevelRowsStockRowNamed("default")!.Flags;
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value ?? "")) _owner.Edited();
        }
    }

    /// <summary>"own" (a row of its own, copied from <see cref="Row"/>) or "use" (the same as <see cref="Row"/>).</summary>
    public string Kind
    {
        get => _uses ? "use" : "own";
        set
        {
            var uses = value == "use";
            if (uses == _uses) return;
            // switching to an own row starts from the flags that were showing
            if (!uses) _flags = StockFlags;
            _uses = uses;
            _hexText = null;
            _hexBad = false;
            _owner.Edited();
        }
    }

    /// <summary>The stock row it uses, or copies ("default" is the default row).</summary>
    public string Row
    {
        get => _row;
        set
        {
            if (SetProperty(ref _row, value ?? "default")) _owner.Edited();
        }
    }

    private uint StockFlags => BgdaExecutable.LevelRowsStockRowNamed(_row)?.Flags ?? 0;

    /// <summary>The flags word the level gets: the stock row's as it is when it uses one, else its own.</summary>
    public uint Flags => _uses ? StockFlags : _flags;

    /// <summary>The flags boxes and the hex word can be edited (not when the level uses a stock row as it is).</summary>
    public bool CanEditFlags => !_uses;

    public bool Friendly
    {
        get => (Flags & BgdaExecutable.LevelFlagPeaceful) != 0;
        set => SetFlag(BgdaExecutable.LevelFlagPeaceful, value);
    }

    public bool NoRecall
    {
        get => (Flags & BgdaExecutable.LevelFlagNoRecall) != 0;
        set => SetFlag(BgdaExecutable.LevelFlagNoRecall, value);
    }

    /// <summary>1-3 when the flags hold exactly that one act bit; 0 for none or several (no choice is shown).</summary>
    public int ActValue
    {
        get => BgdaExecutable.LevelRowsActsOf(Flags) is { Count: 1 } acts ? acts[0] : 0;
        set
        {
            if (_uses || value is < 1 or > 3) return;
            var f = _flags & ~(BgdaExecutable.LevelFlagAct1 | BgdaExecutable.LevelFlagAct2 | BgdaExecutable.LevelFlagAct3);
            SetFlags(f | value switch { 1 => BgdaExecutable.LevelFlagAct1, 2 => BgdaExecutable.LevelFlagAct2, _ => BgdaExecutable.LevelFlagAct3 });
        }
    }

    /// <summary>The whole flags word in hex, as typed (or as the boxes make it).</summary>
    public string FlagsText
    {
        get => _hexText ?? NewAreasModel.HexOf(Flags);
        set
        {
            if (_uses) return;
            _hexText = value ?? "";
            if (NewAreasModel.TryParseFlags(_hexText, out var f))
            {
                _hexBad = false;
                _flags = f;
            }
            else
            {
                _hexBad = true;
            }

            _owner.Edited();
        }
    }

    private void SetFlag(uint bit, bool on)
    {
        if (_uses) return;
        SetFlags(on ? _flags | bit : _flags & ~bit);
    }

    private void SetFlags(uint flags)
    {
        _flags = flags;
        _hexText = null;
        _hexBad = false;
        _owner.Edited();
    }

    /// <summary>The level as settings.</summary>
    public LevelRowSetting Setting => _uses ? LevelRowSetting.UsingRow(_name, _row) : LevelRowSetting.OwnRow(_name, _row, _flags);

    /// <summary>The row's place in the grid (1 for the first).</summary>
    public int Position => _owner.Levels.IndexOf(this) + 1;

    /// <summary>How the row is named in a message: "row 2" or "row 2 ("abc")".</summary>
    public string Label => _name.Length == 0 ? $"row {Position}" : $"row {Position} (\"{_name}\")";

    /// <summary>True when it isn't as the file has it.</summary>
    public bool IsEdited => _loaded == null || _loaded != Setting || _hexBad;

    /// <summary>What is wrong with the row, or null.</summary>
    public string? Problem
    {
        get
        {
            if (_name.Length == 0) return "Type the level's name: its GOB file's name without .GOB, in lower case.";
            if (BgdaExecutable.LevelRowsNameProblem(_name) is { } name) return name;
            if (_owner.CountLevelName(_name) > 1) return $"\"{_name}\" is in this list twice.";
            if (_uses) return null;
            if (_hexBad) return "The flags word must be 1 to 8 hex digits, like 0x00100020.";
            if (IsEdited && BgdaExecutable.LevelRowsActsOf(_flags).Count != 1)
            {
                return "The flags word must hold exactly one act bit: 0x00080000 (Act 1), 0x00100000 (Act 2) or 0x00200000 (Act 3).";
            }

            return null;
        }
    }

    /// <summary>What the row does, what the game would give the level without it, and a warning about the name when it needs one.</summary>
    public string Note
    {
        get
        {
            if (BgdaExecutable.LevelRowsNameProblem(_name) != null) return "";
            var mine = _uses
                ? $"Uses the {_row} row as it is: {NewAreasModel.DescribeFlags(StockFlags)}. Costs no room."
                : $"Its own row, a copy of the {_row} row with the flags {NewAreasModel.HexOf(_flags)}: {NewAreasModel.DescribeFlags(_flags)}.";
            var would = BgdaExecutable.LevelRowsStockRowFor(_name);
            var wouldText = would.Index == BgdaExecutable.LevelRowsStockTable.Count - 1 ? "the default row" : $"the {would.Name} row";
            var text = $"{mine} Without this the game would give it {wouldText}: {NewAreasModel.DescribeFlags(would.Flags)}.";
            foreach (var w in BgdaExecutable.LevelRowsNameWarnings(_name)) text += " " + w.Text;
            return text;
        }
    }

    internal void Refresh()
    {
        foreach (var p in new[]
                 {
                     nameof(Name), nameof(Kind), nameof(Row), nameof(Flags), nameof(CanEditFlags), nameof(Friendly), nameof(NoRecall),
                     nameof(ActValue), nameof(FlagsText), nameof(Position), nameof(Label), nameof(Problem), nameof(Note)
                 })
        {
            OnPropertyChanged(p);
        }
    }
}

/// <summary>One level of the Saved state grid.</summary>
public sealed class SavedStateRow : ObservableObject
{
    private readonly NewAreasModel _owner;
    private readonly ActListLevel? _loaded;
    private string _name;
    private int _act;
    private string _blockText;

    internal SavedStateRow(NewAreasModel owner, ActListLevel? loaded, ActListLevel starting)
    {
        _owner = owner;
        _loaded = loaded;
        var level = loaded ?? starting;
        _name = level.Name;
        _act = level.Act;
        _blockText = NewAreasModel.NumberOf(level.Block);
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value ?? "")) _owner.Edited();
        }
    }

    /// <summary>1-4.</summary>
    public int Act
    {
        get => _act;
        set
        {
            if (SetProperty(ref _act, value)) _owner.Edited();
        }
    }

    /// <summary>The block in bytes, as typed.</summary>
    public string BlockText
    {
        get => _blockText;
        set
        {
            if (SetProperty(ref _blockText, value ?? "")) _owner.Edited();
        }
    }

    /// <summary>The block, when the box reads as a whole number.</summary>
    internal bool TryBlock(out int block) => NewAreasModel.TryParseNumber(_blockText, out block);

    /// <summary>The level as settings, when its box reads as a number.</summary>
    internal ActListLevel? Level => TryBlock(out var b) ? new ActListLevel(_act, _name, b) : null;

    public int Position => _owner.Saved.IndexOf(this) + 1;

    public string Label => _name.Length == 0 ? $"row {Position}" : $"row {Position} (\"{_name}\")";

    public bool IsEdited => _loaded == null || _loaded != Level;

    /// <summary>What is wrong with the row, or null.</summary>
    public string? Problem
    {
        get
        {
            if (_name.Length == 0) return "Type the level's name: its GOB file's name without .GOB, in lower case.";
            if (_owner.CountSavedName(_name) > 1) return $"\"{_name}\" is in this list twice.";
            if (Level is not { } level)
            {
                return $"Type the block in bytes: a multiple of {BgdaExecutable.ActListsBlockStep}, at least " +
                       $"{NewAreasModel.NumberOf(BgdaExecutable.ActListsMinBlock)}.";
            }

            if (BgdaExecutable.ActListsSettingsProblem(new ActListsSettings(false, new[] { level })) is { } own) return own;
            return _owner.ActProblem(_act);
        }
    }

    /// <summary>What the block holds, and which act's list the level should be in (not a refusal).</summary>
    public string Note
    {
        get
        {
            var text = "";
            if (TryBlock(out var block) && block >= BgdaExecutable.ActListsMinBlock)
            {
                text = $"Of its {NewAreasModel.NumberOf(block)} bytes, {NewAreasModel.NumberOf(block - NewAreasModel.BlockOverhead)} are for its " +
                       $"objects and marks and {NewAreasModel.NumberOf(NewAreasModel.AutomapBytes)} for its automap.";
            }

            if (BgdaExecutable.LevelRowsNameProblem(_name) != null || _act is < 1 or > 4) return text;
            var acts = _owner.LevelSettingsActs(_name);
            var rule = "entering a level in another act's list makes the game switch to that act and clear the state stored for the act the heroes came from.";
            string advice;
            if (acts == null)
                advice = $"Put it in the list of the act the heroes are in when they reach it: {rule}";
            else if (acts.Count == 1 && acts[0] == _act)
                advice = "";
            else if (acts.Count == 1)
                advice = $"Its level settings say Act {acts[0]} but this is Act {_act}'s list: {rule}";
            else
                advice = $"Its level settings don't name a single act, so check this is the list of the act the heroes reach it in: {rule}";
            return advice.Length == 0 ? text : (text.Length == 0 ? advice : text + " " + advice);
        }
    }

    internal void Refresh()
    {
        foreach (var p in new[] { nameof(Name), nameof(Act), nameof(BlockText), nameof(Position), nameof(Label), nameof(Problem), nameof(Note) })
        {
            OnPropertyChanged(p);
        }
    }
}

public sealed class NewAreasModel : ObservableObject
{
    /// <summary>A block holds its size less this many bytes of objects and marks (0x450 for the automap, 0x18 besides).</summary>
    internal const int BlockOverhead = 0x450 + 0x18;

    /// <summary>The automap's bytes at the end of a block.</summary>
    internal const int AutomapBytes = 0x450;

    private readonly BgdaExecutable _exe;
    private bool _loading;

    private LevelRowsState _levelsState;
    private string _levelsDetail = "";
    private string? _levelsCantGoIn;
    private List<LevelRowSetting> _loadedLevels = new();
    private string? _levelsProblem;
    private LevelRowsRoom? _levelsRoom;

    private ActListsState _savedState;
    private string _savedDetail = "";
    private string? _savedCantGoIn;
    private ActListsSettings _loadedSaved = ActListsSettings.None;
    private string? _savedProblem;
    private IReadOnlyList<ActListsBudgetRow>? _budget;
    private bool _ownNameAsKey;
    private LevelSettingsRow? _selectedLevel;
    private SavedStateRow? _selectedSaved;

    public NewAreasModel(BgdaExecutable exe)
    {
        _exe = exe;
        Levels.CollectionChanged += (_, _) => Edited();
        Saved.CollectionChanged += (_, _) => Edited();
        Reload();
    }

    // ═══════════════════════════════ the lists the boxes offer ═══════════════════════════════

    /// <summary>How a level uses a stock row.</summary>
    public static IReadOnlyList<NewAreasChoice> ModeChoices { get; } = new[]
    {
        new NewAreasChoice("own", "Its own row, copied from"),
        new NewAreasChoice("use", "The same as")
    };

    /// <summary>The game's rows: the default row first, then the 45 named ones in the game's order.</summary>
    public static IReadOnlyList<NewAreasChoice> StockRowChoices { get; } =
        new[] { new NewAreasChoice("default", "default") }
            .Concat(BgdaExecutable.LevelRowsStockTable.Where(r => r.Name != "default").Select(r => new NewAreasChoice(r.Name, r.Name)))
            .ToList();

    /// <summary>The acts a level's settings can name, with where a Recall potion takes the heroes.</summary>
    public static IReadOnlyList<NewAreasActChoice> LevelActChoices { get; } = new[]
    {
        new NewAreasActChoice(1, "Act 1 (Tavern)"),
        new NewAreasActChoice(2, "Act 2 (Mine Camp)"),
        new NewAreasActChoice(3, "Act 3 (swamp1)")
    };

    /// <summary>The four acts.</summary>
    public static IReadOnlyList<NewAreasActChoice> SavedActChoices { get; } = new[]
    {
        new NewAreasActChoice(1, "Act 1"), new NewAreasActChoice(2, "Act 2"),
        new NewAreasActChoice(3, "Act 3"), new NewAreasActChoice(4, "Act 4")
    };

    // ═══════════════════════════════ small helpers (static, so the checks can use them) ═══════════════════════════════

    /// <summary>"0x00100020".</summary>
    public static string HexOf(uint flags) => "0x" + flags.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>1 to 8 hex digits, with or without 0x.</summary>
    public static bool TryParseFlags(string? text, out uint flags)
    {
        flags = 0;
        var t = (text ?? "").Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        if (t.Length is < 1 or > 8 || !t.All(Uri.IsHexDigit)) return false;
        flags = uint.Parse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>"6,656".</summary>
    public static string NumberOf(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>A whole number of up to 9 digits, with commas, spaces or underscores between them allowed.</summary>
    public static bool TryParseNumber(string? text, out int n)
    {
        n = 0;
        var t = new string((text ?? "").Where(c => c is not (',' or ' ' or '_' or ' ')).ToArray());
        if (t.Length is < 1 or > 9 || !t.All(char.IsAsciiDigit)) return false;
        n = int.Parse(t, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>What a flags word says, in words: "friendly, Act 2", "hostile, Act 3, no Recall".</summary>
    public static string DescribeFlags(uint flags)
    {
        var acts = BgdaExecutable.LevelRowsActsOf(flags);
        var act = acts.Count switch
        {
            0 => "no act",
            1 => $"Act {acts[0]}",
            _ => "Acts " + string.Join(" and ", acts)
        };
        return $"{((flags & BgdaExecutable.LevelFlagPeaceful) != 0 ? "friendly" : "hostile")}, {act}" +
               ((flags & BgdaExecutable.LevelFlagNoRecall) != 0 ? ", no Recall" : "");
    }

    // ═══════════════════════════════ the texts ═══════════════════════════════

    public string Intro =>
        "A level the game doesn't know, a new GOB added to the disc, needs two things from the executable. Level settings say what " +
        "kind of area it is. Saved state makes the game keep it between visits and in the save. Each is a patch of its own, put in, " +
        "changed or taken out here, in game code nothing runs. Nothing is written until you save, and the patch notes name both.";

    public string LevelsHeading => "LEVEL SETTINGS";

    /// <summary>The paragraphs of the introductions as one text each, for the tab's More info.</summary>
    public string LevelsIntroText => string.Join("\n", LevelsIntro);

    public string SavedIntroText => string.Join("\n", SavedIntro);

    public IReadOnlyList<string> LevelsIntro { get; } = new[]
    {
        "When a level loads, the game looks its name up in a table of settings, one row for each of its levels. A name the table " +
        "doesn't hold gets the last, default row: hostile, so the heroes can attack and use feats, and Act 3. A level added here gets " +
        "settings of its own, or uses one of the game's rows as it is. Type its name as its GOB file's name without .GOB, in lower case.",
        "Friendly area: no attacking and no feats (the Town, the Tavern and the Mine Camp are friendly). The act decides where a " +
        "Recall potion takes the heroes: Act 1 the Tavern, Act 2 the Mine Camp, Act 3 swamp1. The game reads the act bits in other " +
        "places too, and what else they change isn't known. No Recall sets the row's no-Recall bit. The whole flags word is shown in " +
        "hex and can be typed: the boxes and the word stay in step.",
        $"A level that uses one of the game's rows as it is costs no room, and its boxes show that row's flags. A row of its own is " +
        $"a copy of the row it is copied from with these flags, and uses one of {BgdaExecutable.LevelRowsMostOwnRows} row slots; levels " +
        $"that ask for the same settings share one. At most {BgdaExecutable.LevelRowsMostLevels} levels fit."
    };

    public string AddLevelTip =>
        $"Adds a level: its own row copied from the default row (hostile, Act 3). At most {BgdaExecutable.LevelRowsMostLevels} levels fit.";

    public string RemoveLevelTip => "Takes the selected level out of the list; saving gives the game's own bytes back for it.";

    public string SavedHeading => "SAVED STATE";

    public IReadOnlyList<string> SavedIntro { get; } = new[]
    {
        "The game keeps a level's state (dead monsters, broken pots, opened chests, the explored automap) only for levels named in " +
        "one of its four act lists. A level in a list keeps its state between visits and in the save; a level in no list starts fresh " +
        "every time it is entered.",
        $"Each act has a fixed budget: the blocks of its levels add up to at most {NumberOf(BgdaExecutable.ActListsCap)} bytes (that " +
        $"number sizes the save file), and an act holds {BgdaExecutable.ActListsMaxLevels} levels at most. Acts 1 and 2 are full, so a " +
        "level can only be added to them by taking room from another level, which this tab doesn't do. A block is a multiple of " +
        $"{BgdaExecutable.ActListsBlockStep} bytes, at least {NumberOf(BgdaExecutable.ActListsMinBlock)}. The table below follows your edits.",
        "Once a game has stored a level, the level is rebuilt from the save and its objects.ob isn't read, so later changes to the " +
        "level's objects don't show in that game: use a save from before, or one in another act. Entering a level that is in another " +
        "act's list changes the current act and clears the state stored for the act the heroes came from.",
        "Because Acts 1 and 2 are full, a new area that the heroes reach from Act 1 or Act 2 levels can't keep its state safely with this " +
        "tab: it could only go in Act 3's or Act 4's list, and entering it would then switch the game to that act and clear the state " +
        "stored for the act the heroes came from."
    };

    /// <summary>The warning about a block that is too small (shown in the warning colour); the three outcomes are alternatives, as the sources give them.</summary>
    public string SavedWarning =>
        $"A block must be big enough for everything the level stores: its objects, the heroes, the loot and debris made while playing, " +
        $"and its marks (a block holds its size less {NumberOf(BlockOverhead)} bytes of these, then {NumberOf(AutomapBytes)} bytes of " +
        "automap). When a level's state doesn't fit its block, the game does one of these: it drops some of the loot, debris and bodies " +
        "lying about (harmless); or it stores a bad block, and entering that level again then crashes, and a save made afterwards keeps " +
        "the bad block until an act change clears it; or, with nothing it can drop, it writes past the block into the next stored " +
        "level's. The game's own levels avoid this by their margins. shells1 needed 4,876 of its 5,528 bytes after only several kills " +
        "(93 records: the level's own, the three heroes, the loot and the debris), so give a level more than you think it needs.";

    public string AddSavedTip => "Adds a level to an act's list: Act 3 with a block of 6,656 bytes. Acts 1 and 2 are full.";

    public string RemoveSavedTip => "Takes the selected level out of its act's list; saving gives the game's own bytes back for it.";

    public string ActTableHeading => "WHAT EACH ACT WOULD HOLD";

    public string FallbackText => "Use a level's own name as its name on the save/load screen when the game has none for it";

    public string FallbackNote =>
        "The save/load screen looks the level's name up in a list of 43 names and shows the text for the one it finds; for a level not " +
        "in the list the game gives \"shizniterror\". With this ticked the level's own name is the key instead. You can't see it in " +
        "the game until a new area has a save crystal.";

    // ═══════════════════════════════ the rows and the choices made ═══════════════════════════════

    public ObservableCollection<LevelSettingsRow> Levels { get; } = new();

    public ObservableCollection<SavedStateRow> Saved { get; } = new();

    public LevelSettingsRow? SelectedLevel
    {
        get => _selectedLevel;
        set
        {
            if (SetProperty(ref _selectedLevel, value)) OnPropertyChanged(nameof(CanRemoveLevel));
        }
    }

    public SavedStateRow? SelectedSaved
    {
        get => _selectedSaved;
        set
        {
            if (SetProperty(ref _selectedSaved, value)) OnPropertyChanged(nameof(CanRemoveSaved));
        }
    }

    /// <summary>The fallback switch.</summary>
    public bool OwnNameAsKey
    {
        get => _ownNameAsKey;
        set
        {
            if (SavedLocked) return;
            if (SetProperty(ref _ownNameAsKey, value)) Edited();
        }
    }

    /// <summary>One line a level in the table: what the acts would hold with the edits (empty when it can't be worked out).</summary>
    public IReadOnlyList<ActBudgetLine> ActTable { get; private set; } = Array.Empty<ActBudgetLine>();

    public bool LevelsLocked => _levelsState == LevelRowsState.Unrecognized;

    public bool SavedLocked => _savedState == ActListsState.Unrecognized;

    /// <summary>The level settings can't be put in at all (the file isn't one they can go in), though the group isn't unrecognized.</summary>
    private bool LevelsBlocked => _levelsState == LevelRowsState.Off && _levelsCantGoIn != null;

    private bool SavedBlocked => _savedState == ActListsState.Off && _savedCantGoIn != null;

    /// <summary>The Level settings group can be edited.</summary>
    public bool LevelsUsable => !LevelsLocked && !LevelsBlocked;

    /// <summary>The Saved state group can be edited.</summary>
    public bool SavedUsable => !SavedLocked && !SavedBlocked;

    public bool CanAddLevel => LevelsUsable && Levels.Count < BgdaExecutable.LevelRowsMostLevels;

    public bool CanRemoveLevel => LevelsUsable && SelectedLevel != null;

    public bool CanAddSaved => SavedUsable;

    public bool CanRemoveSaved => SavedUsable && SelectedSaved != null;

    /// <summary>Saving changes the level settings in the executable.</summary>
    public bool LevelsChanged => LevelsUsable && !LevelSettings().SequenceEqual(_loadedLevels);

    /// <summary>Saving changes the act lists in the executable.</summary>
    public bool SavedChanged =>
        SavedUsable && (_ownNameAsKey != _loadedSaved.OwnNameAsKey || !SavedLevels().SequenceEqual(_loadedSaved.Levels));

    /// <summary>Saving changes something on this tab.</summary>
    public bool Changed => LevelsChanged || SavedChanged;

    private List<LevelRowSetting> LevelSettings() => Levels.Select(r => r.Setting).ToList();

    /// <summary>The levels of the Saved state grid whose block boxes read as numbers.</summary>
    private List<ActListLevel> SavedLevels() => Saved.Select(r => r.Level).OfType<ActListLevel>().ToList();

    internal int CountLevelName(string name) => Levels.Count(r => r.Name == name);

    internal int CountSavedName(string name) => Saved.Count(r => r.Name == name);

    /// <summary>The acts the flags of the level of this name in the Level settings grid name (none, one or several), or null when it isn't there.</summary>
    internal IReadOnlyList<int>? LevelSettingsActs(string name) =>
        Levels.FirstOrDefault(r => r.Name == name) is { } row ? BgdaExecutable.LevelRowsActsOf(row.Flags) : null;

    /// <summary>Why an act can't hold what the rows put in it (over its budget or its 20 levels), or null.</summary>
    internal string? ActProblem(int act)
    {
        var row = _budget?.FirstOrDefault(b => b.Act == act);
        if (row == null) return null;
        if (row.SlotsLeft < 0)
        {
            return $"Act {act} would hold {row.Levels} levels; an act keeps {BgdaExecutable.ActListsMaxLevels} at most.";
        }

        if (row.RoomUnderCap < 0)
        {
            return $"Act {act}'s blocks would come to {NumberOf(row.Sum)} bytes, {NumberOf(-row.RoomUnderCap)} over the " +
                   $"{NumberOf(BgdaExecutable.ActListsCap)} the game allows" +
                   (act is 1 or 2 ? " (Acts 1 and 2 are full)." : ".");
        }

        return null;
    }

    // ═══════════════════════════════ loading, editing ═══════════════════════════════

    /// <summary>Reads both groups from the executable again (on opening, and after saving).</summary>
    public void Reload()
    {
        _loading = true;
        _levelsState = _exe.GetLevelRowsState(out _levelsDetail);
        _levelsCantGoIn = _levelsState == LevelRowsState.Off ? _exe.LevelRowsCantGoIn() : null;
        Levels.Clear();
        _loadedLevels = new List<LevelRowSetting>();
        if (_levelsState != LevelRowsState.Unrecognized)
        {
            _loadedLevels = _exe.GetLevelRowSettings().ToList();
            foreach (var s in _loadedLevels) Levels.Add(new LevelSettingsRow(this, s));
        }

        _savedState = _exe.GetActListsState(out _savedDetail);
        _savedCantGoIn = _savedState == ActListsState.Off ? _exe.ActListsCantGoIn() : null;
        Saved.Clear();
        _loadedSaved = ActListsSettings.None;
        if (_savedState != ActListsState.Unrecognized)
        {
            _loadedSaved = _exe.GetActListsSettings();
            foreach (var l in _loadedSaved.Levels) Saved.Add(new SavedStateRow(this, l, l));
        }

        _ownNameAsKey = _loadedSaved.OwnNameAsKey;
        _selectedLevel = null;
        _selectedSaved = null;
        _loading = false;
        Edited();
        foreach (var p in new[] { nameof(OwnNameAsKey), nameof(SelectedLevel), nameof(SelectedSaved) }) OnPropertyChanged(p);
    }

    /// <summary>A row was added, taken out or edited: everything that follows from the rows is worked out again.</summary>
    internal void Edited()
    {
        if (_loading) return;
        Recompute();
        foreach (var r in Levels) r.Refresh();
        foreach (var r in Saved) r.Refresh();
        foreach (var p in new[]
                 {
                     nameof(LevelsStatus), nameof(SavedStatus), nameof(ActTable), nameof(Changed), nameof(LevelsChanged),
                     nameof(SavedChanged), nameof(LevelsLocked), nameof(SavedLocked), nameof(LevelsUsable), nameof(SavedUsable),
                     nameof(CanAddLevel), nameof(CanRemoveLevel), nameof(CanAddSaved), nameof(CanRemoveSaved), nameof(LevelsStateText),
                     nameof(SavedStateText)
                 })
        {
            OnPropertyChanged(p);
        }
    }

    private BgdaExecutable Trial() => BgdaExecutable.FromBytes(_exe.ToArray(), _exe.FilePath);

    private void Recompute()
    {
        // the level settings: what the file would do with these rows, and the room it would have left
        _levelsProblem = null;
        _levelsRoom = null;
        if (LevelsUsable)
        {
            if (Levels.All(r => r.Problem == null) && !LevelSettings().SequenceEqual(_loadedLevels))
            {
                try
                {
                    var trial = Trial();
                    trial.SetLevelRows(LevelSettings());
                    _levelsRoom = trial.GetLevelRowsRoom();
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException)
                {
                    _levelsProblem = e.Message;
                }
            }
            else
            {
                _levelsRoom = _exe.GetLevelRowsRoom();
            }
        }

        // the acts: each one's budget with the rows put in, then what the file would do with the lists
        _budget = null;
        _savedProblem = null;
        if (SavedUsable)
        {
            var levels = SavedLevels();
            _budget = _exe.ActListsBudget(new ActListsSettings(false, levels));
            ActTable = (_budget ?? Array.Empty<ActListsBudgetRow>()).Select(b => new ActBudgetLine(
                $"Act {b.Act}", b.Levels.ToString(CultureInfo.InvariantCulture), NumberOf(b.Sum),
                b.RoomUnderCap < 0 ? $"over by {NumberOf(-b.RoomUnderCap)}" : NumberOf(b.RoomUnderCap),
                b.SlotsLeft < 0 ? $"over by {-b.SlotsLeft}" : b.SlotsLeft.ToString(CultureInfo.InvariantCulture))).ToList();
            if (Saved.All(r => r.Problem == null) && SavedChanged)
            {
                try
                {
                    Trial().SetActLists(new ActListsSettings(_ownNameAsKey, levels));
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException)
                {
                    _savedProblem = e.Message;
                }
            }
        }
        else
        {
            ActTable = Array.Empty<ActBudgetLine>();
        }
    }

    /// <summary>Adds a level (its own row copied from the default row) and selects it.</summary>
    public LevelSettingsRow? AddLevel()
    {
        if (!CanAddLevel) return null;
        var row = new LevelSettingsRow(this, null);
        Levels.Add(row);
        SelectedLevel = row;
        return row;
    }

    /// <summary>Takes the selected level out.</summary>
    public void RemoveLevel()
    {
        if (!CanRemoveLevel || SelectedLevel is not { } row) return;
        var at = Levels.IndexOf(row);
        Levels.Remove(row);
        SelectedLevel = Levels.Count == 0 ? null : Levels[Math.Min(at, Levels.Count - 1)];
    }

    /// <summary>Adds a level to Act 3's list with a block of 6,656 bytes and selects it.</summary>
    public SavedStateRow? AddSaved()
    {
        if (!CanAddSaved) return null;
        var row = new SavedStateRow(this, null, new ActListLevel(3, "", 6656));
        Saved.Add(row);
        SelectedSaved = row;
        return row;
    }

    /// <summary>Takes the selected level out of its list.</summary>
    public void RemoveSaved()
    {
        if (!CanRemoveSaved || SelectedSaved is not { } row) return;
        var at = Saved.IndexOf(row);
        Saved.Remove(row);
        SelectedSaved = Saved.Count == 0 ? null : Saved[Math.Min(at, Saved.Count - 1)];
    }

    // ═══════════════════════════════ what the tab says ═══════════════════════════════

    /// <summary>What the file has, for the top of the Level settings group.</summary>
    public string LevelsStateText
    {
        get
        {
            if (LevelsLocked) return _levelsDetail + " The level settings can't be put in, changed or taken out here, and saving leaves those bytes as they are.";
            var names = _loadedLevels.Select(l => l.Name).ToList();
            var inFile = _levelsState == LevelRowsState.On
                ? $"In this executable: {names.Count} level{(names.Count == 1 ? "" : "s")} with settings ({string.Join(", ", names)})."
                : "Not in this executable: a level name that contains none of the game's row names gets the last row, hostile and Act 3.";
            return LevelsBlocked ? inFile + " Can't be put in: " + _levelsCantGoIn : inFile;
        }
    }

    /// <summary>What saving does with the level settings, and the room that is left.</summary>
    public string LevelsStatus
    {
        get
        {
            if (!LevelsUsable) return "";
            var text = new List<string>();
            if (_levelsProblem != null)
            {
                text.Add("Can't be saved: " + _levelsProblem);
            }
            else
            {
                if (LevelsChanged)
                {
                    text.Add(Levels.Count == 0
                        ? "Saving takes the level settings out."
                        : $"Saving writes {Levels.Count} level{(Levels.Count == 1 ? "" : "s")}.");
                }

                if (_levelsRoom is { } room)
                {
                    text.Add($"Room in the patch's {BgdaExecutable.LevelRowsPoolStretches} stretches of unused game code{(LevelsChanged ? " after saving" : "")}: " +
                             $"{room.FreeBytes} of {room.TotalBytes} bytes, {room.FreeRowSlots} of {BgdaExecutable.LevelRowsMostOwnRows} rows of its own.");
                }
            }

            return string.Join(" ", text);
        }
    }

    /// <summary>What the file has, for the top of the Saved state group.</summary>
    public string SavedStateText
    {
        get
        {
            if (SavedLocked) return _savedDetail + " The act lists can't be put in, changed or taken out here, and saving leaves those bytes as they are.";
            var names = _loadedSaved.Levels.Select(l => $"{l.Name} in Act {l.Act}").ToList();
            var inFile = _savedState == ActListsState.On
                ? $"In this executable: {names.Count} level{(names.Count == 1 ? "" : "s")} added to the act lists ({string.Join(", ", names)})" +
                  (_loadedSaved.OwnNameAsKey ? ", and the save/load screen's fallback." : ".")
                : "Not in this executable: the four act lists are the game's own, so a new level starts fresh every time.";
            return SavedBlocked ? inFile + " Can't be put in: " + _savedCantGoIn : inFile;
        }
    }

    /// <summary>What saving does with the act lists.</summary>
    public string SavedStatus
    {
        get
        {
            if (!SavedUsable) return "";
            if (_savedProblem != null) return "Can't be saved: " + _savedProblem;
            if (!SavedChanged) return "";
            return Saved.Count == 0 && !_ownNameAsKey
                ? "Saving takes the act lists out."
                : $"Saving writes {Saved.Count} level{(Saved.Count == 1 ? "" : "s")}{(_ownNameAsKey ? " and the save/load screen's fallback" : "")}.";
        }
    }

    // ═══════════════════════════════ saving ═══════════════════════════════

    /// <summary>
    /// Checks both groups and says what to write (a group that is unrecognized, or unchanged, is left as it is); throws
    /// <see cref="ArgumentException"/> naming the row and the reason when a row is wrong or the file can't take them. Writes nothing.
    /// </summary>
    public NewAreasPlan Read()
    {
        IReadOnlyList<LevelRowSetting>? levels = null;
        ActListsSettings? acts = null;
        if (LevelsUsable)
        {
            foreach (var r in Levels)
            {
                if (r.Problem is { } p) throw new ArgumentException($"New Areas tab, level settings, {r.Label}: {p}");
            }

            if (LevelsChanged)
            {
                var wanted = LevelSettings();
                if (_exe.LevelRowsProblem(wanted) is { } why) throw new ArgumentException("New Areas tab, level settings: " + why);
                levels = wanted;
            }
        }

        if (SavedUsable)
        {
            foreach (var r in Saved)
            {
                if (r.Problem is { } p) throw new ArgumentException($"New Areas tab, saved state, {r.Label}: {p}");
            }

            if (SavedChanged)
            {
                var wanted = new ActListsSettings(_ownNameAsKey, SavedLevels());
                if (_exe.ActListsProblem(wanted) is { } why) throw new ArgumentException("New Areas tab, saved state: " + why);
                acts = wanted;
            }
        }

        return new NewAreasPlan(levels, acts);
    }

    /// <summary>
    /// Writes what <see cref="Read"/> said into the executable: the level settings, then the act lists, each only when it changed.
    /// All or nothing: both are tried on a copy of the executable first, and only when both go in are they written to it, so a refusal
    /// of the second leaves the executable as it was. Throws <see cref="InvalidOperationException"/> or <see cref="ArgumentException"/>
    /// when the file can't take them.
    /// </summary>
    public void Apply(NewAreasPlan plan)
    {
        if (plan.IsEmpty) return;
        var trial = Trial();
        if (plan.Levels is { } tryLevels) trial.SetLevelRows(tryLevels);
        if (plan.Acts is { } tryActs) trial.SetActLists(tryActs);
        // the same writes on the same bytes: they go in as they did on the copy
        if (plan.Levels is { } levels) _exe.SetLevelRows(levels);
        if (plan.Acts is { } acts) _exe.SetActLists(acts);
    }
}
