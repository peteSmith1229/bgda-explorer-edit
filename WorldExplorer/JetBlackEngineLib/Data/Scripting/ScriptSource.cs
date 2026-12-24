using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using JetBlackEngineLib.Data.Executable;

namespace JetBlackEngineLib.Data.Scripting;

/// <summary>
/// The source code of a level script's compiled functions, kept in the level's archive next to the script, with
/// where its build sits in the script so compiling again can replace it.
/// <para>
/// The entry is named "ntsc_" + the script's name with ".bgs" (ntsc_script.bgs) in a level for the EU (PAL) game. When
/// that game loads an archive it drops every entry whose name starts with ntsc_ (FUN_001390E8, the NTSC pictures'
/// rule), so the source costs no memory once the level has loaded. The US (NTSC) game does it the other way round: it
/// drops pal_ and keeps ntsc_, so in a level for it the entry is pal_script.bgs. Either is read, whichever game the
/// level is for.
/// </para>
/// <para>
/// The entry is text: a "BGS 1" line, "key=value" lines, a "---" line, then the source as typed.
/// </para>
/// </summary>
public sealed class ScriptSource
{
    public const string Extension = ".bgs";
    private const string Magic = "BGS 1";
    private const string Separator = "---";

    /// <summary>The source as typed.</summary>
    public string Text { get; set; } = "";

    /// <summary>
    /// The text is what was compiled; false when it was kept without compiling (it was saved while changed), so the
    /// script's build is of an earlier text.
    /// </summary>
    public bool TextIsCompiled { get; set; } = true;

    /// <summary>Length of the script's code and data before the build was added; -1 when nothing was built.</summary>
    public int BaseCode { get; set; } = -1;

    public int BaseData { get; set; } = -1;

    /// <summary>How many engine functions the script imported before the build; -1 when not known.</summary>
    public int BaseImports { get; set; } = -1;

    /// <summary>The script was empty (0 bytes, as most levels' are) before the build.</summary>
    public bool BaseEmpty { get; set; }

    /// <summary>Bytes of code and data the build added.</summary>
    public int BuildCode { get; set; }

    public int BuildData { get; set; }

    /// <summary>Hashes of the build's code and data, to tell whether something else has changed them.</summary>
    public string CodeHash { get; set; } = "";

    public string DataHash { get; set; } = "";

    /// <summary>Functions the build added.</summary>
    public List<string> AddedFunctions { get; } = new();

    /// <summary>The game's functions the build replaced, with where their own code starts.</summary>
    public Dictionary<string, int> ReplacedFunctions { get; } = new(StringComparer.Ordinal);

    /// <summary>True when the script holds a build of this source.</summary>
    public bool HasBuild => BaseCode >= 0;

    /// <summary>How the names of the entries that a version of the game drops when it loads an archive start.</summary>
    public static string EntryPrefix(BgdaVersion version) => version == BgdaVersion.Us ? "pal_" : "ntsc_";

    /// <summary>The source entry for a script entry in a level for this version: script.scr → ntsc_script.bgs (US: pal_script.bgs).</summary>
    public static string EntryNameFor(string scriptEntry, BgdaVersion version = BgdaVersion.Eu) =>
        EntryPrefix(version) + Path.ChangeExtension(scriptEntry, Extension);

    /// <summary>The version a source entry is named for (the one that drops it), or null when it isn't a source entry's name.</summary>
    public static BgdaVersion? VersionOf(string entryName)
    {
        if (!entryName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var version in new[] { BgdaVersion.Eu, BgdaVersion.Us })
        {
            if (entryName.StartsWith(EntryPrefix(version), StringComparison.OrdinalIgnoreCase)) return version;
        }

        return null;
    }

    /// <summary>True for a source entry's name, in a level for either version.</summary>
    public static bool IsSourceEntry(string entryName) => VersionOf(entryName) != null;

    /// <summary>The script entry a source entry goes with: ntsc_script.bgs and pal_script.bgs → script.scr.</summary>
    public static string ScriptEntryFor(string sourceEntry) => Path.ChangeExtension(
        VersionOf(sourceEntry) is { } version ? sourceEntry[EntryPrefix(version).Length..] : sourceEntry, ".scr");

