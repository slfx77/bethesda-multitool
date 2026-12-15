using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The geometry of one precombined shape (FO4-PRECOMBINE R9 steps 5 and 7): every instance of every object, placed
///     by s (F p) + t in float32, before the parents' world and the mesh origin (R9 step 6, which the extractor
///     applies). Every segment of every instance is kept: Fallout4.exe draws level 3, the whole stored sum, as the
///     nearest step (FO4-PRECOMBINE2, Read in 1.10.155), so neither R9b's far rule nor the exact-copy rule applies.
/// </summary>
/// <param name="Positions">Three floats a vertex: each object in stored order, each instance in order.</param>
/// <param name="Normals">Rotated by F without the scale, or null when the attributes hold no normals.</param>
/// <param name="Tangents">Rotated by F without the scale, or null.</param>
/// <param name="Bitangents">Rotated by F without the scale, or null (present when both normals and tangents are).</param>
/// <param name="Uvs">Copied, or null.</param>
/// <param name="Colors">Copied RGBA bytes, or null.</param>
/// <param name="Triangles">LOD-major: segment 0 of every object and instance, then segment 1, then segment 2.</param>
/// <param name="LodTriangleCounts">
///     The three stored segment sizes in triangles (instance-weighted), level-major: level L draws the first
///     <c>LodTriangleCounts[0] + ... + LodTriangleCounts[L - 1]</c> triangles of <paramref name="Triangles" />.
/// </param>
internal sealed record PrecombinedShapeGeometry(
    float[] Positions,
    float[]? Normals,
    float[]? Tangents,
    float[]? Bitangents,
    float[]? Uvs,
    byte[]? Colors,
    ushort[] Triangles,
    int[] LodTriangleCounts);

/// <summary>
///     Builds one precombined shape from its packed extra and the <c>.csg</c> records it names (FO4-PRECOMBINE R9 steps
///     4, 5 and 7). Every refusal names its cause and yields no geometry: no partial shape is built.
/// </summary>
/// <remarks>
///     <para>
///         Step 4 (validation, over the STORED objects): the sum of vertices x instances equals
///         the extra's total and is at most 65,535; the sum of primitives x instances equals the extra's total; for a
///         BSMeshLODTriShape the instance-weighted segment sums equal the stored LOD sizes; each object's attributes
///         equal the shape's once Full_Precision (0x400) is ignored; offs[k] + 3 prims[k] is at most the record's index
///         count. Each record must carry the object's descriptor, vertex count and 3 x the object's primitive sum of
///         indices. BMT additionally bounds every decoded field to its descriptor's vertex stride, requires every
///         index to name a vertex of its record, and requires every segment's index offset to be a whole triangle
///         (a multiple of 3), so a segment is a triangle range.
///     </para>
///     <para>
///         Step 5: each record is decoded ONCE with the RECORD's own descriptor by <see cref="BsVertexDataDecoder" />
///         (PR-11; the shape descriptor is only validated). w_c = f32(f32(f32(f32(F[c,0] p0) + f32(F[c,1] p1)) +
///         f32(F[c,2] p2)) s + t_c) with F[c, j] = f[3c + j] in file order (F2), written per component (never
///         <c>Vector3.Transform</c>, whose sum order differs); normals, tangents and bitangents take the same rotation
///         without the scale (SA-8: the order is BMT's choice, the engine's SSE order is not traced).
///     </para>
///     <para>
///         Step 7: the triangles are LOD-major, segment k of every object and every instance. Nothing is left out: the
///         sizes are cumulative steps, level L draws the first prims[0] + ... + prims[L - 1] of them, and level 3, the
///         nearest, draws every segment of every instance (Fallout4.exe 1.10.155, GetNumPrimitivesAtLodMode and
///         GetStartIndex, Read). A far-only object (prims[0] = prims[1] = 0) is the finest detail and is drawn.
///     </para>
/// </remarks>
internal static class PrecombinedShapeBuilder
{
    /// <summary>The largest vertex count a shape may hold (u16 indices).</summary>
    public const int MaximumVertices = 65_535;

    /// <summary>
    ///     The most triangles a shape may declare: BMT's own bound, because the shape's arrays are sized before its
    ///     records are read. It is far above what <see cref="MaximumVertices" /> vertices need.
    /// </summary>
    public const int MaximumTriangles = 4 * 1024 * 1024;

