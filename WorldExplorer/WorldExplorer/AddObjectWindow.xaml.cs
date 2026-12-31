using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Models;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using WorldExplorer.Themes;

namespace WorldExplorer;

/// <summary>
/// Chooses a new object for a Dark Alliance level: one of the classes the
/// game's object factory creates (its model comes from the class's archive),
/// or a model from an archive, which the game shows with its UserParamProp
/// object. Then where it goes, which way it faces and its properties. An
/// ItemProp's item= property is checked as it is typed (LevelItemPropCheck),
/// a Beholder's scale= (LevelBeholderCheck) and a Cat's type= and color=
/// (LevelCatCheck), a spittingFish's drop= and distance= (LevelFishCheck), a spider's sword=, phase= and brood= (LevelSpiderCheck), a monster's champion= (LevelChampionCheck), a ghost's shadow= (LevelShadowCheck) and a Dragon's scale= (LevelWyrmlingCheck). Mini Beholder is a Beholder that starts with scale=50
/// (the Mini Beholders patch, Executable Tuning: Enhancements); Sitting Cat is a Cat that starts with type=1; Sword Spider and
/// Phase Spider are a SmallSpider with sword=1 or phase=1, and their giant kinds a Spider; Broodmother is a Spider with
/// brood=1 and Sword Broodmother one with brood=1 and sword=1 (the spiders patch: Sword, Phase &amp; Broodmother Spiders); Champion Kobold
/// and the like are each of the ordinary kinds that read their properties with champion=1, always a Champion (Champion Monsters); Shadow is a GhostMale with shadow=1 (Shadows); White Dragon Wyrmling is a Dragon with scale=33 (White Dragon Wyrmlings). Adding a cat puts Friendly Cats into the executable
/// and adding a spittingFish (a class the game hasn't: BgdaAddedClasses) puts Spitting Fish in (LevelView.PutPatchIn). A model from an archive whose model has parts to pick (a bar patron's tankard, hats and
/// hair: VifMeshOptions) offers them as choices; the ones ticked go into its animMask= property.
/// The classes are listed by group (BgdaObjectGroups: characters, monsters,
/// containers…), each with what it is and how the game's levels use it
/// (BgdaObjectUsage); Show picks one group, and the last one picked is kept.
/// </summary>
public partial class AddObjectWindow : Window
{
    private readonly GobFile? _gob;
    private readonly List<ClassChoice> _classes;
    private readonly string? _dataPath;
    private readonly BgdaVersion _version;
    private readonly Func<LevelText?> _levelText;
    private readonly string _propertiesHint;
    private string? _presetShown;

    /// <summary>The chosen model's parts (VifMeshOptions), or null when it has none to pick.</summary>
    private VifMeshOptions? _parts;

    private List<PartChoice> _partChoices = new();

    /// <summary>The setting that keeps the group last shown.</summary>
    private const string GroupSetting = "AddObject.Group";

    /// <summary>The archives on the disc of the game the level is for.</summary>
    private readonly IReadOnlyDictionary<string, int> _discArchives;

    /// <summary>False while the window is being built: what Show starts at isn't kept as a choice.</summary>
    private bool _ready;

    /// <summary>The object to add, once the dialog closes with Add.</summary>
    public ObjectData? Result { get; private set; }

