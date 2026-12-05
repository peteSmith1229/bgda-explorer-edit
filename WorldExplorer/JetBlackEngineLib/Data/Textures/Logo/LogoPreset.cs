using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>The lines of the Baldur's Gate: Dark Alliance title that can be changed.</summary>
public enum LogoLine
{
    /// <summary>"Baldur's Gate", the uncial line above.</summary>
    BaldursGate,

    /// <summary>"Dark Alliance", the big line whose D is the crescent moon.</summary>
    DarkAlliance,

    /// <summary>A new line under the title (the original has none).</summary>
    Subtitle
}

/// <summary>A polygon in picture pixels (vertices in order; a pixel is in it if its centre is).</summary>
public sealed class Polygon
{
    public Polygon(params (float X, float Y)[] points) => Points = points;

    public (float X, float Y)[] Points { get; }

    public static Polygon Box(float x0, float y0, float x1, float y1) => new((x0, y0), (x1, y0), (x1, y1), (x0, y1));

    public Polygon Offset(float dx, float dy) => new(Points.Select(p => (p.X + dx, p.Y + dy)).ToArray());

    public bool Contains(int x, int y)
    {
        float px = x + 0.5f, py = y + 0.5f;
        var inside = false;
        for (int i = 0, j = Points.Length - 1; i < Points.Length; j = i++)
        {
            var (xi, yi) = Points[i];
            var (xj, yj) = Points[j];
            if ((yi > py) != (yj > py) && px < ((xj - xi) * (py - yi) / (yj - yi)) + xi) inside = !inside;
        }

        return inside;
    }
}

/// <summary>Pixels in any <see cref="Include"/> polygon and in no <see cref="Exclude"/> polygon.</summary>
public sealed class LogoRegion
{
    public LogoRegion(Polygon[] include, Polygon[]? exclude = null)
    {
        Include = include;
        Exclude = exclude ?? Array.Empty<Polygon>();
    }

    public Polygon[] Include { get; }
    public Polygon[] Exclude { get; }

    public LogoRegion Offset(float dx, float dy) =>
        new(Include.Select(p => p.Offset(dx, dy)).ToArray(), Exclude.Select(p => p.Offset(dx, dy)).ToArray());

    public bool Contains(int x, int y) => Include.Any(p => p.Contains(x, y)) && !Exclude.Any(p => p.Contains(x, y));

    public bool[] ToMask(int width, int height)
    {
        var mask = new bool[width * height];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            mask[(y * width) + x] = Contains(x, y);
        return mask;
    }
}

/// <summary>
/// A title picture that is a copy of another texture's: the texture <paramref name="Entry"/> in
/// <paramref name="Archive"/>, stretched down by <paramref name="ScaleY"/> and placed at (<paramref name="X"/>,
/// <paramref name="Y"/>): a pixel (x, y) of this picture shows the other at (x − X, (y − Y) / ScaleY).
/// </summary>
public sealed record TitleCopy(string Archive, string Entry, float X, float Y, float ScaleY);

/// <summary>Where a line's text goes and how big it is (picture pixels).</summary>
/// <param name="CenterX">
/// The text's centre when centred ("Dark Alliance" without the crescent is centred under "Baldur's Gate").
/// </param>
/// <param name="LeftX">The text's left edge when it follows the crescent D.</param>
/// <param name="Baseline">The baseline the letters stand on.</param>
/// <param name="CapHeight">Height of the capitals.</param>
/// <param name="SmallCapHeight">Height of the small capitals (lower-case letters typed), as a share of <paramref name="CapHeight"/>.</param>
/// <param name="SmallCaps">Lower-case letters typed are drawn as small capitals, as in "DARK ALLIANCE".</param>
/// <param name="Font">The font to start with.</param>
/// <param name="Text">The line's original text.</param>
/// <param name="MaxWidthCentred">The widest the text can be when centred before it is made smaller to fit.</param>
/// <param name="MaxWidthLeft">The widest it can be when it follows the crescent D.</param>
/// <param name="WidthScale">How wide to draw the font's letters (1 = as designed) to start with.</param>
/// <param name="Tracking">Space added between letters, as a share of <paramref name="CapHeight"/>, to start with.</param>
public sealed record LineAnchor(int CenterX, int LeftX, int Baseline, int CapHeight, float SmallCapHeight, bool SmallCaps,
    string Font, string Text, int MaxWidthCentred, int MaxWidthLeft, float WidthScale, float Tracking);

