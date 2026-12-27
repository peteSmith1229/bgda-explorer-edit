// The colours of an area as a gradient from its shadows to its highlights, and the change to a new one.
using System;
using System.Collections.Generic;

namespace JetBlackEngineLib.Data.Appearance;

/// <summary>
/// An area's colours by brightness: <see cref="Dark"/> in its shadows, <see cref="Middle"/>, <see cref="Light"/> in its
/// highlights, and blends of them between.
/// </summary>
public readonly record struct AreaGradient((byte R, byte G, byte B) Dark, (byte R, byte G, byte B) Middle, (byte R, byte G, byte B) Light)
{
    /// <summary>The colour at <paramref name="t"/>: 0 dark, 0.5 middle, 1 light; beyond them the lightness carries on a little.</summary>
    internal Lab At(double t) => At(t, Of(Dark), Of(Middle), Of(Light));

    internal static Lab Of((byte R, byte G, byte B) c) => Lab.FromRgb(c.R, c.G, c.B);

    internal static Lab At(double t, Lab dark, Lab middle, Lab light)
    {
        static Lab Mix(Lab a, Lab b, double k) => new(a.L + k * (b.L - a.L), a.A + k * (b.A - a.A), a.B + k * (b.B - a.B));
        var c = t < 0.5 ? Mix(dark, middle, Math.Max(0, t) * 2) : Mix(middle, light, Math.Min(1, t) * 2 - 1);
        // the few texels darker or lighter than the ends keep telling apart
        var past = t < 0 ? t * Math.Abs(middle.L - dark.L) : t > 1 ? (t - 1) * Math.Abs(light.L - middle.L) : 0;
        return c with { L = Math.Clamp(c.L + past, 0, 100) };
    }

    /// <summary>
    /// A gradient around one colour, with the shadows and highlights as far from it as this one's are from its middle:
    /// "make it this blue", with the folds left as strong as they were.
    /// </summary>
    public AreaGradient Around((byte R, byte G, byte B) colour)
    {
        var (d, m, l, c) = (Of(Dark), Of(Middle), Of(Light), Of(colour));
        return new AreaGradient(Shade(c, d.L, m.L), colour, Shade(c, l.L, m.L));

        static (byte, byte, byte) Shade(Lab c, double to, double from)
        {
            // light on a cloth scales L + 16, a and b together; the highlight isn't let past white
            var k = Math.Clamp((to + 16) / (from + 16), 0.2, Math.Max(1, 112 / (c.L + 16)));
            return new Lab(Math.Clamp((c.L + 16) * k - 16, 0, 100), c.A * k, c.B * k).ToRgb();
        }
    }

    /// <summary>
    /// A ready-made gradient as this area would wear it: its own ends show too much on an area with little light and shadow
    /// and too little on one with a lot, so they meet halfway with those of <see cref="Around"/>.
    /// </summary>
    public AreaGradient Fitted(AreaGradient preset)
    {
        var own = Around(preset.Middle);
        static (byte, byte, byte) Half((byte R, byte G, byte B) x, (byte R, byte G, byte B) y)
        {
            var (a, b) = (Of(x), Of(y));
            return new Lab((a.L + b.L) / 2, (a.A + b.A) / 2, (a.B + b.B) / 2).ToRgb();
        }

        return new AreaGradient(Half(preset.Dark, own.Dark), preset.Middle, Half(preset.Light, own.Light));
    }

    /// <summary>The gradient with its hue turned (degrees), its colourfulness multiplied and its lightness moved (-100 to 100).</summary>
    public AreaGradient Adjust(double hue, double vividness, double lightness)
    {
        var turn = hue * Math.PI / 180;
        (byte, byte, byte) One((byte R, byte G, byte B) rgb)
        {
            var c = Of(rgb);
            double a = c.A * Math.Cos(turn) - c.B * Math.Sin(turn), b = c.A * Math.Sin(turn) + c.B * Math.Cos(turn);
            // towards black or white by a share of the way there, so that nothing is cut off
            var l = lightness < 0 ? c.L * (1 + lightness / 100) : c.L + (100 - c.L) * lightness / 100;
            return new Lab(l, a * vividness, b * vividness).ToRgb();
        }

        return new AreaGradient(One(Dark), One(Middle), One(Light));
    }

    /// <summary>The gradient sampled for drawing: <paramref name="count"/> colours from dark to light.</summary>
    public IReadOnlyList<(byte R, byte G, byte B)> Steps(int count)
    {
        var steps = new List<(byte, byte, byte)>();
        for (var i = 0; i < count; i++) steps.Add(At(count == 1 ? 0.5 : (double)i / (count - 1)).ToRgb());
        return steps;
    }
}

/// <summary>What to do to an area.</summary>
/// <param name="Gradient">Its new colours.</param>
/// <param name="Pattern">
/// How much of the area's own differences of hue to keep (0-1): embroidery, dirt, streaks of another colour. Light and shadow
/// always stay, stretched to the new gradient.
/// </param>
/// <param name="PatternTurn">Degrees to turn the hue of what is kept.</param>
/// <param name="PatternVividness">What to multiply its colourfulness by.</param>
public sealed record AreaChange(AreaGradient Gradient, double Pattern = 1, double PatternTurn = 0, double PatternVividness = 1);

