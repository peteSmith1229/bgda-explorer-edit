// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/ArmourWhoMayWear.cs
//
// Who May Wear It… in the ARMOR.YAK explorer (right-click an entry, or a character's look of it): four ticks, one for
// each hero, on every item that wears the entry. Each hero wears their own character's look of an entry (child 0 the
// Archer's, human; 1 the Sorceress's, elf; 2 the Fighter's, dwarf; 3 Drizzt's), so leaving a hero out also means that
// look is never seen.
//
// The setting is the item's, not the look's: it is kept in the executable (the item record's byte +0x1B, with the
// "who may use it" patch, BgdaExecutable.WhoMayUse.cs), as on the Items tab of Executable Tuning. So saving writes the
// executable in place, and GTEXT.LMP when the refusal's texts ("The Archer cannot use this item.") go in or come out.
// ARMOR.YAK itself doesn't change. No WPF types, so it can be driven without a window.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBlackEngineLib.Data.Armour;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;

namespace WorldExplorer;

public sealed class ArmourWhoMayWear
{
    /// <summary>An item that wears the entry, with its ticks as edited.</summary>
    public sealed class Row
    {
        internal Row(ArmourWearer wearer, GameText? names)
        {
            Item = wearer.Item;
            Enchanted = wearer.Enchanted;
            var shown = names?.GetItemName(Item.Name);
            Name = shown is { Length: > 0 } && shown != Item.Name ? $"{shown} ({Item.Name})" : Item.Name;
            Original = WhoMayUse.Normalize(Item.UsableBy);
            Ticked = Original == Heroes.Anyone ? Heroes.All : Original;
        }

        public GameItem Item { get; }

        /// <summary>The item wears the entry as its enchanted look (with a +N).</summary>
        public bool Enchanted { get; }

        /// <summary>"Leather Armour (leatherarmor)": the name the game shows, and the record's.</summary>
        public string Name { get; }

        /// <summary>Who may use it in the executable.</summary>
        public Heroes Original { get; }

        /// <summary>The heroes ticked (all four is anyone; none is a problem).</summary>
        public Heroes Ticked { get; private set; }

        /// <summary>Who may use it once saved.</summary>
        public Heroes Now => WhoMayUse.Normalize(Ticked);

        public bool IsTicked(int heroClass) => ((int)Ticked >> heroClass & 1) != 0;

        public void Tick(int heroClass, bool on)
        {
            var hero = (Heroes)(1 << heroClass);
            Ticked = on ? Ticked | hero : Ticked & ~hero;
        }

        public bool Changed => (Ticked & Heroes.All) != Heroes.Anyone && Now != Original;

        public string? Problem => (Ticked & Heroes.All) == Heroes.Anyone ? $"{Name}: tick at least one hero." : null;
    }

    private ArmourWhoMayWear(int entry, string executablePath, string where, BgdaExecutable exe, string? namesPath, GameText? names,
        string? namesError)
    {
        Entry = entry;
        ExecutablePath = executablePath;
        Where = where;
        Exe = exe;
        NamesPath = namesPath;
        Names = names;
        NamesError = namesError;
        ExecutableProblem = exe.WhoMayUseCantGoIn();
        Rows = exe.ItemsProblem() == null ? exe.ItemsWearing(entry).Select(w => new Row(w, names)).ToList() : new List<Row>();
    }