/// <summary>
/// Where the parts of the title are in a texture that shows it, measured on the stock pictures. The language
/// menu and title.tex lay the title out a little differently (the Forgotten Realms plaque and "Baldur's Gate" sit
/// closer to "Dark Alliance" on the menu), so each has its own coordinates.
/// </summary>
public sealed class LogoPreset
{
    /// <summary>Bundled font matching the "Dark Alliance" capitals (SIL Open Font License).</summary>
    public const string MainFont = "MedievalSharp";

    /// <summary>Bundled font matching the uncial "Baldur's Gate" (SIL Open Font License).</summary>
    public const string UncialFont = "Uncial Antiqua";

    private LogoPreset(string entryName, string description, string stockSha256, int width, int height, bool interlaced,
        bool hasAlpha, LogoRegion baldursGate, Polygon[] baldursGateMarks, LogoRegion darkAlliance, Polygon[] darkAllianceMarks,
        LogoRegion crescent, Polygon[] noSource, IReadOnlyDictionary<LogoLine, LineAnchor> anchors, TitleCopy? copyOf = null)
    {
        CopyOf = copyOf;
        NoSource = noSource;
        EntryName = entryName;
        Description = description;
        StockSha256 = stockSha256;
        Width = width;
        Height = height;
        Interlaced = interlaced;
        HasAlpha = hasAlpha;
        BaldursGate = baldursGate;
        BaldursGateMarks = baldursGateMarks;
        DarkAlliance = darkAlliance;
        DarkAllianceMarks = darkAllianceMarks;
        Crescent = crescent;
        Anchors = anchors;
    }

    /// <summary>The <c>.tex</c> entry this preset is for.</summary>
    public string EntryName { get; }

    public string Description { get; }

    /// <summary>SHA-256 of the texture as it ships on the PAL disc (SLES-506.72), lower-case hex.</summary>
    public string StockSha256 { get; }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Stored as two fields (top half even lines, bottom half odd lines): edited woven.</summary>
    public bool Interlaced { get; }

    /// <summary>The title is on transparency (title.tex) rather than painted onto a picture.</summary>
    public bool HasAlpha { get; }

    /// <summary>"Baldur's Gate".</summary>
    public LogoRegion BaldursGate { get; }

    /// <summary>Marks taken off with "Baldur's Gate" whole (its ™).</summary>
    public Polygon[] BaldursGateMarks { get; }

    /// <summary>"ARK ALLIANCE": everything of "Dark Alliance" but the crescent D.</summary>
    public LogoRegion DarkAlliance { get; }

    /// <summary>Marks taken off with "Dark Alliance" whole (its ™).</summary>
    public Polygon[] DarkAllianceMarks { get; }

    /// <summary>The crescent moon: the gold D and the red arc around it.</summary>
    public LogoRegion Crescent { get; }

    /// <summary>Parts of the picture never copied from when painting the map back (the Forgotten Realms plaque).</summary>
    public Polygon[] NoSource { get; }

    public IReadOnlyDictionary<LogoLine, LineAnchor> Anchors { get; }

    /// <summary>
    /// The texture this picture's title is a copy of, if any. The language menu's title is the main menu's
    /// title.tex (FRONTEND.LMP) stretched from 480 to 512 lines: the letters agree to 2 levels in 255 on average.
    /// That picture has the title on transparency as its artists made it, so it is the cleanest title to put over
    /// a new background.
    /// </summary>
    public TitleCopy? CopyOf { get; }

