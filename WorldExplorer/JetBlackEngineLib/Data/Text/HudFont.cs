// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Text/HudFont.cs
//
// How wide a text is in the font of the game's prompts and messages, as the game measures it (FUN_00144138). The font is in the engine file (141
// characters from 0x00245A54, 16 bytes each, and the pairs drawn closer together at 0x0023B454), the same in the EU and the US version.
//
// A prompt (an object's message= and lockMessage=) is one line a hero (FUN_00164270): the EU version takes letters off its end, with "..." after them,
// until it is under 551 pixels wide; the US version (0x00163FA0) draws it as it is, from the middle of the screen, which is 640 wide.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Text;

public static class HudFont
{
    /// <summary>The widest a prompt's line can be before the EU version cuts it, and the width of the screen, off which the US version's runs.</summary>
    public const int PromptWidth = 550, ScreenWidth = 640;

    /// <summary>The button of a prompt as the font has it (cross, the one the game starts with; the four are as wide).</summary>
    public const char Button = '~';

    private static readonly (int Width, string Characters)[] Widths =
    {
        (4, "I\u00A1"),
        (5, "!',.:;il\u2019"),
        (6, "()1"),
        (7, "[]r\u00B0\u00EC\u00ED"),
        (8, " \"/J\\jt\u00BA\u00EE\u00EF\u201C\u201D"),
        (9, "*-3?FLfs\u00E7"),
        (10, "$25789BEPS_cehknpu\u00BF\u00C8\u00C9\u00DF\u00E0\u00E8\u00E9\u00EA\u00F1\u00F9\u00FA\u00FB\u00FC"),
        (11, "046UZ^abdgoqvz\u00DC\u00E1\u00E2\u00E4\u00F2\u00F3\u00F4\u00F6"),
        (12, "=>GHKNRXY`xy\u007F"),
        (13, "#%&+<ACDTV\u0080\u00D6"),
        (14, "MO\u0081\u0082\u00C1\u00C4\u00D3"),
        (15, "Qmw\u2026"),
        (16, "@W\u0153"),
        (26, "{|}~\u0083\u0084\u0085\u0086")
    };

    /// <summary>Two characters that are drawn closer together or further apart: the first, the second, and by how much.</summary>
    private static readonly (char Before, char Character, int By)[] Pairs =
    {
        ('T', 'a', -4), ('r', 'a', -2), ('w', 'a', -2), ('W', 'a', -2), ('i', 'c', 2), ('h', 'e', 2), ('r', 'e', -2), ('T', 'e', -4), ('w', 'e', -2),
        ('v', 'e', -2), ('f', 'e', -2), ('Y', 'e', -4), ('W', 'e', -3), ('o', 'i', 2), ('v', 'o', -2), ('Y', 'o', -4), ('W', 'o', -3), ('o', 'p', -2),
        ('f', 's', -2), ('r', 's', -2), ('o', 't', -4), ('S', 't', -2), ('t', 't', -2), ('a', 't', -2), ('V', 'u', -3), ('o', 'w', -2)
    };

    private static readonly Dictionary<char, int> WidthOf = Widths.SelectMany(w => w.Characters.Select(c => (c, w.Width))).ToDictionary(x => x.c, x => x.Width);

    private static readonly Dictionary<(char, char), int> PairOf = Pairs.ToDictionary(p => (p.Before, p.Character), p => p.By);

    /// <summary>The width of a text in pixels, on one line. A character the font hasn't got is as wide as a space, as in the game.</summary>
    public static int Width(string text)
    {
        var total = 0;
        var before = '\0';
        foreach (var c in text.Where(c => c != '\n'))
        {
            var known = WidthOf.ContainsKey(c) ? c : ' ';
            if (PairOf.TryGetValue((before, known), out var by)) total += by;
            total += WidthOf[known];
            before = known;
        }

        return total;
    }

    /// <summary>What the EU version shows of a prompt: all of it, or as much as fits its line with "..." after it.</summary>
    public static string Shown(string text)
    {
        while (Width(text) > PromptWidth && text.Length >= 4) text = text[..^4] + "...";
        return text;
    }
}
