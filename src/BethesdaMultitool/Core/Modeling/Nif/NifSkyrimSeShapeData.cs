using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Reads the geometry of one placed Skyrim SE shape (cut-2 package K5): BSTriShape and its subclasses
///     BSDynamicTriShape and BSSubIndexTriShape, at 20.2.0.7, user 12, BS 100, little-endian. Their vertices are an
///     interleaved BSVertexDataSSE array selected per vertex by the attribute bits of the Vertex Desc (nif.xml
///     BSVertexDesc, bits 44 to 55), stored in the shape itself when its Data Size is above 0, else (every skinned SE
///     shape) in the NiSkinPartition its skin instance names, with the triangles in the partitions.
/// </summary>
/// <remarks>
///     <para>
///         One decode path: every field here is read from the value tree the schema decoder already built for the block,
///         as <see cref="NifModelGeometryData" /> reads NiTriShapeData; nothing is read from the bytes again. The decoder
///         evaluates nif.xml's <c>arg="Vertex Desc #RSH# 44"</c> and <c>length="Data Size / Vertex Size"</c> with the
///         strict grammar's shift and division (cut-2 package K5), and the shape decodes strictly, so its Vertex Desc
///         stride is proven by exact tiling of the block (control V1 of the K5 census:
///         <c>TestOutput/cut2-k5-skyrim-se-reader-20261012/receipts/k5-census.json</c>).
///     </para>
///     <para>
///         Rules (nif.xml BSVertexDataSSE, each checked on the retail census): positions are float32 whatever the
///         Full_Precision bit says (control V2: every retail SE position lies inside its shape's Bounding Sphere read as
///         float32, not as half floats); normals, tangents and the Y and Z of the bitangent are bytes mapped
///         <c>b / 127.5 - 1</c> (nif.xml's normbyte, Assumed: SkyrimSE.exe not read; it is the mapping BMT's renderer
///         uses, NifSubmeshExtractor.ExtractBsTriShape); the bitangent's X is the float after the position; texture
///         coordinates are half floats widened exactly; vertex colors are bytes / 255. The stored Bitangent runs along
///         +dP/du and the stored Tangent along +dP/dv (control V4), so the typed tangent xyz is the Bitangent and the
///         Tangent enters only the handedness, the same mapping as the earlier keys
///         (<see cref="NifModelGeometryData.TangentMappingRule" />).
///     </para>
///     <para>
///         BSDynamicTriShape (the FaceGen heads and the eyes): its positions are the Vertices array of Vector4 (x, y, z;
///         w is the bitangent X when the descriptor stores tangents, Assumed: nif.xml leaves w unnamed); its descriptor
///         carries no Vertex bit, so the vertex data holds no position. The engine updates that array at run time; the
///         stored one is the rest shape.
///     </para>
///     <para>
///         Skinned shapes: the shape stores Data Size 0 (and Num Vertices 0 on BSTriShape) and its NiSkinPartition stores
///         Vertex Data in shape vertex order, the Vertex Desc again and, per partition, its triangles in shape vertex
///         indices twice (Triangles and Triangles Copy, equal on every retail partition, control P1). The primitive's
///         triangles are the partitions' Triangles Copy in partition order; the partition, which feeds the geometry, must
///         have decoded exactly. The per-vertex bone weights (half) and bone indices (into the owning partition's bones)
///         are counted in the facts and stay in the partition's native state; the skin reader types influences from
///         NiSkinData or the partitions as at the earlier keys.
///     </para>
///     <para>
///         Corrupt input throws <see cref="InvalidDataException" /> naming the block, field and element: a non-finite
///         position (the existing corrupt-input rule), a triangle index at or beyond the vertex count, a field the
///         descriptor names that did not decode, a dynamic vertex count that differs from the vertex data's, or a
///         partition that feeds the geometry and did not decode exactly.
///     </para>
///     <para>
///         Fallout 4 (cut-2 package K6, 20.2.0.7, user 12, BS 130): BSTriShape and its subclasses BSSubIndexTriShape and
///         BSMeshLODTriShape store nif.xml's BSVertexData, which differs from BSVertexDataSSE in one way: the position is
///         a HalfVector3 (with a half-float bitangent X, or an unused ushort) unless the descriptor's Full_Precision bit
///         is set, when it is the Vector3 and float of the SE struct. The schema decoder chooses the struct by those
///         bits, so this reader takes whichever width decoded and widens a half exactly; the census measured the bit
///         against each shape's Bounding Sphere (control V2,
///         <c>TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-census.json</c>). Every Fallout 4 shape stores its
///         own vertex data, skinned ones included (no NiSkinPartition), and a skinned shape's per-vertex Bone Weights
///         (half) and Bone Indices (bytes, into its BSSkin::Instance's Bones) are the skin's influences
///         (<see cref="NifModelGeometryData.VertexSkinLanes" />). A shape whose Data Size is 0 stores no vertex data and
///         yields no primitive. BSSubIndexTriShape's segments and BSMeshLODTriShape's LOD sizes stay native.
///     </para>
///     <para>
///         Fallout 76 (cut-2 package K7, 20.2.0.7, user 12, BS 155): BSTriShape and BSSubIndexTriShape store the same
///         BSVertexData under the same descriptor rules as Fallout 4 (<see cref="NifModelProbe.IsFalloutVertexDataKey" />;
///         measured on the Fallout 76 archives: <c>TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-census-*.json</c>),
///         with nif.xml's Bounding Box (center and half-extents) after the Bounding Sphere, kept as a native fact. Every
///         Fallout 76 shape keeps its own vertex data, skinned ones included, and a skinned shape's lanes are its skin's
///         influences as at the Fallout 4 key.
///     </para>
/// </remarks>
internal static class NifSkyrimSeShapeData
{
    /// <summary>The Skyrim SE shape type.</summary>
    public const string TriShapeType = "BSTriShape";