    /// <summary>Reads a source entry; null when it isn't one.</summary>
    public static ScriptSource? Read(byte[]? bytes)
    {
        if (bytes == null) return null;
        var text = Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n");
        var end = text.IndexOf("\n" + Separator + "\n", StringComparison.Ordinal);
        if (!text.StartsWith(Magic + "\n", StringComparison.Ordinal) || end < 0) return null;

        var source = new ScriptSource { Text = text[(end + Separator.Length + 2)..] };
        foreach (var line in text[(Magic.Length + 1)..end].Split('\n'))
        {
            var equals = line.IndexOf('=');
            if (equals < 0) continue;
            var key = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim();
            switch (key)
            {
                case "base-code":
                    source.BaseCode = Hex(value);
                    break;
                case "base-data":
                    source.BaseData = Hex(value);
                    break;
                case "compiled":
                    source.TextIsCompiled = value != "0";
                    break;
                case "base-imports":
                    source.BaseImports = Hex(value);
                    break;
                case "base-empty":
                    source.BaseEmpty = value == "1";
                    break;
                case "build-code":
                    source.BuildCode = Math.Max(0, Hex(value));
                    break;
                case "build-data":
                    source.BuildData = Math.Max(0, Hex(value));
                    break;
                case "code-hash":
                    source.CodeHash = value;
                    break;
                case "data-hash":
                    source.DataHash = value;
                    break;
                case "added":
                    source.AddedFunctions.AddRange(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    break;
                case "replaced":
                    foreach (var pair in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var colon = pair.LastIndexOf(':');
                        if (colon > 0) source.ReplacedFunctions[pair[..colon]] = Hex(pair[(colon + 1)..]);
                    }

                    break;
            }
        }

        if (source.BaseCode < 0 || source.BaseData < 0)
        {
            source.BaseCode = source.BaseData = -1;
        }

        return source;
    }

    private static int Hex(string value) =>
        int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var number) ? number : -1;

    /// <summary>A copy with another text, kept without compiling: the build stays the one recorded.</summary>
    public ScriptSource WithUncompiledText(string text)
    {
        var copy = new ScriptSource
        {
            Text = text, TextIsCompiled = false, BaseCode = BaseCode, BaseData = BaseData, BaseImports = BaseImports,
            BaseEmpty = BaseEmpty, BuildCode = BuildCode, BuildData = BuildData, CodeHash = CodeHash, DataHash = DataHash
        };
        copy.AddedFunctions.AddRange(AddedFunctions);
        foreach (var (name, address) in ReplacedFunctions) copy.ReplacedFunctions[name] = address;
        return copy;
    }

    public byte[] ToArray()
    {
        var text = new StringBuilder();
        text.Append(Magic).Append('\n');
        text.Append("about=WorldExplorer script source: edit it in the Code view of the level's script\n");
        if (!TextIsCompiled) text.Append("compiled=0\n");
        if (HasBuild)
        {
            text.Append(CultureInfo.InvariantCulture, $"base-code={BaseCode:x}\n");
            text.Append(CultureInfo.InvariantCulture, $"base-data={BaseData:x}\n");
            if (BaseImports >= 0) text.Append(CultureInfo.InvariantCulture, $"base-imports={BaseImports:x}\n");
            if (BaseEmpty) text.Append("base-empty=1\n");
            text.Append(CultureInfo.InvariantCulture, $"build-code={BuildCode:x}\n");
            text.Append(CultureInfo.InvariantCulture, $"build-data={BuildData:x}\n");
            text.Append("code-hash=").Append(CodeHash).Append('\n');
            text.Append("data-hash=").Append(DataHash).Append('\n');
            text.Append("added=").Append(string.Join(",", AddedFunctions)).Append('\n');
            text.Append("replaced=")
                .Append(string.Join(",", ReplacedFunctions.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Key}:{r.Value:x}"))))
                .Append('\n');
        }

        text.Append(Separator).Append('\n');
        text.Append(Text.Replace("\r\n", "\n"));
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16];
}

/// <summary>The outcome of <see cref="ScriptBuild.Build"/>.</summary>
public sealed class ScriptBuildResult
{
    internal ScriptBuildResult(IReadOnlyList<ScriptDiagnostic> diagnostics) => Diagnostics = diagnostics;

