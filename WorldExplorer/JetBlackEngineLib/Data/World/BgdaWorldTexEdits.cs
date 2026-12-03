using System.IO;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The texture pictures changed in a Dark Alliance level since it was opened
/// (<see cref="BgdaWorldTex"/>): each changed texture cell's chunk as it now
/// stands, against the <c>.tex</c> file and level the session started from.
/// Saving writes the whole <c>.tex</c> again and points the level's table at
/// it, so the two files only work as the pair they were saved as.
/// </summary>
public sealed class BgdaWorldTexEdits
{
    private readonly byte[] _tex;
    private readonly List<BgdaWorldTex.Cell> _cells;
    private readonly int _pool;
    private IReadOnlyDictionary<(int X, int Y), byte[]> _chunks = new Dictionary<(int X, int Y), byte[]>();

    /// <param name="tex">The level's <c>.tex</c> file as opened.</param>
    /// <param name="world">The level's <c>.world</c> lump as opened (the one whose table goes with that file).</param>
    public BgdaWorldTexEdits(byte[] tex, byte[] world)
    {
        _tex = tex;
        _cells = BgdaWorldTex.Cells(world);
        _pool = BitConverter.ToInt32(world, 0x60);
    }

    /// <summary>
    /// The changed chunks by texture cell. Never altered in place - every
    /// change makes a new set - so a set taken here is a snapshot that can be
    /// put back (undo).
    /// </summary>
    public IReadOnlyDictionary<(int X, int Y), byte[]> Chunks
    {
        get => _chunks;
        set => _chunks = value;
    }

    public bool Any => _chunks.Count > 0;

    private BgdaWorldTex.Cell? CellOf(WorldElementDataInfo info) => BgdaWorldTex.CellOf(_cells, info);

    private byte[]? Original(BgdaWorldTex.Cell cell) =>
        cell.Offset < 0 || (long)cell.Offset + cell.Size > _tex.Length ? null : _tex.AsSpan(cell.Offset, cell.Size).ToArray();

    /// <summary>The chunk an element's texture is in, as it now stands; null when its cell has none.</summary>
    public byte[]? Chunk(WorldElementDataInfo info)
    {
        var cell = CellOf(info);
        if (cell == null) return null;
        return _chunks.TryGetValue((cell.X, cell.Y), out var changed) ? changed : Original(cell);
    }

    public sealed class TexturePicture
    {
        /// <summary>The picture: the texture rounded up to whole 16-pixel blocks.</summary>
        public int Width;
        public int Height;
        public int TextureWidth;
        public int TextureHeight;
        /// <summary>R, G, B, A for each pixel, row by row; alpha is the PS2's, 0..0x80.</summary>
        public byte[] Rgba = Array.Empty<byte>();
        /// <summary>Which pixels the texture has; the rest of the picture is empty and stays so.</summary>
        public bool[] Has = Array.Empty<bool>();
    }

    /// <summary>An element's texture as it now stands; null when there is none to read.</summary>
    public TexturePicture? Picture(WorldElementDataInfo info)
    {
        var bytes = Chunk(info);
        if (bytes == null) return null;
        try
        {
            var chunk = BgdaWorldTex.Parse(bytes);
            var texture = chunk.Find(info.TextureNumber);
            if (texture == null) return null;
            var rgba = BgdaWorldTex.Picture(chunk, texture, out var has);
            return new TexturePicture
            {
                Width = texture.PictureWidth,
                Height = texture.PictureHeight,
                TextureWidth = texture.Width,
                TextureHeight = texture.Height,
                Rgba = rgba,
                Has = has,
            };
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    public sealed class ImportResult
    {
        public BgdaWorldTex.ReplaceReport Report = new();
        /// <summary>The picture was the one the texture already had: nothing changed.</summary>
        public bool Unchanged;
        /// <summary>How many 128 KB pieces the level sets aside for textures, and how many it needs with this change.</summary>
        public int PoolBefore;
        public int PoolAfter;
    }

    /// <summary>
    /// Gives an element's texture a new picture (see <see cref="BgdaWorldTex.Replace"/>
    /// for <paramref name="rgba"/>). Every element using that texture shows it.
    /// Throws <see cref="InvalidDataException"/> for a chunk this code can't
    /// account for byte for byte, which it therefore won't rewrite.
    /// </summary>
    public ImportResult Import(WorldElementDataInfo info, byte[] rgba)
    {
        var cell = CellOf(info) ?? throw new InvalidDataException("This element's texture cell has no textures.");
        var key = (cell.X, cell.Y);
        var original = Original(cell) ?? throw new InvalidDataException("The texture file is shorter than the level says.");
        if (!_chunks.TryGetValue(key, out var current))
        {
            current = original;
            var problem = BgdaWorldTex.Verify(current);
            if (problem != null)
            {
                throw new InvalidDataException("This texture's chunk isn't laid out the way the stock files are, so it is left alone. " + problem);
            }
        }

        var replaced = BgdaWorldTex.Replace(current, info.TextureNumber, rgba, out var report);
        var result = new ImportResult { Report = report, PoolBefore = _pool, Unchanged = replaced.AsSpan().SequenceEqual(current) };
        if (!result.Unchanged)
        {
            var chunks = new Dictionary<(int X, int Y), byte[]>(_chunks);
            if (replaced.AsSpan().SequenceEqual(original)) chunks.Remove(key);
            else chunks[key] = replaced;
            _chunks = chunks;
        }

        result.PoolAfter = Math.Max(_pool, BgdaWorldTex.PoolNeeded(_cells.Select(c => new BgdaWorldTex.Cell
        {
            X = c.X,
            Y = c.Y,
            Size = _chunks.TryGetValue((c.X, c.Y), out var changed) ? changed.Length : c.Size,
        }).ToList()));
        return result;
    }

    /// <summary>
    /// The <c>.tex</c> file with every change, and <paramref name="world"/>
    /// (the level about to be saved) with its table pointing into it.
    /// </summary>
    public byte[] Save(byte[] world, out byte[] newWorld, out BgdaWorldTex.RebuildReport report) =>
        BgdaWorldTex.Rebuild(_tex, _cells, _chunks, world, out newWorld, out report);

    /// <summary>
    /// A texture's alpha as a grey level for a paint program: white is alpha 0
    /// (fully lit, or solid), black is alpha 0x80 (black, or clear).
    /// </summary>
    public static byte LightFromAlpha(byte alpha) => (byte)(255 - Math.Min(alpha * 2, 255));

    /// <summary>The alpha a grey level stands for; undoes <see cref="LightFromAlpha"/> exactly.</summary>
    public static byte AlphaFromLight(byte light) => (byte)((256 - light) / 2);
}