    /// <summary>The Skyrim SE shape whose positions live in a separate Vector4 array (FaceGen heads, eyes).</summary>
    public const string DynamicTriShapeType = "BSDynamicTriShape";

    /// <summary>The Skyrim SE shape with triangle segments.</summary>
    public const string SubIndexTriShapeType = "BSSubIndexTriShape";

    /// <summary>The Fallout 4 shape with three LOD triangle counts (cut-2 package K6; nif.xml defines it for FO4 only).</summary>
    public const string MeshLodTriShapeType = "BSMeshLODTriShape";

    /// <summary>nif.xml VertexAttribute bit 0, Vertex.</summary>
    public const int VertexBit = 0x001;

    /// <summary>nif.xml VertexAttribute bit 1, UVs.</summary>
    public const int UvBit = 0x002;

    /// <summary>nif.xml VertexAttribute bit 3, Normals.</summary>
    public const int NormalBit = 0x008;

    /// <summary>nif.xml VertexAttribute bit 4, Tangents.</summary>
    public const int TangentBit = 0x010;

    /// <summary>nif.xml VertexAttribute bit 5, Vertex_Colors.</summary>
    public const int ColorBit = 0x020;

    /// <summary>nif.xml VertexAttribute bit 6, Skinned.</summary>
    public const int SkinnedBit = 0x040;

    /// <summary>nif.xml VertexAttribute bit 8, Eye_Data.</summary>
    public const int EyeBit = 0x100;

    /// <summary>nif.xml VertexAttribute bit 10, Full_Precision (positions are float32 in SE whatever it says).</summary>
    public const int FullPrecisionBit = 0x400;

    /// <summary>The byte to unit mapping recorded in native state.</summary>
    public const string ByteMappingRule =
        "normals, tangents and bitangent Y and Z: b / 127.5 - 1 (nif.xml normbyte; Assumed, SkyrimSE.exe not read; " +
        "the mapping BMT's renderer uses); colors: b / 255";

    /// <summary>The evidence for the tangent mapping at this key, recorded in native state.</summary>
    public const string TangentEvidence =
        "measured 2026-10-12 against the UV derivatives of the SE vertex data (control V4, " +
        "TestOutput/cut2-k5-skyrim-se-reader-20261012/receipts/k5-census.json): the stored Bitangent (X after the " +
        "position, Y and Z in the normal's and tangent's fourth bytes) runs along +dP/du and the stored Tangent along " +
        "+dP/dv, as the earlier keys' Bitangents and Tangents arrays do";

    /// <summary>
    ///     True for the shape types whose vertices are BSVertexDataSSE (cut-2 package K5) or BSVertexData (cut-2 package
    ///     K6: BSMeshLODTriShape is Fallout 4's own).
    /// </summary>
    public static bool IsVertexDataShape(string type)
    {
        return type is TriShapeType or DynamicTriShapeType or SubIndexTriShapeType or MeshLodTriShapeType;
    }

