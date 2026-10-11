using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One node of a <see cref="BosWorldKdTree" />, in pre-order (the root is node 0).</summary>
internal sealed class BosWorldKdNode
{
    /// <summary>Byte offset of the node in the world section.</summary>
    public required int Offset { get; init; }

    /// <summary>The u16 tag: bit 15 marks a split, bit 14 a subtree holding a water element, bits 0..11 the axis.</summary>
    public required ushort Tag { get; init; }

    /// <summary>A leaf's element indices (empty on a split).</summary>
    public required IReadOnlyList<ushort> Elements { get; init; }

    /// <summary>A split's <c>+2</c>: the first child's upper bound, in units of 4.</summary>
    public short FirstUpperBound { get; init; }

    /// <summary>A split's <c>+4</c>: the second child's lower bound, in units of 4.</summary>
    public short SecondLowerBound { get; init; }

    /// <summary>A split's <c>+6</c>: the subtree's lowest z, in units of 4.</summary>
    public short ZMin { get; init; }

    /// <summary>A split's <c>+8</c>: the subtree's highest z, in units of 4.</summary>
    public short ZMax { get; init; }

    /// <summary>A split's first child (the node at <c>+12</c>), as a node index; -1 on a leaf.</summary>
    public int FirstChild { get; init; } = -1;

    /// <summary>A split's second child (at <c>+10 + 2 x s16(+10)</c>), as a node index; -1 on a leaf.</summary>
    public int SecondChild { get; init; } = -1;

    /// <summary>True for a leaf (tag bit 15 clear).</summary>
    public bool IsLeaf => (Tag & BosWorldKdTree.SplitBit) == 0;

    /// <summary>A split's axis, 0 x, 1 y, 2 z.</summary>
    public int Axis => Tag & BosWorldKdTree.AxisMask;

    /// <summary>A split's bit 14: the subtree holds a water element.</summary>
    public bool HoldsWater => (Tag & BosWorldKdTree.WaterBit) != 0;

    /// <summary>Bytes the node occupies: 12 for a split, 2 + 2k for a leaf of k elements.</summary>
    public int Length => IsLeaf ? 2 + 2 * Elements.Count : BosWorldKdTree.SplitLength;
}

/// <summary>
///     One split's stored bounds beside the extremes of the element boxes below it, so the bound rule (and its rival)
///     can be checked. Extremes over an empty child are NaN and the matching rule holds vacuously.
/// </summary>
internal sealed class BosWorldKdSplit
{
    /// <summary>The split's node index.</summary>
    public required int Node { get; init; }

    /// <summary>The split's axis.</summary>
    public required int Axis { get; init; }

    /// <summary>The stored bounds, in units of 4.</summary>
    public required short FirstUpperBound { get; init; }

    /// <summary>The stored second-child lower bound, in units of 4.</summary>
    public required short SecondLowerBound { get; init; }

    /// <summary>The stored subtree z range, in units of 4.</summary>
    public required short ZMin { get; init; }

    /// <summary>The stored subtree z maximum, in units of 4.</summary>
    public required short ZMax { get; init; }

    /// <summary>The first child's smallest box minimum on the axis.</summary>
    public required float FirstChildMin { get; init; }

    /// <summary>The first child's largest box maximum on the axis.</summary>
    public required float FirstChildMax { get; init; }

    /// <summary>The second child's smallest box minimum on the axis.</summary>
    public required float SecondChildMin { get; init; }

    /// <summary>The subtree's smallest box minimum z.</summary>
    public required float SubtreeZMin { get; init; }

    /// <summary>The subtree's largest box maximum z.</summary>
    public required float SubtreeZMax { get; init; }

    /// <summary>True when the subtree holds an element with the water flag.</summary>
    public required bool SubtreeHoldsWater { get; init; }

    /// <summary>The split's tag bit 14.</summary>
    public required bool WaterBit { get; init; }

    /// <summary>
    ///     ⚑ THE BOUND RULE (spec 11 [C][M]): every box of the first child ends at or below 4 x <c>+2</c> on the axis,
    ///     every box of the second child starts at or above 4 x <c>+4</c>, and every box of the subtree lies inside
    ///     4 x [<c>+6</c>, <c>+8</c>] in z. Holds on all 20,173 PS2 and 19,264 Xbox splits (census_worlds.py).
    /// </summary>
    public bool HoldsBounds =>
        (float.IsNaN(FirstChildMax) || FirstChildMax <= 4 * FirstUpperBound) &&
        (float.IsNaN(SecondChildMin) || SecondChildMin >= 4 * SecondLowerBound) &&
        (float.IsNaN(SubtreeZMin) || (SubtreeZMin >= 4 * ZMin && SubtreeZMax <= 4 * ZMax));

