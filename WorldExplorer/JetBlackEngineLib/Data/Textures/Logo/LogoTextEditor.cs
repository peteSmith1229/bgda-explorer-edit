using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>A line of new text placed in the picture, ready to draw.</summary>
/// <param name="Mask">The letters, from the app's font rasterizer.</param>
/// <param name="OriginX">Picture x of the mask's top-left.</param>
/// <param name="OriginY">Picture y of the mask's top-left.</param>
/// <param name="Style">The look to draw it in.</param>
/// <param name="Bold">Pixels added to every stroke's edge.</param>
/// <param name="Grain">How much of the original's grain (0 smooth, 1 as measured).</param>
/// <param name="Seed">Seed of the grain.</param>
/// <param name="StyleScale">The text's size against the line the style was learned from (bevels scale with it).</param>
public sealed record PlacedText(TextMask Mask, int OriginX, int OriginY, LogoStyle Style, float Bold, float Grain, int Seed,
    float StyleScale = 1f);

/// <summary>What to change: which original parts to take off, and the text to draw.</summary>
public sealed class LogoEdit
{
    public bool EraseBaldursGate { get; set; }
    public bool EraseDarkAlliance { get; set; }
    public bool EraseCrescent { get; set; }
    public List<PlacedText> Texts { get; } = new();

    public bool IsEmpty => !EraseBaldursGate && !EraseDarkAlliance && !EraseCrescent && Texts.Count == 0;
}

/// <summary>
/// Changes the words of the Baldur's Gate: Dark Alliance title in a texture that shows it (the PAL language
/// menu's <c>langmenu.tex</c>, or <c>title.tex</c>), drawing new words in the look of the original letters.
///
/// <para><see cref="Prepare"/> finds the original letters, takes them off the picture behind them (painting the
/// map back in on the language menu, <see cref="ExemplarInpainter"/>) and learns each line's look
/// (<see cref="LogoStyle"/>). <see cref="Compose"/> then puts the picture together for an edit, and
/// <see cref="Encode"/> writes it back into the texture with its own palette, so the pixels nobody changed keep
/// their exact bytes.</para>
/// </summary>
public sealed class LogoTextEditor
{
    private readonly byte[] _template;
    private readonly float[] _frame;  // premultiplied RGBA, as seen (woven if interlaced)
    private float[]? _plate;          // _frame with every editable part taken off
    private bool[]? _bgErase, _daErase, _crescentErase;
    private bool[]? _bgLetters, _daLetters;
    private TitleLayer? _titleCopy;

    private LogoTextEditor(LogoPreset preset, byte[] template, float[] frame)
    {
        Preset = preset;
        _template = template;
        _frame = frame;
    }

    public LogoPreset Preset { get; }
    public int Width => Preset.Width;
    public int Height => Preset.Height;
    public bool IsPrepared => _plate != null;

    /// <summary>The look of "Baldur's Gate", learned in <see cref="Prepare"/>.</summary>
    public LogoStyle? BaldursGateStyle { get; private set; }

    /// <summary>The look of "Dark Alliance", learned in <see cref="Prepare"/>.</summary>
    public LogoStyle? DarkAllianceStyle { get; private set; }

    /// <summary>An editor for <paramref name="tex"/>, or null if it isn't a title texture this tool knows.</summary>
    public static LogoTextEditor? TryCreate(string entryName, byte[] tex)
    {
        if (tex.Length < 0x20 || !Psmt8Texture.IsPsmt8(tex)) return null;
        int w = DataUtil.GetLeShort(tex, 0), h = DataUtil.GetLeShort(tex, 2);
        var preset = LogoPreset.Find(entryName, w, h);
        if (preset == null) return null;

        var bgra = Psmt8Texture.Read(tex).ToBgra();
        if (preset.Interlaced) bgra = FieldWeave.Weave(bgra, w, h);
        return new LogoTextEditor(preset, tex, ToPremultiplied(bgra));
    }

