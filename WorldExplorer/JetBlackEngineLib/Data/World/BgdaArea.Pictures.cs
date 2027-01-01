namespace JetBlackEngineLib.Data.World;

/// <summary>A level's pictures without the parts nobody can see (see <c>BgdaWorldTex.Shown.cs</c> for why that matters).</summary>
public sealed partial class BgdaArea
{
    /// <summary>What <see cref="LeaveOutUnseen"/> found and did. A block is 16 x 16 pixels.</summary>
    public sealed class UnseenReport
    {
        /// <summary>The level's pictures, and their blocks before.</summary>
        public int Pictures;
        public int Blocks;

        /// <summary>The pictures that had blocks no piece shows, and those blocks, left out now.</summary>
        public int Trimmed;
        public int LeftOut;

        /// <summary>Pictures kept whole: they repeat across a piece, or a piece near them has a picture that couldn't be told.</summary>
        public int Kept;
    }

    /// <summary>
    /// Leaves out every block of the level's pictures that no piece shows. The game unpacks whatever a picture has before
    /// it draws the piece, so the empty parts of a picture make the piece appear late. The original's levels have none.
    /// Pieces, and the parts of the pictures they show, stay as they are to the bit.
    /// </summary>
    public UnseenReport LeaveOutUnseen()
    {
        var report = new UnseenReport();
        var users = Textures.GroupBy(t => t.Value, t => t.Key).ToDictionary(g => g.Key, g => g.ToList());
        var untold = World.Elements.Where(e => e.Model == null && e.Mesh.Length > 0 && !Textures.ContainsKey(e))
            .Select(e => (e.TexCell % 100, e.TexCell / 100)).ToHashSet();
        foreach (var (cell, state) in _cells)
        foreach (var texture in state.Textures)
        {
            report.Pictures++;
            report.Blocks += texture.Texture.Blocks.Count;
            if (!users.TryGetValue(texture, out var pieces)) continue; // nobody's: saving leaves it out whole
            var shown = untold.Contains(cell)
                ? null
                : BgdaWorldTex.ShownBlocks(pieces.SelectMany(e => BgdaPieceMesh.Triangles(e.Mesh)), texture.Texture.Width, texture.Texture.Height);
            if (shown == null || shown.Count == 0)
            {
                report.Kept++;
                continue;
            }

            var kept = BgdaWorldTex.Keep(texture.Texture, shown);
            if (ReferenceEquals(kept, texture.Texture)) continue;
            report.Trimmed++;
            report.LeftOut += texture.Texture.Blocks.Count - kept.Blocks.Count;
            texture.Texture = kept;
            texture.Origin += ":" + string.Join(",", kept.Rects.Select(r => $"{r.X0}.{r.Y0}.{r.X1}.{r.Y1}"));
            state.Changed = true;
        }

        return report;
    }
}