    /// <summary>
    ///     True when every stored bound is the extreme rounded outward to a multiple of 4: <c>+2</c> =
    ///     ceil(first max / 4), <c>+4</c> = floor(second min / 4), <c>+6</c> = floor(z min / 4), <c>+8</c> =
    ///     ceil(z max / 4). Measured on every retail split of both discs; an observation, not a gate.
    /// </summary>
    public bool IsTight =>
        !float.IsNaN(FirstChildMax) && !float.IsNaN(SecondChildMin) && !float.IsNaN(SubtreeZMin) &&
        (int)Math.Ceiling(FirstChildMax / 4.0) == FirstUpperBound &&
        (int)Math.Floor(SecondChildMin / 4.0) == SecondLowerBound &&
        (int)Math.Floor(SubtreeZMin / 4.0) == ZMin &&
        (int)Math.Ceiling(SubtreeZMax / 4.0) == ZMax;

    /// <summary>
    ///     ⛔ The RIVAL reading the plan names as the control: the first child's bound tested against the child's
    ///     MINIMUM (every first-child box starting at or above 4 x <c>+2</c>). Holds on 0 retail splits.
    /// </summary>
    public bool FirstBoundIsFirstChildMinimum => float.IsNaN(FirstChildMin) || FirstChildMin >= 4 * FirstUpperBound;

    /// <summary>True when tag bit 14 equals "the subtree holds a water element" (spec 11).</summary>
    public bool WaterBitAgrees => WaterBit == SubtreeHoldsWater;
}

/// <summary>
///     The world's kd-tree (header <c>+0x04</c>; docs/formats/bos-level-worlds.md section 11). A node opens with a u16
///     tag; bit 15 clear is a leaf (a count k and k u16 element indices), bit 15 set a 12-byte split whose first child
///     follows at <c>+12</c> and whose second child sits at <c>+10 + 2 x s16(+10)</c>.
///     <para>
///         ⚑ Measured (census_worlds.py, 2026-10-11): every element sits in exactly one leaf (81,291 PS2, 78,167
///         Xbox), the nodes tile their extent with no gap on 54 + 53 worlds, the deepest node is at depth 14, and the
///         bound rule and the bit-14 rule hold on every split (<see cref="BosWorldKdSplit" />). Membership and bounds are
///         REPORTED here, not refused: a renderer that does not cull can ignore the tree (spec 11). What IS refused is a
///         structure that cannot be walked safely: a node outside the section, a node reached twice, an axis other than
///         0, 1 or 2, a leaf index past the element count, or a path deeper than <see cref="MaxDepth" />.
///     </para>
/// </summary>
internal sealed class BosWorldKdTree
{
    /// <summary>Tag bit 15: a split.</summary>
    public const int SplitBit = 0x8000;

    /// <summary>Tag bit 14: the subtree holds a water element.</summary>
    public const int WaterBit = 0x4000;

    /// <summary>Tag bits 0..11: the split axis.</summary>
    public const int AxisMask = 0x0FFF;

    /// <summary>Bytes per split node.</summary>
    public const int SplitLength = 12;

    /// <summary>Deepest path walked; the retail trees reach 14.</summary>
    public const int MaxDepth = 64;

    /// <summary>The nodes in pre-order; node 0 is the root.</summary>
    public required IReadOnlyList<BosWorldKdNode> Nodes { get; init; }

    /// <summary>For each element, the node index of the (first) leaf naming it, or -1.</summary>
    public required IReadOnlyList<int> LeafOfElement { get; init; }

    /// <summary>Elements no leaf names (0 on every retail world).</summary>
    public required int ElementsInNoLeaf { get; init; }

    /// <summary>Elements more than one leaf names (0 on every retail world).</summary>
    public required int ElementsInSeveralLeaves { get; init; }

    /// <summary>Every split, in pre-order, with its bounds and the box extremes below it.</summary>
    public required IReadOnlyList<BosWorldKdSplit> Splits { get; init; }

    /// <summary>The lowest node offset.</summary>
    public required int Start { get; init; }

    /// <summary>One past the last byte of the highest node.</summary>
    public required int End { get; init; }

    /// <summary>True when the nodes, sorted by offset, cover [<see cref="Start" />, <see cref="End" />) exactly.</summary>
    public required bool TilesItsExtent { get; init; }

    /// <summary>Walks the tree from <paramref name="rootOffset" />, reporting why rather than throwing.</summary>
    public static bool TryRead(ReadOnlySpan<byte> section, int rootOffset, IReadOnlyList<BosWorldElement> elements,
        string name, out BosWorldKdTree tree, out string error)
    {
        ArgumentNullException.ThrowIfNull(elements);
        tree = null!;
        if (!TryWalk(section, rootOffset, elements.Count, name, out var raw, out error))
        {
            return false;
        }

        var indexOf = new Dictionary<int, int>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            indexOf[raw[i].Offset] = i;
        }

