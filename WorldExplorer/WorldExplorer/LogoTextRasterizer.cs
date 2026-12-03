using JetBlackEngineLib.Data.Textures.Logo;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldExplorer;

/// <summary>How one line of the title is to be drawn (the settings of a line in <see cref="LogoTextWindow"/>).</summary>
internal sealed class LogoLineLook
{
    /// <summary>The words.</summary>
    public string Text { get; set; } = "";

    /// <summary>The line is to be redrawn (for the original lines; a subtitle is drawn when it has text).</summary>
    public bool Change { get; set; }

    public string Font { get; set; } = LogoPreset.MainFont;

    /// <summary>Height of the capitals, in picture pixels.</summary>
    public double CapHeight { get; set; } = 60;

    /// <summary>How wide the letters are drawn (1 = as the font has them).</summary>
    public double WidthScale { get; set; } = 1;

    /// <summary>Space added between letters, as a share of the capital height.</summary>
    public double Tracking { get; set; }

    /// <summary>Lower-case letters typed are drawn as small capitals.</summary>
    public bool SmallCaps { get; set; } = true;

    /// <summary>Height of the small capitals, as a share of the capitals'.</summary>
    public double SmallCapHeight { get; set; } = 0.83;

    /// <summary>Make the strokes as heavy as the original's (<see cref="LogoLayout.AutoBold"/>).</summary>
    public bool AutoBold { get; set; } = true;

    /// <summary>Pixels added to every stroke's edge when not automatic.</summary>
    public double Bold { get; set; }

    /// <summary>The grain of the gold: 0 smooth, 1 as much as the original's.</summary>
    public double Grain { get; set; } = 0.5;

    public int NudgeX { get; set; }
    public int NudgeY { get; set; }

    /// <summary>Make the text smaller if it is wider than the space it has.</summary>
    public bool FitWidth { get; set; } = true;

    /// <summary>"Dark Alliance" only: a text starting with D keeps the crescent moon as its D.</summary>
    public bool CrescentAsD { get; set; } = true;

    /// <summary>The subtitle only: whose look it takes.</summary>
    public LogoLine StyleFrom { get; set; } = LogoLine.DarkAlliance;

    public LogoLineLook Clone() => (LogoLineLook)MemberwiseClone();

    /// <summary>The settings a line starts with: the original text, in the preset's font and size.</summary>
    public static LogoLineLook For(LineAnchor anchor) => new()
    {
        Text = anchor.Text,
        Font = anchor.Font,
        CapHeight = anchor.CapHeight,
        WidthScale = anchor.WidthScale,
        Tracking = anchor.Tracking,
        SmallCaps = anchor.SmallCaps,
        SmallCapHeight = anchor.SmallCapHeight
    };
}

/// <summary>
/// Draws a line of text with a WPF font into a <see cref="TextMask"/> at <see cref="Scale"/> times the picture's
/// resolution. Letters are laid out one by one (so lower-case letters can be small capitals and the spacing can be
/// opened up), on a common baseline.
/// </summary>
internal static class LogoTextRasterizer
{
    public const int Scale = 4;

    /// <summary>The fonts that come with WorldExplorer (Fonts\, SIL Open Font License).</summary>
    public static readonly string[] BundledFonts = { LogoPreset.MainFont, LogoPreset.UncialFont, "Cinzel Decorative" };