    /// <summary>The PAL language menu (LANGMENU.LMP): the title painted on the map, 640 x 512, interlaced.</summary>
    public static LogoPreset LanguageMenu { get; } = CreateLanguageMenu();

    /// <summary>The title on its own, with transparency (FRONTEND.LMP).</summary>
    public static LogoPreset Title { get; } = CreateTitle();

    public static IReadOnlyList<LogoPreset> All { get; } = new[] { LanguageMenu, Title };

    /// <summary>The preset for a texture entry, or null when the tool doesn't know it.</summary>
    public static LogoPreset? Find(string entryName, int width, int height) =>
        All.FirstOrDefault(p => string.Equals(p.EntryName, entryName, StringComparison.OrdinalIgnoreCase) &&
                                p.Width == width && p.Height == height);

    // Woven-frame pixels of the stock langmenu.tex.
    private static LogoPreset CreateLanguageMenu()
    {
        var bg = Polygon.Box(216, 57, 454, 99);
        // "ARK ALLIANCE". The D's bowl and the A's left leg nearly touch, so the left side follows the gap.
        var main = new Polygon((162, 99), (566, 99), (566, 190), (157, 190), (157, 165), (162, 158));
        return new LogoPreset("langmenu.tex", "Language menu (LANGMENU.LMP)",
            "f2ca7ebb00c87422a7dde2a160b8c84d61df8cf7f8eece8ca9196eb50f6cada7", 640, 512, true, false,
            new LogoRegion(new[] { bg }), new[] { Polygon.Box(447, 66, 462, 82) },
            new LogoRegion(new[] { main }), new[] { Polygon.Box(550, 104, 568, 126) },
            new LogoRegion(new[] { Polygon.Box(86, 36, 234, 256) }, new[] { main, bg }),
            new[] { Polygon.Box(256, 26, 394, 58) },
            new Dictionary<LogoLine, LineAnchor>
            {
                [LogoLine.BaldursGate] = new(331, 222, 90, 29, 1f, false, UncialFont, "Baldur's Gate", 300, 300, 1f, 0.02f),
                [LogoLine.DarkAlliance] = new(331, 164, 163, 60, 0.83f, true, MainFont, "Dark Alliance", 520, 398, 0.85f, 0f),
                [LogoLine.Subtitle] = new(353, 164, 216, 24, 0.83f, true, MainFont, "", 440, 440, 0.9f, 0.06f)
            },
            new TitleCopy("FRONTEND.LMP", "title.tex", 91f, 27.765f, 16f / 15f));
    }

    // title.tex's own pixels.
    private static LogoPreset CreateTitle()
    {
        var bg = Polygon.Box(126, 30, 362, 66);
        var main = new Polygon((71, 66), (457, 66), (457, 160), (66, 160), (66, 131), (71, 124));
        return new LogoPreset("title.tex", "Title (FRONTEND.LMP)",
            "59d9a8d72979384c5309374bb8680d2189fe2f2806c98cc69650fb395c461a8a", 457, 211, false, true,
            new LogoRegion(new[] { bg }), Array.Empty<Polygon>(),
            new LogoRegion(new[] { main }), Array.Empty<Polygon>(),
            new LogoRegion(new[] { Polygon.Box(0, 0, 170, 211) }, new[] { main, bg }),
            Array.Empty<Polygon>(),
            new Dictionary<LogoLine, LineAnchor>
            {
                [LogoLine.BaldursGate] = new(243, 131, 58, 29, 1f, false, UncialFont, "Baldur's Gate", 300, 300, 1f, 0.02f),
                [LogoLine.DarkAlliance] = new(243, 73, 129, 60, 0.83f, true, MainFont, "Dark Alliance", 420, 384, 0.85f, 0f),
                [LogoLine.Subtitle] = new(262, 73, 184, 24, 0.83f, true, MainFont, "", 380, 380, 0.9f, 0.06f)
            });
    }
}
