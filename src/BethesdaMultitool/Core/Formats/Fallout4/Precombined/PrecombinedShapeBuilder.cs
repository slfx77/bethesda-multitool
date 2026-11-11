using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The geometry of one precombined shape (FO4-PRECOMBINE R9 steps 5, 7 and 8 and R9b): every kept instance of every
///     object, placed by s (F p) + t in float32, before the parents' world and the mesh origin (R9 step 6, which the
///     extractor applies).
/// </summary>
/// <param name="Positions">Three floats a vertex: each object in stored order, each kept instance in order.</param>
/// <param name="Normals">Rotated by F without the scale, or null when the attributes hold no normals.</param>
/// <param name="Tangents">Rotated by F without the scale, or null.</param>
/// <param name="Bitangents">Rotated by F without the scale, or null (present when both normals and tangents are).</param>
/// <param name="Uvs">Copied, or null.</param>
/// <param name="Colors">Copied RGBA bytes, or null.</param>
/// <param name="Triangles">LOD-major: segment 0 of every object and kept instance, then segment 1, then segment 2.</param>
/// <param name="LodTriangleCounts">The three segment sizes in triangles, after R9b and the exact-copy rule.</param>
/// <param name="LeftOutFarInstances">Far-only instances R9b left out (their vertices included).</param>
/// <param name="LeftOutFarTriangles">The triangles of those instances.</param>
/// <param name="ExactCopyTriangles">
///     Triangles the per-object exact-copy rule left out (R9 step 8), counted over kept instances.
/// </param>
internal sealed record PrecombinedShapeGeometry(
    float[] Positions,
    float[]? Normals,
    float[]? Tangents,
    float[]? Bitangents,
    float[]? Uvs,
    byte[]? Colors,
    ushort[] Triangles,
    int[] LodTriangleCounts,
    int LeftOutFarInstances,
    int LeftOutFarTriangles,
    int ExactCopyTriangles);

/// <summary>
///     Builds one precombined shape from its packed extra and the <c>.csg</c> records it names (FO4-PRECOMBINE R9 steps
///     4, 5, 7 and 8, and R9b). Every refusal names its cause and yields no geometry: no partial shape is built.
/// </summary>
/// <remarks>
///     <para>
///         Step 4 (validation, over the STORED objects, before R9b and step 8): the sum of vertices x instances equals
///         the extra's total and is at most 65,535; the sum of primitives x instances equals the extra's total; for a
///         BSMeshLODTriShape the instance-weighted segment sums equal the stored LOD sizes; each object's attributes
///         equal the shape's once Full_Precision (0x400) is ignored; offs[k] + 3 prims[k] is at most the record's index
///         count. Each record must carry the object's descriptor, vertex count and 3 x the object's primitive sum of
///         indices. BMT additionally bounds every decoded field to its descriptor's vertex stride, requires every
///         index to name a vertex of its record, and requires every segment's index offset to be a whole triangle
///         (a multiple of 3), so a segment can be handed to the exact-copy rule as a triangle range.
///     </para>
///     <para>
///         Step 5: each record is decoded ONCE with the RECORD's own descriptor by <see cref="BsVertexDataDecoder" />
///         (PR-11; the shape descriptor is only validated). w_c = f32(f32(f32(f32(F[c,0] p0) + f32(F[c,1] p1)) +
///         f32(F[c,2] p2)) s + t_c) with F[c, j] = f[3c + j] in file order (F2), written per component (never
///         <c>Vector3.Transform</c>, whose sum order differs); normals, tangents and bitangents take the same rotation
///         without the scale (SA-8: the order is BMT's choice, the engine's SSE order is not traced).
///     </para>
///     <para>
///         Step 8 (C-05): for each object with two or more non-empty segments,
///         <see cref="NifSubmeshExtractor.SelectLodSegments" /> runs over the object's own segments, its record's indices
///         and its record's decoded (unplaced) positions; a dropped segment is left out of every kept instance, and its
///         vertices stay. The builder holds no copy of the 2% test.
///     </para>
///     <para>
///         R9b: an instance of a far-only object (prims[0] = prims[1] = 0, prims[2] &gt; 0) is left out, vertices
///         included, exactly when its stored transform is in <c>nearTransforms</c> (bit for bit).
///     </para>
/// </remarks>
internal static class PrecombinedShapeBuilder
{
    /// <summary>The largest vertex count a shape may hold (u16 indices).</summary>
    public const int MaximumVertices = 65_535;