    private static readonly Dictionary<string, FontFamily> Families = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, double> CapHeights = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The bundled fonts, then every font installed in Windows.</summary>
    public static IReadOnlyList<string> FontNames()
    {
        var system = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Where(n => !BundledFonts.Contains(n, StringComparer.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);
        return BundledFonts.Concat(system).ToList();
    }

    public static FontFamily Family(string name)
    {
        if (Families.TryGetValue(name, out var family)) return family;
        family = BundledFonts.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#" + name)
            : new FontFamily(name);
        Families[name] = family;
        return family;
    }

    /// <summary>
    /// Rasterizes <paramref name="text"/>, made smaller if <see cref="LogoLineLook.FitWidth"/> and it would be
    /// wider than <paramref name="maxWidth"/> picture pixels. <paramref name="capHeight"/> is the height used.
    /// </summary>
    public static TextMask Rasterize(string text, LogoLineLook look, int maxWidth, out double capHeight)
    {
        capHeight = look.CapHeight;
        var mask = Rasterize(text, look, capHeight);
        if (!look.FitWidth || mask.IsEmpty || maxWidth <= 0) return mask;

        var width = (mask.InkRight - mask.InkLeft) / (double)Scale;
        if (width <= maxWidth) return mask;
        capHeight = Math.Max(6, capHeight * maxWidth / width * 0.99);
        return Rasterize(text, look, capHeight);
    }

    private static TextMask Rasterize(string text, LogoLineLook look, double capHeight)
    {
        var typeface = new Typeface(Family(look.Font), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var bigSize = capHeight * Scale / CapHeightOf(look.Font, typeface);
        var smallSize = bigSize * Math.Clamp(look.SmallCapHeight, 0.3, 1.0);

        // Lay the letters out on a baseline at y = 0.
        var glyphs = new GeometryGroup { FillRule = FillRule.Nonzero };
        double x = 0;
        foreach (var ch in text)
        {
            var small = look.SmallCaps && !char.IsUpper(ch);
            var s = small ? char.ToUpper(ch, CultureInfo.InvariantCulture).ToString() : ch.ToString();
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface,
                small ? smallSize : bigSize, Brushes.White, 1.0);
            glyphs.Children.Add(ft.BuildGeometry(new Point(x, -ft.Baseline)));
            x += ft.WidthIncludingTrailingWhitespace + (look.Tracking * capHeight * Scale);
        }

        var widthScale = Math.Clamp(look.WidthScale, 0.3, 3.0);
        var bounds = glyphs.Bounds;
        const int pad = 12 * Scale; // room for the bevel, rim and shadow around the letters
        if (bounds.IsEmpty || text.Trim().Length == 0)
        {
            return new TextMask(new bool[Scale * Scale], Scale, Scale, Scale, 0);
        }

        var left = Math.Floor(bounds.Left * widthScale);
        var top = Math.Floor(bounds.Top);
        var w = (int)Math.Ceiling(((bounds.Right * widthScale) - left + (2 * pad)) / Scale) * Scale;
        var h = (int)Math.Ceiling((bounds.Bottom - top + (2 * pad)) / Scale) * Scale;
        var offsetX = pad - left;
        var offsetY = pad - top;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(offsetX, offsetY));
            dc.PushTransform(new ScaleTransform(widthScale, 1));
            dc.DrawGeometry(Brushes.White, null, glyphs);
        }

        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[w * h * 4];
        bitmap.CopyPixels(pixels, w * 4, 0);
        var mask = new bool[w * h];
        for (var i = 0; i < mask.Length; i++) mask[i] = pixels[(4 * i) + 3] >= 128;

        return new TextMask(mask, w, h, Scale, (float)offsetY);
    }

    /// <summary>
    /// A capital's height as a share of the font size, measured on "H" (some fonts' own figure is wrong:
    /// MedievalSharp claims a tenth of the real one).
    /// </summary>
    private static double CapHeightOf(string name, Typeface typeface)
    {
        if (CapHeights.TryGetValue(name, out var cap)) return cap;
        var ft = new FormattedText("H", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 100,
            Brushes.White, 1.0);
        var bounds = ft.BuildGeometry(new Point(0, 0)).Bounds;
        cap = bounds.IsEmpty ? 0.7 : Math.Clamp((ft.Baseline - bounds.Top) / 100.0, 0.2, 1.5);
        CapHeights[name] = cap;
        return cap;
    }

    /// <summary>A picture's straight-alpha BGRA bytes as a bitmap.</summary>
    public static BitmapSource ToBitmap(byte[] bgra, int width, int height, bool opaque)
    {
        if (opaque)
        {
            var copy = (byte[])bgra.Clone();
            for (var i = 3; i < copy.Length; i += 4) copy[i] = 255;
            bgra = copy;
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
