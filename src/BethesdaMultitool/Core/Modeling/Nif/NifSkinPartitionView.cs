using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of one SkinPartition (nif.xml:6681-6781) of a PC-layout NiSkinPartition at 20.2.0.7 (BS 34 or below,
///     the Skyrim LE BS 83 layout with its LOD Level and Global VB, and since cut-2 package K5 the Skyrim SE BS 100
///     layout): its bones (indices into the skin's joint palette), vertex map (partition vertex to shape vertex),
///     weights and bone indices per partition vertex, and its triangles in partition vertex indices, triangulated from
///     strips by <see cref="NifStripTriangulator" /> when the partition is stripped.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="ReadAll" /> checks every cross-block index (plan section 1, self-check 6): partition bones below
///         the skin's bone count, vertex-map entries below the geometry's Num Vertices, bone indices below the
///         partition's Num Bones, triangle and strip points below the partition's Num Vertices, and array lengths that
///         agree with the counts. A violation is corrupt input and throws <see cref="InvalidDataException" /> naming the
///         block, partition and field.
///     </para>
///     <para>
///         Skyrim SE (cut-2 package K5, <c>trianglesInShapeIndices</c>): the SE layout stores a partition's Triangles in
///         SHAPE vertex indices, each one an entry of the partition's own Vertex Map, and equal to its Triangles Copy
///         (measured on every retail SE partition, <c>TestOutput/cut2-k5-skyrim-se-reader-20261012/receipts/
///         k5-skin-census.json</c>; the BS 83 reading, indices below the partition's Num Vertices, fails on most of
///         them). They are translated back to partition vertex indices through the inverse of the vertex map, so every
///         consumer keeps one meaning; a point that is not in the map is corrupt input.
///     </para>
/// </remarks>
internal sealed class NifSkinPartitionView
{
    private NifSkinPartitionView(int ordinal, int vertexCount, int weightsPerVertex, ushort[] bones,
        ushort[]? vertexMap, float[][]? weights, byte[][]? boneIndices, NifTriangulation? triangles, int stripCount)
    {
        Ordinal = ordinal;
        VertexCount = vertexCount;
        WeightsPerVertex = weightsPerVertex;
        Bones = bones;
        VertexMap = vertexMap;
        Weights = weights;
        BoneIndices = boneIndices;
        Triangles = triangles;
        StripCount = stripCount;
    }

    /// <summary>Copies all partition and triangulation buffers for an independently owned actor skin snapshot.</summary>
    /// <returns>A view with identical source ordinals and independently mutable backing arrays.</returns>
    /// <remarks>Linear time and storage in palette, vertex map, influence and triangle counts.</remarks>
    internal NifSkinPartitionView Snapshot() => new(Ordinal, VertexCount, WeightsPerVertex, Bones.ToArray(),
        VertexMap?.ToArray(), Weights?.Select(row => (float[])row.Clone()).ToArray(),
        BoneIndices?.Select(row => (byte[])row.Clone()).ToArray(),
        Triangles is { } faces ? new NifTriangulation((int[])faces.Indices.Clone(), faces.StoredTriangles,
            faces.DroppedOrdinals.ToArray(), faces.DroppedPerStrip.ToArray()) : null, StripCount);

    /// <summary>The partition's position in the NiSkinPartition (and in a dismember body-part list).</summary>
    public int Ordinal { get; }

    /// <summary>The partition's Num Vertices.</summary>
    public int VertexCount { get; }

    /// <summary>The stored Num Weights Per Vertex.</summary>
    public int WeightsPerVertex { get; }

    /// <summary>The partition's Bones: joint-palette indices, in stored order.</summary>
    public IReadOnlyList<ushort> Bones { get; }

    /// <summary>The vertex map (partition vertex to shape vertex), or null when Has Vertex Map is 0.</summary>
    public IReadOnlyList<ushort>? VertexMap { get; }

    /// <summary>The weights per partition vertex (Num Weights Per Vertex each), or null when Has Vertex Weights is 0.</summary>
    public IReadOnlyList<float[]>? Weights { get; }

    /// <summary>The bone indices (into <see cref="Bones" />) per partition vertex, or null when Has Bone Indices is 0.</summary>
    public IReadOnlyList<byte[]>? BoneIndices { get; }

    /// <summary>The kept triangles in partition vertex indices, or null when the partition stores no faces.</summary>
    public NifTriangulation? Triangles { get; }

    /// <summary>The stored Num Strips (0 for a triangle list).</summary>
    public int StripCount { get; }

    /// <summary>Reads and checks every partition of one NiSkinPartition block that decoded exactly.</summary>
    /// <param name="block">The NiSkinPartition block.</param>
    /// <param name="skinBoneCount">The skin's bone count (the joint-palette size).</param>
    /// <param name="shapeVertexCount">The skinned geometry's Num Vertices.</param>
    /// <param name="trianglesInShapeIndices">
    ///     True for the Skyrim SE layout, whose partition Triangles and Strips are stored in shape vertex indices (see the
    ///     type remarks); false for every earlier layout.
    /// </param>
    /// <exception cref="InvalidDataException">A field is missing or an index is out of range (see the type remarks).</exception>
    public static IReadOnlyList<NifSkinPartitionView> ReadAll(NifDecodedBlock block, int skinBoneCount,
        int shapeVertexCount, bool trianglesInShapeIndices = false)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (!block.Root.TryGet("Partitions", out var value) || value is not NifArrayValue { IsRows: false } array)
        {
            throw Invalid(block, -1, "Partitions", "did not decode as a list of partitions");
        }

        var partitions = new NifSkinPartitionView[array.Count];
        for (var p = 0; p < partitions.Length; p++)
        {
            if (array.Items[p] is not NifStructValue partition)
            {
                throw Invalid(block, p, "Partitions", "is not a SkinPartition struct");
            }

            partitions[p] = ReadOne(block, partition, p, skinBoneCount, shapeVertexCount, trianglesInShapeIndices);
        }

        return partitions;
    }

    /// <summary>The partition's native summary (counts and flags; the stored arrays are in the block row).</summary>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["ordinal"] = Ordinal,
            ["numVertices"] = VertexCount,
            ["weightsPerVertex"] = WeightsPerVertex,
            ["bones"] = NifModelNativeValues.Integers(Bones.Select(b => (int)b).ToList()),
            ["hasVertexMap"] = VertexMap is not null,
            ["hasVertexWeights"] = Weights is not null,
            ["hasBoneIndices"] = BoneIndices is not null,
            ["numStrips"] = StripCount,
            ["storedTriangles"] = Triangles?.StoredTriangles ?? 0,
            ["keptTriangles"] = Triangles?.KeptTriangles ?? 0,
            ["droppedRepeatedIndex"] = Triangles?.DroppedTriangles ?? 0
        };
    }

    private static NifSkinPartitionView ReadOne(NifDecodedBlock block, NifStructValue partition, int ordinal,
        int skinBoneCount, int shapeVertexCount, bool trianglesInShapeIndices)
    {
        var vertexCount = Integer(block, partition, ordinal, "Num Vertices");
        var boneCount = Integer(block, partition, ordinal, "Num Bones");
        var stripCount = Integer(block, partition, ordinal, "Num Strips");
        var weightsPerVertex = Integer(block, partition, ordinal, "Num Weights Per Vertex");

        var bones = UInt16s(block, partition, ordinal, "Bones", boneCount);
        for (var i = 0; i < bones.Length; i++)
        {
            if (bones[i] >= skinBoneCount)
            {
                throw Invalid(block, ordinal, "Bones", string.Create(CultureInfo.InvariantCulture,
                    $"entry {i} = {bones[i]} is not below the skin's {skinBoneCount} bones"));
            }
        }

        ushort[]? vertexMap = null;
        if (Flag(partition, "Has Vertex Map"))
        {
            vertexMap = UInt16s(block, partition, ordinal, "Vertex Map", vertexCount);
            for (var i = 0; i < vertexMap.Length; i++)
            {
                if (vertexMap[i] >= shapeVertexCount)
                {
                    throw Invalid(block, ordinal, "Vertex Map", string.Create(CultureInfo.InvariantCulture,
                        $"entry {i} = {vertexMap[i]} is not below the geometry's Num Vertices ({shapeVertexCount})"));
                }
            }
        }

        float[][]? weights = null;
        if (Flag(partition, "Has Vertex Weights"))
        {
            weights = FloatRows(block, partition, ordinal, "Vertex Weights", vertexCount, weightsPerVertex);
        }

        byte[][]? boneIndices = null;
        if (Flag(partition, "Has Bone Indices"))
        {
            boneIndices = ByteRows(block, partition, ordinal, "Bone Indices", vertexCount, weightsPerVertex);
            for (var v = 0; v < boneIndices.Length; v++)
            {
                for (var k = 0; k < boneIndices[v].Length; k++)
                {
                    if (boneIndices[v][k] >= boneCount)
                    {
                        throw Invalid(block, ordinal, "Bone Indices", string.Create(CultureInfo.InvariantCulture,
                            $"vertex {v} slot {k} = {boneIndices[v][k]} is not below the partition's {boneCount} bones"));
                    }
                }
            }
        }

        var local = trianglesInShapeIndices ? LocalIndices(block, ordinal, vertexMap, shapeVertexCount) : null;
        var triangles = ReadTriangles(block, partition, ordinal, vertexCount, stripCount, local);
        return new NifSkinPartitionView(ordinal, vertexCount, weightsPerVertex, bones, vertexMap, weights,
            boneIndices, triangles, stripCount);
    }

    /// <summary>
    ///     The partition vertex index of every shape vertex the vertex map names (-1 elsewhere), for the Skyrim SE layout's
    ///     shape-indexed triangles; the first partition vertex wins if the map repeats a shape vertex, which maps back to
    ///     the same shape vertex.
    /// </summary>
    /// <exception cref="InvalidDataException">The partition stores no vertex map.</exception>
    private static int[] LocalIndices(NifDecodedBlock block, int ordinal, ushort[]? vertexMap, int shapeVertexCount)
    {
        if (vertexMap is null)
        {
            throw Invalid(block, ordinal, "Vertex Map",
                "is absent, so the Skyrim SE triangles stored in shape vertex indices cannot be placed in the partition");
        }

        var local = new int[shapeVertexCount];
        Array.Fill(local, -1);
        for (var i = vertexMap.Length - 1; i >= 0; i--)
        {
            local[vertexMap[i]] = i;
        }

        return local;
    }

    /// <summary>
    ///     A partition's stored points in partition vertex indices: unchanged, or (Skyrim SE) translated from shape vertex
    ///     indices through the inverse vertex map.
    /// </summary>
    /// <exception cref="InvalidDataException">A point is out of range or not in the vertex map.</exception>
    private static ushort[] PartitionPoints(NifDecodedBlock block, int ordinal, string field, ushort[] values,
        int vertexCount, int[]? local)
    {
        if (local is null)
        {
            RequireBelow(block, ordinal, field, values, vertexCount);
            return values;
        }

        var result = new ushort[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] >= local.Length || local[values[i]] < 0)
            {
                throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                    $"point {i} = {values[i]} (a shape vertex index in the Skyrim SE layout) is not in the partition's " +
                    $"vertex map"));
            }

            result[i] = (ushort)local[values[i]];
        }

        return result;
    }

    private static NifTriangulation? ReadTriangles(NifDecodedBlock block, NifStructValue partition, int ordinal,
        int vertexCount, int stripCount, int[]? local)
    {
        if (stripCount > 0)
        {
            if (!partition.TryGet("Strips", out var stripsValue))
            {
                return null;
            }

            if (stripsValue is not NifArrayValue { IsRows: true } rows || rows.Count != stripCount)
            {
                throw Invalid(block, ordinal, "Strips", "did not decode as one row per strip");
            }

            var strips = new List<ushort[]>(rows.Count);
            foreach (var row in rows.Items)
            {
                if (row is not NifUInt16ArrayValue { ComponentsPerElement: 1 } points)
                {
                    throw Invalid(block, ordinal, "Strips", "a strip did not decode as ushort points");
                }

                strips.Add(PartitionPoints(block, ordinal, "Strips", points.Values.ToArray(), vertexCount, local));
            }

            return NifStripTriangulator.Triangulate(strips);
        }

        if (!partition.TryGet("Triangles", out var trianglesValue))
        {
            return null;
        }

        if (trianglesValue is not NifUInt16ArrayValue { ComponentsPerElement: 3 } triangles)
        {
            throw Invalid(block, ordinal, "Triangles", "did not decode as a Triangle array");
        }

        var values = PartitionPoints(block, ordinal, "Triangles", triangles.Values.ToArray(), vertexCount, local);
        return NifStripTriangulator.FilterList(values);
    }

    private static void RequireBelow(NifDecodedBlock block, int ordinal, string field, ushort[] values, int limit)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] >= limit)
            {
                throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                    $"point {i} = {values[i]} is not below the partition's Num Vertices ({limit})"));
            }
        }
    }

    private static bool Flag(NifStructValue partition, string field)
    {
        return partition.TryGet(field, out var value) && value is NifIntegerValue { Value: not 0 };
    }

    private static int Integer(NifDecodedBlock block, NifStructValue partition, int ordinal, string field)
    {
        return partition.TryGet(field, out var value) && value is NifIntegerValue integer
            ? checked((int)integer.Value)
            : throw Invalid(block, ordinal, field, "did not decode as an integer");
    }

    private static ushort[] UInt16s(NifDecodedBlock block, NifStructValue partition, int ordinal, string field,
        int count)
    {
        if (!partition.TryGet(field, out var value) ||
            value is not NifUInt16ArrayValue { ComponentsPerElement: 1 } array || array.Count != count)
        {
            throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                $"did not decode as {count} ushort values"));
        }

        return array.Values.ToArray();
    }

    private static float[][] FloatRows(NifDecodedBlock block, NifStructValue partition, int ordinal, string field,
        int rows, int width)
    {
        if (!partition.TryGet(field, out var value) || value is not NifArrayValue array || array.Count != rows ||
            (!array.IsRows && rows != 0))
        {
            throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                $"did not decode as {rows} rows of {width} floats"));
        }

        var result = new float[rows][];
        for (var r = 0; r < rows; r++)
        {
            if (array.Items[r] is not NifFloatArrayValue { ComponentsPerElement: 1 } row || row.Count != width)
            {
                throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                    $"row {r} did not decode as {width} floats"));
            }

            result[r] = row.ToSingleArray();
        }

        return result;
    }

    private static byte[][] ByteRows(NifDecodedBlock block, NifStructValue partition, int ordinal, string field,
        int rows, int width)
    {
        if (!partition.TryGet(field, out var value) || value is not NifArrayValue array || array.Count != rows ||
            (!array.IsRows && rows != 0))
        {
            throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                $"did not decode as {rows} rows of {width} bytes"));
        }

        var result = new byte[rows][];
        for (var r = 0; r < rows; r++)
        {
            if (array.Items[r] is not NifByteArrayValue row || row.Count != width)
            {
                throw Invalid(block, ordinal, field, string.Create(CultureInfo.InvariantCulture,
                    $"row {r} did not decode as {width} bytes"));
            }

            result[r] = row.Bytes.ToArray();
        }

        return result;
    }

    private static InvalidDataException Invalid(NifDecodedBlock block, int ordinal, string field, string detail)
    {
        var where = ordinal < 0
            ? $"'{field}'"
            : string.Create(CultureInfo.InvariantCulture, $"partition {ordinal} '{field}'");
        return new InvalidDataException($"NIF block {block.Index} ({block.Type}) {where} {detail}.");
    }
}