    /// <param name="gob">The level's GOB: its archives are the ones objects can use without loading from the disc.</param>
    /// <param name="position">Where the object starts, in the level's units.</param>
    /// <param name="facing">Which way it starts facing, in degrees.</param>
    /// <param name="placementHint">Where that position came from, for the hint under it.</param>
    /// <param name="archive">An archive to start with: its classes, or its models when no class uses it.</param>
    /// <param name="dataPath">The game's data folder, where an ItemProp's item is checked against the executable next to it.</param>
    /// <param name="version">The version of the game the level is for: its disc has the archives the GOB lacks.</param>
    /// <param name="levelText">Reads the level's text, to show and measure the prompt a message= names.</param>
    public AddObjectWindow(GobFile? gob, (float X, float Y, float Z) position, double facing, string placementHint,
        string? archive = null, string? dataPath = null, BgdaVersion version = BgdaVersion.Eu, Func<LevelText?>? levelText = null)
    {
        InitializeComponent();
        Infrastructure.WindowSize.Remember(this);
        ThemeManager.Attach(this);
        _gob = gob;
        _dataPath = dataPath;
        _version = version;
        // (read once, when a prompt is first typed: nothing changes it while the window is open)
        var text = new Lazy<LevelText?>(() => levelText?.Invoke());
        _levelText = () => text.Value;
        _discArchives = BgdaDisc.Archives(version);
        _propertiesHint = PropertiesHint.Text;

        var choices = BgdaObjectClasses.All.Concat(BgdaAddedClasses.All)
            .Select(c => new ClassChoice(c, KindName(c.Kind), Where(c.Archive), BgdaObjectGroups.Of(c.Name),
                BgdaObjectGroups.Description(c.Name)))
            .ToList();
        if (BgdaObjectClasses.Find(LevelObjects.BeholderClass) is { } beholder)
        {
            // a Beholder with scale=: a mini beholder, with Mini Beholders in the executable; an ordinary monster
            choices.Add(new ClassChoice(beholder, KindName(beholder.Kind), Where(beholder.Archive), BgdaObjectGroup.Monsters,
                "A small Xantam that fights as an ordinary monster (Mini Beholders, Executable Tuning: Enhancements).",
                MiniBeholderTitle, LevelObjects.MiniBeholderPreset));
        }

        // a SmallSpider or Spider with sword=1 or phase=1: a Sword or Phase Spider, with the spiders patch in the executable
        foreach (var (spiderClass, sword, phase) in new[]
                 {
                     (LevelObjects.SmallSpiderClass, SwordSpiderTitle, PhaseSpiderTitle),
                     (LevelObjects.SpiderClass, GiantSwordSpiderTitle, GiantPhaseSpiderTitle)
                 })
        {
            if (BgdaObjectClasses.Find(spiderClass) is not { } spider) continue;
            var size = spiderClass == LevelObjects.SpiderClass ? "A giant spider" : "A spider";
            choices.Add(new ClassChoice(spider, KindName(spider.Kind), Where(spider.Archive), BgdaObjectGroup.Monsters,
                $"{size} twice as fast and tougher, tinted dark red ({SpidersPatch}).",
                sword, LevelObjects.SwordSpiderPreset));
            choices.Add(new ClassChoice(spider, KindName(spider.Kind), Where(spider.Archive), BgdaObjectGroup.Monsters,
                $"{size} that blinks behind the hero it chases, tinted violet ({SpidersPatch}).", phase,
                LevelObjects.PhaseSpiderPreset));
        }

        // a Spider with brood=1: a Broodmother (and with sword=1 too, a Sword Broodmother)
        if (BgdaObjectClasses.Find(LevelObjects.SpiderClass) is { } mother)
        {
            choices.Add(new ClassChoice(mother, KindName(mother.Kind), Where(mother.Archive), BgdaObjectGroup.Monsters,
                "A giant spider, a quarter bigger and tougher, that releases small spiders as she is hurt and when she dies, " +
                $"tinted sickly green ({SpidersPatch}).", BroodmotherTitle, LevelObjects.BroodmotherPreset));
            choices.Add(new ClassChoice(mother, KindName(mother.Kind), Where(mother.Archive), BgdaObjectGroup.Monsters,
                "A Broodmother who is a Sword Spider too: twice as fast and tougher still, tinted a reddish brown " +
                $"({SpidersPatch}).", SwordBroodmotherTitle, LevelObjects.SwordBroodmotherPreset));
        }

        // each ordinary kind that reads its properties with champion=1: always a Champion, with Champion Monsters in the executable
        foreach (var name in LevelObjects.ChampionClasses.Where(LevelObjects.ReadsChampion))
        {
            if (BgdaObjectClasses.Find(name) is not { } monster) continue;
            choices.Add(new ClassChoice(monster, KindName(monster.Kind), Where(monster.Archive), BgdaObjectGroups.Of(name),
                $"A Champion: always one, with a power at random, bigger, tougher and glowing in its power's colour ({ChampionsPatch}). " +
                BgdaObjectGroups.Description(name), ChampionTitle + name, LevelObjects.ChampionPreset));
        }

        // a GhostMale with shadow=1: a Shadow, with the Shadows in the executable
        if (BgdaObjectClasses.Find(LevelObjects.GhostClass) is { } ghost)
        {
            choices.Add(new ClassChoice(ghost, KindName(ghost.Kind), Where(ghost.Archive), BgdaObjectGroups.Of(ghost.Name),
                "A crypt ghost drawn dark and see-through that fights: its touch drains a hero's health to heal it, and it " +
                $"blinks behind the hero it chases ({ShadowsPatch}).", ShadowTitle, LevelObjects.ShadowPreset));
        }

        // a Dragon with scale=33: a white dragon wyrmling, with White Dragon Wyrmlings in the executable
        if (BgdaObjectClasses.Find(LevelObjects.DragonClass) is { } dragon)
        {
            choices.Add(new ClassChoice(dragon, KindName(dragon.Kind), Where(dragon.Archive), BgdaObjectGroup.Monsters,
                "Ciraxis at a third of his size, fighting as an ordinary monster: his claw, ice breath, stomp and flights, " +
                $"scaled to its size, and none of his boss ways ({WyrmlingsPatch}).", WyrmlingTitle, LevelObjects.WyrmlingPreset));
        }

        if (BgdaObjectClasses.Find(LevelObjects.CatClass) is { } cat)
        {
            // a Cat with type=1: it sits for good (a cat by the fire)
            choices.Add(new ClassChoice(cat, KindName(cat.Kind), Where(cat.Archive), BgdaObjectGroup.Animals,
                "A cat that sits for good, like a cat by the fire.", SittingCatTitle, LevelObjects.SittingCatPreset));
        }

        _classes = choices
            .OrderBy(c => c.Group)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var groups = new List<GroupChoice> { new(null, $"Everything ({_classes.Count})") };
        groups.AddRange(BgdaObjectGroups.All.Select(g => new GroupChoice(g, $"{BgdaObjectGroups.Name(g)} ({_classes.Count(c => c.Group == g)})")));
        GroupBox.ItemsSource = groups;

        var archives = gob?.Directory
            .Select(e => new ArchiveChoice(e.Key, e.Value, gob.AddedArchives.Contains(e.Key)))
            .ToList() ?? new List<ArchiveChoice>();
        ArchiveBox.ItemsSource = archives;

        FacingBox.ItemsSource = Enumerable.Range(0, 16)
            .Select(i => (i * LevelObjects.FacingStep).ToString("0.#", CultureInfo.InvariantCulture) + "°").ToList();
        FacingBox.SelectedIndex = (ushort)LevelObjects.FacingToI6(facing) >> 12;
        XBox.Text = Format(position.X);
        YBox.Text = Format(position.Y);
        ZBox.Text = Format(position.Z);
        PlacementHint.Full = placementHint + " Positions are in the level's units, as in the properties panel.";

        // Start where the archive leads: the classes that use it, or the models it holds.
        var start = archive == null ? null : archives.FirstOrDefault(a => a.Name.Equals(archive, StringComparison.OrdinalIgnoreCase));
        ArchiveBox.SelectedItem = start ?? archives.FirstOrDefault(a => HasModels(a.Lmp)) ?? archives.FirstOrDefault();
        if (archive != null && LevelObjects.ClassesUsing(archive).Count == 0 && start != null)
        {
            ModelMode.IsChecked = true;
        }
        else
        {
            ClassMode.IsChecked = true;
        }

        // the group last shown, or everything when an archive leads (its classes may be of any group)
        var last = archive == null ? App.Settings.Get(GroupSetting, "") ?? "" : "";
        GroupBox.SelectedItem = groups.FirstOrDefault(g => g.Group?.ToString() == last) ?? groups[0];
        if (archive != null && ModelMode.IsChecked != true) ClassFilter.Text = archive;
        ShowClasses();
        if (ClassList.SelectedItem == null && ClassList.Items.Count > 0) ClassList.SelectedIndex = 0;
        _ready = true;
    }