    /// <summary>nif.xml VertexAttribute Full_Precision, ignored when the shape and object attributes are compared.</summary>
    public const ulong FullPrecisionAttribute = 0x400;

    /// <summary>Builds one shape (see the type remarks).</summary>
    /// <param name="extra">The shape's packed extra.</param>
    /// <param name="shapeVertexDesc">The shape block's BSVertexDesc (validated only).</param>
    /// <param name="storedLodSizes">The BSMeshLODTriShape's stored LOD sizes, or null for a BSTriShape.</param>
    /// <param name="source">The records.</param>
    /// <param name="refusal">Why no geometry was built, or null.</param>
    /// <returns>The geometry, or null with a refusal.</returns>
    internal static PrecombinedShapeGeometry? Build(PackedCombinedGeometryExtra extra, ulong shapeVertexDesc,
        (int Lod0, int Lod1, int Lod2)? storedLodSizes, ICombinedGeometryRecordSource source, out string? refusal)
    {
        return Build(extra, shapeVertexDesc, storedLodSizes, source, out refusal, out _);
    }

    /// <summary>Builds one shape (see the type remarks) and reports how many objects named no record.</summary>
    /// <param name="extra">The shape's packed extra.</param>
    /// <param name="shapeVertexDesc">The shape block's BSVertexDesc (validated only).</param>
    /// <param name="storedLodSizes">The BSMeshLODTriShape's stored LOD sizes, or null for a BSTriShape.</param>
    /// <param name="source">The records.</param>
    /// <param name="refusal">Why no geometry was built, or null.</param>
    /// <param name="missingRecords">The objects whose (file hash, offset) the source does not resolve.</param>
    /// <returns>The geometry, or null with a refusal.</returns>
    internal static PrecombinedShapeGeometry? Build(PackedCombinedGeometryExtra extra, ulong shapeVertexDesc,
        (int Lod0, int Lod1, int Lod2)? storedLodSizes, ICombinedGeometryRecordSource source, out string? refusal,
        out int missingRecords)
    {
        ArgumentNullException.ThrowIfNull(extra);
        ArgumentNullException.ThrowIfNull(source);
        missingRecords = 0;

        refusal = ValidateStoredSums(extra, shapeVertexDesc, storedLodSizes);
        if (refusal is not null)
        {
            return null;
        }

        var objects = extra.Objects;
        var shape = new ShapeAssembly(extra, shapeVertexDesc);
        using var scratch = new RecordScratch(shapeVertexDesc);
        string? firstMissing = null;
        for (var o = 0; o < objects.Count; o++)
        {
            var item = objects[o];
            if (!source.TryGetRecord(item.FileHash, item.Offset, scratch.Record, out var record))
            {
                missingRecords++;
                firstMissing ??= string.Create(CultureInfo.InvariantCulture,
                    $"object {o} names no record (file hash 0x{item.FileHash:X8}, offset {item.Offset})");
                continue;
            }

            if (DecodeRecord(item, o, record, scratch) is { } problem)
            {
                refusal = problem;
                return null;
            }

            if (firstMissing is null)
            {
                shape.Place(item, scratch);
            }
        }

        if (firstMissing is not null)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"{missingRecords} of {objects.Count} objects name no record; the first: {firstMissing}");
            return null;
        }

        refusal = null;
        return shape.Finish();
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

        if (primitives > MaximumTriangles)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the shape holds {primitives} triangles, above {MaximumTriangles}");
        }

        if (storedLodSizes is { } stored && (stored.Lod0 != lod0 || stored.Lod1 != lod1 || stored.Lod2 != lod2))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the stored LOD sizes ({stored.Lod0}, {stored.Lod1}, {stored.Lod2}) differ from the instance-weighted sums ({lod0}, {lod1}, {lod2})");
        }

        return null;
    }

    /// <summary>Checks one record against its object and decodes it into <paramref name="scratch" />.</summary>
    /// <returns>Why the record is refused, or null.</returns>
    private static string? DecodeRecord(PackedCombinedObject item, int objectIndex, CombinedGeometryRecord record,
        RecordScratch scratch)
    {
        if (record.VertexDesc != item.VertexDesc)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record's vertex desc 0x{record.VertexDesc:X16} is not the object's 0x{item.VertexDesc:X16}");
        }

        if (record.VertexCount != item.Vertices)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record holds {record.VertexCount} vertices, the object declares {item.Vertices}");
        }

        var indexCount = 3L * item.TotalPrimitives;
        if (record.IndexCount != indexCount)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record holds {record.IndexCount} indices, the object's segments need {indexCount}");
        }

        for (var k = 0; k < 3; k++)
        {
            var end = (long)item.IndexOffsets[k] + 3L * item.Primitives[k];
            if (end > record.IndexCount)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"object {objectIndex}: segment {k} ends at index {end}, past the record's {record.IndexCount}");
            }

            if (item.Primitives[k] > 0 && item.IndexOffsets[k] % 3 != 0)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"object {objectIndex}: segment {k} starts at index {item.IndexOffsets[k]}, not on a triangle");
            }
        }

        var stride = (int)(record.VertexDesc & 0xF) * 4;
        var vertexBytes = (long)record.VertexCount * stride;
        var length = vertexBytes + 2L * record.IndexCount;
        var bytes = record.Bytes;
        var available = bytes.Count;
        if (bytes.Array is null || stride == 0 || available < length)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex}: the record's {available} bytes do not hold {record.VertexCount} vertices of stride {stride} and {record.IndexCount} indices");
        }

        // Bound every enabled field to this vertex, not merely to the complete record. An unchecked offset
        // can otherwise consume the next vertex or the index bytes without throwing (BR-02).
        if (ValidateVertexLayout(record.VertexDesc, stride) is { } layoutProblem)
        {
            return string.Create(CultureInfo.InvariantCulture, $"object {objectIndex}: {layoutProblem}");
        }

        // The record's OWN descriptor (PR-11): a .csg is a BS 130 stream, so only Full_Precision makes positions float.
        scratch.Reserve(record.VertexCount, record.IndexCount);
        BsVertexDataDecoder.DecodeInto(scratch.Buffers, bytes.Array, bytes.Offset, record.VertexCount, record.VertexDesc,
            false, false);
        for (var i = 0; i < record.IndexCount; i++)
        {
            var index = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)vertexBytes + i * 2, 2));
            if (index >= record.VertexCount)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"object {objectIndex}: index {i} names vertex {index} of {record.VertexCount}");
            }

            scratch.Indices[i] = index;
        }

        return null;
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

    /// <summary>The shape's own arrays, filled object by object in stored order.</summary>
    private sealed class ShapeAssembly
    {
        private readonly BsVertexBuffers _vertices;
        private readonly ushort[] _triangles;
        private readonly int[] _lodCounts = new int[3];
        private readonly int[] _cursors = new int[3];
        private int _nextVertex;

        internal ShapeAssembly(PackedCombinedGeometryExtra extra, ulong shapeVertexDesc)
        {
            var vertexCount = 0;
            foreach (var item in extra.Objects)
            {
                vertexCount += item.Vertices * item.Instances.Length;
                for (var k = 0; k < 3; k++)
                {
                    _lodCounts[k] += item.Primitives[k] * item.Instances.Length;
                }
            }

            // Every object's attributes equal the shape's (Full_Precision aside), so the streams are uniform.
            var attributes = Attributes(shapeVertexDesc);
            var hasNormal = (attributes & 0x8) != 0;
            var hasTangent = (attributes & 0x10) != 0;
            _vertices = new BsVertexBuffers(
                new float[vertexCount * 3],
                hasNormal ? new float[vertexCount * 3] : null,
                hasTangent ? new float[vertexCount * 3] : null,
                hasTangent && hasNormal ? new float[vertexCount * 3] : null,
                (attributes & 0x2) != 0 ? new float[vertexCount * 2] : null,
                (attributes & 0x20) != 0 ? new byte[vertexCount * 4] : null);

            // LOD-major (X5): segment k of every object in stored order, each instance in order. The counts equal the
            // stored sizes, which ValidateStoredSums has already checked against the shape's.
            _triangles = new ushort[(_lodCounts[0] + _lodCounts[1] + _lodCounts[2]) * 3];
            _cursors[1] = _lodCounts[0] * 3;
            _cursors[2] = (_lodCounts[0] + _lodCounts[1]) * 3;
        }

        /// <summary>Adds every instance of the next object, whose decoded record is in <paramref name="record" />.</summary>
        internal void Place(PackedCombinedObject item, RecordScratch record)
        {
            var source = record.Buffers;
            var firstVertex = _nextVertex;
            foreach (var instance in item.Instances)
            {
                for (var v = 0; v < item.Vertices; v++)
                {
                    var target = _nextVertex + v;
                    PlacePoint(instance.Transform, source.Positions, v, _vertices.Positions, target);
                    Rotate(instance.Transform, source.Normals, v, _vertices.Normals, target);
                    Rotate(instance.Transform, source.Tangents, v, _vertices.Tangents, target);
                    Rotate(instance.Transform, source.Bitangents, v, _vertices.Bitangents, target);
                    Copy(source.Uvs, v * 2, _vertices.Uvs, target * 2, 2);
                    Copy(source.Colors, v * 4, _vertices.Colors, target * 4, 4);
                }

                _nextVertex += item.Vertices;
            }

            for (var k = 0; k < 3; k++)
            {
                var first = item.IndexOffsets[k];
                var count = 3 * item.Primitives[k];
                for (var j = 0; j < item.Instances.Length; j++)
                {
                    var vertexBase = firstVertex + (j * item.Vertices);
                    for (var i = 0; i < count; i++)
                    {
                        _triangles[_cursors[k]++] = (ushort)(vertexBase + record.Indices[first + i]);
                    }
                }
            }
        }

        internal PrecombinedShapeGeometry Finish() => new(_vertices.Positions, _vertices.Normals, _vertices.Tangents,
            _vertices.Bitangents, _vertices.Uvs, _vertices.Colors, _triangles, _lodCounts);
    }

    /// <summary>One record's decoded vertices and indices, in pooled arrays that every record of the shape reuses.</summary>
    private sealed class RecordScratch(ulong shapeVertexDesc) : IDisposable
    {
        private readonly ulong _attributes = Attributes(shapeVertexDesc);
        private int _vertexCapacity;

        /// <summary>Arrays for the shape's attributes, at least as long as the last record needs.</summary>
        internal BsVertexBuffers Buffers { get; private set; } = new([], null, null, null, null, null);

        internal ushort[] Indices { get; private set; } = [];

        /// <summary>The stored bytes of the record being decoded.</summary>
        internal CombinedRecordBuffer Record { get; } = new();

        internal void Reserve(int vertexCount, int indexCount)
        {
            if (_vertexCapacity < vertexCount)
            {
                ReturnVertices();
                var hasNormal = (_attributes & 0x8) != 0;
                var hasTangent = (_attributes & 0x10) != 0;
                Buffers = new BsVertexBuffers(
                    ArrayPool<float>.Shared.Rent(vertexCount * 3),
                    hasNormal ? ArrayPool<float>.Shared.Rent(vertexCount * 3) : null,
                    hasTangent ? ArrayPool<float>.Shared.Rent(vertexCount * 3) : null,
                    hasTangent && hasNormal ? ArrayPool<float>.Shared.Rent(vertexCount * 3) : null,
                    (_attributes & 0x2) != 0 ? ArrayPool<float>.Shared.Rent(vertexCount * 2) : null,
                    (_attributes & 0x20) != 0 ? ArrayPool<byte>.Shared.Rent(vertexCount * 4) : null);
                _vertexCapacity = vertexCount;
            }

            if (Indices.Length < indexCount)
            {
                Return(Indices);
                Indices = ArrayPool<ushort>.Shared.Rent(indexCount);
            }
        }

        public void Dispose()
        {
            Record.Dispose();
            ReturnVertices();
            Return(Indices);
            Indices = [];
        }

        private void ReturnVertices()
        {
            Return(Buffers.Positions);
            Return(Buffers.Normals);
            Return(Buffers.Tangents);
            Return(Buffers.Bitangents);
            Return(Buffers.Uvs);
            Return(Buffers.Colors);
            Buffers = new BsVertexBuffers([], null, null, null, null, null);
            _vertexCapacity = 0;
        }

        private static void Return<T>(T[]? array)
        {
            if (array is { Length: > 0 })
            {
                ArrayPool<T>.Shared.Return(array);
            }
        }
    }
}
