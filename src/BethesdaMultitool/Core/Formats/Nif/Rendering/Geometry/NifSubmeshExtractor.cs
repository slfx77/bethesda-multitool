using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     Extracts renderable submeshes from NiTriShapeData and NiTriStripsData blocks.
/// </summary>
internal static class NifSubmeshExtractor
{
    private static readonly Logger Log = Logger.Instance;

    internal static RenderableSubmesh? ExtractSubmesh(
        byte[] data,
        NifInfo nif,
        int shapeIndex,
        int dataIndex,
        Dictionary<int, Matrix4x4> worldTransforms,
        string? shapeName = null,
        NifShaderTextureMetadata? shaderMetadata = null,
        string? diffuseTexturePath = null,
        string? normalMapTexturePath = null,
        bool isEmissive = false,
        ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)? skinning = null,
        bool useVertexColors = true,
        bool isDoubleSided = false,
        bool hasAlphaBlend = false,
        bool hasAlphaTest = false,
        byte alphaTestThreshold = 128,
        byte alphaTestFunction = 4,
        bool isEyeEnvmap = false,
        float envMapScale = 0f,
        byte srcBlendMode = 6,
        byte dstBlendMode = 7,
        float materialAlpha = 1f,
        float materialGlossiness = 10f,
        (float R, float G, float B) specularColor = default,
        bool useDualQuaternionSkinning = false,
        float[]? preSkinMorphDeltas = null,
        Func<string, byte[]?>? externalMeshLoader = null,
        Action<string>? onExternalMeshDecodeFailure = null,
        StarfieldMaterialColorPolicy starfieldColorPolicy = default,
        StarfieldMaterialAlphaPolicy starfieldAlphaPolicy = default,
        PrecombinedModelGeometry? precombinedGeometry = null,
        SkyrimSePartitionMeshReader? partitionMeshes = null)
    {
        var dataBlock = nif.Blocks[dataIndex];
        worldTransforms.TryGetValue(shapeIndex, out var transform);
        if (transform == default)
        {
            transform = Matrix4x4.Identity;
        }

        // Morrowind (NIF 4.0.0.2) NiTri*Data uses a distinct NiGeometryData layout (no Group ID,
        // 32-bit booleans, an always-present Bounding Sphere, and the legacy Data Flags + Has UV
        // before the UV sets), so it takes a dedicated reader rather than the FNV/Oblivion one.
        var submesh = NifVersions.IsLegacyNetImmerse(nif.BinaryVersion)
                      && dataBlock.TypeName is "NiTriShapeData" or "NiTriStripsData"
            ? ExtractLegacyNetImmerseGeometryData(
                data,
                dataBlock,
                nif.IsBigEndian,
                transform,
                skinning,
                useDualQuaternionSkinning,
                preSkinMorphDeltas,
                shapeName)
            : NifTriangleDataTypes.FieldType(dataBlock.TypeName) switch
            {
                "NiTriShapeData" => ExtractTriShapeData(
                    data,
                    dataBlock,
                    nif.IsBigEndian,
                    nif.BsVersion,
                    nif.BinaryVersion,
                    transform,
                    skinning,
                    useDualQuaternionSkinning,
                    preSkinMorphDeltas,
                    shapeName,
                    sourceNif: nif,
                    sourceShapeIndex: shapeIndex),
                "NiTriStripsData" => ExtractTriStripsData(
                    data,
                    dataBlock,
                    nif.IsBigEndian,
                    nif.BsVersion,
                    nif.BinaryVersion,
                    transform,
                    skinning,
                    useDualQuaternionSkinning,
                    preSkinMorphDeltas,
                    shapeName,
                    nif,
                    shapeIndex),
                // BSTriShape and its variants are self-contained (the shape block IS its own data block,
                // so dataIndex == shapeIndex). Skyrim SE / Fallout 4 / Fallout 76 geometry. A Fallout 4
                // precombined shape (Data Size 0 with a packed extra) takes its geometry from the .csg records
                // through the per-model object when one is supplied (FO4-PRECOMBINE 3.14); without it, it stays
                // empty as before.
                "BSTriShape" or "BSSubIndexTriShape" or "BSMeshLODTriShape" or "BSDynamicTriShape"
                    => precombinedGeometry is not null &&
                       NifSceneGraphBlockReader.IsPackedCombinedShape(data, nif, shapeIndex, out _)
                        ? ExtractPrecombinedShape(data, dataBlock, nif, shapeIndex, transform, shapeName,
                            precombinedGeometry)
                        : ExtractPartitionShape(partitionMeshes, shapeIndex, worldTransforms, shapeName) ??
                          ExtractBsTriShape(data, dataBlock, nif.IsBigEndian, nif.BsVersion, nif.BinaryVersion,
                              transform, shapeName),
                // Starfield. The block holds NO vertex data — it names an external geometries\ blob,
                // so this arm is inert without a loader (standalone callers that have no archive
                // simply get no geometry rather than a wrong mesh).
                "BSGeometry" => ExtractBsGeometry(
                    data, dataBlock, nif, transform, shapeName, externalMeshLoader,
                    onExternalMeshDecodeFailure, starfieldColorPolicy, starfieldAlphaPolicy),
                _ => null
            };

        // Classic Skyrim's internally-skinned trees omit the NiTriShapeData triangle list and keep
        // topology only in NiSkinPartition. Retry only the otherwise-empty NiTriShapeData case so
        // ordinary geometry pays no partition-parse cost and authored local triangles stay primary.
        if (submesh == null && dataBlock.TypeName == "NiTriShapeData" &&
            TryExtractSkinPartitionTriangles(data, nif, shapeIndex) is { Length: > 0 } partitionTriangles)
        {
            submesh = ExtractTriShapeData(
                data,
                dataBlock,
                nif.IsBigEndian,
                nif.BsVersion,
                nif.BinaryVersion,
                transform,
                skinning,
                useDualQuaternionSkinning,
                preSkinMorphDeltas,
                shapeName,
                partitionTriangles,
                nif,
                shapeIndex);
        }

        if (submesh == null)
        {
            return null;
        }

        // Starfield's CDB policy is authoritative for external-mesh colour. The generic
        // useVertexColors argument comes from NIF shader flags/defaults that predate CE2 and must
        // not globally opt every BSGeometry colour stream into albedo modulation.
        var effectiveUseVertexColors = dataBlock.TypeName == "BSGeometry"
            ? submesh.VertexColors is not null
            : useVertexColors;

        return new RenderableSubmesh
        {
            ShapeName = shapeName,
            Positions = submesh.Positions,
            LocalBounds = submesh.LocalBounds,
            Triangles = submesh.Triangles,
            Normals = submesh.Normals,
            UVs = submesh.UVs,
            VertexColors = submesh.VertexColors,
            StarfieldMaterialColor = submesh.StarfieldMaterialColor,
            StarfieldMaterialAlpha = submesh.StarfieldMaterialAlpha,
            StarfieldMeshVertexColors = submesh.StarfieldMeshVertexColors,
            StarfieldMeshHasSecondUvSet = submesh.StarfieldMeshHasSecondUvSet,
            Tangents = submesh.Tangents,
            Bitangents = submesh.Bitangents,
            BindPosePositions = submesh.BindPosePositions,
            ShaderMetadata = shaderMetadata,
            DiffuseTexturePath = diffuseTexturePath,
            NormalMapTexturePath = normalMapTexturePath,
            IsEmissive = isEmissive,
            UseVertexColors = effectiveUseVertexColors,
            // CE2 Multiply/Lerp tint alpha is shader data, never coverage. The separately decoded
            // AlphaSettings state below alone can activate slot-2 red-channel cutout.
            UseVertexAlphaForOpacity = dataBlock.TypeName != "BSGeometry",
            IsDoubleSided = isDoubleSided,
            HasAlphaBlend = !submesh.StarfieldMaterialAlpha.IsLayer0OpacityCutout && hasAlphaBlend,
            HasAlphaTest = submesh.StarfieldMaterialAlpha.IsLayer0OpacityCutout || hasAlphaTest,
            AlphaTestThreshold = submesh.StarfieldMaterialAlpha.IsLayer0OpacityCutout
                ? ToAlphaThresholdByte(submesh.StarfieldMaterialAlpha.AlphaTestThreshold)
                : alphaTestThreshold,
            AlphaTestFunction = submesh.StarfieldMaterialAlpha.IsLayer0OpacityCutout
                ? (byte)4
                : alphaTestFunction,
            IsEyeEnvmap = isEyeEnvmap,
            EnvMapScale = envMapScale,
            SrcBlendMode = srcBlendMode,
            DstBlendMode = dstBlendMode,
            MaterialAlpha = materialAlpha,
            MaterialGlossiness = materialGlossiness,
            SpecularColor = specularColor
        };
    }

    private static ushort[]? TryExtractSkinPartitionTriangles(
        byte[] data,
        NifInfo nif,
        int shapeIndex)
    {
        var shape = nif.Blocks[shapeIndex];
        var skinInstanceRef = NifBlockParsers.ParseShapeSkinInstanceRef(
            data,
            shape,
            nif.BsVersion,
            nif.BinaryVersion,
            nif.IsBigEndian,
            nif.HasInlineStrings);
        if (skinInstanceRef < 0 || skinInstanceRef >= nif.Blocks.Count)
        {
            return null;
        }

        var skinInstanceBlock = nif.Blocks[skinInstanceRef];
        if (skinInstanceBlock.TypeName is not ("NiSkinInstance" or "BSDismemberSkinInstance"))
        {
            return null;
        }

        var skinInstance = NifSkinBlockParser.ParseNiSkinInstance(
            data,
            skinInstanceBlock,
            nif.IsBigEndian,
            nif.BinaryVersion);
        if (skinInstance == null ||
            skinInstance.SkinPartitionRef < 0 ||
            skinInstance.SkinPartitionRef >= nif.Blocks.Count)
        {
            return null;
        }

        var partition = nif.Blocks[skinInstance.SkinPartitionRef];
        if (partition.TypeName != "NiSkinPartition")
        {
            return null;
        }

        return NifSkinPartitionParser.ExtractTriangles(
            data,
            partition.DataOffset,
            partition.Size,
            nif.IsBigEndian,
            bsVersion: nif.BsVersion);
    }

    internal static RenderableSubmesh? ExtractTriShapeData(
        byte[] data,
        BlockInfo block,
        bool be,
        uint bsVersion,
        uint binaryVersion,
        Matrix4x4 transform,
        ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)? skinning = null,
        bool useDualQuaternionSkinning = false,
        float[]? preSkinMorphDeltas = null,
        string? shapeName = null,
        ushort[]? fallbackTriangles = null,
        NifInfo? sourceNif = null,
        int sourceShapeIndex = -1)
    {
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;

        // NiGeometryData layout is keyed deterministically on the NIF version, never the Bethesda stream
        // version. The "modern" base — a Data Flags ushort, an always-present Bounding Sphere, flag-driven
        // UV and a trailing Consistency Flags — is present since NIF 10.0.1.0: that covers Oblivion's
        // oldest 10.0.1.0 / 10.0.1.2 meshes, its 10.1.0.10x / 10.2.0.0 architecture, 20.0.0.4/5, and FNV
        // 20.2.0.7. The Keep/Compress Flags pair is narrower (since 10.1.0.0), so 10.0.1.x has the base
        // WITHOUT it. The trailing Additional Data ref exists only since 20.0.0.4.
        var modernGeom = NifVersions.HasModernGeometryBase(binaryVersion);
        var hasKeepCompressFlags = NifVersions.HasGeometryKeepFlags(binaryVersion);
        var hasAdditionalData = binaryVersion >= 0x14000004;

        // NiGeometryData.Group ID (int) is present only since NIF 10.1.0.114. Oblivion 20.0.0.x and
        // 10.2.0.0 have it, but the older 10.1.0.106 fort-ruins architecture does NOT — skipping it
        // unconditionally would consume the first 4 bytes of Num Vertices and yield no geometry.
        if (NifVersions.HasGeometryGroupId(binaryVersion))
        {
            pos += 4;
        }

        if (pos + 2 > end)
        {
            return null;
        }

        var numVerts = BinaryUtils.ReadUInt16(data, pos, be);
        pos += 2;
        if (numVerts == 0)
        {
            return null;
        }

        if (hasKeepCompressFlags)
        {
            pos += 2; // Keep Flags + Compress Flags (since 10.1.0.0; absent on 10.0.1.x)
        }

        if (pos + 1 > end)
        {
            return null;
        }

        float[]? positions = null;
        if (data[pos++] != 0)
        {
            positions = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
            pos += numVerts * 12;
        }

        ushort bsVectorFlags = 0;
        if (modernGeom)
        {
            if (pos + 2 > end)
            {
                return null;
            }

            bsVectorFlags = BinaryUtils.ReadUInt16(data, pos, be);
            pos += 2;

            // Skyrim and later (BS stream > 34) insert a 4-byte Material CRC into NiGeometryData
            // after the BS Data Flags, before the normals. FNV (BS 34) does not.
            if (bsVersion > 34)
            {
                pos += 4;
            }
        }

        if (pos + 1 > end)
        {
            return null;
        }

        NifLocalBounds? authoredBounds = null;
        float[]? normals = null;
        float[]? tangents = null;
        float[]? bitangents = null;
        if (data[pos++] != 0)
        {
            normals = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
            pos += numVerts * 12;

            if (modernGeom)
            {
                // nif.xml NiGeometryData order is Normals → Tangents → Bitangents → Bounding Sphere, so the
                // tangents/bitangents sit RIGHT AFTER the normals, BEFORE the 16-byte bounding sphere. The old
                // code skipped the sphere FIRST, shifting every tangent 16 bytes (~1.33 verts) into the array
                // → a garbage/degenerate per-vertex tangent basis. That made the normal-map TBN swim and
                // produced triangulation-following bump banding on flat panels (e.g. billboards). Read them
                // first; skip the sphere after. The total advance is unchanged (24N + 16) so the bounding
                // sphere and downstream vertex colors/UVs stay aligned — which is why this stayed hidden.
                if ((bsVectorFlags & 0x1000) != 0)
                {
                    if (pos + numVerts * 24 <= end)
                    {
                        // The array nif.xml calls "Tangents" runs along V and "Bitangents" along U, in every game.
                        bitangents = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
                        tangents = NifGeometryDataReader.ReadVertexPositions(
                            data,
                            pos + numVerts * 12,
                            numVerts,
                            be);
                    }

                    pos += numVerts * 24;
                }

                if (pos + 16 > end)
                {
                    return null;
                }

                authoredBounds = ReadLocalBounds(data, pos, be);
                pos += 16; // bounding sphere (Center + Radius) comes AFTER tangents/bitangents
            }
        }
        else if (modernGeom)
        {
            if (pos + 16 > end)
            {
                return null;
            }

            authoredBounds = ReadLocalBounds(data, pos, be);
            pos += 16;
        }

        byte[]? vertexColors = null;
        if (pos + 1 > end)
        {
            return null;
        }

        if (data[pos++] != 0)
        {
            if (pos + numVerts * 16 <= end)
            {
                vertexColors = NifGeometryDataReader.ReadVertexColors(data, pos, numVerts, be);
            }

            pos += numVerts * 16;
        }

        float[]? uvs = null;
        if (modernGeom)
        {
            // nif.xml counts the UV sets with Data Flags & 63 below 20.2.0.7. The Oblivion Xbox 360 final's packed
            // files take that count (the Additional Data ref and the triangles follow the sets; OB-X360-PACKED-NIF),
            // the rule the strip reader below already uses; every other file keeps its reading.
            int numUvSets;
            if (sourceNif is not null && NifLittleEndianPackedGeometry.HoldsPackedGeometry(sourceNif))
            {
                numUvSets = bsVectorFlags & 0x3F;
            }
            else
            {
                numUvSets = (bsVectorFlags & 0x0001) != 0 ? 1 : 0;
            }
            if (numUvSets > 0 && pos + numVerts * 8 <= end)
            {
                uvs = NifGeometryDataReader.ReadUvs(data, pos, numVerts, be);
            }

            pos += numVerts * numUvSets * 8;
        }
        else
        {
            if (pos + 4 > end)
            {
                return null;
            }

            var numUvSets = BinaryUtils.ReadUInt16(data, pos, be) & 0x3F;
            pos += 4;
            if (numUvSets > 0 && pos + numVerts * 8 <= end)
            {
                uvs = NifGeometryDataReader.ReadUvs(data, pos, numVerts, be);
            }

            pos += numVerts * numUvSets * 8;
        }

        pos += 2; // Consistency Flags
        NifLittleEndianPackedChannels? packed = null;
        if (hasAdditionalData)
        {
            // The Oblivion Xbox 360 final (little-endian 20.0.0.5) keeps a static shape's streams in the packed block
            // this ref names; its channels replace the inline ones, a float copy included (OB-X360-PACKED-NIF).
            packed = NifLittleEndianPackedGeometry.Read(data, sourceNif, pos, end, numVerts);
            pos += 4; // Additional Data ref (since 20.0.0.4)
        }

        if (packed is not null)
        {
            positions = packed.Positions;
            normals = packed.Normals;
            tangents = packed.Tangents;
            bitangents = packed.Bitangents;
            vertexColors = packed.VertexColors;
            uvs = packed.UVs;
        }

        if (pos + 2 > end)
        {
            return null;
        }

        var numTriangles = BinaryUtils.ReadUInt16(data, pos, be);
        pos += 2;
        if (pos + 4 > end)
        {
            return null;
        }

        pos += 4; // Num Triangle Points

        // "Has Triangles" bool exists only since 10.1.0.0; at or below 10.0.1.2 (Oblivion 10.0.1.x) the
        // triangle list follows unconditionally, so reading the bool would eat the first triangle index.
        var hasLocalTriangles = true;
        if (NifVersions.HasShapeTriangleFlag(binaryVersion))
        {
            if (pos + 1 > end)
            {
                return null;
            }

            hasLocalTriangles = data[pos++] != 0;
        }

        if (positions == null ||
            ((!hasLocalTriangles || numTriangles == 0) && fallbackTriangles is not { Length: > 0 }))
        {
            return null;
        }

        ushort[] triangles;
        if (hasLocalTriangles && numTriangles > 0)
        {
            if (pos + numTriangles * 6 > end)
            {
                return null;
            }

            triangles = new ushort[numTriangles * 3];
            for (var i = 0; i < triangles.Length; i++)
            {
                triangles[i] = BinaryUtils.ReadUInt16(data, pos, be);
                pos += 2;
            }
        }
        else
        {
            triangles = fallbackTriangles!;
            for (var i = 0; i < triangles.Length; i++)
            {
                if (triangles[i] >= numVerts)
                {
                    return null;
                }
            }
        }

        // Preserve inline data (even malformed inline data is not silently replaced by an extra).
        // Recover the owner's authored local basis before the shared transform/skinning operation.
        if ((bsVectorFlags & 0x1000) == 0 && packed is null &&
            NifOblivionTangentExtraReader.Read(data, sourceNif, sourceShapeIndex, numVerts, normals) is { } basis)
        {
            tangents = basis.Tangents;
            bitangents = basis.Bitangents;
        }

        // Apply EGM morph deltas in bind-pose space BEFORE skinning transforms vertices
        if (preSkinMorphDeltas != null)
        {
            var count = Math.Min(positions.Length, preSkinMorphDeltas.Length);
            for (var i = 0; i < count; i++)
                positions[i] += preSkinMorphDeltas[i];
        }

        // Capture bind-pose world positions before skinning for boundary vertex stitching
        var bindPosePositions = skinning.HasValue
            ? NifGeometryTransformUtils.TransformPositions(positions, transform)
            : null;

        var transformed = ApplySkinningOrTransform(
            positions,
            normals,
            tangents,
            bitangents,
            transform,
            skinning,
            useDualQuaternionSkinning,
            shapeName);

        return new RenderableSubmesh
        {
            Positions = transformed.Positions,
            LocalBounds = NifLocalBoundsResolver.TransformAuthored(
                authoredBounds,
                transform,
                transformed.Positions,
                skinning.HasValue || preSkinMorphDeltas is not null),
            Triangles = triangles,
            Normals = transformed.Normals
                      ?? NifGeometryTransformUtils.RecomputeSmoothNormals(transformed.Positions, triangles),
            UVs = uvs,
            VertexColors = vertexColors,
            Tangents = transformed.Tangents,
            Bitangents = transformed.Bitangents,
            BindPosePositions = bindPosePositions
        };
    }

    /// <summary>
    ///     Extract geometry from a Morrowind (NIF 4.0.0.2) NiTriShapeData / NiTriStripsData block.
    ///     The NiGeometryData base differs from FNV/Oblivion: there is no Group ID, booleans are
    ///     32-bit, the Bounding Sphere is always present (right after the normals), and the legacy
    ///     Data Flags (ushort, low 6 bits = UV-set count) + Has UV (32-bit bool) precede the UV sets.
    ///     Triangle data is either a triangle list (NiTriShapeData) or triangle strips
    ///     (NiTriStripsData: Num Strips + Strip Lengths + jagged Points). Field offsets validated
    ///     byte-for-byte against the schema measure walk; gated via NifVersions.IsLegacyNetImmerse.
    /// </summary>
    internal static RenderableSubmesh? ExtractLegacyNetImmerseGeometryData(
        byte[] data,
        BlockInfo block,
        bool be,
        Matrix4x4 transform,
        ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)? skinning,
        bool useDualQuaternionSkinning,
        float[]? preSkinMorphDeltas,
        string? shapeName)
    {
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;
        var isStrips = block.TypeName == "NiTriStripsData";

        if (pos + 2 > end)
        {
            return null;
        }

        var numVerts = BinaryUtils.ReadUInt16(data, pos, be);
        pos += 2;
        if (numVerts == 0)
        {
            return null;
        }

        // Has Vertices (32-bit bool) + Vertices (Vector3 × numVerts).
        if (pos + 4 > end)
        {
            return null;
        }

        var hasVertices = BinaryUtils.ReadUInt32(data, pos, be) != 0;
        pos += 4;
        float[]? positions = null;
        if (hasVertices)
        {
            if (pos + numVerts * 12 > end)
            {
                return null;
            }

            positions = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
            pos += numVerts * 12;
        }

        // Has Normals (32-bit bool) + Normals (Vector3 × numVerts). No tangents/bitangents (< 10.1.0.0).
        if (pos + 4 > end)
        {
            return null;
        }

        var hasNormals = BinaryUtils.ReadUInt32(data, pos, be) != 0;
        pos += 4;
        float[]? normals = null;
        if (hasNormals)
        {
            if (pos + numVerts * 12 > end)
            {
                return null;
            }

            normals = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
            pos += numVerts * 12;
        }

        // Bounding Sphere (NiBound: Vector3 center + float radius) — always present.
        if (pos + 16 > end)
        {
            return null;
        }

        var authoredBounds = ReadLocalBounds(data, pos, be);
        pos += 16;

        // Has Vertex Colors (32-bit bool) + Vertex Colors (Color4 × numVerts).
        if (pos + 4 > end)
        {
            return null;
        }

        var hasColors = BinaryUtils.ReadUInt32(data, pos, be) != 0;
        pos += 4;
        byte[]? vertexColors = null;
        if (hasColors)
        {
            if (pos + numVerts * 16 > end)
            {
                return null;
            }

            vertexColors = NifGeometryDataReader.ReadVertexColors(data, pos, numVerts, be);
            pos += numVerts * 16;
        }

        // Data Flags (ushort, low 6 bits = UV-set count) + Has UV (32-bit bool) + UV Sets.
        if (pos + 6 > end)
        {
            return null;
        }

        var numUvSets = BinaryUtils.ReadUInt16(data, pos, be) & 0x3F;
        pos += 2;
        pos += 4; // Has UV (32-bit bool)
        float[]? uvs = null;
        if (numUvSets > 0)
        {
            if (pos + numVerts * 8 > end)
            {
                return null;
            }

            uvs = NifGeometryDataReader.ReadUvs(data, pos, numVerts, be);
        }

        pos += numUvSets * numVerts * 8;

        // NiTriBasedGeomData: Num Triangles.
        if (pos + 2 > end)
        {
            return null;
        }

        var numTriangles = BinaryUtils.ReadUInt16(data, pos, be);
        pos += 2;

        var triangles = isStrips
            ? ReadMorrowindStripTriangles(data, ref pos, end, be)
            : ReadMorrowindListTriangles(data, ref pos, end, be, numTriangles);

        if (triangles == null || triangles.Length == 0 || positions == null)
        {
            return null;
        }

        if (preSkinMorphDeltas != null)
        {
            var count = Math.Min(positions.Length, preSkinMorphDeltas.Length);
            for (var i = 0; i < count; i++)
            {
                positions[i] += preSkinMorphDeltas[i];
            }
        }

        var bindPosePositions = skinning.HasValue
            ? NifGeometryTransformUtils.TransformPositions(positions, transform)
            : null;

        var transformed = ApplySkinningOrTransform(
            positions,
            normals,
            null,
            null,
            transform,
            skinning,
            useDualQuaternionSkinning,
            shapeName);

        return new RenderableSubmesh
        {
            ShapeName = shapeName,
            Positions = transformed.Positions,
            LocalBounds = NifLocalBoundsResolver.TransformAuthored(
                authoredBounds,
                transform,
                transformed.Positions,
                skinning.HasValue || preSkinMorphDeltas is not null),
            Triangles = triangles,
            Normals = transformed.Normals
                      ?? NifGeometryTransformUtils.RecomputeSmoothNormals(transformed.Positions, triangles),
            UVs = uvs,
            VertexColors = vertexColors,
            Tangents = transformed.Tangents,
            Bitangents = transformed.Bitangents,
            BindPosePositions = bindPosePositions
        };
    }

    // NiTriShapeData triangle list (Morrowind): Num Triangle Points (uint) + Triangle[] (3 × ushort).
    private static ushort[]? ReadMorrowindListTriangles(byte[] data, ref int pos, int end, bool be, int numTriangles)
    {
        pos += 4; // Num Triangle Points (= numTriangles * 3); recomputable, skip
        if (numTriangles == 0 || pos + numTriangles * 6 > end)
        {
            return null;
        }

        var triangles = new ushort[numTriangles * 3];
        for (var i = 0; i < triangles.Length; i++)
        {
            triangles[i] = BinaryUtils.ReadUInt16(data, pos, be);
            pos += 2;
        }

        return triangles;
    }

    // NiTriStripsData strips (Morrowind, < 10.0.1.3 so no Has Points flag): Num Strips (ushort) +
    // Strip Lengths (ushort × Num Strips) + Points (ushort, sum of strip lengths). Each strip is
    // unwound into a triangle list with standard winding-flip on odd triangles; degenerates dropped.
    private static ushort[]? ReadMorrowindStripTriangles(byte[] data, ref int pos, int end, bool be)
    {
        if (pos + 2 > end)
        {
            return null;
        }

        int numStrips = BinaryUtils.ReadUInt16(data, pos, be);
        pos += 2;
        if (numStrips is <= 0 or > 10000 || pos + numStrips * 2 > end)
        {
            return null;
        }

        var stripLengths = new int[numStrips];
        for (var i = 0; i < numStrips; i++)
        {
            stripLengths[i] = BinaryUtils.ReadUInt16(data, pos, be);
            pos += 2;
        }

        var triangles = new List<ushort>();
        for (var s = 0; s < numStrips; s++)
        {
            var len = stripLengths[s];
            if (len < 0 || pos + len * 2 > end)
            {
                return null;
            }

            var strip = new ushort[len];
            for (var i = 0; i < len; i++)
            {
                strip[i] = BinaryUtils.ReadUInt16(data, pos, be);
                pos += 2;
            }

            for (var i = 0; i + 2 < len; i++)
            {
                var a = strip[i];
                var b = strip[i + 1];
                var c = strip[i + 2];
                if (a == b || b == c || a == c)
                {
                    continue; // degenerate (strip restart)
                }

                if ((i & 1) == 0)
                {
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                }
                else
                {
                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(b);
                }
            }
        }

        return triangles.Count > 0 ? triangles.ToArray() : null;
    }

    internal static RenderableSubmesh? ExtractTriStripsData(
        byte[] data,
        BlockInfo block,
        bool be,
        uint bsVersion,
        uint binaryVersion,
        Matrix4x4 transform,
        ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)? skinning = null,
        bool useDualQuaternionSkinning = false,
        float[]? preSkinMorphDeltas = null,
        string? shapeName = null,
        NifInfo? sourceNif = null,
        int sourceShapeIndex = -1)
    {
        var triangles = NifTriStripExtractor.ExtractTrianglesFromTriStripsData(data, block, be, binaryVersion, bsVersion);
        if (triangles == null || triangles.Length == 0)
        {
            return null;
        }

        // NiGeometryData.Group ID (int) only since NIF 10.1.0.114 (see ExtractTriShapeData) — absent on
        // Oblivion's 10.1.0.106 architecture, so skip it only when present.
        var pos = block.DataOffset + (NifVersions.HasGeometryGroupId(binaryVersion) ? 4 : 0);
        var end = block.DataOffset + block.Size;
        // Modern NiGeometryData base (Data Flags + Bounding Sphere + flag-driven UV) — present since NIF
        // 10.0.1.0; the Keep/Compress Flags pair is narrower (since 10.1.0.0). Keyed on the NIF version
        // rather than the Bethesda stream version (see ExtractTriShapeData).
        var modernGeom = NifVersions.HasModernGeometryBase(binaryVersion);
        var hasKeepCompressFlags = NifVersions.HasGeometryKeepFlags(binaryVersion);
        if (pos + 2 > end)
        {
            return null;
        }

        var numVerts = BinaryUtils.ReadUInt16(data, pos, be);
        pos += 2;
        if (numVerts == 0)
        {
            return null;
        }

        // The Keep Flags + Compress Flags pair sits right after Num Vertices, since NIF 10.1.0.0. Oblivion
        // 10.1.0.10x / 10.2.0.0 / 20.0.0.x and FO3/FNV all have it; Oblivion's oldest 10.0.1.x and
        // Morrowind 4.0.0.2 do not.
        if (hasKeepCompressFlags)
        {
            pos += 2;
        }

        if (pos + 1 > end)
        {
            return null;
        }

        float[]? positions = null;
        if (data[pos++] != 0)
        {
            positions = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
            pos += numVerts * 12;
        }
        else if (sourceNif is null || !NifLittleEndianPackedGeometry.HoldsPackedGeometry(sourceNif))
        {
            return null; // No vertices; only the Oblivion Xbox 360 final keeps them in a packed block, read below.
        }

        ushort bsVectorFlags = 0;
        if (modernGeom)
        {
            if (pos + 2 > end)
            {
                return null;
            }

            bsVectorFlags = BinaryUtils.ReadUInt16(data, pos, be);
            pos += 2;

            // Skyrim and later (BS stream > 34) insert a 4-byte Material CRC into NiGeometryData
            // after the BS Data Flags, before the normals. FNV (BS 34) does not.
            if (bsVersion > 34)
            {
                pos += 4;
            }
        }

        if (pos + 1 > end)
        {
            return null;
        }

        NifLocalBounds? authoredBounds = null;
        float[]? normals = null;
        float[]? tangents = null;
        float[]? bitangents = null;
        if (data[pos++] != 0)
        {
            normals = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
            pos += numVerts * 12;

            if (modernGeom)
            {
                // nif.xml NiGeometryData order is Normals → Tangents → Bitangents → Bounding Sphere, so the
                // tangents/bitangents sit RIGHT AFTER the normals, BEFORE the 16-byte bounding sphere. The old
                // code skipped the sphere FIRST, shifting every tangent 16 bytes (~1.33 verts) into the array
                // → a garbage/degenerate per-vertex tangent basis. That made the normal-map TBN swim and
                // produced triangulation-following bump banding on flat panels (e.g. billboards). Read them
                // first; skip the sphere after. The total advance is unchanged (24N + 16) so the bounding
                // sphere and downstream vertex colors/UVs stay aligned — which is why this stayed hidden.
                if ((bsVectorFlags & 0x1000) != 0)
                {
                    if (pos + numVerts * 24 <= end)
                    {
                        // The array nif.xml calls "Tangents" runs along V and "Bitangents" along U, in every game.
                        bitangents = NifGeometryDataReader.ReadVertexPositions(data, pos, numVerts, be);
                        tangents = NifGeometryDataReader.ReadVertexPositions(
                            data,
                            pos + numVerts * 12,
                            numVerts,
                            be);
                    }

                    pos += numVerts * 24;
                }

                if (pos + 16 > end)
                {
                    return null;
                }

                authoredBounds = ReadLocalBounds(data, pos, be);
                pos += 16; // bounding sphere (Center + Radius) comes AFTER tangents/bitangents
            }
        }
        else if (modernGeom)
        {
            if (pos + 16 > end)
            {
                return null;
            }

            authoredBounds = ReadLocalBounds(data, pos, be);
            pos += 16;
        }

        byte[]? vertexColors = null;
        if (pos + 1 <= end && data[pos++] != 0)
        {
            if (pos + numVerts * 16 <= end)
            {
                vertexColors = NifGeometryDataReader.ReadVertexColors(data, pos, numVerts, be);
            }

            pos += numVerts * 16;
        }

        float[]? uvs = null;
        if (modernGeom)
        {
            var numUvSets = (bsVectorFlags & 0x0001) != 0 ? 1 : 0;
            if (numUvSets > 0 && pos + numVerts * 8 <= end)
            {
                uvs = NifGeometryDataReader.ReadUvs(data, pos, numVerts, be);
            }
        }
        else if (pos + 4 <= end)
        {
            var numUvSets = BinaryUtils.ReadUInt16(data, pos, be) & 0x3F;
            pos += 4;
            if (numUvSets > 0 && pos + numVerts * 8 <= end)
            {
                uvs = NifGeometryDataReader.ReadUvs(data, pos, numVerts, be);
            }
        }

        // The Oblivion Xbox 360 final (little-endian 20.0.0.5): the Additional Data ref follows the UV sets (Data Flags
        // & 0x3F of them below 20.2.0.7, the rule the strip walk above takes) and the Consistency Flags; the packed
        // channels it names replace the inline ones, a float copy included (OB-X360-PACKED-NIF).
        var linkOffset = pos + numVerts * 8 * (bsVectorFlags & 0x3F) + 2;
        var packed = modernGeom ? NifLittleEndianPackedGeometry.Read(data, sourceNif, linkOffset, end, numVerts) : null;
        if (packed is not null)
        {
            positions = packed.Positions;
            normals = packed.Normals;
            tangents = packed.Tangents;
            bitangents = packed.Bitangents;
            vertexColors = packed.VertexColors;
            uvs = packed.UVs;
        }

        if (positions is null)
        {
            return null;
        }

        if ((bsVectorFlags & 0x1000) == 0 && packed is null &&
            NifOblivionTangentExtraReader.Read(data, sourceNif, sourceShapeIndex, numVerts, normals) is { } basis)
        {
            tangents = basis.Tangents;
            bitangents = basis.Bitangents;
        }

        // Apply EGM morph deltas in bind-pose space BEFORE skinning transforms vertices
        if (preSkinMorphDeltas != null)
        {
            var count = Math.Min(positions.Length, preSkinMorphDeltas.Length);
            for (var i = 0; i < count; i++)
                positions[i] += preSkinMorphDeltas[i];
        }

        // Capture bind-pose world positions before skinning for boundary vertex stitching
        var bindPosePositions = skinning.HasValue
            ? NifGeometryTransformUtils.TransformPositions(positions, transform)
            : null;

        var transformed = ApplySkinningOrTransform(
            positions,
            normals,
            tangents,
            bitangents,
            transform,
            skinning,
            useDualQuaternionSkinning,
            shapeName);

        return new RenderableSubmesh
        {
            Positions = transformed.Positions,
            LocalBounds = NifLocalBoundsResolver.TransformAuthored(
                authoredBounds,
                transform,
                transformed.Positions,
                skinning.HasValue || preSkinMorphDeltas is not null),
            Triangles = triangles,
            Normals = transformed.Normals
                      ?? NifGeometryTransformUtils.RecomputeSmoothNormals(transformed.Positions, triangles),
            UVs = uvs,
            VertexColors = vertexColors,
            Tangents = transformed.Tangents,
            Bitangents = transformed.Bitangents,
            BindPosePositions = bindPosePositions
        };
    }

    /// <summary>
    ///     Extract geometry from a self-contained BSTriShape block (Skyrim SE / Fallout 4 /
    ///     Fallout 76). The interleaved vertex buffer is decoded per the BSVertexDesc bitfield, which
    ///     gives both the per-attribute presence flags (high 12 bits) and each attribute's byte offset
    ///     within the vertex. Positions are full float3 in Skyrim SE (and FO4 with the Full_Precision
    ///     flag) and half3 otherwise. Static path only: applies the node world transform, no skinning.
    ///     <para>
    ///         With <paramref name="precombined" /> (a Fallout 4 precombined shape, FO4-PRECOMBINE 3.14) the geometry
    ///         is the builder's: <paramref name="transform" /> is then the PARENTS' world (the shape's own translation
    ///         taken out, F3), and <paramref name="precombinedOrigin" /> is subtracted from every position after it
    ///         (R9 step 6). The block's own buffers, Num Triangles and LOD tail are not read.
    ///     </para>
    /// </summary>
    internal static RenderableSubmesh? ExtractBsTriShape(
        byte[] data,
        BlockInfo block,
        bool be,
        uint bsVersion,
        uint binaryVersion,
        Matrix4x4 transform,
        string? shapeName = null,
        PrecombinedShapeGeometry? precombined = null,
        Vector3 precombinedOrigin = default)
    {
        if (precombined is not null)
        {
            return ExtractPrecombinedGeometry(precombined, transform, precombinedOrigin, shapeName);
        }

        var parsed = NifSceneGraphBlockReader.ParseBsTriShape(data, block, bsVersion, binaryVersion, be);
        if (parsed is not { } info || info.NumVertices == 0 || info.NumTriangles == 0)
        {
            return null;
        }

        // The one BSVertexData reader of the Rendering path (3.10): the loop that ran here, moved unchanged.
        // Skyrim SE stores full-precision float3 positions; Fallout 4 uses half3 unless the Full_Precision
        // attribute (0x400) is set. Without tangents+bitangents the decoder's hasBump gate drops the normal map
        // (no TBN basis).
        var buffers = BsVertexDataDecoder.Decode(data, info.VertexBufferOffset, info.NumVertices, info.VertexDesc,
            bsVersion < 130, be);
        var positions = buffers.Positions;
        var normals = buffers.Normals;

        // The vector stored in three pieces runs along U and the whole one along V. Fallout4.exe's programs take the
        // first with a normal map's red and the second with its green.
        var tangents = buffers.Bitangents;
        var bitangents = buffers.Tangents;
        var uvs = buffers.Uvs;
        var colors = buffers.Colors;

        // The stored triangle list, read once. ParseBsTriShape guarantees it lies inside the block.
        var storedTriangles = new ushort[info.NumTriangles * 3];
        for (var i = 0; i < storedTriangles.Length; i++)
        {
            storedTriangles[i] = BinaryUtils.ReadUInt16(data, info.TriangleBufferOffset + i * 2, be);
        }

        // A BSMeshLODTriShape's three trailing sizes are CUMULATIVE detail steps over its stored triangle list
        // (FO4-PRECOMBINE2, verified row V1; Read in Fallout4.exe 1.10.155): level L draws the first
        // 3 x (size[0] + ... + size[L - 1]) stored indices (BSMeshLODTriShape::GetNumPrimitivesAtLodMode at
        // 0x1428BD260 gives the count, GetStartIndex at 0x1428BD150 the start, 0; BSBatchRenderer::Draw at
        // 0x14287F164 draws them). Level 3, the nearest, draws size[0] + size[1] + size[2] triangles, and BMT draws
        // level 3 everywhere. So no step is a far stand-in and no step is skipped as a copy: a (0, 0, n) shape is the
        // finest detail (workshop_Res01ModernRubble02B's floor slab), and both of MetalIntCeilingA1x1Mid01's coplanar
        // panels are drawn, as the game draws them. A stored tail beyond the sum is never drawn and an all-zero
        // partition draws nothing (0 retail shapes of either kind, FO4-PRECOMBINE2 design d_meshlod.json); a sum above
        // the stored count is clamped to it. BSTriShape and BSSubIndexTriShape draw every stored triangle.
        var drawnTriangles = info.NumTriangles;
        if (block.TypeName == "BSMeshLODTriShape" && block.Size >= 12)
        {
            var lodOffset = block.DataOffset + block.Size - 12;
            var lodSum = (long)BinaryUtils.ReadUInt32(data, lodOffset, be) +
                         BinaryUtils.ReadUInt32(data, lodOffset + 4, be) +
                         BinaryUtils.ReadUInt32(data, lodOffset + 8, be);
            drawnTriangles = (int)Math.Min(lodSum, info.NumTriangles);
        }

        if (drawnTriangles == 0)
        {
            return null;
        }

        var triangles = drawnTriangles == info.NumTriangles
            ? storedTriangles
            : storedTriangles[..(drawnTriangles * 3)];

        var transformed =
            ApplySkinningOrTransform(positions, normals, tangents, bitangents, transform, null, false, shapeName);

        return new RenderableSubmesh
        {
            Positions = transformed.Positions,
            Triangles = triangles,
            Normals = transformed.Normals
                      ?? NifGeometryTransformUtils.RecomputeSmoothNormals(transformed.Positions, triangles),
            UVs = uvs,
            VertexColors = colors,
            Tangents = transformed.Tangents,
            Bitangents = transformed.Bitangents,
            BindPosePositions = null
        };
    }

    /// <summary>
    ///     A skinned shape of Skyrim Special Edition: the block holds no vertices, they are in the skin partition. The
    ///     bones are nodes of the same file, so the shape is drawn where those stand.
    /// </summary>
    /// <param name="partitionMeshes">The reader of the file; null for another game or when no pose is wanted.</param>
    /// <param name="shapeIndex">The shape.</param>
    /// <param name="worldTransforms">Where every node of the file stands.</param>
    /// <param name="shapeName">The name for messages.</param>
    /// <returns>The posed shape; null for a shape with vertices of its own or with a skin that cannot be read.</returns>
    private static RenderableSubmesh? ExtractPartitionShape(
        SkyrimSePartitionMeshReader? partitionMeshes,
        int shapeIndex,
        Dictionary<int, Matrix4x4> worldTransforms,
        string? shapeName)
    {
        try
        {
            if (partitionMeshes?.Read(shapeIndex, worldTransforms) is not { } shape)
            {
                return null;
            }

            var bones = shape.Skin.InverseBindMatrices
                .Select((bind, bone) => bind * worldTransforms[shape.Skin.BoneBlockIndices[bone]]).ToArray();
            var posed = ApplySkinningOrTransform(shape.Geometry.Positions, shape.Geometry.Normals, shape.Geometry.Tangents,
                shape.Geometry.Bitangents, Matrix4x4.Identity, (shape.Skin.PerVertexInfluences, bones), false, shapeName);
            return new RenderableSubmesh
            {
                Positions = posed.Positions,
                Triangles = shape.Geometry.Triangles,
                Normals = posed.Normals ??
                          NifGeometryTransformUtils.RecomputeSmoothNormals(posed.Positions, shape.Geometry.Triangles),
                UVs = shape.Geometry.UVs,
                VertexColors = shape.Geometry.VertexColors,
                Tangents = posed.Tangents,
                Bitangents = posed.Bitangents
            };
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or NifDecodeException)
        {
            Log.Warn("Shape {0} '{1}' has a skin that cannot be read: {2}", shapeIndex, shapeName ?? "(unnamed)", error.Message);
            return null;
        }
    }

    /// <summary>
    ///     The BSTriShape arm's precombined branch (FO4-PRECOMBINE 3.14): builds the shape through the per-model
    ///     object and hands the builder's geometry to <see cref="ExtractBsTriShape" /> under the parents' world. The
    ///     shape's world is <paramref name="transform" />; its own translation never places a vertex (F3), so the
    ///     parents' world is <paramref name="transform" /> with that translation, carried through the world's linear
    ///     part, taken out (exact when the parents are identity, every retail shape, D3; the shape's own rotation and
    ///     scale are refused unless identity and 1, R9 step 3). A refused shape, or one left without a triangle, gives
    ///     null, as an empty shape does today.
    /// </summary>
    private static RenderableSubmesh? ExtractPrecombinedShape(
        byte[] data,
        BlockInfo block,
        NifInfo nif,
        int shapeIndex,
        Matrix4x4 transform,
        string? shapeName,
        PrecombinedModelGeometry precombinedGeometry)
    {
        var geometry = precombinedGeometry.TryBuildShape(shapeIndex, out var localTranslation);
        if (geometry is null)
        {
            return null;
        }

        var parentsWorld = transform;
        parentsWorld.Translation = transform.Translation - Vector3.TransformNormal(localTranslation, transform);
        return ExtractBsTriShape(data, block, nif.IsBigEndian, nif.BsVersion, nif.BinaryVersion, parentsWorld,
            shapeName, geometry, precombinedGeometry.Origin);
    }

    /// <summary>
    ///     The precombined path of <see cref="ExtractBsTriShape" /> (FO4-PRECOMBINE 3.14, PR-05, R9 steps 6 and 7):
    ///     positions, normals, tangents, bitangents, UVs, colors and triangles come from the builder. The triangle list
    ///     is the builder's LOD-major list, its segments the non-empty entries of
    ///     <see cref="PrecombinedShapeGeometry.LodTriangleCounts" />, all kept: every segment of every instance is drawn,
    ///     with no copy rule and no far rule, as Fallout4.exe draws level 3, the nearest step (FO4-PRECOMBINE2, Read in
    ///     1.10.155), and there is no unpartitioned tail. The positions pass through
    ///     <paramref name="parentsWorld" /> and then have <paramref name="origin" /> subtracted, component by component in
    ///     float32 (R9 step 6), so the mesh is stored about its own origin (N-01).
    /// </summary>
    private static RenderableSubmesh? ExtractPrecombinedGeometry(
        PrecombinedShapeGeometry precombined,
        Matrix4x4 parentsWorld,
        Vector3 origin,
        string? shapeName)
    {
        var triangles = precombined.Triangles;
        if (triangles.Length == 0 || precombined.Positions.Length == 0)
        {
            return null;
        }

        // The builder made these arrays for this shape alone, so they are moved in place. One shape can hold 65,535
        // vertices, and each copy of such an array goes on the large object heap.
        var positions = precombined.Positions;
        NifGeometryTransformUtils.TransformPositions(positions, parentsWorld, positions);
        for (var i = 0; i < positions.Length; i += 3)
        {
            positions[i] -= origin.X;
            positions[i + 1] -= origin.Y;
            positions[i + 2] -= origin.Z;
        }

        NifGeometryTransformUtils.TransformNormals(precombined.Normals, parentsWorld, precombined.Normals);
        NifGeometryTransformUtils.TransformNormals(precombined.Tangents, parentsWorld, precombined.Tangents);
        NifGeometryTransformUtils.TransformNormals(precombined.Bitangents, parentsWorld, precombined.Bitangents);

        return new RenderableSubmesh
        {
            Positions = positions,
            Triangles = triangles,
            Normals = precombined.Normals
                      ?? NifGeometryTransformUtils.RecomputeSmoothNormals(positions, triangles),
            UVs = precombined.Uvs,
            VertexColors = precombined.Colors,
            // As ExtractBsTriShape: the vector stored in three pieces runs along U.
            Tangents = precombined.Bitangents,
            Bitangents = precombined.Tangents,
            BindPosePositions = null
        };
    }

    /// <summary>
    ///     Extracts a Starfield <c>BSGeometry</c> shape. Unlike every other shape type the geometry is
    ///     NOT in the NIF: the block names a blob under <c>geometries\</c> which
    ///     <paramref name="externalMeshLoader" /> fetches from the archive layer, and
    ///     <see cref="StarfieldMeshFile" /> decodes.
    ///     <para>
    ///         Returns null — leaving the shape simply absent rather than wrong — when there is no
    ///         loader, the block declares inline mesh data, the blob is missing from the archives, or
    ///         the blob fails to decode.
    ///     </para>
    /// </summary>
    private static RenderableSubmesh? ExtractBsGeometry(
        byte[] data,
        BlockInfo block,
        NifInfo nif,
        Matrix4x4 transform,
        string? shapeName,
        Func<string, byte[]?>? externalMeshLoader,
        Action<string>? onExternalMeshDecodeFailure,
        StarfieldMaterialColorPolicy colorPolicy,
        StarfieldMaterialAlphaPolicy alphaPolicy)
    {
        if (externalMeshLoader is null)
        {
            return null;
        }

        var info = NifSceneGraphBlockReader.ParseBsGeometry(
            data, block, nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings);
        if (info?.MeshPath is not { Length: > 0 } meshPath)
        {
            return null;
        }

        var blob = externalMeshLoader(meshPath);
        if (blob is null)
        {
            return null;
        }

        var mesh = StarfieldMeshFile.Parse(blob);
        if (mesh is null || mesh.Triangles.Length == 0 || mesh.Positions.Length == 0)
        {
            // Blob FOUND but undecodable/empty — a different failure class from an archive miss (the
            // loader already counted that). Without this signal the drop is silent AND the resulting
            // empty model is cached as a negative: the same invisible-negative
            // pattern TotalParseFailedModelPaths was added to expose one level up.
            onExternalMeshDecodeFailure?.Invoke(meshPath);
            return null;
        }

        // The blob's tangent array stores handedness in the packed W; the renderer wants an explicit
        // bitangent vector, which is the standard cross(normal, tangent) * handedness.
        var bitangents = BuildBitangents(mesh);

        var transformed = ApplySkinningOrTransform(
            mesh.Positions, mesh.Normals, mesh.Tangents, bitangents, transform, null, false, shapeName);

        var vertexCount = transformed.Positions.Length / 3;
        var materialVertexColors = colorPolicy.ResolveSupportedVertexColors(
            mesh.VertexColors,
            vertexCount);

        return new RenderableSubmesh
        {
            Positions = transformed.Positions,
            Triangles = mesh.Triangles,
            Normals = transformed.Normals
                      ?? NifGeometryTransformUtils.RecomputeSmoothNormals(transformed.Positions, mesh.Triangles),
            UVs = mesh.Uvs,
            // Starfield vertex colour is not automatically albedo. ParamBool slot 0 on the base
            // layer's MaterialID target selects it as tint, while Multiply can also be represented
            // by an sRGB-expanded authored constant through the same lane. Missing/truncated streams
            // and unrepresentable constants fail closed in the policy helper. ColorChannelTypeComponent
            // belongs to layer BLENDERS and cannot be used as a substitute enable signal. Multiply
            // neutralizes tint alpha; vertex Lerp preserves it as the blend weight. Neither route
            // makes it coverage.
            VertexColors = materialVertexColors,
            StarfieldMaterialColor = colorPolicy.ResolveRenderState(materialVertexColors, vertexCount),
            StarfieldMaterialAlpha = alphaPolicy.ResolveRenderState(),
            // SF-LAYERS Part B (B13): the .mesh COLOR as decoded, for a layer-stack candidate's vertex buffer.
            // NifGeometryExtractor clears it on every submesh that does not become a drawn stack.
            StarfieldMeshVertexColors = mesh.VertexColors,
            // SF-LAYERS part-b2 (B1 u): whether the .mesh holds a second UV array; the layer-stack decision reads it.
            StarfieldMeshHasSecondUvSet = mesh.Uvs2 is not null,
            Tangents = transformed.Tangents,
            Bitangents = transformed.Bitangents,
            BindPosePositions = null
        };
    }

    private static byte ToAlphaThresholdByte(float threshold)
    {
        return (byte)Math.Clamp((int)MathF.Round(threshold * 255f), 0, 255);
    }

    /// <summary>
    ///     Derives per-vertex bitangents from a decoded blob's normals + tangents + handedness signs.
    ///     Null when either input array is absent or their lengths disagree.
    /// </summary>
    private static float[]? BuildBitangents(StarfieldMeshFile mesh)
    {
        if (mesh.Normals is not { } normals ||
            mesh.Tangents is not { } tangents ||
            mesh.BitangentSigns is not { } signs ||
            normals.Length != tangents.Length ||
            signs.Length * 3 != tangents.Length)
        {
            return null;
        }

        var bitangents = new float[tangents.Length];
        for (var i = 0; i < signs.Length; i++)
        {
            var n = new Vector3(normals[i * 3], normals[i * 3 + 1], normals[i * 3 + 2]);
            var t = new Vector3(tangents[i * 3], tangents[i * 3 + 1], tangents[i * 3 + 2]);
            var b = Vector3.Cross(n, t) * signs[i];
            bitangents[i * 3] = b.X;
            bitangents[i * 3 + 1] = b.Y;
            bitangents[i * 3 + 2] = b.Z;
        }

        return bitangents;
    }

    private static (
        float[] Positions,
        float[]? Normals,
        float[]? Tangents,
        float[]? Bitangents) ApplySkinningOrTransform(
            float[] positions,
            float[]? normals,
            float[]? tangents,
            float[]? bitangents,
            Matrix4x4 transform,
            ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)? skinning,
            bool useDualQuaternionSkinning,
            string? shapeName)
    {
        if (!skinning.HasValue)
        {
            return (
                NifGeometryTransformUtils.TransformPositions(positions, transform),
                normals != null
                    ? NifGeometryTransformUtils.TransformNormals(normals, transform)
                    : null,
                tangents != null
                    ? NifGeometryTransformUtils.TransformNormals(tangents, transform)
                    : null,
                bitangents != null
                    ? NifGeometryTransformUtils.TransformNormals(bitangents, transform)
                    : null);
        }

        var (perVertexInfluences, boneSkinMatrices) = skinning.Value;
        if (useDualQuaternionSkinning)
        {
            var compatibility = NifSkinningExtractor.AnalyzeDualQuaternionCompatibility(
                boneSkinMatrices);
            if (!compatibility.CanUse)
            {
                Log.Debug(
                    "Submesh '{0}': using linear skinning instead of DQS; matrix {1} is non-rigid (scale={2:F3}/{3:F3}/{4:F3}, axisDot={5:F3}, det={6:F3})",
                    shapeName ?? "(unnamed)",
                    compatibility.MatrixIndex,
                    compatibility.ScaleX,
                    compatibility.ScaleY,
                    compatibility.ScaleZ,
                    compatibility.MaxAxisDot,
                    compatibility.Determinant);
            }
            else
            {
                return (
                    NifSkinningExtractor.ApplySkinningPositionsDQS(
                        positions,
                        perVertexInfluences,
                        boneSkinMatrices),
                    normals != null
                        ? NifSkinningExtractor.ApplySkinningNormalsDQS(
                            normals,
                            perVertexInfluences,
                            boneSkinMatrices)
                        : null,
                    tangents != null
                        ? NifSkinningExtractor.ApplySkinningNormalsDQS(
                            tangents,
                            perVertexInfluences,
                            boneSkinMatrices)
                        : null,
                    bitangents != null
                        ? NifSkinningExtractor.ApplySkinningNormalsDQS(
                            bitangents,
                            perVertexInfluences,
                            boneSkinMatrices)
                        : null);
            }
        }

        return (
            NifSkinningExtractor.ApplySkinningPositions(
                positions,
                perVertexInfluences,
                boneSkinMatrices),
            normals != null
                ? NifSkinningExtractor.ApplySkinningNormals(
                    normals,
                    perVertexInfluences,
                    boneSkinMatrices)
                : null,
            tangents != null
                ? NifSkinningExtractor.ApplySkinningNormals(
                    tangents,
                    perVertexInfluences,
                    boneSkinMatrices)
                : null,
            bitangents != null
                ? NifSkinningExtractor.ApplySkinningNormals(
                    bitangents,
                    perVertexInfluences,
                    boneSkinMatrices)
                : null);
    }

    private static NifLocalBounds ReadLocalBounds(byte[] data, int offset, bool be)
    {
        return new NifLocalBounds(
            new Vector3(
                BinaryUtils.ReadFloat(data, offset, be),
                BinaryUtils.ReadFloat(data, offset + 4, be),
                BinaryUtils.ReadFloat(data, offset + 8, be)),
            BinaryUtils.ReadFloat(data, offset + 12, be));
    }
}