/// <summary>
/// The settings of one area as a window edits them: a gradient, and hue, vividness and lightness on top of it.
/// </summary>
/// <param name="Original">The area's gradient in the file.</param>
/// <param name="Base">The gradient picked for it (the original until one is).</param>
/// <param name="Hue">-180 to 180 degrees.</param>
/// <param name="Vividness">0 (grey) up; 1 leaves it.</param>
/// <param name="Lightness">-100 (black) to 100 (white); 0 leaves it.</param>
/// <param name="Pattern">0-1 (<see cref="AreaChange.Pattern"/>), or null for the usual: all of it while the gradient is the original, 0.6 of it with another.</param>
public sealed record AreaEdit(AreaGradient Original, AreaGradient Base, double Hue = 0, double Vividness = 1, double Lightness = 0,
    double? Pattern = null)
{
    public AreaEdit(AreaGradient original) : this(original, original) { }

    private const double UsualPattern = 0.6;

    /// <summary>The gradient the area gets.</summary>
    public AreaGradient Gradient => Hue == 0 && Vividness == 1 && Lightness == 0 ? Base : Base.Adjust(Hue, Vividness, Lightness);

    /// <summary>How much of the pattern is kept.</summary>
    public double PatternKept => Pattern ?? (Base == Original ? 1 : UsualPattern);

    /// <summary>Whether anything differs from the file.</summary>
    public bool Changes => Gradient != Original || PatternKept != 1;

    /// <summary>The same with another gradient picked; hue, vividness and lightness start again from it.</summary>
    public AreaEdit With(AreaGradient gradient) => this with { Base = gradient, Hue = 0, Vividness = 1, Lightness = 0 };

    /// <summary>
    /// The same edit for another area, or the same one in another texture: a gradient that was picked stays as it is, and
    /// hue, vividness and lightness alone move that one's own colours (<paramref name="original"/>).
    /// </summary>
    public AreaEdit On(AreaGradient original) => this with { Original = original, Base = Base == Original ? original : Base };

    public AreaChange ToChange() => new(Gradient, PatternKept, Hue, Vividness);
}

/// <summary>Ready-made gradients.</summary>
public static class AreaPresets
{
    /// <summary>A named gradient.</summary>
    public sealed record Preset(string Name, AreaGradient Gradient);

    private static Preset P(string name, int dark, int middle, int light)
    {
        static (byte, byte, byte) C(int rgb) => ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return new Preset(name, new AreaGradient(C(dark), C(middle), C(light)));
    }

    public static IReadOnlyList<Preset> Hair { get; } = new[]
    {
        P("Black hair", 0x0B0A0C, 0x1E1C20, 0x4A484E), P("Dark brown hair", 0x140C07, 0x36241A, 0x6A4C36),
        P("Brown hair", 0x24160C, 0x5A3C24, 0x966C44), P("Auburn hair", 0x210B06, 0x5C2614, 0x9C5030),
        P("Red hair", 0x35100A, 0x8C3416, 0xD07838), P("Dark blonde hair", 0x32240F, 0x80643A, 0xC0A06A),
        P("Blonde hair", 0x4A3716, 0xB08E50, 0xEED79A), P("Grey hair", 0x242426, 0x6A6A6E, 0xB4B4B8),
        P("White hair", 0x5C5C62, 0xACACB2, 0xEEEEF0)
    };

    public static IReadOnlyList<Preset> Cloth { get; } = new[]
    {
        P("White linen", 0x4C4840, 0xA8A294, 0xE8E4D8), P("Grey wool", 0x1A1B1D, 0x55585C, 0x96999E),
        P("Black cloth", 0x060607, 0x18181B, 0x3E3E44), P("Brown cloth", 0x1C1008, 0x583A20, 0x966A40),
        P("Tan leather", 0x2C1B0E, 0x80562E, 0xC29260), P("Crimson", 0x20040A, 0x7A1420, 0xC8404A),
        P("Burgundy", 0x16040C, 0x4A1024, 0x8C3450), P("Orange", 0x381404, 0xA8501A, 0xE89A50),
        P("Olive", 0x14160A, 0x4C5226, 0x8C9250),
        P("Forest green", 0x06140A, 0x1E4A28, 0x528A5A), P("Teal", 0x041A1C, 0x145A5E, 0x58A6A6),
        P("Sky blue", 0x12283A, 0x4A84AE, 0xA0CCE6), P("Royal blue", 0x060C2C, 0x1C3A8C, 0x5C80D0),
        P("Navy", 0x04060F, 0x141E40, 0x3C4C80), P("Purple", 0x12061E, 0x482068, 0x8C60B0),
        P("Rose", 0x34121E, 0x9C5068, 0xE0A0B0)
    };

    public static IReadOnlyList<Preset> Metal { get; } = new[]
    {
        P("Steel", 0x16181C, 0x62686F, 0xC2C8CE), P("Polished silver", 0x2C2F35, 0x98A0A8, 0xF4F6F8),
        P("Black iron", 0x050506, 0x1E1F23, 0x64676E), P("Blued steel", 0x0A101C, 0x344866, 0x8EA6C6),
        P("Gold", 0x3A2606, 0xA67C1E, 0xF0D070), P("Bronze", 0x221408, 0x76502A, 0xD0A468),
        P("Copper", 0x2A0F08, 0x94482A, 0xE8A07C), P("Rusty iron", 0x180C08, 0x5A3424, 0xA0705A),
        P("Red steel", 0x1C0608, 0x702028, 0xD07C7C), P("Verdigris", 0x0C1C18, 0x3E7466, 0x9CCCBA)
    };

    public static IReadOnlyList<Preset> Skin { get; } = new[]
    {
        P("Pale skin", 0x5A342C, 0xC09480, 0xF0D0BE), P("Fair skin", 0x48261C, 0xAC7860, 0xE4B89E),
        P("Tanned skin", 0x34190F, 0x8C5A3E, 0xCC9670), P("Brown skin", 0x20100A, 0x643C28, 0xA4704E),
        P("Dark skin", 0x120A08, 0x3C241A, 0x785240), P("Undead grey", 0x16201C, 0x5E6E64, 0xA4B4A6),
        P("Goblin green", 0x0E1C08, 0x46602A, 0x8CA45A)
    };
}
