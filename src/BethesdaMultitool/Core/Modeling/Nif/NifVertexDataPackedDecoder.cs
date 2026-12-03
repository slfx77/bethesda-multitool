using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Decodes a packed BSVertexDataSSE or BSVertexData array (<see cref="NifPackedStructArray" />) in columns: the
///     fields the attribute bits name are looked up once in the array's learned layout, in the order and with the
///     checks <see cref="NifVertexDataTreeDecoder" /> applies to each vertex, and each field is then read for every
///     vertex in one strided pass over the stored bytes (<see cref="BsVertexColumns" />). The streams are identical, bit
///     for bit, to the element-by-element decode of the same bytes.
/// </summary>
/// <remarks>
///     Every element of a packed array has the layout of element 0, so a field that did not decode as the tree decoder
///     expects is refused for vertex 0 with the tree decoder's message, the vertex it would have refused first. The
///     weight counts add each vertex's four weights in lane order, as the tree decoder does, so the float sums match.
///     Cancellation is observed before the first vertex and every 4096 vertices.
/// </remarks>
internal static class NifVertexDataPackedDecoder
{
    private const int ChunkVertices = 4096;

    private enum ColumnKind
    {
        Single,
        Half,
        Unit
    }

    /// <summary>Decodes every vertex of a packed array (see the type remarks).</summary>
    /// <param name="block">The block holding the array (named by the corrupt-input refusals).</param>
    /// <param name="vertexData">The packed elements.</param>
    /// <param name="attributes">The descriptor's attribute bits.</param>
    /// <param name="fallout4">True at the Fallout 4 and Fallout 76 keys.</param>
    /// <param name="cancellationToken">Observed per 4096 vertices.</param>
    /// <exception cref="InvalidDataException">A field the attributes name did not decode as expected.</exception>
    public static NifVertexDataStreams Decode(NifDecodedBlock block, NifPackedStructArray vertexData, int attributes,
        bool fallout4, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(vertexData);
        var count = vertexData.Count;
        var streams = NifVertexDataStreams.Allocate(count, attributes, fallout4);
        if (count == 0)
        {
            streams.Complete(0, 0, 0);
            return streams;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var floats = new List<FloatColumn>();
        var bytes = new List<ByteColumn>();
        var weightOffsets = Plan(block, vertexData.Layout.Root, streams, floats, bytes);
        var stride = vertexData.Layout.Stride;
        var run = vertexData.Bytes.Span;
        var scratch = weightOffsets is not null && streams.LaneWeights is null
            ? new float[Math.Min(count, ChunkVertices) * 4]
            : null;
        int weightSumNotOne = 0, nonZeroSlot3 = 0, nonFiniteWeights = 0;
        for (var first = 0; first < count; first += ChunkVertices)
        {
            if (first > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var vertices = Math.Min(ChunkVertices, count - first);
            var chunk = run.Slice(first * stride, vertices * stride);
            foreach (var column in floats)
            {
                ReadFloats(column, chunk, stride, vertices, first);
            }

            foreach (var column in bytes)
            {
                BsVertexColumns.Bytes(chunk, column.Offset, stride, vertices,
                    column.Target.AsSpan(first * column.Lanes), column.Lanes, column.Lane);
            }

            if (weightOffsets is null)
            {
                continue;
            }

            var weights = streams.LaneWeights is { } lanes ? lanes.AsSpan(first * 4) : scratch.AsSpan();
            for (var k = 0; k < 4; k++)
            {
                BsVertexColumns.Halves(chunk, weightOffsets[k], stride, vertices, false, weights, 4, k);
            }

            for (var v = 0; v < vertices; v++)
            {
                var sum = 0f;
                var finite = true;
                var slot3 = false;
                for (var k = 0; k < 4; k++)
                {
                    var weight = weights[v * 4 + k];
                    finite &= float.IsFinite(weight);
                    sum += weight;
                    slot3 |= k == 3 && weight != 0f;
                }

                weightSumNotOne += Math.Abs(sum - 1f) > 1e-3f ? 1 : 0;
                nonZeroSlot3 += slot3 ? 1 : 0;
                nonFiniteWeights += finite ? 0 : 1;
            }
        }

        streams.Complete(weightSumNotOne, nonZeroSlot3, nonFiniteWeights);
        return streams;
    }

    /// <summary>
    ///     The columns to read, found in the tree decoder's per-vertex order with its checks for vertex 0; the Bone
    ///     Weights' four offsets when the shape is skinned, else null.
    /// </summary>
    private static int[]? Plan(NifDecodedBlock block, NifPackedStructNode root, NifVertexDataStreams streams,
        List<FloatColumn> floats, List<ByteColumn> bytes)
    {
        if (streams.Positions is { } positions)
        {
            var vector = StructField(block, root, "Vertex");
            floats.Add(Scalar(block, vector, "x", positions, 3, 0));
            floats.Add(Scalar(block, vector, "y", positions, 3, 1));
            floats.Add(Scalar(block, vector, "z", positions, 3, 2));
        }

        if (streams.BitangentX is { } bitangentX)
        {
            floats.Add(Scalar(block, root, "Bitangent X", bitangentX, 1, 0));
        }

        if (streams.TexCoords is { } texCoords)
        {
            var uv = StructField(block, root, "UV");
            floats.Add(new FloatColumn(ColumnKind.Half, Leaf(block, uv, "u", NifValueKind.HalfFloat, "a half float"),
                texCoords, 2, 0));
            floats.Add(new FloatColumn(ColumnKind.Half, Leaf(block, uv, "v", NifValueKind.HalfFloat, "a half float"),
                texCoords, 2, 1));
        }

        if (streams.Normals is { } normals)
        {
            ByteTriple(block, root, "Normal", normals, floats);
            floats.Add(new FloatColumn(ColumnKind.Unit, ByteLeaf(block, root, "Bitangent Y"), streams.BitangentYz!, 2,
                0));
        }

        if (streams.Tangents is { } tangents)
        {
            ByteTriple(block, root, "Tangent", tangents, floats);
            floats.Add(new FloatColumn(ColumnKind.Unit, ByteLeaf(block, root, "Bitangent Z"), streams.BitangentYz!, 2,
                1));
        }

        if (streams.Colors is { } colors)
        {
            var color = StructField(block, root, "Vertex Colors");
            bytes.Add(new ByteColumn(ByteLeaf(block, color, "r"), colors, 4, 0));
            bytes.Add(new ByteColumn(ByteLeaf(block, color, "g"), colors, 4, 1));
            bytes.Add(new ByteColumn(ByteLeaf(block, color, "b"), colors, 4, 2));
            bytes.Add(new ByteColumn(ByteLeaf(block, color, "a"), colors, 4, 3));
        }

        int[]? weightOffsets = null;
        if (streams.Skinned)
        {
            weightOffsets = Weights(block, root, streams.LaneBones, bytes);
        }

        if (streams.EyeData is { } eye)
        {
            floats.Add(new FloatColumn(ColumnKind.Single, Leaf(block, root, "Eye Data", NifValueKind.Float, "a float"),
                eye, 1, 0));
        }

        return weightOffsets;
    }

    /// <summary>
    ///     The Bone Weights' four half offsets, after the tree decoder's checks: four Bone Weights, four Bone Indices,
    ///     then each weight a half float. The Bone Indices become byte columns when the lanes are kept.
    /// </summary>
    private static int[] Weights(NifDecodedBlock block, NifPackedStructNode root, byte[]? laneBones,
        List<ByteColumn> bytes)
    {
        if (!root.TryGetField("Bone Weights", out var weights) ||
            weights is not { Kind: NifValueKind.Array, Items.Count: 4 })
        {
            throw NifVertexDataStreams.Shape(block, "Vertex Data", "four Bone Weights", 0);
        }

        if (!root.TryGetField("Bone Indices", out var indices) ||
            indices is not { Kind: NifValueKind.ByteArray, Width: 4 })
        {
            throw NifVertexDataStreams.Shape(block, "Vertex Data", "four Bone Indices", 0);
        }

        var offsets = new int[4];
        for (var k = 0; k < 4; k++)
        {
            if (weights.Items[k].Kind != NifValueKind.HalfFloat)
            {
                throw NifVertexDataStreams.Shape(block, "Vertex Data", "half-float Bone Weights", 0);
            }

            offsets[k] = weights.Items[k].Offset;
        }

        if (laneBones is not null)
        {
            for (var k = 0; k < 4; k++)
            {
                bytes.Add(new ByteColumn(indices.Offset + k, laneBones, 4, k));
            }
        }

        return offsets;
    }

    private static void ReadFloats(FloatColumn column, ReadOnlySpan<byte> chunk, int stride, int vertices, int first)
    {
        var target = column.Target.AsSpan(first * column.Lanes);
        switch (column.Kind)
        {
            case ColumnKind.Single:
                BsVertexColumns.Singles(chunk, column.Offset, stride, vertices, false, target, column.Lanes,
                    column.Lane);
                break;
            case ColumnKind.Half:
                BsVertexColumns.Halves(chunk, column.Offset, stride, vertices, false, target, column.Lanes,
                    column.Lane);
                break;
            default:
                BsVertexColumns.UnitBytes(chunk, column.Offset, stride, vertices, target, column.Lanes, column.Lane);
                break;
        }
    }

    /// <summary>A position component or the bitangent X: a float, or a half float widened exactly.</summary>
    private static FloatColumn Scalar(NifDecodedBlock block, NifPackedStructNode owner, string field, float[] target,
        int lanes, int lane)
    {
        if (owner.TryGetField(field, out var node))
        {
            switch (node.Kind)
            {
                case NifValueKind.Float:
                    return new FloatColumn(ColumnKind.Single, node.Offset, target, lanes, lane);
                case NifValueKind.HalfFloat:
                    return new FloatColumn(ColumnKind.Half, node.Offset, target, lanes, lane);
            }
        }

        throw NifVertexDataStreams.Shape(block, field, "a float or half float", 0);
    }

    /// <summary>A normal or tangent: three normbytes.</summary>
    private static void ByteTriple(NifDecodedBlock block, NifPackedStructNode owner, string field, float[] target,
        List<FloatColumn> floats)
    {
        var vector = StructField(block, owner, field);
        floats.Add(new FloatColumn(ColumnKind.Unit, ByteLeaf(block, vector, "x"), target, 3, 0));
        floats.Add(new FloatColumn(ColumnKind.Unit, ByteLeaf(block, vector, "y"), target, 3, 1));
        floats.Add(new FloatColumn(ColumnKind.Unit, ByteLeaf(block, vector, "z"), target, 3, 2));
    }

    private static NifPackedStructNode StructField(NifDecodedBlock block, NifPackedStructNode owner, string field)
    {
        return owner.TryGetField(field, out var node) && node.Kind == NifValueKind.Struct
            ? node
            : throw NifVertexDataStreams.Shape(block, field, "a struct", 0);
    }

    /// <summary>The offset of a one-byte integer leaf, as the tree decoder's byte check accepts it.</summary>
    private static int ByteLeaf(NifDecodedBlock block, NifPackedStructNode owner, string field)
    {
        return owner.TryGetField(field, out var node) && node is { Kind: NifValueKind.Integer, Width: 1 }
            ? node.Offset
            : throw NifVertexDataStreams.Shape(block, field, "a byte", 0);
    }

    /// <summary>The offset of a leaf of one kind (a half float for UVs, a float for Eye Data).</summary>
    private static int Leaf(NifDecodedBlock block, NifPackedStructNode owner, string field, NifValueKind kind,
        string expected)
    {
        return owner.TryGetField(field, out var node) && node.Kind == kind
            ? node.Offset
            : throw NifVertexDataStreams.Shape(block, field, expected, 0);
    }

    /// <summary>A float column: its reading, its offset in the element and where its values go.</summary>
    private readonly record struct FloatColumn(ColumnKind Kind, int Offset, float[] Target, int Lanes, int Lane);

    /// <summary>A byte column: its offset in the element and where its bytes go.</summary>
    private readonly record struct ByteColumn(int Offset, byte[] Target, int Lanes, int Lane);
}
