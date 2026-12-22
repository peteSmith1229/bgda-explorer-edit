// CIE L*a*b* (D65) from and to sRGB bytes: distances between colours that match how different they look.
using System;

namespace JetBlackEngineLib.Data.Appearance;

/// <summary>A colour as lightness (0-100) and two hue axes; <see cref="Chroma"/> is how colourful it is, <see cref="Hue"/> which.</summary>
public readonly record struct Lab(double L, double A, double B)
{
    public double Chroma => Math.Sqrt(A * A + B * B);

    /// <summary>0-360: about 40 red to orange, 60-80 brown and skin, 100 yellow, 140 green, 270 blue, 320 purple.</summary>
    public double Hue => (Math.Atan2(B, A) * 180 / Math.PI + 360) % 360;

    private static readonly double[] Linear = BuildLinear();

    private static double[] BuildLinear()
    {
        var table = new double[256];
        for (var i = 0; i < 256; i++)
        {
            var c = i / 255.0;
            table[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return table;
    }

    public static Lab FromRgb(byte r, byte g, byte b)
    {
        double lr = Linear[r], lg = Linear[g], lb = Linear[b];
        double x = (0.4124564 * lr + 0.3575761 * lg + 0.1804375 * lb) / 0.95047;
        var y = 0.2126729 * lr + 0.7151522 * lg + 0.0721750 * lb;
        var z = (0.0193339 * lr + 0.1191920 * lg + 0.9503041 * lb) / 1.08883;
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116;
        double fx = F(x), fy = F(y), fz = F(z);
        return new Lab(116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    public (byte R, byte G, byte B) ToRgb()
    {
        var fy = (L + 16) / 116;
        double fx = fy + A / 500, fz = fy - B / 200;
        static double Inverse(double t) => t * t * t > 0.008856 ? t * t * t : (t - 16.0 / 116) / 7.787;
        double x = Inverse(fx) * 0.95047, y = Inverse(fy), z = Inverse(fz) * 1.08883;
        static byte Byte(double c)
        {
            c = c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;
            return (byte)Math.Clamp(Math.Round(c * 255), 0, 255);
        }

        return (Byte(3.2404542 * x - 1.5371385 * y - 0.4985314 * z), Byte(-0.9692660 * x + 1.8760108 * y + 0.0415560 * z),
            Byte(0.0556434 * x - 0.2040259 * y + 1.0572252 * z));
    }
}