    public IReadOnlyList<ScriptDiagnostic> Diagnostics { get; }

    /// <summary>The script couldn't be built for a reason other than the source (see <see cref="Problem"/>).</summary>
    public string? Problem { get; internal set; }

    /// <summary>
    /// The script was changed after the last build, so the build can only be made by leaving the old one in the
    /// script, unused (<see cref="ScriptBuild.Build"/> with keepOldBuild); <see cref="Problem"/> says what changed.
    /// </summary>
    public bool NeedsKeepingOldBuild { get; internal set; }

    public bool Succeeded => Script != null;

    public byte[]? Script { get; internal set; }
    public byte[]? SourceEntry { get; internal set; }
    public ScriptCompilation? Compilation { get; internal set; }

    /// <summary>Bytes of an earlier build left in the script, unused.</summary>
    public int UnusedBytes { get; internal set; }

    /// <summary>"Compiled 3 functions: 1,204 bytes of code, 312 of data. New imports: setInfo."</summary>
    public string Summary
    {
        get
        {
            if (Compilation is not { Succeeded: true } compilation) return Problem ?? "";
            var functions = compilation.AddedFunctions.Count + compilation.ReplacedFunctions.Count;
            var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture,
                $"Compiled {functions} function{(functions == 1 ? "" : "s")}: {compilation.CodeLength:N0} bytes of code, " +
                $"{compilation.DataLength:N0} of data."));
            if (compilation.ReplacedFunctions.Count > 0)
            {
                text.Append(" Replaces ").Append(string.Join(", ", compilation.ReplacedFunctions.Keys)).Append('.');
            }

            if (compilation.AddedImports.Count > 0)
            {
                text.Append(" New imports: ").Append(string.Join(", ", compilation.AddedImports)).Append('.');
            }

            if (UnusedBytes > 0)
            {
                text.Append(string.Create(CultureInfo.InvariantCulture, $" {UnusedBytes:N0} bytes of an earlier build stay in the script, unused."));
            }

            return text.ToString();
        }
    }
}

/// <summary>
/// Builds a level script's source into the script: the build goes after the script's own code and data, and a
/// later build replaces it there. Functions the source adds are added to the script's function table; functions
/// it replaces point at the new code, and go back to the game's code when the source no longer has them.
/// </summary>
public static class ScriptBuild
{
    /// <summary>
    /// Compiles <paramref name="source"/> into <paramref name="script"/>, replacing the build recorded in
    /// <paramref name="previous"/> (the script's source entry, or null).
    /// </summary>
    /// <param name="keepOldBuild">
    /// When the script was changed after the previous build (so cutting the build out would lose that change), leave
    /// the old build's code and data where they are, unused, and add the new build after everything.
    /// </param>
    public static ScriptBuildResult Build(byte[] script, string source, ScriptSource? previous,
        ScriptCompileOptions? options = null, bool keepOldBuild = false)
    {
        var empty = script.Length == 0;
        ScriptImage? image;
        if (empty)
        {
            image = ScriptImage.CreateEmpty();
        }
        else if (!ScriptImage.TryRead(script, out image, out var error))
        {
            return new ScriptBuildResult(Array.Empty<ScriptDiagnostic>()) { Problem = $"The script can't be read: {error}" };
        }

        var unused = 0;
        if (previous is { HasBuild: true })
        {
            empty = previous.BaseEmpty;
            var problem = CheckBuild(image!, previous);
            if (problem != null && !keepOldBuild)
            {
                return new ScriptBuildResult(Array.Empty<ScriptDiagnostic>()) { Problem = problem, NeedsKeepingOldBuild = true };
            }

            unused = RemoveBuild(image!, previous, cutCode: problem == null);
        }

        var compilation = ScriptCompiler.Compile(image!, source, options);
        var result = new ScriptBuildResult(compilation.Diagnostics) { Compilation = compilation };
        if (!compilation.Succeeded) return result;

        var built = compilation.Image!;
        var entry = new ScriptSource
        {
            Text = source,
            BaseEmpty = empty,
            BaseCode = image!.Code.Length,
            BaseData = image.Data.Length,
            BaseImports = image.Externals.Count,
            BuildCode = compilation.CodeLength,
            BuildData = compilation.DataLength,
            CodeHash = ScriptSource.Hash(built.Code.AsSpan(image.Code.Length)),
            DataHash = ScriptSource.Hash(built.Data.AsSpan(image.Data.Length))
        };
        entry.AddedFunctions.AddRange(compilation.AddedFunctions);
        foreach (var (name, address) in compilation.ReplacedFunctions)
        {
            // A function replaced before keeps the game's own address.
            entry.ReplacedFunctions[name] = address;
        }

        result.Script = built.ToArray();
        result.SourceEntry = entry.ToArray();
        result.UnusedBytes = unused;
        return result;
    }

