using System;

namespace WorldExplorer.Controls;

/// <summary>
/// Cuts a description that comes as one text into what is shown at once (its first sentence) and the rest, for
/// <see cref="HelpText.Full"/>. Uses no WPF, so it is tested without a window.
/// </summary>
internal static class TextSummary
{
    /// <summary>A text no longer than this is shown whole: a link to read two more words helps nobody.</summary>
    public const int ShortEnough = 150;

    /// <summary>A rest shorter than this isn't worth hiding either.</summary>
    private const int LeastRest = 40;

    /// <returns>What to show, and what to keep behind "More info" ("" when all of it is shown).</returns>
    public static (string Summary, string More) Split(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length <= ShortEnough) return (text, "");
        for (var i = 0; i < text.Length - 1; i++)
        {
            if (text[i] == '\n' || IsEnd(text, i))
            {
                var summary = text[..(i + 1)].Trim();
                var rest = text[(i + 1)..].Trim();
                // "Saving writes, in place:" announces what follows: without it, it says nothing
                if (summary.EndsWith(':')) return (text, "");
                return summary.Length == 0 || rest.Length < LeastRest ? (text, "") : (summary, rest);
            }
        }

        return (text, "");
    }

    /// <summary>A full stop (or ! or ?) with a new sentence after it, not one in "3.5", "e.g. x" or "GTEXT.LMP".</summary>
    private static bool IsEnd(string text, int i)
    {
        if (text[i] is not ('.' or '!' or '?')) return false;
        var next = i + 1;
        while (next < text.Length && text[next] is ')' or '"' or '\'' or '”') next++;
        if (next >= text.Length || !char.IsWhiteSpace(text[next])) return false;
        while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
        if (next >= text.Length || !(char.IsUpper(text[next]) || char.IsDigit(text[next]) || text[next] is '"' or '“' or '★' or '#')) return false;
        var word = i;
        while (word > 0 && !char.IsWhiteSpace(text[word - 1])) word--;
        return text[word..i].TrimStart('(').ToLowerInvariant() is not ("e.g" or "i.e" or "lt" or "vs" or "no" or "st");
    }
}
