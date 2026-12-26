// ═══════════════════════════════════════════════════════════════════════════════
// COMPLETE FILE — replace WorldExplorer/WorldExplorer/ExecutableEditorWindow.xaml.cs
//
// Tabs: XP per Level, Starting Stats, Feats & Spells, Items, Monster HP, Three Players, Enhancements, New Areas, Story Flags.
// A bad value in ANY tab aborts the save with a message; nothing is written.
//
// Items (Views/ItemEditorView, ItemEditorModel): weapons, armour and other items, their models,
// the shops, materials, stance weights, the enchant glow and the random-loot lists, written all
// together (BgdaExecutable.ApplyItemEdits). The names the game shows are in GTEXT.LMP, found next
// to the executable or in the data folder of the settings; changed names are saved to it after
// the executable. Items can be added after the game's own on three-player executables (the patch
// frees the room), so three players can't be turned off while there are any. Corrosive and
// Corrosive Burst put the Corrosive patch in the executable; their names go in GTEXT.LMP and the
// item card's acid drop in INVENTRY.LMP (found like GTEXT.LMP), saved after the executable. The In levels
// page has the ItemProp fix, which lets an ItemProp object in a level be the item its item= property names;
// the file saved (or opened) here is the one the level view checks ItemProp objects against.
//
// Three Players: switches the three-player patch (ADRIANNA28) on or off,
// updates an older three-player build (ADRIANNA27 to 19) to ADRIANNA28 on
// save, edits its balance / marker colours / small map, and edits the difficulty
// scaling for every player count (BgdaExecutable.ThreePlayer.cs / .Difficulty.cs).
// With three players, any player can take a free panel of the inventory or a shop; the join
// prompt's text without a player number (PlayerAnyEnter, ThreePlayerTexts) goes in the Items tab's
// GTEXT.LMP when you save with three players on, and comes out with them off.
// With three players on, 'Custom HUD layout' puts in the HUD layout patch: each player's
// health / mana / XP panel, potion / ammo icons, gold and skill bar moved and resized in
// three-player games (BgdaExecutable.HudLayout.cs); clearing the box takes it out again. Its grid
// starts at the default layout (player 1 left, player 2 in the middle, player 3 right, every skill
// bar an L with its text on the right), which 'Restore three-player defaults' brings back; 0, 0, 100
// everywhere is the game's own places. A skill bar row's Mirrored box turns that bar round (text on
// the left, as the game draws player 2's). A file with the patch's first version opens with its
// layout (player 2's bar mirrored) and is brought up to date when saved.
// With three players on, a second box (ticked by default) also puts player 3 in the
// game's own cutscenes when you save: only those cutscene entries of the game's GOB
// files change (ThreePlayerCutscenes, found like GTEXT.LMP). Turning three players
// off offers to put the game's own cutscenes back when one with player 3 needs ADRIANNA26.
//
// Enhancements (Views/EnhancementsView, EnhancementsModel): additions that work with or without
// three players, each on or off by itself. The borrowed spells (Xantam's Fire, Sorcerer's Blood and
// Xantam's Orbs for Adrianna; Power Attack, Blade Barrier, Antimagic Field and Righteous Might for Kromlech) go into game
// code nothing runs (BgdaExecutable.BorrowedSpells.cs); they are written before the Three Players tab's
// change, so that can switch three players underneath them. Their names go in GTEXT.LMP (the Items tab's
// copy, one save for both) and their icons in ICONS.LMP (found like GTEXT.LMP), saved after the
// executable; Power Attack's and Sorcerer's Blood's names (and Power Attack's icon) are the game's own,
// and Power Attack's mana is its record's on Feats & Spells.
//
// New Areas (Views/NewAreasView, NewAreasModel): what a new level (a GOB added to the disc) needs from the executable. Level settings
// (BgdaExecutable.LevelRows.cs): a settings row for the level's name (friendly area, act, no Recall, area level); Saved
// state (BgdaExecutable.ActLists.cs): the level in an act's list, so its state is kept between visits and in the save, with room from the act's own
// levels in Acts 1 and 2 (BgdaExecutable.ActListsRoom.cs), and the save/load screen's fallback name. NewAreasModel.Read checks both before the file name is asked for; Apply writes them once it is chosen, after
// every other tab's patch, both or neither. The level settings use 15 stretches of pool 3 that no other patch uses; the act lists use
// one of three stretches of pool 4 that More shop items' texts may take too (each skips a stretch the other holds), so going last means
// the act lists are placed in what the other tabs have left, and are checked against the file the others have made. A group the
// file's bytes don't match is shown as such and left alone.
//
// Story Flags (Views/StoryFlagsView, StoryFlagsModel): more story flags (BgdaExecutable.MoreFlags.cs, moreflags.py "flags2"), up to 45
// with names of their own after the game's 115, kept in the save. StoryFlagsModel.Read checks the names before the file name is asked
// for; Apply writes them once it is chosen, after the Enhancements tab's feats (which leave its eight stretches of the feats pool
// alone while it is in). The level check, the dialogue editor and the Code view read the names from the file saved here.
//
// XP per Level: the game's 40 levels (after level 40 it keeps 99,999,999, which no one reaches).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JetBlackEngineLib.Data.CutScenes;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;
using Microsoft.Win32;
using WorldExplorer.Themes;
using WorldExplorer.Views;

namespace WorldExplorer;

public partial class ExecutableEditorWindow : Window
{
    public sealed class XpRow
    {
        public int Level { get; init; }
        public string Xp { get; set; } = "";
    }

    public sealed class StatRow
    {
        public string ClassName { get; init; } = "";
        public string STR { get; set; } = "";
        public string INT { get; set; } = "";
        public string WIS { get; set; } = "";
        public string DEX { get; set; } = "";
        public string CON { get; set; } = "";
        public string CHA { get; set; } = "";

        public string[] All => new[] { STR, INT, WIS, DEX, CON, CHA };
    }

    public sealed class FeatRow
    {
        public int Index { get; init; }
        public string Name { get; init; } = "";
        public bool DamageIsEditable { get; init; }
        /// <summary>Name annotated so the grid shows which spells have live damage.</summary>
        public string DisplayName => DamageIsEditable ? Name + "  \u2605" : Name;
        public string Energy { get; set; } = "";
        public string PerSecond { get; set; } = "";
        public string DamageMin { get; set; } = "";
        public string DamageMax { get; set; } = "";
        public string GlowR { get; set; } = "";
        public string GlowG { get; set; } = "";
        public string GlowB { get; set; } = "";
        public string LightR { get; set; } = "";
        public string LightG { get; set; } = "";
        public string LightB { get; set; } = "";
        public string Coefficient { get; set; } = "";
    }

    /// <summary>
    /// Difficulty factors used by the Monster HP predictions. One instance per window,
    /// filled from the executable and updated live from the difficulty scaling grid on
    /// the Three Players tab. Index 0 = Easy ... 3 = Extreme.
    /// </summary>
    public sealed class DifficultyModel
    {
        public float[] Hp { get; } = { 0.7f, 1.0f, 1.3f, 1.3f };
        public float[] Level { get; } = { 0f, 0f, 0f, 30f };
        public float[] Boss { get; } = { 0.7f, 1.0f, 1.3f, 5.0f };
    }

    /// <summary>A row of the difficulty scaling grid (Three Players tab).</summary>
    public sealed class DifficultyRow : INotifyPropertyChanged
    {
        public int Index { get; init; }
        public string Name { get; init; } = "";

        private string _hp = "", _damage = "", _level = "", _boss = "";
        public string Hp { get => _hp; set => Set(ref _hp, value, nameof(Hp)); }
        public string Damage { get => _damage; set => Set(ref _damage, value, nameof(Damage)); }
        public string Level { get => _level; set => Set(ref _level, value, nameof(Level)); }
        public string Boss { get => _boss; set => Set(ref _boss, value, nameof(Boss)); }