    private const string MiniBeholderTitle = "Mini Beholder";
    private const string SittingCatTitle = "Sitting Cat";
    private const string SwordSpiderTitle = "Sword Spider", GiantSwordSpiderTitle = "Giant Sword Spider";
    private const string PhaseSpiderTitle = "Phase Spider", GiantPhaseSpiderTitle = "Giant Phase Spider";
    private const string BroodmotherTitle = "Broodmother", SwordBroodmotherTitle = "Sword Broodmother";
    private const string ShadowTitle = "Shadow";
    private const string WyrmlingTitle = "White Dragon Wyrmling";

    /// <summary>What a Champion choice's title starts with: "Champion Kobold".</summary>
    private const string ChampionTitle = "Champion ";

    /// <summary>Where the spider choices' patch is turned on.</summary>
    private const string SpidersPatch =
        JetBlackEngineLib.Data.Executable.BgdaExecutable.SpidersCardName + ", Executable Tuning: Enhancements";

    /// <summary>Where the Champion choices' patch is turned on.</summary>
    private const string ChampionsPatch =
        JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionsCardName + ", Executable Tuning: Enhancements";

    /// <summary>Where the Shadow choice's patch is turned on.</summary>
    private const string ShadowsPatch =
        JetBlackEngineLib.Data.Executable.BgdaExecutable.ShadowsCardName + ", Executable Tuning: Enhancements";

    /// <summary>Where the White Dragon Wyrmling choice's patch is turned on.</summary>
    private const string WyrmlingsPatch =
        JetBlackEngineLib.Data.Executable.BgdaExecutable.WyrmlingsCardName + ", Executable Tuning: Enhancements";

    /// <summary>What a Champion choice says about champion= and the patch, for a <paramref name="className"/>.</summary>
    private static string ChampionIntro(string className) =>
        $"champion=2 to 9 picks its power instead ({JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionPowerList}: the " +
        "note below says what it does), champion=-1 makes it never a Champion, and without champion= it is one by chance " +
        $"({JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionChanceText}). A Champion is drawn " +
        $"{JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionSize:0.#} times as big, has " +
        $"{JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionHealth:0.#} times the health and XP, hits " +
        $"{JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionDamage:0.#} times as hard and drops a second, richer loot, " +
        "glowing in its power's colour. The game reads champion= only with " +
        JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionsCardName + " in the executable (Executable Tuning: " +
        $"Enhancements); without it, it is an ordinary {className}. ";

    /// <summary>What the spider choices say about the two properties and the patch.</summary>
    private const string SpiderIntro =
        "sword=1 makes a spider a Sword Spider (twice as fast: it walks, runs and bites twice as fast and pauses half as long " +
        "after a bite; 1.5 times the health and XP; dark red), phase=1 a Phase Spider (chasing a hero from 150 to 450 away, it " +
        "vanishes in a sparkle and appears behind him, then waits 4 to 6 seconds; violet); both together are allowed (crimson). " +
        "brood=1 makes a giant Spider a Broodmother (small spiders come out of her at each quarter of her health lost and when " +
        "she dies; twice the health and XP; a quarter bigger; sickly green). The game reads them only with " +
        JetBlackEngineLib.Data.Executable.BgdaExecutable.SpidersCardName + " in the executable (Executable Tuning: Enhancements); without it, it is an ordinary " +
        "spider. ";

