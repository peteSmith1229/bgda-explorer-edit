using System.Windows.Media.Imaging;

namespace JetBlackEngineLib.Data.World;

public class WorldFileV1Decoder : WorldFileDecoder
{
    // BoS reuses the BGDA1 file *header* layout but the per-element struct
    // is bigger (80 bytes vs 56). See WorldFileV1BoSDecoder for the BoS path.
    private static readonly EngineVersion[] StaticSupportedVersions =
        {EngineVersion.DarkAlliance};

    public override IReadOnlyList<EngineVersion> SupportedVersions => StaticSupportedVersions;

    protected override IEnumerable<WorldElement> ReadElements(ReadOnlySpan<byte> data, WorldFileHeader header)
    {
        return IterateElements<WorldV1Element>(data, header, WorldV1Element.Size,
            (rawEl, idx) =>
            {
                var element = BuildV1Element(idx, rawEl.VifDataOffset, rawEl.VifLength,
                    rawEl.Bounds1, rawEl.Bounds2, rawEl.TextureNum, rawEl.TexCellXY,
                    rawEl.Pos, rawEl.Flags, rawEl.SinAlpha);
                BgdaWater.Mark(element);
                return element;
            });
    }

    protected override WriteableBitmap? GetElementTexture(WorldElement element, WorldElementDataInfo dataInfo,
        WorldTexFile texFile, WorldData worldData)
    {
        // A Dark Alliance level's light and shadow are painted into its
        // textures, and how a texel is read depends on the piece's flags.
        return texFile.GetBitmapBGDA(dataInfo, worldData,
            BgdaWorldLight.LookFor(texFile.EngineVersion, element.RawFlags));
    }
}