        private void Set(ref string field, string value, string name)
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>A row of the HUD layout grid (Three Players tab): one part of one player's HUD.</summary>
    public sealed class HudRow : INotifyPropertyChanged
    {
        public int PlayerIndex { get; init; }
        public HudPart PartKind { get; init; }
        public string Player => $"Player {PlayerIndex + 1}";
        public string Part => BgdaExecutable.HudPartName(PartKind);

        private string _x = "", _y = "", _size = "";
        private bool _mirrored;
        public string X { get => _x; set => Set(ref _x, value, nameof(X)); }
        public string Y { get => _y; set => Set(ref _y, value, nameof(Y)); }
        public string Size { get => _size; set => Set(ref _size, value, nameof(Size)); }

        /// <summary>Skill bar rows only: text on the left of the boxes, the row running left (the game's player 2).</summary>
        public bool CanMirror => PartKind == HudPart.Skills;
        public bool Mirrored
        {
            get => _mirrored;
            set
            {
                if (_mirrored == value) return;
                _mirrored = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Mirrored)));
            }
        }

        public void Show(HudLayout layout)
        {
            var p = layout[PlayerIndex, PartKind];
            X = p.OffsetX.ToString(CultureInfo.InvariantCulture);
            Y = p.OffsetY.ToString(CultureInfo.InvariantCulture);
            Size = p.SizePercent.ToString(CultureInfo.InvariantCulture);
            Mirrored = CanMirror && layout.IsSkillBarMirrored(PlayerIndex);
        }

        private void Set(ref string field, string value, string name)
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A row in the Monster HP tab. Implements INotifyPropertyChanged so the four
    /// predicted-HP columns refresh as soon as the user edits the multiplier (or the
    /// difficulty scaling on the Three Players tab).
    /// </summary>
    public sealed class MonsterRow : INotifyPropertyChanged
    {
        // ── HP model, derived from the executable and verified against in-game saves ──
        //   HP = (rand%6 + 12) x ((f07 + levelBonus + 2.33) x 0.3) x (f12 x difficulty)
        // Difficulty dispatch at 0x0010D7C4 (stock; editable on the Three Players tab):
        //   Easy x0.7 | Normal x1.0 | Hard x1.3 | Extreme x1.3 AND f07 += 30
        // Predictions using the default f07 (1.0) reproduce measured values exactly for
        // Kobold (4-5 / 5-8 / 7-11 / 77-110) and closely for SmallSpider. A few monsters
        // carry a higher f07 (Slime measured 3.0), so estimates for those read low.
        private const float RollMin = 12f, RollMax = 17f;
        private const float StatBase = 2.33f, StatScale = 0.3f;
        private const float DefaultF07 = 1f;
        // Bosses that write HP directly are scaled by a SEPARATE table (0x0012C930),
        // where Extreme is 5.0 rather than 1.3. Verified against Eldrith (literal 1500):
        // measured 1128 / 1508 / 2010 / 7500, the last read exactly from memory.
        //
        // That routine also applies a x1.7 CO-OP multiplier when the player count is 2,
        // stacked on top of the difficulty scalar. Confirmed live: Eldrith in 2-player
        // Extreme read exactly 12750 = 1500 x 5.0 x 1.7. The columns below show
        // SINGLE-PLAYER values; multiply by 1.7 for two players.
        // The scaling factors themselves come from Model (stock: boss 0.7/1/1.3/5).
        public DifficultyModel Model { get; init; } = new();

        public MonsterHp Source { get; init; } = null!;
        public string Name { get; init; } = "";
        public string KindText { get; init; } = "";
        public string Resistances { get; init; } = "";
        public string Notes { get; init; } = "";

        private string _multiplier = "";
        public string Multiplier
        {
            get => _multiplier;
            set
            {
                if (_multiplier == value) return;
                _multiplier = value;
                OnChanged(nameof(Multiplier));
                RefreshPredictions();
            }
        }

        /// <summary>Re-evaluates the four predicted-HP columns.</summary>
        public void RefreshPredictions()
        {
            OnChanged(nameof(EasyHp));
            OnChanged(nameof(NormalHp));
            OnChanged(nameof(HardHp));
            OnChanged(nameof(ExtremeHp));
        }

        public string EasyHp    => Predict(0);
        public string NormalHp  => Predict(1);
        public string HardHp    => Predict(2);
        public string ExtremeHp => Predict(3);

        private string Predict(int difficulty)
        {
            // Bosses write HP straight to the entity, overriding the stat routine, so
            // the value is the same on every difficulty.
            if (Source.Kind == MonsterHpKind.DirectHp)
            {
                if (!int.TryParse(_multiplier, NumberStyles.Integer,
                                  CultureInfo.InvariantCulture, out var flat) || flat <= 0)
                    return "";
                return ((int)(flat * Model.Boss[difficulty]))
                       .ToString(CultureInfo.InvariantCulture);
            }

            if (!float.TryParse(_multiplier, NumberStyles.Float,
                                CultureInfo.InvariantCulture, out var mult) || mult <= 0f)
                return "";
            var f07 = DefaultF07 + Model.Level[difficulty];
            var factor = (f07 + StatBase) * StatScale * mult * Model.Hp[difficulty];
            var lo = (int)(RollMin * factor);
            var hi = (int)(RollMax * factor);
            if (hi < 1) hi = 1;
            if (lo < 1) lo = 1;
            return lo == hi ? lo.ToString(CultureInfo.InvariantCulture)
                            : $"{lo}-{hi}";
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private readonly BgdaExecutable _exe;

    /// <summary>The setting (Settings, Executable Tuning) that has Save As… offer to save patch notes.</summary>
    public const string PatchNotesSetting = "Tuning.PatchNotes";

    /// <summary>The executable as it was opened, before any edit: what the patch notes count changes from.</summary>
    private readonly byte[] _openedBytes;
    private readonly List<XpRow> _xpRows;
    private readonly List<StatRow> _statRows;
    private readonly List<FeatRow> _featRows;
    private readonly BgdaMonsters _monsters;
    private readonly List<MonsterRow> _monsterRows;
    private readonly DifficultyModel _difficultyModel = new();
    private readonly List<DifficultyRow> _difficultyRows;
    private readonly bool _difficultyEditable;
    private readonly List<HudRow> _hudRows;
    private readonly ItemEditorModel _items;
    private readonly EnhancementsModel _enhancements;
    private readonly NewAreasModel _newAreas;
    private readonly StoryFlagsModel _storyFlags;

    /// <summary>Where the game's files are looked for: next to the executable, then the data folder in Settings.</summary>
    private readonly string?[] _gameFolders;

    /// <summary>What each cutscene with player 3 is in the game's GOB files (Three Players tab).</summary>
    private List<ThreePlayerCutsceneStatus> _cutscenes = new();

    public ExecutableEditorWindow(BgdaExecutable exe)
    {
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);
        _exe = exe;
        _openedBytes = exe.ToArray();
        ShowVersion();
        _gameFolders = new[] { System.IO.Path.GetDirectoryName(_exe.FilePath), App.Settings.Get("Files.DataPath", "") };

        var xp = _exe.GetXpTable();
        _xpRows = xp.Select((v, i) => new XpRow { Level = i + 1, Xp = v.ToString() }).ToList();
        xpGrid.ItemsSource = _xpRows;

        var stats = _exe.GetStatsTable();
        _statRows = new List<StatRow>();
        for (var c = 0; c < BgdaExecutable.StatsClassCount; c++)
        {
            _statRows.Add(new StatRow
            {
                ClassName = BgdaExecutable.ClassNames[c],
                STR = stats[c, 0].ToString(),
                INT = stats[c, 1].ToString(),
                WIS = stats[c, 2].ToString(),
                DEX = stats[c, 3].ToString(),
                CON = stats[c, 4].ToString(),
                CHA = stats[c, 5].ToString()
            });
        }

        statsGrid.ItemsSource = _statRows;

        _featRows = _exe.GetFeatSpells().Select(f => new FeatRow
        {
            Index = f.Index,
            Name = f.Name,
            DamageIsEditable = f.DamageIsEditable,
            Energy = FormatEnergy(f.EnergyCost),
            PerSecond = f.EnergyPerSecond.ToString("0.##"),
            DamageMin = f.DamageMin.ToString(),
            DamageMax = f.DamageMax.ToString(),
            GlowR = f.GlowR.ToString(),
            GlowG = f.GlowG.ToString(),
            GlowB = f.GlowB.ToString(),
            LightR = f.LightR.ToString(),
            LightG = f.LightG.ToString(),
            LightB = f.LightB.ToString(),
            Coefficient = FormatEnergy(f.Coefficient)
        }).ToList();
        featGrid.ItemsSource = _featRows;

        // ── Items tab: the names and model files come from the game's data folder when they can be found ──
        _items = new ItemEditorModel(_exe);
        itemsView.DataContext = _items;
        _items.PropertyChanged += (_, e) =>
        {
            // added items keep three players on: the Three Players tab says so as soon as there are any
            if (e.PropertyName == nameof(ItemEditorModel.AddedCount) && threePlayerStatus is not null) UpdateThreePlayerStatus();
        };
        if (_items.IsSupported)
        {
            if (ItemEditorModel.FindGameFile("GTEXT.LMP", _gameFolders) is { } gtext)
                ItemEditorView.TryLoadNames(_items, gtext, this, quiet: true);
            if (ItemEditorModel.FindGameFile("EQUIPMNT.LMP", _gameFolders) is { } equipment)
                ItemEditorView.TryLoadEquipment(_items, equipment, this, quiet: true);
            if (ItemEditorModel.FindGameFile("INVENTRY.LMP", _gameFolders) is { } inventry)
                ItemEditorView.TryLoadInventry(_items, inventry, this, quiet: true);
        }

        // ── Enhancements tab: its names share the Items tab's GTEXT.LMP; ICONS.LMP is found the same way ──
        _enhancements = new EnhancementsModel(_exe, () => _items.Names);
        enhancementsView.DataContext = _enhancements;
        _items.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ItemEditorModel.Names)) _enhancements.NamesReloaded();
            if (e.PropertyName == nameof(ItemEditorModel.Names) && threePlayerStatus is not null) UpdateThreePlayerStatus();
        };
        if (ItemEditorModel.FindGameFile("ICONS.LMP", _gameFolders) is { } icons)
            EnhancementsView.TryLoadIcons(_enhancements, icons, this, quiet: true);

        // ── New Areas tab: level settings and saved state for new levels, read from the executable itself ──
        _newAreas = new NewAreasModel(_exe);
        newAreasView.DataContext = _newAreas;

        // ── Story Flags tab: more story flags, read from the executable itself ──
        _storyFlags = new StoryFlagsModel(_exe);
        storyFlagsView.DataContext = _storyFlags;

        _monsters = BgdaMonsters.Open(exe.FilePath);
        _monsterRows = _monsters.GetMonsters().Select(mon => new MonsterRow
        {
            Model      = _difficultyModel,
            Source     = mon,
            Name       = mon.Name,
            Multiplier = mon.Kind == MonsterHpKind.DirectHp
                ? (mon.DirectHp?.ToString(CultureInfo.InvariantCulture) ?? "")
                : (mon.Multiplier.HasValue
                    ? mon.Multiplier.Value.ToString("0.####", CultureInfo.InvariantCulture)
                    : ""),
            Resistances = BgdaMonsters.DescribeResistances(mon.ResistMask),
            KindText   = mon.Kind switch
            {
                MonsterHpKind.Immediate   => "Editable",
                MonsterHpKind.DirectHp    => "Editable (HP)",
                MonsterHpKind.Global      => "Global",
                _                         => "MultiBranch"
            },
            Notes      = mon.Kind switch
            {
                MonsterHpKind.Immediate => $"multiplier — patch at 0x{_monsters.PatchOffsetInFile(mon):X6}",
                MonsterHpKind.DirectHp  => $"fixed HP, overrides the formula — patch at 0x{_monsters.PatchOffsetInFile(mon):X6}",
                MonsterHpKind.Global    => "shared global value — read-only here",
                _                       => $"{mon.BranchCount} runtime branches — read-only here"
            }
        }).ToList();
        monsterGrid.ItemsSource = _monsterRows;

        // ── Three Players tab ──
        var tpState = _exe.GetThreePlayerState();
        var tpOn = tpState is ThreePlayerState.On or ThreePlayerState.Outdated;
        threePlayerCheck.IsChecked = tpOn;
        threePlayerCheck.IsEnabled = tpState != ThreePlayerState.Unrecognized;
        ShowThreePlayerSettings(tpOn
            ? _exe.GetThreePlayerSettings()
            : BgdaExecutable.DefaultThreePlayerSettings());
        threePlayerCutscenesCheck.ToolTip = CutscenesToolTip();
        RefreshCutscenes();

        var hudState = _exe.GetHudLayoutState();
        var hudIn = hudState is HudLayoutState.On or HudLayoutState.Outdated;
        var hudLayout = hudIn ? _exe.GetHudLayout() : HudLayout.Default;
        _hudRows = new List<HudRow>();
        for (var p = 0; p < HudLayout.Players; p++)
        {
            foreach (var part in HudLayout.Parts)
            {
                var row = new HudRow { PlayerIndex = p, PartKind = part };
                row.Show(hudLayout);
                _hudRows.Add(row);
            }
        }

        hudGrid.ItemsSource = _hudRows;
        hudLayoutCheck.IsChecked = hudIn;
        UpdateThreePlayerStatus();

        var difficultyState = _exe.GetDifficultyState();
        _difficultyEditable = difficultyState != DifficultyCodeState.Unrecognized;
        var scaling = _difficultyEditable ? _exe.GetDifficultyScaling() : BgdaExecutable.StockDifficulty();
        _difficultyRows = Enumerable.Range(0, 4).Select(i => new DifficultyRow
        {
            Index = i,
            Name = BgdaExecutable.DifficultyNames[i],
            Hp = Format(scaling.MonsterHp[i]),
            Damage = Format(scaling.MonsterDamage[i]),
            Level = Format(scaling.LevelBonus[i]),
            Boss = Format(scaling.BossHp[i])
        }).ToList();
        foreach (var row in _difficultyRows) row.PropertyChanged += (_, _) => RefreshMonsterPredictions();
        difficultyGrid.ItemsSource = _difficultyRows;
        difficultyGrid.IsReadOnly = !_difficultyEditable;
        difficultyStockButton.IsEnabled = _difficultyEditable;
        UpdateDifficultyStatus();
        RefreshMonsterPredictions();
    }

    /// <summary>A US executable: the top of the window says what works on it, and the feats can be read but not changed.</summary>
    private void ShowVersion()
    {
        if (_exe.Version != BgdaVersion.Us) return;
        versionHelp.Text = "Changes the US game's executable (SLUS-200.35). Keep a backup of your original.";
        versionHelp.More =
            "Edits the US game's executable (NTSC SLUS-200.35). These work on it: XP per level, starting stats, items, shops and loot, monster HP, " +
            "difficulty (at the end of the Three Players tab), new areas, story flags, the ItemProp fix (Items, In levels), and the new spiders, " +
            "Shadows and Background Characters Keep Moving (Enhancements). The feats and spells, three players, the other Enhancements and the Items tab's other patches are for the EU " +
            "version (SLES-506.72) so far, and are switched off here.\n" +
            "Stats and XP apply to NEW characters and future level-ups; items, shops and loot to every game, saved ones too. Save writes a modified " +
            "executable. Only WorldExplorer should change that file afterwards: to go on editing it, open it here again.\n" + BgdaExecutable.UsStateRoomNote;
        featsProblem.Text = _exe.FeatsProblem();
        featsProblem.Visibility = Visibility.Visible;
        featGrid.IsReadOnly = true;
    }

    /// <summary>Shortest text that reads back as the same float (0.7, 1.3, 2.4 ...).</summary>
    private static string Format(float value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Trims trailing zeros: 10.0 shows as "10", 0.25 stays "0.25".</summary>
    private static string FormatEnergy(float value) => value.ToString("0.####");

    private void SaveAs_Click(object sender, RoutedEventArgs e)
    {
        CommitGrid(xpGrid);
        CommitGrid(statsGrid);
        CommitGrid(featGrid);
        CommitGrid(monsterGrid);
        CommitGrid(difficultyGrid);
        newAreasView.CommitEdits();

        var wantThreePlayers = threePlayerCheck.IsChecked == true;
        ThreePlayerSettings? threePlayerSettings;
        HudLayout? hudLayout;
        DifficultyScaling? difficulty;
        IReadOnlyDictionary<BorrowedSpell, BorrowedSpellSettings> spells;
        NewAreasPlan newAreas;
        IReadOnlyList<string>? storyFlags;
        try
        {
            // the Three Players and Enhancements tabs are only read and checked here; they are applied
            // once a file name has been chosen, so cancelling leaves the loaded executable as it was
            threePlayerSettings = wantThreePlayers ? ReadThreePlayerSettings() : null;
            hudLayout = wantThreePlayers && hudLayoutCheck.IsChecked == true ? ReadHudLayout() : null;
            difficulty = _difficultyEditable ? ReadDifficulty() : null;
            spells = _enhancements.ReadSpells();

            ApplyXpEdits();
            ApplyStatEdits();
            if (_exe.FeatsProblem() is null) ApplyFeatEdits();
            ApplyMonsterEdits();
            _items.Apply(); // checks every item box, then writes them all or none
            newAreas = _newAreas.Read(); // after the Items tab's writes, so it is checked against the file they have made
            storyFlags = _storyFlags.Read();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, "Invalid value",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return; // nothing written to disk
        }

        var dialog = new SaveFileDialog
        {
            Filter = "PS2 Executable|SLES_506.72;SLUS_200.35;*.*|All Files|*.*",
            FileName = System.IO.Path.GetFileName(_exe.FilePath)
        };
        if (dialog.ShowDialog(this) != true) return;

        var stateBefore = _exe.GetThreePlayerState();
        try
        {
            // Enhancements first: they live where the three-player patch never writes, and an old test
            // version that needs three players is updated before they can be turned off
            _enhancements.ApplySpells(spells);
            ApplyThreePlayers(wantThreePlayers, threePlayerSettings);
            if (wantThreePlayers) ApplyHudLayout(hudLayout);
            if (difficulty is not null) _exe.SetDifficultyScaling(difficulty);
            // the story flags after the feats: these leave its stretches alone while it is in, and it checks they are free
            _storyFlags.Apply(storyFlags);
            // last: the New Areas tab's level settings (pool 3 stretches no other patch uses) and act lists (pool 4 stretches that More
            // shop items' texts may also use, each skipping what the other holds) go in after everything else has been written, both or neither
            _newAreas.Apply(newAreas);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "Executable Tuning",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return; // nothing written to disk
        }

        try
        {
            _exe.Save(dialog.FileName);
            WriteMonsterEdits(dialog.FileName);
        }
        catch (UsConversionException ex)
        {
            // (a change to a US executable that can't be carried over to it: the pages leave none open, so this names it for a report)
            MessageBox.Show(this, ex.Message, "Executable Tuning", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        App.Settings[LevelItemPropCheck.ExecutableSetting] = dialog.FileName; // what the level view checks ItemProp objects against
        App.SaveSettings();
        _items.RoomChanged(); // three players turned on make room for added items
        UpdateThreePlayerStatus();
        UpdateDifficultyStatus();
        var namesSaved = (_items.NamesNeedSaving || _enhancements.NamesPending || ThreePlayerTextsPending) && SaveNames();
        var iconsSaved = _items.InventryNeedsSaving && SaveInventry();
        var spellIconsSaved = _enhancements.IconsNeedSaving && SaveSpellIcons();
        var enhancements = _enhancements.FilesNote(namesSaved);
        _enhancements.Reload();
        _newAreas.Reload();
        _storyFlags.Reload();
        var flagsNote = StoryFlagsModel.SavedNote(storyFlags);
        var cutscenes = UpdateGameCutscenes(wantThreePlayers, stateBefore);
        var others = new List<string>();
        if (namesSaved) others.Add("GTEXT.LMP");
        if (iconsSaved) others.Add("INVENTRY.LMP");
        if (spellIconsSaved) others.Add("ICONS.LMP");
        var corrosive = _items.CorrosiveFilesNote();
        var wisdomCharisma = _items.WisdomCharismaFilesNote();
        var whoMayUse = _items.WhoMayUseFilesNote();
        var joinText = ThreePlayerTextsNote();
        var patchNotes = App.Settings.Get(PatchNotesSetting, false)
            ? SavePatchNotes(dialog.FileName, OtherFilesSaved(namesSaved, iconsSaved, spellIconsSaved),
                new[] { corrosive, wisdomCharisma, whoMayUse, joinText, enhancements, flagsNote, cutscenes }.OfType<string>().ToList())
            : null;
        MessageBox.Show(this,
            "Saved. Replace the executable in your game image with this file " +
            (others.Count > 0 ? $"and {Join(others)} with the one{(others.Count > 1 ? "s" : "")} you saved " : "") +
            "(keep your originals as a backup). Stats and XP affect new characters and future level-ups; " +
            "items, shops and loot every game." +
            (corrosive is null ? "" : "\n\n" + corrosive) +
            (wisdomCharisma is null ? "" : "\n\n" + wisdomCharisma) +
            (whoMayUse is null ? "" : "\n\n" + whoMayUse) +
            (joinText is null ? "" : "\n\n" + joinText) +
            (enhancements is null ? "" : "\n\n" + enhancements) +
            (flagsNote is null ? "" : "\n\n" + flagsNote) +
            (cutscenes is null ? "" : "\n\n" + cutscenes) +
            (patchNotes is null ? "" : $"\n\nPatch notes saved to {patchNotes}."),
            "Executable Tuning", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>The names, item icons and spell icons files Save As… has just saved, for the patch notes.</summary>
    private List<PatchNotesFile> OtherFilesSaved(bool names, bool icons, bool spellIcons)
    {
        var files = new List<PatchNotesFile>();
        if (names) files.Add(new PatchNotesFile("GTEXT.LMP", "the item, spell and other names the game shows", _items.NamesPath));
        if (icons) files.Add(new PatchNotesFile("INVENTRY.LMP", "the item card's icons", _items.InventryPath));
        if (spellIcons) files.Add(new PatchNotesFile("ICONS.LMP", "the HUD's spell icons", _enhancements.IconsPath));
        return files;
    }

    /// <summary>
    /// Compares the executable just saved at <paramref name="savedPath"/> (monster HP included) with the one opened, and
    /// saves the patch notes where the user says. The path they were saved to, or null when they weren't.
    /// </summary>
    private string? SavePatchNotes(string savedPath, IReadOnlyList<PatchNotesFile> otherFiles, IReadOnlyList<string> notes)
    {
        var now = DateTime.Now;
        string text;
        try
        {
            var saved = File.ReadAllBytes(savedPath);
            var comparison = BgdaPatchNotes.Compare(
                BgdaExecutable.FromBytes((byte[])_openedBytes.Clone(), _exe.FilePath),
                BgdaExecutable.FromBytes((byte[])saved.Clone(), savedPath),
                BgdaMonsters.FromBytes(_openedBytes, _exe.FilePath), BgdaMonsters.FromBytes(saved, savedPath));
            text = BgdaPatchNotes.ToMarkdown(comparison, new PatchNotesInfo
            {
                Date = now,
                SavedPath = savedPath,
                SavedBytes = saved,
                OpenedPath = _exe.FilePath,
                OpenedIsOriginal = _exe.IsUsDiscFile || BgdaPatchNotes.IsOriginalGame(_openedBytes),
                Version = _exe.Version,
                OtherFiles = otherFiles,
                Notes = notes
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            MessageBox.Show(this, "The patch notes couldn't be made: " + ex.Message, "Executable Tuning",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save the patch notes",
            Filter = "Patch notes (Markdown)|*.md|Text|*.txt|All Files|*.*",
            FileName = $"{System.IO.Path.GetFileName(savedPath)} patch notes {now:yyyy-MM-dd}.md"
        };
        if (System.IO.Path.GetDirectoryName(savedPath) is { } folder && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return null;

        try
        {
            File.WriteAllText(dialog.FileName, text, new UTF8Encoding(false));
            return dialog.FileName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "The patch notes couldn't be saved: " + ex.Message, "Executable Tuning",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    /// <summary>"a", "a and b", "a, b and c".</summary>
    private static string Join(IReadOnlyList<string> names) =>
        names.Count < 2 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

    /// <summary>Saves ICONS.LMP with the borrowed spells' icons added or taken out (Enhancements tab) where the user says; false when not saved.</summary>
    private bool SaveSpellIcons()
    {
        byte[] bytes;
        try
        {
            bytes = _enhancements.IconsToSave();
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message + " ICONS.LMP wasn't saved.", "Executable Tuning", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save the HUD's spell icons (ICONS.LMP)",
            Filter = "Spell icons|ICONS.LMP|All Files|*.*",
            FileName = "ICONS.LMP"
        };
        if (_enhancements.IconsPath is { } loaded && System.IO.Path.GetDirectoryName(loaded) is { } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return false;

        File.WriteAllBytes(dialog.FileName, bytes);
        _enhancements.IconsSaved(bytes, dialog.FileName);
        return true;
    }

    /// <summary>Saves INVENTRY.LMP with the acid drop added or taken out (Items tab, Corrosive page) where the user says; false when not saved.</summary>
    private bool SaveInventry()
    {
        byte[] bytes;
        try
        {
            bytes = _items.InventryToSave();
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message + " INVENTRY.LMP wasn't saved.", "Executable Tuning", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save the item card's icons (INVENTRY.LMP)",
            Filter = "Inventory pictures|INVENTRY.LMP|All Files|*.*",
            FileName = "INVENTRY.LMP"
        };
        if (_items.InventryPath is { } loaded && System.IO.Path.GetDirectoryName(loaded) is { } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return false;

        File.WriteAllBytes(dialog.FileName, bytes);
        _items.InventrySaved(bytes, dialog.FileName);
        return true;
    }

    /// <summary>Puts the changed item names in GTEXT.LMP and saves it where the user says; false when not saved.</summary>
    private bool SaveNames()
    {
        try
        {
            _items.ApplyNames();
            _enhancements.ApplyNames();
            ApplyThreePlayerTexts();
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(this, ex.Message + " The names weren't saved.", "Invalid value", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save the item and spell names (GTEXT.LMP)",
            Filter = "Game text|GTEXT.LMP|All Files|*.*",
            FileName = "GTEXT.LMP"
        };
        if (_items.NamesPath is { } loaded && System.IO.Path.GetDirectoryName(loaded) is { } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return false;

        var bytes = _items.Names!.ToArray();
        File.WriteAllBytes(dialog.FileName, bytes);
        _items.NamesSaved(GameText.Read(bytes), dialog.FileName);
        return true;
    }

    /// <summary>
    /// GTEXT.LMP has to change for the three-player join prompt (ADRIANNA27 and later): its text goes in while three players are on
    /// and it lacks it, and comes out while they are off and it has it.
    /// </summary>
    private bool ThreePlayerTextsPending =>
        _items.Names is { } names && _exe.GetThreePlayerState() switch
        {
            ThreePlayerState.On or ThreePlayerState.Outdated => !ThreePlayerTexts.HasTexts(names),
            ThreePlayerState.Off => ThreePlayerTexts.HasAny(names),
            _ => false
        };

    private void ApplyThreePlayerTexts()
    {
        if (_items.Names is not { } names || !ThreePlayerTextsPending) return;
        if (_exe.GetThreePlayerState() == ThreePlayerState.Off) ThreePlayerTexts.RemoveTexts(names);
        else ThreePlayerTexts.AddTexts(names);
    }

    /// <summary>After saving: what the game will show without the join text, or null when nothing.</summary>
    private string? ThreePlayerTextsNote()
    {
        if (_exe.GetThreePlayerState() is not (ThreePlayerState.On or ThreePlayerState.Outdated)) return null;
        if (_items.Names is { } names && ThreePlayerTexts.HasTexts(names)) return null;
        return "Three players: GTEXT.LMP " + (_items.Names == null ? "wasn't loaded" : "wasn't saved") + ", so with three " +
               "players the inventory's join prompt shows \"P1 Enter Inventory\" or \"P2 Enter Inventory\" (by the panel's " +
               "side) instead of \"Enter Inventory\". Any player can still take it. Load GTEXT.LMP on the Items tab and save to add it.";
    }

    private static void CommitGrid(DataGrid grid)
    {
        grid.CommitEdit(DataGridEditingUnit.Cell, true);
        grid.CommitEdit(DataGridEditingUnit.Row, true);
    }

    /// <summary>
    /// Validates the monster multiplier column. The write itself happens in
    /// <see cref="WriteMonsterEdits"/> AFTER the executable is saved: BgdaExecutable
    /// and BgdaMonsters each hold their own copy of the file, so writing both here
    /// would make one overwrite the other's edits.
    /// </summary>
    private void ApplyMonsterEdits()
    {
        _monstersChanged = false;
        foreach (var row in _monsterRows)
        {
            if (!row.Source.IsEditable) continue;

            if (row.Source.Kind == MonsterHpKind.DirectHp)
            {
                if (!int.TryParse(row.Multiplier, NumberStyles.Integer,
                                  CultureInfo.InvariantCulture, out var hp))
                    throw new ArgumentException(
                        $"{row.Name}: HP must be a whole number.");
                if (hp < 1 || hp > 65535)
                    throw new ArgumentException($"{row.Name}: HP must be 1-65535.");
                if (row.Source.DirectHp != hp) _monstersChanged = true;
                continue;
            }

            if (!float.TryParse(row.Multiplier, NumberStyles.Float,
                                CultureInfo.InvariantCulture, out var value))
                throw new ArgumentException(
                    $"{row.Name}: HP multiplier must be a number.");
            if (value < BgdaMonsters.MinMultiplier || value > BgdaMonsters.MaxMultiplier)
                throw new ArgumentException(
                    $"{row.Name}: HP multiplier must be " +
                    $"{BgdaMonsters.MinMultiplier}-{BgdaMonsters.MaxMultiplier}.");
            if (row.Source.Multiplier.HasValue &&
                Math.Abs(value - row.Source.Multiplier.Value) < 1e-6f) continue;
            _monstersChanged = true;
        }
    }

    /// <summary>Re-applies monster edits to the file just written by BgdaExecutable.</summary>
    private void WriteMonsterEdits(string path)
    {
        if (!_monstersChanged) return;
        var monsters = BgdaMonsters.Open(path);
        var byName = new Dictionary<(string, int), MonsterHp>();
        foreach (var mon in monsters.GetMonsters())
            byName[(mon.Name, mon.PatchFileOffset)] = mon;

        foreach (var row in _monsterRows)
        {
            if (!row.Source.IsEditable) continue;
            if (!byName.TryGetValue((row.Source.Name, row.Source.PatchFileOffset),
                                    out var target)) continue;

            if (row.Source.Kind == MonsterHpKind.DirectHp)
            {
                if (!int.TryParse(row.Multiplier, NumberStyles.Integer,
                                  CultureInfo.InvariantCulture, out var hp)) continue;
                if (row.Source.DirectHp == hp) continue;
                monsters.SetDirectHp(target, hp);
                continue;
            }

            if (!float.TryParse(row.Multiplier, NumberStyles.Float,
                                CultureInfo.InvariantCulture, out var value)) continue;
            if (row.Source.Multiplier.HasValue &&
                Math.Abs(value - row.Source.Multiplier.Value) < 1e-6f) continue;
            monsters.SetMultiplier(target, value, out _);
        }
        monsters.Save(path);
    }

    private bool _monstersChanged;

    // ═══════════════════════════ Three Players tab ═══════════════════════════

    private TextBox[] MarkerBoxes => new[]
    {
        m1RBox, m1GBox, m1BBox, m2RBox, m2GBox, m2BBox, m3RBox, m3GBox, m3BBox
    };

    private void ShowThreePlayerSettings(ThreePlayerSettings s)
    {
        tpHpBox.Text = Format(s.MonsterHp);
        tpDamageBox.Text = Format(s.MonsterDamage);
        tpBossBox.Text = Format(s.BossHp);
        tpXpBox.Text = Format(s.XpValue);
        tpGoldBox.Text = Format(s.GoldPerDrop);
        tpGoldChanceBox.Text = Format(s.GoldChance);
        tpItemBox.Text = Format(s.ItemChance);
        tpOrbBox.Text = s.OrbDivisor.ToString(CultureInfo.InvariantCulture);
        var boxes = MarkerBoxes;
        for (var p = 0; p < 3; p++)
        {
            boxes[p * 3].Text = s.Markers[p].R.ToString(CultureInfo.InvariantCulture);
            boxes[p * 3 + 1].Text = s.Markers[p].G.ToString(CultureInfo.InvariantCulture);
            boxes[p * 3 + 2].Text = s.Markers[p].B.ToString(CultureInfo.InvariantCulture);
        }

        smXBox.Text = Format(s.SmallMapX);
        smYBox.Text = Format(s.SmallMapY);
        smWBox.Text = Format(s.SmallMapWidth);
        smHBox.Text = Format(s.SmallMapHeight);
        UpdateMarkerSwatches();
    }

    /// <summary>Reads and checks every three-player box (throws <see cref="ArgumentException"/>).</summary>
    private ThreePlayerSettings ReadThreePlayerSettings()
    {
        var boxes = MarkerBoxes;
        Rgb Marker(int p) => new(
            ParseInt(boxes[p * 3], $"Player {p + 1} marker red"),
            ParseInt(boxes[p * 3 + 1], $"Player {p + 1} marker green"),
            ParseInt(boxes[p * 3 + 2], $"Player {p + 1} marker blue"));

        var s = new ThreePlayerSettings
        {
            MonsterHp = ParseFloat(tpHpBox, "Three-player monster HP"),
            MonsterDamage = ParseFloat(tpDamageBox, "Three-player monster damage"),
            BossHp = ParseFloat(tpBossBox, "Three-player boss HP"),
            XpValue = ParseFloat(tpXpBox, "Three-player XP value"),
            GoldPerDrop = ParseFloat(tpGoldBox, "Three-player gold per drop"),
            GoldChance = ParseFloat(tpGoldChanceBox, "Three-player gold drop chance"),
            ItemChance = ParseFloat(tpItemBox, "Three-player item drop chance"),
            OrbDivisor = ParseInt(tpOrbBox, "Orb of Undeath divisor"),
            Markers = new[] { Marker(0), Marker(1), Marker(2) },
            SmallMapX = ParseFloat(smXBox, "Small-map x"),
            SmallMapY = ParseFloat(smYBox, "Small-map y"),
            SmallMapWidth = ParseFloat(smWBox, "Small-map width"),
            SmallMapHeight = ParseFloat(smHBox, "Small-map height")
        };
        BgdaExecutable.ValidateThreePlayerSettings(s);
        return s;
    }

    /// <summary>
    /// Turns the patch on or off as ticked (an older three-player build is updated to the
    /// current one), then writes the settings.
    /// </summary>
    private void ApplyThreePlayers(bool want, ThreePlayerSettings? settings)
    {
        var state = _exe.GetThreePlayerState();
        if (want && state == ThreePlayerState.Off) _exe.EnableThreePlayers();
        else if (want && state == ThreePlayerState.Outdated) _exe.UpgradeThreePlayers();
        else if (!want && state is (ThreePlayerState.On or ThreePlayerState.Outdated)) _exe.DisableThreePlayers();
        if (want && settings is not null) _exe.SetThreePlayerSettings(settings);
    }

    /// <summary>Reads and checks the HUD layout grid (throws <see cref="ArgumentException"/>).</summary>
    private HudLayout ReadHudLayout()
    {
        CommitGrid(hudGrid);
        if (_exe.GetHudLayoutState(out var detail) == HudLayoutState.Unrecognized)
            throw new InvalidOperationException("The HUD layout can't be set: " + detail);

        int Whole(string text, string what)
        {
            if (!int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
                throw new ArgumentException($"{what}: '{text}' is not a whole number.");
            return v;
        }

        var layout = new HudLayout();
        foreach (var row in _hudRows)
        {
            var what = $"{row.Player} {row.Part.ToLower(CultureInfo.InvariantCulture)}";
            layout[row.PlayerIndex, row.PartKind] = new HudPlacement(
                Whole(row.X, what + " X"), Whole(row.Y, what + " Y"), Whole(row.Size, what + " size"));
            if (row.CanMirror) layout.SetSkillBarMirrored(row.PlayerIndex, row.Mirrored);
        }

        BgdaExecutable.ValidateHudLayout(layout);
        return layout;
    }

    /// <summary>
    /// With three players on: puts the HUD layout patch in with the grid's layout (box ticked), or takes it
    /// out (box cleared). Turning three players off takes it out by itself.
    /// </summary>
    private void ApplyHudLayout(HudLayout? layout)
    {
        if (layout is not null) _exe.SetHudLayout(layout);
        else if (_exe.GetHudLayoutState() is HudLayoutState.On or HudLayoutState.Outdated) _exe.RemoveHudLayout();
    }

    private void UpdateHudStatus()
    {
        if (hudLayoutStatus is null || _hudRows is null) return; // still loading
        var state = _exe.GetHudLayoutState(out var detail);
        var want = hudLayoutCheck.IsChecked == true;
        hudLayoutCheck.IsEnabled = state != HudLayoutState.Unrecognized;
        hudLayoutCheck.ToolTip = state == HudLayoutState.Unrecognized ? detail : null;
        hudLayoutStatus.Full = state switch
        {
            HudLayoutState.Unrecognized => detail,
            HudLayoutState.On or HudLayoutState.Outdated when !want =>
                "The HUD layout patch will be taken out when you save: the game's own layout comes back (player 3 " +
                "in the middle, player 2 on the right), with player 3's potion, ammo and status icons off screen again.",
            HudLayoutState.On or HudLayoutState.Outdated => detail,
            _ when want =>
                "The HUD layout patch goes in when you save, with the layout below. It adds code the game copies " +
                "into free memory when it starts; nothing else changes.",
            _ => "The game's own HUD layout: player 1 left, player 3 in the middle, player 2 right, and player 3's " +
                 "potion, ammo and status icons off screen. Tick the box for the layout below: by default player 1 " +
                 "left, player 2 in the middle and player 3 right, with player 3's icons under his panel."
        };
        hudGrid.IsEnabled = want && state != HudLayoutState.Unrecognized;
    }

    private void HudLayoutCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdateHudStatus();
    }

    /// <summary>A sentence on the join prompt's text in GTEXT.LMP (three players on).</summary>
    private string JoinTextStatus()
    {
        if (_items?.Names is not { } names)
            return " With three players any player can take a free panel of the inventory or a shop; its prompt says \"Enter " +
                   "Inventory\" once GTEXT.LMP has the text (load it on the Items tab), and \"P1\" or \"P2 Enter Inventory\" until then.";
        return ThreePlayerTexts.HasTexts(names)
            ? " With three players any player can take a free panel of the inventory or a shop; GTEXT.LMP has its prompt (\"Enter Inventory\")."
            : " With three players any player can take a free panel of the inventory or a shop; its prompt (\"Enter Inventory\", in " +
              "all five languages) goes in GTEXT.LMP when you save.";
    }

    private void UpdateThreePlayerStatus()
    {
        var state = _exe.GetThreePlayerState(out var detail);
        var want = threePlayerCheck.IsChecked == true;
        threePlayerStatus.Full = state switch
        {
            ThreePlayerState.Off when want =>
                "Three players will be turned on when you save. The file grows from " +
                $"{MegaBytes(BgdaExecutable.StockFileLength)} to {MegaBytes(BgdaExecutable.ThreePlayerFileLength)}.",
            ThreePlayerState.On or ThreePlayerState.Outdated when !want && _items.AddedCount > 0 =>
                $"Three players can't be turned off while the Items tab has {_items.AddedCount} added item" +
                $"{(_items.AddedCount == 1 ? "" : "s")}: they use the room the three-player patch frees. Remove them there first.",
            ThreePlayerState.On or ThreePlayerState.Outdated when !want =>
                "Three players will be turned off when you save: the original code is restored and the " +
                "three-player settings below (the HUD layout too) are discarded.",
            _ => detail
        } + (want && state != ThreePlayerState.Unrecognized ? JoinTextStatus() : "");
        threePlayerSettingsPanel.IsEnabled = want && state != ThreePlayerState.Unrecognized;
        UpdateCutsceneStatus();
        UpdateHudStatus();
    }

    private void ThreePlayerCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || threePlayerStatus is null) return;
        UpdateThreePlayerStatus();
    }

    // ── The game's cutscenes: player 3 in the GOB files (ThreePlayerCutscenes) ──

    private const string WhereGobFilesAreLooked =
        "The GOB files are looked for next to the executable (and in DATA and BG\\DATA below it), then in the data " +
        "folder set in Settings.";

    /// <summary>Set when the cutscene data in WorldExplorer can't be used; shown instead of the plan.</summary>
    private string? _cutsceneProblem;

    private string? FindGob(string name) => ItemEditorModel.FindGameFile(name, _gameFolders);

    /// <summary>Looks again at what the cutscenes with player 3 are in the game's GOB files.</summary>
    private void RefreshCutscenes()
    {
        try
        {
            _cutscenes = ThreePlayerCutscenes.Inspect(FindGob);
        }
        catch (InvalidDataException ex)
        {
            _cutscenes = new List<ThreePlayerCutsceneStatus>();
            _cutsceneProblem = ex.Message;
            threePlayerCutscenesCheck.IsChecked = false;
        }
    }

    private static string CutscenesToolTip()
    {
        try
        {
            return "When you save with three players on, these cutscenes get a cast member called Player3, so player 3 " +
                   "appears in them in three-player games: " +
                   string.Join(", ", ThreePlayerCutscenes.All.Select(c => c.ToString())) + ". Only those entries of the " +
                   "GOB files change, and only where a file still has the game's own cutscene or an earlier version with " +
                   "player 3, which is brought up to date: one changed in any other way is left as it is. " +
                   WhereGobFilesAreLooked;
        }
        catch (InvalidDataException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The line under the cutscene box: what saving will do to the game's GOB files.</summary>
    private void UpdateCutsceneStatus()
    {
        if (threePlayerCutscenesStatus is null) return; // still loading
        var state = _exe.GetThreePlayerState();
        var want = threePlayerCheck.IsChecked == true;
        string? text;
        if (_cutsceneProblem is not null)
        {
            text = _cutsceneProblem;
        }
        else if (want && threePlayerCutscenesCheck.IsChecked == true)
        {
            text = ThreePlayerCutscenes.DescribePlan(_cutscenes);
            if (_cutscenes.All(s => s.Path == null)) text += " " + WhereGobFilesAreLooked;
        }
        else if (want)
        {
            text = "The cutscenes in the game's GOB files are left as they are.";
        }
        else
        {
            // three players about to be turned off: say what that means for cutscenes with player 3
            text = state is ThreePlayerState.On or ThreePlayerState.Outdated ? ThreePlayerCutscenes.DescribeTurnOff(_cutscenes) : null;
        }

        threePlayerCutscenesStatus.Full = text ?? "";
        threePlayerCutscenesStatus.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ThreePlayerCutscenesCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdateCutsceneStatus();
    }

    /// <summary>
    /// After the executable is saved: with three players on and the cutscene box ticked, puts player 3 in the game's
    /// cutscenes. When three players have just been turned off and a cutscene with player 3 in the game's GOB files
    /// needs ADRIANNA26, asks whether to put the game's own back. Returns what was done for the saved message, or null.
    /// </summary>
    private string? UpdateGameCutscenes(bool wantThreePlayers, ThreePlayerState stateBefore)
    {
        var addPlayer3 = wantThreePlayers && threePlayerCutscenesCheck.IsChecked == true && _cutsceneProblem is null;
        var turnedOff = !wantThreePlayers && stateBefore is (ThreePlayerState.On or ThreePlayerState.Outdated);
        if (!addPlayer3 && !turnedOff) return null;

        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            ThreePlayerCutsceneResult result;
            if (addPlayer3)
            {
                result = ThreePlayerCutscenes.Apply(FindGob, withPlayer3: true);
            }
            else
            {
                var now = ThreePlayerCutscenes.Inspect(FindGob);
                if (!ThreePlayerCutscenes.ShouldOfferPuttingBack(now)) return null;
                Mouse.OverrideCursor = null;
                if (MessageBox.Show(this, ThreePlayerCutscenes.PuttingBackQuestion(now), "Three Players",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) != MessageBoxResult.Yes)
                    return "The cutscenes with player 3 were left in the game's GOB files.";
                Mouse.OverrideCursor = Cursors.Wait;
                result = ThreePlayerCutscenes.Apply(FindGob, withPlayer3: false);
            }

            var text = result.Describe();
            if (result.Changed.Count > 0)
                text += " If WorldExplorer has one of these GOB files open, open it again before you save it.";
            return text;
        }
        catch (InvalidDataException ex)
        {
            return "The cutscenes weren't changed: " + ex.Message;
        }
        finally
        {
            Mouse.OverrideCursor = null;
            RefreshCutscenes();
            UpdateCutsceneStatus();
        }
    }

    private void ThreePlayerDefaults_Click(object sender, RoutedEventArgs e)
    {
        ShowThreePlayerSettings(BgdaExecutable.DefaultThreePlayerSettings());
        CommitGrid(hudGrid);
        var hudDefault = HudLayout.Default;
        foreach (var row in _hudRows) row.Show(hudDefault);
    }

    private void Marker_TextChanged(object sender, TextChangedEventArgs e) => UpdateMarkerSwatches();

    /// <summary>A marker's colour box: picks a colour and puts it in that player's red, green and blue boxes.</summary>
    private void MarkerSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out var player)) return;
        var boxes = MarkerBoxes.Skip((player - 1) * 3).Take(3).ToArray();
        if (!boxes[0].IsEnabled || boxes[0].IsReadOnly) return;

        byte Channel(TextBox b) =>
            int.TryParse(b.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? (byte)Math.Clamp(v, 0, 255)
                : (byte)0;
        var picked = ColorPickerWindow.Pick(this, Color.FromRgb(Channel(boxes[0]), Channel(boxes[1]), Channel(boxes[2])),
            $"Player {player}'s Automap Marker");
        if (picked is not { } c) return;

        boxes[0].Text = c.R.ToString(CultureInfo.InvariantCulture);
        boxes[1].Text = c.G.ToString(CultureInfo.InvariantCulture);
        boxes[2].Text = c.B.ToString(CultureInfo.InvariantCulture);
    }

    private void UpdateMarkerSwatches()
    {
        if (m3Swatch is null) return;   // still loading
        var boxes = MarkerBoxes;
        var swatches = new[] { m1Swatch, m2Swatch, m3Swatch };
        for (var p = 0; p < 3; p++)
        {
            byte Channel(TextBox b) =>
                int.TryParse(b.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                    ? (byte)Math.Clamp(v, 0, 255)
                    : (byte)0;
            swatches[p].Background = new SolidColorBrush(Color.FromRgb(
                Channel(boxes[p * 3]), Channel(boxes[p * 3 + 1]), Channel(boxes[p * 3 + 2])));
        }
    }

    /// <summary>Reads and checks the difficulty grid (throws <see cref="ArgumentException"/>).</summary>
    private DifficultyScaling ReadDifficulty()
    {
        var d = new DifficultyScaling();
        foreach (var row in _difficultyRows)
        {
            d.MonsterHp[row.Index] = ParseFloat(row.Hp, $"{row.Name} monster HP");
            d.MonsterDamage[row.Index] = ParseFloat(row.Damage, $"{row.Name} monster damage");
            d.LevelBonus[row.Index] = ParseFloat(row.Level, $"{row.Name} level bonus");
            d.BossHp[row.Index] = ParseFloat(row.Boss, $"{row.Name} boss HP");
        }

        BgdaExecutable.ValidateDifficulty(d);
        return d;
    }

    private void UpdateDifficultyStatus() =>
        difficultyStatus.Full = _exe.GetDifficultyState() switch
        {
            DifficultyCodeState.Stock => "This executable has the original difficulty code.",
            DifficultyCodeState.Table => "This executable has edited difficulty scaling.",
            _ => "The difficulty code in this executable is not recognised (another patch?), so it is shown " +
                 "read-only with the stock values."
        };

    private static string MegaBytes(int bytes) =>
        (bytes / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

    /// <summary>
    /// The difficulty grid sits inside the tab's ScrollViewer; its own scroll viewer would
    /// swallow the mouse wheel, so the wheel is handed on to the page.
    /// </summary>
    private void DifficultyGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not FrameworkElement { Parent: UIElement parent }) return;
        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        });
    }

    private void DifficultyStock_Click(object sender, RoutedEventArgs e)
    {
        CommitGrid(difficultyGrid);
        var stock = BgdaExecutable.StockDifficulty();
        foreach (var row in _difficultyRows)
        {
            row.Hp = Format(stock.MonsterHp[row.Index]);
            row.Damage = Format(stock.MonsterDamage[row.Index]);
            row.Level = Format(stock.LevelBonus[row.Index]);
            row.Boss = Format(stock.BossHp[row.Index]);
        }
    }

    /// <summary>Feeds the difficulty grid into the Monster HP predictions (bad cells are skipped).</summary>
    private void RefreshMonsterPredictions()
    {
        foreach (var row in _difficultyRows)
        {
            if (TryParse(row.Hp, out var hp) && hp > 0f) _difficultyModel.Hp[row.Index] = hp;
            if (TryParse(row.Level, out var level) && level >= 0f) _difficultyModel.Level[row.Index] = level;
            if (TryParse(row.Boss, out var boss) && boss > 0f) _difficultyModel.Boss[row.Index] = boss;
        }

        foreach (var row in _monsterRows) row.RefreshPredictions();
    }

    private static bool TryParse(string? text, out float value) =>
        float.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static float ParseFloat(string? text, string what)
    {
        if (!TryParse(text, out var v))
            throw new ArgumentException($"{what}: '{text}' is not a number.");
        return v;
    }

    private static float ParseFloat(TextBox box, string what) => ParseFloat(box.Text, what);

    private static int ParseInt(TextBox box, string what)
    {
        if (!int.TryParse(box.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            throw new ArgumentException($"{what}: '{box.Text}' is not a whole number.");
        return v;
    }

    private void ApplyXpEdits()
    {
        var xp = new int[BgdaExecutable.XpTableCount];
        for (var i = 0; i < xp.Length; i++)
        {
            if (!int.TryParse(_xpRows[i].Xp?.Trim(), out xp[i]))
                throw new ArgumentException($"Level {i + 1}: '{_xpRows[i].Xp}' is not a whole number.");
        }

        _exe.SetXpTable(xp); // validates ascending / starts at zero
    }

    private void ApplyStatEdits()
    {
        for (var c = 0; c < _statRows.Count; c++)
        {
            var values = _statRows[c].All;
            for (var s = 0; s < BgdaExecutable.StatsPerClass; s++)
            {
                if (!int.TryParse(values[s]?.Trim(), out var v))
                {
                    throw new ArgumentException(
                        $"{_statRows[c].ClassName} {BgdaExecutable.StatNames[s]}: not a whole number.");
                }

                _exe.SetStat((BgdaClass)c, s, v); // validates 1..30
            }
        }
    }

    private void ApplyFeatEdits()
    {
        foreach (var row in _featRows)
        {
            if (!float.TryParse(row.Energy?.Trim(), out var energy))
                throw new ArgumentException($"{row.Name}: energy '{row.Energy}' is not a number.");
            _exe.SetFeatEnergy(row.Index, energy); // validates 0..1000

            if (!int.TryParse(row.DamageMin?.Trim(), out var min) ||
                !int.TryParse(row.DamageMax?.Trim(), out var max))
            {
                throw new ArgumentException($"{row.Name}: damage values must be whole numbers.");
            }

            _exe.SetFeatRange(row.Index, min, max); // validates 0..65535 (no max>=min: see library)

            if (!int.TryParse(row.GlowR?.Trim(), out var gr) ||
                !int.TryParse(row.GlowG?.Trim(), out var gg) ||
                !int.TryParse(row.GlowB?.Trim(), out var gb))
            {
                throw new ArgumentException($"{row.Name}: glow colour channels must be whole numbers.");
            }

            _exe.SetFeatGlow(row.Index, gr, gg, gb); // validates 0..255

            if (!int.TryParse(row.LightR?.Trim(), out var lr) ||
                !int.TryParse(row.LightG?.Trim(), out var lg) ||
                !int.TryParse(row.LightB?.Trim(), out var lb))
            {
                throw new ArgumentException($"{row.Name}: light colour channels must be whole numbers.");
            }

            _exe.SetFeatLight(row.Index, lr, lg, lb); // validates 0..65535

            if (!float.TryParse(row.Coefficient?.Trim(), out var coef))
                throw new ArgumentException($"{row.Name}: coefficient '{row.Coefficient}' is not a number.");
            _exe.SetFeatCoefficient(row.Index, coef); // validates 0..1000
        }
    }
}