        var nodes = new BosWorldKdNode[raw.Count];
        for (var i = 0; i < raw.Count; i++)
        {
            var r = raw[i];
            nodes[i] = new BosWorldKdNode
            {
                Offset = r.Offset,
                Tag = r.Tag,
                Elements = r.Elements,
                FirstUpperBound = r.Bounds.FirstUpper,
                SecondLowerBound = r.Bounds.SecondLower,
                ZMin = r.Bounds.ZMin,
                ZMax = r.Bounds.ZMax,
                FirstChild = r.FirstOffset < 0 ? -1 : indexOf[r.FirstOffset],
                SecondChild = r.SecondOffset < 0 ? -1 : indexOf[r.SecondOffset]
            };
        }

        var leafOf = new int[elements.Count];
        var appearances = new int[elements.Count];
        Array.Fill(leafOf, -1);
        for (var i = 0; i < nodes.Length; i++)
        {
            foreach (var element in nodes[i].Elements)
            {
                if (appearances[element] == 0)
                {
                    leafOf[element] = i;
                }

                appearances[element]++;
            }
        }

        var none = 0;
        var several = 0;
        foreach (var count in appearances)
        {
            if (count == 0)
            {
                none++;
            }
            else if (count > 1)
            {
                several++;
            }
        }

        var (start, end, tiles) = Extent(nodes);
        tree = new BosWorldKdTree
        {
            Nodes = nodes,
            LeafOfElement = leafOf,
            ElementsInNoLeaf = none,
            ElementsInSeveralLeaves = several,
            Splits = BuildSplits(nodes, elements),
            Start = start,
            End = end,
            TilesItsExtent = tiles
        };
        error = string.Empty;
        return true;
    }

    private static bool TryWalk(ReadOnlySpan<byte> section, int rootOffset, int elementCount, string name,
        out List<RawNode> nodes, out string error)
    {
        nodes = [];
        var visited = new HashSet<int>();
        var stack = new Stack<(int Offset, int Depth)>();
        stack.Push((rootOffset, 1));
        while (stack.Count > 0)
        {
            var (at, depth) = stack.Pop();
            if (depth > MaxDepth)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: the kd-tree runs deeper than {MaxDepth} nodes at {at}.");
                return false;
            }

            if (at < 0 || at > section.Length - 2 || !visited.Add(at))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: kd node offset {at} is outside the {section.Length}-byte section or reached twice.");
                return false;
            }

            var tag = BinaryPrimitives.ReadUInt16LittleEndian(section[at..]);
            if ((tag & SplitBit) == 0)
            {
                if (!TryReadLeaf(section, at, tag, elementCount, name, out var leaf, out error))
                {
                    return false;
                }

                nodes.Add(leaf);
                continue;
            }

            if (at > section.Length - SplitLength || (tag & AxisMask) > 2)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: kd split at {at} (tag 0x{tag:X4}) does not fit or names no axis.");
                return false;
            }

            var second = at + 10 + 2 * BinaryPrimitives.ReadInt16LittleEndian(section[(at + 10)..]);
            var bounds = new SplitBounds(
                BinaryPrimitives.ReadInt16LittleEndian(section[(at + 2)..]),
                BinaryPrimitives.ReadInt16LittleEndian(section[(at + 4)..]),
                BinaryPrimitives.ReadInt16LittleEndian(section[(at + 6)..]),
                BinaryPrimitives.ReadInt16LittleEndian(section[(at + 8)..]));
            nodes.Add(new RawNode(at, tag, [], bounds, at + SplitLength, second));

            // Second pushed first, so the first child's subtree is walked next: the list stays in pre-order.
            stack.Push((second, depth + 1));
            stack.Push((at + SplitLength, depth + 1));
        }

        error = string.Empty;
        return true;
    }

    private static bool TryReadLeaf(ReadOnlySpan<byte> section, int at, ushort count, int elementCount, string name,
        out RawNode leaf, out string error)
    {
        leaf = default;
        if (at + 2 + 2L * count > section.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: the {count}-element kd leaf at {at} runs past the section.");
            return false;
        }

        var indices = new ushort[count];
        for (var k = 0; k < count; k++)
        {
            indices[k] = BinaryPrimitives.ReadUInt16LittleEndian(section[(at + 2 + 2 * k)..]);
            if (indices[k] >= elementCount)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: the kd leaf at {at} names element {indices[k]} of {elementCount}.");
                return false;
            }
        }

        leaf = new RawNode(at, count, indices, default, -1, -1);
        error = string.Empty;
        return true;
    }

    /// <summary>Box extremes per subtree, children before parents (reverse pre-order), then one record per split.</summary>
    private static List<BosWorldKdSplit> BuildSplits(BosWorldKdNode[] nodes, IReadOnlyList<BosWorldElement> elements)
    {
        var extremes = new Extremes[nodes.Length];
        for (var i = nodes.Length - 1; i >= 0; i--)
        {
            var node = nodes[i];
            var e = Extremes.Empty;
            if (node.IsLeaf)
            {
                foreach (var index in node.Elements)
                {
                    e = e.With(elements[index]);
                }
            }
            else
            {
                e = extremes[node.FirstChild].Merge(extremes[node.SecondChild]);
            }

            extremes[i] = e;
        }

        var splits = new List<BosWorldKdSplit>();
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            if (node.IsLeaf)
            {
                continue;
            }

            var first = extremes[node.FirstChild];
            var second = extremes[node.SecondChild];
            var all = extremes[i];
            splits.Add(new BosWorldKdSplit
            {
                Node = i,
                Axis = node.Axis,
                FirstUpperBound = node.FirstUpperBound,
                SecondLowerBound = node.SecondLowerBound,
                ZMin = node.ZMin,
                ZMax = node.ZMax,
                FirstChildMin = first.Min(node.Axis),
                FirstChildMax = first.Max(node.Axis),
                SecondChildMin = second.Min(node.Axis),
                SubtreeZMin = all.Min(2),
                SubtreeZMax = all.Max(2),
                SubtreeHoldsWater = all.HasWater,
                WaterBit = node.HoldsWater
            });
        }

        return splits;
    }

    private static (int Start, int End, bool Tiles) Extent(BosWorldKdNode[] nodes)
    {
        var spans = new (int Start, int End)[nodes.Length];
        for (var i = 0; i < nodes.Length; i++)
        {
            spans[i] = (nodes[i].Offset, nodes[i].Offset + nodes[i].Length);
        }

        Array.Sort(spans);
        var tiles = true;
        var end = spans[0].Start;
        foreach (var (start, stop) in spans)
        {
            if (start != end)
            {
                tiles = false;
            }

            end = Math.Max(end, stop);
        }

        return (spans[0].Start, end, tiles);
    }

    /// <summary>A split's four stored bounds, in units of 4 (all zero on a leaf).</summary>
    private readonly record struct SplitBounds(short FirstUpper, short SecondLower, short ZMin, short ZMax);

    /// <summary>A node as read, children still addressed by offset (-1 on a leaf).</summary>
    private readonly record struct RawNode(
        int Offset,
        ushort Tag,
        ushort[] Elements,
        SplitBounds Bounds,
        int FirstOffset,
        int SecondOffset);

    /// <summary>Running box extremes of a subtree; NaN until an element is added.</summary>
    private readonly record struct Extremes(
        float MinX,
        float MinY,
        float MinZ,
        float MaxX,
        float MaxY,
        float MaxZ,
        bool HasWater)
    {
        public static Extremes Empty =>
            new(float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, false);

        public float Min(int axis)
        {
            return axis switch
            {
                0 => MinX,
                1 => MinY,
                _ => MinZ
            };
        }

        public float Max(int axis)
        {
            return axis switch
            {
                0 => MaxX,
                1 => MaxY,
                _ => MaxZ
            };
        }

        public Extremes With(BosWorldElement element)
        {
            return new Extremes(
                Low(MinX, element.BoundsMin.X), Low(MinY, element.BoundsMin.Y), Low(MinZ, element.BoundsMin.Z),
                High(MaxX, element.BoundsMax.X), High(MaxY, element.BoundsMax.Y), High(MaxZ, element.BoundsMax.Z),
                HasWater || element.IsWater);
        }

        public Extremes Merge(Extremes other)
        {
            return new Extremes(
                Low(MinX, other.MinX), Low(MinY, other.MinY), Low(MinZ, other.MinZ),
                High(MaxX, other.MaxX), High(MaxY, other.MaxY), High(MaxZ, other.MaxZ),
                HasWater || other.HasWater);
        }

        /// <summary>The smaller value, NaN standing for "no value yet".</summary>
        private static float Low(float a, float b)
        {
            if (float.IsNaN(a))
            {
                return b;
            }

            return float.IsNaN(b) ? a : Math.Min(a, b);
        }

        /// <summary>The larger value, NaN standing for "no value yet".</summary>
        private static float High(float a, float b)
        {
            if (float.IsNaN(a))
            {
                return b;
            }

            return float.IsNaN(b) ? a : Math.Max(a, b);
        }
    }
}
