using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Authored TESV hair tint reaches native actor materials without rewriting source color or coverage.</summary>
public sealed class OriginalSkyrimHairTests
{
    private const uint HairFlag = 1u << 18;

    /// <summary>Original LE blend-only batches retain smooth alpha; tested and other-profile hair keep their existing modes.</summary>
    /// <param name="version">The source's Bethesda version, read through the real material parser.</param>
    /// <param name="shape">The authored shape name.</param>
    /// <param name="flags">The literal NiAlpha flags.</param>
    /// <param name="threshold">The stored alpha-test threshold, inactive unless test is enabled.</param>
    /// <param name="expectedMode">The expected native classification.</param>
    [Theory]
    [InlineData(83u, "HairLineFemaleNord02", 0x10ED, 164, "Blend")]
    [InlineData(83u, "FemaleBrowsHuman01", 0x10ED, 128, "Blend")]
    [InlineData(83u, "HairFemaleNord02", 0x12EC, 77, "Cutout")]
    [InlineData(83u, "HairWithBothFlags", 0x12ED, 77, "AlphaToCoverage")]
    [InlineData(100u, "HairLineFemaleNord02", 0x10ED, 164, "AlphaToCoverage")]
    public void AuthoredAlphaSurvivesClassificationAndNativeScene(
        uint version, string shape, int flags, byte threshold, string expectedMode)
    {
        var source = Triangle(ReadProperty(version: version), true, shape);
        source.HasAlphaBlend = (flags & 1) != 0;
        source.HasAlphaTest = (flags & 0x200) != 0;
        source.SrcBlendMode = (byte)((flags >> 1) & 15);
        source.DstBlendMode = (byte)((flags >> 5) & 15);
        source.AlphaTestFunction = (byte)((flags >> 10) & 7);
        source.AlphaTestThreshold = threshold;
        var expected = Enum.Parse<NifAlphaRenderMode>(expectedMode);

        var state = NifAlphaClassifier.Classify(source, null);
        Assert.Equal(expected, state.RenderMode);
        Assert.Equal(source.HasAlphaBlend, state.HasAlphaBlend);
        Assert.Equal(source.HasAlphaTest, state.HasAlphaTest);
        Assert.Equal(threshold, state.AlphaTestThreshold);
        Assert.Equal((byte)4, state.AlphaTestFunction);
        Assert.Equal((byte)6, state.SrcBlendMode);
        Assert.Equal((byte)7, state.DstBlendMode);

        var scene = new BethesdaViewerScene("authored-alpha", BethesdaViewerScenePurpose.NpcAppearance, null);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = shape, Submesh = source });
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        Assert.Equal(expected, Assert.Single(decoded.MeshParts).NativeSemantics.NativeAlphaRenderMode);
    }

    /// <summary>The literal BS83 type-6 tail is distinct from other versions, shader types, and truncated fields.</summary>
    [Theory]
    [InlineData(83u, 6u, 112, false, true)]
    [InlineData(83u, 6u, 111, false, false)]
    [InlineData(83u, 5u, 112, false, false)]
    [InlineData(100u, 6u, 112, false, false)]
    [InlineData(83u, 6u, 112, true, false)]
    public void TypeSixTailRequiresCompleteFiniteOriginalLayout(
        uint version, uint shaderType, int propertySize, bool nonFinite, bool admitted)
    {
        var metadata = ReadProperty(version, shaderType, propertySize, nonFinite);
        if (admitted)
        {
            // Both original Addvar and Lydia FaceGen hair blocks author these channel values.
            Assert.Equal(new Vector3(52f / 255f, 56f / 255f, 56f / 255f), metadata.OriginalSkyrimHairTint);
        }
        else
        {
            Assert.Null(metadata.OriginalSkyrimHairTint);
        }
    }

    /// <summary>The real scene decoder/pose path retains green weights and independent alpha instead of baking HCLR.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NativeSceneRetainsTintOriginalGreenAndIndependentCoverage(bool vertexColorsEnabled)
    {
        var metadata = ReadProperty();
        var source = Triangle(metadata, vertexColorsEnabled);
        var originalColors = source.VertexColors!.ToArray();
        var scene = new BethesdaViewerScene("hair", BethesdaViewerScenePurpose.NpcAppearance, null);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "hair", Submesh = source });

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        var material = Assert.Single(posed.Mesh.Submeshes);
        Assert.Equal(new Vector3(52f / 255f, 56f / 255f, 56f / 255f), material.OriginalSkyrimHairTint);
        Assert.Equal(metadata.OriginalSkyrimHairTint, decoded.MeshParts[0].Submesh.OriginalSkyrimHairTint);
        Assert.Null(source.TintColor);
        Assert.Equal(originalColors, source.VertexColors);
        Assert.Same(metadata, source.ShaderMetadata);
        Assert.Equal(vertexColorsEnabled ? 0x401100E7u : uint.MaxValue, material.Vertices[0].VertexColorRgba);
        Assert.Equal(vertexColorsEnabled ? 0xC0EE8003u : uint.MaxValue, material.Vertices[1].VertexColorRgba);
        Assert.Equal(vertexColorsEnabled ? 0xFF07FF51u : uint.MaxValue, material.Vertices[2].VertexColorRgba);
        Assert.NotSame(decoded.MeshParts[0].Submesh.Vertices.OwnArray, material.Vertices.OwnArray);
    }

    /// <summary>A stored type-6 tint is inert when the selected technique is ordinary or overrides Hair.</summary>
    [Theory]
    [InlineData(0u)]
    [InlineData(HairFlag | (1u << 28))]
    public void NonHairTechniqueDoesNotBindTheStoredTint(uint flags1)
    {
        var metadata = ReadProperty(flags1: flags1);
        Assert.NotNull(metadata.OriginalSkyrimHairTint);
        var source = Triangle(metadata, true);
        var scene = new BethesdaViewerScene("control", BethesdaViewerScenePurpose.NpcAppearance, null);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "control", Submesh = source });
        Assert.Null(Assert.Single(BethesdaViewerSceneDecoder12.Decode(scene).Mesh.Submeshes).OriginalSkyrimHairTint);
    }

    /// <summary>Legacy HCLR keeps its established doubled material constant and neutral vertex RGB.</summary>
    [Fact]
    public void LegacyActorTintKeepsItsExistingRoute()
    {
        var source = Triangle(null, true);
        source.TintColor = (.25f, .375f, .5f);
        var scene = new BethesdaViewerScene("legacy", BethesdaViewerScenePurpose.NpcAppearance, null);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "legacy", Submesh = source });
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        var material = Assert.Single(posed.Mesh.Submeshes);
        Assert.Null(material.OriginalSkyrimHairTint);
        Assert.Equal(new Vector3(.5f, .75f, 1f), material.EffectTint);
        Assert.Equal(0x40FFFFFFu, material.Vertices[0].VertexColorRgba);
    }

    private static NifShaderTextureMetadata ReadProperty(
        uint version = 83, uint shaderType = 6, int propertySize = 112, bool nonFinite = false,
        uint flags1 = HairFlag | 8u)
    {
        // Literal nif.xml BS83 offsets. LE2 at 96 is deliberately different from Hair Tint at 100.
        var bytes = new byte[160];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, shaderType);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), -1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), flags1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 1u << 5);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), 1);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(72), 10f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(96), 2f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(100), nonFinite ? float.NaN : 52f / 255f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(104), 56f / 255f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(108), 56f / 255f);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(128), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(132), 6);
        "hair-d"u8.CopyTo(bytes.AsSpan(136));
        var nif = new NifInfo { BinaryVersion = 0x14020007, BsVersion = version, IsBigEndian = false };
        nif.Blocks.Add(new BlockInfo { Index = 0, TypeName = "BSLightingShaderProperty", DataOffset = 0, Size = propertySize });
        nif.Blocks.Add(new BlockInfo { Index = 1, TypeName = "BSShaderTextureSet", DataOffset = 128, Size = 14 });
        return Assert.IsType<NifShaderTextureMetadata>(NifShaderTexturePropertyReader.ReadShaderMetadata(bytes, nif, [0]));
    }

    private static RenderableSubmesh Triangle(NifShaderTextureMetadata? metadata, bool vertexColorsEnabled,
        string? shapeName = null) => new()
    {
        ShapeName = shapeName,
        Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
        Triangles = [0, 1, 2],
        Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
        UVs = [0f, 0f, 1f, 0f, 0f, 1f],
        VertexColors = [231, 0, 17, 64, 3, 128, 238, 192, 81, 255, 7, 255],
        UseVertexColors = vertexColorsEnabled,
        UseVertexAlphaForOpacity = true,
        DiffuseTexturePath = "hair-d",
        ShaderMetadata = metadata
    };
}