    /// <summary>What both cat choices say about the coat and Friendly Cats.</summary>
    private const string CatIntro =
        "color=1 to 9 picks its coat (cata to cati in CAT.LMP); without it the coat is random. Adding a cat puts Friendly Cats " +
        "into the executable the note below is checked against, so cats don't stop the heroes talking to people near them, " +
        "color= is read, and a sitting cat stays seated through cutscenes and conversations. ";

    /// <summary>
    /// A choice in the list: a class, or (with <paramref name="Title"/>) a class under another name that starts with
    /// <paramref name="Preset"/> in its properties (Mini Beholder: a Beholder with scale=50).
    /// </summary>
    private sealed record ClassChoice(BgdaObjectClass Class, string Kind, string Where, BgdaObjectGroup Group, string Description,
        string? Title = null, string? Preset = null)
    {
        public string Name => Title ?? Class.Name;

        /// <summary>The group's name: the list's heading.</summary>
        public string GroupName => BgdaObjectGroups.Name(Group);

        public string Detail => (Title != null ? $"{Class.Name} with {Preset?.Replace("\n", ", ")} · " : "") +
                                (Class.Archive == null ? "no model of its own" : $"{Class.Archive} · {Where}") +
                                (BgdaObjectUsage.ByClass.TryGetValue(Class.Name, out var use)
                                    ? $" · in {(use.Levels.Count == 1 ? "1 level" : $"{use.Levels.Count} levels")} of the game"
                                    : " · in no level of the game");

        /// <summary>True when every word is in its name, description, group, kind or archive, or in a level that uses it.</summary>
        public bool Matches(IEnumerable<string> words) => words.All(w =>
            Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            Class.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            Description.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            GroupName.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            Kind.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            (Class.Archive?.Contains(w, StringComparison.OrdinalIgnoreCase) ?? false) ||
            (BgdaObjectUsage.ByClass.TryGetValue(Class.Name, out var use) &&
             use.Levels.Any(l => l.Equals(w, StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>A choice of Show: one group, or everything (null).</summary>
    private sealed record GroupChoice(BgdaObjectGroup? Group, string Text);

    private sealed record ArchiveChoice(string Name, LmpFile Lmp, bool Added)
    {
        public string Display => Added ? $"{Name}  (added)" : Name;
    }

    /// <summary>A part of the chosen model, ticked or not.</summary>
    private sealed class PartChoice
    {
        public PartChoice(VifMeshOption option, string label, string tip)
        {
            Option = option;
            Label = label;
            Tip = tip;
        }

        public VifMeshOption Option { get; }
        public string Label { get; }
        public string Tip { get; }
        public bool IsChosen { get; set; }
    }

    private static string KindName(BgdaObjectKind kind) => kind switch
    {
        BgdaObjectKind.Npc => "Character",
        BgdaObjectKind.Monster => "Monster",
        BgdaObjectKind.Ambient => "Animal",
        BgdaObjectKind.PlayerStart => "Player start",
        BgdaObjectKind.Light => "Light",
        _ => "Object"
    };

    private bool InGob(string archive) =>
        _gob?.Directory.Keys.Any(k => k.Equals(archive, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Where the game finds <paramref name="archive"/> for this level.</summary>
    private string Where(string? archive)
    {
        if (archive == null) return "";
        if (_gob != null && _gob.AddedArchives.Any(a => a.Equals(archive, StringComparison.OrdinalIgnoreCase)))
            return $"added to {_gob.Name}";
        if (InGob(archive)) return $"in {_gob!.Name}";
        return _discArchives.ContainsKey(archive) ? "loaded from the disc" : "not found";
    }

    private static bool HasModels(LmpFile lmp)
    {
        try
        {
            var names = lmp.EffectiveEntryNames();
            return names.Any(n => n.EndsWith(".vif", StringComparison.OrdinalIgnoreCase)) &&
                   names.Any(n => n.EndsWith(".anm", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException)
        {
            return false;
        }
    }

    private static string Format(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    // ─────────────────────────────────────────────────────────────────────────
    // A character or object
    // ─────────────────────────────────────────────────────────────────────────

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (ClassPanel == null || ModelPanel == null) return;
        var model = ModelMode.IsChecked == true;
        ClassPanel.Visibility = model ? Visibility.Collapsed : Visibility.Visible;
        ModelPanel.Visibility = model ? Visibility.Visible : Visibility.Collapsed;
        ClearProblem();
        ShowPreset(model ? null : (ClassList.SelectedItem as ClassChoice)?.Preset);
        UpdateItemPropNote();
    }

    private void ClassFilter_TextChanged(object sender, TextChangedEventArgs e) => ShowClasses();

    private void GroupBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GroupBox.SelectedItem is not GroupChoice choice || ClassList == null) return;
        if (_ready) App.Settings[GroupSetting] = choice.Group?.ToString() ?? "";
        ShowClasses();
    }

    /// <summary>
    /// Lists the classes of the group Show picks that match the search words, under their groups' headings; keeps the
    /// selection when it is still listed.
    /// </summary>
    private void ShowClasses()
    {
        if (ClassList == null || GroupBox == null || ClassFilter == null || GroupInfo == null) return; // still being built
        var group = (GroupBox.SelectedItem as GroupChoice)?.Group;
        var words = ClassFilter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var selected = ClassList.SelectedItem;
        var shown = _classes.Where(c => (group == null || c.Group == group) && c.Matches(words)).ToList();
        var view = new ListCollectionView(shown);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ClassChoice.GroupName)));
        ClassList.ItemsSource = view;
        ClassList.SelectedItem = shown.Contains(selected) ? selected : shown.FirstOrDefault();
        if (ClassList.SelectedItem != null) ClassList.ScrollIntoView(ClassList.SelectedItem);
        GroupInfo.Full = group == null
            ? "Everything the game's object factory makes, by kind. Show picks one kind."
            : BgdaObjectGroups.Summary(group.Value);
    }

    private void ClassList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ClearProblem();
        if (ClassList.SelectedItem is not ClassChoice choice)
        {
            ClassInfo.Full = ClassList.Items.Count == 0
                ? (GroupBox.SelectedItem is GroupChoice { Group: not null }
                    ? "Nothing of this kind matches the search: Show “Everything” looks through all of them."
                    : "Nothing matches the search.")
                : "";
            return;
        }

        var c = choice.Class;
        var gobName = _gob?.Name ?? "the GOB";
        ShowPreset(choice.Preset);
        var intro = "";
        if (choice.Title != null && choice.Title.StartsWith(ChampionTitle, StringComparison.Ordinal))
        {
            intro = $"A {c.Name} with champion=1: always a Champion, its power picked at random each time the level loads. " +
                    ChampionIntro(c.Name);
        }
        else if (choice.Title == MiniBeholderTitle)
        {
            intro = "A Beholder with scale=50: a mini beholder, Xantam at half his size (scale= is a percentage of his size, " +
                    $"{LevelObjects.MiniBeholderScaleMin} to {LevelObjects.MiniBeholderScaleMax}). It is an ordinary monster with " +
                    "his attacks, which never hurt monsters, and none of his boss ways. The game makes it one only with Mini " +
                    "Beholders in the executable (Executable Tuning: Enhancements); without it, it is Xantam himself. ";
        }
        else if (c.Name == LevelObjects.BeholderClass)
        {
            intro = "Xantam, the boss: his boss bar, and his death stops the music, ends the Thieves' quest and starts Garik's " +
                    "cutscene. With a scale= property, and Mini Beholders in the executable (Executable Tuning: Enhancements), it " +
                    $"is a mini beholder instead: see {MiniBeholderTitle}. ";
        }
        else if (choice.Title is SwordSpiderTitle or GiantSwordSpiderTitle)
        {
            intro = $"A {c.Name} with sword=1: a Sword Spider. " + SpiderIntro;
        }
        else if (choice.Title is PhaseSpiderTitle or GiantPhaseSpiderTitle)
        {
            intro = $"A {c.Name} with phase=1: a Phase Spider. A giant one needs more room to land behind a hero, so it blinks " +
                    "less often in narrow places. " + SpiderIntro;
        }
        else if (choice.Title is BroodmotherTitle or SwordBroodmotherTitle)
        {
            intro = (choice.Title == BroodmotherTitle
                        ? "A Spider with brood=1: a Broodmother. "
                        : "A Spider with brood=1 and sword=1: a Broodmother who is a Sword Spider too. ") +
                    "She needs room round her: in a narrow place fewer small spiders come out, or none. " + SpiderIntro;
        }
        else if (LevelObjects.IsSpiderClass(c.Name))
        {
            intro = (c.Name == LevelObjects.SpiderClass
                        ? $"The giant spider. See {SwordSpiderTitle}, {PhaseSpiderTitle} and {BroodmotherTitle}: "
                        : $"The small spider, poisonous. See {SwordSpiderTitle} and {PhaseSpiderTitle}: ") + SpiderIntro;
        }
        else if (choice.Title == ShadowTitle)
        {
            intro = $"A {c.Name} with {LevelObjects.ShadowPreset}: a Shadow (any number above 0 will do; 0 or less leaves it a " +
                    "ghost). The game reads shadow= only with " +
                    $"{JetBlackEngineLib.Data.Executable.BgdaExecutable.ShadowsCardName} in the executable (Executable Tuning: " +
                    "Enhancements); without it, it is an ordinary ghost. Unlike a ghost, a Shadow gets its properties, so a " +
                    "callName lets a script count it (the Kill counter template) and a deathScript runs when it dies. Its " +
                    "model is the ghost's, gtman1.lmp: CRYPT1, CRYPT2 and TOWERH have it; elsewhere the game loads it from the " +
                    "disc, 444 KB more of the level's memory. ";
        }
        else if (LevelObjects.IsGhostClass(c.Name))
        {
            intro = "The crypt ghost: it drifts about, harmless, and the heroes can't target or hit it. The game gives it none " +
                    $"of its properties, so callName and the rest do nothing on it. {LevelObjects.ShadowPreset} makes it a " +
                    $"fighting Shadow: see {ShadowTitle}. ";
        }
        else if (choice.Title == WyrmlingTitle)
        {
            intro = $"A Dragon with {LevelObjects.WyrmlingPreset}: a white dragon wyrmling, Ciraxis at a third of his size (scale= " +
                    $"is a percentage of his size, {LevelObjects.WyrmlingScaleMin} to {LevelObjects.WyrmlingScaleMax}). It stays " +
                    "where it is and fights with his claw, ice breath, stomp and flights, all scaled to its size, with none of his " +
                    "boss ways: no boss bar or music, and killing it never opens ICECAVE3's exit. The game makes it one only with " +
                    $"{JetBlackEngineLib.Data.Executable.BgdaExecutable.WyrmlingsCardName} in the executable (Executable Tuning: " +
                    "Enhancements); without it, it is Ciraxis himself. A callName lets a script count it (the Kill counter " +
                    "template); don't wake one by name, or it shows the boss bar and starts his music. When it flies it lands near a " +
                    "hero where there is room, or back where it was, so it suits open spaces. ";
        }
        else if (c.Name == LevelObjects.DragonClass)
        {
            intro = "Ciraxis, the white dragon: his boss bar and music, and his death sets ciraxisDead, which opens ICECAVE3's " +
                    "exit. In ICECAVE3 he waits (wait=2) until the trigger that plays his intro wakes him by his callName. With a " +
                    $"scale= property, and {JetBlackEngineLib.Data.Executable.BgdaExecutable.WyrmlingsCardName} in the executable " +
                    $"(Executable Tuning: Enhancements), it is a wyrmling instead: see {WyrmlingTitle}. ";
        }
        else if (choice.Title == SittingCatTitle)
        {
            intro = "A Cat with type=1: it sits for good, now and then playing another sitting idle, like a cat by the fire. " +
                    CatIntro;
        }
        else if (c.Name == LevelObjects.CatClass)
        {
            intro = "A cat that wanders: it stands, walks, gallops and sits down by itself (type=1 makes it sit for good: see " +
                    $"{SittingCatTitle}). " + CatIntro;
        }
        else if (c.Name == LevelObjects.FishClass)
        {
            intro = "The jet of water one of Town's stone fish spouts: thin and smooth, with rings on the water where it lands. The game's own " +
                    $"levels place it but the game never had it: {JetBlackEngineLib.Data.Executable.BgdaExecutable.SpittingFishName} gives it the class, " +
                    "and adding a fish puts that into the executable the note below is checked against. Place it at the mouth; the statue is part of " +
                    $"the level. drop= is how far below the mouth the water is ({JetBlackEngineLib.Data.Executable.BgdaExecutable.FishDrop} without it, " +
                    "as in Town), and distance= how far out the jet lands " +
                    $"({JetBlackEngineLib.Data.Executable.BgdaExecutable.FishDistance} without it). It spouts 135° on from its facing: at 0° " +
                    "towards 135°, and to spout towards 0°, face it 225°. EU version only. ";
        }
        else if (c.Name == LevelObjects.WaterSpoutClass)
        {
            intro = "The sewers' outfall: a wide, gushing spray that falls 56 units, too much for a fountain. For a thin, calm jet see " +
                    $"{LevelObjects.FishClass}. With {JetBlackEngineLib.Data.Executable.BgdaExecutable.SpittingFishName} in the executable, a " +
                    "WaterSpout placed in Town becomes a fish. ";
        }

        // one of the ordinary kinds as itself: it may be a Champion by chance
        if (choice.Title == null && LevelObjects.IsChampionClass(c.Name))
        {
            intro += $"With {JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionsCardName} in the executable it may be a " +
                     $"Champion by chance ({JetBlackEngineLib.Data.Executable.BgdaExecutable.ChampionChanceText}); " +
                     (LevelObjects.ReadsChampion(c.Name)
                         ? $"champion=1 makes it one always: see {ChampionTitle}{c.Name}. "
                         : "the game gives it no properties, so champion= does nothing on it. ");
        }

        string text;
        if (c.Name == LevelObjects.ItemPropClass)
        {
            text = "An item lying on the ground: the one its item= property names in item text, as the shops have it " +
                   "(item=ltMace+1), with the item's own model; without one it's a healing potion. The game reads item= only " +
                   "with the ItemProp fix in the executable (Executable Tuning: Items, In levels).";
        }
        else if (c.Archive == null)
        {
            text = c.ArchiveProperty != null
                ? $"It shows a model from the archive its {c.ArchiveProperty}= property names: choose “A model from an archive” to set one up."
                : "It has no model of its own.";
        }
        else if (InGob(c.Archive))
        {
            text = $"Its model comes from {c.Archive}, which {gobName} holds.";
        }
        else if (_discArchives.TryGetValue(c.Archive, out var size))
        {
            text = $"Its model comes from {c.Archive}, which {gobName} doesn't hold: the game loads it from the disc " +
                   $"({size / 1024:N0} KB) when the level starts. Add it to the GOB with Add Archive… in the explorer " +
                   "to keep it with the level.";
        }
        else
        {
            text = $"Its model comes from {c.Archive}, which isn't in {gobName} or on the game disc. Add it to the GOB first.";
        }

        if (c.ExtraArchive != null) text += $" It also loads {c.ExtraArchive}.";
        text += c.Parts > 0
            ? $" It takes {1 + c.Parts} of the level's {SlotName(c.Size)}: its own and one for each of the {c.Parts} hit zones it makes."
            : $" It takes one of the level's {SlotName(c.Size)}.";
        if (c.Name == LevelObjects.BeholderClass && !InGob(c.Archive ?? ""))
            text += " Where the level hasn't Xantam already, his archive takes about 2.1 MB of its memory: the level budget shows " +
                    "whether it has room.";
        if (c.Name == LevelObjects.DragonClass && !InGob(c.Archive ?? ""))
            text += " Where the level hasn't Ciraxis already, his archive takes about 2.1 MB of its memory: the level budget shows " +
                    "whether it has room.";
        ClassInfo.Full = intro + text + " " + BgdaObjectGroups.UsageText(c.Name);
        UpdateItemPropNote();
    }

    /// <summary>
    /// Puts a choice's preset properties (Mini Beholder's scale=50) in the box when it is empty or holds the last preset shown;
    /// a choice without one clears a preset left there. Properties typed by hand stay.
    /// </summary>
    private void ShowPreset(string? preset)
    {
        if (PropertiesBox == null) return; // still being built
        var typed = PropertiesBox.Text.Trim();
        if (typed.Length > 0 && typed != _presetShown) return;
        _presetShown = preset;
        PropertiesBox.Text = preset ?? "";
    }

    private void PropertiesBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateItemPropNote();
        UpdateParts();
    }

    /// <summary>The properties typed in the box, one a line.</summary>
    private List<string> TypedProperties() =>
        PropertiesBox.Text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();

    /// <summary>
    /// For an ItemProp, what the game lays with the properties as typed; for a Beholder (Mini Beholder too), whether it is
    /// Xantam or a mini beholder and how big; for a spider, whether it is a Sword or Phase Spider; for a monster, whether it is a
    /// Champion; for any object, how wide its prompt is on its line and when its deathScript runs; and what is wrong with them.
    /// </summary>
    private void UpdateItemPropNote()
    {
        if (PropertiesHint == null || ItemPropProblem == null || PropertiesBox == null || ModelMode == null || ClassList == null ||
            _propertiesHint == null)
        {
            return; // still being built
        }

        ItemPropNote? note = null;
        if (ModelMode.IsChecked != true && ClassList.SelectedItem is ClassChoice choice)
        {
            var properties = PropertiesBox.Text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
            note = LevelObjectChecks.Describe(choice.Class.Name, properties, App.Settings.Get(LevelItemPropCheck.ExecutableSetting, ""),
                new[] { _dataPath, App.Settings.Get("Files.DataPath", "") });
            note = LevelObjectNotes.AddTo(note, choice.Class.Name, properties, _version, _levelText);
        }

        PropertiesHint.Text = note is { Note.Length: > 0 } ? note.Note : _propertiesHint;
        ItemPropProblem.Text = note?.Problem ?? "";
        ItemPropProblem.Visibility = note?.Problem == null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The level-budget pool an object of <paramref name="size"/> bytes takes a slot in.</summary>
    private static string SlotName(int size) => BgdaLevelBudget.PoolFor(size) switch
    {
        BgdaPool.Small => "small-object slots",
        BgdaPool.Medium => "monster and character slots",
        _ => "large-creature slots"
    };

    private void ClassList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ClassList.SelectedItem is ClassChoice) Add_Click(sender, e);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // A model from an archive
    // ─────────────────────────────────────────────────────────────────────────

    private void ArchiveBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ClearProblem();
        var names = new List<string>();
        if (ArchiveBox.SelectedItem is ArchiveChoice archive)
        {
            try
            {
                names = archive.Lmp.EffectiveEntryNames();
            }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException)
            {
                // Not an archive these files can be listed from: nothing to choose.
            }
        }

        List<string> Of(string extension) =>
            names.Where(n => n.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).ToList();

        ModelBox.ItemsSource = Of(".vif");
        TextureBox.ItemsSource = Of(".tex");
        AnimationBox.ItemsSource = Of(".anm");
        ModelBox.SelectedIndex = ModelBox.Items.Count > 0 ? 0 : -1;
        AnimationBox.SelectedIndex = AnimationBox.Items.Count > 0 ? 0 : -1;
        if (TextureBox.SelectedIndex < 0 && TextureBox.Items.Count > 0) TextureBox.SelectedIndex = 0;

        ShowParts();
        ModelInfo.Full =
            "The game shows it with its UserParamProp object: the model, with the texture, playing the animation " +
            "over and over. It doesn't talk, walk about or fight. It takes one of the level's " +
            $"{SlotName(BgdaObjectClasses.Find(LevelObjects.ModelPropClass)?.Size ?? 0)}." +
            (AnimationBox.Items.Count == 0 && ModelBox.Items.Count > 0
                ? " This archive has no animation (.anm), which UserParamProp needs."
                : "");
    }

