using static JetBlackEngineLib.Data.World.BgdaWorldCollision;

namespace JetBlackEngineLib.Data.World;

/// <summary>
/// The kd-tree of element indices at header +0x04 of a Dark Alliance <c>.world</c>. It is what the game draws
/// from (FUN_0014c5d8) and finds water with (FUN_0014c050): an element in no leaf is never drawn, and one whose
/// bounds leave its leaf's box can vanish when only its new place is in view.
///
/// <para>The tree is u16 words. A node is <c>0x8000 | axis</c> (0 = X, 1 = Y, 2 = Z), the first child's greatest value
/// on that axis ÷ 4, the second child's least ÷ 4, the node's least and greatest Z ÷ 4, and the offset in words
/// from that sixth word to the second child; the first child follows the node. A leaf is a count and that many
/// element indices. Checked against every element's bounds in all 53 stock levels; 13 of them split some nodes by
/// height (68 in all).</para>
///
/// <para>A node with water anywhere below it also carries <see cref="WaterBelow"/>. The game draws without it, but
/// looks for water (the rings a fountain's jet makes, a hero's wading and splashes) down marked nodes only, so water
/// under an unmarked node is drawn and never moves. In all 53 stock levels exactly the nodes with water below have
/// it.</para>
/// </summary>
public static class BgdaWorldTree
{
    /// <summary>The most elements a rebuilt leaf holds while it can still be split (stock leaves hold up to 27).</summary>
    public const int LeafSize = 8;

    /// <summary>
    /// The deepest a rebuilt tree goes. The game walks the tree with a stack of 16 (FUN_0014c050); the deepest
    /// stock tree seen is 12.
    /// </summary>
    public const int MaxDepth = 12;

    /// <summary>The bit of a node's first word that says there is water somewhere below the node.</summary>
    public const int WaterBelow = 0x4000;

    private const int DeepestWalk = 64;

    /// <summary>What <see cref="Describe"/> found in a tree.</summary>
    public sealed class Shape
    {
        public int Nodes { get; internal set; }
        public int Leaves { get; internal set; }
        public int Depth { get; internal set; }
        public int LargestLeaf { get; internal set; }

        /// <summary>Nodes with water below them that don't say so (<see cref="WaterBelow"/>).</summary>
        public int NodesMissingWater { get; internal set; }

        /// <summary>Nodes that say there is water below them when there is none.</summary>
        public int NodesWithoutWater { get; internal set; }

        /// <summary>Every element index in a leaf, in the order met (an element may be in one leaf only).</summary>
        public List<int> Elements { get; } = new();

        /// <summary>What is wrong: empty for a tree the game can use.</summary>
        public List<string> Problems { get; } = new();
    }

    /// <summary>
    /// Walks the tree of <paramref name="world"/> and checks it against the element array: every index in range
    /// and in one leaf only, every element's bounds inside each box above it, and the nodes above water, and no
    /// others, marked.
    /// </summary>
    public static Shape Describe(byte[] world)
    {
        var shape = new Shape();
        int count = Get32(world, 0x00), array = Get32(world, 0x24), root = Get32(world, 0x04);
        if (root <= 0 || root + 2 > world.Length)
        {
            shape.Problems.Add("The tree's offset is outside the file.");
            return shape;
        }

        var seen = new HashSet<int>();
        Walk(world, root, 1, shape, seen, count, array);
        if (shape.NodesMissingWater > 0)
        {
            shape.Problems.Add($"{shape.NodesMissingWater} nodes have water below them but don't say so: that water never ripples or splashes (saving a change from the Level view in this version puts it right).");
        }

        if (shape.NodesWithoutWater > 0)
        {
            shape.Problems.Add($"{shape.NodesWithoutWater} nodes say there is water below them, but there is none.");
        }

        return shape;
    }