    /// <summary>nif.xml VertexAttribute Full_Precision, ignored when the shape and object attributes are compared.</summary>
    public const ulong FullPrecisionAttribute = 0x400;

    /// <summary>Builds one shape (see the type remarks).</summary>
    /// <param name="extra">The shape's packed extra.</param>
    /// <param name="shapeVertexDesc">The shape block's BSVertexDesc (validated only).</param>
    /// <param name="storedLodSizes">The BSMeshLODTriShape's stored LOD sizes, or null for a BSTriShape.</param>
    /// <param name="source">The records.</param>
    /// <param name="nearTransforms">
    ///     R9b's NEAR set: the transforms of every instance of every near-bearing object of the NIF.
    /// </param>
    /// <param name="refusal">Why no geometry was built, or null.</param>
    /// <returns>The geometry, or null with a refusal.</returns>
    internal static PrecombinedShapeGeometry? Build(PackedCombinedGeometryExtra extra, ulong shapeVertexDesc,
        (int Lod0, int Lod1, int Lod2)? storedLodSizes, ICombinedGeometryRecordSource source,
        IReadOnlySet<PackedInstanceTransform> nearTransforms, out string? refusal)
    {
        return Build(extra, shapeVertexDesc, storedLodSizes, source, nearTransforms, out refusal, out _);
    }

