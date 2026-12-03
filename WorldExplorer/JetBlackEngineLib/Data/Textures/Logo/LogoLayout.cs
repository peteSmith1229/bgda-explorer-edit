using System;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>Where new text goes, and the rules for the crescent D.</summary>
public static class LogoLayout
{
    /// <summary>
    /// The picture position of <paramref name="mask"/>'s top-left so its baseline sits on the anchor's and it is
    /// centred on it (or, <paramref name="alignLeft"/>, starts at its left edge), moved by the nudges.
    /// </summary>
    public static (int X, int Y) Place(TextMask mask, LineAnchor anchor, bool alignLeft, int nudgeX = 0, int nudgeY = 0)
    {
        var s = (float)mask.Scale;
        var inkLeft = mask.InkLeft / s;
        var inkCentre = (mask.InkLeft + mask.InkRight) / 2f / s;
        var x = alignLeft ? anchor.LeftX - inkLeft : anchor.CenterX - inkCentre;
        var y = anchor.Baseline - (mask.Baseline / s);
        return ((int)MathF.Round(x) + nudgeX, (int)MathF.Round(y) + nudgeY);
    }

    /// <summary>
    /// Stroke weight to add so new letters are as heavy as the original line's (scaled to their size, by
    /// <paramref name="styleScale"/>): half the difference between the strokes' widths, kept within reason.
    /// </summary>
    public static float AutoBold(TextMask mask, LogoStyle style, float styleScale = 1f) =>
        Math.Clamp(((style.StrokeWidth * styleScale) - mask.StrokeWidth) / 2f, -1.5f, 4f);

    /// <summary>
    /// How the "Dark Alliance" line is drawn for <paramref name="text"/>: if the crescent is to be the D and the
    /// text starts with a D, the crescent stays and only the rest is drawn, following it; otherwise the crescent
    /// goes and the whole text is drawn, centred.
    /// </summary>
    public static (string Draw, bool KeepCrescent) MainLine(string text, bool crescentAsD)
    {
        var trimmed = text.TrimStart();
        if (crescentAsD && trimmed.Length > 0 && char.ToUpperInvariant(trimmed[0]) == 'D')
        {
            return (trimmed[1..], true);
        }

        return (text, false);
    }
}