    /// <summary>
    /// Sets <see cref="WaterBelow"/> in <paramref name="world"/> on the nodes with water below them and clears it on the
    /// others. Levels saved by WorldExplorer before it knew of the mark have none.
    /// </summary>
    /// <returns>How many nodes were changed: none in a stock level.</returns>
    public static int MarkWater(byte[] world)
    {
        int count = Get32(world, 0x00), array = Get32(world, 0x24), changed = 0;

        bool Mark(int offset, int depth)
        {
            if (offset <= 0 || offset + 2 > world.Length || depth > DeepestWalk) return false;
            var head = (ushort)Get16(world, offset);
            if ((head & 0x8000) == 0)
            {
                for (var k = 0; k < head && offset + 4 + k * 2 <= world.Length; k++)
                {
                    var index = (ushort)Get16(world, offset + 2 + k * 2);
                    if (index < count && IsWater(new RawElement(world, array + index * ElementSize))) return true;
                }

                return false;
            }

            if (offset + 12 > world.Length) return false;
            var first = Mark(offset + 12, depth + 1);
            var second = Mark(offset + 10 + Get16(world, offset + 10) * 2, depth + 1);
            var marked = first || second ? head | WaterBelow : head & ~WaterBelow;
            if (marked != head)
            {
                Put16(world, offset, (short)marked);
                changed++;
            }

            return first || second;
        }

        Mark(Get32(world, 0x04), 1);
        return changed;
    }

    private static bool IsWater(in RawElement element) => (element.Flags & BgdaWater.Flag) != 0;

    // Returns the elements under the node at `offset`.
    private static List<int> Walk(byte[] world, int offset, int depth, Shape shape, HashSet<int> seen, int count,
        int array)
    {
        var under = new List<int>();
        if (offset < 0 || offset + 2 > world.Length || depth > DeepestWalk)
        {
            shape.Problems.Add($"A node at 0x{offset:X} is outside the file or too deep.");
            return under;
        }

        shape.Depth = Math.Max(shape.Depth, depth);
        var head = (ushort)Get16(world, offset);
        if ((head & 0x8000) == 0)
        {
            shape.Leaves++;
            shape.LargestLeaf = Math.Max(shape.LargestLeaf, head);
            if (offset + 2 + head * 2 > world.Length)
            {
                shape.Problems.Add($"A leaf at 0x{offset:X} runs past the end of the file.");
                return under;
            }

            for (var k = 0; k < head; k++)
            {
                var index = (ushort)Get16(world, offset + 2 + k * 2);
                if (index >= count) shape.Problems.Add($"Leaf at 0x{offset:X} names element {index} of {count}.");
                else if (!seen.Add(index)) shape.Problems.Add($"Element {index} is in two leaves.");
                else
                {
                    under.Add(index);
                    shape.Elements.Add(index);
                }
            }

            return under;
        }

        shape.Nodes++;
        if (offset + 12 > world.Length)
        {
            shape.Problems.Add($"A node at 0x{offset:X} runs past the end of the file.");
            return under;
        }

        var axis = head & 0xFFF;
        if (axis > 2) shape.Problems.Add($"A node at 0x{offset:X} splits on axis {axis}.");
        int firstMax = Get16(world, offset + 2) * 4, secondMin = Get16(world, offset + 4) * 4;
        int minZ = Get16(world, offset + 6) * 4, maxZ = Get16(world, offset + 8) * 4;
        var first = Walk(world, offset + 12, depth + 1, shape, seen, count, array);
        var second = Walk(world, offset + 10 + Get16(world, offset + 10) * 2, depth + 1, shape, seen, count, array);

        const float slack = 4.01f;     // the tree's numbers are whole multiples of 4
        foreach (var i in first)
        {
            var e = new RawElement(world, array + i * ElementSize);
            if ((axis == 0 ? e.MaxX : axis == 1 ? e.MaxY : e.MaxZ) > firstMax + slack)
                shape.Problems.Add($"Element {i} reaches past its node's first box (node 0x{offset:X}).");
        }

        foreach (var i in second)
        {
            var e = new RawElement(world, array + i * ElementSize);
            if ((axis == 0 ? e.MinX : axis == 1 ? e.MinY : e.MinZ) < secondMin - slack)
                shape.Problems.Add($"Element {i} reaches past its node's second box (node 0x{offset:X}).");
        }

        under.AddRange(first);
        under.AddRange(second);
        var water = under.Any(i => IsWater(new RawElement(world, array + i * ElementSize)));
        if (water && (head & WaterBelow) == 0) shape.NodesMissingWater++;
        if (!water && (head & WaterBelow) != 0) shape.NodesWithoutWater++;
        foreach (var i in under)
        {
            var e = new RawElement(world, array + i * ElementSize);
            if (e.MinZ < minZ - slack || e.MaxZ > maxZ + slack)
                shape.Problems.Add($"Element {i} is outside its node's height (node 0x{offset:X}).");
        }

        return under;
    }

