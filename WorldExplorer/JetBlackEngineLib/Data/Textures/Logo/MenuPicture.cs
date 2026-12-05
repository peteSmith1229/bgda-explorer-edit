using System;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>How a background picture of another shape is made to fill the language menu.</summary>
public enum BackgroundFit
{
    /// <summary>Scaled to cover the whole screen; what sticks out is cut off.</summary>
    Fill,

    /// <summary>Scaled to show all of it; the rest of the screen is black.</summary>
    Fit,

    /// <summary>Stretched to the screen's shape.</summary>
    Stretch,
}

/// <summary>Settings for a background of one's own on the language menu.</summary>
public sealed class BackgroundSettings
{
    /// <summary>The picture, straight-alpha BGRA (transparency is shown over black).</summary>
    public required byte[] Bgra { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }

    /// <summary>Where it came from, to show.</summary>
    public string Name { get; init; } = "";

    public BackgroundFit Fit { get; set; } = BackgroundFit.Fill;

    /// <summary>How much darker the lower half gets towards the bottom, where the languages are listed (0 – 1).</summary>
    public float DarkenLower { get; set; } = 0.35f;

    /// <summary>Draw the title over it (off: the picture alone).</summary>
    public bool DrawTitle { get; set; } = true;

    public BackgroundSettings Clone() => (BackgroundSettings)MemberwiseClone();
}

/// <summary>
/// Puts together a language menu with a background of one's own: the picture fitted to the screen, softened a
/// little up and down (a sharp line on an interlaced TV flickers), darker towards the bottom where the languages
/// are listed, and the title (<see cref="TitleLayer"/>) over it; then 256 colours for the texture
/// (<see cref="PaletteQuantizer"/>), dithered the same on both lines of each line pair.
/// </summary>
public static class MenuPicture
{
    /// <summary>The picture as seen (woven) before it is cut to 256 colours, BGRA.</summary>
    public static byte[] Compose(TitleLayer? title, BackgroundSettings background, int width, int height)
    {
        var bg = Fitted(background, width, height);
        bg = Blur.Gaussian(bg, width, height, 3, 0, 0.55f);
        var bgra = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var v = (float)y / height;
            var shade = 1 - (background.DarkenLower * MathF.Pow(Math.Clamp((v - 0.5f) / 0.5f, 0, 1), 0.8f));
            for (var x = 0; x < width; x++)
            {
                var i = (y * width) + x;
                for (var c = 0; c < 3; c++)
                {
                    var shown = Srgb.FromLinear(bg[(3 * i) + c] * shade);
                    // The title goes over it as the PS2 blends the main menu's title over its video: on display values.
                    if (title != null && background.DrawTitle) shown = title.Color[(3 * i) + c] + ((1 - title.Alpha[i]) * shown);
                    bgra[(4 * i) + 2 - c] = (byte)Math.Clamp((int)MathF.Round(shown * 255), 0, 255);
                }

                bgra[(4 * i) + 3] = 255;
            }
        }