    /// <summary>Reads one placed shape's geometry (see the type remarks).</summary>
    /// <param name="state">The read state.</param>
    /// <param name="shape">
    ///     A BSTriShape, BSDynamicTriShape, BSSubIndexTriShape or BSMeshLODTriShape that decoded strictly.
    /// </param>
    /// <param name="diagnostics">Where non-finite texture-coordinate and tangent diagnostics go.</param>
    /// <param name="cancellationToken">Observed per 4096 vertices.</param>
    /// <exception cref="InvalidDataException">See the type remarks.</exception>
    public static NifModelGeometryData Read(NifModelReadState state, NifDecodedBlock shape,
        NifModelDiagnosticSink diagnostics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (!NifModelProbe.IsVertexDataKey(state.Info.BinaryVersion, state.Info.UserVersion, state.Info.BsVersion,
                state.Info.IsBigEndian))
        {
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.OtherGeometryReason,
                "a BSTriShape is read only at the Skyrim SE key (20.2.0.7, user 12, BS 100, little-endian), the " +
                "Fallout 4 key (BS 130) and the Fallout 76 key (BS 155)");
        }

        // Cut-2 package K7: Fallout 76 stores the Fallout 4 BSVertexData, so every Fallout 4 rule below holds there too.
        var fallout4 = NifModelProbe.IsFalloutVertexDataKey(state.Info.BinaryVersion, state.Info.UserVersion,
            state.Info.BsVersion, state.Info.IsBigEndian);
        var fallout76 = NifModelProbe.IsFallout76Key(state.Info.BinaryVersion, state.Info.UserVersion,
            state.Info.BsVersion, state.Info.IsBigEndian);

