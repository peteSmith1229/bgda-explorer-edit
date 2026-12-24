// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/LevelItemPropCheck.cs
//
// What an ItemProp object lays on the ground, for the level view (LevelObjectPropertiesArea, AddObjectWindow):
// its item= property read as the game reads it, checked against the executable that will run the level
// (BgdaExecutable.CheckItemProp): the ItemProp fix, the item's name and words, Corrosive's words. The
// executable is the one last opened or saved in Executable Tuning (ExecutableSetting), or else SLES_506.72 or SLUS_200.35
// next to the game's data (two folders up from BG\DATA, as on the disc); one of the other version of the game than the level's is
// passed over. The names the game shows come from
// GTEXT.LMP found like the Items tab finds it. Both are read once and again only when the file changes.
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

/// <summary>
/// What the level view says about an object's properties (an ItemProp's item, a Beholder's size: LevelBeholderCheck): a line
/// about what the game makes of them, and what is wrong (null when nothing is).
/// </summary>
public sealed record ItemPropNote(string Note, string? Problem);

public static class LevelItemPropCheck
{
    /// <summary>The setting that keeps the executable last opened or saved in Executable Tuning.</summary>
    public const string ExecutableSetting = "Bgda.Executable";

    /// <summary>The executable's name on the disc: the EU version's, then the US one's.</summary>
    private static readonly string[] ExecutableNames = { "SLES_506.72", "SLUS_200.35" };

    private static readonly object Lock = new();
    private static (string Path, DateTime Written, long Length, BgdaExecutable? Exe, string? Error)? _exe;
    private static (string Path, DateTime Written, long Length, GameText? Names)? _names;

    /// <summary>
    /// The executable to check against and where it came from: <paramref name="remembered"/> (the one last opened or saved in
    /// Executable Tuning) when it is there, else SLES_506.72 (or the US version's SLUS_200.35) in one of <paramref name="dataFolders"/> or the two folders above
    /// it; null when there is none. A remembered one of the other version of the game than the level's (the first of the folders, by the
    /// executable near it) isn't used: the EU game's executable says nothing about a level of the US game, nor the other way round.
    /// </summary>
    public static string? FindExecutable(string? remembered, IEnumerable<string?> dataFolders, out string where)
    {
        var folders = dataFolders.ToList();
        if (!string.IsNullOrWhiteSpace(remembered) && File.Exists(remembered) && !IsOtherVersion(remembered, folders))
        {
            where = "the executable last opened or saved in Executable Tuning";
            return remembered;
        }

        foreach (var folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) continue;
            var dir = new DirectoryInfo(folder);
            for (var up = 0; up < 3 && dir != null; up++, dir = dir.Parent)
            {
                foreach (var name in ExecutableNames.SelectMany(n => new[] { n, n.ToLowerInvariant() }))
                {
                    var path = Path.Combine(dir.FullName, name);
                    if (!File.Exists(path)) continue;
                    where = "the executable next to the game's data";
                    return path;
                }
            }
        }