        return bgra;
    }

    /// <summary>
    /// The composed picture in 256 colours. The title's pixels and small bright things count extra when the
    /// palette is made, so they keep their colours.
    /// </summary>
    public static QuantisedPicture Quantise(byte[] composedBgra, TitleLayer? title, int width, int height, bool interlaced)
    {
        var weights = new float[width * height];
        for (var i = 0; i < weights.Length; i++)
        {
            float r = composedBgra[(4 * i) + 2], g = composedBgra[(4 * i) + 1], b = composedBgra[4 * i];
            var lum = (0.299f * r) + (0.587f * g) + (0.114f * b);
            weights[i] = 1 + (title != null && title.Alpha[i] > 0.5f ? 2 : 0) + (lum > 150 ? 3 : 0);
        }

        return PaletteQuantizer.Quantise(composedBgra, width, height, weights, interlaced);
    }

    /// <summary>
    /// The texture <paramref name="templateTex"/> with <paramref name="picture"/> (as seen, woven if
    /// <paramref name="interlaced"/>) and its palette written in, every GS transfer.
    /// </summary>
    public static byte[] Encode(byte[] templateTex, QuantisedPicture picture, bool interlaced)
    {
        var tex = Psmt8Texture.Read(templateTex);
        if (tex.Width != picture.Width || tex.Height != picture.Height)
            throw new ArgumentException($"The texture is {tex.Width} x {tex.Height}, the picture {picture.Width} x {picture.Height}.");
        if (interlaced)
        {
            int w = picture.Width, half = picture.Height / 2;
            for (var y = 0; y < half; y++)
            {
                Buffer.BlockCopy(picture.Indices, 2 * y * w, tex.Indices, y * w, w);
                Buffer.BlockCopy(picture.Indices, ((2 * y) + 1) * w, tex.Indices, (half + y) * w, w);
            }
        }
        else
        {
            picture.Indices.CopyTo(tex.Indices, 0);
        }

        picture.Palette.CopyTo(tex.Palette, 0);
        return tex.Write(templateTex);
    }

    /// <summary>The background scaled to the screen as <see cref="BackgroundSettings.Fit"/> says, linear RGB.</summary>
    public static float[] Fitted(BackgroundSettings s, int width, int height)
    {
        // Straight alpha over black, to linear light.
        var src = new float[s.Width * s.Height * 3];
        for (var i = 0; i < s.Width * s.Height; i++)
        {
            var a = s.Bgra[(4 * i) + 3] / 255f;
            for (var c = 0; c < 3; c++) src[(3 * i) + c] = Srgb.ToLinear(s.Bgra[(4 * i) + 2 - c] / 255f) * a;
        }

        // The part of the source shown, and where on the screen it goes.
        double sx0 = 0, sy0 = 0, sw = s.Width, sh = s.Height;
        double dx0 = 0, dy0 = 0, dw = width, dh = height;
        var scaleX = (double)width / s.Width;
        var scaleY = (double)height / s.Height;
        switch (s.Fit)
        {
            case BackgroundFit.Fill:
            {
                var k = Math.Max(scaleX, scaleY);
                sw = width / k;
                sh = height / k;
                sx0 = (s.Width - sw) / 2;
                sy0 = (s.Height - sh) / 2;
                break;
            }
            case BackgroundFit.Fit:
            {
                var k = Math.Min(scaleX, scaleY);
                dw = s.Width * k;
                dh = s.Height * k;
                dx0 = (width - dw) / 2;
                dy0 = (height - dh) / 2;
                break;
            }
        }

        var cols = Weights(sx0, sw, s.Width, dx0, dw, width);
        var rows = Weights(sy0, sh, s.Height, dy0, dh, height);
        // Rows first into a temporary of the source's width, then columns.
        var tmp = new float[s.Width * height * 3];
        for (var y = 0; y < height; y++)
        {
            foreach (var (sy, wgt) in rows[y])
            {
                var srcRow = sy * s.Width * 3;
                var dstRow = y * s.Width * 3;
                for (var k = 0; k < s.Width * 3; k++) tmp[dstRow + k] += src[srcRow + k] * wgt;
            }
        }

        var dst = new float[width * height * 3];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            foreach (var (sx, wgt) in cols[x])
            {
                for (var c = 0; c < 3; c++) dst[(((y * width) + x) * 3) + c] += tmp[(((y * s.Width) + sx) * 3) + c] * wgt;
            }
        }

        return dst;
    }

    /// <summary>
    /// For each screen pixel along one axis, the source pixels and their weights: a tent filter as wide as a
    /// source pixel when enlarging and as a screen pixel when shrinking. Screen pixels outside the picture get none.
    /// </summary>
    private static (int Index, float Weight)[][] Weights(double s0, double sLen, int sCount, double d0, double dLen, int dCount)
    {
        var result = new (int, float)[dCount][];
        var scale = sLen / dLen;                     // source pixels per screen pixel
        var radius = Math.Max(1.0, scale);
        for (var d = 0; d < dCount; d++)
        {
            var centre = d + 0.5;
            if (centre < d0 || centre > d0 + dLen)
            {
                result[d] = Array.Empty<(int, float)>();
                continue;
            }

            var sc = s0 + ((centre - d0) * scale) - 0.5; // source pixel centre coordinates
            var lo = (int)Math.Floor(sc - radius) + 1;
            var hi = (int)Math.Ceiling(sc + radius) - 1;
            var list = new System.Collections.Generic.List<(int, float)>();
            var total = 0.0;
            for (var k = lo; k <= hi; k++)
            {
                var w = 1 - (Math.Abs(k - sc) / radius);
                if (w <= 0) continue;
                list.Add((Math.Clamp(k, 0, sCount - 1), (float)w));
                total += w;
            }

            if (total <= 0) list.Add((Math.Clamp((int)Math.Round(sc), 0, sCount - 1), 1f));
            else
            {
                for (var k = 0; k < list.Count; k++) list[k] = (list[k].Item1, (float)(list[k].Item2 / total));
            }

            result[d] = list.ToArray();
        }

        return result;
    }
}