        var facts = new JsonObject
        {
            ["shapeType"] = shape.Type,
            ["shapeNumVertices"] = Integer(shape, shape.Root, "Num Vertices"),
            ["shapeNumTriangles"] = Integer(shape, shape.Root, "Num Triangles"),
            ["shapeDataSize"] = Integer(shape, shape.Root, "Data Size"),
            ["boundingSphere"] = Field(shape.Root, "Bounding Sphere"),
            ["particleDataSize"] = Field(shape.Root, "Particle Data Size")
        };
        if (fallout76)
        {
            facts["boundingBox"] = Field(shape.Root, "Bounding Box");
        }
        var descriptor = Descriptor(shape, shape.Root);
        NifArrayValue vertexData;
        NifDecodedBlock vertexBlock;
        int[] stored;
        if (Integer(shape, shape.Root, "Data Size") > 0)
        {
            vertexBlock = shape;
            vertexData = VertexArray(shape, shape.Root, "Vertex Data");
            stored = Triangles(shape, shape.Root, "Triangles");
            facts["source"] = "the shape's own Vertex Data and Triangles (Data Size above 0)";
        }
        else if (fallout4)
        {
            // Cut-2 package K6: a Fallout 4 shape keeps its vertices in itself, skinned or not; Data Size 0 stores none
            // (the precombined meshes: every shape of the MeshesExtra archive, whose geometry the NIF does not hold).
            // Cut-2 package K7: the same holds at the Fallout 76 key.
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason, string.Create(
                CultureInfo.InvariantCulture,
                $"it stores no vertex data: its Data Size is 0 (Num Vertices {facts["shapeNumVertices"]}, Num " +
                $"Triangles {facts["shapeNumTriangles"]}; a {(fallout76 ? "Fallout 76" : "Fallout 4")} shape has no " +
                $"NiSkinPartition, and a precombined mesh's geometry is not stored in the NIF)"));
        }
        else if (Partition(state, shape) is { } partition)
        {
            if (!partition.IsComplete)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {partition.Index} ({partition.Type}) holds the vertex data of block {shape.Index} " +
                    $"({shape.Type}) but did not decode exactly: {DecodeDetail(partition)}"));
            }

            if (Integer(partition, partition.Root, "Data Size") <= 0)
            {
                return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason, string.Create(
                    CultureInfo.InvariantCulture,
                    $"it stores no vertex data: its Data Size is 0 and so is its NiSkinPartition's (block " +
                    $"{partition.Index})"));
            }

            vertexBlock = partition;
            var partitionDescriptor = Descriptor(partition, partition.Root);
            facts["source"] = string.Create(CultureInfo.InvariantCulture,
                $"NiSkinPartition block {partition.Index}: its Vertex Data, and the partitions' Triangles Copy in " +
                $"partition order (the shape's Data Size is 0)");
            facts["partitionBlock"] = partition.Index;
            facts["partitionVertexDesc"] = Hex(partitionDescriptor);
            facts["partitionVertexDescEqualsShape"] = partitionDescriptor == descriptor;
            descriptor = partitionDescriptor;
            vertexData = VertexArray(partition, partition.Root, "Vertex Data");
            stored = PartitionTriangles(partition, facts);
        }
        else
        {
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason,
                "it stores no vertex data: its Data Size is 0 and it names no NiSkinPartition");
        }

        var attributes = (int)((descriptor >> 44) & 0xFFF);
        facts["vertexDesc"] = Hex(descriptor);
        facts["vertexAttributes"] = AttributeNames(attributes);
        facts["vertexStride"] = (int)(descriptor & 0xF) * 4;
        facts["vertexStruct"] = fallout4 ? "BSVertexData" : "BSVertexDataSSE";
        if (fallout4)
        {
            facts["positionPrecision"] = (attributes & (VertexBit | FullPrecisionBit)) switch
            {
                VertexBit | FullPrecisionBit => "float32 (Full_Precision set)",
                VertexBit => "half float (Full_Precision clear), widened exactly",
                _ => "none (Vertex bit clear)"
            };
        }

        var vertexCount = vertexData.Count;
        cancellationToken.ThrowIfCancellationRequested();
        if (vertexCount == 0)
        {
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason, "it stores no vertices");
        }

        for (var i = 0; i < stored.Length; i++)
        {
            if (stored[i] >= vertexCount)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {vertexBlock.Index} ({vertexBlock.Type}), triangle {i / 3} of block {shape.Index} " +
                    $"({shape.Type}): vertex index {stored[i]} is not below the {vertexCount} stored vertices."));
            }
        }

        var streams = Decode(vertexBlock, vertexData, attributes, fallout4, cancellationToken);
        if (string.Equals(shape.Type, DynamicTriShapeType, StringComparison.Ordinal))
        {
            ApplyDynamic(shape, streams, vertexCount, facts);
        }
        else if (streams.Positions is null)
        {
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason,
                "its vertex descriptor stores no position (Vertex bit clear)");
        }

        if (string.Equals(shape.Type, SubIndexTriShapeType, StringComparison.Ordinal))
        {
            facts["segments"] = new JsonObject
            {
                ["numPrimitives"] = Field(shape.Root, "Num Primitives"),
                ["numSegments"] = Field(shape.Root, "Num Segments"),
                ["totalSegments"] = Field(shape.Root, "Total Segments"),
                ["segment"] = Field(shape.Root, "Segment"),
                ["segmentData"] = Field(shape.Root, "Segment Data"),
                ["rule"] = "every stored triangle is drawn; the segments (and at BS 130 their sub-segments, shared data " +
                           "and .ssf file) stay native"
            };
        }

        var ushorts = new ushort[stored.Length];
        for (var i = 0; i < stored.Length; i++)
        {
            ushorts[i] = (ushort)stored[i];
        }

        var triangulation = NifStripTriangulator.FilterList(ushorts);
        if (triangulation.StoredTriangles == 0)
        {
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason,
                "it stores no triangles");
        }

        if (triangulation.KeptTriangles == 0)
        {
            return NifModelGeometryData.Untyped(shape, NifModelCoverage.EmptyGeometryReason, string.Create(
                CultureInfo.InvariantCulture,
                $"all {triangulation.StoredTriangles} stored triangle(s) repeat a vertex index"));
        }

        RequireFinitePositions(shape, vertexBlock, streams);
        facts["byteMapping"] = ByteMappingRule;
        facts["skinLanes"] = streams.SkinLanes;
        if (streams.EyeData is { } eye)
        {
            facts["eyeData"] = EyeFacts(eye);
        }

        return NifModelGeometryData.FromVertexData(shape, vertexCount, streams.Positions!, streams.Normals,
            streams.TexCoords, streams.Colors, streams.BitangentVectors, streams.Tangents, triangulation, diagnostics,
            facts, ReferenceEquals(vertexBlock, shape) ? null : vertexBlock.Index, streams.Lanes);
    }

    /// <summary>The NiSkinPartition the shape's skin instance names, or null when it names none.</summary>
    /// <exception cref="InvalidDataException">The skin or partition link names a block of the wrong type.</exception>
    private static NifDecodedBlock? Partition(NifModelReadState state, NifDecodedBlock shape)
    {
        if (!NifModelSkinReader.SkinLinkValue(shape, out var value) || value is not NifRefValue { IsNone: false } link)
        {
            return null;
        }

        if ((uint)link.Index >= (uint)state.Blocks.Count ||
            !state.Schema.Inherits(state.Blocks[link.Index].Type, NifModelSkinReader.SkinInstanceType))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {shape.Index} ({shape.Type}) links block {link.Index} as its Skin, which is not an " +
                $"NiSkinInstance."));
        }

        var (_, partitionLink) = NifSkinInstanceView.TryReadLinks(state.Blocks[link.Index], state.Blocks.Count);
        if (partitionLink is not { } partition)
        {
            return null;
        }

        return state.Schema.Inherits(state.Blocks[partition].Type, "NiSkinPartition")
            ? state.Blocks[partition]
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {link.Index} ({state.Blocks[link.Index].Type}) links block {partition} as its Skin " +
                $"Partition, which is not an NiSkinPartition."));
    }

    /// <summary>
    ///     The partitions' Triangles Copy, concatenated in partition order (shape vertex indices), with the per-partition
    ///     comparison against the stored Triangles recorded in the facts.
    /// </summary>
    private static int[] PartitionTriangles(NifDecodedBlock partition, JsonObject facts)
    {
        if (!partition.Root.TryGet("Partitions", out var value) || value is not NifArrayValue { IsRows: false } list)
        {
            throw Shape(partition, "Partitions", "a list of partitions");
        }

        var result = new List<int>();
        var copyEqualsTriangles = 0;
        var trianglesAbsent = 0;
        var counts = new JsonArray();
        for (var p = 0; p < list.Count; p++)
        {
            if (list.Items[p] is not NifStructValue item)
            {
                throw Shape(partition, "Partitions", "a SkinPartition struct");
            }

            var copy = Triangles(partition, item, "Triangles Copy");
            result.AddRange(copy);
            counts.Add((JsonNode)copy.Length);
            if (item.TryGet("Triangles", out var listed) && listed is NifUInt16ArrayValue { ComponentsPerElement: 3 } t)
            {
                copyEqualsTriangles += SameIndices(t.Values, copy) ? 1 : 0;
            }
            else
            {
                trianglesAbsent++;
            }
        }

        facts["partitionTriangles"] = new JsonObject
        {
            ["partitions"] = list.Count,
            ["indicesPerPartition"] = counts,
            ["copyEqualsTriangles"] = copyEqualsTriangles,
            ["trianglesAbsent"] = trianglesAbsent,
            ["rule"] = "the primitive's triangles are every partition's Triangles Copy in partition order, in shape " +
                       "vertex indices; on every retail partition they equal the partition's Triangles (control P1)"
        };
        return result.ToArray();
    }

    /// <summary>
    ///     Decodes every vertex of a BSVertexDataSSE or (Fallout 4) BSVertexData array (see the type remarks for the
    ///     rules); at the Fallout 4 key a skinned shape's lanes are kept for its BSSkin skin.
    /// </summary>
    private static Streams Decode(NifDecodedBlock block, NifArrayValue vertexData, int attributes, bool fallout4,
        CancellationToken cancellationToken)
    {
        var count = vertexData.Count;
        var hasPosition = (attributes & VertexBit) != 0;
        var hasBitangentX = hasPosition && (attributes & (VertexBit | TangentBit)) == (VertexBit | TangentBit);
        var hasNormal = (attributes & NormalBit) != 0;
        var hasTangent = (attributes & (NormalBit | TangentBit)) == (NormalBit | TangentBit);
        var positions = hasPosition ? new float[count * 3] : null;
        var bitangentX = hasBitangentX ? new float[count] : null;
        var normals = hasNormal ? new float[count * 3] : null;
        var bitangentYz = hasNormal ? new float[count * 2] : null;
        var tangents = hasTangent ? new float[count * 3] : null;
        var texCoords = (attributes & UvBit) != 0 ? new float[count * 2] : null;
        var colors = (attributes & ColorBit) != 0 ? new byte[count * 4] : null;
        var eye = (attributes & EyeBit) != 0 ? new float[count] : null;
        var skinned = (attributes & SkinnedBit) != 0;
        var laneWeights = fallout4 && skinned ? new float[count * 4] : null;
        var laneBones = fallout4 && skinned ? new byte[count * 4] : null;
        int weightSumNotOne = 0, nonZeroSlot3 = 0, nonFiniteWeights = 0;
        for (var v = 0; v < count; v++)
        {
            if ((v & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (vertexData.Items[v] is not NifStructValue vertex)
            {
                throw Shape(block, "Vertex Data", "BSVertexDataSSE structs", v);
            }

            if (positions is not null)
            {
                Vector3Bits(block, vertex, "Vertex", v, positions);
            }

            if (bitangentX is not null)
            {
                bitangentX[v] = Scalar(block, vertex, "Bitangent X", v);
            }

            if (texCoords is not null)
            {
                var uv = StructField(block, vertex, "UV", v);
                texCoords[v * 2] = Half(block, uv, "u", v);
                texCoords[v * 2 + 1] = Half(block, uv, "v", v);
            }

            if (normals is not null)
            {
                ByteTriple(block, vertex, "Normal", v, normals);
                bitangentYz![v * 2] = Unit(ByteField(block, vertex, "Bitangent Y", v));
            }

            if (tangents is not null)
            {
                ByteTriple(block, vertex, "Tangent", v, tangents);
                bitangentYz![v * 2 + 1] = Unit(ByteField(block, vertex, "Bitangent Z", v));
            }

            if (colors is not null)
            {
                var color = StructField(block, vertex, "Vertex Colors", v);
                colors[v * 4] = ByteField(block, color, "r", v);
                colors[v * 4 + 1] = ByteField(block, color, "g", v);
                colors[v * 4 + 2] = ByteField(block, color, "b", v);
                colors[v * 4 + 3] = ByteField(block, color, "a", v);
            }

            if (skinned)
            {
                var (sum, slot3, finite) = Weights(block, vertex, v, laneWeights, laneBones);
                weightSumNotOne += Math.Abs(sum - 1f) > 1e-3f ? 1 : 0;
                nonZeroSlot3 += slot3 ? 1 : 0;
                nonFiniteWeights += finite ? 0 : 1;
            }

            if (eye is not null)
            {
                eye[v] = FloatField(block, vertex, "Eye Data", v);
            }
        }

        var skinRule = fallout4
            ? "four half-float Bone Weights and four Bone Indices into the BSSkin::Instance's Bones per " +
              "vertex: the skin's influences when the shape links one (cut-2 package K6)"
            : "four half-float Bone Weights and four Bone Indices into the owning partition's bones " +
              "per vertex: kept as the NiSkinPartition block's native state; the skin is typed from " +
              "NiSkinData or the partitions";

        var streams = new Streams
        {
            Positions = positions,
            BitangentX = bitangentX,
            Normals = normals,
            Tangents = tangents,
            TexCoords = texCoords,
            Colors = colors,
            EyeData = eye,
            Lanes = laneWeights is null ? null : new NifVertexSkinLanes(laneWeights, laneBones!),
            SkinLanes = skinned
                ? new JsonObject
                {
                    ["present"] = true,
                    ["verticesWithWeightSumNotOne"] = weightSumNotOne,
                    ["verticesWithFourthWeight"] = nonZeroSlot3,
                    ["verticesWithNonFiniteWeights"] = nonFiniteWeights,
                    ["rule"] = skinRule
                }
                : new JsonObject { ["present"] = false }
        };
        if (tangents is not null && bitangentX is not null)
        {
            streams.BitangentVectors = Bitangents(bitangentX, bitangentYz!, count);
        }
        else if (tangents is not null)
        {
            // The Y and Z are kept until a dynamic shape supplies the X (ApplyDynamic).
            streams.BitangentVectors = Bitangents(new float[count], bitangentYz!, count);
        }

        return streams;
    }

    /// <summary>
    ///     A BSDynamicTriShape's positions from its Vertices array (Vector4 per vertex; w is the bitangent X when the
    ///     descriptor stores tangents), which must hold one entry per stored vertex.
    /// </summary>
    private static void ApplyDynamic(NifDecodedBlock shape, Streams streams, int vertexCount, JsonObject facts)
    {
        if (!shape.Root.TryGet("Vertices", out var value) ||
            value is not NifFloatArrayValue { ComponentsPerElement: 4 } dynamic)
        {
            throw Shape(shape, "Vertices", "a Vector4 array");
        }

        if (dynamic.Count != vertexCount)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {shape.Index} ({shape.Type}) stores {dynamic.Count} dynamic Vertices for {vertexCount} " +
                $"stored vertices."));
        }

        var positions = new float[vertexCount * 3];
        for (var v = 0; v < vertexCount; v++)
        {
            positions[v * 3] = dynamic.Get(v, 0);
            positions[v * 3 + 1] = dynamic.Get(v, 1);
            positions[v * 3 + 2] = dynamic.Get(v, 2);
            if (streams.BitangentVectors is { } bitangents && streams.BitangentX is null)
            {
                bitangents[v * 3] = dynamic.Get(v, 3);
            }
        }

        facts["dynamic"] = new JsonObject
        {
            ["vertices"] = dynamic.Count,
            ["vertexDataStoresPositions"] = streams.Positions is not null,
            ["rule"] = "positions are the Vertices array's x, y and z (the rest shape the engine updates at run time); " +
                       "w is the bitangent X when the descriptor stores tangents (Assumed: nif.xml leaves w unnamed)"
        };
        streams.Positions = positions;
        streams.PositionField = "Vertices";
    }

    /// <summary>Throws for the first non-finite position (the existing corrupt-input rule).</summary>
    private static void RequireFinitePositions(NifDecodedBlock shape, NifDecodedBlock vertexBlock, Streams streams)
    {
        var positions = streams.Positions!;
        for (var i = 0; i < positions.Length; i++)
        {
            if (!float.IsFinite(positions[i]))
            {
                var owner = string.Equals(streams.PositionField, "Vertices", StringComparison.Ordinal)
                    ? shape
                    : vertexBlock;
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {owner.Index} ({owner.Type}), field '{streams.PositionField}' element {i / 3} " +
                    $"component {i % 3}: the value 0x{BitConverter.SingleToUInt32Bits(positions[i]):X8} is not " +
                    $"finite."));
            }
        }
    }

    private static float[] Bitangents(float[] x, float[] yz, int count)
    {
        var result = new float[count * 3];
        for (var v = 0; v < count; v++)
        {
            result[v * 3] = x[v];
            result[v * 3 + 1] = yz[v * 2];
            result[v * 3 + 2] = yz[v * 2 + 1];
        }

        return result;
    }

    private static (float Sum, bool Slot3, bool Finite) Weights(NifDecodedBlock block, NifStructValue vertex, int v,
        float[]? laneWeights, byte[]? laneBones)
    {
        if (!vertex.TryGet("Bone Weights", out var value) || value is not NifArrayValue { Count: 4 } weights)
        {
            throw Shape(block, "Vertex Data", "four Bone Weights", v);
        }

        if (!vertex.TryGet("Bone Indices", out var indices) || indices is not NifByteArrayValue { Count: 4 } bones)
        {
            throw Shape(block, "Vertex Data", "four Bone Indices", v);
        }

        if (laneBones is not null)
        {
            bones.Bytes.Span.CopyTo(laneBones.AsSpan(v * 4, 4));
        }

        var sum = 0f;
        var finite = true;
        var slot3 = false;
        for (var k = 0; k < 4; k++)
        {
            if (weights.Items[k] is not NifHalfFloatValue half)
            {
                throw Shape(block, "Vertex Data", "half-float Bone Weights", v);
            }

            var weight = half.ToSingle();
            if (laneWeights is not null)
            {
                laneWeights[v * 4 + k] = weight;
            }

            finite &= float.IsFinite(weight);
            sum += weight;
            slot3 |= k == 3 && weight != 0f;
        }

        return (sum, slot3, finite);
    }

    private static JsonObject EyeFacts(float[] eye)
    {
        var distinct = new SortedSet<float>();
        var nonFinite = 0;
        foreach (var value in eye)
        {
            if (!float.IsFinite(value))
            {
                nonFinite++;
            }
            else if (distinct.Count < NifModelNativeValues.MaximumInlineElements)
            {
                distinct.Add(value);
            }
        }

        return new JsonObject
        {
            ["vertices"] = eye.Length,
            ["distinctValues"] = new JsonArray(distinct.Select(value => (JsonNode?)NifModelNativeValues.Float(value))
                .ToArray()),
            ["nonFinite"] = nonFinite,
            ["rule"] = "the per-vertex Eye Data float (nif.xml VertexAttribute bit 8) has no Shared carrier and stays " +
                       "native state"
        };
    }

    /// <summary>The byte to unit mapping of nif.xml's normbyte, as BMT's renderer evaluates it.</summary>
    private static float Unit(byte value)
    {
        return value / 127.5f - 1f;
    }

    /// <summary>
    ///     A position: a Vector3 of floats, or (Fallout 4, Full_Precision clear) a HalfVector3 widened exactly; the decoder
    ///     chose the struct by the descriptor's bits.
    /// </summary>
    private static void Vector3Bits(NifDecodedBlock block, NifStructValue vertex, string field, int v, float[] target)
    {
        var vector = StructField(block, vertex, field, v);
        target[v * 3] = Scalar(block, vector, "x", v);
        target[v * 3 + 1] = Scalar(block, vector, "y", v);
        target[v * 3 + 2] = Scalar(block, vector, "z", v);
    }

    /// <summary>A float, or a half float widened exactly (BSVertexData's half-precision position and bitangent X).</summary>
    private static float Scalar(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value)
            ? value switch
            {
                NifFloatValue single => single.Value,
                NifHalfFloatValue half => half.ToSingle(),
                _ => throw Shape(block, field, "a float or half float", v)
            }
            : throw Shape(block, field, "a float or half float", v);
    }

    private static void ByteTriple(NifDecodedBlock block, NifStructValue vertex, string field, int v, float[] target)
    {
        var vector = StructField(block, vertex, field, v);
        target[v * 3] = Unit(ByteField(block, vector, "x", v));
        target[v * 3 + 1] = Unit(ByteField(block, vector, "y", v));
        target[v * 3 + 2] = Unit(ByteField(block, vector, "z", v));
    }

    private static NifStructValue StructField(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifStructValue result
            ? result
            : throw Shape(block, field, "a struct", v);
    }

    private static float FloatField(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifFloatValue single
            ? single.Value
            : throw Shape(block, field, "a float", v);
    }

    private static float Half(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifHalfFloatValue half
            ? half.ToSingle()
            : throw Shape(block, field, "a half float", v);
    }

    private static byte ByteField(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifIntegerValue { ByteWidth: 1 } integer
            ? (byte)integer.RawBits
            : throw Shape(block, field, "a byte", v);
    }

    private static NifArrayValue VertexArray(NifDecodedBlock block, NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) && value is NifArrayValue { IsRows: false } array
            ? array
            : throw Shape(block, field, "a list of BSVertexDataSSE structs");
    }

    private static int[] Triangles(NifDecodedBlock block, NifStructValue owner, string field)
    {
        if (!owner.TryGet(field, out var value))
        {
            return [];
        }

        if (value is not NifUInt16ArrayValue { ComponentsPerElement: 3 } triangles)
        {
            throw Shape(block, field, "a Triangle array");
        }

        var result = new int[triangles.Values.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = triangles.Values[i];
        }

        return result;
    }

    private static ulong Descriptor(NifDecodedBlock block, NifStructValue owner)
    {
        return owner.TryGet("Vertex Desc", out var value) && value is NifIntegerValue { ByteWidth: 8 } descriptor
            ? descriptor.RawBits
            : throw Shape(block, "Vertex Desc", "a 64-bit BSVertexDesc");
    }

    private static long Integer(NifDecodedBlock block, NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) && value is NifIntegerValue integer
            ? integer.Value
            : throw Shape(block, field, "an integer");
    }

    private static JsonNode? Field(NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) ? NifModelNativeValues.ToJson(value) : null;
    }

    private static JsonArray AttributeNames(int attributes)
    {
        string[] names =
        [
            "Vertex", "UVs", "UVs_2", "Normals", "Tangents", "Vertex_Colors", "Skinned", "Land_Data", "Eye_Data",
            "Instance", "Full_Precision"
        ];
        var result = new JsonArray();
        for (var bit = 0; bit < names.Length; bit++)
        {
            if ((attributes & (1 << bit)) != 0)
            {
                result.Add((JsonNode)names[bit]);
            }
        }

        return result;
    }

    private static string Hex(ulong value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X16}");
    }

    private static string DecodeDetail(NifDecodedBlock block)
    {
        return block.Failure?.Message ??
               (block.Problems.Count > 0
                   ? block.Problems[0].Message
                   : string.Create(CultureInfo.InvariantCulture,
                       $"consumed {block.ConsumedBytes} of {block.Size} bytes"));
    }

    private static InvalidDataException Shape(NifDecodedBlock block, string field, string expected, int vertex = -1)
    {
        var where = vertex < 0
            ? $"'{field}'"
            : string.Create(CultureInfo.InvariantCulture, $"vertex {vertex} '{field}'");
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"NIF block {block.Index} ({block.Type}) did not decode {where} as {expected}."));
    }

    private static bool SameIndices(ReadOnlySpan<ushort> stored, int[] copy)
    {
        if (stored.Length != copy.Length)
        {
            return false;
        }

        for (var i = 0; i < copy.Length; i++)
        {
            if (stored[i] != copy[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The decoded vertex streams, element-major, in stored vertex order.</summary>
    private sealed class Streams
    {
        public float[]? Positions { get; set; }

        public float[]? BitangentX { get; init; }

        public float[]? Normals { get; init; }

        public float[]? Tangents { get; init; }

        public float[]? BitangentVectors { get; set; }

        public float[]? TexCoords { get; init; }

        public byte[]? Colors { get; init; }

        public float[]? EyeData { get; init; }

        public JsonObject SkinLanes { get; init; } = new();

        public NifVertexSkinLanes? Lanes { get; init; }

        public string PositionField { get; set; } = "Vertex Data";
    }
}
