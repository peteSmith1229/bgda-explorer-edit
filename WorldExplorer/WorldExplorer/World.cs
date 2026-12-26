/*  Copyright (C) 2012 Ian Brown

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

using JetBlackEngineLib;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Textures;
using JetBlackEngineLib.Data.World;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;

namespace WorldExplorer;

public class World
{
    private bool _loaded;

    /// <summary>
    /// What each archive's pending-edit layer looked like when it was last
    /// written to disk. Pending edits are cumulative since the file was opened
    /// (the in-memory archive bytes are never rewritten), so every save must
    /// include all of them; "unsaved" means "changed since the last save".
    /// </summary>
    private readonly Dictionary<LmpFile, SavedState> _savedStates = new();

    /// <summary>The archives added to the GOB when it was last saved.</summary>
    private LmpFile[] _savedAddedArchives = Array.Empty<LmpFile>();

    /// <summary>The archives deleted from the GOB when it was last saved.</summary>
    private LmpFile[] _savedDeletedArchives = Array.Empty<LmpFile>();

    public readonly string DataPath;
    public readonly EngineVersion EngineVersion;
    public readonly string Name;
    public CacheFile? HdrDatFile;

    public WorldData? WorldData = null;

    public GobFile? WorldGob;
    public LmpFile? WorldLmp;
    public WorldTexFile? WorldTex;

    /// <summary>
    /// The level's .TEX file as it must be saved with the pending level edits: set while a texture's
    /// picture has been changed (the level's table then points into this file, not the one on disk),
    /// null while the textures are as they were opened.
    /// </summary>
    public byte[]? PendingTex;

    /// <summary>
    /// True once a changed .TEX has been written this session, so that a later save with the changes
    /// undone writes the opened file's bytes back rather than leaving the changed one beside the GOB.
    /// </summary>
    public bool TexRewritten;

    /// <summary>
    /// Voices and talking animations added to the level's lists (Copy a Conversation from Another Level…): they go in the banks beside the GOB
    /// (.VAT, .VBF, .VBG, .VBI, .VBS) when it is saved.
    /// </summary>
    public readonly PendingVoices Voices = new();

    public YakFile? WorldYak;
    public SdbFile? WorldSdb;
    public DdfFile? WorldDdf;

    /// <summary>
    /// CLP entry hash → (archive, entry label) for every archive loaded
    /// alongside an opened DDF. The DDF tree resolves entity asset hashes
    /// through here. Empty for non-DDF flows.
    /// </summary>
    public readonly Dictionary<uint, ClpAssetRef> AssetIndex = new();
    public readonly List<ClpFile> LoadedClps = new();

    public World(EngineVersion engineVersion, string dataPath, string name)
    {
        EngineVersion = engineVersion;
        DataPath = dataPath ?? throw new ArgumentNullException(nameof(dataPath));
        Name = name;
    }

    /// <summary>
    /// The version of Dark Alliance the opened file is for (<see cref="BgdaDisc"/>): by the executable near its folder, else by what is in
    /// it. Worked out once, so it stays the same while the file is open.
    /// </summary>
    public BgdaVersion GameVersion => _gameVersion ??= BgdaDisc.VersionOf(EditableArchives, DataPath);

    private BgdaVersion? _gameVersion;

    /// <summary>Full path of the opened file.</summary>
    public string FilePath => Path.Combine(DataPath, Name);

    /// <summary>
    /// Reads and parses the file. Pure data work — no WPF objects are created —
    /// so it is safe to run on a background thread. Calling it again is a no-op.
    /// </summary>
    public void Load()
    {
        if (_loaded) return;
        LoadCore();
        _loaded = true;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Unsaved-change tracking
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Archives whose edits are written by Save (CLPs are read-only).</summary>
    public IEnumerable<LmpFile> EditableArchives
    {
        get
        {
            if (WorldGob != null) return WorldGob.Directory.Values;
            if (WorldLmp != null && WorldLmp is not ClpFile) return new[] { WorldLmp };
            return Array.Empty<LmpFile>();
        }
    }

    /// <summary>Records the current pending state of <paramref name="archives"/> as saved.</summary>
    public void MarkSaved(IEnumerable<LmpFile> archives)
    {
        foreach (var lmp in archives)
        {
            _savedStates[lmp] = SavedState.Capture(lmp);
        }

        if (WorldGob != null)
        {
            _savedAddedArchives = AddedArchives().ToArray();
            _savedDeletedArchives = DeletedArchives().ToArray();
        }
    }

    public bool HasUnsavedChanges() => IsArchiveListUnsaved() || EditableArchives.Any(HasUnsavedChanges) ||
                                       WorldYak?.HasUnsavedChanges == true;

    /// <summary>The archives added to the GOB since it was opened.</summary>
    private IEnumerable<LmpFile> AddedArchives()
    {
        var gob = WorldGob;
        return gob == null ? Enumerable.Empty<LmpFile>() : gob.AddedArchives.Select(name => gob.Directory[name]);
    }

    /// <summary>The archives of the opened GOB deleted since it was opened.</summary>
    private IEnumerable<LmpFile> DeletedArchives()
    {
        var gob = WorldGob;
        return gob == null ? Enumerable.Empty<LmpFile>() : gob.DeletedArchives.Select(name => gob.FindDeletedArchive(name)!);
    }

    /// <summary>True when archives were added to, deleted from or put back in the GOB since the last save.</summary>
    public bool IsArchiveListUnsaved() => !AddedArchives().SequenceEqual(_savedAddedArchives) ||
                                          !DeletedArchives().ToHashSet().SetEquals(_savedDeletedArchives);

    /// <summary>
    /// The GOB's archive-list changes since the last save, as "Added", "Deleted" or "Restored" and the
    /// archive's name.
    /// </summary>
    public IEnumerable<(string Change, string Archive)> UnsavedArchiveListChanges()
    {
        foreach (var lmp in AddedArchives().Where(lmp => !_savedAddedArchives.Contains(lmp))) yield return ("Added", lmp.Name);
        var deleted = DeletedArchives().ToList();
        foreach (var lmp in deleted.Where(lmp => !_savedDeletedArchives.Contains(lmp))) yield return ("Deleted", lmp.Name);
        foreach (var lmp in _savedDeletedArchives.Where(lmp => !deleted.Contains(lmp))) yield return ("Restored", lmp.Name);
    }

    /// <summary>True when <paramref name="lmp"/> was added to the GOB and the GOB hasn't been saved since.</summary>
    public bool IsArchiveUnsaved(LmpFile lmp) => AddedArchives().Contains(lmp) && !_savedAddedArchives.Contains(lmp);

    public bool HasUnsavedChanges(LmpFile lmp)
        => _savedStates.TryGetValue(lmp, out var saved) ? !saved.Matches(lmp) : lmp.IsDirty;

    /// <summary>Number of entries (across all archives) changed since the last save.</summary>
    public int CountUnsavedEntries()
    {
        var count = UnsavedArchiveListChanges().Count();
        count += WorldYak?.CountUnsavedChanges() ?? 0;
        foreach (var lmp in EditableArchives)
        {
            if (!HasUnsavedChanges(lmp)) continue;
            var names = new HashSet<string>(lmp.PendingEdits.Keys, StringComparer.OrdinalIgnoreCase);
            names.UnionWith(lmp.PendingDeletions);
            count += names.Count(name => IsEntryUnsaved(lmp, name));
            _savedStates.TryGetValue(lmp, out var saved);
            count += Math.Max(0, lmp.PendingAdditions.Count - (saved?.Additions.Length ?? 0));
        }
        return count;
    }

    /// <summary>
    /// The edited bytes the last save wrote for <paramref name="entryName"/>.
    /// False when the saved file holds the entry as it was opened. Don't modify the result.
    /// </summary>
    public bool TryGetSavedEdit(LmpFile lmp, string entryName, [NotNullWhen(true)] out byte[]? data)
    {
        data = null;
        return _savedStates.TryGetValue(lmp, out var saved) && saved.Edits.TryGetValue(entryName, out data);
    }

    /// <summary>
    /// The bytes the last save wrote for <paramref name="entryName"/> when it was an entry added since opening.
    /// Don't modify the result.
    /// </summary>
    public bool TryGetSavedAddition(LmpFile lmp, string entryName, [NotNullWhen(true)] out byte[]? data)
    {
        data = null;
        if (!_savedStates.TryGetValue(lmp, out var saved)) return false;
        foreach (var (name, bytes) in saved.Additions)
        {
            if (!string.Equals(name, entryName, StringComparison.OrdinalIgnoreCase)) continue;
            data = bytes;
            return true;
        }

        return false;
    }

    /// <summary>True when the last save took <paramref name="entryName"/> out of the archive.</summary>
    public bool IsSavedDeletion(LmpFile lmp, string entryName) =>
        _savedStates.TryGetValue(lmp, out var saved) && saved.Deletions.Contains(entryName);

    /// <summary>True when <paramref name="entryName"/> was edited or deleted since the last save.</summary>
    public bool IsEntryUnsaved(LmpFile lmp, string entryName)
    {
        _savedStates.TryGetValue(lmp, out var saved);
        if (lmp.IsAdded(entryName))
        {
            var added = lmp.GetEntryBytes(entryName);
            return saved == null || !saved.Additions.Any(a =>
                string.Equals(a.Name, entryName, StringComparison.OrdinalIgnoreCase) && ReferenceEquals(a.Data, added));
        }

        if (lmp.PendingEdits.TryGetValue(entryName, out var data))
        {
            if (saved == null || !saved.Edits.TryGetValue(entryName, out var savedData) ||
                !ReferenceEquals(data, savedData))
            {
                return true;
            }
        }

        var deleted = lmp.PendingDeletions.Contains(entryName);
        var savedDeleted = saved?.Deletions.Contains(entryName) ?? false;
        return deleted != savedDeleted;
    }

    private sealed class SavedState
    {
        public Dictionary<string, byte[]> Edits { get; private init; } = null!;
        public HashSet<string> Deletions { get; private init; } = null!;
        public (string Name, byte[] Data)[] Additions { get; private init; } = null!;

        public static SavedState Capture(LmpFile lmp) => new()
        {
            Edits = new Dictionary<string, byte[]>(lmp.PendingEdits, StringComparer.OrdinalIgnoreCase),
            Deletions = new HashSet<string>(lmp.PendingDeletions, StringComparer.OrdinalIgnoreCase),
            Additions = lmp.PendingAdditions.ToArray()
        };

        /// <summary>Same pending state as when captured (edits compared by array identity).</summary>
        public bool Matches(LmpFile lmp)
        {
            if (lmp.PendingEdits.Count != Edits.Count) return false;
            foreach (var (name, data) in lmp.PendingEdits)
            {
                if (!Edits.TryGetValue(name, out var savedData) || !ReferenceEquals(data, savedData)) return false;
            }

            if (!Deletions.SetEquals(lmp.PendingDeletions)) return false;

            if (lmp.PendingAdditions.Count != Additions.Length) return false;
            for (var i = 0; i < Additions.Length; i++)
            {
                if (!string.Equals(lmp.PendingAdditions[i].Name, Additions[i].Name, StringComparison.OrdinalIgnoreCase) ||
                    !ReferenceEquals(lmp.PendingAdditions[i].Data, Additions[i].Data))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private void LoadCore()
    {
        var ext = (Path.GetExtension(Name) ?? "").ToLower();

        switch (ext)
        {
            case ".gob":
                var texFileName = Path.GetFileNameWithoutExtension(Name) + ".tex";
                var textFilePath = Path.Combine(DataPath, texFileName);
                WorldGob = new GobFile(EngineVersion, Path.Combine(DataPath, Name));
                WorldTex = File.Exists(textFilePath) ? new WorldTexFile(EngineVersion, textFilePath) : null;
                break;
            case ".lmp":
                var data = File.ReadAllBytes(Path.Combine(DataPath, Name));
                WorldLmp = new LmpFile(EngineVersion, Name, data, 0, data.Length);
                break;
            case ".clp":
                var clpData = File.ReadAllBytes(Path.Combine(DataPath, Name));
                var clp = new ClpFile(EngineVersion, Name, clpData, 0, clpData.Length);
                WorldLmp = clp;
                AttachClpResolvers(clp);
                break;
            case ".ddf":
                WorldDdf = DdfFile.Read(Path.Combine(DataPath, Name));
                LoadDdfWithSiblings();
                break;
            case ".sdb":
                var sdbData = File.ReadAllBytes(Path.Combine(DataPath, Name));
                WorldSdb = new SdbFile(Name, sdbData);
                break;
            case ".yak":
                var yakData = File.ReadAllBytes(Path.Combine(DataPath, Name));
                WorldYak = new YakFile(EngineVersion, Name, yakData);
                break;
            case ".hdr":
                var baseName = Name[..^4];
                var hdrData = File.ReadAllBytes(Path.Combine(DataPath, Name));
                var datData = File.ReadAllBytes(Path.Combine(DataPath, baseName + ".DAT"));
                HdrDatFile = new CacheFile(EngineVersion, baseName, hdrData, datData);
                break;
            default:
                throw new NotSupportedException("Unsupported file type");
        }
    }

    /// <summary>
    /// For an opened .CLP: walk the file's directory + every ancestor up to
    /// the BoS DATA root, collect SDB names + every CLP archive's hashes +
    /// every DDF's role/pair maps, and wire RoleResolver / TexturePairResolver
    /// onto the focus CLP so its directory entries get correct extensions and
    /// the model viewer can pair meshes with the right textures. We don't
    /// keep the other archives loaded — only the focused one.
    /// </summary>
    private void AttachClpResolvers(ClpFile focusClp)
    {
        if (EngineVersion != EngineVersion.BrotherhoodOfSteel) return;

        var directoriesToScan = WalkUpToBosRoot(DataPath);

        var clpHashes = new HashSet<uint>();
        ClpFile.CollectHashesFromBytes(focusClp.FileData, clpHashes);
        foreach (var d in directoriesToScan)
        {
            foreach (var path in Directory.EnumerateFiles(d, "*.CLP", SearchOption.TopDirectoryOnly))
            {
                if (string.Equals(Path.GetFullPath(path),
                        Path.GetFullPath(Path.Combine(DataPath, focusClp.Name)),
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    if (new FileInfo(path).Length > 200_000_000) continue;
                    ClpFile.CollectHashesFromBytes(File.ReadAllBytes(path), clpHashes);
                }
                catch { }
            }
        }

        var sdbNames = LoadAllSdbNames(directoriesToScan);
        if (sdbNames.Count == 0) return;

        var combinedRoles = new Dictionary<uint, DdfFile.AssetRole>();
        var combinedPairs = new Dictionary<uint, uint>();
        foreach (var d in directoriesToScan)
        {
            foreach (var ddfPath in Directory.EnumerateFiles(d, "*.DDF", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var ddf = DdfFile.Read(ddfPath);
                    ddf.Parse(sdbNames, clpHashes);
                    foreach (var (hash, role) in ddf.RoleByClpHash) combinedRoles.TryAdd(hash, role);
                    foreach (var (mesh, tex) in ddf.TextureForMesh) combinedPairs.TryAdd(mesh, tex);
                    WorldDdf ??= ddf;
                }
                catch { }
            }
        }

        focusClp.RoleResolver = h => combinedRoles.TryGetValue(h, out var r) ? RoleToExtension(r) : null;
        focusClp.TexturePairResolver = h => combinedPairs.TryGetValue(h, out var t) ? t : null;
    }

    /// <summary>
    /// For an opened .DDF: scan ONLY the file's own directory. We deliberately
    /// don't walk up to the root, so opening a level DDF (e.g.
    /// C3/GARDEN/GARDEN.DDF) doesn't pull in ALL.DDF + GLOBAL.CLP + every
    /// other shared archive. Hashes the level DDF references but that aren't
    /// in any local archive show up as "[not loaded]" leaves in the tree —
    /// the user can open the relevant global archive separately.
    /// </summary>
    private void LoadDdfWithSiblings()
    {
        if (EngineVersion != EngineVersion.BrotherhoodOfSteel || WorldDdf == null) return;

        // Load every CLP under the BoS data root (recursive). This makes the
        // ALL.DDF cat-8 entries resolve their level-world hashes — those live
        // in per-level archives like C1/BAR/BAR.CLP, C3/RINS_3/RINS_3.CLP,
        // etc. — and surfaces other cross-archive references too (e.g. PC/
        // animation archives that ALL.DDF entities point at). Top-level-only
        // loading was leaving cat-8 entities with empty asset lists and
        // skipping any reference outside the immediate directory.
        var rootDir = FindBosRoot(DataPath) ?? DataPath;
        var clpHashes = new HashSet<uint>();
        var loadedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(rootDir, "*.CLP", SearchOption.AllDirectories))
        {
            if (!loadedPaths.Add(Path.GetFullPath(path))) continue;
            try
            {
                if (new FileInfo(path).Length > 200_000_000) continue;
                var bytes = File.ReadAllBytes(path);
                var loaded = new ClpFile(EngineVersion, Path.GetFileName(path), bytes, 0, bytes.Length);
                loaded.ReadDirectory();
                foreach (var (label, _) in loaded.Directory)
                {
                    if (loaded.HashByLabel.TryGetValue(label, out var h))
                    {
                        clpHashes.Add(h);
                        AssetIndex.TryAdd(h, new ClpAssetRef(loaded, label));
                    }
                }
                LoadedClps.Add(loaded);
            }
            catch { }
        }

        // Same expanded scope for SDB names — entity names live in level-
        // specific SDBs that the top-level scan wouldn't pick up.
        var sdbDirs = new List<string> { rootDir };
        try
        {
            sdbDirs.AddRange(Directory.EnumerateDirectories(rootDir, "*", SearchOption.AllDirectories));
        }
        catch { }
        var sdbNames = LoadAllSdbNames(sdbDirs);
        if (sdbNames.Count == 0) return;

        WorldDdf.Parse(sdbNames, clpHashes);

        // Wire role + pair resolvers into the loaded CLPs so the model viewer
        // can pair a clicked mesh with its right texture and the entry list
        // gets correct extensions. ReadDirectory is re-run so the ext-from-
        // role override applies; AssetIndex is rebuilt against the new labels.
        var roleRes = (Func<uint, string?>)(h => WorldDdf.RoleByClpHash.TryGetValue(h, out var r) ? RoleToExtension(r) : null);
        var pairRes = (Func<uint, uint?>)(h => WorldDdf.TextureForMesh.TryGetValue(h, out var t) ? t : null);
        AssetIndex.Clear();
        foreach (var loaded in LoadedClps)
        {
            loaded.RoleResolver = roleRes;
            loaded.TexturePairResolver = pairRes;
            loaded.ReadDirectory();
            foreach (var (label, _) in loaded.Directory)
            {
                if (loaded.HashByLabel.TryGetValue(label, out var h))
                {
                    AssetIndex.TryAdd(h, new ClpAssetRef(loaded, label));
                }
            }
        }
    }

    /// <summary>
    /// Walk up at most 8 directories from <paramref name="startDir"/> looking
    /// for ALL.DDF (the marker that lives directly in BoS's /DATA/). Returns
    /// every visited directory; the last entry is the root if it was found.
    /// </summary>
    private static List<string> WalkUpToBosRoot(string startDir)
    {
        var dirs = new List<string>();
        var dir = startDir;
        for (var i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
        {
            dirs.Add(dir);
            if (File.Exists(Path.Combine(dir, "ALL.DDF"))) break;
            dir = Path.GetDirectoryName(dir);
        }
        return dirs;
    }

    /// <summary>Returns the BoS data root or null if no ancestor has ALL.DDF.</summary>
    private static string? FindBosRoot(string startDir)
    {
        var dirs = WalkUpToBosRoot(startDir);
        return dirs.Count > 0 && File.Exists(Path.Combine(dirs[^1], "ALL.DDF")) ? dirs[^1] : null;
    }

    /// <summary>
    /// Three-bucket SDB load:
    ///   - GTEXT*  → translated player-facing display names (e.g. "Vault Lab 1").
    ///   - deftexte (Xbox-only) → programmer-style identifiers like
    ///     "creature_robot_sentry". Surfaced even when a prettier name exists
    ///     because the dev identifier disambiguates entities that share a
    ///     friendly name (e.g. multiple "Mutant Soldier" variants).
    ///   - everything else (GLOBAL.SDB + per-level SDBs) → "pretty" internal
    ///     names like "Mutant Grunt", "Prison Key", "LAB_1b".
    ///
    /// Combine all three with " — " separators, in order pretty → deftexte
    /// → display, skipping any that's missing or duplicates an earlier slot.
    /// Bundled embedded fallback (<see cref="BosEntityNameTable"/>) seeds the
    /// deftexte bucket so PS2 users — whose SDB set never shipped deftexte —
    /// still see those names. Xbox users with an actual deftexte.sdb on disk
    /// hit the same hashes; duplicates are no-ops via TryAdd.
    /// </summary>
    private static Dictionary<uint, string> LoadAllSdbNames(IEnumerable<string> dirs)
    {
        var pretty = new Dictionary<uint, string>();
        var devnames = new Dictionary<uint, string>();
        var display = new Dictionary<uint, string>();

        foreach (var d in dirs)
        {
            foreach (var sdbPath in Directory.EnumerateFiles(d, "*.SDB", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(sdbPath);
                var isGtext = fileName.StartsWith("GTEXT", StringComparison.OrdinalIgnoreCase);
                var isDeftexte = fileName.StartsWith("deftexte", StringComparison.OrdinalIgnoreCase);
                var bucket = isGtext ? display : isDeftexte ? devnames : pretty;
                try
                {
                    var sdb = SdbFile.Read(sdbPath);
                    sdb.ReadDirectory();
                    foreach (var rec in sdb.Records)
                    {
                        if (rec.Text == null) continue;
                        bucket.TryAdd(rec.Hash, rec.Text);
                    }
                }
                catch { }
            }
        }

        // Seed the deftexte bucket with the embedded Xbox snapshot.
        // TryAdd skips entries an on-disk SDB already filled in.
        foreach (var (h, name) in BosEntityNameTable.All)
        {
            devnames.TryAdd(h, name);
        }

        var combined = new Dictionary<uint, string>();
        var allHashes = new HashSet<uint>(pretty.Keys);
        allHashes.UnionWith(devnames.Keys);
        allHashes.UnionWith(display.Keys);
        foreach (var h in allHashes)
        {
            var parts = new List<string>();
            void Add(string? s)
            {
                if (string.IsNullOrEmpty(s)) return;
                foreach (var existing in parts)
                {
                    if (string.Equals(existing, s, StringComparison.OrdinalIgnoreCase)) return;
                }
                parts.Add(s);
            }
            Add(pretty.GetValueOrDefault(h));
            Add(devnames.GetValueOrDefault(h));
            Add(display.GetValueOrDefault(h));
            if (parts.Count > 0) combined[h] = string.Join(" — ", parts);
        }
        return combined;
    }

    private static string? RoleToExtension(DdfFile.AssetRole role) => role switch
    {
        DdfFile.AssetRole.Mesh => ".vif",
        DdfFile.AssetRole.Texture => ".tex",
        DdfFile.AssetRole.Sound => ".vag",
        DdfFile.AssetRole.Animation => ".anm",
        _ => null,
    };

}

public sealed record ClpAssetRef(ClpFile Clp, string EntryLabel);