    /// <summary>The texture named like the model, when the archive has one, and the model's parts.</summary>
    private void ModelBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowParts();
        if (ModelBox.SelectedItem is not string model) return;
        var texture = Path.GetFileNameWithoutExtension(model) + ".tex";
        var match = TextureBox.Items.OfType<string>()
            .FirstOrDefault(t => t.Equals(texture, StringComparison.OrdinalIgnoreCase));
        if (match != null) TextureBox.SelectedItem = match;
        else if (TextureBox.SelectedIndex < 0 && TextureBox.Items.Count > 0) TextureBox.SelectedIndex = 0;
    }

    /// <summary>Lists the chosen model's parts to tick (none ticked), or hides the list when it has none.</summary>
    private void ShowParts()
    {
        if (PartsPanel == null || PartsList == null) return; // still being built
        _parts = null;
        if (ArchiveBox.SelectedItem is ArchiveChoice archive && ModelBox.SelectedItem is string model)
        {
            try
            {
                if (archive.Lmp.GetEntryBytes(model) is { } bytes) _parts = VifMeshOptions.Read(bytes, model);
            }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException)
            {
                // Not a model whose parts can be read: nothing to pick.
            }
        }

        var parts = _parts;
        _partChoices = parts == null
            ? new List<PartChoice>()
            : parts.Options.Select(o => new PartChoice(o, LevelModelPropCheck.PartLabel(parts, o), PartTip(parts, o))).ToList();
        PartsList.ItemsSource = _partChoices;
        PartsPanel.Visibility = _partChoices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateParts();
    }

    /// <summary>"+16384: adds the wide-brimmed hat, takes away the bald scalp and the cap".</summary>
    private static string PartTip(VifMeshOptions parts, VifMeshOption option) =>
        $"+{option.Value}" +
        (option.Show != 0 ? $": adds {parts.DescribeMeshes(option.Show)}" : ":") +
        (option.Hide != 0 ? $"{(option.Show != 0 ? "," : "")} takes away {parts.DescribeMeshes(option.Hide)}" : "");

    private void Part_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: PartChoice part } box) return;
        part.IsChosen = box.IsChecked == true;
        ClearProblem();
        UpdateParts();
    }

    /// <summary>The animMask the ticked parts add up to (0: none ticked).</summary>
    private uint ChosenAnimMask() => _partChoices.Where(p => p.IsChosen).Aggregate(0u, (mask, p) => mask | p.Option.Value);

    /// <summary>What the game draws of the model with the parts ticked (or an animMask= typed), and a part taken off again.</summary>
    private void UpdateParts()
    {
        if (PartsInfo == null || PartsProblem == null || PropertiesBox == null) return; // still being built
        var parts = _parts;
        if (parts == null || _partChoices.Count == 0)
        {
            PartsInfo.Full = "";
            PartsProblem.Visibility = Visibility.Collapsed;
            return;
        }

        var chosen = ChosenAnimMask();
        var typed = LevelObjects.AnimMaskValue(TypedProperties());
        uint used;
        if (chosen != 0)
        {
            used = chosen;
            PartsInfo.Full = LevelModelPropCheck.DrawnText(parts, chosen) + $" animMask={chosen} goes into its properties" +
                             (typed != null ? ", before the one typed below, so the game reads this one." : ".");
        }
        else if (typed is { } value and not 0)
        {
            used = value;
            PartsInfo.Full = LevelModelPropCheck.DrawnText(parts, value) + " (the animMask= typed below)";
        }
        else
        {
            used = 0;
            PartsInfo.Full = LevelModelPropCheck.DrawnText(parts, null) + " Tick the parts to add.";
        }

        var takenOff = LevelModelPropCheck.TakenOff(parts, used);
        PartsProblem.Text = takenOff ?? "";
        PartsProblem.Visibility = takenOff == null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Adding
    // ─────────────────────────────────────────────────────────────────────────

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var problem = TryBuild(out var result);
        if (problem != null)
        {
            ProblemText.Text = problem;
            ProblemText.Visibility = Visibility.Visible;
            return;
        }

        Result = result;
        DialogResult = true;
    }

    private void ClearProblem()
    {
        if (ProblemText == null) return;
        ProblemText.Text = "";
        ProblemText.Visibility = Visibility.Collapsed;
    }

    private string? TryBuild(out ObjectData? result)
    {
        result = null;
        if (!TryReadNumber(XBox.Text, out var x) || !TryReadNumber(YBox.Text, out var y) ||
            !TryReadNumber(ZBox.Text, out var z))
        {
            return "Enter the position as numbers, such as -120.5.";
        }

        var properties = TypedProperties();
        foreach (var property in properties)
        {
            if (LevelObjects.CheckProperty(property) is { } bad) return bad;
        }

        string className;
        if (ModelMode.IsChecked == true)
        {
            if (ArchiveBox.SelectedItem is not ArchiveChoice archive) return "Choose an archive.";
            var model = ModelBox.SelectedItem as string ?? "";
            var texture = TextureBox.SelectedItem as string ?? "";
            var animation = AnimationBox.SelectedItem as string ?? "";
            if (LevelObjects.CheckModelProp(archive.Lmp, model, texture, animation) is { } problem) return problem;

            // The game reads the first property of a name, so these come before any typed below.
            properties = LevelObjects.ModelPropProperties(archive.Name, model, texture, animation,
                NoCollideBox.IsChecked == true, ChosenAnimMask()).Concat(properties).ToList();
            className = LevelObjects.ModelPropClass;
        }
        else
        {
            if (ClassList.SelectedItem is not ClassChoice choice) return "Choose what to add.";
            className = choice.Class.Name;
        }

        result = LevelObjects.Create(className, x, y, z, FacingBox.SelectedIndex * LevelObjects.FacingStep, properties);
        return null;
    }

    private static bool TryReadNumber(string text, out float value)
    {
        value = 0;
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
            !double.IsFinite(number) || Math.Abs(number) > 1e6)
        {
            return false;
        }

        value = (float)number;
        return true;
    }
}
