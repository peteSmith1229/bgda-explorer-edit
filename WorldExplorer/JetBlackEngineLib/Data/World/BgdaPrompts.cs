using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using JetBlackEngineLib.Data.Text;

namespace JetBlackEngineLib.Data.World;

/// <summary>One language of a prompt that is too long for its line.</summary>
/// <param name="Language">0 English ... 4 Spanish.</param>
/// <param name="Width">The line's width in pixels, with what the game puts before the text.</param>
/// <param name="Shown">What the EU version shows of the text (the US version draws all of it, past the sides of the screen).</param>
public sealed record BgdaLongPrompt(int Language, int Width, string Shown)
{
    public string LanguageName => LevelText.Languages[Language].Language;
}

/// <summary>
/// The line an object shows when a hero stands by it: the text its <c>message=</c> names, or its <c>lockMessage=</c> while its <c>key=</c> isn't there. Each
/// hero has one line (FUN_00164270). The EU version cuts a longer one ("The South Gate is locked. The city watch has closed the d..."), the US one lets it run off the
/// screen. Before a <c>message=</c> stands the button to press and, with more heroes than one, whose it is ("P3").
/// </summary>
public static class BgdaPrompts
{
    /// <summary>The properties that name a prompt's text, and whether the button stands before it.</summary>
    public static readonly IReadOnlyList<(string Property, bool Button)> Properties = new[] { ("message", true), ("lockMessage", false) };

    /// <summary>The widest a prompt's line can be in a version of the game.</summary>
    public static int WidthIn(BgdaVersion version) => version == BgdaVersion.Us ? HudFont.ScreenWidth : HudFont.PromptWidth;

    /// <summary>
    /// The languages in which a text is too long for its line.
    /// </summary>
    /// <param name="texts">The text in a language (0 English ... 4 Spanish), or null.</param>
    /// <param name="button">True for a <c>message=</c>: the button and the hero's number stand before it.</param>
    /// <param name="hero">GTEXT's PlayerIndex in a language ("P%d"; "S%d" in German), when it is at hand.</param>
    public static IReadOnlyList<BgdaLongPrompt> TooLong(Func<int, string?> texts, bool button, BgdaVersion version, Func<int, string?>? hero = null)
    {
        var list = new List<BgdaLongPrompt>();
        for (var language = 0; language < LevelText.Languages.Count; language++)
        {
            if (texts(language) is not { Length: > 0 } text) continue;
            // (the game puts a character the font hasn't got between the two)
            var before = button ? (hero?.Invoke(language) ?? "P%d").Replace("%d", "3") + "\b" + HudFont.Button : "";
            var width = HudFont.Width(before + text);
            if (width <= WidthIn(version)) continue;
            var shown = HudFont.Shown(before + text);
            list.Add(new BgdaLongPrompt(language, width, shown.Length > before.Length ? shown[before.Length..] : ""));
        }

        return list;
    }

    /// <summary>As <see cref="TooLong(Func{int, string?}, bool, BgdaVersion, Func{int, string?}?)"/>, for a text key; <paramref name="text"/> finds a key in a language.</summary>
    public static IReadOnlyList<BgdaLongPrompt> TooLong(string key, bool button, BgdaVersion version, Func<string, int, string?> text) =>
        key.Length == 0 ? Array.Empty<BgdaLongPrompt>() : TooLong(language => text(key, language), button, version, language => text("PlayerIndex", language));

    /// <summary>
    /// What is too long, in words: "too long for its line in English (579 of 550 pixels): the game shows “The South Gate is...”". The first language's
    /// text is shown.
    /// </summary>
    public static string Describe(IReadOnlyList<BgdaLongPrompt> prompts, bool button, BgdaVersion version)
    {
        var names = prompts.Select(p => $"{p.LanguageName} ({p.Width} of {WidthIn(version)} pixels)").ToList();
        return $"too long for its line in {(names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1])}" +
               (button ? ", with the hero's number and the button before it" : "") + ": " +
               (version == BgdaVersion.Us ? "its ends are off the screen." : $"the game shows “{prompts[0].Shown}”.");
    }
}