    /// <summary>Builds one shape (see the type remarks) and reports how many objects named no record.</summary>
    /// <param name="extra">The shape's packed extra.</param>
    /// <param name="shapeVertexDesc">The shape block's BSVertexDesc (validated only).</param>
    /// <param name="storedLodSizes">The BSMeshLODTriShape's stored LOD sizes, or null for a BSTriShape.</param>
    /// <param name="source">The records.</param>
    /// <param name="nearTransforms">R9b's NEAR set.</param>
    /// <param name="refusal">Why no geometry was built, or null.</param>
    /// <param name="missingRecords">The objects whose (file hash, offset) the source does not resolve.</param>
    /// <returns>The geometry, or null with a refusal.</returns>
    internal static PrecombinedShapeGeometry? Build(PackedCombinedGeometryExtra extra, ulong shapeVertexDesc,
        (int Lod0, int Lod1, int Lod2)? storedLodSizes, ICombinedGeometryRecordSource source,
        IReadOnlySet<PackedInstanceTransform> nearTransforms, out string? refusal, out int missingRecords)
    {
        ArgumentNullException.ThrowIfNull(extra);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(nearTransforms);
        missingRecords = 0;

        refusal = ValidateStoredSums(extra, shapeVertexDesc, storedLodSizes);
        if (refusal is not null)
        {
            return null;
        }

        var objects = extra.Objects;
        var decoded = new DecodedRecord[objects.Count];
        string? firstMissing = null;
        for (var o = 0; o < objects.Count; o++)
        {
            var item = objects[o];
            if (!source.TryGetRecord(item.FileHash, item.Offset, out var record))
            {
                missingRecords++;
                firstMissing ??= string.Create(CultureInfo.InvariantCulture,
                    $"object {o} names no record (file hash 0x{item.FileHash:X8}, offset {item.Offset})");
                continue;
            }

            var (value, problem) = DecodeRecord(item, o, record);
            if (problem is not null)
            {
                refusal = problem;
                return null;
            }

            decoded[o] = value!;
        }

        if (firstMissing is not null)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"{missingRecords} of {objects.Count} objects name no record; the first: {firstMissing}");
            return null;
        }

        refusal = null;
        return Assemble(extra, decoded, shapeVertexDesc, nearTransforms);
    }

    private static string? ValidateStoredSums(PackedCombinedGeometryExtra extra, ulong shapeVertexDesc,
        (int Lod0, int Lod1, int Lod2)? storedLodSizes)
    {
        var shapeAttributes = Attributes(shapeVertexDesc) & ~FullPrecisionAttribute;
        long vertices = 0;
        long lod0 = 0;
        long lod1 = 0;
        long lod2 = 0;
        for (var o = 0; o < extra.Objects.Count; o++)
        {
            var item = extra.Objects[o];
            if (item.Primitives.Length != 3 || item.IndexOffsets.Length != 3)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"object {o} holds {item.Primitives.Length} segment counts and {item.IndexOffsets.Length} offsets, not 3");
            }

            var objectAttributes = Attributes(item.VertexDesc) & ~FullPrecisionAttribute;
            if (objectAttributes != shapeAttributes)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"object {o}'s vertex attributes 0x{objectAttributes:X3} differ from the shape's 0x{shapeAttributes:X3} (Full_Precision ignored)");
            }

            long instances = item.Instances.Length;
            vertices += item.Vertices * instances;
            lod0 += item.Primitives[0] * instances;
            lod1 += item.Primitives[1] * instances;
            lod2 += item.Primitives[2] * instances;
        }

        if (vertices != extra.TotalVertices)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the objects place {vertices} vertices, the extra declares {extra.TotalVertices}");
        }

        if (vertices > MaximumVertices)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the shape holds {vertices} vertices, above {MaximumVertices}");
        }

        var primitives = lod0 + lod1 + lod2;
        if (primitives != extra.TotalPrimitives)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the objects place {primitives} triangles, the extra declares {extra.TotalPrimitives}");
        }

        if (storedLodSizes is { } stored && (stored.Lod0 != lod0 || stored.Lod1 != lod1 || stored.Lod2 != lod2))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the stored LOD sizes ({stored.Lod0}, {stored.Lod1}, {stored.Lod2}) differ from the instance-weighted sums ({lod0}, {lod1}, {lod2})");
        }

        return null;
    }

    private static (DecodedRecord? Value, string? Problem) DecodeRecord(PackedCombinedObject item, int objectIndex,
        CombinedGeometryRecord record)
    {
        if (record.VertexDesc != item.VertexDesc)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record's vertex desc 0x{record.VertexDesc:X16} is not the object's 0x{item.VertexDesc:X16}"));
        }

        if (record.VertexCount != item.Vertices)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record holds {record.VertexCount} vertices, the object declares {item.Vertices}"));
        }

        var indexCount = 3L * item.TotalPrimitives;
        if (record.IndexCount != indexCount)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record holds {record.IndexCount} indices, the object's segments need {indexCount}"));
        }

        for (var k = 0; k < 3; k++)
        {
            var end = (long)item.IndexOffsets[k] + 3L * item.Primitives[k];
            if (end > record.IndexCount)
            {
                return (null, string.Create(CultureInfo.InvariantCulture,
                    $"object {objectIndex}: segment {k} ends at index {end}, past the record's {record.IndexCount}"));
            }

            if (item.Primitives[k] > 0 && item.IndexOffsets[k] % 3 != 0)
            {
                return (null, string.Create(CultureInfo.InvariantCulture,
                    $"object {objectIndex}: segment {k} starts at index {item.IndexOffsets[k]}, not on a triangle"));
            }
        }

        var stride = (int)(record.VertexDesc & 0xF) * 4;
        var vertexBytes = (long)record.VertexCount * stride;
        var length = vertexBytes + 2L * record.IndexCount;
        var bytes = record.Bytes;
        var available = bytes is null ? 0 : bytes.Length;
        if (bytes is null || stride == 0 || available < length)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record's {available} bytes do not hold {record.VertexCount} vertices of stride {stride} and {record.IndexCount} indices"));
        }

        // Bound every enabled field to this vertex, not merely to the complete record. An unchecked offset
        // can otherwise consume the next vertex or the index bytes without throwing (BR-02).
        if (ValidateVertexLayout(record.VertexDesc, stride) is { } layoutProblem)
        {
            return (null, string.Create(CultureInfo.InvariantCulture, $"object {objectIndex}: {layoutProblem}"));
        }

        // The record's OWN descriptor (PR-11): a .csg is a BS 130 stream, so only Full_Precision makes positions float.
        var buffers = BsVertexDataDecoder.Decode(bytes, 0, record.VertexCount, record.VertexDesc, false, false);
        var indices = new ushort[record.IndexCount];
        for (var i = 0; i < indices.Length; i++)
        {
            var index = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)vertexBytes + i * 2, 2));
            if (index >= record.VertexCount)
            {
                return (null, string.Create(CultureInfo.InvariantCulture,
                    $"object {objectIndex}: index {i} names vertex {index} of {record.VertexCount}"));
            }

            indices[i] = index;
        }

        return (new DecodedRecord(buffers, indices), null);
    }

    /// <summary>Bounds the fields read by the BS 130 decoder to one descriptor-sized vertex.</summary>
    /// <param name="vertexDesc">The record's own vertex descriptor.</param>
    /// <param name="stride">The descriptor's nonzero vertex width in bytes.</param>
    /// <returns>The first invalid field, or null when every enabled field fits.</returns>
    private static string? ValidateVertexLayout(ulong vertexDesc, int stride)
    {
        var attributes = Attributes(vertexDesc);
        var fullPrecision = (attributes & FullPrecisionAttribute) != 0;
        var positionWidth = fullPrecision ? 12 : 6;
        if ((attributes & 0x18) == 0x18)
        {
            positionWidth += fullPrecision ? 4 : 2; // Bitangent X follows the position.
        }

        if (positionWidth > stride)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"position width {positionWidth} exceeds vertex stride {stride}");
        }

        return CheckAttribute(0x2, 8, "UV") ?? CheckAttribute(0x8, 16, "normal") ??
            CheckAttribute(0x10, 20, "tangent") ?? CheckAttribute(0x20, 24, "color");

        string? CheckAttribute(ulong flag, int shift, string name)
        {
            if ((attributes & flag) == 0) { return null; }
            var offset = (int)((vertexDesc >> shift) & 0xF) * 4;
            return offset + 4 <= stride ? null : string.Create(CultureInfo.InvariantCulture,
                $"{name} offset {offset} plus 4 bytes exceeds vertex stride {stride}");
        }
    }

    private static PrecombinedShapeGeometry Assemble(PackedCombinedGeometryExtra extra, DecodedRecord[] decoded,
        ulong shapeVertexDesc, IReadOnlySet<PackedInstanceTransform> nearTransforms)
    {
        var objects = extra.Objects;
        var keptInstances = new List<int>[objects.Count];
        var keptSegments = new bool[objects.Count][];
        var leftOutInstances = 0;
        var leftOutTriangles = 0;
        var exactCopyTriangles = 0;
        var vertexCount = 0;
        for (var o = 0; o < objects.Count; o++)
        {
            var item = objects[o];
            var kept = new List<int>(item.Instances.Length);
            for (var i = 0; i < item.Instances.Length; i++)
            {
                if (item.IsFarOnly && nearTransforms.Contains(item.Instances[i].Transform))
                {
                    leftOutInstances++;
                    leftOutTriangles += item.TotalPrimitives;
                    continue;
                }

                kept.Add(i);
            }

            keptInstances[o] = kept;
            vertexCount += item.Vertices * kept.Count;
            keptSegments[o] = SelectObjectSegments(item, decoded[o]);
            for (var k = 0; k < 3; k++)
            {
                if (item.Primitives[k] > 0 && !keptSegments[o][k])
                {
                    exactCopyTriangles += item.Primitives[k] * kept.Count;
                }
            }
        }

        // Every object's attributes equal the shape's (Full_Precision aside), so the streams are uniform.
        var attributes = Attributes(shapeVertexDesc);
        var hasNormal = (attributes & 0x8) != 0;
        var hasTangent = (attributes & 0x10) != 0;
        var positions = new float[vertexCount * 3];
        var normals = hasNormal ? new float[vertexCount * 3] : null;
        var tangents = hasTangent ? new float[vertexCount * 3] : null;
        var bitangents = hasTangent && hasNormal ? new float[vertexCount * 3] : null;
        var uvs = (attributes & 0x2) != 0 ? new float[vertexCount * 2] : null;
        var colors = (attributes & 0x20) != 0 ? new byte[vertexCount * 4] : null;

        var bases = new int[objects.Count][];
        var next = 0;
        for (var o = 0; o < objects.Count; o++)
        {
            var item = objects[o];
            var record = decoded[o];
            bases[o] = new int[keptInstances[o].Count];
            for (var j = 0; j < keptInstances[o].Count; j++)
            {
                bases[o][j] = next;
                var transform = item.Instances[keptInstances[o][j]].Transform;
                for (var v = 0; v < item.Vertices; v++)
                {
                    var target = next + v;
                    PlacePoint(transform, record.Buffers.Positions, v, positions, target);
                    Rotate(transform, record.Buffers.Normals, v, normals, target);
                    Rotate(transform, record.Buffers.Tangents, v, tangents, target);
                    Rotate(transform, record.Buffers.Bitangents, v, bitangents, target);
                    Copy(record.Buffers.Uvs, v * 2, uvs, target * 2, 2);
                    Copy(record.Buffers.Colors, v * 4, colors, target * 4, 4);
                }

                next += item.Vertices;
            }
        }

        // LOD-major (X5): segment k of every object in stored order, each kept instance in order.
        var lodCounts = new int[3];
        for (var k = 0; k < 3; k++)
        {
            for (var o = 0; o < objects.Count; o++)
            {
                if (objects[o].Primitives[k] > 0 && keptSegments[o][k])
                {
                    lodCounts[k] += objects[o].Primitives[k] * keptInstances[o].Count;
                }
            }
        }

        var triangles = new ushort[(lodCounts[0] + lodCounts[1] + lodCounts[2]) * 3];
        var w = 0;
        for (var k = 0; k < 3; k++)
        {
            for (var o = 0; o < objects.Count; o++)
            {
                var item = objects[o];
                if (item.Primitives[k] == 0 || !keptSegments[o][k])
                {
                    continue;
                }

                var indices = decoded[o].Indices;
                var first = item.IndexOffsets[k];
                var count = 3 * item.Primitives[k];
                foreach (var vertexBase in bases[o])
                {
                    for (var i = 0; i < count; i++)
                    {
                        triangles[w++] = (ushort)(vertexBase + indices[first + i]);
                    }
                }
            }
        }

        return new PrecombinedShapeGeometry(positions, normals, tangents, bitangents, uvs, colors, triangles,
            lodCounts, leftOutInstances, leftOutTriangles, exactCopyTriangles);
    }

    /// <summary>
    ///     R9 step 8 for one object: which of its three segments the inline path's exact-copy rule keeps, over the
    ///     record's own indices and unplaced positions. An object with fewer than two non-empty segments keeps them all.
    /// </summary>
    private static bool[] SelectObjectSegments(PackedCombinedObject item, DecodedRecord record)
    {
        var kept = new[] { true, true, true };
        var segments = new List<(int First, int Count)>(3);
        var segmentLods = new List<int>(3);
        for (var k = 0; k < 3; k++)
        {
            if (item.Primitives[k] > 0)
            {
                segments.Add((item.IndexOffsets[k] / 3, item.Primitives[k]));
                segmentLods.Add(k);
            }
        }

        if (segments.Count < 2)
        {
            return kept;
        }

        // The rule returns the kept segments as an ordered subsequence of its input.
        var selected = NifSubmeshExtractor.SelectLodSegments(segments, record.Indices, record.Buffers.Positions);
        var next = 0;
        for (var s = 0; s < segments.Count; s++)
        {
            var isKept = next < selected.Count && selected[next] == segments[s];
            kept[segmentLods[s]] = isKept;
            if (isKept)
            {
                next++;
            }
        }

        return kept;
    }

    /// <summary>
    ///     w_c = f32(f32(f32(f32(F[c,0] p0) + f32(F[c,1] p1)) + f32(F[c,2] p2)) s + t_c), F[c, j] = f[3c + j].
    /// </summary>
    private static void PlacePoint(PackedInstanceTransform transform, float[] source, int vertex, float[] target,
        int targetVertex)
    {
        var p0 = source[vertex * 3];
        var p1 = source[vertex * 3 + 1];
        var p2 = source[vertex * 3 + 2];
        var scale = transform.Scale;
        for (var c = 0; c < 3; c++)
        {
            var a = (float)(transform[3 * c] * p0);
            var b = (float)(transform[3 * c + 1] * p1);
            var d = (float)(transform[3 * c + 2] * p2);
            var sum = (float)((float)(a + b) + d);
            var scaled = (float)(sum * scale);
            target[targetVertex * 3 + c] = (float)(scaled + transform[9 + c]);
        }
    }

    /// <summary>A direction rotated by F without the scale, in the same per-component order as a position.</summary>
    private static void Rotate(PackedInstanceTransform transform, float[]? source, int vertex, float[]? target,
        int targetVertex)
    {
        if (source is null || target is null)
        {
            return;
        }

        var n0 = source[vertex * 3];
        var n1 = source[vertex * 3 + 1];
        var n2 = source[vertex * 3 + 2];
        for (var c = 0; c < 3; c++)
        {
            var a = (float)(transform[3 * c] * n0);
            var b = (float)(transform[3 * c + 1] * n1);
            var d = (float)(transform[3 * c + 2] * n2);
            target[targetVertex * 3 + c] = (float)((float)(a + b) + d);
        }
    }

    private static void Copy<T>(T[]? source, int sourceIndex, T[]? target, int targetIndex, int count)
    {
        if (source is null || target is null)
        {
            return;
        }

        Array.Copy(source, sourceIndex, target, targetIndex, count);
    }

    private static ulong Attributes(ulong vertexDesc)
    {
        return (vertexDesc >> 44) & 0xFFF;
    }

    private sealed record DecodedRecord(BsVertexBuffers Buffers, ushort[] Indices);
}