    /// <summary>
    /// Reads the executable at <paramref name="executablePath"/> (found as <paramref name="where"/> says) and GTEXT.LMP at
    /// <paramref name="namesPath"/> (null: not found) for ARMOR.YAK entry <paramref name="entry"/>. Throws
    /// <see cref="NotSupportedException"/> or <see cref="IOException"/> when the executable can't be read.
    /// </summary>
    public static ArmourWhoMayWear Open(int entry, string executablePath, string where, string? namesPath)
    {
        var exe = BgdaExecutable.Open(executablePath);
        GameText? names = null;
        string? namesError = null;
        if (namesPath != null)
        {
            try
            {
                names = GameText.Read(File.ReadAllBytes(namesPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
                                           or IndexOutOfRangeException)
            {
                namesError = $"{namesPath} can't be read as GTEXT.LMP: {ex.Message}";
            }
        }

        return new ArmourWhoMayWear(entry, executablePath, where, exe, namesError == null ? namesPath : null, names, namesError);
    }

    public int Entry { get; }
    public string ExecutablePath { get; }

    /// <summary>How the executable was found ("the executable last opened or saved in Executable Tuning").</summary>
    public string Where { get; }

    public BgdaExecutable Exe { get; }

    /// <summary>GTEXT.LMP, where the refusal's texts go; null when none was found or it can't be read.</summary>
    public string? NamesPath { get; }

    public GameText? Names { get; }
    public string? NamesError { get; }

    /// <summary>Why items can't be kept to some heroes with this executable, or null.</summary>
    public string? ExecutableProblem { get; }

    public IReadOnlyList<Row> Rows { get; }

    public bool CanEdit => ExecutableProblem == null && Rows.Count > 0;

    /// <summary>
    /// Saving changes GTEXT.LMP: the refusal's texts go in (the executable will have the patch and GTEXT.LMP lacks some), or come out
    /// (the patch comes out of it).
    /// </summary>
    public bool TextsPending =>
        Names != null && CanEdit && (WillHavePatch ? !WhoMayUse.HasTexts(Names) : Exe.HasWhoMayUse && WhoMayUse.HasAnyText(Names));

    /// <summary>Some item of the executable is kept to some heroes once saved.</summary>
    public bool WillHavePatch
    {
        get
        {
            var now = Rows.ToDictionary(r => r.Item.Index, r => r.Now);
            return Exe.GetItems().Any(i => (now.TryGetValue(i.Index, out var mask) ? mask : i.UsableBy) != Heroes.Anyone);
        }
    }

    public bool Changed => Rows.Any(r => r.Changed);

    public bool CanSave => CanEdit && Rows.All(r => r.Problem == null) && (Changed || TextsPending);

    /// <summary>The heroes of the four children whose look of this entry no item lets them wear once saved.</summary>
    public List<int> UnseenLooks() =>
        Rows.Count == 0
            ? new List<int>()
            : Enumerable.Range(0, 4).Where(c => Rows.All(r => !WhoMayUse.Allows(r.Now, c))).ToList();

    /// <summary>Problems (saving is off) and warnings about the ticks as they are, one sentence each.</summary>
    public List<string> Notes()
    {
        var notes = new List<string>();
        if (ExecutableProblem != null)
        {
            notes.Add("Items can't be kept to some heroes with this executable: " + ExecutableProblem);
            return notes;
        }

        notes.AddRange(Rows.Select(r => r.Problem).OfType<string>());
        foreach (var row in Rows)
        {
            if (WhoMayUse.StartingGearProblem(row.Item.Name, row.Now) is { } kit) notes.Add(kit);
        }

        if (WillHavePatch && Names == null)
        {
            notes.Add((NamesError ?? "GTEXT.LMP wasn't found next to ARMOR.YAK or the executable.") +
                      " Without the refusal's texts the “Cannot Equip” box says NF:NotFor0 (the Archer) and so on: choose GTEXT.LMP so " +
                      "they go in.");
        }

        return notes;
    }

    /// <summary>
    /// Which of the entry's four looks the game shows once saved, when some aren't (no item lets their hero wear it): "Then the
    /// game shows only the elf look (the Sorceress's); the human, dwarf and class 3 looks aren't seen." Null when all four are.
    /// </summary>
    public string? LooksNote()
    {
        var unseen = UnseenLooks();
        if (unseen.Count == 0 || Rows.Any(r => r.Problem != null)) return null;
        string Look(int c) => ArmorYakInfo.Characters[c].ToLowerInvariant();
        if (unseen.Count == 4) return "Then no hero wears this entry, so none of its looks is seen in the game.";
        var seen = Enumerable.Range(0, 4).Except(unseen).ToList();
        var heroes = Join(seen.Select(c => WhoMayUse.HeroList[c].Name + "'s").ToList());
        return $"Then the game shows only the {Join(seen.Select(Look).ToList())} look{(seen.Count > 1 ? "s" : "")} ({heroes}); the " +
               $"{Join(unseen.Select(Look).ToList())} look{(unseen.Count > 1 ? "s aren't" : " isn't")} seen.";
    }

    /// <summary>What saving writes, for the window.</summary>
    public string FilesText()
    {
        var exe = $"{Path.GetFileName(ExecutablePath)} — {ExecutablePath} ({Where})";
        var names = NamesPath != null
            ? $"{Path.GetFileName(NamesPath)} — {NamesPath} (only when the refusal's texts go in or come out)"
            : "GTEXT.LMP — not found";
        return "Saving writes, in place:\n" + exe + "\n" + names;
    }

    /// <summary>What a save that couldn't write the executable had set in it (and whether the patch was in before), or null.</summary>
    private WhoMayUseChange? _unwritten;

    private bool? _wasIn;

    /// <summary>What was written, for a notification.</summary>
    public sealed record SaveResult(string Title, string Message, bool TextsWritten, bool IsWarning);

    /// <summary>
    /// Sets the items' masks in the executable (the patch in or out with them) and writes it over <see cref="ExecutablePath"/>,
    /// then GTEXT.LMP over <see cref="NamesPath"/> when its texts must go in or come out. Throws <see cref="ArgumentException"/> or
    /// <see cref="InvalidOperationException"/> (nothing written), or the file system's exceptions.
    /// </summary>
    public SaveResult Save()
    {
        if (Rows.FirstOrDefault(r => r.Problem != null) is { } bad) throw new ArgumentException(bad.Problem);
        if (ExecutableProblem != null) throw new InvalidOperationException(ExecutableProblem);
        var wasIn = _wasIn ?? Exe.HasWhoMayUse;
        var change = Exe.SetWhoMayUse(Rows.ToDictionary(r => r.Item.Index, r => r.Now));
        if (_unwritten is { } earlier)
        {
            // an earlier save set them but couldn't write the file (read-only, say): write it now, saying what that one did
            change = new WhoMayUseChange(Math.Max(earlier.ItemsChanged, change.ItemsChanged), earlier.PatchPutIn || change.PatchPutIn,
                earlier.PatchTakenOut || change.PatchTakenOut);
        }

        if (change.Changed)
        {
            (_unwritten, _wasIn) = (change, wasIn);
            Exe.Save(ExecutablePath);
            (_unwritten, _wasIn) = (null, null);
        }

        // the texts go in with the patch, and come out only when it comes out of this executable (another build may use them)
        var textsWritten = false;
        string? textsError = null;
        var nowIn = Exe.HasWhoMayUse;
        if (Names != null && NamesPath != null && (nowIn || wasIn) && WhoMayUse.UpdateTexts(Names, nowIn))
        {
            try
            {
                File.WriteAllBytes(NamesPath, Names.ToArray());
                textsWritten = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                textsError = $" GTEXT.LMP couldn't be written ({ex.Message}): the refusal's texts didn't go " +
                             (nowIn ? "in, so the “Cannot Equip” box says NF:NotFor0 and so on until they do." : "out (they do no harm).");
            }
        }

        var who = Rows.Select(r => $"{r.Name}: {WhoMayUse.Describe(r.Now)}").ToList();
        var exeName = Path.GetFileName(ExecutablePath);
        var patch = change.PatchPutIn
            ? $" The “who may use it” patch went into {exeName}."
            : change.PatchTakenOut
                ? $" No item is kept to some heroes now, so the “who may use it” patch came out of {exeName}."
                : "";
        var texts = textsWritten
            ? Exe.HasWhoMayUse ? " The refusal's texts went into GTEXT.LMP." : " Its texts came out of GTEXT.LMP."
            : "";
        var written = change.Changed
            ? textsWritten ? $"Saved {ExecutablePath} and {NamesPath}." : $"Saved {ExecutablePath}."
            : textsWritten ? $"Saved {NamesPath}." : "Nothing needed saving.";
        if (nowIn && Names == null) textsError ??= " GTEXT.LMP wasn't found, so the “Cannot Equip” box says NF:NotFor0 and so on: " +
                                                   "open Who May Wear It… again and choose it, so the refusal's texts go in.";
        var files = (change.Changed ? 1 : 0) + (textsWritten ? 1 : 0);
        var rebuild = files == 0 ? "" : $" Rebuild the ISO with {(files == 1 ? "it" : "them")}.";
        return new SaveResult($"Who may wear {ArmorYakInfo.EntryName(Entry)} (entry {Entry})",
            string.Join("\n", who) + "\n" + written + patch + texts + (textsError ?? "") + rebuild, textsWritten, textsError != null);
    }

    /// <summary>
    /// The Details line of a character's look (<paramref name="child"/>) of <paramref name="entry"/>: the items that wear it and who
    /// may, and whether this look's hero is one, from the executable <paramref name="exe"/> (null: <paramref name="missing"/> says why).
    /// </summary>
    public static string DetailsLine(BgdaExecutable? exe, string? exeName, string? missing, GameText? names, int entry, int child)
    {
        const string how = " (right-click › Who May Wear It…)";
        if (exe == null)
            return "Who may wear it: kept in the executable, with each item" + how + ". " + missing;
        List<ArmourWearer> wearers;
        try
        {
            wearers = exe.ItemsWearing(entry);
        }
        catch (InvalidOperationException ex)
        {
            return $"Who may wear it: {exeName}'s items can't be read: {ex.Message}";
        }

        if (wearers.Count == 0)
            return $"Who may wear it: no item of {exeName} wears this entry; point one at it in Executable Tuning (Items, Model).";
        var list = wearers.Select(w => new Row(w, names)).ToList();
        var items = string.Join("; ", list.Select(r => $"{r.Name}{(r.Enchanted ? " with a +N" : "")}: {WhoMayUse.Describe(r.Original)}"));
        if (child is < 0 or > 3) return $"Who may wear it ({exeName}): {items}{how}.";
        var hero = WhoMayUse.HeroList[child].Name;
        var shown = list.Any(r => WhoMayUse.Allows(r.Original, child))
            ? ""
            : $" {char.ToUpperInvariant(hero[0])}{hero[1..]} {(list.Count == 1 ? "may not wear it" : "may wear none of them")}, so this " +
              "look isn't seen in the game.";
        return $"Who may wear it ({exeName}): {items}{how}.{shown}";
    }

    /// <summary>"the Sorceress": the hero who wears child <paramref name="child"/>'s look (by class).</summary>
    public static string HeroOf(int child) => child is >= 0 and < 4 ? WhoMayUse.HeroList[child].Name : $"class {child}";

    private static string Join(IReadOnlyList<string> parts) =>
        parts.Count < 2 ? string.Join("", parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
}
