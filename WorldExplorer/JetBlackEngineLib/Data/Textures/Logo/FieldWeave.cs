using System;

namespace JetBlackEngineLib.Data.Textures.Logo;

/// <summary>
/// Full-screen PAL pictures such as <c>langmenu.tex</c> are stored as two interlaced fields stacked one above
/// the other: the top half holds the frame's even lines, the bottom half its odd lines. Weaving gives the
/// frame as it is seen on the TV (the "Weave Interlaced Fields" export does the same); unweaving puts an edited
/// frame back into the stored layout.
/// </summary>
public static class FieldWeave
{
    /// <summary>Stored layout (top half = even lines, bottom half = odd lines) → frame. 4 bytes a pixel.</summary>
    public static byte[] Weave(byte[] stored, int width, int height)
    {
        Check(stored, width, height);
        var stride = width * 4;
        var half = height / 2;
        var frame = new byte[stored.Length];
        for (var y = 0; y < half; y++)
        {
            Buffer.BlockCopy(stored, y * stride, frame, 2 * y * stride, stride);
            Buffer.BlockCopy(stored, (half + y) * stride, frame, ((2 * y) + 1) * stride, stride);
        }

        return frame;
    }

    /// <summary>Frame → stored layout: the inverse of <see cref="Weave"/>.</summary>
    public static byte[] Unweave(byte[] frame, int width, int height)
    {
        Check(frame, width, height);
        var stride = width * 4;
        var half = height / 2;
        var stored = new byte[frame.Length];
        for (var y = 0; y < half; y++)
        {
            Buffer.BlockCopy(frame, 2 * y * stride, stored, y * stride, stride);
            Buffer.BlockCopy(frame, ((2 * y) + 1) * stride, stored, (half + y) * stride, stride);
        }

        return stored;
    }

    private static void Check(byte[] pixels, int width, int height)
    {
        if ((height & 1) != 0) throw new ArgumentException("An interlaced picture has an even height.", nameof(height));
        if (pixels.Length != width * height * 4) throw new ArgumentException("Size doesn't match the pixels.", nameof(pixels));
    }
}
