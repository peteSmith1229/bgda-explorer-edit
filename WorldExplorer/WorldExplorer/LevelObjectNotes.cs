// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/WorldExplorer/LevelObjectNotes.cs
//
// What the level view says (LevelObjectPropertiesArea, AddObjectWindow) about two things any object can have, added to the note it has already:
//   - a prompt (message=, lockMessage=): the text it names, how wide it is on its line, and the languages in which it is too long
//     (BgdaPrompts: the game cuts it, "The South Gate is locked. The city watch has closed the d...");
//   - a deathScript=: when the game runs it (BgdaDeathScripts: a Thief's on every frame of his fall).
// No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;
using JetBlackEngineLib.Data.World;

namespace WorldExplorer;

/// <summary>
/// What the level view says about an object's properties (an ItemProp's item, a Beholder's size: LevelBeholderCheck): a line
/// about what the game makes of them, and what is wrong (null when nothing is).
/// </summary>
public sealed record ItemPropNote(string Note, string? Problem);

public static class LevelObjectNotes
{
    /// <summary>
    /// <paramref name="own"/> (the note the object has already, or null) with what there is to say about its prompt and its deathScript.
    /// <paramref name="text"/> reads the level's text when a prompt is to be measured (null, or a null result: it isn't at hand).
    /// </summary>
    public static ItemPropNote? AddTo(ItemPropNote? own, string className, IReadOnlyList<string> properties, BgdaVersion version, Func<LevelText?>? text)
    {
        if (BgdaDeathScripts.Describe(className, properties) is var (note, problem)) own = Join(own, note, problem);

        var prompts = BgdaPrompts.Properties.Select(p => (p.Property, p.Button, Key: ValueOf(properties, p.Property))).Where(p => p.Key.Length > 0).ToList();
        if (prompts.Count == 0 || className == "Player1" || text?.Invoke() is not { } texts) return own;
        foreach (var (property, button, key) in prompts)
        {
            if (texts.Get(key, 0) is not { } english)
            {
                own = Join(own, "", $"{property}= names the text “{key}”, which isn't in this level's text or in GTEXT, so the game shows NF:{(key.Length > 16 ? key[..16] : key)}.");
                continue;
            }

            var tooLong = BgdaPrompts.TooLong(key, button, version, texts.Get);
            own = Join(own, $"{property}= shows “{english}”, {HudFont.Width(english)} of {BgdaPrompts.WidthIn(version)} pixels wide" + (button ? " without the button." : "."),
                tooLong.Count == 0 ? null : $"{property}= is {BgdaPrompts.Describe(tooLong, button, version)}");
        }

        return own;
    }

    /// <summary>The value of the first property of a name, as the game reads it, or "".</summary>
    private static string ValueOf(IReadOnlyList<string> properties, string name) =>
        properties.Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? "";

    private static ItemPropNote Join(ItemPropNote? own, string note, string? problem)
    {
        static string Both(string? a, string? b) => string.Join(" ", new[] { a, b }.Where(t => !string.IsNullOrEmpty(t)));
        var problems = Both(own?.Problem, problem);
        return new ItemPropNote(Both(own?.Note, note), problems.Length == 0 ? null : problems);
    }
}