    /// <summary>
    /// The script without the build recorded in <paramref name="previous"/>: the game's own functions back, the
    /// build's code and data cut off (or left unused when the script changed since). Null when there's nothing to
    /// remove.
    /// </summary>
    public static byte[]? Remove(byte[] script, ScriptSource previous, out string? problem)
    {
        problem = null;
        if (!previous.HasBuild || !ScriptImage.TryRead(script, out var image, out var error))
        {
            return null;
        }

        problem = CheckBuild(image!, previous);
        RemoveBuild(image!, previous, cutCode: problem == null);

        // A level without a script gets its empty file back.
        if (problem == null && previous.BaseEmpty && image!.Code.Length == 0 && image.Data.Length == 0 &&
            image.Functions.Count == 0)
        {
            return Array.Empty<byte>();
        }

        return image!.ToArray();
    }

    /// <summary>Null when the script's end is exactly the recorded build (or the build is already gone); else why not.</summary>
    public static string? CheckBuild(ScriptImage image, ScriptSource previous)
    {
        if (image.Code.Length == previous.BaseCode && image.Data.Length == previous.BaseData &&
            !previous.AddedFunctions.Any(f => image.AddressOf(f) >= 0))
        {
            return null; // the script was put back to how it was before the build
        }

        if (image.Code.Length < previous.BaseCode || image.Data.Length < previous.BaseData ||
            ScriptSource.Hash(image.Code.AsSpan(previous.BaseCode)) != previous.CodeHash ||
            ScriptSource.Hash(image.Data.AsSpan(previous.BaseData)) != previous.DataHash)
        {
            return "The script was changed after its code was last compiled (by the Script view's text, a reward " +
                   "or another tool), so its compiled part isn't at its end any more.";
        }

        foreach (var name in previous.AddedFunctions.Concat(previous.ReplacedFunctions.Keys))
        {
            if (image.AddressOf(name) < previous.BaseCode)
            {
                return $"The script's function {name} was changed after the code was last compiled.";
            }
        }

        return null;
    }

    private static int RemoveBuild(ScriptImage image, ScriptSource previous, bool cutCode)
    {
        image.Functions.RemoveAll(f => previous.AddedFunctions.Contains(f.Name) && f.Address >= Math.Min(previous.BaseCode, image.Code.Length));
        for (var i = 0; i < image.Functions.Count; i++)
        {
            if (previous.ReplacedFunctions.TryGetValue(image.Functions[i].Name, out var original) &&
                original < image.Code.Length)
            {
                image.Functions[i] = new ScriptSymbol(image.Functions[i].Name, original);
            }
        }

        if (!cutCode) return previous.BuildCode + previous.BuildData;

        image.Code = image.Code.AsSpan(0, previous.BaseCode).ToArray();
        image.Data = image.Data.AsSpan(0, previous.BaseData).ToArray();

        // Nothing has changed since the build, so only its code used the imports it added.
        if (previous.BaseImports >= 0 && image.Externals.Count > previous.BaseImports)
        {
            image.Externals.RemoveRange(previous.BaseImports, image.Externals.Count - previous.BaseImports);
        }

        return 0;
    }
}