        where = "";
        return null;
    }

    /// <summary>True when the executable is known to be of another version than the game whose data the level is in.</summary>
    private static bool IsOtherVersion(string executable, IEnumerable<string?> dataFolders) =>
        BgdaDisc.VersionOfFolder(dataFolders.FirstOrDefault(f => !string.IsNullOrWhiteSpace(f))) is { } level &&
        BgdaDisc.VersionOfExecutable(executable) is { } version && version != level;

    /// <summary>
    /// What an ItemProp with <paramref name="properties"/> lays in the level, checked against the executable
    /// <see cref="FindExecutable"/> finds; when there is none, only how the properties are written is checked.
    /// </summary>
    public static ItemPropNote Describe(IReadOnlyList<string> properties, string? remembered, IReadOnlyList<string?> dataFolders)
    {
        var unread = LevelObjects.ItemPropUnread(properties);
        var path = FindExecutable(remembered, dataFolders, out var where);
        if (path == null)
        {
            return new ItemPropNote(
                "There is no executable to check the item against: open yours in Executable Tuning, or keep SLES_506.72 (US: SLUS_200.35) next to " +
                "the game's data. The game needs the ItemProp fix (Executable Tuning: Items, In levels) to read item=.",
                unread.Count > 0 ? string.Join(" ", unread) : null);
        }

        var (exe, error) = LoadExecutable(path);
        if (exe == null)
        {
            return new ItemPropNote($"The item can't be checked against {path}: {error}",
                unread.Count > 0 ? string.Join(" ", unread) : null);
        }

        ItemPropCheck check;
        try
        {
            check = exe.CheckItemProp(properties);
        }
        catch (InvalidOperationException ex)
        {
            return new ItemPropNote($"The item can't be checked against {path}: {ex.Message}",
                unread.Count > 0 ? string.Join(" ", unread) : null);
        }

        var names = LoadNames(new[] { Path.GetDirectoryName(path) }.Concat(dataFolders));
        var items = exe.GetItems();
        string lays;
        if (check.Problems.Count > 0 && check.Text == LevelObjects.ItemPropDefault && check.Typed != null)
        {
            // without the fix (or with item= written so the game doesn't read it): a healing potion; say what item= would give
            lays = "The game lays a healing potion" +
                   (check.Parsed.ItemIndex >= 0 ? $"; with the ItemProp fix it would lay {Describe(exe, items, check.Parsed, names)}." : ".");
        }
        else if (check.Parsed.ItemIndex < 0)
        {
            lays = "The game lays a shortbow (the item it makes from a name it doesn't know).";
        }
        else if (check.Typed == null)
        {
            lays = "There is no item= property, so the game lays a healing potion.";
        }
        else
        {
            lays = $"The game lays: {Describe(exe, items, check.Parsed, names)}.";
        }

        return new ItemPropNote($"{lays} Checked against {where} ({path}).",
            check.Problems.Count > 0 ? string.Join(" ", check.Problems) : null);
    }

    /// <summary>"Lt. Mace (+1), damage 2–7": the name the game shows (GTEXT.LMP, else the record's), the modifiers, and the damage or armour.</summary>
    private static string Describe(BgdaExecutable exe, IReadOnlyList<GameItem> items, ParsedItem parsed, GameText? names)
    {
        var item = items[parsed.ItemIndex];
        var name = names?.GetItemName(item.Name) is { Length: > 0 } shown ? shown : item.Name;
        var extras = ItemBits.Describe(parsed.Flags, ItemBits.Has(parsed.Flags, ItemBits.Metal));
        var text = extras.Length > 0 ? $"{name} ({extras})" : name;
        if (parsed.Count > 1) text = $"{parsed.Count} × {text}";
        if (item.Category == ItemCategory.Weapon && item.Stance != ItemStance.Ammunition)
        {
            var (min, max) = ItemFormulas.Damage(item, parsed.Flags, exe.GetMaterialMultipliers());
            text += $", damage {min}–{max}";
        }
        else if (item.Category == ItemCategory.Armour)
        {
            text += $", armour {ItemFormulas.Armour(item, parsed.Flags)}";
        }

        return text;
    }

    /// <summary>The executable at <paramref name="path"/>, read once and again only when the file changes (LevelBeholderCheck too).</summary>
    internal static (BgdaExecutable? Exe, string? Error) LoadExecutable(string path)
    {
        lock (Lock)
        {
            try
            {
                var info = new FileInfo(path);
                if (_exe is { } cached && cached.Path == path && cached.Written == info.LastWriteTimeUtc && cached.Length == info.Length)
                    return (cached.Exe, cached.Error);
                BgdaExecutable? exe = null;
                string? error = null;
                try
                {
                    exe = BgdaExecutable.Open(path);
                }
                catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
                {
                    error = ex.Message;
                }

                _exe = (path, info.LastWriteTimeUtc, info.Length, exe, error);
                return (exe, error);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (null, ex.Message);
            }
        }
    }

    internal static GameText? LoadNames(IEnumerable<string?> folders)
    {
        var path = ItemEditorModel.FindGameFile("GTEXT.LMP", folders);
        if (path == null) return null;
        lock (Lock)
        {
            try
            {
                var info = new FileInfo(path);
                if (_names is { } cached && cached.Path == path && cached.Written == info.LastWriteTimeUtc && cached.Length == info.Length)
                    return cached.Names;
                GameText? names = null;
                try
                {
                    names = GameText.Read(File.ReadAllBytes(path));
                }
                catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException)
                {
                    // not a GTEXT.LMP the names can be read from: the records' own names are shown
                }

                _names = (path, info.LastWriteTimeUtc, info.Length, names);
                return names;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