    /// <summary>
    /// True if the texture is as it ships on the PAL disc. Lines are found where they are on the stock picture,
    /// so an already edited texture (anything added outside those places) is better started again from stock.
    /// </summary>
    public bool IsStock => string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(_template)),
        Preset.StockSha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>The picture as it is, straight-alpha BGRA (woven if interlaced).</summary>
    public byte[] OriginalBgra() => ToBgra(_frame);

    /// <summary>
    /// Finds the original letters, takes them off the picture and learns each line's look. Takes a few seconds
    /// on the language menu (the map is painted back in); run it off the UI thread.
    /// </summary>
    public void Prepare(IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        if (IsPrepared) return;
        int w = Width, h = Height;

        var bgRegion = Preset.BaldursGate.ToMask(w, h);
        var daRegion = Preset.DarkAlliance.ToMask(w, h);
        var crRegion = Preset.Crescent.ToMask(w, h);

        var bgLetters = Letters(bgRegion);
        var daLetters = Letters(daRegion);
        var crLetters = Letters(crRegion);

        _bgErase = EraseMask(bgLetters, bgRegion, Preset.BaldursGateMarks);
        _daErase = EraseMask(daLetters, daRegion, Preset.DarkAllianceMarks);
        _crescentErase = EraseMask(crLetters, crRegion, Array.Empty<Polygon>());

        var plate = (float[])_frame.Clone();
        var hole = new bool[w * h];
        for (var i = 0; i < hole.Length; i++) hole[i] = _bgErase[i] || _daErase[i] || _crescentErase[i];

        if (Preset.HasAlpha)
        {
            for (var i = 0; i < hole.Length; i++)
            {
                if (hole[i]) Array.Clear(plate, 4 * i, 4);
            }
        }
        else
        {
            var rgb = new float[w * h * 3];
            for (var i = 0; i < w * h; i++)
            {
                rgb[3 * i] = plate[4 * i];
                rgb[(3 * i) + 1] = plate[(4 * i) + 1];
                rgb[(3 * i) + 2] = plate[(4 * i) + 2];
            }

            var avoid = new LogoRegion(Preset.NoSource).ToMask(w, h);
            ExemplarInpainter.Fill(rgb, w, h, hole, progress: progress, cancel: cancel, avoid: avoid);
            for (var i = 0; i < w * h; i++)
            {
                plate[4 * i] = rgb[3 * i];
                plate[(4 * i) + 1] = rgb[(3 * i) + 1];
                plate[(4 * i) + 2] = rgb[(3 * i) + 2];
            }
        }

        var against = Preset.HasAlpha ? null : plate;
        _bgLetters = bgLetters;
        _daLetters = daLetters;
        BaldursGateStyle = LogoStyle.Learn(_frame, against, w, h, bgLetters, bgRegion);
        DarkAllianceStyle = LogoStyle.Learn(_frame, against, w, h, daLetters, daRegion);
        _plate = plate;
        progress?.Report(1);
    }

    /// <summary>The pixels found to be the original letters of a line (after <see cref="Prepare"/>).</summary>
    public bool[] LetterMask(LogoLine line) => line switch
    {
        LogoLine.BaldursGate => (bool[])(_bgLetters ?? throw new InvalidOperationException("Prepare the editor first.")).Clone(),
        LogoLine.DarkAlliance => (bool[])(_daLetters ?? throw new InvalidOperationException("Prepare the editor first.")).Clone(),
        _ => throw new ArgumentOutOfRangeException(nameof(line))
    };

    /// <summary>The picture with <paramref name="edit"/> applied, premultiplied RGBA (woven if interlaced).</summary>
    public float[] Compose(LogoEdit edit)
    {
        if (!IsPrepared) throw new InvalidOperationException("Prepare the editor first.");
        var frame = (float[])_frame.Clone();
        if (edit.EraseBaldursGate) Paste(frame, _bgErase!);
        if (edit.EraseDarkAlliance) Paste(frame, _daErase!);
        if (edit.EraseCrescent) Paste(frame, _crescentErase!);
        foreach (var t in edit.Texts)
        {
            LogoTextRenderer.Draw(frame, Width, Height, t.Mask, t.OriginX, t.OriginY, t.Style, t.Bold, t.Grain, t.Seed,
                t.StyleScale);
        }

        return frame;
    }

    /// <summary>
    /// The texture with <paramref name="frame"/> (from <see cref="Compose"/>) written in, keeping the original
    /// palette: unchanged pixels keep their bytes, changed ones take the nearest palette colour.
    /// </summary>
    public byte[] Encode(float[] frame, out int changedPixels)
    {
        var bgra = ToBgra(frame);
        if (Preset.Interlaced) bgra = FieldWeave.Unweave(bgra, Width, Height);
        return Psmt8Texture.EncodeKeepingPalette(_template, bgra, out changedPixels);
    }

    /// <summary>True if the title can be put over a background of one's own (an opaque picture: the language menu).</summary>
    public bool CanChangeBackground => !Preset.HasAlpha;

    /// <summary>True once <see cref="UseTitleTexture"/> has taken the texture this title is a copy of.</summary>
    public bool HasTitleCopy => _titleCopy != null;

    /// <summary>
    /// Takes <paramref name="titleTex"/> (the bytes of <see cref="LogoPreset.CopyOf"/>'s entry, e.g. title.tex from
    /// FRONTEND.LMP) for the title to be copied from when it goes over a new background. False, and nothing taken,
    /// if this picture isn't a copy of another or the texture isn't the one on the PAL disc.
    /// </summary>
    public bool UseTitleTexture(byte[] titleTex)
    {
        var copy = Preset.CopyOf;
        if (copy == null || titleTex.Length < 0x20 || !Psmt8Texture.IsPsmt8(titleTex)) return false;
        var source = LogoPreset.All.FirstOrDefault(p => string.Equals(p.EntryName, copy.Entry, StringComparison.OrdinalIgnoreCase));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(titleTex));
        if (source == null || !string.Equals(hash, source.StockSha256, StringComparison.OrdinalIgnoreCase)) return false;
        _titleCopy = TitleLayer.FromTexture(titleTex, Width, Height, copy);
        return true;
    }

    /// <summary>
    /// The title as <paramref name="edit"/> leaves it, as a layer for another background. With the texture it is a
    /// copy of (<see cref="UseTitleTexture"/>), that is the title, except where the edit changed the picture (new
    /// words, lines taken off): there it is lifted off the picture.
    /// </summary>
    public TitleLayer LiftTitle(LogoEdit edit)
    {
        if (!CanChangeBackground) throw new InvalidOperationException("This title is drawn over the game, not on a picture of its own.");
        if (_titleCopy != null && edit.IsEmpty) return _titleCopy;
        var composed = Compose(edit);
        var lifted = TitleLayer.Lift(composed, _plate!, Width, Height, Preset);
        if (_titleCopy == null) return lifted;

        // The copy's soft edge reaches 4 pixels past a letter, so the changed part is widened by 5: that takes the
        // edge of a line taken off with it.
        var n = Width * Height;
        var redo = new bool[n];
        for (var i = 0; i < n; i++)
        {
            for (var c = 0; c < 4 && !redo[i]; c++) redo[i] = Math.Abs(composed[(4 * i) + c] - _frame[(4 * i) + c]) > 1f / 255;
        }

        redo = Morph.Dilate(redo, Width, Height, Morph.Disk(5));
        return TitleLayer.Combine(_titleCopy, lifted, redo);
    }

    /// <summary>
    /// The language menu with <paramref name="edit"/> over <paramref name="background"/>, in 256 colours (a new
    /// palette), as it will be written; and the texture with it.
    /// </summary>
    public (QuantisedPicture Picture, byte[] Tex) ComposeOnBackground(LogoEdit edit, BackgroundSettings background)
    {
        var title = background.DrawTitle ? LiftTitle(edit) : null;
        var composed = MenuPicture.Compose(title, background, Width, Height);
        var picture = MenuPicture.Quantise(composed, title, Width, Height, Preset.Interlaced);
        return (picture, MenuPicture.Encode(_template, picture, Preset.Interlaced));
    }

    /// <summary>Premultiplied float RGBA → straight-alpha BGRA bytes.</summary>
    public static byte[] ToBgra(float[] premultiplied)
    {
        var n = premultiplied.Length / 4;
        var bgra = new byte[n * 4];
        for (var i = 0; i < n; i++)
        {
            var a = premultiplied[(4 * i) + 3];
            var ab = (byte)Math.Clamp((int)MathF.Round(a * 255f), 0, 255);
            if (ab == 0) continue;
            for (var c = 0; c < 3; c++)
            {
                var v = premultiplied[(4 * i) + c] / a;
                bgra[(4 * i) + 2 - c] = (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
            }

            bgra[(4 * i) + 3] = ab;
        }

        return bgra;
    }

    /// <summary>Straight-alpha BGRA bytes → premultiplied float RGBA.</summary>
    public static float[] ToPremultiplied(byte[] bgra)
    {
        var n = bgra.Length / 4;
        var f = new float[n * 4];
        for (var i = 0; i < n; i++)
        {
            var a = bgra[(4 * i) + 3] / 255f;
            f[4 * i] = bgra[(4 * i) + 2] / 255f * a;
            f[(4 * i) + 1] = bgra[(4 * i) + 1] / 255f * a;
            f[(4 * i) + 2] = bgra[4 * i] / 255f * a;
            f[(4 * i) + 3] = a;
        }

        return f;
    }

    private void Paste(float[] frame, bool[] mask)
    {
        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i]) Array.Copy(_plate!, 4 * i, frame, 4 * i, 4);
        }
    }

    /// <summary>
    /// The pixels of the original letters in a region. With transparency: anything solid. Painted on the map:
    /// anything brighter, more colourful, redder or darker than the map ever is (the map is dull brown), small
    /// specks dropped and small gaps closed.
    /// </summary>
    private bool[] Letters(bool[] region)
    {
        int w = Width, h = Height;
        var letters = new bool[w * h];
        for (var i = 0; i < letters.Length; i++)
        {
            if (!region[i]) continue;
            var a = _frame[(4 * i) + 3];
            if (Preset.HasAlpha)
            {
                letters[i] = a >= 0.5f;
                continue;
            }

            if (a <= 0) continue;
            float r = _frame[4 * i] / a * 255, g = _frame[(4 * i) + 1] / a * 255, b = _frame[(4 * i) + 2] / a * 255;
            var lum = (0.299f * r) + (0.587f * g) + (0.114f * b);
            var sat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            letters[i] = lum > 60 || sat > 36 || r - g > 16 || lum < 14;
        }

        if (Preset.HasAlpha) return letters;

        // The dark bevels between a face and the edge are as dark as the map in places: close the gaps and fill
        // small holes, so each letter is solid (the counters of A, R... are bigger and stay open).
        RemoveSpecks(letters, w, h, 12);
        var closed = Erode(Dilate(letters, w, h, 2), w, h, 2);
        FillSmallHoles(closed, w, h, 25);
        for (var i = 0; i < closed.Length; i++) closed[i] &= region[i];
        return closed;
    }

    /// <summary>Sets 4-connected groups of unset pixels smaller than <paramref name="maxSize"/> that don't touch the border.</summary>
    internal static void FillSmallHoles(bool[] mask, int w, int h, int maxSize)
    {
        var inverse = new bool[mask.Length];
        for (var i = 0; i < mask.Length; i++) inverse[i] = !mask[i];
        foreach (var group in Groups(inverse, w, h, false))
        {
            if (group.Count >= maxSize) continue;
            var border = group.Exists(p => p % w == 0 || p % w == w - 1 || p / w == 0 || p / w == h - 1);
            if (border) continue;
            foreach (var p in group) mask[p] = true;
        }
    }

    /// <summary>The letters grown by a few pixels (their soft edges and shadows), plus marks such as ™.</summary>
    private bool[] EraseMask(bool[] letters, bool[] region, Polygon[] marks)
    {
        int w = Width, h = Height;
        var grown = Dilate(letters, w, h, Preset.HasAlpha ? 1 : 4);
        if (Preset.HasAlpha)
        {
            // Anything not fully transparent near the letters goes too (antialiased edges, glow).
            for (var i = 0; i < grown.Length; i++) grown[i] |= _frame[(4 * i) + 3] > 0 && region[i];
        }

        for (var i = 0; i < grown.Length; i++) grown[i] &= region[i];
        foreach (var mark in marks)
        {
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (mark.Contains(x, y)) grown[(y * w) + x] = true;
        }

        return grown;
    }

    internal static bool[] Dilate(bool[] mask, int w, int h, float radius)
    {
        var sdf = SignedDistanceField.Compute(mask, w, h);
        var result = new bool[mask.Length];
        for (var i = 0; i < mask.Length; i++) result[i] = sdf.Distance[i] >= -(radius - 0.5f) - 1e-3f;
        return result;
    }

    internal static bool[] Erode(bool[] mask, int w, int h, float radius)
    {
        var sdf = SignedDistanceField.Compute(mask, w, h);
        var result = new bool[mask.Length];
        for (var i = 0; i < mask.Length; i++) result[i] = sdf.Distance[i] > radius - 0.5f + 1e-3f;
        return result;
    }

    /// <summary>Clears 8-connected groups smaller than <paramref name="minSize"/> pixels.</summary>
    internal static void RemoveSpecks(bool[] mask, int w, int h, int minSize)
    {
        foreach (var group in Groups(mask, w, h, true))
        {
            if (group.Count >= minSize) continue;
            foreach (var p in group) mask[p] = false;
        }
    }

    /// <summary>The connected groups of set pixels (8- or 4-connected).</summary>
    private static List<List<int>> Groups(bool[] mask, int w, int h, bool eight)
    {
        var groups = new List<List<int>>();
        var seen = new bool[mask.Length];
        var stack = new Stack<int>();
        for (var start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            var group = new List<int>();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                group.Add(p);
                int px = p % w, py = p / w;
                for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0 && dy == 0) || (!eight && dx != 0 && dy != 0)) continue;
                    int x = px + dx, y = py + dy;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    var q = (y * w) + x;
                    if (!mask[q] || seen[q]) continue;
                    seen[q] = true;
                    stack.Push(q);
                }
            }

            groups.Add(group);
        }

        return groups;
    }
}
