// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Skinning;

/// <summary>Exercises the native extraction boundary with the existing independently hand-laid K5 source fixture.</summary>
public sealed class SkyrimSePartitionMeshReaderTests
{
    private static readonly int[] _expectedPropertyRefs = [6, 8];
    private static readonly ushort[] _expectedTriangles = [0, 1, 2, 1, 3, 2];
    private static readonly float[] _expectedPositions = [0, 0, 0, 2, 0, 0, 0, 3, 0, 2, 3, 0];
    private static readonly float[] _expectedUvs = [0, 0, 1, 0, 0, 1, 1, 1];
    private static readonly int[] _expectedBones = [1];
    private static readonly string[] _expectedBoneNames = ["Bone"];
    private static readonly ushort[] _expectedSecondMap = [1, 3, 2];
    private static readonly ushort[] _expectedBodyParts = [32, 38];

    /// <summary>Zero-inline-data source geometry reaches native extraction with original palette and partition identity.</summary>
    [Fact]
    public void ExportExtractionRetainsPartitionGeometryAndSourceSkin()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var original = bytes.ToArray();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        Assert.Equal(2, part.Submesh.SourceBlockIndex);
        Assert.Equal(4, part.Submesh.VertexCount);
        Assert.Equal(_expectedTriangles, part.Submesh.Triangles);
        Assert.Equal(_expectedPositions, part.Submesh.Positions);
        Assert.Equal(_expectedUvs, part.Submesh.UVs);
        var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(part.Skin);
        Assert.Equal(_expectedBones, skin.BoneBlockIndices);
        Assert.Equal(_expectedBoneNames, skin.BoneNames);
        Assert.Equal(-1f, Assert.Single(skin.InverseBindMatrices).M43);
        Assert.All(skin.PerVertexInfluences, row => Assert.Equal((0, 1f), Assert.Single(row)));
        Assert.Equal(5, skin.SourcePartitionBlockIndex);
        Assert.Equal(_expectedSecondMap, skin.SourcePartitions![1].VertexMap);
        Assert.Equal(_expectedBodyParts, skin.SourceBodyParts!.Select(partition => partition.BodyPart));
        Assert.Equal(original, bytes);
    }

    /// <summary>The way that maps, effect models and pictures read a file: the shape stands where the bones of the file do.</summary>
    /// <param name="dynamic">Whether the source uses separate dynamic Vector4 positions.</param>
    /// <param name="lift">How far the bone is moved up in the file.</param>
    [Theory]
    [InlineData(false, 0f)]
    [InlineData(true, 0f)]
    [InlineData(false, 2.5f)]
    public void GeometryExtractionPosesPartitionShapesByTheirOwnBones(bool dynamic, float lift)
    {
        var bytes = dynamic ? NifK5SkyrimSeFixtures.DynamicScene() : NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var bone = info.Blocks[1];
        var height = bytes.AsSpan(bone.DataOffset, bone.Size);
        var offset = height.IndexOf(BitConverter.GetBytes(1f));
        BinaryPrimitives.WriteSingleLittleEndian(height[offset..], 1f + lift);

        var part = Assert.Single(NifGeometryExtractor.Extract(bytes, info)!.Submeshes);

        Assert.Equal(2, part.SourceBlockIndex);
        Assert.Equal(_expectedTriangles, part.Triangles);
        Assert.Equal(_expectedUvs, part.UVs);
        Assert.Equal(_expectedPositions.Select((value, index) => index % 3 == 2 ? value + lift : value), part.Positions);
    }

    /// <summary>Without a pose there is nothing to place the vertices by: they stay out, as before.</summary>
    [Fact]
    public void GeometryExtractionWithoutAPoseLeavesPartitionShapesOut()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));

        Assert.False(NifGeometryExtractor.Extract(bytes, info, skipSkinning: true)?.HasGeometry ?? false);
        Assert.False(NifGeometryExtractor.Extract(bytes, info, bindPoseOnly: true)?.HasGeometry ?? false);
    }

    /// <summary>A skin that does not fit its file costs that one shape, not the whole model.</summary>
    [Fact]
    public void GeometryExtractionLeavesABrokenSkinOut()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(info.Blocks[3].DataOffset), 5);

        Assert.False(NifGeometryExtractor.Extract(bytes, info)?.HasGeometry ?? false);
    }

    /// <summary>Partition geometry retains shader, texture and alpha references without requiring inline vertex bytes.</summary>
    /// <param name="dynamic">Whether the source uses separate dynamic Vector4 positions.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartitionHeaderPropertiesReachNativeExtraction(bool dynamic)
    {
        var bytes = dynamic ? NifK5SkyrimSeFixtures.DynamicScene(0x0ACD) :
            NifK5SkyrimSeFixtures.SkinnedScene(alphaFlags: 0x0ACD);
        var original = bytes.ToArray();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(bytes, info.Blocks[2], 100, 0x14020007, false);
        Assert.NotNull(header);
        Assert.Equal(6, header.Value.ShaderRef);
        Assert.Equal(8, header.Value.AlphaRef);
        Assert.Equal(dynamic, NifSceneGraphBlockReader.ParseBsTriShape(bytes, info.Blocks[2], 100, 0x14020007, false) is null);
        var properties = new Dictionary<int, List<int>>();
        NifSceneGraphWalker.ClassifyBlocks(bytes, info, [], [], properties);
        Assert.Equal(_expectedPropertyRefs, properties[2]);

        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        var metadata = Assert.IsType<NifShaderTextureMetadata>(part.Submesh.ShaderMetadata);
        Assert.Equal("BSLightingShaderProperty", metadata.PropertyType);
        Assert.Equal(NifK4SkyrimFixtures.DefaultFlags1, metadata.ShaderFlags);
        Assert.Equal(NifK4SkyrimFixtures.DefaultFlags2, metadata.ShaderFlags2);
        Assert.Equal(NifK4SkyrimFixtures.BasePath, metadata.GetTextureSlot(0));
        Assert.Equal(NifK4SkyrimFixtures.NormalPath, metadata.GetTextureSlot(1));
        Assert.Equal(NifK4SkyrimFixtures.BasePath, part.Submesh.DiffuseTexturePath);
        Assert.Equal(NifK4SkyrimFixtures.NormalPath, part.Submesh.NormalMapTexturePath);
        Assert.True(part.Submesh.HasAlphaBlend);
        Assert.True(part.Submesh.HasAlphaTest);
        Assert.Equal((byte)77, part.Submesh.AlphaTestThreshold);
        Assert.Equal((byte)2, part.Submesh.AlphaTestFunction);
        Assert.Equal((byte)6, part.Submesh.SrcBlendMode);
        Assert.Equal((byte)6, part.Submesh.DstBlendMode);
        Assert.NotNull(part.Skin);
        Assert.Null(metadata.OriginalSkyrimLighting);
        Assert.Null(part.Submesh.OriginalSkyrimSkin);
        Assert.Equal(original, bytes);
    }

    /// <summary>Retaining dynamic header properties cannot hide invalid shader or alpha references from strict decoding.</summary>
    /// <param name="alpha">Whether to corrupt the alpha reference instead of the shader reference.</param>
    /// <param name="target">An out-of-range block or the wrong-class NiSkinData block.</param>
    [Theory]
    [InlineData(false, 999)]
    [InlineData(true, 999)]
    [InlineData(false, 4)]
    [InlineData(true, 4)]
    public void InvalidDynamicPropertyReferenceStillFails(bool alpha, int target)
    {
        var bytes = NifK5SkyrimSeFixtures.DynamicScene(0x0ACD);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(bytes, info.Blocks[2], 100, 0x14020007, false);
        Assert.NotNull(header);
        // The three references precede the descriptor (8), counts (4), and Data Size (4).
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(header.Value.VertexBufferOffset - (alpha ? 20 : 24)), target);
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>The production standalone scene builder receives a skin rather than a rigid fallback.</summary>
    [Fact]
    public void StandaloneSceneBuilderReceivesSourceSkin()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var scene = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(bytes, info, "synthetic SSE"));
        var part = Assert.Single(scene.MeshParts);
        Assert.NotNull(part.Skin);
        Assert.Single(part.Skin.JointNodeIndices);
        Assert.Equal(4, part.Submesh.VertexCount);
        Assert.Equal(2, part.Submesh.SourceBlockIndex);
    }

    /// <summary>A contradictory triangle copy fails the whole extraction instead of publishing a partial mesh.</summary>
    [Fact]
    public void ContradictoryTriangleCopyIsRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var partition = info.Blocks[5];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(partition.DataOffset + partition.Size - 6), 0);
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>The descriptor cannot direct native reads into another vertex despite a structurally decoded block.</summary>
    [Fact]
    public void AttributeOffsetMismatchIsRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var offset = info.Blocks[5].DataOffset + 12;
        var descriptor = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset));
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), descriptor & ~(15UL << 16));
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>A malformed original bone link never becomes a fabricated Bone_N or a rigid fallback.</summary>
    [Fact]
    public void MissingBoneIsRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(info.Blocks[3].DataOffset + 16), 999);
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>Finite stored components cannot publish an inverse bind that overflows during composition.</summary>
    [Fact]
    public void FiniteInverseBindComponentsThatOverflowAreRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        // NiSkinData: overall transform (52), bone count (4), weights flag (1), then bone transform.
        var transform = info.Blocks[4].DataOffset + 57;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(transform), BitConverter.SingleToInt32Bits(float.MaxValue));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(transform + 48), BitConverter.SingleToInt32Bits(2f));
        var error = Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
        Assert.Contains("composed inverse binds", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A zero or negative source row cannot silently become rigid geometry in the native consumer.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    public void UnsupportedInfluenceRowIsRejected(float weight)
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        // NiSkinData header (57), bone transform (52), sphere (16), count (2), first vertex index (2).
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(info.Blocks[4].DataOffset + 129),
            BitConverter.SingleToInt32Bits(weight));
        Assert.Throws<NotSupportedException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>Admitted positive influences retain the authored nonunit sum without normalization.</summary>
    [Fact]
    public void PositiveNonunitInfluenceIsPreserved()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(info.Blocks[4].DataOffset + 129),
            BitConverter.SingleToInt32Bits(0.5f));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(part.Skin);
        Assert.Equal((0, 0.5f), Assert.Single(skin.PerVertexInfluences[0]));
    }

    /// <summary>A packed source position must be finite before any result is published.</summary>
    [Fact]
    public void NonFinitePositionIsRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(info.Blocks[5].DataOffset + 20), 0x7fc00000);
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>Positionless partition streams use dynamic xyz and W without consuming UV bytes as positions.</summary>
    [Fact]
    public void DynamicGeometryRetainsOriginalPositionsAndPartitionAttributes()
    {
        var bytes = NifK5SkyrimSeFixtures.DynamicScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        Assert.Equal(_expectedPositions, part.Submesh.Positions);
        Assert.Equal(_expectedTriangles, part.Submesh.Triangles);
        Assert.Equal(_expectedUvs, part.Submesh.UVs);
        Assert.NotNull(part.Submesh.Tangents);
        Assert.Equal(1f, part.Submesh.Tangents[0]);
        Assert.Equal(128f / 127.5f - 1f, part.Submesh.Tangents[1]);
        Assert.Equal(128f / 127.5f - 1f, part.Submesh.Tangents[2]);
        var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(part.Skin);
        Assert.Equal(_expectedBones, skin.BoneBlockIndices);
        Assert.Equal(5, skin.SourcePartitionBlockIndex);
        Assert.All(skin.PerVertexInfluences, row => Assert.Equal((0, 1f), Assert.Single(row)));
    }

    /// <summary>Dynamic xyz replaces packed xyz, while an existing packed bitangent X remains authoritative.</summary>
    [Fact]
    public void DynamicPositionsOverridePackedPositionsWithoutReplacingStoredBitangent()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(shapeType: "BSDynamicTriShape");
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var shape = info.Blocks[2];
        var dynamicStart = shape.DataOffset + shape.Size - 64;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(dynamicStart), BitConverter.SingleToInt32Bits(17f));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(dynamicStart + 12), BitConverter.SingleToInt32Bits(9f));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        Assert.Equal(17f, part.Submesh.Positions[0]);
        for (var component = 1; component < _expectedPositions.Length; component++)
        {
            Assert.Equal(_expectedPositions[component], part.Submesh.Positions[component]);
        }
        Assert.NotNull(part.Submesh.Tangents);
        Assert.Equal(1f, part.Submesh.Tangents[0]);
        Assert.Equal(_expectedTriangles, part.Submesh.Triangles);
    }

    /// <summary>Nonfinite consumed dynamic positions or bitangent X fail before any geometry is published.</summary>
    /// <param name="component">The consumed Vector4 component to corrupt: position X or bitangent X.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void NonFiniteDynamicAttributeIsRejected(int component)
    {
        var bytes = NifK5SkyrimSeFixtures.DynamicScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var shape = info.Blocks[2];
        var dynamicStart = shape.DataOffset + shape.Size - 64;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(dynamicStart + component * 4), 0x7fc00000);
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>A dynamic byte-count disagreement cannot reuse an otherwise well-formed partition stream.</summary>
    [Fact]
    public void DynamicByteCountMismatchIsRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.DynamicScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var shape = info.Blocks[2];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(shape.DataOffset + shape.Size - 68), 60);
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>Ordinary shapes still require packed positions and never fabricate dynamic replacement data.</summary>
    [Fact]
    public void OrdinaryShapeWithoutPackedPositionsIsRejected()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(attributes:
            NifK5SkyrimSeFixtures.UvBit | NifK5SkyrimSeFixtures.NormalBit | NifK5SkyrimSeFixtures.TangentBit |
            NifK5SkyrimSeFixtures.SkinnedBit | NifK5SkyrimSeFixtures.FullPrecisionBit);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Throws<NotSupportedException>(() => NifExportExtractor.Extract(bytes, info));
    }

    /// <summary>The explicit positionless decoder mode never reads absent xyz bytes beyond a UV-only stream.</summary>
    [Fact]
    public void PositionlessDecoderReadsOnlyDeclaredPackedAttributes()
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x3c00);
        var streams = BsVertexDataDecoder.Decode(bytes, 0, 1,
            NifK5SkyrimSeFixtures.Descriptor(NifK5SkyrimSeFixtures.UvBit), true, false,
            hasStoredPositions: false);
        Assert.NotNull(streams.Uvs);
        Assert.Equal(0f, streams.Uvs[0]);
        Assert.Equal(1f, streams.Uvs[1]);
        Assert.All(streams.Positions, component => Assert.Equal(0f, component));
    }

    /// <summary>This mesh component does not silently admit or discard actor morph inputs.</summary>
    [Fact]
    public void PreSkinMorphsRemainUnsupported()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Throws<NotSupportedException>(() =>
            NifExportExtractor.Extract(bytes, info, preSkinMorphDeltas: new float[12]));
    }

    /// <summary>The established inline SSE static extraction remains available.</summary>
    [Fact]
    public void InlineStaticGeometryKeepsExistingPath()
    {
        var bytes = NifK5SkyrimSeFixtures.Scene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        Assert.Equal(3, part.Submesh.VertexCount);
        Assert.Null(part.Skin);
    }
}