    /// <summary>
    /// Builds a tree over <paramref name="elements"/> (indices into the world's element array, whose bounds are
    /// read from <paramref name="world"/>) and returns its words. Splits at the median of the elements' centres
    /// along the wider axis.
    /// </summary>
    public static byte[] Build(byte[] world, IReadOnlyList<int> elements)
    {
        var array = Get32(world, 0x24);
        var items = elements.Select(i => (Index: i, Raw: new RawElement(world, array + i * ElementSize))).ToList();
        var words = new List<ushort>();
        Emit(items, 1, words);
        var bytes = new byte[words.Count * 2];
        for (var i = 0; i < words.Count; i++)
        {
            bytes[i * 2] = (byte)words[i];
            bytes[i * 2 + 1] = (byte)(words[i] >> 8);
        }

        return bytes;
    }

    private static void Emit(List<(int Index, RawElement Raw)> items, int depth, List<ushort> words)
    {
        var axis = 0;
        var splittable = items.Count > LeafSize && depth < MaxDepth;
        if (splittable)
        {
            double Centre(RawElement e, int a) => a == 0 ? (e.MinX + (double)e.MaxX) / 2 : (e.MinY + (double)e.MaxY) / 2;
            double spanX = items.Max(t => Centre(t.Raw, 0)) - items.Min(t => Centre(t.Raw, 0));
            double spanY = items.Max(t => Centre(t.Raw, 1)) - items.Min(t => Centre(t.Raw, 1));
            axis = spanY > spanX ? 1 : 0;
            if (Math.Max(spanX, spanY) <= 0) splittable = false;      // all in one spot: nothing to split on
            else items = items.OrderBy(t => Centre(t.Raw, axis)).ThenBy(t => t.Index).ToList();
        }

        if (!splittable)
        {
            words.Add((ushort)items.Count);
            foreach (var index in items.Select(t => t.Index).OrderBy(i => i)) words.Add((ushort)index);
            return;
        }

        var half = items.Count / 2;
        var first = items.GetRange(0, half);
        var second = items.GetRange(half, items.Count - half);
        var firstMax = first.Max(t => axis == 0 ? t.Raw.MaxX : t.Raw.MaxY);
        var secondMin = second.Min(t => axis == 0 ? t.Raw.MinX : t.Raw.MinY);

        words.Add((ushort)(0x8000 | axis | (items.Any(t => IsWater(t.Raw)) ? WaterBelow : 0)));
        words.Add((ushort)Quarter(Math.Ceiling(firstMax / 4.0)));
        words.Add((ushort)Quarter(Math.Floor(secondMin / 4.0)));
        words.Add((ushort)Quarter(Math.Floor(items.Min(t => t.Raw.MinZ) / 4.0)));
        words.Add((ushort)Quarter(Math.Ceiling(items.Max(t => t.Raw.MaxZ) / 4.0)));
        var jump = words.Count;
        words.Add(0);
        Emit(first, depth + 1, words);
        words[jump] = (ushort)(short)(words.Count - jump);
        Emit(second, depth + 1, words);
    }

    private static short Quarter(double value) => (short)Math.Clamp(value, short.MinValue, short.MaxValue);

    /// <summary>
    /// The elements whose bounds touch a box, found the way the game does (FUN_0014c050, without its water test):
    /// down the tree by each node's two boxes, then each leaf element's own bounds.
    /// </summary>
    public static List<int> Query(byte[] world, float minX, float minY, float maxX, float maxY)
    {
        var found = new List<int>();
        int array = Get32(world, 0x24), count = Get32(world, 0x00);
        var stack = new Stack<int>();
        stack.Push(Get32(world, 0x04));
        while (stack.Count > 0)
        {
            var offset = stack.Pop();
            var head = (ushort)Get16(world, offset);
            if ((head & 0x8000) == 0)
            {
                for (var k = 0; k < head; k++)
                {
                    var index = (ushort)Get16(world, offset + 2 + k * 2);
                    if (index >= count) continue;
                    var e = new RawElement(world, array + index * ElementSize);
                    if (e.MinX <= maxX && minX <= e.MaxX && e.MinY <= maxY && minY <= e.MaxY) found.Add(index);
                }

                continue;
            }

            var axis = head & 0xFFF;
            float low = axis == 0 ? minX : minY, high = axis == 0 ? maxX : maxY;
            var byHeight = axis == 2;      // the box has no height, so what such a node splits is all in reach
            if (byHeight || low <= Get16(world, offset + 2) * 4) stack.Push(offset + 12);
            if (byHeight || Get16(world, offset + 4) * 4 <= high) stack.Push(offset + 10 + Get16(world, offset + 10) * 2);
        }

        found.Sort();
        return found;
    }
}
