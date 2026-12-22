using System.IO;
using JetBlackEngineLib.Data.DataContainers;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.World;

/// <summary>One end of a way between two levels: where the heroes press the button, and where they arrive coming back.</summary>
public sealed class BgdaDoorEnd
{
    /// <summary>The trigger's place. A hero within 48 units of it sees the prompt.</summary>
    public float TriggerX, TriggerY, TriggerZ;

    /// <summary>The arrow shown with the prompt: "up", "down", "north", "south", "east", "west".</summary>
    public string Icon = "north";

    /// <summary>The text key of the prompt, kept in the level's own text files.</summary>
    public string PromptKey = "";

    /// <summary>The prompt in English, French, German, Italian and Spanish; a missing one takes the English.</summary>
    public string?[] Prompts = new string?[5];

    /// <summary>Where the heroes stand when they come here from the other level, and the way they face (65536 a turn, 0 = +x).</summary>
    public float ArriveX, ArriveY, ArriveZ;
    public short ArriveFacing = 16384;
}

/// <summary>
/// Joins two levels: in each, a <c>PushTrigger</c> that leads to the other (<c>action=+level</c>), a
/// <c>Player1</c> start for arriving from the other (<c>from=level</c>), and the trigger's prompt in the level's
/// own text files. Only <c>objects.ob</c> and the <c>.uni</c> files of the level's archive change; the level
/// itself isn't written again.
/// </summary>
public static class BgdaAreaDoor
{
    public static readonly IReadOnlyList<string> Icons = new[] { "north", "south", "east", "west", "up", "down" };

    /// <summary>What <see cref="Add"/> did to one level.</summary>
    public sealed class Report
    {
        public string Level = "";
        public string Trigger = "";
        public string Arrival = "";
        public List<string> TextFiles = new();
        public List<string> Notes = new();
    }

    /// <summary>
    /// The GOB of <paramref name="level"/> with one end of the way to <paramref name="otherLevel"/> added after
    /// everything it has. Throws <see cref="InvalidOperationException"/> when the level already leads there.
    /// </summary>
    public static byte[] Add(byte[] gob, string level, string otherLevel, BgdaDoorEnd end, out Report report)
    {
        level = level.ToLowerInvariant();
        otherLevel = otherLevel.ToLowerInvariant();
        if (LevelText.CheckKey(end.PromptKey) is { } keyProblem) throw new ArgumentException(keyProblem);
        if (!Icons.Contains(end.Icon)) throw new ArgumentException($"\"{end.Icon}\" isn't one of the prompt arrows ({string.Join(", ", Icons)}).");
        if (string.IsNullOrWhiteSpace(end.Prompts[0])) throw new ArgumentException("The prompt needs its English text.");

        var gobFile = new GobFile(EngineVersion.DarkAlliance, level + ".gob", gob);
        var key = gobFile.Directory.Keys.FirstOrDefault(k => k.Equals(level + ".lmp", StringComparison.OrdinalIgnoreCase))
                  ?? throw new InvalidDataException($"The GOB has no archive named {level}.lmp, so it isn't the level \"{level}\".");
        var lmp = gobFile.Directory[key];
        lmp.EnsureDirectory();
        var objectsData = lmp.GetEntryBytes(BgdaArea.ObjectsEntry) ?? throw new InvalidDataException($"{key} has no objects.ob.");
        var objects = ObDecoder.Decode(objectsData, 0, objectsData.Length);
        var flags = objectsData.Length >= 4 ? BitConverter.ToInt16(objectsData, 2) : (short)0;
        var action = "action=+" + otherLevel;
        if (objects.Any(o => o.Properties.Contains(action)))
        {
            throw new InvalidOperationException($"{level} already has a way to {otherLevel}.");
        }

        report = new Report { Level = level };
        var trigger = new ObjectData("PushTrigger", -16384, new[] { end.TriggerX, end.TriggerY, end.TriggerZ },
            new List<string> { action, "message=" + end.PromptKey, "icon=" + end.Icon });
        var arrival = new ObjectData("Player1", end.ArriveFacing, new[] { end.ArriveX, end.ArriveY, end.ArriveZ },
            new List<string> { "from=" + otherLevel });
        objects.Add(trigger);
        objects.Add(arrival);
        lmp.AddEntry(BgdaArea.ObjectsEntry, ObEncoder.Encode(objects, flags));
        report.Trigger = $"PushTrigger at {end.TriggerX:0.#}, {end.TriggerY:0.#}, {end.TriggerZ:0.#} ({action} message={end.PromptKey} icon={end.Icon})";
        report.Arrival = $"Player1 at {end.ArriveX:0.#}, {end.ArriveY:0.#}, {end.ArriveZ:0.#} (from={otherLevel})";

        for (var language = 0; language < LevelText.Languages.Count; language++)
        {
            var entry = level + LevelText.Languages[language].Suffix + ".uni";
            var name = lmp.FindDirectoryName(entry) ?? entry;
            var existing = lmp.GetEntryBytes(name);
            var file = existing == null ? new UniTextFile(new List<(string Key, string Text)>()) : UniTextFile.Read(existing);
            if (existing == null) report.Notes.Add($"{entry} is new: the level had no text file of its own.");
            file.Set(end.PromptKey, end.Prompts[language] ?? end.Prompts[0]!);
            lmp.AddEntry(name, file.ToArray());
            report.TextFiles.Add(name);
        }

        return GobWriter.Pack(gobFile);
    }

    /// <summary>
    /// The floor a hero would stand on at (x, y) in a level, looking from a height near <paramref name="nearZ"/>;
    /// null where there is none.
    /// </summary>
    public static double? FloorAt(byte[] gob, string level, double x, double y, double nearZ)
    {
        var floor = Parts(gob, level).Floor(x, y, nearZ);
        return floor < -1000 ? null : floor;
    }

    /// <summary>The level's <c>.world</c> taken apart, read from its GOB.</summary>
    public static BgdaWorldParts Parts(byte[] gob, string level)
    {
        level = level.ToLowerInvariant();
        var gobFile = new GobFile(EngineVersion.DarkAlliance, level + ".gob", gob);
        var key = gobFile.Directory.Keys.FirstOrDefault(k => k.Equals(level + ".lmp", StringComparison.OrdinalIgnoreCase))
                  ?? throw new InvalidDataException($"The GOB has no archive named {level}.lmp.");
        var lmp = gobFile.Directory[key];
        lmp.EnsureDirectory();
        var world = lmp.EffectiveEntryNames().FirstOrDefault(n => n.EndsWith(".world", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException($"{key} has no .world file.");
        return BgdaWorldParts.Read(lmp.GetEntryBytes(world)!);
    }

    /// <summary>The level's objects, read from its GOB.</summary>
    public static List<ObjectData> Objects(byte[] gob, string level)
    {
        level = level.ToLowerInvariant();
        var gobFile = new GobFile(EngineVersion.DarkAlliance, level + ".gob", gob);
        var key = gobFile.Directory.Keys.FirstOrDefault(k => k.Equals(level + ".lmp", StringComparison.OrdinalIgnoreCase))
                  ?? throw new InvalidDataException($"The GOB has no archive named {level}.lmp.");
        var lmp = gobFile.Directory[key];
        lmp.EnsureDirectory();
        var data = lmp.GetEntryBytes(BgdaArea.ObjectsEntry);
        return data == null ? new List<ObjectData>() : ObDecoder.Decode(data, 0, data.Length);
    }
}
