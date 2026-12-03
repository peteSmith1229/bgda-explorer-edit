using JetBlackEngineLib.Data.World;
using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldExplorer;

/// <summary>
/// A Dark Alliance level texture as two PNG files for a paint program, and back: the colours in
/// one (<c>name.png</c>), the alpha as a grey picture in the other (<c>name.light.png</c>). They
/// are kept apart because a level texture's alpha isn't transparency - on most pieces it is how
/// dark the texel is - and painting on a picture that is mostly see-through is no way to work.
/// White in the light picture is alpha 0 (fully lit), black is alpha 0x80 (black).
/// </summary>
internal static class LevelTextureImages
{
    private const string LightSuffix = ".light.png";

    /// <summary>The light picture that goes with a colour picture.</summary>
    public static string LightPath(string colourPath) =>
        Path.Combine(Path.GetDirectoryName(colourPath) ?? "", Path.GetFileNameWithoutExtension(colourPath) + LightSuffix);

    /// <summary>The colour picture for a file picked in a dialog, which may be either of the pair.</summary>
    public static string ColourPath(string picked) =>
        picked.EndsWith(LightSuffix, StringComparison.OrdinalIgnoreCase)
            ? picked[..^LightSuffix.Length] + ".png"
            : picked;

    /// <summary>Writes both pictures. Parts of the picture the texture doesn't have are clear in the colour picture.</summary>
    public static void Save(string colourPath, BgdaWorldTexEdits.TexturePicture picture)
    {
        int width = picture.Width, height = picture.Height;
        var colour = new byte[width * height * 4];
        var light = new byte[width * height];
        for (var i = 0; i < width * height; i++)
        {
            if (!picture.Has[i]) continue;
            colour[i * 4] = picture.Rgba[(i * 4) + 2];
            colour[(i * 4) + 1] = picture.Rgba[(i * 4) + 1];
            colour[(i * 4) + 2] = picture.Rgba[i * 4];
            colour[(i * 4) + 3] = 0xFF;
            light[i] = BgdaWorldTexEdits.LightFromAlpha(picture.Rgba[(i * 4) + 3]);
        }

        Write(colourPath, BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, colour, width * 4));
        Write(LightPath(colourPath), BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, light, width));
    }

    private static void Write(string path, BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>
    /// Reads a colour picture, and the light picture beside it if there is one, as R, G, B, A over
    /// <paramref name="current"/>'s picture. With no light picture every texel keeps the alpha it
    /// has. Throws <see cref="InvalidDataException"/> when a picture isn't the texture's size.
    /// </summary>
    public static byte[] Load(string colourPath, BgdaWorldTexEdits.TexturePicture current, out bool hadLight)
    {
        var colour = Read(colourPath, PixelFormats.Bgra32, 4, current);
        var lightPath = LightPath(colourPath);
        hadLight = File.Exists(lightPath);
        var light = hadLight ? Read(lightPath, PixelFormats.Gray8, 1, current) : null;

        var rgba = (byte[])current.Rgba.Clone();
        for (var i = 0; i < current.Width * current.Height; i++)
        {
            rgba[i * 4] = colour[(i * 4) + 2];
            rgba[(i * 4) + 1] = colour[(i * 4) + 1];
            rgba[(i * 4) + 2] = colour[i * 4];
            if (light != null) rgba[(i * 4) + 3] = BgdaWorldTexEdits.AlphaFromLight(light[i]);
        }

        return rgba;
    }

    private static byte[] Read(string path, PixelFormat format, int bytesPerPixel, BgdaWorldTexEdits.TexturePicture current)
    {
        using var stream = File.OpenRead(path);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (frame.PixelWidth != current.Width || frame.PixelHeight != current.Height)
        {
            throw new InvalidDataException(
                $"{Path.GetFileName(path)} is {frame.PixelWidth} x {frame.PixelHeight} pixels; this texture's picture is {current.Width} x {current.Height}.");
        }

        var converted = new FormatConvertedBitmap(frame, format, null, 0);
        var pixels = new byte[current.Width * current.Height * bytesPerPixel];
        converted.CopyPixels(pixels, current.Width * bytesPerPixel, 0);
        return pixels;
    }
}
